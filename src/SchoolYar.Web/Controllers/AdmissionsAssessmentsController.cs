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
            model.EvaluatorOptions = await userManager.Users.AsNoTracking().Where(u => interviewerIds.Contains(u.Id))
                .OrderBy(u => u.FullName).Select(u => new SelectListItem(u.FullName, u.Id.ToString(), u.Id == evaluator)).ToListAsync();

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
            });
        }
        IEnumerable<AssessmentRow> filtered = card switch
        {
            "awaiting" or "incomplete" => rows.Where(r => r.HasPolicy && !r.IsComplete),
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
            new() { LabelFa = "در انتظار ارزیابی", Count = rows.Count(r => r.HasPolicy && !r.IsComplete), FilterKey = "awaiting", ColorClass = "text-warning" },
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

    /// <summary>تعیین/تغییر نوبت مصاحبه — کنترل تداخل زمانی مصاحبه‌کننده و محل + همگام‌سازی تقویم.</summary>
    [HttpPost("Interviews/Schedule")]
    [HasPermission(Permissions.AdmissionInterviewSchedule)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ScheduleInterview(Guid requestId, Guid? sessionId, AdmissionInterviewType interviewType,
        AdmissionInterviewMode mode, DateTime scheduledAtUtc, int durationMinutes, string? locationFa, string? onlineLink,
        Guid? interviewerUserId, Guid? policyStageId, string? notesFa)
    {
        var sid = SchoolId; var req = await LoadOwnedRequestAsync(requestId);
        if (sid == Guid.Empty || req is null) return NotFound();
        AdmissionInterviewSession session;
        if (sessionId is Guid sidn)
        {
            session = await db.AdmissionInterviewSessions.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.Id == sidn && s.AdmissionRequestId == requestId && !s.IsDeleted)
                      ?? new AdmissionInterviewSession { SchoolId = sid, AdmissionRequestId = requestId };
            if (session.Id == Guid.Empty) db.AdmissionInterviewSessions.Add(session);
        }
        else { session = new AdmissionInterviewSession { SchoolId = sid, AdmissionRequestId = requestId }; db.AdmissionInterviewSessions.Add(session); }
        var dur = durationMinutes <= 0 ? 30 : durationMinutes;
        var endUtc = scheduledAtUtc.AddMinutes(dur);
        if (interviewerUserId is Guid iv && await db.AdmissionInterviewSessions.IgnoreQueryFilters().AnyAsync(s =>
            s.Id != session.Id && s.InterviewerUserId == iv && !s.IsDeleted && s.Status != AdmissionInterviewStatus.Cancelled
            && s.ScheduledAtUtc != null && s.ScheduledAtUtc < endUtc && scheduledAtUtc < s.ScheduledAtUtc!.Value.AddMinutes(s.DurationMinutes)))
            return BackToAssessment(requestId, false, "مصاحبه‌کننده در این بازهٔ زمانی مصاحبهٔ دیگری دارد.");
        if (mode == AdmissionInterviewMode.InPerson && !string.IsNullOrWhiteSpace(locationFa) && await db.AdmissionInterviewSessions.IgnoreQueryFilters().AnyAsync(s =>
            s.Id != session.Id && s.LocationFa == locationFa && !s.IsDeleted && s.Status != AdmissionInterviewStatus.Cancelled
            && s.ScheduledAtUtc != null && s.ScheduledAtUtc < endUtc && scheduledAtUtc < s.ScheduledAtUtc!.Value.AddMinutes(s.DurationMinutes)))
            return BackToAssessment(requestId, false, "محل برگزاری در این بازه رزرو شده است.");
        session.InterviewType = interviewType; session.Mode = mode; session.ScheduledAtUtc = scheduledAtUtc;
        session.DurationMinutes = dur; session.LocationFa = locationFa; session.OnlineMeetingLink = onlineLink;
        session.InterviewerUserId = interviewerUserId; session.PolicyStageId = policyStageId; session.NotesFa = notesFa;
        session.Status = AdmissionInterviewStatus.Scheduled;
        await db.SaveChangesAsync();
        await calendarSync.SyncAdmissionInterviewAsync(sid, session.Id, req.ApplicantFirstName + " " + req.ApplicantLastName, scheduledAtUtc, endUtc, true);
        await auditService.LogAsync(nameof(AdmissionInterviewSession), session.Id.ToString(), AuditAction.Create, summaryFa: "نوبت مصاحبه تعیین/تغییر شد.");
        return BackToAssessment(requestId, true, "نوبت مصاحبه ثبت شد و در تقویم نمایش داده می‌شود.");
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

    /// <summary>ثبت حضور/غیبت یا نیازمند تجدید نوبت.</summary>
    [HttpPost("Interviews/Attendance")]
    [HasPermission(Permissions.AdmissionInterviewConduct)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkInterviewAttendance(Guid requestId, Guid sessionId, string attendance)
    {
        var req = await LoadOwnedRequestAsync(requestId);
        if (req is null) return NotFound();
        var session = await db.AdmissionInterviewSessions.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.Id == sessionId && s.AdmissionRequestId == requestId && !s.IsDeleted);
        if (session is null) return NotFound();
        session.Status = attendance switch
        {
            "held" => AdmissionInterviewStatus.Held,
            "reschedule" => AdmissionInterviewStatus.NeedsReschedule,
            _ => AdmissionInterviewStatus.NoShow,
        };
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(AdmissionInterviewSession), session.Id.ToString(), AuditAction.Update,
            summaryFa: $"وضعیت مصاحبه به «{AdmissionAssessmentRules.ToFa(session.Status)}» تغییر کرد.");
        return BackToAssessment(requestId, true, "وضعیت مصاحبه ثبت شد.");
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

    /// <summary>ذخیرهٔ ارزیابی مصاحبه (پیش‌نویس یا نهایی) با امتیاز معیارها — فرم پویا (Phase 7.1.4 §5). یادداشت کارشناس محرمانه و هرگز چاپ نمی‌شود.</summary>
    [HttpPost("Evaluations/Save")]
    [HasPermission(Permissions.AdmissionInterviewConduct)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveEvaluation(Guid requestId, Guid? evaluationId, Guid? sessionId, Guid? policyStageId,
        string? strengthsFa, string? educationalNeedsFa, string? expertNotesFa, AssessmentRecommendation recommendation,
        bool finalize, Guid[]? criterionIds, decimal?[]? scores, string?[]? comments)
    {
        var sid = SchoolId; var req = await LoadOwnedRequestAsync(requestId);
        if (sid == Guid.Empty || req is null) return NotFound();
        AdmissionInterviewEvaluation eval;
        if (evaluationId is Guid eid)
        {
            eval = await db.AdmissionInterviewEvaluations.IgnoreQueryFilters().FirstOrDefaultAsync(e => e.Id == eid && e.AdmissionRequestId == requestId && !e.IsDeleted)
                   ?? new AdmissionInterviewEvaluation { SchoolId = sid, AdmissionRequestId = requestId };
            if (eval.Id == Guid.Empty) db.AdmissionInterviewEvaluations.Add(eval);
        }
        else { eval = new AdmissionInterviewEvaluation { SchoolId = sid, AdmissionRequestId = requestId }; db.AdmissionInterviewEvaluations.Add(eval); }
        eval.SessionId = sessionId; eval.PolicyStageId = policyStageId;
        eval.StrengthsFa = strengthsFa; eval.EducationalNeedsFa = educationalNeedsFa;
        eval.ExpertNotesFa = expertNotesFa; eval.Recommendation = recommendation;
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
            await assessment.FinalizeEvaluationAsync(eval.Id, UserId() ?? Guid.Empty);
            await auditService.LogAsync(nameof(AdmissionInterviewEvaluation), eval.Id.ToString(), AuditAction.Update, summaryFa: "ارزیابی مصاحبه نهایی و در امتیاز وزنی لحاظ شد.");
            return BackToAssessment(requestId, true, "ارزیابی مصاحبه ثبت نهایی شد.");
        }
        eval.Status = AdmissionEvaluationStatus.Draft;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(AdmissionInterviewEvaluation), eval.Id.ToString(), AuditAction.Create, summaryFa: "پیش‌نویس ارزیابی مصاحبه ذخیره شد.");
        return BackToAssessment(requestId, true, "پیش‌نویس ارزیابی ذخیره شد.");
    }
}