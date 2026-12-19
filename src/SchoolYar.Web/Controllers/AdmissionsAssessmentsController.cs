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
    IFileStorage fileStorage,
    AdmissionCapacityService capacityService) : Controller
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

    /// <summary>فرم تعیین/تغییر وقت مصاحبه (Phase 7.1.4.2 §3 / 7.1.4.3 TASK 01) — با انتخاب متقاضی واجد شرایط وقتی شناسهٔ درخواست ارائه نشده.</summary>
    [HttpGet("Interviews/Schedule")]
    [HasPermission(Permissions.AdmissionInterviewSchedule)]
    public async Task<IActionResult> Schedule(Guid? requestId, Guid? sessionId)
    {
        var sid = SchoolId;
        if (sid == Guid.Empty) return NotFound();
        AdmissionRequest? req = requestId is Guid rid ? await LoadOwnedRequestAsync(rid) : null;
        if (requestId is not null && req is null) return NotFound();
        var vm = new InterviewScheduleViewModel { RequestId = req?.Id ?? Guid.Empty };
        if (req is null)
        {
            var yid = await AcademicYearContext.ResolveDisplayYearAsync(Request.Cookies, sid, db);
            var hasPolicy = await db.AdmissionAssessmentPolicies.IgnoreQueryFilters().AsNoTracking()
                .AnyAsync(p => p.SchoolId == sid && p.AcademicYearId == yid && p.IsActive && !p.IsDeleted);
            if (!hasPolicy)
            {
                vm.NoPolicyMessage = "برای این سال تحصیلی سیاست ارزیابی تعریف نشده است. برای تعیین وقت مصاحبه ابتدا سیاست ارزیابی را تعریف کنید.";
                vm.PolicyManageUrl = Url.Action("Policy", "AdmissionsAssessments");
                vm.Error = vm.NoPolicyMessage;
                return View(vm);
            }
            var activeReqIds = await db.AdmissionInterviewSessions.IgnoreQueryFilters().AsNoTracking()
                .Where(s => s.SchoolId == sid && !s.IsDeleted && (s.Status == AdmissionInterviewStatus.Scheduled || s.Status == AdmissionInterviewStatus.Confirmed))
                .Select(s => s.AdmissionRequestId).Distinct().ToListAsync();
            var applicants = await db.AdmissionRequests.IgnoreQueryFilters().AsNoTracking()
                .Where(a => a.SchoolId == sid && a.AcademicYearId == yid && !a.IsDeleted && !activeReqIds.Contains(a.Id))
                .OrderBy(a => a.ApplicantFirstName).Take(200).ToListAsync();
            vm.ApplicantOptions = applicants.Select(a => new SelectListItem(a.ApplicantFirstName + " " + a.ApplicantLastName + " — " + (string.IsNullOrWhiteSpace(a.TrackingCode) ? "بدون کد" : a.TrackingCode), a.Id.ToString())).ToList();
            if (applicants.Count == 0) vm.Error = "متقاضی واجد شرایطی برای تعیین وقت مصاحبه وجود ندارد.";
            vm.Error = TempData["Error"] as string ?? vm.Error;
            return View(vm);
        }
        AdmissionInterviewSession? existing = null;
        if (sessionId is Guid sidn)
            existing = await db.AdmissionInterviewSessions.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == sidn && s.AdmissionRequestId == requestId && !s.IsDeleted);
        vm = await BuildScheduleVmAsync(req, existing);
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

    // ===================== Phase 7.1.4.3 — آزمون‌های ورودی =====================

    private async Task<AdmissionEntranceExam?> LoadExamAsync(Guid examId) =>
        await db.AdmissionEntranceExams.IgnoreQueryFilters().AsNoTracking()
            .Include(e => e.Subjects).Include(e => e.Registrations).ThenInclude(r => r.Scores)
            .FirstOrDefaultAsync(e => e.Id == examId && e.SchoolId == SchoolId && !e.IsDeleted);

    /// <summary>داشبورد مدیریت آزمون‌های ورودی (Phase 7.1.4.3 §3) — همهٔ آمار از دادهٔ واقعی.</summary>
    [HttpGet("Exams")]
    [HasPermission(Permissions.AdmissionAssessmentView)]
    public async Task<IActionResult> Exams(Guid? yearId, int? grade, string? status, DateTime? from, DateTime? to, string? q)
    {
        var sid = SchoolId;
        if (sid == Guid.Empty) return View(new EntranceExamListViewModel());
        var yid = yearId ?? await AcademicYearContext.ResolveDisplayYearAsync(Request.Cookies, sid, db);
        var model = new EntranceExamListViewModel { SelectedYearId = yid, SelectedGrade = grade, SelectedStatus = status, From = from, To = to, Search = q };
        model.YearOptions = await db.AcademicYears.Where(y => y.SchoolId == sid).OrderByDescending(y => y.StartJalaliYear)
            .Select(y => new SelectListItem(y.Title, y.Id.ToString(), y.Id == yid)).ToListAsync();
        var examsQ = db.AdmissionEntranceExams.IgnoreQueryFilters().AsNoTracking()
            .Include(e => e.Subjects).Include(e => e.Registrations).ThenInclude(r => r.Scores)
            .Where(e => e.SchoolId == sid && !e.IsDeleted && (yearId == null || e.AcademicYearId == yearId));
        if (grade is int g) examsQ = examsQ.Where(e => e.TargetGradeLevel == g);
        if (!string.IsNullOrWhiteSpace(status) && int.TryParse(status, out var st)) examsQ = examsQ.Where(e => (int)e.Status == st);
        if (from is not null) examsQ = examsQ.Where(e => e.ExamAtUtc >= from.Value);
        if (to is not null) examsQ = examsQ.Where(e => e.ExamAtUtc < to.Value.AddDays(1));
        if (!string.IsNullOrWhiteSpace(q)) { var ql = q.Trim(); examsQ = examsQ.Where(e => e.TitleFa.Contains(ql)); }
        var exams = await examsQ.OrderByDescending(e => e.ExamAtUtc ?? DateTime.MaxValue).ToListAsync();
        model.Grades = exams.Select(e => e.TargetGradeLevel).Where(x => x.HasValue).Select(x => x!.Value).Distinct().OrderBy(x => x).ToList();
        var nowUtc = DateTime.UtcNow;
        bool AwaitingScores(AdmissionEntranceExam e) => e.Status != AdmissionExamStatus.Cancelled
            && e.Registrations.Any(r => !r.IsDeleted && r.AttendanceStatus == AdmissionExamAttendance.Present
                && e.Subjects.Any(s => !s.IsDeleted && s.IsRequired && r.Scores.All(sc => sc.IsDeleted || sc.SubjectId != s.Id || sc.Score == null)));
        model.Cards =
        [
            new() { LabelFa = "کل آزمون‌ها", Count = exams.Count, FilterKey = "", ColorClass = "text-primary" },
            new() { LabelFa = "آزمون‌های آینده", Count = exams.Count(e => e.ExamAtUtc >= nowUtc && e.Status != AdmissionExamStatus.Cancelled), FilterKey = "upcoming", ColorClass = "text-info" },
            new() { LabelFa = "آزمون‌های برگزارشده", Count = exams.Count(e => e.ExamAtUtc < nowUtc && e.Status != AdmissionExamStatus.Cancelled), FilterKey = "held", ColorClass = "text-primary" },
            new() { LabelFa = "تعداد داوطلبان", Count = exams.Sum(e => e.Registrations.Count(r => !r.IsDeleted)), FilterKey = "", ColorClass = "text-primary" },
            new() { LabelFa = "در انتظار ثبت نمره", Count = exams.Count(AwaitingScores), FilterKey = "awaitScores", ColorClass = "text-warning" },
            new() { LabelFa = "نتایج نهایی‌شده", Count = exams.Count(e => e.Status == AdmissionExamStatus.Finalized), FilterKey = "finalized", ColorClass = "text-success" },
        ];
        model.Exams = exams.Select(e =>
        {
            var regs = e.Registrations.Where(r => !r.IsDeleted).ToList();
            var subs = e.Subjects.Where(s => !s.IsDeleted).ToList();
            var present = regs.Count(r => r.AttendanceStatus == AdmissionExamAttendance.Present);
            var absent = regs.Count(r => r.AttendanceStatus is AdmissionExamAttendance.Absent or AdmissionExamAttendance.JustifiedAbsent or AdmissionExamAttendance.Withdrawn);
            var entered = regs.Where(r => r.AttendanceStatus == AdmissionExamAttendance.Present)
                .Sum(r => r.Scores.Count(sc => !sc.IsDeleted && sc.Score != null));
            var expected = present * subs.Count;
            return new EntranceExamRow
            {
                Id = e.Id, TitleFa = e.TitleFa,
                YearTitle = model.YearOptions.FirstOrDefault(o => o.Value == e.AcademicYearId.ToString())?.Text,
                TargetGradeLevel = e.TargetGradeLevel, GradeFa = e.TargetGradeLevel is int gl2 ? GradeFa(gl2) : "همهٔ پایه‌ها",
                ExamDateJalali = e.ExamAtUtc is DateTime eu ? PersianDateHelper.ToJalaliString(PersianDateHelper.UtcToLocal(eu)) : null,
                ExamTimeFa = e.ExamAtUtc is DateTime eu2 ? PersianDateHelper.UtcToLocal(eu2).ToString("HH:mm") : null,
                LocationFa = e.LocationFa, SeatCapacity = e.SeatCapacity, RegisteredCount = regs.Count,
                SubjectCount = subs.Count, PresentCount = present, AbsentCount = absent,
                ScoreCompletionPercent = expected > 0 ? Math.Min(100m, Math.Round(entered * 100m / expected, 1)) : 0m,
                Status = e.Status, StatusFa = AdmissionAssessmentRules.ToFa(e.Status),
                StatusClass = e.Status switch { AdmissionExamStatus.Scheduled => "status-active", AdmissionExamStatus.ResultsEntered => "status-info", AdmissionExamStatus.Finalized => "status-active", AdmissionExamStatus.Cancelled => "status-danger", _ => "status-muted" },
            };
        }).ToList();
        var perms = await PermsAsync();
        model.CanManage = perms.Contains("*") || perms.Contains(Permissions.AdmissionExamManage);
        model.CanScore = perms.Contains("*") || perms.Contains(Permissions.AdmissionExamScoreEntry);
        model.CanFinalize = perms.Contains("*") || perms.Contains(Permissions.AdmissionExamResultApprove);
        model.CanCorrect = perms.Contains("*") || perms.Contains(Permissions.AdmissionExamResultCorrect);
        return View(model);
    }
    private async Task LoadExamEditorOptionsAsync(Guid sid, EntranceExamEditorViewModel model)
    {
        model.YearOptions = await db.AcademicYears.Where(y => y.SchoolId == sid).OrderByDescending(y => y.StartJalaliYear)
            .Select(y => new SelectListItem(y.Title, y.Id.ToString())).ToListAsync();
        var grades = await db.Classrooms.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.SchoolId == sid && !c.IsDeleted && c.GradeLevel > 0)
            .Select(c => c.GradeLevel).Distinct().OrderBy(g => g).ToListAsync();
        model.GradeOptions = grades.Select(g => new SelectListItem(GradeFa(g), g.ToString())).ToList();
        var users = await userManager.Users.AsNoTracking().OrderBy(u => u.FirstName)
            .Select(u => new { u.Id, u.FirstName, u.LastName }).ToListAsync();
        model.UserOptions = users.Select(u => new SelectListItem((u.FirstName + " " + u.LastName).Trim(), u.Id.ToString())).ToList();
        var stages = await db.AdmissionAssessmentPolicyStages.IgnoreQueryFilters().AsNoTracking()
            .Include(s => s.Policy)
            .Where(s => s.SchoolId == sid && !s.IsDeleted && s.StageType == AdmissionAssessmentStageType.AcademicExam && s.Policy != null && !s.Policy.IsDeleted)
            .ToListAsync();
        model.ExamStageOptions = stages.Select(s => new SelectListItem((s.Policy?.TitleFa ?? "—") + " : " + s.TitleFa, s.Id.ToString())).ToList();
    }

    private void MarkExamEditorSelections(EntranceExamEditorViewModel model)
    {
        if (model.AcademicYearId is Guid ay) foreach (var o in model.YearOptions) o.Selected = o.Value == ay.ToString();
        if (model.TargetGradeLevel is int tg) foreach (var o in model.GradeOptions) o.Selected = o.Value == tg.ToString();
        if (model.ResponsibleUserId is Guid ru) foreach (var o in model.UserOptions) o.Selected = o.Value == ru.ToString();
        if (model.PolicyStageId is Guid ps) foreach (var o in model.ExamStageOptions) o.Selected = o.Value == ps.ToString();
    }

    /// <summary>ویرایشگر آزمون ورودی — Full Page با دروس پویا (Phase 7.1.4.3 §4).</summary>
    [HttpGet("Exams/Editor")]
    [HasPermission(Permissions.AdmissionExamManage)]
    public async Task<IActionResult> ExamEditor(Guid? id)
    {
        var sid = SchoolId;
        if (sid == Guid.Empty) return View(new EntranceExamEditorViewModel());
        var model = new EntranceExamEditorViewModel();
        await LoadExamEditorOptionsAsync(sid, model);
        if (id is Guid eid)
        {
            var e = await db.AdmissionEntranceExams.IgnoreQueryFilters().AsNoTracking()
                .Include(x => x.Subjects).FirstOrDefaultAsync(x => x.Id == eid && x.SchoolId == sid && !x.IsDeleted);
            if (e is null) return NotFound();
            model.ExamId = e.Id; model.TitleFa = e.TitleFa; model.AcademicYearId = e.AcademicYearId;
            model.TargetGradeLevel = e.TargetGradeLevel; model.ExamAtUtc = e.ExamAtUtc;
            if (e.ExamAtUtc is DateTime eu) { var loc = PersianDateHelper.UtcToLocal(eu); model.DateJalali = PersianDateHelper.ToJalaliString(loc); model.StartTime = loc.ToString("HH:mm"); }
            model.DurationMinutes = e.DurationMinutes; model.LocationFa = e.LocationFa; model.SeatCapacity = e.SeatCapacity;
            model.ResponsibleUserId = e.ResponsibleUserId; model.Status = e.Status; model.StatusFa = AdmissionAssessmentRules.ToFa(e.Status);
            model.DescriptionFa = e.DescriptionFa; model.PolicyStageId = e.PolicyStageId;
            model.Subjects = e.Subjects.Where(s => !s.IsDeleted).OrderBy(s => s.OrderNo).Select(s => new ExamSubjectEditor
            {
                Id = s.Id, TitleFa = s.TitleFa, MaxScore = s.MaxScore, MinPassScore = s.MinPassScore,
                Coefficient = s.Coefficient, DecimalPlaces = s.DecimalPlaces, IsRequired = s.IsRequired, OrderNo = s.OrderNo,
            }).ToList();
        }
        else
        {
            model.AcademicYearId = await AcademicYearContext.ResolveDisplayYearAsync(Request.Cookies, sid, db);
            model.Subjects.Add(new ExamSubjectEditor { OrderNo = 1 });
        }
        MarkExamEditorSelections(model);
        model.Error = TempData["Error"] as string;
        return View(model);
    }
    /// <summary>ذخیرهٔ آزمون ورودی — اعتبارسنجی دروس/ضریب/تاریخ و کنترل ساختار در صورت وجود نمره (Phase 7.1.4.3 §4).</summary>
    [HttpPost("Exams/Save")]
    [HasPermission(Permissions.AdmissionExamManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveExam(EntranceExamEditorViewModel model)
    {
        var sid = SchoolId;
        if (sid == Guid.Empty) return Forbid();
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(model.TitleFa)) errors.Add("عنوان آزمون الزامی است.");
        if (model.AcademicYearId is not Guid ayid2 || !await db.AcademicYears.IgnoreQueryFilters().AsNoTracking().AnyAsync(y => y.Id == ayid2 && y.SchoolId == sid && !y.IsDeleted))
            errors.Add("سال تحصیلی معتبر انتخاب شود.");
        if (model.TargetGradeLevel is int gl3 && gl3 > 0 && !await db.Classrooms.IgnoreQueryFilters().AsNoTracking().AnyAsync(c => c.SchoolId == sid && c.GradeLevel == gl3 && !c.IsDeleted))
            errors.Add($"پایهٔ {GradeFa(gl3)} در این مدرسه کلاسی ندارد.");
        DateTime? examAtUtc = null;
        if (!string.IsNullOrWhiteSpace(model.DateJalali))
        {
            if (!PersianDateHelper.TryParseJalali(model.DateJalali, out var jday)) errors.Add("تاریخ شمسی آزمون معتبر نیست.");
            else if (string.IsNullOrWhiteSpace(model.StartTime)) errors.Add("ساعت شروع آزمون را وارد کنید.");
            else if (!TimeSpan.TryParse(model.StartTime, out var sts)) errors.Add("ساعت شروع آزمون معتبر نیست.");
            else examAtUtc = PersianDateHelper.LocalToUtc(jday.Date + sts);
        }
        if (model.DurationMinutes is < 5 or > 600) errors.Add("مدت آزمون باید بین ۵ تا ۶۰۰ دقیقه باشد.");
        if (model.Subjects.Count == 0) errors.Add("دست‌کم یک درس تعریف کنید.");
        foreach (var s in model.Subjects)
        {
            if (string.IsNullOrWhiteSpace(s.TitleFa)) { errors.Add("عنوان هر درس الزامی است."); break; }
            if (s.MaxScore <= 0) { errors.Add("حداکثر نمرهٔ هر درس باید مثبت باشد."); break; }
            if (s.Coefficient <= 0) { errors.Add("ضریب هر درس باید مثبت و معتبر باشد."); break; }
            if (s.MinPassScore is decimal mp2 && (mp2 < 0 || mp2 > s.MaxScore)) { errors.Add($"حداقل نمرهٔ قبولی «{s.TitleFa}» نمی‌تواند بیشتر از حداکثر نمره باشد."); break; }
            if (s.DecimalPlaces > 4) { errors.Add("تعداد ارقام اعشار مجاز نباید بیشتر از ۴ باشد."); break; }
        }
        AdmissionEntranceExam? exam = null;
        bool hasScores = false;
        if (model.ExamId is Guid exid)
        {
            exam = await db.AdmissionEntranceExams.IgnoreQueryFilters()
                .Include(e => e.Subjects)
                .Include(e => e.Registrations).ThenInclude(r => r.Scores)
                .FirstOrDefaultAsync(e => e.Id == exid && e.SchoolId == sid && !e.IsDeleted);
            if (exam is null) return NotFound();
            hasScores = exam.Registrations.Any(r => !r.IsDeleted && r.Scores.Any(sc => !sc.IsDeleted && sc.Score != null));
            if (exam.Status == AdmissionExamStatus.Finalized)
                errors.Add("آزمون نهایی‌شده قابل ویرایش ساختاری نیست؛ برای اصلاح نمرات از صفحهٔ ثبت نمرات استفاده کنید.");
        }
        if (hasScores && exam is not null)
        {
            var postedIds = model.Subjects.Where(s => s.Id is Guid sid2).Select(s => s.Id!.Value).ToHashSet();
            if (exam.Subjects.Any(s => !s.IsDeleted && !postedIds.Contains(s.Id)))
                errors.Add("حذف درسِ دارای نمرهٔ ثبت‌شده مجاز نیست (حفظ سوابق).");
            foreach (var se in model.Subjects.Where(s => s.Id is Guid))
            {
                var sub = exam.Subjects.FirstOrDefault(s => s.Id == se.Id!.Value && !s.IsDeleted);
                if (sub is null) continue;
                var maxExisting = exam.Registrations.Where(r => !r.IsDeleted)
                    .SelectMany(r => r.Scores)
                    .Where(sc => !sc.IsDeleted && sc.SubjectId == sub.Id && sc.Score != null)
                    .Select(sc => sc.Score!.Value).DefaultIfEmpty(0m).Max();
                if (se.MaxScore < maxExisting) errors.Add($"حداکثر نمرهٔ «{se.TitleFa}» کمتر از نمرهٔ ثبت‌شدهٔ موجود ({maxExisting:0.##}) است.");
            }
        }
        if (errors.Count > 0)
        {
            model.Error = string.Join(" | ", errors);
            await LoadExamEditorOptionsAsync(sid, model);
            MarkExamEditorSelections(model);
            return View(nameof(ExamEditor), model);
        }
        if (exam is null) { exam = new AdmissionEntranceExam { SchoolId = sid }; db.AdmissionEntranceExams.Add(exam); }
        exam.AcademicYearId = model.AcademicYearId ?? Guid.Empty;
        exam.TitleFa = model.TitleFa.Trim(); exam.TargetGradeLevel = model.TargetGradeLevel;
        exam.ExamAtUtc = examAtUtc; exam.DurationMinutes = model.DurationMinutes;
        exam.LocationFa = model.LocationFa; exam.SeatCapacity = model.SeatCapacity;
        exam.ResponsibleUserId = model.ResponsibleUserId; exam.DescriptionFa = model.DescriptionFa;
        exam.PolicyStageId = model.PolicyStageId;
        if (exam.Status is AdmissionExamStatus.Draft or AdmissionExamStatus.Scheduled)
            exam.Status = examAtUtc is not null ? AdmissionExamStatus.Scheduled : AdmissionExamStatus.Draft;
        var postedSubjectIds = model.Subjects.Where(s => s.Id is Guid xid).Select(s => s.Id!.Value).ToHashSet();
        foreach (var se in model.Subjects)
        {
            AdmissionExamSubject? sub = null;
            if (se.Id is Guid sid3) sub = await db.AdmissionExamSubjects.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.Id == sid3 && !s.IsDeleted);
            if (sub is null) { sub = new AdmissionExamSubject { SchoolId = sid, ExamId = exam.Id }; db.AdmissionExamSubjects.Add(sub); }
            sub.TitleFa = se.TitleFa.Trim(); sub.MaxScore = se.MaxScore; sub.MinPassScore = se.MinPassScore;
            sub.Coefficient = se.Coefficient <= 0 ? 1m : se.Coefficient; sub.DecimalPlaces = se.DecimalPlaces;
            sub.IsRequired = se.IsRequired; sub.OrderNo = se.OrderNo;
        }
        if (!hasScores)
        {
            var stale = await db.AdmissionExamSubjects.IgnoreQueryFilters()
                .Where(s => s.ExamId == exam.Id && !s.IsDeleted && !postedSubjectIds.Contains(s.Id)).ToListAsync();
            foreach (var s in stale) s.IsDeleted = true;
        }
        await db.SaveChangesAsync();
        await calendarSync.SyncAdmissionExamAsync(sid, exam.Id, exam.TitleFa, exam.ExamAtUtc, exam.Status != AdmissionExamStatus.Cancelled);
        await auditService.LogAsync(nameof(AdmissionEntranceExam), exam.Id.ToString(), AuditAction.Update, summaryFa: $"آزمون ورودی «{exam.TitleFa}» ذخیره شد.");
        TempData["Success"] = "آزمون ورودی ذخیره شد.";
        return RedirectToAction(nameof(ExamCandidates), new { id = exam.Id });
    }
    /// <summary>مدیریت داوطلبان آزمون ورودی — متقاضیان واجد شرایط + ثبت‌شدگان + ظرفیت (Phase 7.1.4.3 §5).</summary>
    [HttpGet("Exams/{id:guid}/Candidates")]
    [HasPermission(Permissions.AdmissionAssessmentView)]
    public async Task<IActionResult> ExamCandidates(Guid id, int? grade, string? q)
    {
        var sid = SchoolId;
        if (sid == Guid.Empty) return NotFound();
        var exam = await LoadExamAsync(id);
        if (exam is null) return NotFound();
        var model = new ExamCandidatesViewModel
        {
            ExamId = exam.Id, ExamTitleFa = exam.TitleFa,
            GradeFa = exam.TargetGradeLevel is int gl4 ? GradeFa(gl4) : "همهٔ پایه‌ها",
            ExamDateJalali = exam.ExamAtUtc is DateTime eu3 ? PersianDateHelper.ToJalaliString(PersianDateHelper.UtcToLocal(eu3)) : null,
            StatusFa = AdmissionAssessmentRules.ToFa(exam.Status), IsFinalized = exam.Status == AdmissionExamStatus.Finalized,
            IsCancelled = exam.Status == AdmissionExamStatus.Cancelled,
            SeatCapacity = exam.SeatCapacity ?? 0, SelectedGrade = grade, Search = q,
        };
        var regs = exam.Registrations.Where(r => !r.IsDeleted).ToList();
        model.RegisteredCount = regs.Count;
        var subs = exam.Subjects.Where(s => !s.IsDeleted).ToList();
        var reqs = await db.AdmissionRequests.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.SchoolId == sid && a.AcademicYearId == exam.AcademicYearId && !a.IsDeleted)
            .OrderBy(a => a.ApplicantFirstName).ToListAsync();
        model.Grades = reqs.Select(r => r.DesiredGrade).Where(x => x > 0).Distinct().OrderBy(x => x).ToList();
        var regByReq = regs.GroupBy(r => r.AdmissionRequestId).ToDictionary(g => g.Key, g => g.First());
        var rows = new List<ExamCandidateRow>();
        foreach (var a in reqs)
        {
            if (!string.IsNullOrWhiteSpace(q))
            {
                var ql2 = q.Trim().ToLower();
                if (!(a.ApplicantFirstName + " " + a.ApplicantLastName).ToLower().Contains(ql2) && !(a.TrackingCode ?? "").ToLower().Contains(ql2)) continue;
            }
            if (grade is int g4 && a.DesiredGrade != g4) continue;
            var row = new ExamCandidateRow
            {
                AdmissionRequestId = a.Id,
                ApplicantName = a.ApplicantFirstName + " " + a.ApplicantLastName,
                TrackingCode = string.IsNullOrWhiteSpace(a.TrackingCode) ? "—" : a.TrackingCode,
                PhotoUrl = string.IsNullOrEmpty(a.PhotoPath) ? null : PhotoUrlFor(DocumentOwnerType.AdmissionRequest, a.Id),
                Initials = InitialsOf(a.ApplicantFirstName, a.ApplicantLastName),
                GradeLevel = a.DesiredGrade, GradeFa = GradeFa(a.DesiredGrade),
            };
            if (regByReq.TryGetValue(a.Id, out var reg))
            {
                row.IsRegistered = true; row.RegistrationId = reg.Id; row.ExamNumber = reg.ExamNumber;
                row.Attendance = reg.AttendanceStatus;
                row.AttendanceFa = AdmissionAssessmentRules.ToFa(reg.AttendanceStatus);
                row.AttendanceClass = reg.AttendanceStatus switch { AdmissionExamAttendance.Present => "status-active", AdmissionExamAttendance.NotMarked => "status-muted", _ => "status-danger" };
                row.ScoredSubjectCount = reg.Scores.Count(s => !s.IsDeleted && s.Score != null);
                row.TotalSubjects = subs.Count;
                row.Eligible = true;
            }
            else
            {
                if (exam.TargetGradeLevel is int tgl && a.DesiredGrade != tgl)
                    row.IneligibilityReason = $"پایهٔ متقاضی ({GradeFa(a.DesiredGrade)}) با پایهٔ هدف آزمون ({GradeFa(tgl)}) متفاوت است.";
                else if (exam.PolicyStageId is Guid exStg)
                {
                    var policy = await assessment.ResolvePolicyAsync(sid, a.AcademicYearId, a.DesiredGrade > 0 ? a.DesiredGrade : null, a.ApplicationType);
                    var policyId = policy?.Id ?? Guid.Empty;
                    var stgOk = await db.AdmissionAssessmentPolicyStages.IgnoreQueryFilters().AnyAsync(s => s.Id == exStg && s.PolicyId == policyId && !s.IsDeleted);
                    if (!stgOk) row.IneligibilityReason = "این آزمون به مرحلهٔ سیاست ارزیابی متقاضی تعلق ندارد.";
                }
                if (row.IneligibilityReason is null && model.SeatCapacity > 0 && model.RegisteredCount >= model.SeatCapacity)
                    row.IneligibilityReason = "ظرفیت آزمون تکمیل است.";
                row.Eligible = row.IneligibilityReason is null;
            }
            rows.Add(row);
        }
        model.Candidates = rows;
        var perms = await PermsAsync();
        model.CanManage = perms.Contains("*") || perms.Contains(Permissions.AdmissionExamManage);
        model.CanMarkAttendance = model.CanManage || perms.Contains("*") || perms.Contains(Permissions.AdmissionExamScoreEntry);
        model.CanRemoveScored = perms.Contains("*") || perms.Contains(Permissions.AdmissionExamResultCorrect);
        model.Error = TempData["Error"] as string;
        return View(model);
    }
    /// <summary>افزودن متقاضی (تکی/گروهی) به آزمون — کنترل تکراری، ظرفیت، مدرسه، سال، پایه و مرحلهٔ سیاست (Phase 7.1.4.3 §5).</summary>
    [HttpPost("Exams/{id:guid}/Register")]
    [HasPermission(Permissions.AdmissionExamManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RegisterExamCandidates(Guid id, Guid[] admissionRequestIds)
    {
        var sid = SchoolId;
        var exam = await db.AdmissionEntranceExams.IgnoreQueryFilters()
            .Include(e => e.Registrations)
            .FirstOrDefaultAsync(e => e.Id == id && e.SchoolId == sid && !e.IsDeleted);
        if (exam is null) return NotFound();
        if (exam.Status is AdmissionExamStatus.Finalized or AdmissionExamStatus.Cancelled)
        { TempData["Error"] = "امکان ثبت‌داوطلب در آزمون نهایی‌شده یا لغو‌شده وجود ندارد."; return RedirectToAction(nameof(ExamCandidates), new { id }); }
        if (admissionRequestIds is null || admissionRequestIds.Length == 0)
        { TempData["Error"] = "هیچ متقاضی‌ای انتخاب نشده است."; return RedirectToAction(nameof(ExamCandidates), new { id }); }
        var added = 0; var skipped = new List<string>();
        var existingReqIds = exam.Registrations.Where(r => !r.IsDeleted).Select(r => r.AdmissionRequestId).ToHashSet();
        int nextNumber = exam.Registrations.Where(r => !r.IsDeleted).Select(r => int.TryParse(r.ExamNumber, out var n) ? n : 0).DefaultIfEmpty(0).Max() + 1;
        foreach (var rid in admissionRequestIds.Distinct())
        {
            if (existingReqIds.Contains(rid)) { skipped.Add("تکراری"); continue; }
            var a = await db.AdmissionRequests.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == rid && x.SchoolId == sid && !x.IsDeleted);
            if (a is null) { skipped.Add("خارج از مدرسه"); continue; }
            if (a.AcademicYearId != exam.AcademicYearId) { skipped.Add("سال تحصیلی متفاوت"); continue; }
            if (exam.TargetGradeLevel is int tgl && a.DesiredGrade != tgl) { skipped.Add($"پایه متفاوت ({GradeFa(a.DesiredGrade)})"); continue; }
            if (exam.SeatCapacity is int cap && exam.Registrations.Count(r => !r.IsDeleted) + added >= cap) { skipped.Add("ظرفیت تکمیل"); continue; }
            if (exam.PolicyStageId is Guid exStg2)
            {
                var policy = await assessment.ResolvePolicyAsync(sid, a.AcademicYearId, a.DesiredGrade > 0 ? a.DesiredGrade : null, a.ApplicationType);
                var policyId2 = policy?.Id ?? Guid.Empty;
                var stgOk = await db.AdmissionAssessmentPolicyStages.IgnoreQueryFilters().AnyAsync(s => s.Id == exStg2 && s.PolicyId == policyId2 && !s.IsDeleted);
                if (!stgOk) { skipped.Add("مرحلهٔ سیاست مرتبط نیست"); continue; }
            }
            db.AdmissionExamRegistrations.Add(new AdmissionExamRegistration
            {
                SchoolId = sid, ExamId = exam.Id, AdmissionRequestId = rid,
                ExamNumber = nextNumber.ToString("000"), AttendanceStatus = AdmissionExamAttendance.NotMarked,
            });
            existingReqIds.Add(rid); added++; nextNumber++;
        }
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(AdmissionExamRegistration), exam.Id.ToString(), AuditAction.Create, summaryFa: $"{added} داوطلب به آزمون «{exam.TitleFa}» اضافه شد.");
        TempData[added > 0 ? "Success" : "Error"] = added > 0 ? $"{added} داوطلب ثبت‌شد." : $"هیچ داوطلبی ثبت نشد ({string.Join("، ", skipped.Distinct())}).";
        return RedirectToAction(nameof(ExamCandidates), new { id });
    }

    /// <summary>حذف داوطلب از آزمون — داوطلب دارای نمره فقط با مجوز + دلیل + حفظ سوابق (Phase 7.1.4.3 §5).</summary>
    [HttpPost("Exams/{id:guid}/Remove")]
    [HasPermission(Permissions.AdmissionExamManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveExamCandidate(Guid id, Guid registrationId, string? reason)
    {
        var sid = SchoolId;
        var exam = await db.AdmissionEntranceExams.IgnoreQueryFilters().FirstOrDefaultAsync(e => e.Id == id && e.SchoolId == sid && !e.IsDeleted);
        if (exam is null) return NotFound();
        var reg = await db.AdmissionExamRegistrations.IgnoreQueryFilters().Include(r => r.Scores)
            .FirstOrDefaultAsync(r => r.Id == registrationId && r.ExamId == id && !r.IsDeleted);
        if (reg is null) return NotFound();
        var hasScores = reg.Scores.Any(s => !s.IsDeleted && s.Score != null);
        if (hasScores)
        {
            var perms = await PermsAsync();
            if (!(perms.Contains("*") || perms.Contains(Permissions.AdmissionExamResultCorrect)))
            { TempData["Error"] = "حذف داوطلب دارای نمره نیازمند مجوز اصلاح نتایج است."; return RedirectToAction(nameof(ExamCandidates), new { id }); }
            if (string.IsNullOrWhiteSpace(reason))
            { TempData["Error"] = "برای حذف داوطلب دارای نمره، ثبت دلیل الزامی است."; return RedirectToAction(nameof(ExamCandidates), new { id }); }
        }
        reg.IsDeleted = true;
        if (hasScores) reg.NotesFa = (reg.NotesFa + " | ").TrimStart(' ', '|') + "دلیل حذف: " + reason!.Trim();
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(AdmissionExamRegistration), reg.Id.ToString(), AuditAction.Update, summaryFa: $"داوطلب آزمون «{exam.TitleFa}» حذف شد.{(hasScores ? " دلیل: " + reason!.Trim() : "")}");
        TempData["Success"] = "داوطلب از آزمون حذف شد." + (hasScores ? " سوابق نمرات حفظ گردید." : "");
        return RedirectToAction(nameof(ExamCandidates), new { id });
    }
    /// <summary>ثبت/تغییر وضعیت حضور داوطلب — تغییر وضعیت داوطلب دارای نمره نیازمند دلیل + Audit (Phase 7.1.4.3 §6).</summary>
    [HttpPost("Exams/{id:guid}/Attendance")]
    [HasPermission(Permissions.AdmissionExamManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetExamAttendance(Guid id, Guid registrationId, string attendance, string? reason)
    {
        var sid = SchoolId;
        var exam = await db.AdmissionEntranceExams.IgnoreQueryFilters().FirstOrDefaultAsync(e => e.Id == id && e.SchoolId == sid && !e.IsDeleted);
        if (exam is null) return NotFound();
        if (exam.Status == AdmissionExamStatus.Finalized)
        { TempData["Error"] = "آزمون نهایی شده است؛ تغییر حضور از طریق اصلاح نتایج انجام شود."; return RedirectToAction(nameof(ExamCandidates), new { id }); }
        var reg = await db.AdmissionExamRegistrations.IgnoreQueryFilters().Include(r => r.Scores)
            .FirstOrDefaultAsync(r => r.Id == registrationId && r.ExamId == id && !r.IsDeleted);
        if (reg is null) return NotFound();
        if (!Enum.TryParse<AdmissionExamAttendance>(attendance, out var att))
        { TempData["Error"] = "وضعیت حضور نامعتبر است."; return RedirectToAction(nameof(ExamCandidates), new { id }); }
        var hasScores = reg.Scores.Any(s => !s.IsDeleted && s.Score != null);
        if (hasScores && reg.AttendanceStatus != att && string.IsNullOrWhiteSpace(reason))
        { TempData["Error"] = "تغییر وضعیت داوطلب دارای نمره نیازمند ثبت دلیل است."; return RedirectToAction(nameof(ExamCandidates), new { id }); }
        reg.AttendanceStatus = att;
        if (hasScores && !string.IsNullOrWhiteSpace(reason)) reg.NotesFa = (reg.NotesFa + " | ").TrimStart(' ', '|') + "تغییر وضعیت: " + reason!.Trim();
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(AdmissionExamRegistration), reg.Id.ToString(), AuditAction.Update,
            summaryFa: $"وضعیت حضور داوطلب آزمون «{exam.TitleFa}» به «{AdmissionAssessmentRules.ToFa(att)}» تغییر کرد.{(string.IsNullOrWhiteSpace(reason) ? "" : " دلیل: " + reason.Trim())}");
        TempData["Success"] = "وضعیت حضور ثبت شد.";
        return RedirectToAction(nameof(ExamCandidates), new { id });
    }

    /// <summary>ثبت گروهی حضور (فقط ثبت‌نشده‌ها ← حاضر) با تأیید کاربر؛ پیش‌فرض همه حاضر فرض نمی‌شوند (Phase 7.1.4.3 §6).</summary>
    [HttpPost("Exams/{id:guid}/MarkAllPresent")]
    [HasPermission(Permissions.AdmissionExamManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAllPresentExam(Guid id)
    {
        var sid = SchoolId;
        var exam = await db.AdmissionEntranceExams.IgnoreQueryFilters().FirstOrDefaultAsync(e => e.Id == id && e.SchoolId == sid && !e.IsDeleted);
        if (exam is null) return NotFound();
        if (exam.Status == AdmissionExamStatus.Finalized) { TempData["Error"] = "آزمون نهایی شده است."; return RedirectToAction(nameof(ExamCandidates), new { id }); }
        var regs = await db.AdmissionExamRegistrations.IgnoreQueryFilters()
            .Where(r => r.ExamId == id && !r.IsDeleted && r.AttendanceStatus == AdmissionExamAttendance.NotMarked).ToListAsync();
        foreach (var r in regs) r.AttendanceStatus = AdmissionExamAttendance.Present;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(AdmissionExamRegistration), id.ToString(), AuditAction.Update, summaryFa: $"{regs.Count} داوطلب آزمون «{exam.TitleFa}» حاضر ثبت شدند (ثبت گروهی).");
        TempData["Success"] = $"{regs.Count} داوطلب حاضر ثبت شدند.";
        return RedirectToAction(nameof(ExamCandidates), new { id });
    }
    /// <summary>صفحهٔ ثبت گروهی نمرات — جدول پویای تمام‌عرض (Phase 7.1.4.3 §7).</summary>
    [HttpGet("Exams/{id:guid}/Scores")]
    [HasPermission(Permissions.AdmissionAssessmentView)]
    public async Task<IActionResult> ExamScores(Guid id)
    {
        var exam = await LoadExamAsync(id);
        if (exam is null) return NotFound();
        var model = new ExamScoreGridViewModel
        {
            ExamId = exam.Id, ExamTitleFa = exam.TitleFa,
            GradeFa = exam.TargetGradeLevel is int gl5 ? GradeFa(gl5) : "همهٔ پایه‌ها",
            ExamDateJalali = exam.ExamAtUtc is DateTime eu4 ? PersianDateHelper.ToJalaliString(PersianDateHelper.UtcToLocal(eu4)) : null,
            ExamTimeFa = exam.ExamAtUtc is DateTime eu5 ? PersianDateHelper.UtcToLocal(eu5).ToString("HH:mm") : null,
            StatusFa = AdmissionAssessmentRules.ToFa(exam.Status),
            IsFinalized = exam.Status == AdmissionExamStatus.Finalized,
        };
        var subs = exam.Subjects.Where(s => !s.IsDeleted).OrderBy(s => s.OrderNo).ToList();
        model.SubjectHeads = subs.Select(s => new ExamSubjectHead { SubjectId = s.Id, TitleFa = s.TitleFa, MaxScore = s.MaxScore, Coefficient = s.Coefficient, DecimalPlaces = s.DecimalPlaces }).ToList();
        var regs = exam.Registrations.Where(r => !r.IsDeleted).OrderBy(r => r.ExamNumber).ToList();
        model.CandidateCount = regs.Count;
        model.PresentCount = regs.Count(r => r.AttendanceStatus == AdmissionExamAttendance.Present);
        var reqIds = regs.Select(r => r.AdmissionRequestId).ToList();
        var reqNames = reqIds.Count == 0 ? new Dictionary<Guid, (string N, string T, string P)>() : await db.AdmissionRequests.IgnoreQueryFilters().AsNoTracking()
            .Where(a => reqIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => (a.ApplicantFirstName + " " + a.ApplicantLastName, a.TrackingCode ?? "—", a.PhotoPath ?? ""));
        bool locked = model.IsFinalized;
        int entered = 0, expected = 0;
        model.Rows = regs.Select(r =>
        {
            (string N, string T, string P) nm = reqNames.TryGetValue(r.AdmissionRequestId, out var v) ? v : (N: "—", T: "—", P: "");
            var row = new ExamScoreRow
            {
                RegistrationId = r.Id, ExamNumber = string.IsNullOrWhiteSpace(r.ExamNumber) ? "—" : r.ExamNumber,
                ApplicantName = nm.N, TrackingCode = nm.T,
                Attendance = r.AttendanceStatus, AttendanceFa = AdmissionAssessmentRules.ToFa(r.AttendanceStatus),
                AttendanceClass = r.AttendanceStatus switch { AdmissionExamAttendance.Present => "status-active", AdmissionExamAttendance.NotMarked => "status-muted", _ => "status-danger" },
            };
            bool cellLocked = locked || r.AttendanceStatus is AdmissionExamAttendance.Absent or AdmissionExamAttendance.JustifiedAbsent or AdmissionExamAttendance.Withdrawn;
            decimal wSum = 0m, weighted = 0m; bool complete = subs.Count > 0;
            foreach (var s in subs)
            {
                var sc = r.Scores.FirstOrDefault(x => !x.IsDeleted && x.SubjectId == s.Id);
                if (r.AttendanceStatus == AdmissionExamAttendance.Present && !locked) { expected++; if (sc?.Score != null) entered++; else complete = false; }
                row.Cells.Add(new ExamScoreCell { SubjectId = s.Id, SubjectTitleFa = s.TitleFa, MaxScore = s.MaxScore, DecimalPlaces = s.DecimalPlaces, Score = sc?.Score, IsLocked = cellLocked });
                if (sc?.Score is decimal raw && s.Coefficient > 0) { var norm = AdmissionAssessmentRules.NormalizePercent(raw, s.MaxScore); weighted += norm * s.Coefficient; wSum += s.Coefficient; }
            }
            row.TotalPercent = wSum > 0 ? Math.Round(weighted / wSum, 2) : null;
            row.ResultFa = r.AttendanceStatus != AdmissionExamAttendance.Present ? "غایب/بدون نمره" : (complete ? "تکمیل شده" : "ناقص");
            row.ResultClass = r.AttendanceStatus != AdmissionExamAttendance.Present ? "status-muted" : (complete ? "status-active" : "status-warning");
            return row;
        }).ToList();
        model.EnteredScoreCount = entered;
        model.MissingScoreCount = Math.Max(0, expected - entered);
        model.ProgressPercent = expected > 0 ? Math.Round(entered * 100m / expected, 1) : 0m;
        var perms = await PermsAsync();
        model.CanEnter = (perms.Contains("*") || perms.Contains(Permissions.AdmissionExamScoreEntry)) && !locked;
        model.CanApprove = perms.Contains("*") || perms.Contains(Permissions.AdmissionExamResultApprove);
        model.CanCorrect = (perms.Contains("*") || perms.Contains(Permissions.AdmissionExamResultCorrect)) && locked;
        return View(model);
    }
    /// <summary>
    /// ذخیرهٔ گروهی نمرات (فقط سلول‌های تغییر یافته) با اعتبارسنجی محدوده و کنترل تداخل ویرایش هم‌زمان (Phase 7.1.4.3 §10).
    /// پس از نهایی‌سازی، ذخیره فقط از طریق اصلاح کنترل‌شده (مجوز + دلیل) و محاسبهٔ مجدد امتیاز مرتبط انجام می‌شود.
    /// </summary>
    [HttpPost("Exams/{id:guid}/Scores/Save")]
    [HasPermission(Permissions.AdmissionAssessmentView)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveExamScores(Guid id, Guid[] registrationIds, Guid[] subjectIds, string[] scores, string[] originals, bool correctFinal, string? correctionReason)
    {
        var sid = SchoolId;
        var exam = await db.AdmissionEntranceExams.IgnoreQueryFilters()
            .Include(e => e.Subjects).Include(e => e.Registrations).ThenInclude(r => r.Scores)
            .FirstOrDefaultAsync(e => e.Id == id && e.SchoolId == sid && !e.IsDeleted);
        if (exam is null) return NotFound();
        var uid = UserId() ?? Guid.Empty;
        var perms = await PermsAsync();
        bool canCorrect = perms.Contains("*") || perms.Contains(Permissions.AdmissionExamResultCorrect);
        if (exam.Status == AdmissionExamStatus.Finalized)
        {
            if (!correctFinal || !canCorrect || string.IsNullOrWhiteSpace(correctionReason))
                return Json(new { ok = false, message = "نتایج نهایی قفل است؛ اصلاح نیازمند مجوز و ثبت دلیل است." });
        }
        else if (!(perms.Contains("*") || perms.Contains(Permissions.AdmissionExamScoreEntry)))
            return Json(new { ok = false, message = "مجوز ورود نمره را ندارید." });
        var subjById = exam.Subjects.Where(s => !s.IsDeleted).ToDictionary(s => s.Id, s => s);
        var regById = exam.Registrations.Where(r => !r.IsDeleted).ToDictionary(r => r.Id, r => r);
        int saved = 0; var errors = new List<string>();
        if (registrationIds is not null)
            for (int i = 0; i < registrationIds.Length; i++)
            {
                if (i >= subjectIds.Length || !regById.TryGetValue(registrationIds[i], out var reg) || !subjById.TryGetValue(subjectIds[i], out var subj))
                { errors.Add("ردیف یا درس نامعتبر."); continue; }
                if (reg.AttendanceStatus is AdmissionExamAttendance.Absent or AdmissionExamAttendance.JustifiedAbsent or AdmissionExamAttendance.Withdrawn)
                { errors.Add($"سلول داوطلب {reg.ExamNumber} (غایب/بدون نمره) غیرفعال است."); continue; }
                var rawStr = i < scores.Length ? (scores[i] ?? "").Trim() : "";
                var origStr = i < originals.Length ? (originals[i] ?? "").Trim() : "";
                var current = reg.Scores.FirstOrDefault(s => !s.IsDeleted && s.SubjectId == subj.Id);
                var currentStr = current?.Score?.ToString("0.####") ?? "";
                if (currentStr != origStr) { errors.Add($"تداخل ویرایش هم‌زمان در سلول {reg.ExamNumber}/{subj.TitleFa} (مقدار ذخیره‌شده تغییر کرده است)."); continue; }
                if (rawStr == "")
                {
                    if (current is not null && current.Score is not null) { current.Score = null; saved++; }
                    continue;
                }
                if (!decimal.TryParse(rawStr, out var val)) { errors.Add($"مقدار غیرعددی در {reg.ExamNumber}/{subj.TitleFa}."); continue; }
                if (val < 0 || val > subj.MaxScore) { errors.Add($"نمرهٔ {reg.ExamNumber}/{subj.TitleFa} باید بین ۰ و {subj.MaxScore:0.##} باشد."); continue; }
                var decStr = val.ToString("0.####");
                if (decStr.Contains('.') && decStr.Split('.')[1].Length > subj.DecimalPlaces) { errors.Add($"نمرهٔ {reg.ExamNumber}/{subj.TitleFa} بیش از {subj.DecimalPlaces} رقم اعشار دارد."); continue; }
                if (current is null) { current = new AdmissionExamScore { SchoolId = sid, RegistrationId = reg.Id, SubjectId = subj.Id }; db.AdmissionExamScores.Add(current); }
                if (current.Score != val && exam.Status == AdmissionExamStatus.Finalized)
                    await auditService.LogAsync(nameof(AdmissionExamScore), current.Id == Guid.Empty ? reg.Id.ToString() : current.Id.ToString(), AuditAction.Update,
                        summaryFa: $"اصلاح نمرهٔ داوطلب {reg.ExamNumber} در {subj.TitleFa}: از {current.Score?.ToString("0.####") ?? "ثبت‌نشده"} به {val:0.####}. دلیل: {correctionReason!.Trim()}");
                current.Score = val; saved++;
            }
        if (errors.Count > 0 && saved == 0)
            return Json(new { ok = false, message = string.Join(" | ", errors.Distinct().Take(3)) });
        if (saved > 0 && exam.Status is AdmissionExamStatus.Draft or AdmissionExamStatus.Scheduled)
            exam.Status = AdmissionExamStatus.ResultsEntered;
        await db.SaveChangesAsync();
        if (correctFinal && exam.Status == AdmissionExamStatus.Finalized)
        {
            await assessment.FinalizeExamAsync(exam.Id, uid);
            await auditService.LogAsync(nameof(AdmissionEntranceExam), exam.Id.ToString(), AuditAction.Update, summaryFa: $"امتیاز ارزیابی مرتبط آزمون «{exam.TitleFa}» پس از اصلاح نمرات مجدداً محاسبه شد. دلیل: {correctionReason!.Trim()}");
        }
        return Json(new { ok = true, saved, message = $"{saved} نمره ذخیره شد." + (errors.Count > 0 ? $" ({errors.Distinct().Count()} مورد نامعتبر رد شد: {string.Join("، ", errors.Distinct().Take(2))})" : "") });
    }
    /// <summary>تأیید نهایی نتایج آزمون — محاسبهٔ امتیاز مرحله و قفل نمرات (Phase 7.1.4.3 §12).</summary>
    [HttpPost("Exams/{id:guid}/Finalize")]
    [HasPermission(Permissions.AdmissionExamResultApprove)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> FinalizeExamResults(Guid id)
    {
        var sid = SchoolId;
        var exam = await db.AdmissionEntranceExams.IgnoreQueryFilters().FirstOrDefaultAsync(e => e.Id == id && e.SchoolId == sid && !e.IsDeleted);
        if (exam is null) return NotFound();
        if (exam.Status == AdmissionExamStatus.Finalized) { TempData["Error"] = "نتایج قبلاً نهایی شده است."; return RedirectToAction(nameof(ExamScores), new { id }); }
        if (exam.Status == AdmissionExamStatus.Cancelled) { TempData["Error"] = "آزمون لغو شده است."; return RedirectToAction(nameof(ExamScores), new { id }); }
        await assessment.FinalizeExamAsync(exam.Id, UserId() ?? Guid.Empty);
        await auditService.LogAsync(nameof(AdmissionEntranceExam), exam.Id.ToString(), AuditAction.Update, summaryFa: $"نتایج آزمون «{exam.TitleFa}» نهایی و قفل شد.");
        TempData["Success"] = "نتایج آزمون نهایی و قفل شد.";
        return RedirectToAction(nameof(ExamScores), new { id });
    }

    /// <summary>لغو آزمون با دلیل + لغو رویداد تقویم (Phase 7.1.4.3 §3).</summary>
    [HttpPost("Exams/{id:guid}/Cancel")]
    [HasPermission(Permissions.AdmissionExamManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelExam(Guid id, string? reason)
    {
        var sid = SchoolId;
        var exam = await db.AdmissionEntranceExams.IgnoreQueryFilters().FirstOrDefaultAsync(e => e.Id == id && e.SchoolId == sid && !e.IsDeleted);
        if (exam is null) return NotFound();
        if (string.IsNullOrWhiteSpace(reason)) { TempData["Error"] = "ثبت دلیل لغو آزمون الزامی است."; return RedirectToAction(nameof(Exams)); }
        if (exam.Status == AdmissionExamStatus.Finalized) { TempData["Error"] = "آزمون نهایی‌شده قابل لغو نیست."; return RedirectToAction(nameof(Exams)); }
        exam.Status = AdmissionExamStatus.Cancelled;
        await db.SaveChangesAsync();
        await calendarSync.SyncAdmissionExamAsync(sid, exam.Id, exam.TitleFa, null, false);
        await auditService.LogAsync(nameof(AdmissionEntranceExam), exam.Id.ToString(), AuditAction.Update, summaryFa: $"آزمون «{exam.TitleFa}» لغو شد. دلیل: {reason.Trim()}");
        TempData["Success"] = "آزمون لغو شد و رویداد تقویم اصلاح گردید.";
        return RedirectToAction(nameof(Exams));
    }

    // ===== Phase 7.1.4.4 — مرکز تصمیم‌گیری پذیرش و اسناد رسمی =====

    private static string DecisionTypeFa(AdmissionDecisionType t) => AdmissionAssessmentRules.ToFa(t);
    private static string DecisionClassOf(AdmissionDecisionType t) => t switch
    {
        AdmissionDecisionType.Admit => "status-active",
        AdmissionDecisionType.ConditionalAdmit => "status-info",
        AdmissionDecisionType.NeedsReview => "status-warning",
        AdmissionDecisionType.Waitlist => "status-muted",
        AdmissionDecisionType.Reject => "status-danger",
        _ => "status-muted",
    };
    private static string AppTypeFa(AdmissionApplicationType t) => t switch
    {
        AdmissionApplicationType.NewStudent => "دانش‌آموز جدید",
        AdmissionApplicationType.ReEnrollment => "ثبت‌نام مجدد",
        AdmissionApplicationType.Transfer => "انتقالی",
        _ => t.ToString(),
    };
    private static string ConditionStatusFa(AdmissionConditionStatus s) => s switch
    {
        AdmissionConditionStatus.Pending => "در انتظار",
        AdmissionConditionStatus.Fulfilled => "انجام‌شده",
        AdmissionConditionStatus.Verified => "تأییدشده",
        AdmissionConditionStatus.Rejected => "ردشده",
        AdmissionConditionStatus.Expired => "منقضی‌شده",
        AdmissionConditionStatus.Cancelled => "لغوشده",
        _ => s.ToString(),
    };
    private static string ConditionStatusClass(AdmissionConditionStatus s) => s switch
    {
        AdmissionConditionStatus.Pending => "status-muted",
        AdmissionConditionStatus.Fulfilled => "status-info",
        AdmissionConditionStatus.Verified => "status-active",
        AdmissionConditionStatus.Rejected => "status-danger",
        AdmissionConditionStatus.Expired => "status-warning",
        AdmissionConditionStatus.Cancelled => "status-muted",
        _ => "status-muted",
    };
    private static bool IsInterviewStage(AdmissionAssessmentStageType t) =>
        t is AdmissionAssessmentStageType.StudentInterview or AdmissionAssessmentStageType.ParentInterview or AdmissionAssessmentStageType.JointInterview;
    /// <summary>مرکز تصمیم‌گیری پذیرش (Phase 7.1.4.4 §2) — کارت‌های داده‌محور، فیلترها و جدول قابل مرتب‌سازی.</summary>
    [HttpGet("Decisions")]
    [HasPermission(Permissions.AdmissionAssessmentView)]
    public async Task<IActionResult> Decisions(Guid? yearId, int? grade, Guid? policyId, string? decision, string? doc, string? capacity, string? sort, string? q, decimal? minScore, decimal? maxScore, DateTime? from, DateTime? to)
    {
        var sid = SchoolId;
        if (sid == Guid.Empty) return NotFound();
        var model = new DecisionDashboardViewModel { SelectedYearId = yearId, SelectedGrade = grade, SelectedPolicyId = policyId, SelectedDecision = decision, SelectedDoc = doc, SelectedCapacity = capacity, Sort = sort, Search = q, MinScore = minScore, MaxScore = maxScore, From = from, To = to };
        var years = await db.AcademicYears.IgnoreQueryFilters().AsNoTracking().Where(y => y.SchoolId == sid && !y.IsDeleted).OrderByDescending(y => y.StartJalaliYear).ToListAsync();
        model.YearOptions = years.Select(y => new SelectListItem(y.StartJalaliYear.ToString(), y.Id.ToString())).ToList();
        var yid = yearId ?? await AcademicYearContext.ResolveDisplayYearAsync(Request.Cookies, sid, db);
        model.SelectedYearId = yid;
        model.Grades = await db.Classrooms.IgnoreQueryFilters().AsNoTracking().Where(c => c.SchoolId == sid && !c.IsDeleted).Select(c => c.GradeLevel).Distinct().OrderBy(g => g).ToListAsync();
        var policies = await db.AdmissionAssessmentPolicies.IgnoreQueryFilters().AsNoTracking().Where(p => p.SchoolId == sid && !p.IsDeleted).OrderByDescending(p => p.Version).ToListAsync();
        model.PolicyOptions = policies.Select(p => new SelectListItem(p.TitleFa, p.Id.ToString())).ToList();
        var perms = await PermsAsync();
        model.CanDecide = perms.Contains("*") || perms.Contains(Permissions.AdmissionDecisionMake);
        var query = db.AdmissionRequests.IgnoreQueryFilters().AsNoTracking().Where(a => a.SchoolId == sid && !a.IsDeleted);
        if (yid is Guid fy) query = query.Where(a => a.AcademicYearId == fy);
        if (grade is int fg) query = query.Where(a => a.DesiredGrade == fg);
        if (!string.IsNullOrWhiteSpace(q)) query = query.Where(a => (a.ApplicantFirstName + " " + a.ApplicantLastName).Contains(q) || (a.TrackingCode != null && a.TrackingCode.Contains(q)));
        if (from is DateTime f) query = query.Where(a => a.CreatedAt >= DateTime.SpecifyKind(f, DateTimeKind.Utc));
        if (to is DateTime t2) query = query.Where(a => a.CreatedAt <= DateTime.SpecifyKind(t2, DateTimeKind.Utc).AddDays(1));
        var reqs = await query.OrderByDescending(a => a.CreatedAt).Take(300).ToListAsync();
        var allRows = new List<DecisionRow>();
        if (reqs.Count > 0)
        {
            var reqIds = reqs.Select(r => r.Id).ToList();
            var decisions = await db.AdmissionDecisions.IgnoreQueryFilters().AsNoTracking()
                .Where(d => reqIds.Contains(d.AdmissionRequestId) && !d.IsDeleted).OrderByDescending(d => d.DecidedAtUtc).ToListAsync();
            var latestDecision = decisions.GroupBy(d => d.AdmissionRequestId).ToDictionary(g => g.Key, g => g.First());
            var stageMeta = await db.AdmissionAssessmentPolicyStages.IgnoreQueryFilters().AsNoTracking()
                .Where(s => s.SchoolId == sid && !s.IsDeleted).ToDictionaryAsync(s => s.Id, s => s);
            var stageResults = await db.AdmissionStageResults.IgnoreQueryFilters().AsNoTracking()
                .Where(r => reqIds.Contains(r.AdmissionRequestId) && !r.IsDeleted).OrderByDescending(r => r.RecordedAtUtc).ToListAsync();
            var requiredTypeIds = await db.DocumentTypes.IgnoreQueryFilters().AsNoTracking()
                .Where(t => t.SchoolId == sid && t.IsDefaultRequired && !t.IsDeleted).Select(t => t.Id).ToListAsync();
            var reqDocs = await db.Documents.IgnoreQueryFilters().AsNoTracking()
                .Where(d => d.OwnerType == DocumentOwnerType.AdmissionRequest && reqIds.Contains(d.OwnerId ?? Guid.Empty) && !d.IsDeleted).ToListAsync();
            var capByGrade = new Dictionary<int, (int Total, int Remaining)>();
            if (yid is Guid cy)
                foreach (var g in reqs.Select(r => r.DesiredGrade).Where(g => g > 0).Distinct())
                {
                    var infos = await capacityService.GetYearCapacityAsync(sid, cy, g);
                    capByGrade[g] = (infos.Sum(i => i.Capacity), infos.Sum(i => Math.Max(0, i.Remaining)));
                }
            var policyById = policies.ToDictionary(p => p.Id, p => p);
            foreach (var a in reqs)
            {
                var score = await assessment.ComputeAssessmentAsync(a);
                latestDecision.TryGetValue(a.Id, out var dec);
                var ivFa = "—"; var exFa = "—";
                foreach (var r in stageResults.Where(x => x.AdmissionRequestId == a.Id && x.Score is not null))
                {
                    if (!stageMeta.TryGetValue(r.PolicyStageId, out var st)) continue;
                    var pct = Math.Round(AdmissionAssessmentRules.NormalizePercent(r.Score!.Value, st.MaxScore), 1);
                    if (IsInterviewStage(st.StageType) && ivFa == "—") ivFa = pct.ToString("0.##") + "٪";
                    else if (st.StageType == AdmissionAssessmentStageType.AcademicExam && exFa == "—") exFa = pct.ToString("0.##") + "٪";
                }
                var docsForReq = reqDocs.Where(d => d.OwnerId == a.Id).ToList();
                var docFa = "—"; var docClass = "status-muted";
                if (requiredTypeIds.Count == 0) { docFa = "بدون مدرک الزامی"; }
                else
                {
                    var okCount = requiredTypeIds.Count(tid =>
                    {
                        var d = docsForReq.FirstOrDefault(x => x.DocumentTypeId == tid);
                        return d is not null && d.ValidationStatus is DocumentValidationStatus.Approved or DocumentValidationStatus.Exempt;
                    });
                    var rejCount = docsForReq.Count(d => d.ValidationStatus == DocumentValidationStatus.Rejected);
                    if (okCount == requiredTypeIds.Count) { docFa = "کامل"; docClass = "status-active"; }
                    else if (rejCount > 0) { docFa = "ناقص/ردشده"; docClass = "status-danger"; }
                    else { docFa = "ناقص"; docClass = "status-warning"; }
                }
                var capFa = "—"; var capClass = "status-muted";
                if (a.DesiredGrade is int ag && capByGrade.TryGetValue(ag, out var cc))
                {
                    if (cc.Total <= 0) { capFa = "ظرفیت تعریف‌نشده"; }
                    else if (cc.Remaining <= 0) { capFa = "تکمیل"; capClass = "status-danger"; }
                    else { capFa = cc.Remaining + " جا دارد"; capClass = "status-active"; }
                }
                var finalFa = "—";
                if (!score.HasPolicy) finalFa = "بدون سیاست";
                else if (!score.IsComplete) finalFa = "ارزیابی ناقص";
                else finalFa = score.TotalPercent.ToString("0.##") + "٪" + (score.MinPassOk ? string.Empty : " (زیر حد)");
                var decFa = dec is null ? "بدون تصمیم" : DecisionTypeFa(dec.DecisionType);
                var decClass = dec is null ? "status-muted" : DecisionClassOf(dec.DecisionType);
                var nextFa = a.Status == AdmissionStatus.Enrolled ? "ثبت‌نام انجام شده"
                    : dec is null ? ((!score.HasPolicy || score.IsComplete) ? "ثبت تصمیم" : "تکمیل ارزیابی")
                    : dec.DecisionType switch
                    {
                        AdmissionDecisionType.ConditionalAdmit => "پیگیری شروط",
                        AdmissionDecisionType.Admit => "ثبت‌نام نهایی",
                        AdmissionDecisionType.Waitlist => "لیست انتظار",
                        AdmissionDecisionType.NeedsReview => "بررسی مجدد",
                        _ => "—",
                    };
                var fn = a.ApplicantFirstName ?? ""; var ln = a.ApplicantLastName ?? "";
                allRows.Add(new DecisionRow
                {
                    AdmissionRequestId = a.Id,
                    ApplicantName = (fn + " " + ln).Trim(),
                    TrackingCode = string.IsNullOrWhiteSpace(a.TrackingCode) ? "—" : a.TrackingCode,
                    PhotoUrl = string.IsNullOrEmpty(a.PhotoPath) ? null : PhotoUrlFor(DocumentOwnerType.AdmissionRequest, a.Id),
                    Initials = (fn.Length > 0 ? fn.Substring(0, 1) : "") + (ln.Length > 0 ? ln.Substring(0, 1) : ""),
                    GradeFa = GradeFa(a.DesiredGrade),
                    ApplicationTypeFa = AppTypeFa(a.ApplicationType),
                    PolicyTitleFa = score.PolicyId is Guid sp && policyById.TryGetValue(sp, out var pol) ? pol.TitleFa : "—",
                    RequestedAtFa = PersianDateHelper.ToJalaliString(PersianDateHelper.UtcToLocal(a.CreatedAt)),
                    RequestedAtUtc = a.CreatedAt,
                    DocStatusFa = docFa, DocStatusClass = docClass,
                    HasPolicy = score.HasPolicy, IsComplete = score.IsComplete, MinPassOk = score.MinPassOk, TotalPercent = score.TotalPercent,
                    InterviewScoreFa = ivFa, ExamScoreFa = exFa, FinalScoreFa = finalFa,
                    CapacityFa = capFa, CapacityClass = capClass,
                    DecisionFa = decFa, DecisionClass = decClass,
                    LegacyAdmitted = a.Status is AdmissionStatus.Approved or AdmissionStatus.ReadyForEnrollment or AdmissionStatus.Enrolled,
                    Waitlisted = a.Status == AdmissionStatus.Waitlisted,
                    NextActionFa = nextFa,
                    StatusFa = AdmissionWorkflow.ToFa(a.Status),
                    StatusClass = a.Status switch { AdmissionStatus.Enrolled => "status-active", AdmissionStatus.Rejected => "status-danger", AdmissionStatus.Waitlisted => "status-muted", AdmissionStatus.Approved or AdmissionStatus.ReadyForEnrollment => "status-info", _ => "status-warning" },
                });
            }
        }
        model.Cards =
        [
            new() { LabelFa = "آماده تصمیم‌گیری", Count = allRows.Count(r => r.NextActionFa == "ثبت تصمیم"), FilterKey = "ready", ColorClass = "text-success" },
            new() { LabelFa = "ارزیابی ناقص", Count = allRows.Count(r => r.HasPolicy && !r.IsComplete), FilterKey = "incomplete", ColorClass = "text-warning" },
            new() { LabelFa = "پذیرش‌شده", Count = allRows.Count(r => r.DecisionFa == DecisionTypeFa(AdmissionDecisionType.Admit) || (r.LegacyAdmitted && r.DecisionFa == "بدون تصمیم")), FilterKey = "admitted", ColorClass = "text-primary" },
            new() { LabelFa = "پذیرش مشروط", Count = allRows.Count(r => r.DecisionFa == DecisionTypeFa(AdmissionDecisionType.ConditionalAdmit)), FilterKey = "conditional", ColorClass = "text-info" },
            new() { LabelFa = "در لیست انتظار", Count = allRows.Count(r => r.DecisionFa == DecisionTypeFa(AdmissionDecisionType.Waitlist) || (r.Waitlisted && r.DecisionFa == "بدون تصمیم")), FilterKey = "waitlist", ColorClass = "text-secondary" },
            new() { LabelFa = "عدم پذیرش", Count = allRows.Count(r => r.DecisionFa == DecisionTypeFa(AdmissionDecisionType.Reject)), FilterKey = "reject", ColorClass = "text-danger" },
        ];
        IEnumerable<DecisionRow> rows = allRows;
        if (!string.IsNullOrWhiteSpace(decision))
            rows = decision switch
            {
                "ready" => allRows.Where(r => r.NextActionFa == "ثبت تصمیم"),
                "incomplete" => allRows.Where(r => r.HasPolicy && !r.IsComplete),
                "admitted" => allRows.Where(r => r.DecisionFa == DecisionTypeFa(AdmissionDecisionType.Admit) || (r.LegacyAdmitted && r.DecisionFa == "بدون تصمیم")),
                "conditional" => allRows.Where(r => r.DecisionFa == DecisionTypeFa(AdmissionDecisionType.ConditionalAdmit)),
                "waitlist" => allRows.Where(r => r.DecisionFa == DecisionTypeFa(AdmissionDecisionType.Waitlist) || (r.Waitlisted && r.DecisionFa == "بدون تصمیم")),
                "reject" => allRows.Where(r => r.DecisionFa == DecisionTypeFa(AdmissionDecisionType.Reject)),
                "none" => allRows.Where(r => r.DecisionFa == "بدون تصمیم"),
                _ => allRows,
            };
        if (!string.IsNullOrWhiteSpace(doc))
            rows = rows.Where(r => doc switch
            {
                "complete" => r.DocStatusFa == "کامل",
                "incomplete" => r.DocStatusFa == "ناقص",
                "rejected" => r.DocStatusFa.Contains("رد"),
                "none" => r.DocStatusFa == "بدون مدرک الزامی",
                _ => true,
            });
        if (!string.IsNullOrWhiteSpace(capacity))
            rows = rows.Where(r => capacity switch
            {
                "available" => r.CapacityClass == "status-active",
                "full" => r.CapacityClass == "status-danger",
                "undefined" => r.CapacityFa == "ظرفیت تعریف‌نشده",
                _ => true,
            });
        if (policyId is Guid pid && model.PolicyOptions.FirstOrDefault(o => o.Value == pid.ToString()) is SelectListItem polOpt)
            rows = rows.Where(r => r.PolicyTitleFa == polOpt.Text);
        if (minScore is decimal mn) rows = rows.Where(r => r.HasPolicy && r.IsComplete && r.TotalPercent >= mn);
        if (maxScore is decimal mx) rows = rows.Where(r => r.HasPolicy && r.IsComplete && r.TotalPercent <= mx);
        model.Rows = sort switch
        {
            "score" => rows.OrderByDescending(r => r.HasPolicy && r.IsComplete ? r.TotalPercent : -1m).ThenByDescending(r => r.RequestedAtUtc).ToList(),
            "status" => rows.OrderBy(r => r.StatusFa).ThenByDescending(r => r.RequestedAtUtc).ToList(),
            _ => rows.OrderByDescending(r => r.RequestedAtUtc).ToList(),
        };
        return View(model);
    }

    /// <summary>فضای جامع تصمیم‌گیری متقاضی (Phase 7.1.4.4 §3) — مدارک، مصاحبه، آزمون، جمع‌بندی، ظرفیت، چک‌لیست، تاریخچه و اسناد.</summary>
    [HttpGet("Decisions/{id:guid}")]
    [HasPermission(Permissions.AdmissionAssessmentView)]
    public async Task<IActionResult> DecisionWorkspace(Guid id)
    {
        var sid = SchoolId;
        var req = await LoadOwnedRequestAsync(id);
        if (req is null) return NotFound();
        var model = new DecisionWorkspaceViewModel { RequestId = id };
        var year = await db.AcademicYears.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(y => y.Id == req.AcademicYearId);
        var fnW = req.ApplicantFirstName ?? ""; var lnW = req.ApplicantLastName ?? "";
        model.ApplicantName = (fnW + " " + lnW).Trim();
        model.TrackingCode = string.IsNullOrWhiteSpace(req.TrackingCode) ? "—" : req.TrackingCode;
        model.PhotoUrl = string.IsNullOrEmpty(req.PhotoPath) ? null : PhotoUrlFor(DocumentOwnerType.AdmissionRequest, req.Id);
        model.Initials = (fnW.Length > 0 ? fnW.Substring(0, 1) : "") + (lnW.Length > 0 ? lnW.Substring(0, 1) : "");
        model.GradeFa = GradeFa(req.DesiredGrade);
        model.YearTitleFa = year?.StartJalaliYear.ToString() ?? "—";
        model.ApplicationTypeFa = AppTypeFa(req.ApplicationType);
        model.StatusFa = AdmissionWorkflow.ToFa(req.Status);
        model.StatusClass = req.Status switch { AdmissionStatus.Enrolled => "status-active", AdmissionStatus.Rejected => "status-danger", AdmissionStatus.Waitlisted => "status-muted", AdmissionStatus.Approved or AdmissionStatus.ReadyForEnrollment => "status-info", _ => "status-warning" };
        var permsW = await PermsAsync();
        model.CanDecide = permsW.Contains("*") || permsW.Contains(Permissions.AdmissionDecisionMake);
        model.CanWaive = model.CanDecide && (permsW.Contains("*") || permsW.Contains(Permissions.AdmissionDecisionWaive));
        model.CanViewConfidential = permsW.Contains("*") || permsW.Contains(Permissions.AdmissionInterviewConduct) || permsW.Contains(Permissions.AdmissionDecisionMake);
        // A — وضعیت مدارک
        var requiredTypes = await db.DocumentTypes.IgnoreQueryFilters().AsNoTracking().Where(t => t.SchoolId == sid && t.IsDefaultRequired && !t.IsDeleted).Select(t => t.Id).ToListAsync();
        var reqDocsW = await db.Documents.IgnoreQueryFilters().AsNoTracking().Where(d => d.OwnerType == DocumentOwnerType.AdmissionRequest && d.OwnerId == id && !d.IsDeleted).ToListAsync();
        model.DocRequiredCount = requiredTypes.Count;
        model.DocApprovedCount = requiredTypes.Count(tid =>
        {
            var d = reqDocsW.FirstOrDefault(x => x.DocumentTypeId == tid);
            return d is not null && d.ValidationStatus is DocumentValidationStatus.Approved or DocumentValidationStatus.Exempt;
        });
        model.DocRejectedCount = reqDocsW.Count(d => d.ValidationStatus == DocumentValidationStatus.Rejected);
        model.DocIncompleteCount = Math.Max(0, model.DocRequiredCount - model.DocApprovedCount);
        model.DocumentsUrl = $"/Admissions/Details/{id}?tab=documents";
        // B — نتایج مصاحبه
        var sessions = await db.AdmissionInterviewSessions.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.AdmissionRequestId == id && !s.IsDeleted).OrderByDescending(s => s.ScheduledAtUtc).ToListAsync();
        var evals = await db.AdmissionInterviewEvaluations.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.AdmissionRequestId == id && !e.IsDeleted).ToListAsync();
        var stageResultsAll = await db.AdmissionStageResults.IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.AdmissionRequestId == id && !r.IsDeleted).OrderByDescending(r => r.RecordedAtUtc).ToListAsync();
        var stageMetaW = await db.AdmissionAssessmentPolicyStages.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.SchoolId == sid && !s.IsDeleted).ToDictionaryAsync(s => s.Id, s => s);
        var ivUserIds = sessions.Select(s => s.InterviewerUserId).Where(i => i.HasValue).Select(i => i!.Value).Distinct().ToList();
        var ivUsers = ivUserIds.Count == 0 ? new Dictionary<Guid, string>() : await userManager.Users.AsNoTracking()
            .Where(u => ivUserIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => (u.FirstName + " " + u.LastName).Trim());
        foreach (var s in sessions)
        {
            var ev = evals.FirstOrDefault(e => e.SessionId == s.Id);
            var scoreFa = "—";
            foreach (var r in stageResultsAll)
            {
                if (!stageMetaW.TryGetValue(r.PolicyStageId, out var st)) continue;
                if (!IsInterviewStage(st.StageType) || r.Score is not decimal rs) continue;
                scoreFa = Math.Round(AdmissionAssessmentRules.NormalizePercent(rs, st.MaxScore), 1).ToString("0.##") + "٪";
                break;
            }
            model.Interviews.Add(new DecisionInterviewRow
            {
                SessionId = s.Id,
                TypeFa = AdmissionAssessmentRules.ToFa(s.InterviewType),
                InterviewerFa = s.InterviewerUserId is Guid iv && ivUsers.TryGetValue(iv, out var nm) ? nm : "—",
                ScheduledFa = s.ScheduledAtUtc is DateTime st2 ? PersianDateHelper.ToJalaliDateTimeString(PersianDateHelper.UtcToLocal(st2)) : "—",
                StatusFa = AdmissionAssessmentRules.ToFa(s.Status),
                ScoreFa = scoreFa,
                RecommendationFa = ev?.Recommendation is AssessmentRecommendation rec ? AdmissionAssessmentRules.ToFa(rec) : "—",
                FamilyNotesFa = s.FamilyNotesFa,
                HasEvaluation = ev is not null,
                IsFinalized = ev is not null && ev.Status == AdmissionEvaluationStatus.Final,
            });
        }
        // C — نتایج آزمون
        var regs = await db.AdmissionExamRegistrations.IgnoreQueryFilters().AsNoTracking()
            .Include(r => r.Scores).Where(r => r.AdmissionRequestId == id && !r.IsDeleted).ToListAsync();
        if (regs.Count > 0)
        {
            var examIds = regs.Select(r => r.ExamId).Distinct().ToList();
            var exams = await db.AdmissionEntranceExams.IgnoreQueryFilters().AsNoTracking()
                .Include(e => e.Subjects).Where(e => examIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e);
            foreach (var r in regs)
            {
                if (!exams.TryGetValue(r.ExamId, out var ex)) continue;
                var subs = ex.Subjects.Where(s => !s.IsDeleted).OrderBy(s => s.OrderNo).ToList();
                var exRow = new DecisionExamRow
                {
                    ExamId = ex.Id, ExamTitleFa = ex.TitleFa,
                    ExamDateFa = ex.ExamAtUtc is DateTime eeu ? PersianDateHelper.ToJalaliString(PersianDateHelper.UtcToLocal(eeu)) : "—",
                    ExamNumber = string.IsNullOrWhiteSpace(r.ExamNumber) ? "—" : r.ExamNumber,
                    AttendanceFa = AdmissionAssessmentRules.ToFa(r.AttendanceStatus),
                    FinalizedFa = ex.Status == AdmissionExamStatus.Finalized ? "نتایج نهایی شده" : AdmissionAssessmentRules.ToFa(ex.Status),
                };
                decimal wSum = 0m, totalW = 0m; bool missingReq = false;
                foreach (var s2 in subs)
                {
                    var sc = r.Scores.FirstOrDefault(x => !x.IsDeleted && x.SubjectId == s2.Id);
                    var has = sc?.Score is not null;
                    exRow.Subjects.Add(new DecisionExamSubjectRow
                    {
                        TitleFa = s2.TitleFa,
                        ScoreFa = has ? sc!.Score!.Value.ToString("0.##") : "—",
                        MaxScoreFa = s2.MaxScore.ToString("0.##"),
                        CoefficientFa = s2.Coefficient.ToString("0.##"),
                        PassFa = s2.MinPassScore is decimal mp ? (has ? (sc!.Score!.Value >= mp ? "فوق حد" : "زیر حد") : "—") : "—",
                    });
                    if (s2.IsRequired && !has) missingReq = true;
                    if (has && s2.Coefficient > 0) { totalW += AdmissionAssessmentRules.NormalizePercent(sc!.Score!.Value, s2.MaxScore) * s2.Coefficient; wSum += s2.Coefficient; }
                }
                exRow.ExamPercentFa = missingReq ? "ناقص" : wSum > 0 ? Math.Round(totalW / wSum, 1).ToString("0.##") + "٪" : "—";
                model.Exams.Add(exRow);
            }
        }
        // تصمیم‌ها، تاریخچه و شروط (Phase 7.1.4.4 §6/§7) — اسنپ‌شات هرگز بازنویسی نمی‌شود
        var allDecisions = await db.AdmissionDecisions.IgnoreQueryFilters().AsNoTracking()
            .Where(d => d.AdmissionRequestId == id && !d.IsDeleted).OrderByDescending(d => d.DecidedAtUtc).ToListAsync();
        var decUserIds = allDecisions.Select(d => d.DecidedByUserId).Where(u => u.HasValue).Select(u => u!.Value).Distinct().ToList();
        var decUsers = decUserIds.Count == 0 ? new Dictionary<Guid, string>() : await userManager.Users.AsNoTracking()
            .Where(u => decUserIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => (u.FirstName + " " + u.LastName).Trim());
        for (var di = 0; di < allDecisions.Count; di++)
        {
            var d = allDecisions[di];
            var hrow = new DecisionHistoryRow
            {
                Id = d.Id, TypeFa = DecisionTypeFa(d.DecisionType), TypeClass = DecisionClassOf(d.DecisionType),
                DecidedAtFa = PersianDateHelper.ToJalaliDateTimeString(PersianDateHelper.UtcToLocal(d.DecidedAtUtc)),
                DecidedByFa = d.DecidedByUserId is Guid du && decUsers.TryGetValue(du, out var dun) ? dun : "—",
                ReasonFa = model.CanViewConfidential ? d.ReasonFa : null,
                NotesFa = model.CanViewConfidential ? d.NotesFa : null,
                FamilyNotesFa = d.FamilyNotesFa, SnapshotFa = d.AssessmentSnapshotFa,
                MinScoreWaived = d.MinScoreWaived, IsLatest = di == 0, ConditionsSummaryFa = d.ConditionsFa,
            };
            model.History.Add(hrow);
            if (di == 0) model.CurrentDecision = hrow;
        }
        var latestCond = allDecisions.FirstOrDefault(dd => dd.DecisionType == AdmissionDecisionType.ConditionalAdmit);
        if (latestCond is not null)
        {
            var conds = await db.AdmissionDecisionConditions.IgnoreQueryFilters().AsNoTracking()
                .Where(c => c.AdmissionDecisionId == latestCond.Id && !c.IsDeleted)
                .OrderBy(c => c.IsRequired).ThenBy(c => c.DeadlineUtc).ToListAsync();
            var respIds = conds.Select(c => c.ResponsibleUserId).Where(u => u.HasValue).Select(u => u!.Value).Distinct().ToList();
            var respUsers = respIds.Count == 0 ? new Dictionary<Guid, string>() : await userManager.Users.AsNoTracking()
                .Where(u => respIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => (u.FirstName + " " + u.LastName).Trim());
            foreach (var c in conds)
            {
                var isOverdue = c.DeadlineUtc is DateTime dl && dl < DateTime.UtcNow && c.Status is AdmissionConditionStatus.Pending or AdmissionConditionStatus.Fulfilled;
                model.Conditions.Add(new DecisionConditionRow
                {
                    Id = c.Id, TitleFa = c.TitleFa, DescriptionFa = c.DescriptionFa,
                    DeadlineFa = c.DeadlineUtc is DateTime dlc ? PersianDateHelper.ToJalaliString(PersianDateHelper.UtcToLocal(dlc)) : "بدون مهلت",
                    IsOverdue = isOverdue,
                    ResponsibleFa = c.ResponsibleUserId is Guid ru && respUsers.TryGetValue(ru, out var run) ? run : "—",
                    IsRequired = c.IsRequired,
                    StatusFa = ConditionStatusFa(c.Status) + (isOverdue && c.Status == AdmissionConditionStatus.Pending ? " (سررسید)" : ""),
                    StatusClass = ConditionStatusClass(c.Status),
                    FulfilledFa = c.FulfilledAtUtc is DateTime fa ? PersianDateHelper.ToJalaliDateTimeString(PersianDateHelper.UtcToLocal(fa)) : "—",
                    VerifiedFa = c.VerifiedAtUtc is DateTime va ? PersianDateHelper.ToJalaliDateTimeString(PersianDateHelper.UtcToLocal(va)) : "—",
                    VerifierFa = c.VerifiedByUserId is Guid vu && decUsers.TryGetValue(vu, out var vun) ? vun : "—",
                    NotesFa = c.VerificationNotesFa,
                });
            }
        }
        // D — جمع‌بندی ارزیابی (Phase 7.1.4.4 §3-D)
        var score = await assessment.ComputeAssessmentAsync(req);
        model.HasPolicy = score.HasPolicy; model.IsComplete = score.IsComplete; model.MinPassOk = score.MinPassOk;
        model.TotalPercent = score.TotalPercent; model.MissingRequiredFa = score.MissingRequiredFa; model.SummaryFa = score.SummaryFa;
        if (score.PolicyId is Guid spid)
        {
            var pol = await db.AdmissionAssessmentPolicies.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(p => p.Id == spid && !p.IsDeleted);
            model.PolicyTitleFa = pol?.TitleFa ?? "—"; model.PolicyMinFinalScore = pol?.MinFinalScore; model.PolicyAllowWaiver = pol?.AllowMinScoreWaiver ?? false;
        }
        foreach (var stv in score.Stages)
        {
            model.Stages.Add(new DecisionStageRow
            {
                TitleFa = stv.TitleFa,
                WeightFa = stv.Weight.ToString("0.##") + "٪",
                NormalizedFa = stv.HasResult || stv.IsExempt ? stv.NormalizedPercent.ToString("0.##") + "٪" : "—",
                ContributionFa = stv.HasResult ? (stv.NormalizedPercent * stv.Weight / 100m).ToString("0.##") : "—",
                StatusFa = stv.StatusFa,
                StatusClass = stv.IsExempt ? "status-info" : stv.HasResult ? (stv.Passed ? "status-active" : "status-warning") : "status-muted",
                IsRequired = stv.IsRequired, HasResult = stv.HasResult, IsExempt = stv.IsExempt,
            });
        }
        // E — وضعیت ظرفیت (از سرویس ظرفیت موجود)
        var gradeRemaining = -1;
        if (req.DesiredGrade > 0 && year is not null)
        {
            var infos = await capacityService.GetYearCapacityAsync(sid, req.AcademicYearId, req.DesiredGrade);
            var totalCap = infos.Sum(i => i.Capacity); var remaining = infos.Sum(i => Math.Max(0, i.Remaining));
            gradeRemaining = remaining;
            if (totalCap <= 0) model.CapacityFa = "ظرفیت برای این پایه تعریف نشده است";
            else if (remaining <= 0) { model.CapacityFa = "ظرفیت پایه تکمیل شده است"; model.CapacityClass = "status-danger"; }
            else { model.CapacityFa = remaining + " جای باقی‌مانده"; model.CapacityClass = "status-active"; }
            var assignable = infos.Where(i => i.Remaining > 0 && i.IsActive).ToList();
            model.AssignableFa = assignable.Count > 0 ? string.Join("، ", assignable.Select(i => i.ClassroomName + " (" + i.Remaining + ")")) : "کلاس قابل تخصیصی با ظرفیت فعال وجود ندارد";
        }
        var resv = await db.CapacityReservations.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.AdmissionRequestId == id && !x.IsDeleted).OrderByDescending(x => x.ReservedAtUtc).FirstOrDefaultAsync();
        model.ReservationFa = resv is null ? "بدون رزرو"
            : (resv.IsEffectivelyActive ? "رزرو فعال" : CapacityReservation.ToFa(resv.Status))
              + (resv.ExpiresAtUtc is DateTime exp ? " — انقضا: " + PersianDateHelper.ToJalaliString(PersianDateHelper.UtcToLocal(exp)) : "");
        var wl = await db.AdmissionWaitlistEntries.IgnoreQueryFilters().AsNoTracking()
            .Where(w => w.AdmissionRequestId == id && !w.IsDeleted).OrderByDescending(w => w.EntryDateUtc).FirstOrDefaultAsync();
        model.WaitlistFa = wl is null ? "خارج از لیست انتظار"
            : AdmissionWaitlistEntry.ToFa(wl.Status) + (wl.Priority > 0 ? " — اولویت " + wl.Priority : "");
        // F — چک‌لیست آمادگی («آماده تصمیم‌گیری» در برابر «آماده ثبت‌نام نهایی»)
        var readiness = await assessment.CheckReadinessAsync(req);
        var docsOk = model.DocRequiredCount == 0 || model.DocApprovedCount == model.DocRequiredCount;
        model.ReadyToEnroll = readiness.Ok && docsOk;
        model.ReadyToDecide = !score.HasPolicy || score.IsComplete;
        var unmetConds = model.Conditions.Where(c => c.IsRequired && !c.StatusFa.StartsWith("تأییدشده")).ToList();
        model.Checklist.Add(new DecisionCheckRow { Name = "ارزیابی الزامی", StateFa = !score.HasPolicy ? "بدون سیاست — فرایند ساده پذیرش" : score.IsComplete ? "تکمیل شده" : "ناقص", StateClass = !score.HasPolicy || score.IsComplete ? "status-active" : "status-warning", Reason = score.IsComplete ? null : "مراحل باقی‌مانده: " + string.Join("، ", score.MissingRequiredFa), FixUrl = "#assessment" });
        model.Checklist.Add(new DecisionCheckRow { Name = "تصمیم پذیرش", StateFa = model.CurrentDecision is null ? "ثبت نشده" : "ثبت شده — " + model.CurrentDecision.TypeFa, StateClass = model.CurrentDecision is null ? "status-warning" : "status-active", Reason = model.CurrentDecision is null ? "برای ادامهٔ گردش کار، تصمیم پذیرش ثبت کنید." : null, FixUrl = model.CurrentDecision is null ? "#decision-form" : null });
        model.Checklist.Add(new DecisionCheckRow { Name = "شروط پذیرش مشروط", StateFa = model.Conditions.Count == 0 ? "بدون شرط" : unmetConds.Count > 0 ? unmetConds.Count + " شرط الزامی تأییدنشده" : "همهٔ شروط الزامی تأیید شده‌اند", StateClass = model.Conditions.Count == 0 ? "status-muted" : unmetConds.Count > 0 ? "status-warning" : "status-active", Reason = unmetConds.Count > 0 ? string.Join("، ", unmetConds.Select(c => c.TitleFa)) : null, FixUrl = unmetConds.Count > 0 ? "#conditions" : null });
        model.Checklist.Add(new DecisionCheckRow { Name = "مدارک الزامی", StateFa = docsOk ? "تأیید شده" : "ناقص", StateClass = docsOk ? "status-active" : "status-warning", Reason = docsOk ? null : model.DocApprovedCount + " از " + model.DocRequiredCount + " مدرک الزامی تأیید شده است.", FixUrl = docsOk ? null : model.DocumentsUrl });
        model.Checklist.Add(new DecisionCheckRow { Name = "ظرفیت پایه", StateFa = gradeRemaining < 0 ? "—" : gradeRemaining <= 0 ? "تکمیل" : "موجود", StateClass = gradeRemaining < 0 ? "status-muted" : gradeRemaining <= 0 ? "status-warning" : "status-active", Reason = gradeRemaining >= 0 && gradeRemaining <= 0 ? "ظرفیت تکمیل است؛ رزرو یا لیست انتظار بررسی شود." : null, FixUrl = gradeRemaining >= 0 && gradeRemaining <= 0 ? $"/Admissions/Details/{id}?tab=enrollment" : null });
        model.Checklist.Add(new DecisionCheckRow { Name = "آمادگی ثبت‌نام نهایی (سمت سرور)", StateFa = readiness.Ok ? "آماده" : "مانع دارد", StateClass = readiness.Ok ? "status-active" : "status-danger", Reason = readiness.Ok ? readiness.SummaryFa : string.Join(" | ", readiness.Errors), FixUrl = $"/Admissions/Details/{id}?tab=enrollment" });
        // جمع‌بندی وضعیت متقاضی — مبتنی بر قواعد واقعی سیستم (نه هوش مصنوعی یا متن ساختگی) (Phase 7.1.4.4 §4)
        if (!score.HasPolicy) model.DecisionSupportFa.Add("برای این متقاضی سیاست ارزیابی تعریف نشده است؛ فرایند ساده پذیرش اعمال می‌شود.");
        else if (score.IsComplete) model.DecisionSupportFa.Add("تمام ارزیابی‌های الزامی تکمیل شده‌اند.");
        if (score.HasPolicy && model.PolicyMinFinalScore is decimal minf)
            model.DecisionSupportFa.Add(score.TotalPercent >= minf
                ? $"امتیاز نهایی ({score.TotalPercent:0.##}٪) از حداقل تعیین‌شده ({minf:0.##}) بیشتر است."
                : $"امتیاز نهایی ({score.TotalPercent:0.##}٪) زیر حداقل تعیین‌شده ({minf:0.##}) است.");
        else if (score.HasPolicy && !score.MinPassOk) model.DecisionSupportFa.Add("برخی مراحل زیر حد قبولی سیاست قرار دارند.");
        if (!docsOk) model.DecisionSupportFa.Add("یک یا چند مدرک الزامی هنوز تأیید نشده است.");
        if (gradeRemaining >= 0 && gradeRemaining <= 0) model.DecisionSupportFa.Add("ظرفیت پایه تکمیل شده است.");
        if (resv is not null && resv.IsEffectivelyActive) model.DecisionSupportFa.Add("متقاضی دارای رزرو فعال است.");
        if (model.Exams.Any(e => e.FinalizedFa != "نتایج نهایی شده")) model.DecisionSupportFa.Add("آزمون ورودی هنوز نهایی نشده است.");
        if (unmetConds.Count > 0) model.DecisionSupportFa.Add("شروط الزامی پذیرش مشروط در انتظار پیگیری و تأیید است.");
        if (model.CurrentDecision is not null) model.DecisionSupportFa.Add($"تصمیم فعلی: {model.CurrentDecision.TypeFa} — {model.CurrentDecision.DecidedAtFa}.");
        if (model.CurrentDecision is not null && allDecisions.Count > 0)
        {
            var lastDecTime = allDecisions[0].DecidedAtUtc;
            var resultsChanged = stageResultsAll.Any(r => r.RecordedAtUtc > lastDecTime);
            var policyChanged = score.PolicyId is Guid pp2 && await db.AdmissionAssessmentPolicies.IgnoreQueryFilters().AsNoTracking()
                .AnyAsync(p => p.Id == pp2 && p.UpdatedAt > lastDecTime);
            model.NeedsReconsiderWarning = resultsChanged || policyChanged;
            if (model.NeedsReconsiderWarning) model.DecisionSupportFa.Add("نتایج ارزیابی یا سیاست پس از آخرین تصمیم تغییر کرده‌اند؛ بررسی مجدد تصمیم توصیه می‌شود.");
        }
        // اسناد رسمی (Phase 7.1.4.4 §9) — قالب داخلی و خانواده جداگانه
        var hasSession = model.Interviews.Count > 0;
        var hasExamReg = model.Exams.Count > 0;
        var hasFinalizedExam = model.Exams.Any(e => e.FinalizedFa == "نتایج نهایی شده");
        var hasEval = model.Interviews.Any(i => i.HasEvaluation);
        var hasScores = score.HasPolicy || stageResultsAll.Count > 0 || hasFinalizedExam;
        var latestType = allDecisions.FirstOrDefault()?.DecisionType;
        var legacyAdm = req.Status is AdmissionStatus.Approved or AdmissionStatus.ReadyForEnrollment or AdmissionStatus.Enrolled;
        model.Docs.Add(new DecisionDocOption { Key = "interview-invite", TitleFa = "دعوت‌نامه مصاحبه", AudienceFa = "قابل ارائه به خانواده", Available = hasSession, UnavailableReason = hasSession ? null : "مصاحبه‌ای برنامه‌ریزی نشده است" });
        model.Docs.Add(new DecisionDocOption { Key = "exam-entry-card", TitleFa = "کارت ورود به جلسه آزمون", AudienceFa = "قابل ارائه به خانواده", Available = hasExamReg, UnavailableReason = hasExamReg ? null : "در آزمون ورودی ثبت‌نام نشده است" });
        model.Docs.Add(new DecisionDocOption { Key = "exam-result", TitleFa = "گزارش نتیجه آزمون", AudienceFa = "قابل ارائه به خانواده", Available = hasFinalizedExam, UnavailableReason = hasFinalizedExam ? null : "نتایج آزمون هنوز نهایی نشده است" });
        model.Docs.Add(new DecisionDocOption { Key = "interview-evaluation-form", TitleFa = "فرم ارزیابی مصاحبه", AudienceFa = "داخلی — شامل یادداشت کارشناس", Available = hasEval, UnavailableReason = hasEval ? null : "ارزیابی مصاحبه‌ای ثبت نشده است" });
        model.Docs.Add(new DecisionDocOption { Key = "assessment-report", TitleFa = "گزارش جامع ارزیابی", AudienceFa = "داخلی", Available = hasScores, UnavailableReason = hasScores ? null : "نتایج ارزیابی وجود ندارد" });
        model.Docs.Add(new DecisionDocOption { Key = "admission-letter", TitleFa = "اعلام پذیرش", AudienceFa = "قابل ارائه به خانواده", Available = latestType == AdmissionDecisionType.Admit || legacyAdm, UnavailableReason = latestType == AdmissionDecisionType.Admit || legacyAdm ? null : "تصمیم پذیرش ثبت نشده است" });
        model.Docs.Add(new DecisionDocOption { Key = "conditional-admission-letter", TitleFa = "اعلام پذیرش مشروط", AudienceFa = "قابل ارائه به خانواده", Available = latestType == AdmissionDecisionType.ConditionalAdmit, UnavailableReason = latestType == AdmissionDecisionType.ConditionalAdmit ? null : "تصمیم پذیرش مشروط ثبت نشده است" });
        // گزینه‌های مسئول پیگیری شروط
        var staffIds = await db.UserSchoolRoles.IgnoreQueryFilters().AsNoTracking().Where(r => r.SchoolId == sid && r.IsActive).Select(r => r.UserId).Distinct().ToListAsync();
        var staff = staffIds.Count == 0 ? new List<ApplicationUser>() : await userManager.Users.AsNoTracking().Where(u => staffIds.Contains(u.Id)).OrderBy(u => u.FirstName).ToListAsync();
        model.ResponsibleOptions = staff.Select(u => new SelectListItem(((u.FirstName ?? "") + " " + (u.LastName ?? "")).Trim(), u.Id.ToString())).ToList();
        model.Error = TempData["Error"] as string;
        model.Success = TempData["Success"] as string;
        return View(model);
    }

    /// <summary>فرم شرط پذیرش مشروط (بایندینگ فشرده از view — Phase 7.1.4.4 §6).</summary>
    public sealed class DecisionConditionForm
    {
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }
        public DateTime? Deadline { get; set; }
        public Guid? Responsible { get; set; }
        public bool Required { get; set; }
    }

    /// <summary>ثبت تصمیم پذیرش (Phase 7.1.4.4 §5) — عدول از حداقل‌ها با مجوز مستقل و تنظیمات سیاست؛ پذیرش نهایی هرگز دانش‌آموز ایجاد نمی‌کند.</summary>
    [HttpPost("Decisions/{id:guid}/Record")]
    [HasPermission(Permissions.AdmissionDecisionMake)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RecordDecision(Guid id, AdmissionDecisionType decisionType, string? reasonFa, string? notesFa, string? familyNotesFa, bool waiveMinScore, List<DecisionConditionForm>? conditions)
    {
        var req = await LoadOwnedRequestAsync(id);
        if (req is null) return NotFound();
        var permsD = await PermsAsync();
        if (waiveMinScore && !(permsD.Contains("*") || permsD.Contains(Permissions.AdmissionDecisionWaive)))
        {
            TempData["Error"] = "مجوز عدول مجاز از حداقل‌های سیاست را ندارید.";
            return RedirectToAction(nameof(DecisionWorkspace), new { id });
        }
        var inputs = (conditions ?? new List<DecisionConditionForm>()).Select(c => new DecisionConditionInput(c.Title, c.Description, c.Deadline, c.Responsible, c.Required)).ToList();
        var result = await assessment.RecordDecisionAsync(id, decisionType, reasonFa, notesFa, familyNotesFa, waiveMinScore, inputs, UserId() ?? Guid.Empty);
        if (!result.Ok)
        {
            TempData["Error"] = string.Join(" | ", result.Errors);
            return RedirectToAction(nameof(DecisionWorkspace), new { id });
        }
        await auditService.LogAsync(nameof(AdmissionDecision), result.Decision!.Id.ToString(), AuditAction.Create,
            summaryFa: $"تصمیم «{DecisionTypeFa(decisionType)}» برای متقاضی {req.ApplicantFirstName} {req.ApplicantLastName} ثبت شد."
                + (waiveMinScore ? " (عدول از حداقل‌های سیاست)" : "")
                + (string.IsNullOrWhiteSpace(reasonFa) ? "" : $" دلیل: {reasonFa.Trim()}"));
        TempData["Success"] = result.SummaryFa;
        return RedirectToAction(nameof(DecisionWorkspace), new { id, scroll = "history" });
    }

    /// <summary>به‌روزرسانی وضعیت شرط پذیرش مشروط (Phase 7.1.4.4 §6) — انقضا/لغو با دلیل؛ حذف خودکار متقاضی رخ نمی‌دهد.</summary>
    [HttpPost("Decisions/{id:guid}/Conditions/{condId:guid}/Status")]
    [HasPermission(Permissions.AdmissionDecisionMake)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateDecisionCondition(Guid id, Guid condId, AdmissionConditionStatus status, string? notesFa)
    {
        var reqC = await LoadOwnedRequestAsync(id);
        if (reqC is null) return NotFound();
        var resultC = await assessment.UpdateConditionStatusAsync(id, condId, status, notesFa, UserId() ?? Guid.Empty);
        if (!resultC.Ok)
        {
            TempData["Error"] = string.Join(" | ", resultC.Errors);
            return RedirectToAction(nameof(DecisionWorkspace), new { id, scroll = "conditions" });
        }
        await auditService.LogAsync(nameof(AdmissionDecisionCondition), condId.ToString(), AuditAction.Update,
            summaryFa: $"وضعیت شرط پذیرش متقاضی {reqC.ApplicantFirstName} {reqC.ApplicantLastName} به «{ConditionStatusFa(status)}» تغییر یافت."
                + (string.IsNullOrWhiteSpace(notesFa) ? "" : $" — {notesFa.Trim()}"));
        TempData["Success"] = resultC.SummaryFa;
        return RedirectToAction(nameof(DecisionWorkspace), new { id, scroll = "conditions" });
    }
    /// <summary>سند رسمی پذیرش (Phase 7.1.4.4 §9) — از موتور QuestPDF موجود؛ اسناد خانواده فاقد یادداشت‌های محرمانه و دلایل داخلی.</summary>
    [HttpGet("Decisions/{id:guid}/Documents/{docKey}")]
    [HasPermission(Permissions.AdmissionAssessmentView)]
    public async Task<IActionResult> AdmissionDocument(Guid id, string docKey)
    {
        var req = await LoadOwnedRequestAsync(id);
        if (req is null) return NotFound();
        var perms = await PermsAsync();
        var canConfidential = perms.Contains("*") || perms.Contains(Permissions.AdmissionInterviewConduct) || perms.Contains(Permissions.AdmissionDecisionMake);
        if (docKey == "interview-evaluation-form" && !canConfidential)
        {
            TempData["Error"] = "مشاهدهٔ فرم ارزیابی مصاحبه (سند داخلی با یادداشت کارشناس) نیازمند مجوز ارزیابی/تصمیم است.";
            return RedirectToAction(nameof(DecisionWorkspace), new { id });
        }
        var year = await db.AcademicYears.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(y => y.Id == req.AcademicYearId);
        var applicantName = ((req.ApplicantFirstName ?? "") + " " + (req.ApplicantLastName ?? "")).Trim();
        var tracking = string.IsNullOrWhiteSpace(req.TrackingCode) ? "—" : req.TrackingCode!;
        var nowJalali = PersianDateHelper.ToJalaliString(PersianDateHelper.TodayInTimeZone());
        var infoSection = new ReportSection("مشخصات متقاضی",
        [
            $"نام و نام خانوادگی: {applicantName}",
            $"کد رهگیری: {tracking}",
            $"سال تحصیلی: {year?.StartJalaliYear.ToString() ?? "—"}",
            $"پایه درخواستی: {GradeFa(req.DesiredGrade)}",
            $"نوع درخواست: {AppTypeFa(req.ApplicationType)}",
            $"تاریخ صدور: {nowJalali}",
        ]);
        var header = await BuildDecisionHeaderAsync();
        byte[]? photo = null;
        if (!string.IsNullOrWhiteSpace(req.PhotoPath))
        {
            try
            {
                var s = await fileStorage.OpenReadAsync(req.PhotoPath);
                if (s is not null) { using (s) { var ms = new MemoryStream(); await s.CopyToAsync(ms); photo = ms.ToArray(); } }
            }
            catch { /* تصویر قدیمی یا نامعتبر */ }
        }
        var docPrefix = docKey switch { "interview-invite" => "INV", "exam-entry-card" => "EXC", "exam-result" => "RES", "interview-evaluation-form" => "EVA", "assessment-report" => "ASS", "admission-letter" => "ADM", "conditional-admission-letter" => "CND", _ => "DOC" };
        var style = new ReportDocumentStyle(DocumentNumber: $"{docPrefix}-{req.Id.ToString("N")[..6]}", IssuedAtUtc: DateTime.UtcNow);
        var qr = $"SY-ADM-{tracking}-{docPrefix}";
        // دادهٔ مشترک اسناد
        var sessionsDoc = await db.AdmissionInterviewSessions.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.AdmissionRequestId == id && !s.IsDeleted && s.Status != AdmissionInterviewStatus.Cancelled)
            .OrderByDescending(s => s.ScheduledAtUtc).FirstOrDefaultAsync();
        var evalDoc = await db.AdmissionInterviewEvaluations.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.AdmissionRequestId == id && !e.IsDeleted).OrderByDescending(e => e.FinalizedAtUtc).FirstOrDefaultAsync();
        var evalUser = evalDoc?.EvaluatorUserId is Guid euv
            ? await userManager.Users.AsNoTracking().Where(u => u.Id == euv).Select(u => (u.FirstName + " " + u.LastName).Trim()).FirstOrDefaultAsync()
            : null;
        var regDoc = await db.AdmissionExamRegistrations.IgnoreQueryFilters().AsNoTracking()
            .Include(r => r.Scores).Where(r => r.AdmissionRequestId == id && !r.IsDeleted)
            .OrderByDescending(r => r.CreatedAt).FirstOrDefaultAsync();
        var examDoc = regDoc is not null
            ? await db.AdmissionEntranceExams.IgnoreQueryFilters().AsNoTracking().Include(e => e.Subjects).FirstOrDefaultAsync(e => e.Id == regDoc.ExamId)
            : null;
        var scoreDoc = await assessment.ComputeAssessmentAsync(req);
        var polDoc = scoreDoc.PolicyId is Guid pidDoc
            ? await db.AdmissionAssessmentPolicies.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(p => p.Id == pidDoc && !p.IsDeleted)
            : null;
        var latestDecDoc = await db.AdmissionDecisions.IgnoreQueryFilters().AsNoTracking()
            .Where(d => d.AdmissionRequestId == id && !d.IsDeleted).OrderByDescending(d => d.DecidedAtUtc).FirstOrDefaultAsync();
        var condRowsDoc = latestDecDoc is not null && latestDecDoc.DecisionType == AdmissionDecisionType.ConditionalAdmit
            ? await db.AdmissionDecisionConditions.IgnoreQueryFilters().AsNoTracking()
                .Where(c => c.AdmissionDecisionId == latestDecDoc.Id && !c.IsDeleted).OrderBy(c => c.IsRequired).ThenBy(c => c.DeadlineUtc).ToListAsync()
            : new List<AdmissionDecisionCondition>();
        var input = docKey switch
        {
            "interview-invite" => InviteDoc(),
            "exam-entry-card" => EntryCardDoc(),
            "exam-result" => ExamResultDoc(),
            "interview-evaluation-form" => EvalFormDoc(),
            "assessment-report" => AssessmentReportDoc(),
            "admission-letter" => AdmissionLetterDoc(),
            "conditional-admission-letter" => ConditionalLetterDoc(),
            _ => null,
        };
        if (input is null) return NotFound();
        return File(pdfReportService.Generate(input), "application/pdf", $"{docPrefix}-{tracking}.pdf");
        PersianReportInput InviteDoc() => new(
            header, "دعوت‌نامه مصاحبه", $"متقاضی: {applicantName} — کد رهگیری {tracking}", style,
            [
                sessionsDoc is not null
                    ? new ReportSection("زمان و محل مصاحبه",
                    [
                        $"نوع مصاحبه: {AdmissionAssessmentRules.ToFa(sessionsDoc.InterviewType)}",
                        $"زمان: {(sessionsDoc.ScheduledAtUtc is DateTime sdt ? PersianDateHelper.ToJalaliDateTimeString(PersianDateHelper.UtcToLocal(sdt)) : "—")}",
                        $"نحوه برگزاری: {AdmissionAssessmentRules.ToFa(sessionsDoc.Mode)}",
                        $"محل برگزاری: {sessionsDoc.LocationFa ?? "—"}",
                        $"لینک جلسه آنلاین: {sessionsDoc.OnlineMeetingLink ?? "—"}",
                        $"توضیحات قابل ارائه: {sessionsDoc.FamilyNotesFa ?? "—"}",
                    ])
                    : new ReportSection("مصاحبه", ["هنوز مصاحبه‌ای برای این متقاضی برنامه‌ریزی نشده است."]),
                new ReportSection("مدارک همراه", ["اصل کارنامه و مدارک هویتی متقاضی را همراه داشته باشید.", "لطفاً ۱۵ دقیقه قبل از شروع مصاحبه حضور برسید."]),
                infoSection,
            ],
            null, qr, "امضای مجری پذیرش و مهر مدرسه", null, photo);

        PersianReportInput EntryCardDoc() => new(
            header, "کارت ورود به جلسه آزمون", examDoc?.TitleFa ?? "آزمون ورودی", style,
            [
                examDoc is not null
                    ? new ReportSection("مشخصات آزمون",
                    [
                        $"عنوان آزمون: {examDoc.TitleFa}",
                        $"تاریخ و ساعت: {(examDoc.ExamAtUtc is DateTime eat ? PersianDateHelper.ToJalaliDateTimeString(PersianDateHelper.UtcToLocal(eat)) : "—")}",
                        $"مدت آزمون: {examDoc.DurationMinutes} دقیقه",
                        $"محل برگزاری: {examDoc.LocationFa ?? "—"}",
                        $"شماره داوطلبی: {regDoc?.ExamNumber ?? "—"}",
                        $"وضعیت حضور: {AdmissionAssessmentRules.ToFa(regDoc?.AttendanceStatus ?? AdmissionExamAttendance.NotMarked)}",
                    ])
                    : new ReportSection("آزمون", ["ثبت‌نامی در آزمون ورودی برای این متقاضی وجود ندارد."]),
                examDoc is not null
                    ? new ReportSection("دروس آزمون", examDoc.Subjects.Where(s => !s.IsDeleted).OrderBy(s => s.OrderNo).Select(s => $"{s.TitleFa} — حداکثر نمره {s.MaxScore:0.##} — ضریب {s.Coefficient:0.##}").ToList())
                    : new ReportSection("دروس", []),
                new ReportSection("ضوابط", ["همراه‌داشتن این کارت و مدرک هویتی الزامی است.", "ورود به جلسه بیش از ۱۵ دقیقه پس از شروع آزمون ممنوع است."]),
                infoSection,
            ],
            null, qr, "امضای مجری پذیرش و مهر مدرسه", null, photo);

        PersianReportInput ExamResultDoc()
        {
            var rows = new List<string[]>();
            if (examDoc is not null && regDoc is not null)
                foreach (var s in examDoc.Subjects.Where(s => !s.IsDeleted).OrderBy(s => s.OrderNo))
                {
                    var sc = regDoc.Scores.FirstOrDefault(x => !x.IsDeleted && x.SubjectId == s.Id);
                    rows.Add([
                        s.TitleFa,
                        sc?.Score is decimal rv ? rv.ToString("0.##") : "ثبت‌نشده",
                        s.MaxScore.ToString("0.##"),
                        s.Coefficient.ToString("0.##"),
                        s.MinPassScore is decimal mp ? (sc?.Score is decimal pv ? (pv >= mp ? "فوق حد" : "زیر حد") : "—") : "—",
                    ]);
                }
            return new(
                header, "گزارش نتیجه آزمون", examDoc?.TitleFa ?? "آزمون ورودی", style,
                [
                    new ReportSection("نتیجه آزمون",
                    [
                        $"شماره داوطلبی: {regDoc?.ExamNumber ?? "—"}",
                        $"وضعیت: {(examDoc?.Status == AdmissionExamStatus.Finalized ? "نتایج نهایی شده" : AdmissionAssessmentRules.ToFa(examDoc?.Status ?? AdmissionExamStatus.Draft))}",
                        $"امتیاز وزنی آزمون: {ExamPercentOf(examDoc, regDoc)}",
                    ]),
                    infoSection,
                ],
                rows.Count > 0 ? new ReportTable(["درس", "نمره", "حداکثر نمره", "ضریب", "وضعیت حد قبولی"], rows) : null,
                qr, "امضای مجری پذیرش و مهر مدرسه", ["این گزارش جهت اطلاع خانواده صادر شده و مبنای نهایی تصمیم پذیرش است."], photo);
        }

        PersianReportInput EvalFormDoc() => new(
            header, "فرم ارزیابی مصاحبه", evalDoc is not null ? $"ارزیاب: {evalUser ?? "—"}" : null, style,
            [
                evalDoc is not null
                    ? new ReportSection("خلاصه ارزیابی",
                    [
                        $"وضعیت ارزیابی: {AdmissionAssessmentRules.ToFa(evalDoc.Status)}",
                        $"پیشنهاد ارزیاب: {(evalDoc.Recommendation is AssessmentRecommendation recE ? AdmissionAssessmentRules.ToFa(recE) : "—")}",
                        $"نقاط قوت: {evalDoc.StrengthsFa ?? "—"}",
                        $"نیازهای آموزشی: {evalDoc.EducationalNeedsFa ?? "—"}",
                    ])
                    : new ReportSection("ارزیابی", ["ارزیابی مصاحبه‌ای برای این متقاضی ثبت نشده است."]),
                new ReportSection("یادداشت کارشناس (محرمانه — فقط نسخهٔ داخلی)", [evalDoc?.ExpertNotesFa is string en && en.Length > 0 ? en : "—"]),
                infoSection,
            ],
            null, qr, "امضای ارزیاب و مهر مدرسه", ["سند داخلی — شامل یادداشت محرمانه کارشناس؛ ارائه به خانواده ممنوع."], photo);
        PersianReportInput AssessmentReportDoc()
        {
            var rows = scoreDoc.Stages.Select(s => new string[]
            {
                s.TitleFa,
                s.StatusFa,
                s.HasResult || s.IsExempt ? s.NormalizedPercent.ToString("0.##") + "٪" : "—",
                s.Weight.ToString("0.##") + "٪",
                s.HasResult ? (s.NormalizedPercent * s.Weight / 100m).ToString("0.##") : "—",
            }).ToList();
            var ivPct = scoreDoc.Stages.FirstOrDefault(s => IsInterviewStage(s.StageType) && s.HasResult);
            return new(
                header, "گزارش جامع ارزیابی متقاضی", polDoc?.TitleFa ?? "بدون سیاست ارزیابی", style,
                [
                    new ReportSection("جمع‌بندی امتیاز",
                    [
                        $"سیاست ارزیابی: {polDoc?.TitleFa ?? "ندارد — فرایند ساده پذیرش"}",
                        $"امتیاز وزنی نهایی: {(scoreDoc.HasPolicy && scoreDoc.IsComplete ? scoreDoc.TotalPercent.ToString("0.##") + "٪" : "ارزیابی ناقص — نتیجهٔ قطعی نیست")}",
                        $"حداقل امتیاز قبولی سیاست: {(polDoc?.MinFinalScore is decimal mfs ? mfs.ToString("0.##") : "تعیین‌نشده")}",
                        $"احراز حداقل‌ها: {(scoreDoc.MinPassOk ? "بله" : "خیر")}",
                        $"مراحل باقی‌مانده: {(scoreDoc.MissingRequiredFa.Count > 0 ? string.Join("، ", scoreDoc.MissingRequiredFa) : "هیچ")}",
                        $"توضیح موتور امتیازدهی: {scoreDoc.SummaryFa}",
                    ]),
                    new ReportSection("مصاحبه و آزمون",
                    [
                        $"امتیاز مصاحبه: {(ivPct is not null ? ivPct.NormalizedPercent.ToString("0.##") + "٪" : "—")}",
                        $"امتیاز آزمون ورودی: {ExamPercentOf(examDoc, regDoc)}",
                    ]),
                    infoSection,
                ],
                rows.Count > 0 ? new ReportTable(["مرحله", "وضعیت", "امتیاز نرمال‌شده", "وزن", "سهم در نتیجهٔ نهایی"], rows) : null,
                qr, "امضای مجری پذیرش و مهر مدرسه", ["سند داخلی — فقط برای استفاده مدرسه."], photo);
        }

        PersianReportInput AdmissionLetterDoc() => new(
            header, "اعلام پذیرش", $"متقاضی: {applicantName}", style,
            [
                new ReportSection("تصمیم پذیرش",
                new List<string>
                {
                    $"نتیجه: پذیرش دانش‌آموز در {GradeFa(req.DesiredGrade)} برای سال تحصیلی {year?.StartJalaliYear.ToString() ?? "—"}.",
                    $"امتیاز نهایی ارزیابی: {(scoreDoc.HasPolicy && scoreDoc.IsComplete ? scoreDoc.TotalPercent.ToString("0.##") + "٪" : "—")}",
                    "اقدام بعدی: تکمیل ثبت‌نام نهایی از طریق مدرسه (ارائه اصل مدارک و تعیین کلاس).",
                    string.IsNullOrWhiteSpace(latestDecDoc?.FamilyNotesFa) ? "" : $"توضیحات: {latestDecDoc!.FamilyNotesFa}",
                }.Where(x => x.Length > 0).ToList()),
                infoSection,
            ],
            null, qr, "امضای مدیر مدرسه و مهر", null, photo);

        PersianReportInput ConditionalLetterDoc() => new(
            header, "اعلام پذیرش مشروط", $"متقاضی: {applicantName}", style,
            [
                new ReportSection("تصمیم پذیرش مشروط",
                new List<string>
                {
                    $"نتیجه: پذیرش مشروط دانش‌آموز در {GradeFa(req.DesiredGrade)} برای سال تحصیلی {year?.StartJalaliYear.ToString() ?? "—"}.",
                    "تحقق شروط زیر پیش از ثبت‌نام نهایی الزامی است.",
                    "انقضای هر شرط موجب رد خودکار متقاضی نمی‌شود؛ پیگیری با مسئول پذیرش است.",
                    string.IsNullOrWhiteSpace(latestDecDoc?.FamilyNotesFa) ? "" : $"توضیحات: {latestDecDoc!.FamilyNotesFa}",
                }.Where(x => x.Length > 0).ToList()),
                infoSection,
            ],
            condRowsDoc.Count > 0
                ? new ReportTable(["شرط", "توضیح", "مهلت", "الزامی/اختیاری"],
                    condRowsDoc.Select(c => new string[]
                    {
                        c.TitleFa,
                        c.DescriptionFa ?? "—",
                        c.DeadlineUtc is DateTime cdl ? PersianDateHelper.ToJalaliString(PersianDateHelper.UtcToLocal(cdl)) : "بدون مهلت",
                        c.IsRequired ? "الزامی" : "اختیاری",
                    }).ToList())
                : null,
            qr, "امضای مدیر مدرسه و مهر", ["این سند صرفاً جهت اطلاع خانواده صادر شده است."], photo);
    }

    private async Task<ReportSchoolHeader> BuildDecisionHeaderAsync()
    {
        var school = await db.Schools.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(s => s.SchoolId == SchoolId);
        byte[]? logo = null;
        if (!string.IsNullOrWhiteSpace(school?.LogoPath))
        {
            try
            {
                var s = await fileStorage.OpenReadAsync(school.LogoPath);
                if (s is not null) { using (s) { var ms = new MemoryStream(); await s.CopyToAsync(ms); logo = ms.ToArray(); } }
            }
            catch { /* لوگوی قدیمی/نامعتبر */ }
        }
        return new ReportSchoolHeader(
            school?.DisplayName ?? school?.Name ?? "مدرسه‌یار",
            school?.SchoolCode ?? school?.ShortName,
            school?.Address, school?.Phone, school?.Email, school?.Website, logo);
    }

    private static string ExamPercentOf(AdmissionEntranceExam? ex, AdmissionExamRegistration? reg)
    {
        if (ex is null || reg is null) return "—";
        decimal wSum = 0m, total = 0m; bool missing = false;
        foreach (var s in ex.Subjects.Where(s => !s.IsDeleted))
        {
            var sc = reg.Scores.FirstOrDefault(x => !x.IsDeleted && x.SubjectId == s.Id);
            if (s.IsRequired && sc?.Score is not decimal) missing = true;
            if (sc?.Score is decimal raw && s.Coefficient > 0) { total += AdmissionAssessmentRules.NormalizePercent(raw, s.MaxScore) * s.Coefficient; wSum += s.Coefficient; }
        }
        if (missing) return "ناقص (نمرهٔ درس الزامی ثبت نشده)";
        return wSum > 0m ? Math.Round(total / wSum, 1).ToString("0.##") + "٪" : "—";
    }
}