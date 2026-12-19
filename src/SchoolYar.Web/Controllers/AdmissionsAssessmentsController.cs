using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Domain.Services;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Identity;
using SchoolYar.Infrastructure.Services;
using SchoolYar.Web.Security;
using SchoolYar.Web.Services;
using SchoolYar.Web.ViewModels;

namespace SchoolYar.Web.Controllers;

/// <summary>
/// میز کار ارزیابی، مصاحبه و آزمون ورودی پذیرش (Phase 7.1.4). دسترسی بر اساس مدرسه/نقش/مجوز کنترل می‌شود؛
/// داده‌ها فقط از طریق شناسهٔ درخواستِ متعلق به همین مدرسه قابل مشاهده‌اند (جلوگیری از IDOR).
/// </summary>
[Authorize]
[Route("Admissions/Assessments")]
public class AdmissionsAssessmentsController(
    SchoolYarDbContext db,
    IAuditService auditService,
    UserManager<ApplicationUser> userManager,
    IAdmissionAssessmentService assessment,
    ICalendarSyncService calendarSync,
    IPdfReportService pdfReportService,
    IPermissionEvaluator permissionEvaluator,
    IFileStorage fileStorage) : Controller
{
    private Guid SchoolId => Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : Guid.Empty;
    private Guid? UserId() => Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    private static readonly string[] GradeNames = { "اول", "دوم", "سوم", "چهارم", "پنجم", "ششم", "هفتم", "هشتم", "نهم", "دهم", "یازدهم", "دوازدهم" };
    private static string GradeFa(int grade) => grade is >= 1 and <= 12 ? "پایه " + GradeNames[grade - 1] : (grade > 0 ? "پایه " + grade : "—");

    private async Task<HashSet<string>> PermsAsync()
    {
        var uid = UserId();
        if (uid is null) return [];
        return await permissionEvaluator.GetEffectivePermissionsAsync(uid.Value, User.FindFirst("active_role")?.Value ?? "");
    }
    private static string InitialsOf(string first, string last)
    {
        var f = (first ?? "").Trim(); var l = (last ?? "").Trim();
        return f.Length > 0 ? f.Substring(0, 1) : (l.Length > 0 ? l.Substring(0, 1) : "؟");
    }
    private string? PhotoUrlFor(DocumentOwnerType ownerType, Guid ownerId) =>
        Url.Action("Photo", "Files", new { ownerType, ownerId, thumb = true });

    // بررسی تعلق درخواست به مدرسهٔ جاری (جلوگیری از دسترسی با تغییر شناسهٔ URL)
    private async Task<AdmissionRequest?> LoadOwnedRequestAsync(Guid requestId)
    {
        var sid = SchoolId;
        if (sid == Guid.Empty) return null;
        return await db.AdmissionRequests.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == requestId && a.SchoolId == sid && !a.IsDeleted);
    }

    /// <summary>میز کار ارزیابی پذیرش (Phase 7.1.4 §3) — کارت‌های آماری لینک‌شده + فیلتر + جدول از دادهٔ واقعی.</summary>
    [HttpGet("")]
    [HasPermission(Permissions.AdmissionAssessmentView)]
    public async Task<IActionResult> Index(Guid? yearId, int? grade, string? stageType, Guid? evaluator, string? status,
        DateTime? from, DateTime? to, string? q, string? sortBy, bool sortDesc, int page = 1, int pageSize = 25, string card = "")
    {
        var sid = SchoolId;
        if (sid == Guid.Empty) return View(new AssessmentDashboardViewModel());
        var yid = yearId ?? await AcademicYearContext.ResolveDisplayYearAsync(Request.Cookies, sid, db);
        pageSize = PagedListViewModel<AssessmentRow>.AllowedPageSizes.Contains(pageSize) ? pageSize : 25;
        page = Math.Max(1, page);
        var model = new AssessmentDashboardViewModel
        {
            SelectedYearId = yid, SelectedGrade = grade, SelectedStageType = stageType, SelectedEvaluator = evaluator,
            SelectedStatus = status, Search = q, From = from, To = to, SortBy = sortBy ?? "", SortDescending = sortDesc,
            Page = page, PageSize = pageSize,
        };
        model.YearOptions = await db.AcademicYears.Where(y => y.SchoolId == sid).OrderByDescending(y => y.StartJalaliYear)
            .Select(y => new SelectListItem(y.Title, y.Id.ToString(), y.Id == yid)).ToListAsync();
        model.StageTypeOptions = Enum.GetValues<AdmissionAssessmentStageType>()
            .Select(t => new SelectListItem(AdmissionAssessmentRules.ToFa(t), ((int)t).ToString())).ToList();
        if (yid is not Guid y) return View(model);

        model.HasPolicyForYear = await db.AdmissionAssessmentPolicies.IgnoreQueryFilters().AsNoTracking()
            .AnyAsync(p => p.SchoolId == sid && p.AcademicYearId == y && p.IsActive && !p.IsDeleted);

        var reqQuery = db.AdmissionRequests.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.SchoolId == sid && a.AcademicYearId == y && !a.IsDeleted);
        if (grade is int g) reqQuery = reqQuery.Where(a => a.DesiredGrade == g);
        var requests = await reqQuery.OrderBy(a => a.ApplicantFirstName).ToListAsync();
        model.TotalApplicants = requests.Count;
        model.Grades = requests.Select(r => r.DesiredGrade).Where(x => x > 0).Distinct().OrderBy(x => x).ToList();

        var reqIds = requests.Select(r => r.Id).ToList();
        var todayStart = DateTime.UtcNow.Date; var todayEnd = todayStart.AddDays(1);
        var sessions = reqIds.Count == 0 ? [] : await db.AdmissionInterviewSessions.IgnoreQueryFilters().AsNoTracking()
            .Where(s => reqIds.Contains(s.AdmissionRequestId) && !s.IsDeleted).ToListAsync();
        var decidedIds = reqIds.Count == 0 ? new HashSet<Guid>() : await db.AdmissionDecisions.IgnoreQueryFilters().AsNoTracking()
            .Where(d => reqIds.Contains(d.AdmissionRequestId) && !d.IsDeleted).Select(d => d.AdmissionRequestId).ToHashSetAsync();
        var upcomingExams = await db.AdmissionEntranceExams.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.SchoolId == sid && e.ExamAtUtc >= DateTime.UtcNow && !e.IsDeleted).CountAsync();

        var interviewerIds = sessions.Select(s => s.InterviewerUserId).Where(i => i.HasValue).Select(i => i!.Value).Distinct().ToList();
        if (interviewerIds.Count > 0)
        {
            var evUsers = await userManager.Users.AsNoTracking().Where(u => interviewerIds.Contains(u.Id))
                .Select(u => new { u.Id, u.FirstName, u.LastName }).ToListAsync();
            model.EvaluatorOptions = evUsers.OrderBy(u => u.FirstName)
                .Select(u => new SelectListItem((u.FirstName + " " + u.LastName).Trim(), u.Id.ToString(), u.Id == evaluator)).ToList();
        }

        var rows = new List<AssessmentRow>();
        var rowStageTypes = new Dictionary<Guid, HashSet<AdmissionAssessmentStageType>>();
        foreach (var req in requests)
        {
            var score = await assessment.ComputeAssessmentAsync(req);
            var nextInterview = sessions.FirstOrDefault(s => s.AdmissionRequestId == req.Id && s.ScheduledAtUtc is not null
                && s.Status is AdmissionInterviewStatus.Scheduled or AdmissionInterviewStatus.Confirmed);
            string statusFa, statusClass, nextActionFa;
            if (!score.HasPolicy) { statusFa = "بدون سیاست"; statusClass = "status-muted"; nextActionFa = "مشاهده"; }
            else if (!score.IsComplete) { statusFa = "ارزیابی ناقص"; statusClass = "status-danger"; nextActionFa = "تکمیل ارزیابی"; }
            else if (decidedIds.Contains(req.Id)) { statusFa = "تصمیم ثبت شده"; statusClass = "status-info"; nextActionFa = "مشاهده"; }
            else { statusFa = "آماده تصمیم‌گیری"; statusClass = "status-active"; nextActionFa = "ثبت تصمیم"; }
            rowStageTypes[req.Id] = score.Stages.Select(s => s.StageType).ToHashSet();
            rows.Add(new AssessmentRow
            {
                AdmissionRequestId = req.Id,
                ApplicantName = req.ApplicantFirstName + " " + req.ApplicantLastName,
                TrackingCode = string.IsNullOrWhiteSpace(req.TrackingCode) ? "—" : req.TrackingCode,
                PhotoUrl = string.IsNullOrEmpty(req.PhotoPath) ? null : PhotoUrlFor(DocumentOwnerType.AdmissionRequest, req.Id),
                Initials = InitialsOf(req.ApplicantFirstName, req.ApplicantLastName),
                GradeLevel = req.DesiredGrade, GradeFa = GradeFa(req.DesiredGrade),
                AssessmentTypeFa = score.Stages.Count > 0 ? string.Join("، ", score.Stages.Select(s => AdmissionAssessmentRules.ToFa(s.StageType)).Distinct()) : "—",
                NextEventJalali = nextInterview?.ScheduledAtUtc is DateTime ne ? PersianDateHelper.ToJalaliDateTimeString(ne) : null,
                EvaluatorName = nextInterview?.InterviewerUserId is Guid iv ? model.EvaluatorOptions.FirstOrDefault(o => o.Value == iv.ToString())?.Text : null,
                StatusFa = statusFa, StatusClass = statusClass,
                ScorePercent = score.HasPolicy && score.IsComplete ? score.TotalPercent : null,
                NextActionFa = nextActionFa,
                NextActionUrl = Url.Action("Details", "Admissions", new { id = req.Id, tab = "assessment" })!,
                HasPolicy = score.HasPolicy, IsComplete = score.IsComplete,
                HasAnyResult = score.Stages.Any(s => s.HasResult || s.IsExempt),
            });
        }
        IEnumerable<AssessmentRow> filtered = card switch
        {
            "awaiting" => rows.Where(r => r.HasPolicy && !r.IsComplete && !r.HasAnyResult),
            "incomplete" => rows.Where(r => r.HasPolicy && !r.IsComplete && r.HasAnyResult),
            "readyDecision" => rows.Where(r => r.HasPolicy && r.IsComplete && !decidedIds.Contains(r.AdmissionRequestId)),
            "completed" => rows.Where(r => r.HasPolicy && r.IsComplete),
            "todayInterviews" => rows.Where(r => sessions.Any(s => s.AdmissionRequestId == r.AdmissionRequestId && s.ScheduledAtUtc >= todayStart && s.ScheduledAtUtc < todayEnd)),
            _ => rows,
        };
        if (!string.IsNullOrWhiteSpace(status)) filtered = filtered.Where(r => r.StatusFa == status);
        if (!string.IsNullOrWhiteSpace(stageType) && int.TryParse(stageType, out var stInt))
        { var st = (AdmissionAssessmentStageType)stInt; filtered = filtered.Where(r => rowStageTypes.GetValueOrDefault(r.AdmissionRequestId, []).Contains(st)); }
        if (evaluator is Guid ev) filtered = filtered.Where(r => sessions.Any(s => s.AdmissionRequestId == r.AdmissionRequestId && s.InterviewerUserId == ev));
        if (from is not null || to is not null)
            filtered = filtered.Where(r => sessions.Any(s => s.AdmissionRequestId == r.AdmissionRequestId && s.ScheduledAtUtc is DateTime sd && (from == null || sd >= from.Value) && (to == null || sd <= to.Value)));
        if (!string.IsNullOrWhiteSpace(q))
        { var ql = q.Trim().ToLower(); filtered = filtered.Where(r => r.ApplicantName.ToLower().Contains(ql) || r.TrackingCode.ToLower().Contains(ql)); }

        filtered = (sortBy ?? "") switch
        {
            "name" => sortDesc ? filtered.OrderByDescending(r => r.ApplicantName) : filtered.OrderBy(r => r.ApplicantName),
            "grade" => sortDesc ? filtered.OrderByDescending(r => r.GradeLevel) : filtered.OrderBy(r => r.GradeLevel),
            "score" => sortDesc ? filtered.OrderByDescending(r => r.ScorePercent ?? -1) : filtered.OrderBy(r => r.ScorePercent ?? -1),
            _ => filtered.OrderBy(r => r.ApplicantName),
        };
        model.TotalCount = filtered.Count();
        model.Rows = filtered.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        model.Cards =
        [
            new() { LabelFa = "در انتظار ارزیابی", Count = rows.Count(r => r.HasPolicy && !r.IsComplete && !r.HasAnyResult), FilterKey = "awaiting", ColorClass = "text-warning" },
            new() { LabelFa = "ارزیابی‌های ناقص", Count = rows.Count(r => r.HasPolicy && !r.IsComplete && r.HasAnyResult), FilterKey = "incomplete", ColorClass = "text-danger" },
            new() { LabelFa = "مصاحبه‌های امروز", Count = sessions.Count(s => s.ScheduledAtUtc >= todayStart && s.ScheduledAtUtc < todayEnd && s.Status is AdmissionInterviewStatus.Scheduled or AdmissionInterviewStatus.Confirmed), FilterKey = "todayInterviews", ColorClass = "text-info" },
            new() { LabelFa = "آزمون‌های پیش رو", Count = upcomingExams, FilterKey = "upcomingExams", ColorClass = "text-primary" },
            new() { LabelFa = "آماده تصمیم‌گیری", Count = rows.Count(r => r.HasPolicy && r.IsComplete && !decidedIds.Contains(r.AdmissionRequestId)), FilterKey = "readyDecision", ColorClass = "text-success" },
            new() { LabelFa = "ارزیابی‌های تکمیل‌شده", Count = rows.Count(r => r.HasPolicy && r.IsComplete), FilterKey = "completed", ColorClass = "text-success" },
        ];
        var perms = await PermsAsync();
        model.CanManage = perms.Contains("*") || perms.Contains(Permissions.AdmissionProcess);
        model.CanSchedule = perms.Contains("*") || perms.Contains(Permissions.AdmissionInterviewSchedule);
        model.CanConduct = perms.Contains("*") || perms.Contains(Permissions.AdmissionInterviewConduct);
        model.CanDecide = perms.Contains("*") || perms.Contains(Permissions.AdmissionDecisionMake);
        model.CanPolicy = perms.Contains("*") || perms.Contains(Permissions.AdmissionAssessmentPolicyManage);
        return View(model);
    }

    private async Task LoadPolicyOptionsAsync(Guid sid, AssessmentPolicyEditorViewModel model)
    {
        model.YearOptions = await db.AcademicYears.Where(y => y.SchoolId == sid).OrderByDescending(y => y.StartJalaliYear)
            .Select(y => new SelectListItem(y.Title, y.Id.ToString())).ToListAsync();
        model.PolicyOptions = await db.AdmissionAssessmentPolicies.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.SchoolId == sid && !p.IsDeleted).OrderByDescending(p => p.CreatedAt)
            .Select(p => new SelectListItem(p.TitleFa + " (نسخه " + p.Version + ")", p.Id.ToString())).ToListAsync();
        model.StageTypeOptions = Enum.GetValues<AdmissionAssessmentStageType>()
            .Select(t => new SelectListItem(AdmissionAssessmentRules.ToFa(t), ((int)t).ToString())).ToList();
        // پایه‌ها از ساختار واقعی مدرسه (کلاس‌ها) دریافت می‌شوند
        var grades = await db.Classrooms.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.SchoolId == sid && !c.IsDeleted && c.GradeLevel > 0)
            .Select(c => c.GradeLevel).Distinct().OrderBy(g => g).ToListAsync();
        model.GradeOptions = grades.Select(g => new SelectListItem(GradeFa(g), g.ToString())).ToList();
        model.ApplicationTypeOptions = Enum.GetValues<AdmissionApplicationType>()
            .Select(t => new SelectListItem(AdmissionApplicationTypeRules.ToFa(t), ((int)t).ToString())).ToList();
    }

    /// <summary>ویرایشگر سیاست ارزیابی (Phase 7.1.4 §2) — مراحل و معیارها قابل تنظیم. با copyFrom یک سیاست جدید از روی سیاست موجود کپی می‌شود.</summary>
    [HttpGet("Policy")]
    [HasPermission(Permissions.AdmissionAssessmentPolicyManage)]
    public async Task<IActionResult> Policy(Guid? id, Guid? copyFrom)
    {
        var sid = SchoolId;
        if (sid == Guid.Empty) return View(new AssessmentPolicyEditorViewModel());
        var model = new AssessmentPolicyEditorViewModel();
        await LoadPolicyOptionsAsync(sid, model);
        var loadId = id ?? copyFrom;
        if (loadId is Guid pid)
        {
            var p = await db.AdmissionAssessmentPolicies.IgnoreQueryFilters().AsNoTracking()
                .Include(x => x.Stages).ThenInclude(s => s.Criteria)
                .FirstOrDefaultAsync(x => x.Id == pid && x.SchoolId == sid && !x.IsDeleted);
            if (p is null) return NotFound();
            var isEdit = id is Guid; // ویرایش سیاست موجود، در غیر این صورت کپی در سیاست جدید
            if (isEdit) { model.PolicyId = p.Id; model.Version = p.Version; }
            model.AcademicYearId = p.AcademicYearId; model.GradeLevel = p.GradeLevel;
            model.ApplicationType = p.ApplicationType; model.TitleFa = p.TitleFa;
            model.DescriptionFa = p.DescriptionFa; model.MinFinalScore = p.MinFinalScore;
            model.IsActive = isEdit ? p.IsActive : true;
            model.Stages = p.Stages.Where(s => !s.IsDeleted).OrderBy(s => s.OrderNo).Select(s => new PolicyStageEditor
            {
                Id = isEdit ? s.Id : (Guid?)null, StageType = s.StageType, TitleFa = s.TitleFa, OrderNo = s.OrderNo, IsActive = s.IsActive, IsRequired = s.IsRequired,
                MaxScore = s.MaxScore, Weight = s.Weight, MinPassScore = s.MinPassScore, AllowsRetake = s.AllowsRetake,
                ResponsibleRoleFa = s.ResponsibleRoleFa, DescriptionFa = s.DescriptionFa,
                Criteria = s.Criteria.Where(c => !c.IsDeleted).Select(c => new CriterionEditor
                {
                    Id = isEdit ? c.Id : (Guid?)null, TitleFa = c.TitleFa, GuidanceFa = c.GuidanceFa, MaxScore = c.MaxScore,
                    Weight = c.Weight, DescriptionFa = c.DescriptionFa, IsRequired = c.IsRequired,
                }).ToList(),
            }).ToList();
        }
        else
        {
            model.AcademicYearId = await AcademicYearContext.ResolveDisplayYearAsync(Request.Cookies, sid, db);
            model.Stages.Add(new PolicyStageEditor { OrderNo = 1 });
        }
        return View(model);
    }
    /// <summary>ذخیرهٔ سیاست ارزیابی — مجموع وزن مراحل فعال باید ۱۰۰ باشد؛ با هر تغییر نسخه افزایش می‌یابد (نتایج تاریخی دست‌نخورده).</summary>
    [HttpPost("Policy")]
    [HasPermission(Permissions.AdmissionAssessmentPolicyManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SavePolicy(AssessmentPolicyEditorViewModel model)
    {
        var sid = SchoolId;
        if (sid == Guid.Empty) return Forbid();
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(model.TitleFa)) errors.Add("عنوان سیاست الزامی است.");
        if (model.AcademicYearId is not Guid ayid || !await db.AcademicYears.IgnoreQueryFilters().AsNoTracking().AnyAsync(y => y.Id == ayid && y.SchoolId == sid && !y.IsDeleted))
            errors.Add("سال تحصیلی معتبر انتخاب شود.");
        if (model.GradeLevel is int gl && gl > 0 && !await db.Classrooms.IgnoreQueryFilters().AsNoTracking().AnyAsync(c => c.SchoolId == sid && c.GradeLevel == gl && !c.IsDeleted))
            errors.Add($"پایهٔ {GradeFa(gl)} در این مدرسه کلاسی ندارد؛ پایه را از ساختار مدرسه انتخاب کنید.");
        foreach (var s in model.Stages)
        {
            if (s.MaxScore <= 0) { errors.Add("حداکثر امتیاز هر مرحله باید عددی مثبت باشد."); break; }
            if (s.Weight < 0) { errors.Add("وزن مرحله نمی‌تواند منفی باشد."); break; }
            if (s.MinPassScore is decimal mp && (mp < 0 || mp > s.MaxScore)) { errors.Add($"حداقل امتیاز قبولی «{s.TitleFa}» باید بین ۰ و حداکثر امتیاز ({s.MaxScore:0.##}) باشد."); break; }
        }
        var activeStages = model.Stages.Where(s => s.IsActive).ToList();
        var weightSum = activeStages.Sum(s => s.Weight);
        if (activeStages.Count > 0 && Math.Abs(weightSum - 100m) > 0.01m)
            errors.Add($"مجموع وزن مراحل فعال باید ۱۰۰ باشد (در حال حاضر {weightSum:0.##}).");
        if (model.MinFinalScore is decimal mfs && (mfs < 0m || mfs > 100m))
            errors.Add("حداقل امتیاز نهایی قبولی باید عددی بین ۰ و ۱۰۰ باشد (مقیاس درصد).");
        // جلوگیری از سیاست‌های فعال متداخل (همان مدرسه/سال/پایه/نوع) — مقایسه در حافظه برای تطابق صحیح null
        if (model.IsActive && model.AcademicYearId is Guid ayOverlap)
        {
            var candidates = await db.AdmissionAssessmentPolicies.IgnoreQueryFilters().AsNoTracking()
                .Where(p => p.SchoolId == sid && p.AcademicYearId == ayOverlap && p.IsActive && !p.IsDeleted && p.Id != (model.PolicyId ?? Guid.Empty))
                .Select(p => new { p.GradeLevel, p.ApplicationType }).ToListAsync();
            if (candidates.Any(c => c.GradeLevel == model.GradeLevel && c.ApplicationType == model.ApplicationType))
                errors.Add("سیاست فعال دیگری با همین سال/پایه/نوع درخواست وجود دارد؛ از تداخل سیاست‌های فعال بکاهید.");
        }
        if (errors.Count > 0)
        {
            model.Errors = errors;
            await LoadPolicyOptionsAsync(sid, model);
            return View(nameof(Policy), model);
        }
        AdmissionAssessmentPolicy? policy = null;
        if (model.PolicyId is Guid pid)
            policy = await db.AdmissionAssessmentPolicies.IgnoreQueryFilters()
                .FirstOrDefaultAsync(p => p.Id == pid && p.SchoolId == sid && !p.IsDeleted);
        if (policy is null) { policy = new AdmissionAssessmentPolicy { SchoolId = sid }; db.AdmissionAssessmentPolicies.Add(policy); }
        else policy.Version += 1;
        policy.AcademicYearId = model.AcademicYearId ?? Guid.Empty;
        policy.GradeLevel = model.GradeLevel; policy.ApplicationType = model.ApplicationType;
        policy.TitleFa = string.IsNullOrWhiteSpace(model.TitleFa) ? "سیاست ارزیابی" : model.TitleFa.Trim();
        policy.IsActive = model.IsActive;
        policy.DescriptionFa = string.IsNullOrWhiteSpace(model.DescriptionFa) ? null : model.DescriptionFa.Trim();
        policy.MinFinalScore = model.MinFinalScore;
        foreach (var se in model.Stages)
        {
            AdmissionAssessmentPolicyStage? stage = null;
            if (se.Id is Guid sid2) stage = await db.AdmissionAssessmentPolicyStages.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.Id == sid2 && !s.IsDeleted);
            if (stage is null) { stage = new AdmissionAssessmentPolicyStage { SchoolId = sid, PolicyId = policy.Id }; db.AdmissionAssessmentPolicyStages.Add(stage); }
            stage.StageType = se.StageType; stage.TitleFa = string.IsNullOrWhiteSpace(se.TitleFa) ? AdmissionAssessmentRules.ToFa(se.StageType) : se.TitleFa.Trim();
            stage.OrderNo = se.OrderNo; stage.IsActive = se.IsActive; stage.IsRequired = se.IsRequired;
            stage.MaxScore = se.MaxScore <= 0 ? 20 : se.MaxScore; stage.Weight = se.Weight; stage.MinPassScore = se.MinPassScore;
            stage.AllowsRetake = se.AllowsRetake; stage.ResponsibleRoleFa = se.ResponsibleRoleFa; stage.DescriptionFa = se.DescriptionFa;
            foreach (var ce in se.Criteria)
            {
                if (string.IsNullOrWhiteSpace(ce.TitleFa)) continue;
                AdmissionAssessmentCriterion? crit = null;
                if (ce.Id is Guid cid) crit = await db.AdmissionAssessmentCriteria.IgnoreQueryFilters().FirstOrDefaultAsync(c => c.Id == cid && !c.IsDeleted);
                if (crit is null) { crit = new AdmissionAssessmentCriterion { SchoolId = sid, PolicyStageId = stage.Id }; db.AdmissionAssessmentCriteria.Add(crit); }
                crit.TitleFa = ce.TitleFa.Trim(); crit.GuidanceFa = ce.GuidanceFa; crit.MaxScore = ce.MaxScore <= 0 ? 20 : ce.MaxScore;
                crit.Weight = ce.Weight; crit.DescriptionFa = ce.DescriptionFa; crit.IsRequired = ce.IsRequired;
            }
        }
        // ===== Phase 7.1.4.2 — بازتاب حذف مراحل/معیارهای برداشته‌شده از فرم در ذخیره‌سازی =====
        // soft-delete: سوابق تاریخی (نتایج مرحله/ارزیابی‌های قبلی) حفظ می‌شوند و با ذخیره، نسخهٔ جدید سیاست ایجاد می‌گردد.
        var postedStageIds = model.Stages.Where(s => s.Id is Guid psid).Select(s => s.Id!.Value).ToHashSet();
        var staleStages = await db.AdmissionAssessmentPolicyStages.IgnoreQueryFilters()
            .Where(s => s.PolicyId == policy.Id && !s.IsDeleted && !postedStageIds.Contains(s.Id)).ToListAsync();
        foreach (var rs in staleStages)
        {
            rs.IsDeleted = true;
            var staleCritsOfStage = await db.AdmissionAssessmentCriteria.IgnoreQueryFilters()
                .Where(c => c.PolicyStageId == rs.Id && !c.IsDeleted).ToListAsync();
            foreach (var c in staleCritsOfStage) c.IsDeleted = true;
        }
        foreach (var se in model.Stages.Where(s => s.Id is Guid))
        {
            var postedCritIds = se.Criteria.Where(c => c.Id is Guid cid2).Select(c => c.Id!.Value).ToHashSet();
            var staleCrits = await db.AdmissionAssessmentCriteria.IgnoreQueryFilters()
                .Where(c => c.PolicyStageId == se.Id!.Value && !c.IsDeleted && !postedCritIds.Contains(c.Id)).ToListAsync();
            foreach (var c in staleCrits) c.IsDeleted = true;
        }
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(AdmissionAssessmentPolicy), policy.Id.ToString(), AuditAction.Update,
            summaryFa: $"سیاست ارزیابی «{policy.TitleFa}» (نسخه {policy.Version}) ذخیره شد.");
        TempData["Success"] = "سیاست ارزیابی ذخیره شد.";
        return RedirectToAction(nameof(Policy), new { id = policy.Id });
    }

    /// <summary>فهرست و مدیریت سیاست‌های ارزیابی (Phase 7.1.4.1 §4).</summary>
    [HttpGet("Policies")]
    [HasPermission(Permissions.AdmissionAssessmentPolicyManage)]
    public async Task<IActionResult> Policies(Guid? yearId)
    {
        var sid = SchoolId;
        if (sid == Guid.Empty) return View(new AssessmentPolicyListViewModel());
        var yid = yearId ?? await AcademicYearContext.ResolveDisplayYearAsync(Request.Cookies, sid, db);
        var model = new AssessmentPolicyListViewModel { SelectedYearId = yid };
        model.YearOptions = await db.AcademicYears.Where(y => y.SchoolId == sid).OrderByDescending(y => y.StartJalaliYear)
            .Select(y => new SelectListItem(y.Title, y.Id.ToString(), y.Id == yid)).ToListAsync();
        var schoolName = await db.Schools.IgnoreQueryFilters().AsNoTracking().Where(s => s.SchoolId == sid).Select(s => s.DisplayName ?? s.Name).FirstOrDefaultAsync();
        model.SchoolName = schoolName;
        var yearTitles = await db.AcademicYears.IgnoreQueryFilters().AsNoTracking().Where(y => y.SchoolId == sid)
            .ToDictionaryAsync(y => y.Id, y => y.Title);
        var policies = await db.AdmissionAssessmentPolicies.IgnoreQueryFilters().AsNoTracking()
            .Include(p => p.Stages)
            .Where(p => p.SchoolId == sid && !p.IsDeleted && (yearId == null || p.AcademicYearId == yearId))
            .OrderByDescending(p => p.CreatedAt).ToListAsync();
        model.Policies = policies.Select(p =>
        {
            var stages = p.Stages.Where(s => !s.IsDeleted).ToList();
            var active = stages.Where(s => s.IsActive).ToList();
            var minPassVals = stages.Where(s => s.MinPassScore.HasValue).Select(s => s.MinPassScore!.Value).ToList();
            return new AssessmentPolicyRow
            {
                PolicyId = p.Id, TitleFa = p.TitleFa, SchoolName = schoolName ?? "—",
                YearTitle = yearTitles.GetValueOrDefault(p.AcademicYearId, "—"),
                GradeFa = p.GradeLevel is int gl ? GradeFa(gl) : "همهٔ پایه‌ها",
                ApplicationTypeFa = p.ApplicationType is AdmissionApplicationType at ? AdmissionApplicationTypeRules.ToFa(at) : "همهٔ انواع",
                StageCount = active.Count,
                RequiredStageCount = active.Count(s => s.IsRequired),
                WeightSum = active.Sum(s => s.Weight),
                MinPassFa = minPassVals.Count > 0 ? minPassVals.Min().ToString("0.##") : "—",
                IsActive = p.IsActive, StatusFa = p.IsActive ? "فعال" : "غیرفعال", Version = p.Version,
            };
        }).ToList();
        var perms = await PermsAsync();
        model.CanManage = perms.Contains("*") || perms.Contains(Permissions.AdmissionAssessmentPolicyManage);
        return View(model);
    }

    /// <summary>غیرفعال‌سازی سیاست ارزیابی (با مجوز + Audit) — نتایج تاریخی دست‌نخورده می‌مانند.</summary>
    [HttpPost("Policies/Disable")]
    [HasPermission(Permissions.AdmissionAssessmentPolicyManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DisablePolicy(Guid id)
    {
        var sid = SchoolId;
        if (sid == Guid.Empty) return Forbid();
        var policy = await db.AdmissionAssessmentPolicies.IgnoreQueryFilters().FirstOrDefaultAsync(p => p.Id == id && p.SchoolId == sid && !p.IsDeleted);
        if (policy is null) return NotFound();
        if (!policy.IsActive) { TempData["Error"] = "این سیاست قبلاً غیرفعال است."; return RedirectToAction(nameof(Policies)); }
        policy.IsActive = false;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(AdmissionAssessmentPolicy), policy.Id.ToString(), AuditAction.Update, summaryFa: $"سیاست ارزیابی «{policy.TitleFa}» غیرفعال شد.");
        TempData["Success"] = "سیاست ارزیابی غیرفعال شد.";
        return RedirectToAction(nameof(Policies));
    }

    private IActionResult BackToAssessment(Guid requestId, bool ok, string msg)
    {
        TempData[ok ? "Success" : "Error"] = msg;
        return RedirectToAction("Details", "Admissions", new { id = requestId, tab = "assessment" });
    }

    /// <summary>میز مدیریت مصاحبه‌های پذیرش (Phase 7.1.4.2 §2) — کارت‌های متصل به فهرست، فیلترها و نمای تقویم.</summary>
    [HttpGet("Interviews")]
    [HasPermission(Permissions.AdmissionAssessmentView)]
    public async Task<IActionResult> Interviews(Guid? yearId, int? grade, Guid? interviewer, string? type, string? status,
        DateTime? from, DateTime? to, string? q, string card = "", string view = "list", DateTime? month = null)
    {
        var sid = SchoolId;
        if (sid == Guid.Empty) return View(new InterviewManagementViewModel());
        var yid = yearId ?? await AcademicYearContext.ResolveDisplayYearAsync(Request.Cookies, sid, db);
        var model = new InterviewManagementViewModel
        {
            SelectedYearId = yid, SelectedGrade = grade, SelectedInterviewer = interviewer, SelectedType = type,
            SelectedStatus = status, From = from, To = to, Search = q, Card = card,
            ViewMode = view == "calendar" ? "calendar" : "list",
            MonthStartUtc = month is DateTime m && m.Day <= 7 ? new DateTime(m.Year, m.Month, 1, 0, 0, 0, DateTimeKind.Utc)
                : new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc),
        };
        model.YearOptions = await db.AcademicYears.Where(y => y.SchoolId == sid).OrderByDescending(y => y.StartJalaliYear)
            .Select(y => new SelectListItem(y.Title, y.Id.ToString(), y.Id == yid)).ToListAsync();
        var ivUsersAll = await userManager.Users.AsNoTracking().Select(u => new { u.Id, u.FirstName, u.LastName }).ToListAsync();
        model.InterviewerOptions = ivUsersAll.OrderBy(u => u.FirstName)
            .Select(u => new SelectListItem((u.FirstName + " " + u.LastName).Trim(), u.Id.ToString(), u.Id == interviewer)).ToList();
        if (yid is not Guid y) return View(model);

        var reqs = await db.AdmissionRequests.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.SchoolId == sid && a.AcademicYearId == y && !a.IsDeleted).ToListAsync();
        var reqById = reqs.ToDictionary(r => r.Id);
        var reqIds = reqs.Select(r => r.Id).ToList();
        var sessions = reqIds.Count == 0 ? [] : await db.AdmissionInterviewSessions.IgnoreQueryFilters().AsNoTracking()
            .Where(s => reqIds.Contains(s.AdmissionRequestId) && !s.IsDeleted).ToListAsync();
        var finalEvals = reqIds.Count == 0 ? [] : await db.AdmissionInterviewEvaluations.IgnoreQueryFilters().AsNoTracking()
            .Where(e => reqIds.Contains(e.AdmissionRequestId) && e.Status == AdmissionEvaluationStatus.Final && !e.IsDeleted && e.SessionId != null)
            .Select(e => new { e.SessionId, e.AdmissionRequestId, e.PolicyStageId }).ToListAsync();
        var finalSessionIds = finalEvals.Where(f => f.SessionId != null).Select(f => f.SessionId!.Value).ToHashSet();
        var srList = reqIds.Count == 0 ? [] : await db.AdmissionStageResults.IgnoreQueryFilters().AsNoTracking()
            .Where(r => reqIds.Contains(r.AdmissionRequestId) && !r.IsDeleted).ToListAsync();
        var srLatest = srList.GroupBy(r => (r.AdmissionRequestId, r.PolicyStageId))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.RecordedAtUtc).First());
        var ivIds = sessions.Select(s => s.InterviewerUserId).Where(i => i.HasValue).Select(i => i!.Value).Distinct().ToList();
        var ivUserList = ivIds.Count == 0 ? [] : await userManager.Users.AsNoTracking()
            .Where(u => ivIds.Contains(u.Id)).Select(u => new { u.Id, u.FirstName, u.LastName }).ToListAsync();
        var ivNames = ivUserList.ToDictionary(u => u.Id, u => (u.FirstName + " " + u.LastName).Trim());

        var todayLocal = PersianDateHelper.TodayInTimeZone().Date;
        var todayStartUtc = PersianDateHelper.LocalToUtc(todayLocal);
        var todayEndUtc = PersianDateHelper.LocalToUtc(todayLocal.AddDays(1));
        bool IsActiveSched(AdmissionInterviewSession s) => s.Status is AdmissionInterviewStatus.Scheduled or AdmissionInterviewStatus.Confirmed;
        model.Cards =
        [
            new() { LabelFa = "مصاحبه‌های امروز", Count = sessions.Count(s => IsActiveSched(s) && s.ScheduledAtUtc >= todayStartUtc && s.ScheduledAtUtc < todayEndUtc), FilterKey = "today", ColorClass = "text-info" },
            new() { LabelFa = "مصاحبه‌های آینده", Count = sessions.Count(s => IsActiveSched(s) && s.ScheduledAtUtc >= todayEndUtc), FilterKey = "upcoming", ColorClass = "text-primary" },
            new() { LabelFa = "در انتظار تعیین وقت", Count = sessions.Count(s => s.Status is AdmissionInterviewStatus.PendingSchedule or AdmissionInterviewStatus.NeedsReschedule), FilterKey = "pending", ColorClass = "text-warning" },
            new() { LabelFa = "برگزار شده", Count = sessions.Count(s => s.Status == AdmissionInterviewStatus.Held), FilterKey = "held", ColorClass = "text-success" },
            new() { LabelFa = "عدم حضور", Count = sessions.Count(s => s.Status == AdmissionInterviewStatus.NoShow), FilterKey = "noshow", ColorClass = "text-danger" },
            new() { LabelFa = "در انتظار ثبت نتیجه", Count = sessions.Count(s => s.Status == AdmissionInterviewStatus.Held && !finalSessionIds.Contains(s.Id)), FilterKey = "awaitResult", ColorClass = "text-warning" },
        ];
        IEnumerable<AdmissionInterviewSession> cardFiltered = card switch
        {
            "today" => sessions.Where(s => IsActiveSched(s) && s.ScheduledAtUtc >= todayStartUtc && s.ScheduledAtUtc < todayEndUtc),
            "upcoming" => sessions.Where(s => IsActiveSched(s) && s.ScheduledAtUtc >= todayEndUtc),
            "pending" => sessions.Where(s => s.Status is AdmissionInterviewStatus.PendingSchedule or AdmissionInterviewStatus.NeedsReschedule),
            "held" => sessions.Where(s => s.Status == AdmissionInterviewStatus.Held),
            "noshow" => sessions.Where(s => s.Status == AdmissionInterviewStatus.NoShow),
            "awaitResult" => sessions.Where(s => s.Status == AdmissionInterviewStatus.Held && !finalSessionIds.Contains(s.Id)),
            _ => sessions,
        };
        IEnumerable<AdmissionInterviewSession> filtered = cardFiltered;
        if (grade is int g2) filtered = filtered.Where(s => reqById.TryGetValue(s.AdmissionRequestId, out var ra) && ra.DesiredGrade == g2);
        if (interviewer is Guid iv2) filtered = filtered.Where(s => s.InterviewerUserId == iv2);
        if (!string.IsNullOrWhiteSpace(type) && int.TryParse(type, out var tInt)) filtered = filtered.Where(s => (int)s.InterviewType == tInt);
        if (!string.IsNullOrWhiteSpace(status) && int.TryParse(status, out var sInt)) filtered = filtered.Where(s => (int)s.Status == sInt);
        if (from is not null) filtered = filtered.Where(s => s.ScheduledAtUtc >= from.Value);
        if (to is not null) filtered = filtered.Where(s => s.ScheduledAtUtc < to.Value.AddDays(1));
        if (!string.IsNullOrWhiteSpace(q))
        {
            var ql = q.Trim().ToLower();
            filtered = filtered.Where(s => reqById.TryGetValue(s.AdmissionRequestId, out var rq)
                && ((rq.ApplicantFirstName + " " + rq.ApplicantLastName).ToLower().Contains(ql)
                    || (rq.TrackingCode ?? "").ToLower().Contains(ql)));
        }
        model.Rows = filtered.OrderByDescending(s => s.ScheduledAtUtc ?? DateTime.MinValue).Select(s =>
        {
            reqById.TryGetValue(s.AdmissionRequestId, out var a);
            var local = s.ScheduledAtUtc is DateTime st2 ? PersianDateHelper.UtcToLocal(st2) : (DateTime?)null;
            return new InterviewRow
            {
                SessionId = s.Id, AdmissionRequestId = s.AdmissionRequestId,
                ApplicantName = a is null ? "—" : a.ApplicantFirstName + " " + a.ApplicantLastName,
                TrackingCode = a is null || string.IsNullOrWhiteSpace(a.TrackingCode) ? "—" : a.TrackingCode,
                PhotoUrl = a is null || string.IsNullOrEmpty(a.PhotoPath) ? null : PhotoUrlFor(DocumentOwnerType.AdmissionRequest, a.Id),
                Initials = a is null ? "؟" : InitialsOf(a.ApplicantFirstName, a.ApplicantLastName),
                GradeLevel = a?.DesiredGrade ?? 0, GradeFa = GradeFa(a?.DesiredGrade ?? 0),
                TypeFa = AdmissionAssessmentRules.ToFa(s.InterviewType), ModeFa = AdmissionAssessmentRules.ToFa(s.Mode),
                DateJalali = local?.ToString("yyyy/MM/dd"), TimeFa = local?.ToString("HH:mm"),
                InterviewerName = s.InterviewerUserId is Guid iv3 && ivNames.TryGetValue(iv3, out var nm) ? nm : null,
                LocationFa = s.Mode == AdmissionInterviewMode.InPerson ? s.LocationFa : (s.Mode == AdmissionInterviewMode.Online ? "آنلاین" : null),
                Status = s.Status,
                StatusFa = s.Status == AdmissionInterviewStatus.NoShow && s.IsJustifiedAbsence ? "غیبت موجه" : AdmissionAssessmentRules.ToFa(s.Status),
                StatusClass = s.Status switch
                {
                    AdmissionInterviewStatus.Scheduled or AdmissionInterviewStatus.Confirmed => "status-active",
                    AdmissionInterviewStatus.Held => "status-info",
                    AdmissionInterviewStatus.NoShow => "status-danger",
                    AdmissionInterviewStatus.NeedsReschedule or AdmissionInterviewStatus.PendingSchedule => "status-warning",
                    _ => "status-muted",
                },
                ResultFa = s.PolicyStageId is Guid sp3 && srLatest.TryGetValue((s.AdmissionRequestId, sp3), out var sr) && sr.Score is decimal sc2
                    ? $"امتیاز {sc2:0.##}" : (finalSessionIds.Contains(s.Id) ? "نتیجه ثبت شده" : "—"),
                HasFinalEvaluation = finalSessionIds.Contains(s.Id),
                PolicyStageId = s.PolicyStageId,
            };
        }).ToList();
        if (model.ViewMode == "calendar")
        {
            var monthStart = model.MonthStartUtc;
            model.MonthTitleFa = PersianDateHelper.ToJalaliString(monthStart);
            var daysInMonth = DateTime.DaysInMonth(monthStart.Year, monthStart.Month);
            var todayJalali = PersianDateHelper.ToJalaliString(PersianDateHelper.UtcToLocal(DateTime.UtcNow));
            var blanks = ((int)monthStart.DayOfWeek - (int)DayOfWeek.Saturday + 7) % 7;
            for (var b = 0; b < blanks; b++) model.CalendarDays.Add(new InterviewCalendarDay { IsBlank = true });
            for (var d = 1; d <= daysInMonth; d++)
            {
                var dayUtc = new DateTime(monthStart.Year, monthStart.Month, d, 0, 0, 0, DateTimeKind.Utc);
                var dayLocal = PersianDateHelper.UtcToLocal(dayUtc);
                var jalali = PersianDateHelper.ToJalaliString(dayLocal);
                model.CalendarDays.Add(new InterviewCalendarDay
                {
                    DayOfMonth = d, JalaliLabel = jalali.Split('/').Last(), IsToday = jalali == todayJalali,
                    Rows = model.Rows.Where(r => r.DateJalali == dayLocal.ToString("yyyy/MM/dd")).ToList(),
                });
            }
        }
        var perms = await PermsAsync();
        model.CanSchedule = perms.Contains("*") || perms.Contains(Permissions.AdmissionInterviewSchedule);
        model.CanConduct = perms.Contains("*") || perms.Contains(Permissions.AdmissionInterviewConduct);
        return View(model);
    }
    private async Task<InterviewScheduleViewModel> BuildScheduleVmAsync(AdmissionRequest req, AdmissionInterviewSession? existing)
    {
        var sid = SchoolId;
        var vm = new InterviewScheduleViewModel
        {
            RequestId = req.Id,
            ApplicantName = req.ApplicantFirstName + " " + req.ApplicantLastName,
            PhotoUrl = string.IsNullOrEmpty(req.PhotoPath) ? null : PhotoUrlFor(DocumentOwnerType.AdmissionRequest, req.Id),
            Initials = InitialsOf(req.ApplicantFirstName, req.ApplicantLastName),
            TrackingCode = string.IsNullOrWhiteSpace(req.TrackingCode) ? "—" : req.TrackingCode,
            GradeFa = GradeFa(req.DesiredGrade),
            IsEdit = existing?.ScheduledAtUtc is not null,
        };
        vm.YearTitle = await db.AcademicYears.IgnoreQueryFilters().AsNoTracking()
            .Where(y => y.Id == req.AcademicYearId).Select(y => y.Title).FirstOrDefaultAsync() ?? "—";
        var policy = await assessment.ResolvePolicyAsync(sid, req.AcademicYearId,
            req.DesiredGrade > 0 ? req.DesiredGrade : null, req.ApplicationType);
        vm.PolicyTitleFa = policy?.TitleFa ?? "—";
        if (policy is not null)
        {
            var stages = await db.AdmissionAssessmentPolicyStages.IgnoreQueryFilters().AsNoTracking()
                .Where(s => s.PolicyId == policy.Id && s.IsActive && !s.IsDeleted)
                .OrderBy(s => s.OrderNo).ToListAsync();
            vm.StageOptions = stages.Where(s => AdmissionAssessmentRules.IsInterviewStage(s.StageType))
                .Select(s => new SelectListItem(s.TitleFa, s.Id.ToString())).ToList();
            var preferred = existing?.PolicyStageId ?? vm.PolicyStageId;
            if (preferred is Guid pid && stages.Any(s => s.Id == pid)) vm.PolicyStageId = pid;
            else if (vm.StageOptions.Count > 0) vm.PolicyStageId = Guid.Parse(vm.StageOptions[0].Value);
        }
        var schUsers = await userManager.Users.AsNoTracking().Select(u => new { u.Id, u.FirstName, u.LastName }).ToListAsync();
        vm.InterviewerOptions = schUsers.OrderBy(u => u.FirstName)
            .Select(u => new SelectListItem((u.FirstName + " " + u.LastName).Trim(), u.Id.ToString())).ToList();
        if (existing is not null)
        {
            vm.SessionId = existing.Id;
            vm.InterviewType = existing.InterviewType; vm.Mode = existing.Mode; vm.InterviewerUserId = existing.InterviewerUserId;
            if (existing.ScheduledAtUtc is DateTime st)
            {
                var local = PersianDateHelper.UtcToLocal(st);
                vm.DateJalali = PersianDateHelper.ToJalaliString(local);
                vm.StartTime = local.ToString("HH:mm");
            }
            vm.DurationMinutes = existing.DurationMinutes; vm.LocationFa = existing.LocationFa;
            vm.OnlineLink = existing.OnlineMeetingLink; vm.NotesFa = existing.NotesFa; vm.FamilyNotesFa = existing.FamilyNotesFa;
        }
        return vm;
    }

    /// <summary>فرم تعیین/تغییر وقت مصاحبه (Phase 7.1.4.2 §3) — اطلاعات متقاضی + مرحله/نوع/مصاحبه‌کننده/زمان/محل.</summary>
    [HttpGet("Interviews/Schedule")]
    [HasPermission(Permissions.AdmissionInterviewSchedule)]
    public async Task<IActionResult> Schedule(Guid requestId, Guid? sessionId)
    {
        var req = await LoadOwnedRequestAsync(requestId);
        if (req is null) return NotFound();
        AdmissionInterviewSession? existing = null;
        if (sessionId is Guid sidn)
            existing = await db.AdmissionInterviewSessions.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == sidn && s.AdmissionRequestId == requestId && !s.IsDeleted);
        var vm = await BuildScheduleVmAsync(req, existing);
        vm.Error = TempData["Error"] as string;
        return View(vm);
    }

    /// <summary>برنامهٔ روز مصاحبه‌کننده — فقط زمان‌های اشغال (کوئری سبک و تک‌درخواستی؛ Phase 7.1.4.2 §3).</summary>
    [HttpGet("Interviews/DaySchedule")]
    [HasPermission(Permissions.AdmissionAssessmentView)]
    public async Task<IActionResult> DaySchedule(Guid interviewerId, string date)
    {
        var sid = SchoolId;
        if (sid == Guid.Empty || !PersianDateHelper.TryResolveCalendarDay(date, out var day)) return Json(Array.Empty<object>());
        var dayStartUtc = PersianDateHelper.LocalToUtc(day.Date);
        var dayEndUtc = dayStartUtc.AddDays(1);
        var busy = await db.AdmissionInterviewSessions.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.SchoolId == sid && s.InterviewerUserId == interviewerId && !s.IsDeleted
                && s.Status != AdmissionInterviewStatus.Cancelled && s.ScheduledAtUtc != null
                && s.ScheduledAtUtc >= dayStartUtc && s.ScheduledAtUtc < dayEndUtc)
            .OrderBy(s => s.ScheduledAtUtc)
            .Select(s => new { s.ScheduledAtUtc, s.DurationMinutes })
            .ToListAsync();
        return Json(busy.Select(s => new
        {
            start = PersianDateHelper.UtcToLocal(s.ScheduledAtUtc!.Value).ToString("HH:mm"),
            end = PersianDateHelper.UtcToLocal(s.ScheduledAtUtc!.Value).AddMinutes(s.DurationMinutes).ToString("HH:mm"),
        }));
    }
    /// <summary>تعیین/تغییر نوبت مصاحبه — تاریخ شمسی + ساعت محلی؛ کنترل تداخل (مصاحبه‌کننده/محل/متقاضی) و همگام‌سازی تقویم (Phase 7.1.4.2 §3/§4/§5).</summary>
    [HttpPost("Interviews/Schedule")]
    [HasPermission(Permissions.AdmissionInterviewSchedule)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ScheduleInterview(Guid requestId, Guid? sessionId, AdmissionInterviewType interviewType,
        AdmissionInterviewMode mode, string dateJalali, string startTime, int durationMinutes, string? locationFa, string? onlineLink,
        Guid? interviewerUserId, Guid? policyStageId, string? notesFa, string? familyNotesFa)
    {
        var sid = SchoolId; var req = await LoadOwnedRequestAsync(requestId);
        if (sid == Guid.Empty || req is null) return NotFound();
        AdmissionInterviewSession? existing = null;
        if (sessionId is Guid sidn)
            existing = await db.AdmissionInterviewSessions.IgnoreQueryFilters()
                .FirstOrDefaultAsync(s => s.Id == sidn && s.AdmissionRequestId == requestId && !s.IsDeleted);
        async Task<IActionResult> Fail(string msg)
        {
            var vm = await BuildScheduleVmAsync(req, existing);
            vm.DateJalali = dateJalali; vm.StartTime = startTime; vm.DurationMinutes = durationMinutes;
            vm.LocationFa = locationFa; vm.OnlineLink = onlineLink; vm.InterviewerUserId = interviewerUserId;
            vm.PolicyStageId = policyStageId ?? vm.PolicyStageId; vm.InterviewType = interviewType; vm.Mode = mode;
            vm.NotesFa = notesFa; vm.FamilyNotesFa = familyNotesFa; vm.Error = msg;
            return View(nameof(Schedule), vm);
        }
        if (!PersianDateHelper.TryParseJalali(dateJalali, out var jalaliDay))
            return await Fail("تاریخ شمسی معتبر نیست (نمونه: ۱۴۰۵/۱۰/۰۱).");
        if (!TimeSpan.TryParse(startTime, out var startTimeTs))
            return await Fail("ساعت شروع معتبر نیست (نمونه: ۱۰:۳۰).");
        if (durationMinutes is < 5 or > 480)
            return await Fail("مدت مصاحبه باید بین ۵ تا ۴۸۰ دقیقه باشد.");
        if (policyStageId is Guid psid)
        {
            var stg = await db.AdmissionAssessmentPolicyStages.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == psid && s.SchoolId == sid && !s.IsDeleted);
            if (stg is null || !AdmissionAssessmentRules.IsInterviewStage(stg.StageType))
                return await Fail("مرحلهٔ انتخاب‌شده یک مرحلهٔ مصاحبهٔ معتبر در سیاست ارزیابی این مدرسه نیست.");
        }
        var scheduledAtUtc = PersianDateHelper.LocalToUtc(jalaliDay.Date + startTimeTs);
        var endUtc = scheduledAtUtc.AddMinutes(durationMinutes);
        if (endUtc <= scheduledAtUtc) return await Fail("زمان پایان نمی‌تواند قبل یا مساوی شروع باشد.");
        // تداخل‌ها: مصاحبه‌کننده، محل و متقاضی — لغوشده‌ها حذف؛ لمس مرز (پایان ۱۰:۳۰ = آغاز ۱۰:۳۰) تداخل نیست.
        var existingId = existing?.Id ?? Guid.Empty;
        var overlapping = await db.AdmissionInterviewSessions.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.SchoolId == sid && s.Id != existingId && !s.IsDeleted
                && s.Status != AdmissionInterviewStatus.Cancelled && s.ScheduledAtUtc != null
                && s.ScheduledAtUtc < endUtc && scheduledAtUtc < s.ScheduledAtUtc!.Value.AddMinutes(s.DurationMinutes))
            .Where(s => (interviewerUserId != null && s.InterviewerUserId == interviewerUserId)
                || (mode == AdmissionInterviewMode.InPerson && !string.IsNullOrWhiteSpace(locationFa) && s.LocationFa == locationFa)
                || s.AdmissionRequestId == requestId)
            .OrderBy(s => s.ScheduledAtUtc)
            .Select(s => new { s.ScheduledAtUtc, s.DurationMinutes, s.InterviewerUserId, s.AdmissionRequestId })
            .ToListAsync();
        if (overlapping.Count > 0)
        {
            var o = overlapping[0];
            var oStartFa = PersianDateHelper.ToJalaliDateTimeString(o.ScheduledAtUtc!.Value);
            var oEndFa = PersianDateHelper.ToJalaliDateTimeString(o.ScheduledAtUtc!.Value.AddMinutes(o.DurationMinutes));
            var reason = interviewerUserId != null && o.InterviewerUserId == interviewerUserId ? "مصاحبه‌کننده در این بازه مصاحبهٔ دیگری دارد"
                : o.AdmissionRequestId == requestId ? "این متقاضی نوبت دیگری در این بازه دارد"
                : "محل برگزاری در این بازه رزرو شده است";
            return await Fail($"{reason} ({oStartFa} تا {oEndFa}). زمان دیگری انتخاب کنید.");
        }
        AdmissionInterviewSession session;
        if (existing is not null) session = existing;
        else { session = new AdmissionInterviewSession { SchoolId = sid, AdmissionRequestId = requestId }; db.AdmissionInterviewSessions.Add(session); }
        var isReschedule = existing?.Status is AdmissionInterviewStatus.NeedsReschedule or AdmissionInterviewStatus.NoShow;
        session.InterviewType = interviewType; session.Mode = mode; session.ScheduledAtUtc = scheduledAtUtc;
        session.DurationMinutes = durationMinutes; session.LocationFa = mode == AdmissionInterviewMode.InPerson ? locationFa : null;
        session.OnlineMeetingLink = mode == AdmissionInterviewMode.Online ? onlineLink : null;
        session.InterviewerUserId = interviewerUserId; session.PolicyStageId = policyStageId;
        session.NotesFa = notesFa; session.FamilyNotesFa = familyNotesFa;
        session.Status = AdmissionInterviewStatus.Scheduled;
        await db.SaveChangesAsync();
        await calendarSync.SyncAdmissionInterviewAsync(sid, session.Id, req.ApplicantFirstName + " " + req.ApplicantLastName, scheduledAtUtc, endUtc, true);
        await auditService.LogAsync(nameof(AdmissionInterviewSession), session.Id.ToString(), AuditAction.Update,
            summaryFa: isReschedule ? "نوبت مصاحبه تجدید شد (سابقهٔ نوبت قبلی حفظ شده است)." : "نوبت مصاحبه تعیین/تغییر شد.");
        TempData["Success"] = isReschedule ? "نوبت مصاحبه تجدید شد و رویداد تقویم به‌روزرسانی شد." : "نوبت مصاحبه ثبت شد و در تقویم نمایش داده می‌شود.";
        return RedirectToAction(nameof(Interviews));
    }
    /// <summary>لغو مصاحبه با دلیل الزامی + لغو رویداد تقویم.</summary>
    [HttpPost("Interviews/Cancel")]
    [HasPermission(Permissions.AdmissionInterviewSchedule)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelInterview(Guid requestId, Guid sessionId, string? reason)
    {
        var sid = SchoolId; var req = await LoadOwnedRequestAsync(requestId);
        if (sid == Guid.Empty || req is null) return NotFound();
        if (string.IsNullOrWhiteSpace(reason)) return BackToAssessment(requestId, false, "ثبت دلیل لغو الزامی است.");
        var session = await db.AdmissionInterviewSessions.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.Id == sessionId && s.AdmissionRequestId == requestId && !s.IsDeleted);
        if (session is null) return NotFound();
        session.Status = AdmissionInterviewStatus.Cancelled; session.CancellationReasonFa = reason.Trim();
        await db.SaveChangesAsync();
        if (session.ScheduledAtUtc is DateTime st)
            await calendarSync.SyncAdmissionInterviewAsync(sid, session.Id, req.ApplicantFirstName + " " + req.ApplicantLastName, st, st.AddMinutes(session.DurationMinutes), false);
        await auditService.LogAsync(nameof(AdmissionInterviewSession), session.Id.ToString(), AuditAction.Update, summaryFa: $"مصاحبه لغو شد (دلیل: {reason.Trim()})");
        return BackToAssessment(requestId, true, "مصاحبه لغو شد.");
    }

    /// <summary>فرم ثبت حضور و غیبت مصاحبه (Phase 7.1.4.2 §6).</summary>
    [HttpGet("Interviews/Attendance")]
    [HasPermission(Permissions.AdmissionInterviewConduct)]
    public async Task<IActionResult> Attendance(Guid requestId, Guid sessionId, string preset = "")
    {
        var req = await LoadOwnedRequestAsync(requestId);
        if (req is null) return NotFound();
        var session = await db.AdmissionInterviewSessions.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == sessionId && s.AdmissionRequestId == requestId && !s.IsDeleted);
        if (session is null) return NotFound();
        var vm = new InterviewAttendanceViewModel
        {
            RequestId = requestId, SessionId = sessionId,
            ApplicantName = req.ApplicantFirstName + " " + req.ApplicantLastName,
            TrackingCode = string.IsNullOrWhiteSpace(req.TrackingCode) ? "—" : req.TrackingCode,
            TypeFa = AdmissionAssessmentRules.ToFa(session.InterviewType),
            StatusFa = session.Status == AdmissionInterviewStatus.NoShow && session.IsJustifiedAbsence ? "غیبت موجه" : AdmissionAssessmentRules.ToFa(session.Status),
            PresetAttendance = preset,
            AbsenceReasonFa = session.AbsenceReasonFa, CancellationReasonFa = session.CancellationReasonFa, StaffNotesFa = session.StaffNotesFa,
        };
        if (session.ScheduledAtUtc is DateTime st)
        {
            var local = PersianDateHelper.UtcToLocal(st);
            vm.ScheduledJalali = PersianDateHelper.ToJalaliString(local);
            vm.ScheduledTime = local.ToString("HH:mm");
            if (session.ActualStartUtc is DateTime asu) vm.ActualStart = PersianDateHelper.UtcToLocal(asu).ToString("HH:mm");
            if (session.ActualEndUtc is DateTime aeu) vm.ActualEnd = PersianDateHelper.UtcToLocal(aeu).ToString("HH:mm");
        }
        if (session.PolicyStageId is Guid psid)
        {
            var stage = await db.AdmissionAssessmentPolicyStages.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == psid && !s.IsDeleted);
            vm.CanReschedule = stage?.AllowsRetake ?? false;
        }
        vm.Error = TempData["Error"] as string;
        return View(vm);
    }

    /// <summary>ثبت حاضر/غایب/غیبت موجه/لغو/تجدید (Phase 7.1.4.2 §6) — غیبت خودکار به صفر تبدیل نمی‌شود؛ زمان واقعی، دلایل و یادداشت ثبت و همه در Audit ضبط می‌گردند.</summary>
    [HttpPost("Interviews/Attendance")]
    [HasPermission(Permissions.AdmissionInterviewConduct)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkInterviewAttendance(Guid requestId, Guid sessionId, string attendance,
        string? actualStart, string? actualEnd, string? absenceReasonFa, string? cancellationReasonFa, string? staffNotesFa)
    {
        var req = await LoadOwnedRequestAsync(requestId);
        if (req is null) return NotFound();
        var session = await db.AdmissionInterviewSessions.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.Id == sessionId && s.AdmissionRequestId == requestId && !s.IsDeleted);
        if (session is null) return NotFound();
        IActionResult Fail(string msg)
        {
            TempData["Error"] = msg;
            return RedirectToAction(nameof(Attendance), new { requestId, sessionId, preset = attendance });
        }
        DateTime? LocalTimeToUtc(string? time)
        {
            if (string.IsNullOrWhiteSpace(time) || !TimeSpan.TryParse(time, out var ts)) return null;
            if (session.ScheduledAtUtc is not DateTime st) return null;
            return PersianDateHelper.LocalToUtc(PersianDateHelper.UtcToLocal(st).Date + ts);
        }
        switch (attendance)
        {
            case "present":
                session.Status = AdmissionInterviewStatus.Held;
                session.ActualStartUtc = LocalTimeToUtc(actualStart) ?? session.ActualStartUtc;
                session.ActualEndUtc = LocalTimeToUtc(actualEnd) ?? session.ActualEndUtc;
                session.IsJustifiedAbsence = false;
                break;
            case "absent":
            case "justified":
                if (string.IsNullOrWhiteSpace(absenceReasonFa)) return Fail("ثبت دلیل غیبت الزامی است.");
                session.Status = AdmissionInterviewStatus.NoShow;
                session.IsJustifiedAbsence = attendance == "justified";
                session.AbsenceReasonFa = absenceReasonFa.Trim();
                session.ActualStartUtc = null; session.ActualEndUtc = null;
                break;
            case "cancelled":
                if (string.IsNullOrWhiteSpace(cancellationReasonFa)) return Fail("ثبت دلیل لغو الزامی است.");
                session.Status = AdmissionInterviewStatus.Cancelled;
                session.CancellationReasonFa = cancellationReasonFa.Trim();
                break;
            case "reschedule":
                session.Status = AdmissionInterviewStatus.NeedsReschedule;
                break;
            default:
                return Fail("وضعیت حضور نامعتبر است.");
        }
        session.StaffNotesFa = string.IsNullOrWhiteSpace(staffNotesFa) ? session.StaffNotesFa : staffNotesFa.Trim();
        await db.SaveChangesAsync();
        if (session.Status == AdmissionInterviewStatus.Cancelled && session.ScheduledAtUtc is DateTime cst)
            await calendarSync.SyncAdmissionInterviewAsync(session.SchoolId, session.Id, req.ApplicantFirstName + " " + req.ApplicantLastName, cst, cst.AddMinutes(session.DurationMinutes), false);
        await auditService.LogAsync(nameof(AdmissionInterviewSession), session.Id.ToString(), AuditAction.Update,
            summaryFa: $"وضعیت مصاحبه به «{(session.Status == AdmissionInterviewStatus.NoShow && session.IsJustifiedAbsence ? "غیبت موجه" : AdmissionAssessmentRules.ToFa(session.Status))}» تغییر کرد.");
        TempData["Success"] = "وضعیت مصاحبه ثبت شد.";
        return RedirectToAction(nameof(Interviews));
    }

    /// <summary>معافیت مجاز از یک مرحلهٔ ارزیابی — ثبت دلیل و مسئول (در چک‌لیست ثبت‌نام لحاظ می‌شود).</summary>
    [HttpPost("Stages/Exempt")]
    [HasPermission(Permissions.AdmissionInterviewConduct)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ExemptStage(Guid requestId, Guid policyStageId, string? reason)
    {
        var req = await LoadOwnedRequestAsync(requestId);
        if (req is null) return NotFound();
        if (string.IsNullOrWhiteSpace(reason)) return BackToAssessment(requestId, false, "ثبت دلیل معافیت الزامی است.");
        await assessment.GrantExemptionAsync(requestId, policyStageId, reason!, UserId() ?? Guid.Empty);
        await auditService.LogAsync(nameof(AdmissionRequest), requestId.ToString(), AuditAction.Update, summaryFa: "معافیت از مرحلهٔ ارزیابی ثبت شد.");
        return BackToAssessment(requestId, true, "معافیت ثبت شد.");
    }

    /// <summary>فرم ارزیابی مصاحبه — پویا از معیارهای واقعی سیاست (Phase 7.1.4.2 §7/§8/§9). ارزیابی قبلی همین جلسه/ارزیاب بازیابی می‌شود (ادامهٔ ارزیابی / جلوگیری از تکراری).</summary>
    [HttpGet("Evaluate/{sessionId:guid}")]
    [HasPermission(Permissions.AdmissionInterviewConduct)]
    public async Task<IActionResult> Evaluate(Guid sessionId)
    {
        var sid = SchoolId;
        if (sid == Guid.Empty) return NotFound();
        var session = await db.AdmissionInterviewSessions.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == sessionId && s.SchoolId == sid && !s.IsDeleted);
        if (session is null) return NotFound();
        var req = await db.AdmissionRequests.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == session.AdmissionRequestId && a.SchoolId == sid && !a.IsDeleted);
        if (req is null) return NotFound();
        var uid = UserId() ?? Guid.Empty;
        var vm = new InterviewEvaluationViewModel
        {
            SessionId = sessionId, RequestId = session.AdmissionRequestId,
            ApplicantName = req.ApplicantFirstName + " " + req.ApplicantLastName,
            PhotoUrl = string.IsNullOrEmpty(req.PhotoPath) ? null : PhotoUrlFor(DocumentOwnerType.AdmissionRequest, req.Id),
            Initials = InitialsOf(req.ApplicantFirstName, req.ApplicantLastName),
            GradeFa = GradeFa(req.DesiredGrade),
            TrackingCode = string.IsNullOrWhiteSpace(req.TrackingCode) ? "—" : req.TrackingCode,
            TypeFa = AdmissionAssessmentRules.ToFa(session.InterviewType),
            PolicyStageId = session.PolicyStageId,
        };
        var eval = await db.AdmissionInterviewEvaluations.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(e => e.SessionId == sessionId && e.EvaluatorUserId == uid && !e.IsDeleted);
        if (eval is not null)
        {
            vm.EvaluationId = eval.Id; vm.IsFinal = eval.Status == AdmissionEvaluationStatus.Final;
            vm.StatusFa = AdmissionAssessmentRules.ToFa(eval.Status);
            vm.StrengthsFa = eval.StrengthsFa; vm.EducationalNeedsFa = eval.EducationalNeedsFa;
            vm.ExpertNotesFa = eval.ExpertNotesFa; vm.Recommendation = eval.Recommendation; vm.OverallScore = eval.OverallScore;
        }
        vm.EvaluatorName = await userManager.Users.AsNoTracking().Where(u => u.Id == uid).Select(u => u.FullName).FirstOrDefaultAsync();
        if (session.PolicyStageId is Guid stageId)
        {
            var stage = await db.AdmissionAssessmentPolicyStages.IgnoreQueryFilters().AsNoTracking()
                .Include(s => s.Criteria).FirstOrDefaultAsync(s => s.Id == stageId && s.SchoolId == sid && !s.IsDeleted);
            if (stage is not null)
            {
                vm.StageTitleFa = stage.TitleFa; vm.StageMaxScore = stage.MaxScore; vm.StageMinPassScore = stage.MinPassScore;
                vm.PolicyMinFinalScore = stage.PolicyId is Guid polId ? (await db.AdmissionAssessmentPolicies.IgnoreQueryFilters().AsNoTracking()
                    .FirstOrDefaultAsync(p => p.Id == polId && !p.IsDeleted))?.MinFinalScore : null;
                var crits = stage.Criteria.Where(c => !c.IsDeleted).ToList();
                vm.HasCriteria = crits.Count > 0;
                var existingScores = vm.EvaluationId is Guid eid2
                    ? await db.AdmissionEvaluationScores.IgnoreQueryFilters().AsNoTracking()
                        .Where(s => s.EvaluationId == eid2 && !s.IsDeleted).ToListAsync()
                    : [];
                vm.Criteria = crits.Select(c => new EvaluationCriterionRow
                {
                    CriterionId = c.Id, TitleFa = c.TitleFa, GuidanceFa = c.GuidanceFa, MaxScore = c.MaxScore,
                    Weight = c.Weight, IsRequired = c.IsRequired,
                    Score = existingScores.FirstOrDefault(s => s.CriterionId == c.Id)?.Score,
                    CommentFa = existingScores.FirstOrDefault(s => s.CriterionId == c.Id)?.CommentFa,
                }).ToList();
            }
        }
        var perms = await PermsAsync();
        vm.CanEdit = !vm.IsFinal;
        vm.CanCorrect = perms.Contains("*") || perms.Contains(Permissions.AdmissionInterviewConduct);
        vm.ShowExpertNotes = vm.CanCorrect || perms.Contains(Permissions.AdmissionDecisionMake);
        vm.RecommendationOptions = Enum.GetValues<AssessmentRecommendation>()
            .Select(r => new SelectListItem(AdmissionAssessmentRules.ToFa(r), ((int)r).ToString())).ToList();
        vm.Error = TempData["Error"] as string;
        return View(vm);
    }
    /// <summary>
    /// ذخیرهٔ ارزیابی مصاحبه (پیش‌نویس/نهایی/اصلاح) — Phase 7.1.4.2 §9. نهایی‌سازی فقط با تکمیل معیارهای الزامی
    /// (یا امتیاز کلی برای مرحلهٔ بدون معیار)؛ پس از نهایی شدن قفل است؛ اصلاح نهایی نیازمند مجوز و دلیل +
    /// حفظ نتیجهٔ قبلی (soft-delete) + Audit. محاسبهٔ قطعی امتیاز فقط سمت سرور انجام می‌شود.
    /// </summary>
    [HttpPost("Evaluations/Save")]
    [HasPermission(Permissions.AdmissionInterviewConduct)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveEvaluation(Guid requestId, Guid? evaluationId, Guid? sessionId, Guid? policyStageId,
        string? strengthsFa, string? educationalNeedsFa, string? expertNotesFa, AssessmentRecommendation recommendation,
        bool finalize, Guid[]? criterionIds, decimal?[]? scores, string?[]? comments, decimal? overallScore,
        bool correctFinal, string? correctionReason, bool exitAfterSave)
    {
        var sid = SchoolId; var req = await LoadOwnedRequestAsync(requestId);
        if (sid == Guid.Empty || req is null) return NotFound();
        var uid = UserId() ?? Guid.Empty;
        IActionResult Fail(string msg)
        {
            TempData["Error"] = msg;
            return sessionId is Guid ss ? RedirectToAction(nameof(Evaluate), new { sessionId = ss }) : RedirectToAction(nameof(Interviews));
        }
        AdmissionInterviewEvaluation eval;
        bool isNewEval;
        if (evaluationId is Guid eid)
        {
            var loadedEval = await db.AdmissionInterviewEvaluations.IgnoreQueryFilters()
                .FirstOrDefaultAsync(e => e.Id == eid && e.AdmissionRequestId == requestId && !e.IsDeleted);
            eval = loadedEval ?? new AdmissionInterviewEvaluation { SchoolId = sid, AdmissionRequestId = requestId };
            isNewEval = loadedEval is null;
        }
        else
        {
            // جلوگیری از ارزیابی تکراری برای همان جلسه و ارزیاب — ارزیابی موجود بازیابی می‌شود
            var loadedEval = sessionId is Guid ssid
                ? await db.AdmissionInterviewEvaluations.IgnoreQueryFilters()
                    .FirstOrDefaultAsync(e => e.SessionId == ssid && e.EvaluatorUserId == uid && !e.IsDeleted)
                : null;
            eval = loadedEval ?? new AdmissionInterviewEvaluation { SchoolId = sid, AdmissionRequestId = requestId };
            isNewEval = loadedEval is null;
        }
        // توجه: Id موجودیت در پایه با Guid.NewGuid مقداردهی می‌شود؛ فقط ارزیابی newly-created باید Add شود.
        if (isNewEval) db.AdmissionInterviewEvaluations.Add(eval);
        if (eval.Status == AdmissionEvaluationStatus.Final && !correctFinal)
            return Fail("این ارزیابی نهایی و قفل شده است؛ اصلاح نتیجهٔ نهایی نیازمند مجوز و ثبت دلیل است.");
        // اعتبارسنجی امتیازها: محدودهٔ هر معیار + الزامات نهایی‌سازی
        var stage = policyStageId is Guid psid2 ? await db.AdmissionAssessmentPolicyStages.IgnoreQueryFilters().AsNoTracking()
            .Include(s => s.Criteria).FirstOrDefaultAsync(s => s.Id == psid2 && s.SchoolId == sid && !s.IsDeleted) : null;
        var maxByCrit = stage?.Criteria.Where(c => !c.IsDeleted).ToDictionary(c => c.Id, c => c.MaxScore) ?? new Dictionary<Guid, decimal>();
        if (criterionIds is not null)
            for (int i = 0; i < criterionIds.Length; i++)
            {
                var sc = scores is not null && i < scores.Length ? scores[i] : null;
                if (sc is decimal v && (v < 0m || (maxByCrit.TryGetValue(criterionIds[i], out var mx) && v > mx)))
                    return Fail($"امتیاز نامعتبر: باید بین ۰ و حداکثر امتیاز معیار ({(maxByCrit.TryGetValue(criterionIds[i], out var mx2) ? mx2 : 20m):0.##}) باشد.");
            }
        if (stage is not null && stage.Criteria.All(c => c.IsDeleted) && overallScore is decimal ov && (ov < 0m || ov > stage.MaxScore))
            return Fail($"امتیاز کلی مرحله باید بین ۰ و {stage.MaxScore:0.##} باشد.");
        if (finalize)
        {
            var requiredCrits = stage?.Criteria.Where(c => !c.IsDeleted && c.IsRequired).ToList() ?? [];
            bool ok = requiredCrits.Count == 0
                ? overallScore is not null
                : criterionIds is not null && scores is not null && requiredCrits.All(rc =>
                {
                    int idx = Array.FindIndex(criterionIds, id => id == rc.Id);
                    return idx >= 0 && idx < scores.Length && scores[idx] is not null;
                });
            if (!ok) return Fail("ثبت نهایی فقط زمانی مجاز است که تمام معیارهای الزامی امتیاز گرفته باشند (یا امتیاز کلی مرحله ثبت شود).");
        }
        eval.SessionId = sessionId; eval.PolicyStageId = policyStageId; eval.EvaluatorUserId = uid;
        eval.StrengthsFa = strengthsFa; eval.EducationalNeedsFa = educationalNeedsFa;
        eval.ExpertNotesFa = expertNotesFa; eval.Recommendation = recommendation; eval.OverallScore = overallScore;
        if (correctFinal && eval.Status == AdmissionEvaluationStatus.Final)
        {
            if (string.IsNullOrWhiteSpace(correctionReason)) return Fail("ثبت دلیل اصلاح نتیجهٔ نهایی الزامی است.");
            // حفظ نتیجهٔ قبلی: امتیازهای فعلی soft-delete می‌شوند (سوابق تاریخی باقی می‌مانند)
            var oldScores = await db.AdmissionEvaluationScores.IgnoreQueryFilters()
                .Where(s => s.EvaluationId == eval.Id && !s.IsDeleted).ToListAsync();
            foreach (var os in oldScores) os.IsDeleted = true;
        }
        if (criterionIds is not null)
        {
            for (int i = 0; i < criterionIds.Length; i++)
            {
                var cid = criterionIds[i];
                var sc = scores is not null && i < scores.Length ? scores[i] : null;
                var cm = comments is not null && i < comments.Length ? comments[i] : null;
                var existing = await db.AdmissionEvaluationScores.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.EvaluationId == eval.Id && x.CriterionId == cid && !x.IsDeleted);
                if (existing is null) { existing = new AdmissionEvaluationScore { SchoolId = sid, EvaluationId = eval.Id, CriterionId = cid }; db.AdmissionEvaluationScores.Add(existing); }
                existing.Score = sc; existing.CommentFa = cm;
            }
        }
        await db.SaveChangesAsync();
        if (finalize)
        {
            await assessment.FinalizeEvaluationAsync(eval.Id, uid);
            eval.Status = AdmissionEvaluationStatus.Final;
            eval.FinalizedAtUtc ??= DateTime.UtcNow;
            await db.SaveChangesAsync();
            await auditService.LogAsync(nameof(AdmissionInterviewEvaluation), eval.Id.ToString(), AuditAction.Update,
                summaryFa: correctFinal ? $"نتیجهٔ نهایی ارزیابی مصاحبه اصلاح شد. دلیل: {correctionReason!.Trim()}" : "ارزیابی مصاحبه نهایی و در امتیاز وزنی لحاظ شد.");
            TempData["Success"] = correctFinal ? "نتیجهٔ نهایی اصلاح و ثبت شد." : "ارزیابی مصاحبه ثبت نهایی شد.";
            return exitAfterSave ? RedirectToAction(nameof(Interviews)) : RedirectToAction(nameof(Evaluate), new { sessionId });
        }
        if (eval.Status != AdmissionEvaluationStatus.Final) eval.Status = AdmissionEvaluationStatus.Draft;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(AdmissionInterviewEvaluation), eval.Id.ToString(), AuditAction.Create, summaryFa: "پیش‌نویس ارزیابی مصاحبه ذخیره شد.");
        TempData["Success"] = "پیش‌نویس ارزیابی ذخیره شد.";
        return exitAfterSave ? RedirectToAction(nameof(Interviews)) : RedirectToAction(nameof(Evaluate), new { sessionId });
    }
}