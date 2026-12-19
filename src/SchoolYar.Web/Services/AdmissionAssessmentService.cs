using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Infrastructure.Data;

namespace SchoolYar.Web.Services;

/// <summary>نمای یک مرحلهٔ ارزیابی در محاسبهٔ امتیاز (Phase 7.1.4 §8).</summary>
public sealed record StageScoreView(
    Guid PolicyStageId, string TitleFa, AdmissionAssessmentStageType StageType,
    bool IsRequired, decimal Weight, decimal MaxScore, decimal? MinPassScore,
    bool HasResult, bool IsExempt, decimal? RawScore, decimal NormalizedPercent, bool Passed, string StatusFa);

/// <summary>نتیجهٔ محاسبهٔ امتیاز ارزیابی متقاضی همراه جزئیات نحوهٔ محاسبه (Phase 7.1.4 §8).</summary>
public sealed record AssessmentScoreResult(
    bool HasPolicy, bool IsComplete, bool MinPassOk, decimal TotalPercent,
    Guid? PolicyId, int PolicyVersion, List<StageScoreView> Stages,
    List<string> MissingRequiredFa, string SummaryFa);

/// <summary>
/// سرویس مرکزی ارزیابی پذیرش — سیاست، موتور امتیازدهی وزنی، آمادگی ثبت‌نام، معافیت و تصمیم (Phase 7.1.4).
/// امتیازها نرمال‌سازی می‌شوند؛ ارزیابی انجام‌نشده با صفر یکسان نیست؛ مراحل معاف/اختیاری از وزن خارج می‌شوند؛
/// در صورت ناقص بودن مرحلهٔ الزامی، نتیجهٔ نهایی قطعی نمایش داده نمی‌شود.
/// </summary>
public interface IAdmissionAssessmentService
{
    Task<AdmissionAssessmentPolicy?> ResolvePolicyAsync(Guid schoolId, Guid yearId, int? grade, AdmissionApplicationType? appType);
    Task<AssessmentScoreResult> ComputeAssessmentAsync(AdmissionRequest request);
    Task<(bool Ok, List<string> Errors, string SummaryFa)> CheckReadinessAsync(AdmissionRequest request);
    Task FinalizeEvaluationAsync(Guid evaluationId, Guid actorUserId);
    Task FinalizeExamAsync(Guid examId, Guid actorUserId);
    Task GrantExemptionAsync(Guid admissionRequestId, Guid policyStageId, string reasonFa, Guid actorUserId);
    Task<AdmissionDecision?> RecordDecisionAsync(Guid admissionRequestId, AdmissionDecisionType type, string? conditionsFa, string? reasonFa, string? notesFa, Guid actorUserId);
}

public sealed class AdmissionAssessmentService(SchoolYarDbContext db) : IAdmissionAssessmentService
{
    /// <summary>انتخاب فعال‌ترین سیاست متناسب (مدرسه/سال/پایه/نوع) — تخصصی‌ترین (پایه+نوع) اولویت دارد.</summary>
    public async Task<AdmissionAssessmentPolicy?> ResolvePolicyAsync(Guid schoolId, Guid yearId, int? grade, AdmissionApplicationType? appType)
    {
        var policies = await db.AdmissionAssessmentPolicies.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.SchoolId == schoolId && p.AcademicYearId == yearId && p.IsActive && !p.IsDeleted)
            .ToListAsync();
        if (policies.Count == 0) return null;
        return policies
            .Where(p => (p.GradeLevel is null || p.GradeLevel == grade) && (p.ApplicationType is null || p.ApplicationType == appType))
            .OrderByDescending(p => (p.GradeLevel is not null ? 1 : 0) + (p.ApplicationType is not null ? 1 : 0))
            .ThenByDescending(p => p.Version)
            .FirstOrDefault();
    }

    /// <summary>موتور امتیازدهی — نرمال‌سازی، وزن، حد قبولی، کنترل مراحل الزامی، معافیت و تشخیص ناقص.</summary>
    public async Task<AssessmentScoreResult> ComputeAssessmentAsync(AdmissionRequest request)
    {
        var policy = await ResolvePolicyAsync(request.SchoolId, request.AcademicYearId,
            request.DesiredGrade > 0 ? request.DesiredGrade : null, request.ApplicationType);
        if (policy is null)
            return new AssessmentScoreResult(false, true, true, 0m, null, 0, [], [],
                "مدرسه برای این سال/پایه سیاست ارزیابی الزامی تعریف نکرده است؛ ثبت‌نام بدون ارزیابی امکان‌پذیر است.");

        var stages = await db.AdmissionAssessmentPolicyStages.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.PolicyId == policy.Id && s.IsActive && !s.IsDeleted)
            .OrderBy(s => s.OrderNo).ToListAsync();
        if (stages.Count == 0)
            return new AssessmentScoreResult(true, true, true, 0m, policy.Id, policy.Version, [], [],
                "سیاست ارزیابی تعریف شده اما مرحلهٔ فعالی ندارد.");

        var stageIds = stages.Select(s => s.Id).ToList();
        var results = await db.AdmissionStageResults.IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.AdmissionRequestId == request.Id && stageIds.Contains(r.PolicyStageId) && !r.IsDeleted)
            .OrderByDescending(r => r.RecordedAtUtc).ToListAsync();
        var latestByStage = results.GroupBy(r => r.PolicyStageId).ToDictionary(g => g.Key, g => g.First());
        var exemptions = (await db.AdmissionStageExemptions.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.AdmissionRequestId == request.Id && stageIds.Contains(e.PolicyStageId) && !e.IsDeleted)
            .Select(e => e.PolicyStageId).ToListAsync()).ToHashSet();

        var stageViews = new List<StageScoreView>();
        var missing = new List<string>();
        var weightSum = 0m; var weightedTotal = 0m; var minPassOk = true;

        foreach (var st in stages)
        {
            latestByStage.TryGetValue(st.Id, out var res);
            var isExempt = exemptions.Contains(st.Id);
            var hasResult = res is not null && res.Outcome == AdmissionStageOutcome.Completed && res.Score is not null;
            decimal normalized = 0m; bool passed = true; string statusFa;
            if (isExempt) { statusFa = "معاف شده"; }
            else if (hasResult)
            {
                normalized = AdmissionAssessmentRules.NormalizePercent(res!.Score!.Value, st.MaxScore);
                passed = st.MinPassScore is null || res.Score!.Value >= st.MinPassScore.Value;
                if (!passed) minPassOk = false;
                statusFa = passed ? "تکمیل شده" : "زیر حد قبولی";
                weightSum += st.Weight; weightedTotal += normalized * st.Weight;
            }
            else
            {
                statusFa = st.IsRequired ? "الزامی — انجام نشده" : "اختیاری — انجام نشده";
                if (st.IsRequired) missing.Add(st.TitleFa);
            }
            stageViews.Add(new StageScoreView(st.Id, st.TitleFa, st.StageType, st.IsRequired, st.Weight, st.MaxScore,
                st.MinPassScore, hasResult, isExempt, res?.Score, normalized, passed, statusFa));
        }

        var total = weightSum > 0m ? Math.Round(weightedTotal / weightSum, 2) : 0m;
        var isComplete = missing.Count == 0;
        var summary = BuildSummaryFa(isComplete, total, minPassOk, missing, weightSum, stages.Count);
        return new AssessmentScoreResult(true, isComplete, minPassOk, total, policy.Id, policy.Version, stageViews, missing, summary);
    }

    private static string BuildSummaryFa(bool isComplete, decimal total, bool minPassOk, List<string> missing, decimal weightSum, int stageCount)
    {
        if (!isComplete)
            return $"ارزیابی ناقص است — مراحل الزامی انجام‌نشده: {string.Join("، ", missing)}. نتیجهٔ نهایی قطعی نمایش داده نمی‌شود.";
        if (weightSum <= 0m)
            return "هیچ مرحلهٔ ارزیابی‌شده‌ای برای محاسبهٔ وزن وجود ندارد.";
        var sb = new System.Text.StringBuilder();
        sb.Append($"امتیاز وزنی نهایی: {total:0.##}٪ (مجموع وزن مراحل محاسبه‌شده {weightSum:0.##} از {stageCount} مرحله).");
        sb.Append(minPassOk ? " همهٔ مراحل فوق حد قبولی قرار دارند." : " برخی مراحل زیر حد قبولی‌اند.");
        return sb.ToString();
    }

    /// <summary>بررسی آمادگی ارزیابی برای ثبت‌نام نهایی — سمت سرور (جلوگیری از دور زدن با POST مستقیم).</summary>
    public async Task<(bool Ok, List<string> Errors, string SummaryFa)> CheckReadinessAsync(AdmissionRequest request)
    {
        var errors = new List<string>();
        var score = await ComputeAssessmentAsync(request);
        if (!score.HasPolicy)
            return (true, [], "ارزیابی الزامی طبق سیاست تعریف نشده است؛ ثبت‌نام بدون ارزیابی امکان‌پذیر است.");
        if (!score.IsComplete)
            errors.Add($"مراحل الزامی ارزیابی انجام نشده است: {string.Join("، ", score.MissingRequiredFa)}.");
        var decision = await db.AdmissionDecisions.IgnoreQueryFilters().AsNoTracking()
            .Where(d => d.AdmissionRequestId == request.Id && !d.IsDeleted)
            .OrderByDescending(d => d.DecidedAtUtc).FirstOrDefaultAsync();
        if (decision is not null && decision.DecisionType == AdmissionDecisionType.ConditionalAdmit && decision.ConditionsMetAtUtc is null)
            errors.Add("پذیرش مشروط است؛ تحقق شروط پذیرش هنوز ثبت نشده است.");
        var ok = errors.Count == 0;
        return (ok, errors, ok ? "ارزیابی طبق سیاست کامل و معتبر است." : string.Join(" | ", errors));
    }

    /// <summary>ثبت نهایی ارزیابی مصاحبه — محاسبهٔ امتیاز وزنی معیارها و ثبت نتیجهٔ مرحلهٔ مرتبط.</summary>
    public async Task FinalizeEvaluationAsync(Guid evaluationId, Guid actorUserId)
    {
        var eval = await db.AdmissionInterviewEvaluations.IgnoreQueryFilters()
            .FirstOrDefaultAsync(e => e.Id == evaluationId && !e.IsDeleted);
        if (eval is null || eval.PolicyStageId is not Guid stageId) return;
        var stage = await db.AdmissionAssessmentPolicyStages.IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.Id == stageId && !s.IsDeleted);
        if (stage is null) return;
        // کوئری مستقیم امتیازها (اجتناب از navigation قدیمی)
        var scores = await db.AdmissionEvaluationScores.IgnoreQueryFilters()
            .Include(s => s.Criterion)
            .Where(s => s.EvaluationId == evaluationId && !s.IsDeleted && s.Score != null).ToListAsync();
        decimal wSum = 0m, total = 0m;
        foreach (var sc in scores)
        {
            var crit = sc.Criterion;
            if (crit is null || sc.Score is not decimal raw) continue;
            var norm = AdmissionAssessmentRules.NormalizePercent(raw, crit.MaxScore);
            var w = crit.Weight <= 0m ? 1m : crit.Weight;
            total += norm * w; wSum += w;
        }
        var percent = wSum > 0m ? total / wSum : 0m;
        // امتیاز قطعی مرحله: از معیارها (وزنی) یا امتیاز کلی مرحله (فقط وقتی معیار وجود ندارد)
        decimal rawScore;
        if (wSum > 0m)
            rawScore = Math.Round(percent / 100m * stage.MaxScore, 2);
        else if (eval.OverallScore is decimal ov)
            rawScore = Math.Round(Math.Clamp(ov, 0m, stage.MaxScore), 2);
        else
            return; // هیچ امتیاز معتبری ثبت نشده — ارزیابی پیش‌نویس می‌ماند (کنترل نهایی در کنترلر)
        await UpsertStageResultAsync(eval.SchoolId, eval.AdmissionRequestId, stageId, rawScore, "مصاحبه", actorUserId);
        eval.Status = AdmissionEvaluationStatus.Final;
        eval.FinalizedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync();
    }

    /// <summary>ثبت/بروزرسانی نتیجهٔ یک مرحله (تجدید ارزیابی → نتیجهٔ جدید جایگزین می‌شود؛ سوابق ارزیابی حفظ می‌مانند).</summary>
    private async Task UpsertStageResultAsync(Guid schoolId, Guid admissionRequestId, Guid policyStageId, decimal score, string sourceFa, Guid actorUserId)
    {
        var existing = await db.AdmissionStageResults.IgnoreQueryFilters().FirstOrDefaultAsync(r =>
            r.AdmissionRequestId == admissionRequestId && r.PolicyStageId == policyStageId && !r.IsDeleted);
        if (existing is null)
            db.AdmissionStageResults.Add(new AdmissionStageResult
            {
                SchoolId = schoolId, AdmissionRequestId = admissionRequestId, PolicyStageId = policyStageId,
                Score = score, Outcome = AdmissionStageOutcome.Completed, SourceFa = sourceFa,
                RecordedByUserId = actorUserId, RecordedAtUtc = DateTime.UtcNow,
            });
        else
        {
            existing.Score = score; existing.Outcome = AdmissionStageOutcome.Completed;
            existing.SourceFa = sourceFa; existing.RecordedByUserId = actorUserId; existing.RecordedAtUtc = DateTime.UtcNow;
        }
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// تأیید نهایی نتایج آزمون — نمرهٔ وزنی هر داوطلب حاضر محاسبه و (در صورت اتصال به سیاست) نتیجهٔ مرحله ثبت می‌شود.
    /// وزن مؤثر درس = وزن × ضریب؛ نرمال‌سازی بر مجموع وزن مؤثر. غایب/بدون نمره نتیجهٔ مرحله نمی‌گیرد (≠ صفر).
    /// </summary>
    public async Task FinalizeExamAsync(Guid examId, Guid actorUserId)
    {
        var exam = await db.AdmissionEntranceExams.IgnoreQueryFilters()
            .Include(e => e.Subjects).Include(e => e.Registrations).ThenInclude(r => r.Scores)
            .FirstOrDefaultAsync(e => e.Id == examId && !e.IsDeleted);
        if (exam is null) return;
        if (exam.PolicyStageId is Guid stageId)
        {
            var stage = await db.AdmissionAssessmentPolicyStages.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.Id == stageId && !s.IsDeleted);
            if (stage is not null)
            {
                var subjects = exam.Subjects.Where(s => !s.IsDeleted).OrderBy(s => s.OrderNo).ToList();
                foreach (var reg in exam.Registrations.Where(r => !r.IsDeleted && r.AttendanceStatus == AdmissionExamAttendance.Present))
                {
                    // وزن‌دهی داخلی آزمون صرفاً با ضریب درس است (وزن مرحله در سیاست، مفهومی مستقل — اعمال دوگانه ممنوع)
                    decimal wSum = 0m, total = 0m;
                    bool missingRequired = false;
                    foreach (var subj in subjects)
                    {
                        var sc = reg.Scores.FirstOrDefault(s => !s.IsDeleted && s.SubjectId == subj.Id);
                        if (subj.IsRequired && sc?.Score is not decimal _) missingRequired = true;
                        if (sc?.Score is not decimal raw) continue;
                        var norm = AdmissionAssessmentRules.NormalizePercent(raw, subj.MaxScore);
                        var effW = subj.Coefficient > 0m ? subj.Coefficient : 1m;
                        total += norm * effW; wSum += effW;
                    }
                    // نمرهٔ درس الزامی ثبت‌نشده ⇒ نتیجهٔ قطعی این داوطلب محاسبه نمی‌شود (ثبت‌نشده ≠ صفر)
                    if (missingRequired || wSum <= 0m) continue;
                    var rawScore = Math.Round((total / wSum) / 100m * stage.MaxScore, 2);
                    await UpsertStageResultAsync(exam.SchoolId, reg.AdmissionRequestId, stageId, rawScore, "آزمون ورودی", actorUserId);
                }
            }
        }
        exam.Status = AdmissionExamStatus.Finalized;
        await db.SaveChangesAsync();
    }

    /// <summary>معافیت مجاز از یک مرحلهٔ ارزیابی — ثبت دلیل و مسئول الزامی (بدون تکراری).</summary>
    public async Task GrantExemptionAsync(Guid admissionRequestId, Guid policyStageId, string reasonFa, Guid actorUserId)
    {
        var req = await db.AdmissionRequests.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(r => r.Id == admissionRequestId && !r.IsDeleted);
        if (req is null) return;
        var exists = await db.AdmissionStageExemptions.IgnoreQueryFilters().AnyAsync(e =>
            e.AdmissionRequestId == admissionRequestId && e.PolicyStageId == policyStageId && !e.IsDeleted);
        if (exists) return;
        db.AdmissionStageExemptions.Add(new AdmissionStageExemption
        {
            SchoolId = req.SchoolId, AdmissionRequestId = admissionRequestId, PolicyStageId = policyStageId,
            ReasonFa = reasonFa.Trim(), ExemptedByUserId = actorUserId, ExemptedAtUtc = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// ثبت تصمیم نهایی پذیرش همراه اسنپ‌شات امتیاز (تغییر سیاست بعدی نتایج تاریخی را بازنویسی نمی‌کند).
    /// وضعیت ورک‌فلو فقط در صورت مجاز بودن اعمال می‌شود؛ تصمیم هرگز مستقیماً دانش‌آموز/ثبت‌نام ایجاد نمی‌کند.
    /// </summary>
    public async Task<AdmissionDecision?> RecordDecisionAsync(Guid admissionRequestId, AdmissionDecisionType type, string? conditionsFa, string? reasonFa, string? notesFa, Guid actorUserId)
    {
        var request = await db.AdmissionRequests.IgnoreQueryFilters().FirstOrDefaultAsync(r => r.Id == admissionRequestId && !r.IsDeleted);
        if (request is null) return null;
        var score = await ComputeAssessmentAsync(request);
        var snapshot = score.SummaryFa;
        if (score.HasPolicy && score.Stages.Count > 0)
            snapshot += " " + string.Join(" | ", score.Stages.Select(s => $"{s.TitleFa}: {s.StatusFa} ({s.NormalizedPercent:0.##}٪، وزن {s.Weight:0.##})"));
        var decision = new AdmissionDecision
        {
            SchoolId = request.SchoolId, AdmissionRequestId = admissionRequestId, DecisionType = type,
            ConditionsFa = conditionsFa?.Trim(), ReasonFa = reasonFa?.Trim(), NotesFa = notesFa?.Trim(),
            DecidedByUserId = actorUserId, DecidedAtUtc = DateTime.UtcNow, AssessmentSnapshotFa = snapshot,
        };
        db.AdmissionDecisions.Add(decision);
        var target = type switch
        {
            AdmissionDecisionType.Admit => AdmissionWorkflow.CanTransition(request.Status, AdmissionStatus.ReadyForEnrollment) ? AdmissionStatus.ReadyForEnrollment : AdmissionStatus.Approved,
            AdmissionDecisionType.ConditionalAdmit => AdmissionStatus.Approved,
            AdmissionDecisionType.NeedsReview => AdmissionStatus.AssessmentPending,
            AdmissionDecisionType.Waitlist => AdmissionStatus.Waitlisted,
            AdmissionDecisionType.Reject => AdmissionStatus.Rejected,
            _ => request.Status,
        };
        if (target != request.Status && AdmissionWorkflow.CanTransition(request.Status, target))
        {
            request.Status = target; request.StatusChangedAt = DateTime.UtcNow; request.StatusChangedBy = actorUserId;
        }
        await db.SaveChangesAsync();
        return decision;
    }
}