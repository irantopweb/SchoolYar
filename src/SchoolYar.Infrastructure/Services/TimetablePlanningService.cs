using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SchoolYar.Domain.Entities;
using SchoolYar.Infrastructure.Data;
using SchoolYar.TimetableEngine;
using SchoolYar.TimetableEngine.Model;

namespace SchoolYar.Infrastructure.Services;

/// <summary>درخواست اجرای job تولید برنامهٔ هوشمند.</summary>
public sealed record TimetableJobRequest(Guid GroupId, Guid SchoolId, Guid AcademicYearId, Guid? RequestedByUserId);

/// <summary>پیشرفت یک job تولید (توسط UI با poll خوانده می‌شود — SignalR در v1 واگذار شده).</summary>
public sealed class TimetableJobProgress
{
    public required Guid GroupId { get; init; }
    public required Guid SchoolId { get; init; }
    /// <summary>مرحلهٔ فعلی به فارسی (برای نوار پیشرفت و توضیح کاربر).</summary>
    public string StageFa { get; set; } = "در صف";
    public int StageIndex { get; set; }
    public int TotalStages { get; set; } = 6;
    /// <summary>آیا job هنوز در حال اجراست؟</summary>
    public bool IsRunning { get; set; } = true;
    public string? ErrorFa { get; set; }
    public DateTime StartedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;

    /// <summary>درصد پیشرفت مرحله‌محور (0..100).</summary>
    public int Percent => TotalStages <= 1
        ? 0
        : Math.Clamp((int)Math.Round(StageIndex * 100.0 / (TotalStages - 1)), 0, 100);
}

/// <summary>
/// صف jobهای تولید برنامه (singleton). یک مصرف‌کنندهٔ تک‌نفره دارد تا
/// حل‌های سنگین هم‌زمان به CPU سرور فشار نیاورند (بند ۱۱ مأموریت).
/// </summary>
public sealed class TimetableJobQueue
{
    private readonly System.Threading.Channels.Channel<TimetableJobRequest> _channel =
        System.Threading.Channels.Channel.CreateUnbounded<TimetableJobRequest>(
            new System.Threading.Channels.UnboundedChannelOptions { SingleReader = true });

    /// <summary>ثبت درخواست در صف (افزودن امن در محیط هم‌زمان).</summary>
    public ValueTask EnqueueAsync(TimetableJobRequest request, CancellationToken ct = default)
        => _channel.Writer.WriteAsync(request, ct);

    /// <summary>خواندن جیره‌ای درخواست‌ها توسط worker.</summary>
    public IAsyncEnumerable<TimetableJobRequest> ReadAllAsync(CancellationToken ct)
        => _channel.Reader.ReadAllAsync(ct);
}

/// <summary>
/// وضعیت زندهٔ jobها (singleton)؛ برای poll شدن توسط صفحهٔ وضعیت و لغو اجرا.
/// در v1 از SignalR استفاده نشده تا وابستگی خارجی افزوده نشود؛ poll ساده کفایت می‌کند.
/// </summary>
public sealed class TimetableJobStore
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, TimetableJobProgress> _progress = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, CancellationTokenSource> _cancellations = new();

    /// <summary>ثبت job تازه (وضعیت «در صف»).</summary>
    public void Register(Guid groupId, Guid schoolId)
        => _progress[groupId] = new TimetableJobProgress { GroupId = groupId, SchoolId = schoolId };

    public TimetableJobProgress? Get(Guid groupId)
        => _progress.TryGetValue(groupId, out var p) ? p : null;

    /// <summary>آیا این گروه در این فرایند زنده پیگیری می‌شود؟ (برای تشخیص jobهای بلوکه‌مانده پس از راه‌اندازی مجدد)</summary>
    public bool IsTracked(Guid groupId) => _progress.ContainsKey(groupId);

    public void Update(Guid groupId, string stageFa, int stageIndex)
    {
        if (_progress.TryGetValue(groupId, out var p))
        {
            p.StageFa = stageFa;
            p.StageIndex = stageIndex;
            p.UpdatedUtc = DateTime.UtcNow;
        }
    }

    public void Complete(Guid groupId, string? errorFa = null)
    {
        if (_progress.TryGetValue(groupId, out var p))
        {
            p.IsRunning = false;
            p.ErrorFa = errorFa;
            if (errorFa is null) p.StageFa = "تکمیل شد";
        }
    }

    /// <summary>ثبت CTS لینک‌شده برای لغو(execution) این job.</summary>
    public void RegisterCancellation(Guid groupId, CancellationTokenSource cts)
        => _cancellations[groupId] = cts;

    /// <summary>لغو اجرا؛ اگر job هنوز از صف برداشته نشده، بی‌اثر است (بی‌خطر).</summary>
    public bool Cancel(Guid groupId)
    {
        if (_cancellations.TryGetValue(groupId, out var cts))
        {
            try { cts.Cancel(); return true; }
            catch (ObjectDisposedException) { return false; }
        }
        return false;
    }

    public void DisposeCancellation(Guid groupId)
    {
        if (_cancellations.TryRemove(groupId, out var cts))
            cts?.Dispose();
    }

    public IReadOnlyList<TimetableJobProgress> Snapshot()
        => _progress.Values.OrderByDescending(p => p.StartedUtc).ToList();
}

/// <summary>
/// Orchestrator مأموریت «تولید هوشمند برنامهٔ هفتگی»:
/// ساخت مسئله از پایگاه‌داده، تحلیل امکان‌پذیری، تولید سه برنامهٔ پیشنهادی
/// با پروفایل‌های وزن متفاوت (موتور CP-SAT)، اعتبارسنجی مستقل، تأیید و
/// انتشار یک‌کلیکی به ScheduleSlot (بندهای ۵، ۶، ۷، ۱۱، ۱۴ مأموریت).
/// </summary>
public class TimetablePlanningService(
    SchoolYarDbContext db,
    TimetableJobQueue queue,
    TimetableJobStore store,
    IMessageService messageService,
    IAuditService auditService,
    IConfiguration configuration,
    ILogger<TimetablePlanningService> logger)
{
    /// <summary>پروفایل‌های وزن سه‌گانهٔ برنامه‌های پیشنهادی (هم‌راستا با موتور).</summary>
    public static readonly (string Name, SoftConstraintWeights Weights)[] Profiles =
    [
        ("A — کیفیت آموزشی", PlanProfiles.EducationQuality),
        ("B — رضایت و بهره‌وری معلمان", PlanProfiles.TeacherSatisfaction),
        ("C — استفادهٔ بهینه از منابع", PlanProfiles.ResourceEfficiency),
    ];

    private int SolveSeconds => Math.Clamp(configuration.GetValue<int?>("Timetable:SolveSeconds") ?? 60, 5, 600);
    private int NumWorkers => Math.Clamp(configuration.GetValue<int?>("Timetable:NumWorkers") ?? 4, 1, 16);
    private int PeriodsPerDay => Math.Clamp(
        configuration.GetValue<int?>("Timetable:PeriodsPerDay") ?? TimetableConstants.DefaultPeriodsPerDay,
        1, TimetableConstants.MaxPeriodsPerDay);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // فارسی خوانا در JSON
    };

    // ===================== ساخت مسئله از پایگاه‌داده =====================

    /// <summary>
    /// نگاشت دادهٔ واقعی مدرسه به TimetableProblem.
    /// IgnoreQueryFilters عمداً استفاده می‌شود چون job پس‌زمینه هویت HTTP ندارد
    /// و فیلتر سراسری مدرسه باید صریح و با schoolId اعمال گردد.
    /// </summary>
    public async Task<TimetableProblem> BuildProblemAsync(
        Guid schoolId, Guid academicYearId, CancellationToken ct = default)
    {
        var classrooms = await db.Classrooms.IgnoreQueryFilters()
            .Where(c => c.SchoolId == schoolId && c.AcademicYearId == academicYearId && c.IsActive && !c.IsDeleted)
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name)
            .Select(c => new { c.Id, c.Name })
            .ToListAsync(ct);
        var classroomIds = classrooms.Select(c => c.Id).ToList();

        var subjects = await db.Subjects.IgnoreQueryFilters()
            .Where(s => s.SchoolId == schoolId && s.IsActive && !s.IsDeleted)
            .OrderBy(s => s.Name)
            .Select(s => new { s.Id, s.Name, s.WeeklyHours, s.IsHeavy, s.MorningPreferred })
            .ToListAsync(ct);

        var teachers = await db.StaffMembers.IgnoreQueryFilters()
            .Where(s => s.SchoolId == schoolId && s.IsActive && !s.IsDeleted && s.Position == StaffPosition.Teacher)
            .OrderBy(s => s.FirstName).ThenBy(s => s.LastName)
            .Select(s => new { s.Id, s.FirstName, s.LastName, s.MaxTeachingPeriods })
            .ToListAsync(ct);

        var quals = await db.TeacherQualifications.IgnoreQueryFilters()
            .Where(q => q.SchoolId == schoolId && !q.IsDeleted)
            .Select(q => new { q.StaffMemberId, q.SubjectId })
            .ToListAsync(ct);
        var unavail = await db.TeacherAvailabilities.IgnoreQueryFilters()
            .Where(a => a.SchoolId == schoolId && !a.IsDeleted)
            .Select(a => new { a.StaffMemberId, a.DayOfWeek, a.PeriodIndex })
            .ToListAsync(ct);
        var prefs = await db.TeacherPreferences.IgnoreQueryFilters()
            .Where(p => p.SchoolId == schoolId && !p.IsDeleted && p.Weight > 0)
            .Select(p => new { p.StaffMemberId, p.SubjectId, p.Weight })
            .ToListAsync(ct);

        // برنامهٔ فعلی به‌عنوان PreviousPlan: warm-start + پاداش تداوم معلم (S7)
        var prevSlots = await db.ScheduleSlots.IgnoreQueryFilters()
            .Where(s => s.SchoolId == schoolId && !s.IsDeleted && classroomIds.Contains(s.ClassroomId))
            .Select(s => new { s.ClassroomId, s.SubjectId, s.TeacherStaffId, s.DayOfWeek, s.PeriodIndex })
            .ToListAsync(ct);

        var hoursBySubject = subjects.ToDictionary(s => s.Id, s => Math.Max(0, s.WeeklyHours));
        return new TimetableProblem
        {
            SchoolDays = TimetableConstants.IranianSchoolDays.ToList(),
            PeriodsPerDay = PeriodsPerDay,
            Classrooms = classrooms.Select(c => new ClassroomInput
            {
                Id = c.Id,
                Name = c.Name,
                // v1: ساعات هفتگی دروس school-wide است؛ همهٔ کلاس‌های سال همان الگو را دارند
                RequiredHours = hoursBySubject,
            }).ToList(),
            Subjects = subjects.Select(s => new SubjectInput
            {
                Id = s.Id,
                Name = s.Name,
                IsHeavy = s.IsHeavy,
                MorningPreferred = s.MorningPreferred,
            }).ToList(),
            Teachers = teachers.Select(t => new TeacherInput
            {
                Id = t.Id,
                Name = t.FirstName + " " + t.LastName,
                QualifiedSubjectIds = quals.Where(q => q.StaffMemberId == t.Id).Select(q => q.SubjectId).ToHashSet(),
                MaxWeeklyPeriods = t.MaxTeachingPeriods ?? TimetableConstants.DefaultMaxTeachingWeeklyPeriods,
                UnavailableSlots = unavail
                    .Where(a => a.StaffMemberId == t.Id)
                    .Select(a => (a.DayOfWeek, a.PeriodIndex)).ToHashSet(),
                PreferenceWeights = prefs.Where(p => p.StaffMemberId == t.Id)
                    .GroupBy(p => p.SubjectId)
                    .ToDictionary(g => g.Key, g => g.Sum(x => x.Weight)),
            }).ToList(),
            PreviousPlan = prevSlots.Select(s => new PreviousSlot
            {
                ClassroomId = s.ClassroomId,
                SubjectId = s.SubjectId,
                TeacherId = s.TeacherStaffId,
                DayOfWeek = s.DayOfWeek,
                PeriodIndex = s.PeriodIndex,
            }).ToList(),
            TimeLimitSeconds = SolveSeconds,
            NumWorkers = NumWorkers,
        };
    }

    /// <summary>تحلیل امکان‌پذیری پیش از تولید (گزارش فارسی با علت و راهکار).</summary>
    public async Task<FeasibilityReport> AnalyzeAsync(Guid schoolId, Guid academicYearId, CancellationToken ct = default)
    {
        var problem = await BuildProblemAsync(schoolId, academicYearId, ct);
        return FeasibilityAnalyzer.Analyze(problem);
    }

    /// <summary>سیاست مدرسه (Phase 2) در صورت وجود روی مسئله اعمال می‌شود (سیاست سخت + جریمه‌های نرم وزن‌ها).</summary>
    public async Task<TimetableProblem> ApplyPolicyAsync(Guid schoolId, TimetableProblem problem, CancellationToken ct)
    {
        var policy = await db.SchoolTimetablePolicies.IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.SchoolId == schoolId && !p.IsDeleted, ct);
        if (policy is null) return problem;
        var withIdle = problem with
        {
            IdlePolicy = new StudentIdlePolicy
            {
                NoIntermediateGaps = policy.NoIntermediateGaps,
                StartFromFirstPeriod = policy.StartFromFirstPeriod,
                MaxPeriodsPerDay = policy.MaxPeriodsPerDay,
                MinPeriodsPerDay = policy.MinPeriodsPerDay,
                BalancedDailyHours = policy.BalancedDailyHours,
                NoSinglePeriodDays = policy.NoSinglePeriodDays,
                BreakPeriods = policy.BreakPeriodsCsv
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(p => int.TryParse(p, out var v) ? v : 0)
                    .Where(v => v is > 0 and <= 8)
                    .ToHashSet(),
            },
        };
        return withIdle with
        {
            Weights = new SoftConstraintWeights
            {
                TeacherIdleGap = withIdle.Weights.TeacherIdleGap,
                SameDaySubjectCluster = withIdle.Weights.SameDaySubjectCluster,
                HeavySubjectCluster = withIdle.Weights.HeavySubjectCluster,
                MorningPreferred = withIdle.Weights.MorningPreferred,
                LastPeriodFatigue = withIdle.Weights.LastPeriodFatigue,
                TeacherPreference = withIdle.Weights.TeacherPreference,
                TeacherContinuity = withIdle.Weights.TeacherContinuity,
                PreviousSlotRetention = withIdle.Weights.PreviousSlotRetention,
                UncoveredSlotPenalty = withIdle.Weights.UncoveredSlotPenalty,
                SoftGapPenalty = policy.SoftGapPenalty ?? withIdle.Weights.SoftGapPenalty,
                DailyBalancePenalty = policy.DailyBalancePenalty ?? withIdle.Weights.DailyBalancePenalty,
                SinglePeriodDayPenalty = policy.SinglePeriodDayPenalty ?? withIdle.Weights.SinglePeriodDayPenalty,
                OvertimePenalty = withIdle.Weights.OvertimePenalty,
            },
        };
    }

    // ===================== صف و اجرای تولید =====================

    /// <summary>
    /// ثبت سه برنامهٔ پیشنهادی (پروفایل A/B/C) در وضعیت «در صف» و ارسال به job پس‌زمینه.
    /// اگر مانع قطعی امکان‌پذیری وجود داشته باشد، برنامه‌ها ساخته نمی‌شوند و گزارش برمی‌گردد.
    /// </summary>
    public async Task<(Guid GroupId, FeasibilityReport Report)> EnqueueGenerationAsync(
        Guid schoolId, Guid academicYearId, Guid? requestedByUserId, CancellationToken ct = default)
    {
        var problem = await BuildProblemAsync(schoolId, academicYearId, ct);
        var report = FeasibilityAnalyzer.Analyze(problem);
        if (report.HasBlockingErrors)
            return (Guid.Empty, report);

        var year = await db.AcademicYears.IgnoreQueryFilters()
            .FirstOrDefaultAsync(y => y.Id == academicYearId && y.SchoolId == schoolId, ct);
        var groupId = Guid.NewGuid();
        foreach (var (name, weights) in Profiles)
        {
            db.TimetablePlans.Add(new TimetablePlan
            {
                SchoolId = schoolId,
                AcademicYearId = academicYearId,
                GroupId = groupId,
                Title = $"برنامهٔ هوشمند {year?.Title} — {name}",
                ProfileNameFa = name,
                Status = TimetablePlanStatus.Queued,
                WeightsJson = JsonSerializer.Serialize(weights, JsonOptions),
            });
        }
        await db.SaveChangesAsync(ct);
        await auditService.LogAsync(nameof(TimetablePlan), groupId.ToString(), AuditAction.Create,
            summaryFa: "درخواست تولید هوشمند برنامهٔ هفتگی ثبت شد.", schoolId: schoolId);

        store.Register(groupId, schoolId);
        await queue.EnqueueAsync(new TimetableJobRequest(groupId, schoolId, academicYearId, requestedByUserId), ct);
        return (groupId, report);
    }

    /// <summary>
    /// حلقهٔ worker: هر درخواست را به‌ترتیب اجرا می‌کند (تک‌نفره تا CPU اشباع نشود).
    /// پیشرفت هر مرحله در store ثبت می‌شود تا UI با poll نشان دهد.
    /// </summary>
    public async Task RunJobAsync(TimetableJobRequest request, CancellationToken ct)
    {
        var groupId = request.GroupId;
        try
        {
            store.Update(groupId, "ساخت مسئله از پایگاه‌داده…", 1);
            var problem = await BuildProblemAsync(request.SchoolId, request.AcademicYearId, ct);

            // سیاست زنگ خالی و ریتم روزانهٔ مدرسه (Phase 2) — از SchoolTimetablePolicies
            problem = await ApplyPolicyAsync(request.SchoolId, problem, ct);

            store.Update(groupId, "حل با موتور CP-SAT — برنامه‌های پیشنهادی A/B/C…", 2);
            var plans = await db.TimetablePlans.IgnoreQueryFilters()
                .Where(p => p.GroupId == groupId && p.SchoolId == request.SchoolId)
                .OrderBy(p => p.ProfileNameFa)
                .ToListAsync(ct);
            foreach (var plan in plans)
                plan.Status = TimetablePlanStatus.Solving;
            await db.SaveChangesAsync(ct);

            var solutions = CpsatTimetableSolver.GenerateAlternativePlans(problem, ct);
            var distinctCount = CpsatTimetableSolver.CountDistinctPlans(solutions.Select(s => s.Solution).ToList());

            for (int i = 0; i < solutions.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var (profileFa, solution) = solutions[i];
                var plan = plans.FirstOrDefault(p => p.ProfileNameFa == profileFa);
                if (plan is null) continue;
                store.Update(groupId, $"اعتبارسنجی مستقل و ذخیرهٔ برنامهٔ {profileFa}…", 3 + i);
                PersistSolution(plan, problem, solution, distinctCount);
            }
            await db.SaveChangesAsync(ct);

            var generated = plans.Count(p => p.Status == TimetablePlanStatus.Generated);
            store.Update(groupId, generated > 0
                ? $"تکمیل شد — {generated} برنامهٔ پیشنهادی آمادهٔ بررسی است."
                : "تولید ناموفق بود؛ دلایل در فهرست برنامه‌ها ثبت شد.", 6);
            store.Complete(groupId);
        }
        catch (OperationCanceledException)
        {
            await MarkGroupFailedAsync(groupId, "اجرای تولید به درخواست کاربر لغو شد.", ct);
            store.Complete(groupId, "لغو شد");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "خطای غیرمنتظره در job تولید برنامهٔ هوشمند (گروه {GroupId}).", groupId);
            await MarkGroupFailedAsync(groupId, "خطای غیرمنتظره در اجرا؛ جزئیات در پنل خطاها ثبت شد.", ct);
            store.Complete(groupId, "خطا در اجرا");
        }
        finally
        {
            store.DisposeCancellation(groupId);
        }
    }

    /// <summary>ثبت جواب یک پروفایل در ردیف برنامه: متریک‌ها، زنگ‌ها، اعتبارسنجی مستقل.</summary>
    private void PersistSolution(TimetablePlan plan, TimetableProblem problem, TimetableSolution solution, int distinctCount)
    {
        plan.ObjectiveValue = solution.HasSolution ? solution.ObjectiveValue : null;
        plan.BestBound = solution.BestBound;
        plan.SolveDurationSeconds = solution.SolveDuration.TotalSeconds;
        plan.FirstSolutionAtSeconds = solution.FirstSolutionAtSeconds;
        plan.SolutionsFound = solution.SolutionsFound;
        plan.SoftBreakdownJson = JsonSerializer.Serialize(solution.SoftBreakdown, JsonOptions);
        var notes = solution.SolverNotes.ToList();
        if (distinctCount == 1 && solution.HasSolution)
            notes.Add("هر سه برنامهٔ پیشنهادی یکسان شدند؛ محدودیت‌های فعلی اجازهٔ تنوع نداده‌اند.");
        plan.SolverNotesJson = JsonSerializer.Serialize(notes, JsonOptions);

        var violations = solution.HasSolution
            ? IndependentValidator.Validate(problem, solution)
            : [];
        plan.ValidationViolationsJson = JsonSerializer.Serialize(violations, JsonOptions);

        if (!solution.HasSolution)
        {
            plan.Status = TimetablePlanStatus.Failed;
            plan.FailureReasonFa = solution.FailureStage switch
            {
                // پیش‌بررسی کسری ظرفیت قطعی — solver اجرا نشده (ثبت جدا از وضعیت solver)
                SolveFailureStage.Precheck =>
                    "کسری ظرفیت در پیش‌بررسی قطعی تشخیص داده شد؛ solver اجرا نشد. جزئیات در یادداشت‌ها و گزارش امکان‌پذیری.",
                SolveFailureStage.InputValidation =>
                    "ورودی مسئله نامعتبر بود؛ یادداشت‌های solver را ببینید.",
                _ => solution.Status switch
                {
                    SolveStatus.Infeasible => "مسئله با محدودیت‌های فعلی ناممکن است (اثبات قطعی solver). گزارش امکان‌پذیری را ببینید.",
                    SolveStatus.ModelInvalid => "ورودی مسئله نامعتبر بود؛ یادداشت‌های solver را ببینید.",
                    SolveStatus.Cancelled => "اجرا لغو شد.",
                    _ => "در زمان مجاز جوابی یافت نشد. زمان حل را افزایش دهید یا محدودیت‌ها را کاهش دهید.",
                },
            };
            return;
        }

        if (violations.Count > 0)
        {
            // اعتبارسنجی مستقل جواب solver را رد می‌کند — صداقت قبل از خوش‌بینی
            plan.Status = TimetablePlanStatus.Failed;
            plan.FailureReasonFa = $"اعتبارسنجی مستقل {violations.Count} نقض محدودیت سخت یافت؛ برنامه منتشر نشد.";
            return;
        }

        plan.Status = TimetablePlanStatus.Generated;

        // زنگ‌های برنامه (در بازتولید، ردیف‌های قبلی پاک می‌شوند)
        var oldEntries = db.TimetablePlanEntries.IgnoreQueryFilters()
            .Where(e => e.PlanId == plan.Id && !e.IsDeleted);
        db.TimetablePlanEntries.RemoveRange(oldEntries);
        foreach (var slot in solution.Slots)
        {
            db.TimetablePlanEntries.Add(new TimetablePlanEntry
            {
                SchoolId = plan.SchoolId,
                PlanId = plan.Id,
                ClassroomId = slot.ClassroomId,
                SubjectId = slot.SubjectId,
                TeacherStaffId = slot.TeacherId == Guid.Empty ? null : slot.TeacherId,
                DayOfWeek = slot.DayOfWeek,
                PeriodIndex = slot.PeriodIndex,
            });
        }
    }

    private async Task MarkGroupFailedAsync(Guid groupId, string reasonFa, CancellationToken ct)
    {
        try
        {
            var plans = await db.TimetablePlans.IgnoreQueryFilters()
                .Where(p => p.GroupId == groupId &&
                    (p.Status == TimetablePlanStatus.Queued || p.Status == TimetablePlanStatus.Solving))
                .ToListAsync(ct);
            foreach (var plan in plans)
            {
                plan.Status = TimetablePlanStatus.Failed;
                plan.FailureReasonFa = reasonFa;
            }
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "ثبت وضعیت شکست برای گروه {GroupId} ناموفق بود.", groupId);
        }
    }

    // ===================== تأیید و انتشار =====================

    /// <summary>تأیید یک برنامهٔ تولیدشده برای انتشار (گذر Generated ← Approved).</summary>
    public async Task<bool> ApproveAsync(Guid planId, Guid schoolId)
    {
        var plan = await db.TimetablePlans.IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.Id == planId && p.SchoolId == schoolId && !p.IsDeleted);
        if (plan is null || plan.Status != TimetablePlanStatus.Generated)
            return false;
        var hasEntries = await db.TimetablePlanEntries.IgnoreQueryFilters()
            .AnyAsync(e => e.PlanId == planId && !e.IsDeleted);
        if (!hasEntries) return false;
        // رد کردن صریح: پیش از تأیید، اعتبارسنجی مستقل اجرا می‌شود —
        // هیچ برنامه‌ای بدون تأیید Validator منتشر نمی‌شود (Phase 2 — بخش ۱۰)
        var validation = await ValidateIndependentlyAsync(planId, schoolId);
        if (validation > 0) return false;
        TimetablePlanRules.AssertTransition(plan.Status, TimetablePlanStatus.Approved);
        plan.Status = TimetablePlanStatus.Approved;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(TimetablePlan), planId.ToString(), AuditAction.Update,
            summaryFa: $"برنامهٔ «{plan.Title}» برای انتشار تأیید شد.", schoolId: schoolId);
        return true;
    }

    /// <summary>
    /// اعتبارسنجی مستقل یک برنامهٔ تولیدشده (برای گارد Approve و مرکز فرماندهی):
    /// زنگ‌های برنامه با ورودی فعلی مسئله بازسازی و با IndependentValidator بررسی می‌شوند.
    /// </summary>
    public async Task<int> ValidateIndependentlyAsync(Guid planId, Guid schoolId, CancellationToken ct = default)
    {
        var plan = await db.TimetablePlans.IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.Id == planId && p.SchoolId == schoolId && !p.IsDeleted, ct);
        if (plan is null) return 0;
        var problem = await BuildProblemAsync(schoolId, plan.AcademicYearId, ct);
        // سیاست مدرسه در اعتبارسنجی اعمال می‌شود (هماهنگ با تولید)
        var policy = await db.SchoolTimetablePolicies.IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.SchoolId == schoolId && !p.IsDeleted, ct);
        if (policy is not null && policy.NoIntermediateGaps)
            problem = problem with { IdlePolicy = StudentIdlePolicy.DemoSchool };

        var entries = await db.TimetablePlanEntries.IgnoreQueryFilters()
            .Where(e => e.PlanId == planId && !e.IsDeleted)
            .ToListAsync(ct);
        var solution = new TimetableSolution
        {
            Status = SolveStatus.Optimal,
            Slots = entries.Select(e => new SlotAssignment
            {
                ClassroomId = e.ClassroomId,
                ClassroomName = problem.Classrooms.FirstOrDefault(c => c.Id == e.ClassroomId)?.Name ?? string.Empty,
                SubjectId = e.SubjectId,
                SubjectName = problem.Subjects.FirstOrDefault(s => s.Id == e.SubjectId)?.Name ?? string.Empty,
                TeacherId = e.TeacherStaffId ?? Guid.Empty,
                TeacherName = string.Empty,
                DayOfWeek = e.DayOfWeek,
                PeriodIndex = e.PeriodIndex,
            }).ToList(),
            UncoveredPairs = [],
        };
        var violations = IndependentValidator.Validate(problem, solution, allowUncovered: false);
        return violations.Count;
    }

    /// <summary>
    /// انتشار یک‌کلیکی: زنگ‌های ScheduleSlots کلاس‌های برنامه با زنگ‌های آن جایگزین می‌شوند
    /// (در یک تراکنش؛ ردیف‌های قبلی soft-delete می‌شوند). برنامهٔ Published قبلی همان سال
    /// بایگانی و به آموزش‌دهندگان دارای زنگ پیام داخلی ارسال می‌شود (بند ۷).
    /// </summary>
    public async Task<(bool Ok, string MessageFa)> PublishAsync(Guid planId, Guid schoolId)
    {
        var plan = await db.TimetablePlans.IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.Id == planId && p.SchoolId == schoolId && !p.IsDeleted);
        if (plan is null) return (false, "برنامه یافت نشد.");
        if (plan.Status != TimetablePlanStatus.Approved)
            return (false, $"فقط برنامهٔ «تأیید شده» قابل انتشار است (وضعیت فعلی: {TimetablePlanRules.StatusFa(plan.Status)}).");

        var entries = await db.TimetablePlanEntries.IgnoreQueryFilters()
            .Where(e => e.PlanId == planId && !e.IsDeleted)
            .ToListAsync();
        if (entries.Count == 0) return (false, "این برنامه هیچ زنگی ندارد؛ قابل انتشار نیست.");

        var classroomIds = entries.Select(e => e.ClassroomId).Distinct().ToList();

        await using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            // ۱) بایگانی برنامهٔ منتشرشدهٔ قبلی همان سال
            var previous = await db.TimetablePlans.IgnoreQueryFilters()
                .Where(p => p.SchoolId == schoolId && p.AcademicYearId == plan.AcademicYearId
                    && p.Status == TimetablePlanStatus.Published && p.Id != planId)
                .ToListAsync();
            foreach (var old in previous)
            {
                TimetablePlanRules.AssertTransition(old.Status, TimetablePlanStatus.Archived);
                old.Status = TimetablePlanStatus.Archived;
            }

            // ۲) جایگزینی زنگ‌های فعال کلاس‌ها (ردیف‌های قبلی soft-delete می‌شوند)
            var existing = await db.ScheduleSlots.IgnoreQueryFilters()
                .Where(s => s.SchoolId == schoolId && classroomIds.Contains(s.ClassroomId) && !s.IsDeleted)
                .ToListAsync();
            db.ScheduleSlots.RemoveRange(existing);

            foreach (var e in entries)
            {
                db.ScheduleSlots.Add(new ScheduleSlot
                {
                    SchoolId = schoolId,
                    ClassroomId = e.ClassroomId,
                    SubjectId = e.SubjectId,
                    TeacherStaffId = e.TeacherStaffId,
                    DayOfWeek = e.DayOfWeek,
                    PeriodIndex = e.PeriodIndex,
                });
            }

            TimetablePlanRules.AssertTransition(plan.Status, TimetablePlanStatus.Published);
            plan.Status = TimetablePlanStatus.Published;
            plan.PublishedAt = DateTime.UtcNow;
            plan.PublishedSlotCount = entries.Count;
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return (false, "تداخل هم‌زمانی: برنامه حین انتشار تغییر کرده است. صفحه را تازه‌سازی کنید.");
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }

        await auditService.LogAsync(nameof(TimetablePlan), planId.ToString(), AuditAction.Update,
            summaryFa: $"برنامهٔ «{plan.Title}» منتشر شد؛ {entries.Count} زنگ جایگزین شد.", schoolId: schoolId);

        // ۳) اطلاع‌رسانی به آموزش‌دهندگان دارای زنگ در این برنامه (dedupe به‌ازای هر گیرنده)
        var teacherStaffIds = entries.Where(e => e.TeacherStaffId is not null)
            .Select(e => e.TeacherStaffId!.Value).Distinct().ToList();
        var recipientUserIds = await db.StaffMembers.IgnoreQueryFilters()
            .Where(s => teacherStaffIds.Contains(s.Id) && s.UserId != null && !s.IsDeleted)
            .Select(s => s.UserId!.Value).Distinct().ToListAsync();
        foreach (var recipient in recipientUserIds)
        {
            await messageService.SendAsync(schoolId, recipient,
                "برنامهٔ هفتگی جدید منتشر شد",
                $"برنامهٔ هفتگی هوشمند «{plan.Title}» منتشر شد. زنگ‌های تدریس شما در «برنامه هفتگی» و «پنل من» قابل مشاهده است.",
                MessageType.System, linkUrl: "/Schedules",
                dedupeKey: $"timetable-publish-{plan.Id:N}-{recipient:N}");
        }
        return (true, $"برنامه منتشر شد؛ {entries.Count} زنگ در برنامهٔ هفتگی جایگزین شد.");
    }

    // ===================== لغو و بازیابی =====================

    /// <summary>لغو یک job در صف/در حال حل (بند ۱۱: Progress/Cancel).</summary>
    public async Task<bool> CancelAsync(Guid groupId, Guid schoolId)
    {
        var cancelledJob = store.Cancel(groupId);
        var plans = await db.TimetablePlans.IgnoreQueryFilters()
            .Where(p => p.GroupId == groupId && p.SchoolId == schoolId && !p.IsDeleted
                && (p.Status == TimetablePlanStatus.Queued || p.Status == TimetablePlanStatus.Solving))
            .ToListAsync();
        foreach (var plan in plans)
        {
            plan.Status = TimetablePlanStatus.Cancelled;
            plan.FailureReasonFa = "به درخواست کاربر لغو شد.";
        }
        if (plans.Count > 0)
        {
            await db.SaveChangesAsync();
            await auditService.LogAsync(nameof(TimetablePlan), groupId.ToString(), AuditAction.Update,
                summaryFa: "اجرای تولید برنامه لغو شد.", schoolId: schoolId);
        }
        return cancelledJob || plans.Count > 0;
    }

    /// <summary>
    /// بازیابی startup: برنامه‌های بلوکه‌مانده در Queued/Solving (بقایای اجرای قبلی سرور)
    /// به Failed منتقل می‌شوند تا UI هرگز در حالت «در حال حل» جاودانه نماند.
    /// </summary>
    public async Task RecoverStaleJobsAsync()
    {
        var stale = await db.TimetablePlans.IgnoreQueryFilters()
            .Where(p => !p.IsDeleted &&
                (p.Status == TimetablePlanStatus.Queued || p.Status == TimetablePlanStatus.Solving))
            .ToListAsync();
        if (stale.Count == 0) return;
        foreach (var plan in stale)
        {
            plan.Status = TimetablePlanStatus.Failed;
            plan.FailureReasonFa = "اجرا با راه‌اندازی مجدد سرور قطع شد؛ دوباره تلاش کنید.";
        }
        await db.SaveChangesAsync();
        logger.LogWarning("{Count} برنامهٔ هوشمند بلوکه‌مانده به وضعیت «ناموفق» بازیابی شد.", stale.Count);
    }
}