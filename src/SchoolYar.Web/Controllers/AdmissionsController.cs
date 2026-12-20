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

[Authorize]
public class AdmissionsController(
    SchoolYarDbContext db,
    IAuditService auditService,
    IMessageService messageService,
    UserManager<ApplicationUser> userManager,
    IImageService imageService,
    IFileStorage fileStorage,
    IPermissionEvaluator permissionEvaluator,
    AdmissionCapacityService capacityService,
    FinalEnrollmentService enrollmentService,
    IPdfReportService pdfReportService,
    IAdmissionAssessmentService assessmentService) : Controller
{
    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    [HttpGet]
    [HasPermission(Permissions.AdmissionView)]
    public async Task<IActionResult> Index(string? search, string? status, int? grade, Guid? yearId, int page = 1, int pageSize = 25)
    {
        var sid = SchoolId;
        pageSize = PagedListViewModel<AdmissionListRow>.AllowedPageSizes.Contains(pageSize) ? pageSize : 25;
        page = Math.Max(1, page);
        if (sid is null)
            return View(new PagedListViewModel<AdmissionListRow> { Items = [], TotalCount = 0, Page = page, PageSize = pageSize });

        // Phase 7.1 §2/§4: سال نمایشی (منبع مشترک AcademicYearContext) مبنای فهرست و شاخص‌هاست
        var displayYearId = yearId ?? await SchoolYar.Web.Services.AcademicYearContext.ResolveDisplayYearAsync(Request.Cookies, sid.Value, db);

        var query = db.AdmissionRequests.AsNoTracking().Where(a => a.SchoolId == sid);
        if (displayYearId is Guid dy) query = query.Where(a => a.AcademicYearId == dy);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            query = query.Where(a => a.ApplicantFirstName.Contains(s) || a.ApplicantLastName.Contains(s)
                || a.GuardianFullName.Contains(s) || a.GuardianMobile.Contains(s));
        }
        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<AdmissionStatus>(status, out var statusEnum))
            query = query.Where(a => a.Status == statusEnum);
        if (grade is > 0) query = query.Where(a => a.DesiredGrade == grade);

        var total = await query.CountAsync();
        var entities = await query
            .OrderByDescending(a => a.CreatedAt)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync();
        var items = entities.Select(a => new AdmissionListRow
        {
            Id = a.Id,
            FullName = a.ApplicantFirstName + " " + a.ApplicantLastName,
            Initials = InitialsOf(a.ApplicantFirstName, a.ApplicantLastName),
            GuardianName = a.GuardianFullName,
            GuardianMobile = a.GuardianMobile,
            DesiredGrade = a.DesiredGrade,
            GradeFa = GradeFa(a.DesiredGrade),
            StatusFa = AdmissionWorkflow.ToFa(a.Status),
            StatusKey = a.Status.ToString(),
            BadgeClass = BadgeClassOf(a.Status),
            StatusIcon = StatusIconOf(a.Status),
            NextActionFa = NextActionFa(a.Status),
            CreatedAtJalali = PersianDateHelper.ToJalaliDateTimeString(a.CreatedAt),
            IsDraft = a.Status == AdmissionStatus.Draft,
        }).ToList();

        // شاخص‌های مدیریتی (محدود به مدرسه + سال نمایشی، مستقل از فیلترهای فهرست) — Phase 7.1 §2
        var kpiQuery = db.AdmissionRequests.AsNoTracking().Where(a => a.SchoolId == sid);
        if (displayYearId is Guid dy2) kpiQuery = kpiQuery.Where(a => a.AcademicYearId == dy2);
        var statusCounts = await kpiQuery.GroupBy(a => a.Status)
            .Select(g => new { g.Key, Count = g.Count() }).ToListAsync();
        int C(AdmissionStatus s) => statusCounts.FirstOrDefault(x => x.Key == s)?.Count ?? 0;
        var kpi = new AdmissionKpi
        {
            Total = statusCounts.Sum(x => x.Count),
            UnderReview = C(AdmissionStatus.UnderReview),
            DocumentsIncomplete = C(AdmissionStatus.DocumentsIncomplete),
            Enrolled = C(AdmissionStatus.Enrolled),
        };

        var model = new PagedListViewModel<AdmissionListRow> { Items = items, TotalCount = total, Page = page, PageSize = pageSize };
        ViewData["Kpi"] = kpi;
        ViewData["DisplayYearId"] = displayYearId?.ToString();
        ViewData["Grade"] = grade;
        ViewData["Query"] = new ListQueryParameters { Search = search, Page = page, PageSize = pageSize, Status = status };
        ViewData["StatusOptions"] = Enum.GetValues<AdmissionStatus>()
            .Select(s => new SelectListItem(AdmissionWorkflow.ToFa(s), s.ToString(), s.ToString() == status));
        return View(model);
    }

    [HttpGet]
    [HasPermission(Permissions.AdmissionCreate)]
    public async Task<IActionResult> Create() => View("Wizard", await BuildFormModelAsync(null));

    [HttpPost]
    [HasPermission(Permissions.AdmissionCreate)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(AdmissionFormViewModel model)
    {
        if (SchoolId is null)
        {
            ModelState.AddModelError(string.Empty, "این کاربر به مدرسه‌ای متصل نیست.");
            return await FormWithErrorAsync(model);
        }

        if (!TryParseDate(model.BirthDateJalali, out var birth))
        {
            ModelState.AddModelError(nameof(model.BirthDateJalali), "تاریخ تولد شمسی معتبر نیست. مثال: 1404-05-10");
            return await FormWithErrorAsync(model);
        }

        // Phase 7.1.2 — اعتبارسنجی یکپارچه سمت سرور (اتصال ثبت‌نام مجدد، تکرار، سرپرستان)
        var guardErrors = await ValidateApplicationAsync(model);
        if (guardErrors.Count > 0)
        {
            foreach (var e in guardErrors) ModelState.AddModelError(string.Empty, e);
            return await FormWithErrorAsync(model);
        }

        // ثبت‌نام مجدد: اطلاعات هویتی از پروندهٔ موجود خوانده می‌شود (پروندهٔ اصلی پیش از تأیید تغییر نمی‌کند)
        Student? linkedStudent = null;
        if (model.ApplicationType == AdmissionApplicationType.ReEnrollment && model.ExistingStudentId is Guid eid)
            linkedStudent = await db.Students.AsNoTracking().FirstOrDefaultAsync(s => s.Id == eid && s.SchoolId == SchoolId && !s.IsDeleted);

        var yearId = model.AcademicYearId ?? throw new InvalidOperationException("سال تحصیلی فعال تعریف نشده است.");
        var request = new AdmissionRequest
        {
            SchoolId = SchoolId.Value,
            AcademicYearId = yearId,
            ApplicantFirstName = (linkedStudent?.FirstName ?? model.ApplicantFirstName).Trim(),
            ApplicantLastName = (linkedStudent?.LastName ?? model.ApplicantLastName).Trim(),
            NationalId = (linkedStudent is not null ? linkedStudent.NationalId : model.NationalId)?.Trim(),
            BirthDate = linkedStudent is not null ? linkedStudent.BirthDate : birth,
            Gender = linkedStudent is not null ? linkedStudent.Gender : model.Gender,
            GuardianRelationship = model.GuardianRelationship,
            GuardianFullName = model.GuardianFullName.Trim(),
            GuardianMobile = model.GuardianMobile.Trim(),
            DesiredGrade = model.DesiredGrade,
            Notes = model.Notes?.Trim(),
            ApplicationType = model.ApplicationType,
            PreviousSchoolName = model.PreviousSchoolName?.Trim(),
            HowHeardAboutSchool = model.HowHeardAboutSchool?.Trim(),
            InternalNote = model.InternalNote?.Trim(),
            PreviousProvince = model.PreviousProvince?.Trim(),
            PreviousCity = model.PreviousCity?.Trim(),
            PreviousGrade = model.PreviousGrade,
            PreviousAcademicYear = model.PreviousAcademicYear?.Trim(),
            TransferReason = model.TransferReason?.Trim(),
            ExistingStudentId = linkedStudent?.Id,
            TrackingCode = await GenerateTrackingCodeAsync(SchoolId.Value, yearId),
            WizardStep = 6,
            Status = AdmissionStatus.Draft,
            StatusChangedAt = DateTime.UtcNow,
            StatusChangedBy = UserId(),
        };
        db.AdmissionRequests.Add(request);
        await db.SaveChangesAsync();

        await SyncGuardiansAsync(request, model.Guardians);
        await ApplyPhotoAsync(request, model.PhotoDataUrl, model.RemovePhoto);

        await auditService.LogAsync(nameof(AdmissionRequest), request.Id.ToString(), AuditAction.Create,
            summaryFa: $"درخواست پذیرش «{request.ApplicantFirstName} {request.ApplicantLastName}» ایجاد شد (کد رهگیری {request.TrackingCode}).");
        TempData["Success"] = "درخواست ثبت شد. برای ارسال به صف بررسی، آن را ارسال کنید.";
        return RedirectToAction(nameof(Details), new { id = request.Id });
    }

    /// <summary>ذخیرهٔ پیش‌نویس در میانهٔ مراحل — نیازمند تکمیل فیلدهای مراحل بعد نیست (Phase 7.1.2 §5).</summary>
    [HttpPost]
    [HasPermission(Permissions.AdmissionCreate)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveDraft(AdmissionFormViewModel model, int wizardStep = 1, bool saveAndExit = false)
    {
        if (SchoolId is null)
        {
            TempData["Error"] = "این کاربر به مدرسه‌ای متصل نیست.";
            return RedirectToAction(nameof(Index));
        }
        wizardStep = Math.Clamp(wizardStep, 1, 6);
        AdmissionRequest request;
        var created = false;
        if (model.Id is Guid id)
        {
            var found = await db.AdmissionRequests.FirstOrDefaultAsync(a => a.Id == id);
            if (found is null || found.SchoolId != SchoolId)
            {
                TempData["Error"] = "درخواست یافت نشد.";
                return RedirectToAction(nameof(Index));
            }
            if (found.Status != AdmissionStatus.Draft)
            {
                TempData["Error"] = "فقط پیش‌نویس قابل ویرایش است.";
                return RedirectToAction(nameof(Details), new { id });
            }
            request = found;
        }
        else
        {
            var yearId = model.AcademicYearId;
            if (yearId is null)
                yearId = await db.AcademicYears.Where(y => y.SchoolId == SchoolId)
                    .OrderByDescending(y => y.IsCurrent).ThenByDescending(y => y.StartJalaliYear)
                    .Select(y => (Guid?)y.Id).FirstOrDefaultAsync();
            if (yearId is null)
            {
                TempData["Error"] = "سال تحصیلی فعال تعریف نشده است؛ ابتدا یک سال را انتخاب کنید.";
                return RedirectToAction(nameof(Index));
            }
            request = new AdmissionRequest
            {
                SchoolId = SchoolId.Value,
                AcademicYearId = yearId.Value,
                TrackingCode = await GenerateTrackingCodeAsync(SchoolId.Value, yearId.Value),
                Status = AdmissionStatus.Draft,
                StatusChangedAt = DateTime.UtcNow,
                StatusChangedBy = UserId(),
            };
            db.AdmissionRequests.Add(request);
            created = true;
        }

        // اعمال مقادیر ارسال‌شده — ذخیرهٔ جزئی بدون اعتبارسنجی کامل
        if (model.AcademicYearId is Guid yid2) request.AcademicYearId = yid2;
        request.ApplicantFirstName = (model.ApplicantFirstName ?? string.Empty).Trim();
        request.ApplicantLastName = (model.ApplicantLastName ?? string.Empty).Trim();
        request.NationalId = model.NationalId?.Trim();
        if (TryParseDate(model.BirthDateJalali, out var birthDraft)) request.BirthDate = birthDraft;
        request.Gender = model.Gender;
        request.GuardianRelationship = model.GuardianRelationship;
        request.GuardianFullName = (model.GuardianFullName ?? string.Empty).Trim();
        request.GuardianMobile = (model.GuardianMobile ?? string.Empty).Trim();
        request.DesiredGrade = model.DesiredGrade;
        request.Notes = model.Notes?.Trim();
        request.ApplicationType = model.ApplicationType;
        request.PreviousSchoolName = model.PreviousSchoolName?.Trim();
        request.HowHeardAboutSchool = model.HowHeardAboutSchool?.Trim();
        request.InternalNote = model.InternalNote?.Trim();
        request.PreviousProvince = model.PreviousProvince?.Trim();
        request.PreviousCity = model.PreviousCity?.Trim();
        request.PreviousGrade = model.PreviousGrade;
        request.PreviousAcademicYear = model.PreviousAcademicYear?.Trim();
        request.TransferReason = model.TransferReason?.Trim();
        if (model.ApplicationType == AdmissionApplicationType.ReEnrollment)
            request.ExistingStudentId = model.ExistingStudentId;
        request.WizardStep = wizardStep;

        await db.SaveChangesAsync();
        await SyncGuardiansAsync(request, model.Guardians);
        await ApplyPhotoAsync(request, model.PhotoDataUrl, model.RemovePhoto);

        await auditService.LogAsync(nameof(AdmissionRequest), request.Id.ToString(),
            created ? AuditAction.Create : AuditAction.Update,
            summaryFa: created
                ? $"پیش‌نویس درخواست پذیرش ایجاد شد (کد رهگیری {request.TrackingCode})."
                : $"پیش‌نویس درخواست پذیرش ذخیره شد (مرحلهٔ {wizardStep}).");
        TempData["Success"] = created ? "پیش‌نویس ایجاد شد." : "پیش‌نویس ذخیره شد.";
        if (saveAndExit) return RedirectToAction(nameof(Index));
        return RedirectToAction(nameof(Edit), new { id = request.Id, step = wizardStep });
    }

    // ===== Phase 7.1.2 — ویرایش پیش‌نویس =====

    [HttpGet]
    [HasPermission(Permissions.AdmissionCreate)]
    public async Task<IActionResult> Edit(Guid id, int? step)
    {
        var request = await db.AdmissionRequests.FirstOrDefaultAsync(a => a.Id == id);
        if (request is null) return NotFound();
        if (request.SchoolId != SchoolId) return Forbid();
        if (request.Status != AdmissionStatus.Draft)
        {
            TempData["Error"] = "فقط درخواست‌های پیش‌نویس قابل ویرایش هستند.";
            return RedirectToAction(nameof(Details), new { id });
        }
        var model = await BuildFormModelAsync(request);
        model.StartStep = Math.Clamp(step ?? request.WizardStep, 1, 6);
        model.Guardians = await db.AdmissionGuardians.AsNoTracking()
            .Where(g => g.AdmissionRequestId == id && !g.IsDeleted)
            .OrderBy(g => g.ContactPriority).ThenBy(g => g.FullName)
            .Select(g => new AdmissionGuardianInput
            {
                GuardianId = g.GuardianId,
                FullName = g.FullName,
                Mobile = g.Mobile,
                Relationship = g.Relationship,
                ContactPriority = g.ContactPriority,
                IsEmergency = g.IsEmergency,
                Notes = g.Notes,
            }).ToListAsync();
        return View("Wizard", model);
    }

    [HttpPost]
    [HasPermission(Permissions.AdmissionCreate)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, AdmissionFormViewModel model)
    {
        var request = await db.AdmissionRequests.FirstOrDefaultAsync(a => a.Id == id);
        if (request is null) return NotFound();
        if (request.SchoolId != SchoolId) return Forbid();
        if (request.Status != AdmissionStatus.Draft)
        {
            TempData["Error"] = "فقط درخواست‌های پیش‌نویس قابل ویرایش هستند.";
            return RedirectToAction(nameof(Details), new { id });
        }
        model.Id = id;
        if (!TryParseDate(model.BirthDateJalali, out var birth))
        {
            ModelState.AddModelError(nameof(model.BirthDateJalali), "تاریخ تولد شمسی معتبر نیست. مثال: 1404-05-10");
            return await FormWithErrorAsync(model);
        }
        var guardErrors = await ValidateApplicationAsync(model);
        if (guardErrors.Count > 0)
        {
            foreach (var e in guardErrors) ModelState.AddModelError(string.Empty, e);
            return await FormWithErrorAsync(model);
        }

        Student? linkedStudent = null;
        if (model.ApplicationType == AdmissionApplicationType.ReEnrollment && model.ExistingStudentId is Guid eid)
            linkedStudent = await db.Students.AsNoTracking().FirstOrDefaultAsync(s => s.Id == eid && s.SchoolId == SchoolId && !s.IsDeleted);

        if (model.AcademicYearId is Guid yid) request.AcademicYearId = yid;
        request.ApplicantFirstName = (linkedStudent?.FirstName ?? model.ApplicantFirstName).Trim();
        request.ApplicantLastName = (linkedStudent?.LastName ?? model.ApplicantLastName).Trim();
        request.NationalId = (linkedStudent is not null ? linkedStudent.NationalId : model.NationalId)?.Trim();
        request.BirthDate = linkedStudent is not null ? linkedStudent.BirthDate : birth;
        request.Gender = linkedStudent is not null ? linkedStudent.Gender : model.Gender;
        request.GuardianRelationship = model.GuardianRelationship;
        request.GuardianFullName = model.GuardianFullName.Trim();
        request.GuardianMobile = model.GuardianMobile.Trim();
        request.DesiredGrade = model.DesiredGrade;
        request.Notes = model.Notes?.Trim();
        request.ApplicationType = model.ApplicationType;
        request.PreviousSchoolName = model.PreviousSchoolName?.Trim();
        request.HowHeardAboutSchool = model.HowHeardAboutSchool?.Trim();
        request.InternalNote = model.InternalNote?.Trim();
        request.PreviousProvince = model.PreviousProvince?.Trim();
        request.PreviousCity = model.PreviousCity?.Trim();
        request.PreviousGrade = model.PreviousGrade;
        request.PreviousAcademicYear = model.PreviousAcademicYear?.Trim();
        request.TransferReason = model.TransferReason?.Trim();
        request.ExistingStudentId = linkedStudent?.Id;
        request.WizardStep = 6;

        await SyncGuardiansAsync(request, model.Guardians);
        await ApplyPhotoAsync(request, model.PhotoDataUrl, model.RemovePhoto);
        await db.SaveChangesAsync();

        await auditService.LogAsync(nameof(AdmissionRequest), id.ToString(), AuditAction.Update,
            summaryFa: "اطلاعات درخواست پذیرش (پیش‌نویس) ویرایش شد.");
        TempData["Success"] = "تغییرات پیش‌نویس ذخیره شد.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpGet]
    [HasPermission(Permissions.AdmissionView)]
    public async Task<IActionResult> Details(Guid id)
    {
        var belongs = await db.AdmissionRequests.AsNoTracking()
            .AnyAsync(a => a.Id == id && a.SchoolId == SchoolId);
        if (!belongs) return NotFound();
        var model = await Build360ModelAsync(id);
        if (model is null) return NotFound();
        ViewData["InitialTab"] = Request.Query["tab"].ToString();
        ViewData["AssessmentTab"] = await BuildAssessmentTabAsync(id);
        return View(model);
    }

    /// <summary>مدل تب «مصاحبه و ارزیابی» در پروندهٔ ۳۶۰ متقاضی (Phase 7.1.4.2 §10) — سیاست، مراحل، مصاحبه‌ها، ارزیابی‌ها و مجوزها.</summary>
    private async Task<AssessmentTabViewModel?> BuildAssessmentTabAsync(Guid requestId)
    {
        var sid = SchoolId;
        if (sid is null) return null;
        var req = await db.AdmissionRequests.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == requestId && a.SchoolId == sid && !a.IsDeleted);
        if (req is null) return null;
        var model = new AssessmentTabViewModel();
        var score = await assessmentService.ComputeAssessmentAsync(req);
        model.Score = score; model.HasPolicy = score.HasPolicy;
        if (score.PolicyId is Guid pid)
        {
            var p = await db.AdmissionAssessmentPolicies.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == pid && !x.IsDeleted);
            model.PolicyTitleFa = p?.TitleFa; model.PolicyVersion = p?.Version ?? 0;
        }
        var sessions = await db.AdmissionInterviewSessions.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.AdmissionRequestId == requestId && !s.IsDeleted).OrderByDescending(s => s.ScheduledAtUtc).ToListAsync();
        var stageIds = sessions.Select(s => s.PolicyStageId).Where(x => x.HasValue).Select(x => x!.Value).Distinct().ToList();
        var stageTitles = stageIds.Count == 0 ? new Dictionary<Guid, string>() : await db.AdmissionAssessmentPolicyStages.IgnoreQueryFilters().AsNoTracking()
            .Where(s => stageIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.TitleFa);
        var ivIds = sessions.Select(s => s.InterviewerUserId).Where(i => i.HasValue).Select(i => i!.Value).Distinct().ToList();
        var ivUserList = ivIds.Count == 0 ? [] : await userManager.Users.AsNoTracking()
            .Where(u => ivIds.Contains(u.Id)).Select(u => new { u.Id, u.FirstName, u.LastName }).ToListAsync();
        var ivNames = ivUserList.ToDictionary(u => u.Id, u => (u.FirstName + " " + u.LastName).Trim());
        model.Interviews = sessions.Select(s => new InterviewSessionRow
        {
            Id = s.Id, TypeFa = AdmissionAssessmentRules.ToFa(s.InterviewType), ModeFa = AdmissionAssessmentRules.ToFa(s.Mode),
            ScheduledJalali = s.ScheduledAtUtc is DateTime st ? PersianDateHelper.ToJalaliDateTimeString(st) : null,
            DurationMinutes = s.DurationMinutes, LocationFa = s.LocationFa, OnlineLink = s.OnlineMeetingLink,
            InterviewerName = s.InterviewerUserId is Guid iv && ivNames.TryGetValue(iv, out var nm) ? nm : null,
            StatusFa = s.Status == AdmissionInterviewStatus.NoShow && s.IsJustifiedAbsence ? "غیبت موجه" : AdmissionAssessmentRules.ToFa(s.Status),
            StatusClass = s.Status is AdmissionInterviewStatus.Scheduled or AdmissionInterviewStatus.Confirmed ? "status-active"
                : s.Status == AdmissionInterviewStatus.Held ? "status-info" : s.Status == AdmissionInterviewStatus.NoShow ? "status-danger"
                : s.Status is AdmissionInterviewStatus.NeedsReschedule or AdmissionInterviewStatus.PendingSchedule ? "status-warning" : "status-muted",
            PolicyStageId = s.PolicyStageId, StageTitleFa = s.PolicyStageId is Guid ps && stageTitles.TryGetValue(ps, out var stt) ? stt : null,
        }).ToList();
        var evals = await db.AdmissionInterviewEvaluations.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.AdmissionRequestId == requestId && !e.IsDeleted).OrderByDescending(e => e.FinalizedAtUtc).ToListAsync();
        var evIds = evals.Select(e => e.EvaluatorUserId).Where(i => i.HasValue).Select(i => i!.Value).Distinct().ToList();
        var evUserList = evIds.Count == 0 ? [] : await userManager.Users.AsNoTracking().Where(u => evIds.Contains(u.Id)).Select(u => new { u.Id, u.FirstName, u.LastName }).ToListAsync();
        var evNames = evUserList.ToDictionary(u => u.Id, u => (u.FirstName + " " + u.LastName).Trim());
        model.Evaluations = evals.Select(e => new EvaluationRow
        {
            Id = e.Id, EvaluatorName = e.EvaluatorUserId is Guid ei && evNames.TryGetValue(ei, out var en) ? en : null,
            StatusFa = AdmissionAssessmentRules.ToFa(e.Status), RecommendationFa = AdmissionAssessmentRules.ToFa(e.Recommendation),
            StrengthsFa = e.StrengthsFa, EducationalNeedsFa = e.EducationalNeedsFa, ExpertNotesFa = e.ExpertNotesFa,
            FinalizedJalali = e.FinalizedAtUtc is DateTime fz ? PersianDateHelper.ToJalaliDateTimeString(fz) : null, SessionId = e.SessionId,
        }).ToList();
        var uid = Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var uidg) ? uidg : Guid.Empty;
        var perms = await permissionEvaluator.GetEffectivePermissionsAsync(uid, User.FindFirst("active_role")?.Value ?? "");
        model.CanSchedule = perms.Contains("*") || perms.Contains(Permissions.AdmissionInterviewSchedule);
        model.CanConduct = perms.Contains("*") || perms.Contains(Permissions.AdmissionInterviewConduct);
        model.CanDecide = perms.Contains("*") || perms.Contains(Permissions.AdmissionDecisionMake);
        model.CanExempt = model.CanConduct;
        model.CanSeeExpertNotes = model.CanConduct || model.CanDecide;
        model.CanPolicy = perms.Contains("*") || perms.Contains(Permissions.AdmissionAssessmentPolicyManage);
        // ثبت‌نام آزمون‌های ورودی (Phase 7.1.4.3 §13) — نمایش نمرات فقط برای کاربران دارای مجوز نتایج
        var canSeeExamScores = perms.Contains("*") || perms.Contains(Permissions.AdmissionExamScoreEntry)
            || perms.Contains(Permissions.AdmissionExamResultApprove) || perms.Contains(Permissions.AdmissionExamResultCorrect);
        var myRegs = await db.AdmissionExamRegistrations.IgnoreQueryFilters().AsNoTracking()
            .Include(r => r.Scores).Where(r => r.AdmissionRequestId == requestId && !r.IsDeleted).ToListAsync();
        if (myRegs.Count > 0)
        {
            var examIds = myRegs.Select(r => r.ExamId).Distinct().ToList();
            var exams = await db.AdmissionEntranceExams.IgnoreQueryFilters().AsNoTracking()
                .Include(e => e.Subjects).Where(e => examIds.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e);
            model.Exams = myRegs.Select(r =>
            {
                exams.TryGetValue(r.ExamId, out var ex);
                var row = new ExamRegistrationRow
                {
                    RegistrationId = r.Id, ExamId = r.ExamId,
                    ExamTitleFa = ex?.TitleFa ?? "—",
                    ExamDateJalali = ex?.ExamAtUtc is DateTime eeu ? PersianDateHelper.ToJalaliString(PersianDateHelper.UtcToLocal(eeu)) : null,
                    ExamNumber = r.ExamNumber,
                    AttendanceFa = AdmissionAssessmentRules.ToFa(r.AttendanceStatus),
                    AttendanceClass = r.AttendanceStatus switch { AdmissionExamAttendance.Present => "status-active", AdmissionExamAttendance.NotMarked => "status-muted", _ => "status-danger" },
                };
                if (canSeeExamScores && ex is not null)
                {
                    var subs2 = ex.Subjects.Where(s => !s.IsDeleted).ToList();
                    decimal wS = 0m, weighted2 = 0m;
                    foreach (var sc in r.Scores.Where(s => !s.IsDeleted && s.Score != null))
                    {
                        var subj = subs2.FirstOrDefault(x => x.Id == sc.SubjectId);
                        if (subj is null) continue;
                        var norm = AdmissionAssessmentRules.NormalizePercent(sc.Score!.Value, subj.MaxScore);
                        var effW = subj.Coefficient > 0 ? subj.Coefficient : 1m;
                        weighted2 += norm * effW; wS += effW;
                    }
                    row.TotalPercent = wS > 0 ? Math.Round(weighted2 / wS, 2) : null;
                    row.ResultFa = ex.Status == AdmissionExamStatus.Finalized
                        ? (row.TotalPercent is not null ? "نتیجه نهایی" : "نامکمل") : "در جریان";
                }
                else row.ResultFa = "نمایش نمره نیازمند مجوز است";
                return row;
            }).ToList();
        }
        // ===== Phase 7.1.4.4 — تصمیم پذیرش در تب ارزیابی =====
        var latestDec = await db.AdmissionDecisions.IgnoreQueryFilters().AsNoTracking()
            .Where(d => d.AdmissionRequestId == requestId && !d.IsDeleted).OrderByDescending(d => d.DecidedAtUtc).FirstOrDefaultAsync();
        model.HistoryCount = await db.AdmissionDecisions.IgnoreQueryFilters().AsNoTracking().CountAsync(d => d.AdmissionRequestId == requestId && !d.IsDeleted);
        model.WorkspaceUrl = $"/Admissions/Assessments/Decisions/{requestId}";
        if (latestDec is not null)
        {
            model.DecisionFa = AdmissionAssessmentRules.ToFa(latestDec.DecisionType);
            model.DecisionClass = latestDec.DecisionType switch
            {
                AdmissionDecisionType.Admit => "status-active",
                AdmissionDecisionType.ConditionalAdmit => "status-info",
                AdmissionDecisionType.NeedsReview => "status-warning",
                AdmissionDecisionType.Waitlist => "status-muted",
                AdmissionDecisionType.Reject => "status-danger",
                _ => "status-muted",
            };
            model.DecisionDateFa = PersianDateHelper.ToJalaliDateTimeString(PersianDateHelper.UtcToLocal(latestDec.DecidedAtUtc));
            model.DecisionByFa = latestDec.DecidedByUserId is Guid decUid
                ? (await userManager.Users.AsNoTracking().Where(u => u.Id == decUid).Select(u => (u.FirstName + " " + u.LastName).Trim()).FirstOrDefaultAsync() ?? "—")
                : "—";
            model.DecisionReasonFa = model.CanDecide ? latestDec.ReasonFa : null;
            model.DecisionFamilyNotesFa = latestDec.FamilyNotesFa;
            model.ConditionsSummaryFa = latestDec.ConditionsFa;
            if (latestDec.DecisionType == AdmissionDecisionType.ConditionalAdmit)
                model.ConditionsUnmetCount = await db.AdmissionDecisionConditions.IgnoreQueryFilters().AsNoTracking()
                    .CountAsync(c => c.AdmissionDecisionId == latestDec.Id && c.IsRequired && c.Status != AdmissionConditionStatus.Verified && !c.IsDeleted);
        }
        return model;
    }

    /// <summary>
    /// اجرای گذار گردش کار با اعتبارسنجی قوانین کسب‌وکار،
    /// ثبت Audit، و اعلان به مسئول مربوط (بندهای 04 و 12.04).
    /// </summary>
    // ===== Phase 7.1.2 — جست‌وجوها و فهرست‌های JSON ویزارد =====

    /// <summary>جست‌وجوی دانش‌آموز موجود برای ثبت‌نام مجدد (نام/نام خانوادگی/شماره پرونده/کد ملی/نام پدر).</summary>
    [HttpGet]
    [HasPermission(Permissions.AdmissionCreate)]
    public async Task<IActionResult> FindStudents(string term)
    {
        if (SchoolId is null || string.IsNullOrWhiteSpace(term) || term.Trim().Length < 2)
            return Json(Array.Empty<object>());
        var t = term.Trim();
        var query = db.Students.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.SchoolId == SchoolId && !s.IsDeleted
                && (s.FileNumber.Contains(t) || s.FirstName.Contains(t) || s.LastName.Contains(t)
                    || (s.NationalId != null && s.NationalId == t)
                    || (s.FatherName != null && s.FatherName.Contains(t))));
        var list = await query.OrderBy(s => s.LastName).ThenBy(s => s.FirstName).Take(10).ToListAsync();
        if (list.Count == 0) return Json(Array.Empty<object>());
        var classIds = list.Select(s => s.ClassroomId).Where(x => x != null).Select(x => x!.Value).Distinct().ToList();
        var yearIds = list.Select(s => s.AcademicYearId).Where(x => x != null).Select(x => x!.Value).Distinct().ToList();
        var classes = await db.Classrooms.IgnoreQueryFilters().AsNoTracking().Where(c => classIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id);
        var years = await db.AcademicYears.IgnoreQueryFilters().AsNoTracking().Where(y => yearIds.Contains(y.Id)).ToDictionaryAsync(y => y.Id);
        var role = User.FindFirst("active_role")?.Value;
        var result = new List<object>();
        foreach (var s in list)
        {
            var cls = s.ClassroomId is Guid cid ? classes.GetValueOrDefault(cid) : null;
            var yr = s.AcademicYearId is Guid yid ? years.GetValueOrDefault(yid) : null;
            result.Add(new
            {
                id = s.Id,
                fileNumber = s.FileNumber,
                name = (s.FirstName + " " + s.LastName).Trim(),
                nationalId = MaskNationalId(s.NationalId, role),
                birthDateJalali = s.BirthDate != default ? PersianDateHelper.ToJalaliString(s.BirthDate) : "",
                gender = (int)s.Gender,
                gradeLevel = cls?.GradeLevel,
                className = cls?.Name,
                yearTitle = yr?.Title,
                suggestedGrade = cls is not null && cls.GradeLevel < 12 ? cls.GradeLevel + 1 : (int?)null,
            });
        }
        return Json(result);
    }

    /// <summary>سوابق ثبت‌نام دانش‌آموز موجود (نمایش در ثبت‌نام مجدد).</summary>
    [HttpGet]
    [HasPermission(Permissions.AdmissionCreate)]
    public async Task<IActionResult> StudentHistory(Guid id)
    {
        if (SchoolId is null) return Json(Array.Empty<object>());
        var belongs = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .AnyAsync(s => s.Id == id && s.SchoolId == SchoolId && !s.IsDeleted);
        if (!belongs) return Forbid();
        var enrollments = await db.StudentEnrollments.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.StudentId == id && !e.IsDeleted)
            .OrderByDescending(e => e.EnrollmentDate).Take(6).ToListAsync();
        var yearIds = enrollments.Select(e => e.AcademicYearId).Distinct().ToList();
        var classIds = enrollments.Select(e => e.ClassroomId).Where(x => x != null).Select(x => x!.Value).Distinct().ToList();
        var years = await db.AcademicYears.IgnoreQueryFilters().AsNoTracking().Where(y => yearIds.Contains(y.Id)).ToDictionaryAsync(y => y.Id);
        var classes = await db.Classrooms.IgnoreQueryFilters().AsNoTracking().Where(c => classIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id);
        return Json(enrollments.Select(e => new
        {
            yearTitle = years.TryGetValue(e.AcademicYearId, out var y) ? y.Title : "—",
            gradeLevel = e.GradeLevel,
            className = e.ClassroomId is Guid cid && classes.TryGetValue(cid, out var c) ? c.Name : null,
            statusFa = StudentEnrollment.ToFa(e.Status),
            dateJalali = e.EnrollmentDate != default ? PersianDateHelper.ToJalaliString(e.EnrollmentDate) : "",
        }));
    }

    /// <summary>جست‌وجوی سرپرستان موجود مدرسه (برای اتصال در مرحلهٔ سرپرستان).</summary>
    [HttpGet]
    [HasPermission(Permissions.AdmissionCreate)]
    public async Task<IActionResult> FindGuardians(string term)
    {
        if (SchoolId is null || string.IsNullOrWhiteSpace(term) || term.Trim().Length < 2)
            return Json(Array.Empty<object>());
        var t = term.Trim();
        var list = await db.Guardians.IgnoreQueryFilters().AsNoTracking()
            .Where(g => g.SchoolId == SchoolId && !g.IsDeleted
                && (g.FirstName.Contains(t) || g.LastName.Contains(t) || g.Mobile.Contains(t)
                    || (g.FirstName + " " + g.LastName).Contains(t)))
            .OrderBy(g => g.LastName).ThenBy(g => g.FirstName).Take(10).ToListAsync();
        return Json(list.Select(g => new { id = g.Id, fullName = (g.FirstName + " " + g.LastName).Trim(), mobile = g.Mobile }));
    }

    /// <summary>پایه‌های واقعی مدرسه در یک سال تحصیلی (به‌روزرسانی فهرست پایه‌ها در ویزارد).</summary>
    [HttpGet]
    [HasPermission(Permissions.AdmissionView)]
    public async Task<IActionResult> GradeLevels(Guid yearId)
    {
        if (SchoolId is null) return Json(Array.Empty<int>());
        var grades = await db.Classrooms.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.SchoolId == SchoolId && c.AcademicYearId == yearId && c.IsActive && !c.IsDeleted)
            .Select(c => c.GradeLevel).Distinct().OrderBy(g => g).ToListAsync();
        return Json(grades);
    }

    [HttpPost]
    [HasPermission(Permissions.AdmissionProcess)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Transition(Guid id, AdmissionStatus to, Guid? classroomId, string? rejectionReason)
    {
        var request = await db.AdmissionRequests.FirstOrDefaultAsync(a => a.Id == id);
        if (request is null) return NotFound();

        if (to == AdmissionStatus.Rejected)
            request.RejectionReason = rejectionReason?.Trim();

        var errors = AdmissionWorkflow.ValidateTransition(request, to, classroomId);
        if (errors.Count > 0)
        {
            TempData["Error"] = string.Join(" | ", errors);
            return RedirectToAction(nameof(Details), new { id });
        }

        var actorId = Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var uid) ? uid : (Guid?)null;

        // Phase 7.1.3 — ثبت‌نام نهایی به سرویس مرکزی تراکنشی واگذار می‌شود (Idempotent و ایمن در برابر هم‌زمانی)
        if (to == AdmissionStatus.Enrolled)
        {
            var result = await enrollmentService.EnrollAsync(id, classroomId, actorId ?? Guid.Empty);
            TempData[result.Success ? "Success" : "Error"] = result.MessageFa;
            return result.Success
                ? RedirectToAction(nameof(EnrollmentResult), new { id })
                : RedirectToAction(nameof(Details), new { id });
        }

        var from = request.Status;
        request.Status = to;
        request.StatusChangedAt = DateTime.UtcNow;
        request.StatusChangedBy = actorId;
        // Phase 7.1.2 — انتصاب خودکار مسئول بررسی هنگام ارسال (در صورت عدم تعیین)
        if (to == AdmissionStatus.Submitted && request.ReviewerId is null)
            request.ReviewerId = actorId;

        await db.SaveChangesAsync();

        await auditService.LogStatusChangeAsync(nameof(AdmissionRequest), id.ToString(),
            AdmissionWorkflow.ToFa(from), AdmissionWorkflow.ToFa(to),
            summaryFa: $"وضعیت درخواست پذیرش از «{AdmissionWorkflow.ToFa(from)}» به «{AdmissionWorkflow.ToFa(to)}» تغییر کرد.");

        // اعلان به مدیر مدرسه برای اقدامات بعدی (جلوگیری از تکرار با DedupeKey)
        var admins = await db.UserSchoolRoles
            .Where(r => r.SchoolId == request.SchoolId && r.IsActive && (r.Role == AppRoles.SchoolAdmin || r.Role == AppRoles.DeputyEducation))
            .Select(r => r.UserId).Distinct().ToListAsync();
        foreach (var adminId in admins)
        {
            await messageService.SendAsync(request.SchoolId, adminId,
                to == AdmissionStatus.Enrolled ? "ثبت‌نام نهایی انجام شد" : $"درخواست پذیرش: {AdmissionWorkflow.ToFa(to)}",
                $"درخواست پذیرش «{request.ApplicantFirstName} {request.ApplicantLastName}» به وضعیت «{AdmissionWorkflow.ToFa(to)}» رسید.",
                MessageType.Task, $"/Admissions/Details/{id}",
                $"admission-{id}-{to}");
        }

        TempData["Success"] = $"وضعیت به «{AdmissionWorkflow.ToFa(to)}» تغییر کرد.";
        return RedirectToAction(nameof(Details), new { id });
    }

    // ===== Phase 7.1.2 — پایه‌های واقعی، اطلاعات پروندهٔ موجود و پوشش کد ملی =====

    /// <summary>پایه‌های واقعی مدرسه در یک سال تحصیلی — از کلاس‌های فعال؛ در نبود کلاس، همهٔ پایه‌ها با راهنما.</summary>
    private async Task<List<int>> GetAvailableGradesAsync(Guid schoolId, Guid? yearId)
    {
        if (yearId is Guid yid)
        {
            var grades = await db.Classrooms.IgnoreQueryFilters().AsNoTracking()
                .Where(c => c.SchoolId == schoolId && c.AcademicYearId == yid && c.IsActive && !c.IsDeleted)
                .Select(c => c.GradeLevel).Distinct().OrderBy(g => g).ToListAsync();
            if (grades.Count > 0) return grades;
        }
        return Enumerable.Range(1, 12).ToList();
    }

    /// <summary>اطلاعات پروندهٔ دانش‌آموز موجود + سوابق ثبت‌نام + پایهٔ پیشنهادی (ثبت‌نام مجدد) — Phase 7.1.2 §1.</summary>
    private async Task FillExistingStudentInfoAsync(AdmissionFormViewModel model)
    {
        if (model.ExistingStudentId is not Guid sid) return;
        var student = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == sid && s.SchoolId == SchoolId && !s.IsDeleted);
        if (student is null) { model.ExistingStudentId = null; return; }
        var classroom = student.ClassroomId is Guid crId
            ? await db.Classrooms.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(c => c.Id == crId)
            : null;
        var year = student.AcademicYearId is Guid ayId
            ? await db.AcademicYears.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(y => y.Id == ayId)
            : null;
        var role = User.FindFirst("active_role")?.Value;
        model.ExistingStudentFileNumber = student.FileNumber;
        model.ExistingStudentName = (student.FirstName + " " + student.LastName).Trim();
        model.ExistingStudentClassName = classroom?.Name;
        model.ExistingStudentYearTitle = year?.Title;
        model.ExistingStudentNationalIdMasked = MaskNationalId(student.NationalId, role);
        model.ExistingStudentBirthDateJalali = student.BirthDate != default ? PersianDateHelper.ToJalaliString(student.BirthDate) : string.Empty;
        model.ExistingStudentGrade = classroom?.GradeLevel;
        model.SuggestedGrade = classroom?.GradeLevel is int g && g < 12 ? g + 1 : null;
        var enrollments = await db.StudentEnrollments.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.StudentId == sid && !e.IsDeleted)
            .OrderByDescending(e => e.EnrollmentDate).Take(6).ToListAsync();
        var yearIds = enrollments.Select(e => e.AcademicYearId).Distinct().ToList();
        var classIds = enrollments.Select(e => e.ClassroomId).Where(x => x != null).Select(x => x!.Value).Distinct().ToList();
        var eYears = await db.AcademicYears.IgnoreQueryFilters().AsNoTracking()
            .Where(y => yearIds.Contains(y.Id)).ToDictionaryAsync(y => y.Id);
        var eClasses = await db.Classrooms.IgnoreQueryFilters().AsNoTracking()
            .Where(c => classIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id);
        model.EnrollmentHistory = enrollments.Select(e => new EnrollmentHistoryItem
        {
            YearTitle = eYears.TryGetValue(e.AcademicYearId, out var y) ? y.Title : "—",
            ClassName = e.ClassroomId is Guid cid && eClasses.TryGetValue(cid, out var c) ? c.Name : null,
            GradeLevel = e.GradeLevel,
            StatusFa = StudentEnrollment.ToFa(e.Status),
            DateJalali = e.EnrollmentDate != default ? PersianDateHelper.ToJalaliString(e.EnrollmentDate) : "",
        }).ToList();
    }

    /// <summary>پوشش جزئی کد ملی برای کاربران غیرمدیر (اصول حداقلِ اطلاعات) — Phase 7.1.2.</summary>
    private static string? MaskNationalId(string? nationalId, string? role)
    {
        if (string.IsNullOrWhiteSpace(nationalId)) return null;
        if (role is AppRoles.SchoolAdmin or AppRoles.Principal) return nationalId;
        return nationalId.Length >= 4 ? nationalId[..2] + "••••••" + nationalId[^2..] : "••••••••••";
    }

    // ===== Phase 7.1.2 — بررسی مدارک، یادداشت کارشناس و انتصاب مسئول =====

    /// <summary>بررسی مدرک: تأیید / رد با دلیل / نیازمند اصلاح / معافیت با دلیل.</summary>
    [HttpPost]
    [HasPermission(Permissions.AdmissionProcess)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReviewDocument(Guid id, Guid documentId, string result, string? reason)
    {
        var request = await db.AdmissionRequests.FirstOrDefaultAsync(a => a.Id == id);
        if (request is null) return NotFound();
        if (request.SchoolId != SchoolId) return Forbid();
        var doc = await db.Documents.IgnoreQueryFilters()
            .FirstOrDefaultAsync(d => d.Id == documentId && d.OwnerType == DocumentOwnerType.AdmissionRequest
                && d.OwnerId == id && d.SchoolId == SchoolId && !d.IsDeleted);
        if (doc is null) return NotFound();

        var trimmedReason = reason?.Trim();
        switch (result)
        {
            case "approve":
                doc.ValidationStatus = DocumentValidationStatus.Approved;
                doc.RejectedReason = null;
                break;
            case "reject":
            case "needsCorrection":
            case "exempt":
                if (string.IsNullOrWhiteSpace(trimmedReason))
                {
                    TempData["Error"] = result == "reject" ? "برای رد مدرک، وارد کردن دلیل الزامی است."
                        : result == "exempt" ? "برای معافیت از ارائه، وارد کردن دلیل الزامی است."
                        : "برای «نیازمند اصلاح»، وارد کردن توضیح الزامی است.";
                    return RedirectToAction(nameof(Details), new { id, tab = "documents" });
                }
                doc.ValidationStatus = result == "reject" ? DocumentValidationStatus.Rejected
                    : result == "exempt" ? DocumentValidationStatus.Exempt
                    : DocumentValidationStatus.NeedsCorrection;
                doc.RejectedReason = trimmedReason;
                break;
            default:
                TempData["Error"] = "نتیجهٔ بررسی نامشخص است.";
                return RedirectToAction(nameof(Details), new { id, tab = "documents" });
        }
        doc.ValidatedByUserId = UserId();
        doc.ValidatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        await auditService.LogAsync(nameof(AdmissionRequest), id.ToString(), AuditAction.Update,
            summaryFa: $"مدرک «{doc.Title}» {DocumentReviewFa(doc.ValidationStatus)}"
                + (!string.IsNullOrWhiteSpace(trimmedReason) ? $" (دلیل: {trimmedReason})" : string.Empty));
        TempData["Success"] = "نتیجهٔ بررسی مدرک ثبت شد.";
        return RedirectToAction(nameof(Details), new { id, tab = "documents" });
    }

    private static string DocumentReviewFa(DocumentValidationStatus s) => s switch
    {
        DocumentValidationStatus.Approved => "تأیید شد",
        DocumentValidationStatus.Rejected => "رد شد و اعلام نقص گردید",
        DocumentValidationStatus.NeedsCorrection => "نیازمند اصلاح شد",
        DocumentValidationStatus.Exempt => "معاف از ارائه شد",
        _ => "بررسی شد",
    };

    /// <summary>ثبت یادداشت کارشناس پذیرش (یادداشت داخلی هرگز به خانواده نمایش داده نمی‌شود).</summary>
    [HttpPost]
    [HasPermission(Permissions.AdmissionProcess)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveNote(Guid id, string text, AdmissionNoteType noteType, AdmissionNotePriority priority, AdmissionFollowUpStatus followUpStatus, string? nextFollowUpJalali)
    {
        var request = await db.AdmissionRequests.FirstOrDefaultAsync(a => a.Id == id);
        if (request is null) return NotFound();
        if (request.SchoolId != SchoolId) return Forbid();
        if (string.IsNullOrWhiteSpace(text))
        {
            TempData["Error"] = "متن یادداشت نمی‌تواند خالی باشد.";
            return RedirectToAction(nameof(Details), new { id, tab = "notes" });
        }
        DateTime? followUp = null;
        if (!string.IsNullOrWhiteSpace(nextFollowUpJalali) && PersianDateHelper.TryParseJalali(nextFollowUpJalali, out var fu))
            followUp = PersianDateHelper.JalaliToUtc(fu);
        var note = new AdmissionNote
        {
            SchoolId = request.SchoolId,
            AdmissionRequestId = request.Id,
            Text = text.Trim(),
            NoteType = noteType,
            Priority = priority,
            FollowUpStatus = followUpStatus,
            NextFollowUpDate = followUp,
            CreatedByUserId = UserId(),
        };
        db.AdmissionNotes.Add(note);
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(AdmissionRequest), id.ToString(), AuditAction.Create,
            summaryFa: $"یادداشت «{AdmissionNoteRules.ToFa(note.NoteType)}» ثبت شد.");
        TempData["Success"] = "یادداشت ثبت شد.";
        return RedirectToAction(nameof(Details), new { id, tab = "notes" });
    }

    /// <summary>انتصاب/تغییر مسئول بررسی درخواست.</summary>
    [HttpPost]
    [HasPermission(Permissions.AdmissionProcess)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AssignReviewer(Guid id)
    {
        var request = await db.AdmissionRequests.FirstOrDefaultAsync(a => a.Id == id);
        if (request is null) return NotFound();
        if (request.SchoolId != SchoolId) return Forbid();
        request.ReviewerId = UserId();
        await db.SaveChangesAsync();
        await auditService.LogStatusChangeAsync(nameof(AdmissionRequest), id.ToString(),
            "—", "مسئول بررسی درخواست",
            summaryFa: "مسئول بررسی درخواست تعیین/تغییر شد.");
        TempData["Success"] = "مسئول بررسی درخواست تعیین شد.";
        return RedirectToAction(nameof(Details), new { id });
    }

    // ===== Phase 7.1 §3: کمکی‌های نمایشی شبکه پذیرش =====
    // ===== Phase 7.1.3 — مدیریت ظرفیت، تخصیص کلاس و ثبت‌نام نهایی =====

    /// <summary>صفحهٔ مدیریت ظرفیت — دادهٔ واقعی، بدون فرض ظرفیت نامحدود (Phase 7.1.3 §2/§10).</summary>
    [HttpGet]
    [HasPermission(Permissions.AdmissionView)]
    public async Task<IActionResult> Capacity(Guid? yearId, int? grade, Guid? classroomId)
    {
        var sid = SchoolId;
        if (sid is null) return View(new CapacityPageViewModel());
        var displayYearId = yearId ?? await SchoolYar.Web.Services.AcademicYearContext.ResolveDisplayYearAsync(Request.Cookies, sid.Value, db);
        var years = await db.AcademicYears.Where(y => y.SchoolId == sid).OrderByDescending(y => y.StartJalaliYear)
            .Select(y => new { y.Id, y.Title, y.IsCurrent }).ToListAsync();
        var model = new CapacityPageViewModel
        {
            SelectedYearId = displayYearId,
            SelectedGrade = grade,
            SelectedClassroomId = classroomId,
            YearOptions = years.Select(y => new SelectListItem(y.Title, y.Id.ToString(), y.Id == displayYearId)).ToList(),
        };
        if (displayYearId is not Guid yid) return View(model);

        var infos = await capacityService.GetYearCapacityAsync(sid.Value, yid, grade, classroomId);
        var gradeNames = new[] { "اول", "دوم", "سوم", "چهارم", "پنجم", "ششم", "هفتم", "هشتم", "نهم", "دهم", "یازدهم", "دوازدهم" };
        model.Rows = infos.Select(i => new CapacityRow
        {
            ClassroomId = i.ClassroomId, ClassroomName = i.ClassroomName, GradeLevel = i.GradeLevel,
            GradeFa = i.GradeLevel is >= 1 and <= 12 ? "پایه " + gradeNames[i.GradeLevel - 1] : "پایه " + i.GradeLevel,
            Capacity = i.Capacity, Enrolled = i.EnrolledCount, Reserved = i.ActiveReservations, Remaining = i.Remaining,
            Occupancy = i.OccupancyPercent, StatusFa = ClassroomCapacityRules.StatusFa(i.Status),
            StatusClass = ClassroomCapacityRules.StatusBadge(i.Status), IsActive = i.IsActive, TeacherName = i.TeacherName,
            HasCapacity = i.Status is ClassroomCapacityStatus.Available or ClassroomCapacityStatus.NearFull,
        }).ToList();
        // TASK 02: ComboBox کلاس — گزینه‌های همهٔ کلاس‌های سال انتخابی (وابسته به سال؛ پایه با JS در ویو)
        model.ClassroomFilterOptions = await db.Classrooms.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.SchoolId == sid && c.AcademicYearId == yid && !c.IsDeleted)
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name)
            .Select(c => new ClassroomFilterOption(c.Id, c.Name, c.GradeLevel))
            .ToListAsync();
        model.Grades = model.ClassroomFilterOptions.Select(c => c.GradeLevel).Distinct().OrderBy(g => g).ToList();
        model.TotalCapacity = model.Rows.Where(r => r.Capacity > 0).Sum(r => r.Capacity);
        model.TotalEnrolled = model.Rows.Sum(r => r.Enrolled);
        model.TotalReserved = model.Rows.Sum(r => r.Reserved);
        model.TotalRemaining = model.Rows.Where(r => r.Capacity > 0).Sum(r => Math.Max(0, r.Remaining));
        // ===== گزارش‌های تفکیک‌شده (Phase 7.1.3.2 §3) — هر گزارش: تعداد + فیلتر + جدول =====
        // ۱) لیست انتظار (با مدت انتظار)
        var waitList = await db.AdmissionWaitlistEntries.IgnoreQueryFilters().AsNoTracking()
            .Where(w => w.SchoolId == sid && w.AcademicYearId == yid && w.Status == WaitlistEntryStatus.Waiting && !w.IsDeleted
                && (grade == null || w.GradeLevel == grade))
            .OrderBy(w => w.Priority).ThenBy(w => w.EntryDateUtc).Take(50).ToListAsync();
        var waitAppIds = waitList.Select(w => w.AdmissionRequestId).Distinct().ToList();
        var waitNames = waitAppIds.Count > 0
            ? await db.AdmissionRequests.IgnoreQueryFilters().AsNoTracking().Where(a => waitAppIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.ApplicantFirstName + " " + a.ApplicantLastName)
            : new Dictionary<Guid, string>();
        model.Waitlist = waitList.Select((w, i) => new WaitlistRow
        {
            Id = w.Id, AdmissionRequestId = w.AdmissionRequestId,
            ApplicantName = waitNames.GetValueOrDefault(w.AdmissionRequestId, "—"),
            GradeLevel = w.GradeLevel, Priority = w.Priority, Position = i + 1,
            EntryDateJalali = PersianDateHelper.ToJalaliString(w.EntryDateUtc),
            WaitingFa = WaitFa(DateTime.UtcNow - w.EntryDateUtc),
            StatusFa = AdmissionWaitlistEntry.ToFa(w.Status), Reason = w.ReasonFa,
        }).ToList();
        model.WaitlistCount = model.Waitlist.Count;

        // ۲) رزروها — تفکیک فعال/منقضی/لغوشده/تبدیل‌شده (فیلتر سال/پایه/کلاس)
        var resList = await db.CapacityReservations.IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.SchoolId == sid && !r.IsDeleted).OrderByDescending(r => r.ReservedAtUtc).Take(120).ToListAsync();
        var resClassIds = resList.Select(r => r.ClassroomId).Distinct().ToList();
        var resClasses = new Dictionary<Guid, (string Name, int GradeLevel, Guid YearId)>();
        if (resClassIds.Count > 0)
        {
            var cls = await db.Classrooms.IgnoreQueryFilters().AsNoTracking().Where(c => resClassIds.Contains(c.Id))
                .Select(c => new { c.Id, c.Name, c.GradeLevel, c.AcademicYearId }).ToListAsync();
            foreach (var c in cls) resClasses[c.Id] = (c.Name, c.GradeLevel, c.AcademicYearId);
        }
        var resAppIds = resList.Select(r => r.AdmissionRequestId).Distinct().ToList();
        var resApps = resAppIds.Count > 0
            ? await db.AdmissionRequests.IgnoreQueryFilters().AsNoTracking().Where(a => resAppIds.Contains(a.Id)).ToDictionaryAsync(a => a.Id, a => a.ApplicantFirstName + " " + a.ApplicantLastName)
            : new Dictionary<Guid, string>();
        foreach (var r in resList)
        {
            if (!resClasses.TryGetValue(r.ClassroomId, out var ci)) continue;
            if (ci.YearId != yid) continue;
            if (grade is int g && ci.GradeLevel != g) continue;
            if (classroomId is Guid cid && r.ClassroomId != cid) continue;
            var row = new ReservationRow
            {
                Id = r.Id, ApplicantName = resApps.GetValueOrDefault(r.AdmissionRequestId, "—"),
                ClassroomName = ci.Name, StatusFa = CapacityReservation.ToFa(r.Status),
                ReservedJalali = PersianDateHelper.ToJalaliDateTimeString(r.ReservedAtUtc),
                ExpiresJalali = r.ExpiresAtUtc is DateTime e ? PersianDateHelper.ToJalaliDateTimeString(e) : null,
                IsEffectivelyActive = r.IsEffectivelyActive,
            };
            if (r.Status == CapacityReservationStatus.Cancelled) model.CancelledReservations.Add(row);
            else if (r.Status == CapacityReservationStatus.Converted) model.ConvertedReservations.Add(row);
            else if (r.Status == CapacityReservationStatus.Expired || (r.Status == CapacityReservationStatus.Active && !r.IsEffectivelyActive)) model.ExpiredReservations.Add(row);
            else model.ActiveReservations.Add(row);
        }

        // ۳) پذیرفته‌شدگان بدون کلاس
        model.AcceptedWithoutClass = await db.AdmissionRequests.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.SchoolId == sid && a.AcademicYearId == yid && a.AssignedClassroomId == null
                && (a.Status == AdmissionStatus.Approved || a.Status == AdmissionStatus.ReadyForEnrollment) && !a.IsDeleted
                && (grade == null || a.DesiredGrade == grade))
            .Select(a => new AcceptedWithoutClassRow { AdmissionRequestId = a.Id, ApplicantName = a.ApplicantFirstName + " " + a.ApplicantLastName, DesiredGrade = a.DesiredGrade, StatusFa = AdmissionWorkflow.ToFa(a.Status) })
            .ToListAsync();

        // ۴) ثبت‌نام‌های ناقص — تعریف روشن: درخواست «آمادهٔ ثبت‌نام» که هنوز ثبت‌نام نهایی نشده است.
        //    متقاضی پذیرفته‌شدهٔ در جریان بررسی (Approved و پایین‌تر) بدون این مرحله، «ناقص» محسوب نمی‌شود.
        model.IncompleteEnrollments = await db.AdmissionRequests.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.SchoolId == sid && a.AcademicYearId == yid && a.Status == AdmissionStatus.ReadyForEnrollment && !a.IsDeleted
                && (grade == null || a.DesiredGrade == grade))
            .Select(a => new IncompleteEnrollmentRow
            {
                AdmissionRequestId = a.Id,
                ApplicantName = a.ApplicantFirstName + " " + a.ApplicantLastName,
                DesiredGrade = a.DesiredGrade,
                GradeFa = GradeFa(a.DesiredGrade),
                ClassroomName = a.AssignedClassroom!.Name,
                StatusFa = AdmissionWorkflow.ToFa(a.Status),
            })
            .ToListAsync();

        // ۵) ثبت‌نام‌های قطعی
        model.EnrolledStudents = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.SchoolId == sid && s.AcademicYearId == yid && s.ClassroomId != null && !s.IsDeleted
                && (grade == null || s.Classroom!.GradeLevel == grade)
                && (classroomId == null || s.ClassroomId == classroomId))
            .Select(s => new EnrolledStudentRow { StudentId = s.Id, FileNumber = s.FileNumber, FullName = s.FirstName + " " + s.LastName, ClassroomName = s.Classroom!.Name, GradeLevel = s.Classroom!.GradeLevel })
            .OrderBy(s => s.ClassroomName).ToListAsync();

        // هم‌راستایی کارت‌های مدیریتی با گزارش‌های مرتبط + تفکیک شفاف شاخص‌ها (TASK 02)
        // TotalEnrolled = جمع «دانش‌آموزان کلاس» جدول (تخصیص‌یافته‌ها)؛ RegisteredCount = ثبت‌نام قطعی گزارش؛ Inconsistency = تفاضل.
        model.TotalReserved = model.ActiveReservations.Count;
        model.RegisteredCount = model.EnrolledStudents.Count;
        model.InconsistencyCount = Math.Max(0, model.TotalEnrolled - model.RegisteredCount);
        var perms = await PermsForUiAsync();
        model.CanManage = perms.Contains("*") || perms.Contains(Permissions.AdmissionProcess) || perms.Contains(Permissions.ClassroomManage);
        return View(model);
    }

    /// <summary>تخصیص کلاس به درخواست بر اساس مدرسه/سال/پایه/فعال بودن/ظرفیت — Phase 7.1.3 §3.</summary>
    [HttpPost]
    [HasPermission(Permissions.AdmissionProcess)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AssignClass(Guid id, Guid classroomId)
    {
        var request = await db.AdmissionRequests.FirstOrDefaultAsync(a => a.Id == id);
        if (request is null) return NotFound();
        if (request.SchoolId != SchoolId) return Forbid();
        if (request.Status == AdmissionStatus.Enrolled)
        {
            TempData["Error"] = "درخواست قبلاً ثبت‌نام نهایی شده است؛ کلاس قابل تغییر نیست.";
            return RedirectToAction(nameof(Details), new { id });
        }
        var classroom = await db.Classrooms.IgnoreQueryFilters().FirstOrDefaultAsync(c =>
            c.Id == classroomId && c.SchoolId == request.SchoolId && c.AcademicYearId == request.AcademicYearId
            && c.GradeLevel == request.DesiredGrade && c.IsActive && !c.IsDeleted);
        if (classroom is null)
        {
            TempData["Error"] = "کلاس انتخاب‌شده برای پایه و سال این درخواست معتبر یا فعال نیست.";
            return RedirectToAction(nameof(Details), new { id });
        }
        if (!await capacityService.HasCapacityAsync(classroomId, excludeAdmissionRequestId: request.Id))
        {
            TempData["Error"] = "ظرفیت کلاس انتخاب‌شده کافی نیست. می‌توانید متقاضی را به لیست انتظار منتقل کنید.";
            return RedirectToAction(nameof(Details), new { id });
        }
        request.AssignedClassroomId = classroomId;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(AdmissionRequest), id.ToString(), AuditAction.Update,
            summaryFa: $"کلاس «{classroom.Name}» به درخواست پذیرش تخصیص داده شد.");
        TempData["Success"] = $"کلاس «{classroom.Name}» تخصیص داده شد.";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>ثبت‌نام نهایی — فراخوانی سرویس مرکزی تراکنشی؛ در موفقیت redirect به رسید — Phase 7.1.3 §7.</summary>
    [HttpPost]
    [HasPermission(Permissions.AdmissionProcess)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> FinalEnroll(Guid id, Guid? classroomId)
    {
        var request = await db.AdmissionRequests.FirstOrDefaultAsync(a => a.Id == id);
        if (request is null) return NotFound();
        if (request.SchoolId != SchoolId) return Forbid();
        var actorId = Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var uid) ? uid : Guid.Empty;
        var targetClass = classroomId ?? request.AssignedClassroomId;
        var result = await enrollmentService.EnrollAsync(id, targetClass, actorId);
        TempData[result.Success ? "Success" : "Error"] = result.MessageFa;
        return result.Success
            ? RedirectToAction(nameof(EnrollmentResult), new { id })
            : RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>صفحهٔ نتیجهٔ ثبت‌نام نهایی — تأیید حرفه‌ای همراه رسید — Phase 7.1.3 §9.</summary>
    [HttpGet]
    [HasPermission(Permissions.AdmissionView)]
    public async Task<IActionResult> EnrollmentResult(Guid id)
    {
        var request = await db.AdmissionRequests.Include(a => a.AcademicYear).Include(a => a.AssignedClassroom)
            .AsNoTracking().FirstOrDefaultAsync(a => a.Id == id);
        if (request is null) return NotFound();
        if (request.SchoolId != SchoolId) return Forbid();
        var studentId = request.StudentId ?? request.ExistingStudentId;
        if (studentId is null || request.Status != AdmissionStatus.Enrolled)
            return RedirectToAction(nameof(Details), new { id });
        var student = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == studentId && !s.IsDeleted);
        if (student is null) return NotFound();
        var approvedDocs = await db.Documents.IgnoreQueryFilters().AsNoTracking()
            .CountAsync(d => d.OwnerType == DocumentOwnerType.Student && d.OwnerId == student.Id
                && d.ValidationStatus == DocumentValidationStatus.Approved && !d.IsDeleted);
        var clsGrade = student.ClassroomId is Guid scid
            ? await db.Classrooms.IgnoreQueryFilters().AsNoTracking().Where(c => c.Id == scid).Select(c => c.GradeLevel).FirstOrDefaultAsync()
            : (int?)null;
        var school = await db.Schools.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.SchoolId == request.SchoolId && !s.IsDeleted);
        var registrar = request.StatusChangedBy is Guid rb
            ? await userManager.Users.AsNoTracking().Where(u => u.Id == rb).Select(u => u.FullName).FirstOrDefaultAsync()
            : null;
        var model = new EnrollmentResultViewModel
        {
            Request = request,
            Student = student,
            StudentFileNumber = student.FileNumber,
            EnrollmentNumber = $"ENR-{request.AcademicYear?.StartJalaliYear}-{student.FileNumber}",
            PhotoUrl = string.IsNullOrEmpty(student.PhotoPath)
                ? null
                : Url.Action("Photo", "Files", new { ownerType = DocumentOwnerType.Student, ownerId = student.Id, thumb = false }),
            ClassroomName = request.AssignedClassroom?.Name ?? "—",
            YearTitle = request.AcademicYear?.Title ?? "—",
            GradeFa = GradeFa(clsGrade ?? request.DesiredGrade),
            EnrollmentDateJalali = PersianDateHelper.ToJalaliDateTimeString(student.EnrollmentDate ?? PersianDateHelper.TodayInTimeZone()),
            DocumentStatusFa = approvedDocs > 0 ? $"{approvedDocs} مدرک تأییدشده به پرونده متصل شد" : "مدرکی به پرونده متصل نشده است",
            SchoolName = school?.DisplayName ?? school?.Name ?? "—",
            RegistrarName = registrar ?? "—",
            TrackingCode = string.IsNullOrWhiteSpace(request.TrackingCode) ? "—" : request.TrackingCode,
        };
        return View(model);
    }

    // ===== Phase 7.1.3 — رزرو ظرفیت و لیست انتظار =====

    /// <summary>رزرو ظرفیت کلاس برای درخواست (اختیاری) — رزرو منقضی ظرفیت را اشغال نمی‌کند؛ رزرو تکراری مجاز نیست. کنترل ظرفیت سمت سرور.</summary>
    [HttpPost]
    [HasPermission(Permissions.AdmissionProcess)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReserveCapacity(Guid id, Guid classroomId, int? validityDays, string? reason)
    {
        var request = await db.AdmissionRequests.FirstOrDefaultAsync(a => a.Id == id);
        if (request is null) return NotFound();
        if (request.SchoolId != SchoolId) return Forbid();
        var hasActive = await db.CapacityReservations.IgnoreQueryFilters().AnyAsync(r =>
            r.AdmissionRequestId == id && r.Status == CapacityReservationStatus.Active
            && (r.ExpiresAtUtc == null || r.ExpiresAtUtc > DateTime.UtcNow) && !r.IsDeleted);
        if (hasActive)
        {
            TempData["Error"] = "این درخواست رزرو فعالی دارد؛ ایجاد رزرو تکراری مجاز نیست.";
            return RedirectToAction(nameof(Details), new { id });
        }
        var classroom = await db.Classrooms.IgnoreQueryFilters().FirstOrDefaultAsync(c =>
            c.Id == classroomId && c.SchoolId == request.SchoolId && c.AcademicYearId == request.AcademicYearId && c.IsActive && !c.IsDeleted);
        if (classroom is null)
        {
            TempData["Error"] = "کلاس انتخاب‌شده برای سال/پایهٔ این درخواست معتبر یا فعال نیست.";
            return RedirectToAction(nameof(Details), new { id });
        }
        // کنترل ظرفیت سمت سرور — رزرو بیش از ظرفیت مجاز نیست
        if (!await capacityService.HasCapacityAsync(classroomId))
        {
            TempData["Error"] = "ظرفیت این کلاس تکمیل شده است؛ رزرو جدید مجاز نیست.";
            return RedirectToAction(nameof(Details), new { id });
        }
        var actorId = Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var uid) ? uid : (Guid?)null;
        db.CapacityReservations.Add(new CapacityReservation
        {
            SchoolId = request.SchoolId,
            AdmissionRequestId = request.Id,
            ClassroomId = classroomId,
            ReservedAtUtc = DateTime.UtcNow,
            ExpiresAtUtc = validityDays is int d && d > 0 ? DateTime.UtcNow.AddDays(d) : null,
            CreatedByUserId = actorId,
            Status = CapacityReservationStatus.Active,
            ReasonFa = reason?.Trim(),
        });
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(AdmissionRequest), id.ToString(), AuditAction.Create,
            summaryFa: $"ظرفیت کلاس «{classroom.Name}» رزرو شد{(string.IsNullOrWhiteSpace(reason) ? "" : $" (توضیح: {reason.Trim()})")}");
        TempData["Success"] = "ظرفیت رزرو شد.";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>لغو رزرو همراه با دلیل (با مجوز مناسب) — ظرفیت آزاد می‌شود.</summary>
    [HttpPost]
    [HasPermission(Permissions.AdmissionProcess)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelReservation(Guid id, Guid reservationId, string? reason)
    {
        var reservation = await db.CapacityReservations.IgnoreQueryFilters().FirstOrDefaultAsync(r =>
            r.Id == reservationId && r.AdmissionRequestId == id && !r.IsDeleted);
        if (reservation is null) return NotFound();
        if (reservation.Status != CapacityReservationStatus.Active)
        {
            TempData["Error"] = "فقط رزرو فعال قابل لغو است.";
            return RedirectToAction(nameof(Details), new { id });
        }
        reservation.Status = CapacityReservationStatus.Cancelled;
        reservation.ReasonFa = reason?.Trim();
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(AdmissionRequest), id.ToString(), AuditAction.Update,
            summaryFa: $"رزرو ظرفیت لغو و آزاد شد{(string.IsNullOrWhiteSpace(reason) ? "" : $" (دلیل: {reason.Trim()})")}");
        TempData["Success"] = "رزرو لغو شد.";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>انتقال متقاضی به لیست انتظار (هنگام تکمیل ظرفیت) — تاریخ ورود، اولویت و دلیل ثبت می‌شود.</summary>
    [HttpPost]
    [HasPermission(Permissions.AdmissionProcess)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddToWaitlist(Guid id, int priority, string? reason)
    {
        var request = await db.AdmissionRequests.FirstOrDefaultAsync(a => a.Id == id);
        if (request is null) return NotFound();
        if (request.SchoolId != SchoolId) return Forbid();
        var exists = await db.AdmissionWaitlistEntries.IgnoreQueryFilters().AnyAsync(w =>
            w.AdmissionRequestId == id && w.Status != WaitlistEntryStatus.Removed && !w.IsDeleted);
        if (exists)
        {
            TempData["Error"] = "این متقاضی پیش‌تر در لیست انتظار قرار دارد.";
            return RedirectToAction(nameof(Details), new { id });
        }
        db.AdmissionWaitlistEntries.Add(new AdmissionWaitlistEntry
        {
            SchoolId = request.SchoolId,
            AdmissionRequestId = request.Id,
            AcademicYearId = request.AcademicYearId,
            GradeLevel = request.DesiredGrade,
            EntryDateUtc = DateTime.UtcNow,
            Priority = priority,
            ReasonFa = reason?.Trim(),
            Status = WaitlistEntryStatus.Waiting,
        });
        if (request.Status is AdmissionStatus.UnderReview or AdmissionStatus.AssessmentPending or AdmissionStatus.ReadyForEnrollment)
            request.Status = AdmissionStatus.Waitlisted;
        request.StatusChangedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(AdmissionRequest), id.ToString(), AuditAction.Create,
            summaryFa: $"متقاضی به لیست انتظار منتقل شد (اولویت {priority}).");
        TempData["Success"] = "متقاضی به لیست انتظار اضافه شد.";
        return RedirectToAction(nameof(Details), new { id });
    }
    /// <summary>ارتقای پیشنهادی از لیست انتظار به کلاس دارای ظرفیت — ثبت‌نام خودکار انجام نمی‌شود؛ به مسئول پذیرش معرفی می‌گردد.</summary>
    [HttpPost]
    [HasPermission(Permissions.AdmissionProcess)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PromoteFromWaitlist(Guid id, Guid entryId)
    {
        var entry = await db.AdmissionWaitlistEntries.IgnoreQueryFilters().FirstOrDefaultAsync(w =>
            w.Id == entryId && w.AdmissionRequestId == id && !w.IsDeleted);
        if (entry is null) return NotFound();
        if (entry.Status != WaitlistEntryStatus.Waiting)
        {
            TempData["Error"] = "فقط ورودی با وضعیت «در انتظار» قابل ارتقا است.";
            return RedirectToAction(nameof(Details), new { id });
        }
        var actorId = Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var uid) ? uid : (Guid?)null;
        var reqName = await db.AdmissionRequests.IgnoreQueryFilters().AsNoTracking().Where(a => a.Id == id)
            .Select(a => a.ApplicantFirstName + " " + a.ApplicantLastName).FirstOrDefaultAsync();
        entry.Status = WaitlistEntryStatus.Promoted;
        entry.DecidedByUserId = actorId;
        entry.DecidedAtUtc = DateTime.UtcNow;
        entry.DecisionNoteFa = "ارتقا برای بررسی به کلاس دارای ظرفیت پیشنهاد شد";
        await db.SaveChangesAsync();
        var admins = await db.UserSchoolRoles
            .Where(r => r.SchoolId == entry.SchoolId && r.IsActive && (r.Role == AppRoles.SchoolAdmin || r.Role == AppRoles.DeputyEducation))
            .Select(r => r.UserId).Distinct().ToListAsync();
        foreach (var adminId in admins)
            await messageService.SendAsync(entry.SchoolId, adminId, "پیشنهاد ارتقا از لیست انتظار",
                $"برای بررسی: ممکن است ظرفیت برای متقاضی «{reqName}» آزاد شده باشد.",
                MessageType.Task, $"/Admissions/Details/{id}", $"waitlist-promote-{entryId}");
        TempData["Success"] = "پیشنهاد ارتقا ثبت شد؛ ثبت‌نام نهایی دستی انجام می‌شود.";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>تغییر اولویت لیست انتظار — با ثبت دلیل و تاریخچه.</summary>
    [HttpPost]
    [HasPermission(Permissions.AdmissionProcess)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateWaitlistPriority(Guid id, Guid entryId, int priority, string reason)
    {
        var entry = await db.AdmissionWaitlistEntries.IgnoreQueryFilters().FirstOrDefaultAsync(w =>
            w.Id == entryId && w.AdmissionRequestId == id && !w.IsDeleted);
        if (entry is null) return NotFound();
        if (string.IsNullOrWhiteSpace(reason))
        {
            TempData["Error"] = "برای تغییر اولویت، وارد کردن دلیل الزامی است.";
            return RedirectToAction(nameof(Details), new { id });
        }
        entry.Priority = priority;
        entry.DecisionNoteFa = $"اولویت به {priority} تغییر یافت: {reason.Trim()}";
        entry.DecidedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(AdmissionRequest), id.ToString(), AuditAction.Update,
            summaryFa: $"اولویت لیست انتظار به {priority} تغییر کرد (دلیل: {reason.Trim()}).");
        TempData["Success"] = "اولویت تغییر کرد.";
        return RedirectToAction(nameof(Details), new { id });
    }
    /// <summary>خروج از لیست انتظار — با ثبت در تاریخچه.</summary>
    [HttpPost]
    [HasPermission(Permissions.AdmissionProcess)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveFromWaitlist(Guid id, Guid entryId, string? reason)
    {
        var entry = await db.AdmissionWaitlistEntries.IgnoreQueryFilters().FirstOrDefaultAsync(w =>
            w.Id == entryId && w.AdmissionRequestId == id && !w.IsDeleted);
        if (entry is null) return NotFound();
        if (entry.Status == WaitlistEntryStatus.Removed)
        {
            TempData["Error"] = "این متقاضی قبلاً از لیست انتظار خارج شده است.";
            return RedirectToAction(nameof(Details), new { id });
        }
        entry.Status = WaitlistEntryStatus.Removed;
        entry.DecidedAtUtc = DateTime.UtcNow;
        entry.DecisionNoteFa = string.IsNullOrWhiteSpace(reason) ? "خروج از لیست انتظار" : $"خروج از لیست انتظار: {reason.Trim()}";
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(AdmissionRequest), id.ToString(), AuditAction.Update,
            summaryFa: "متقاضی از لیست انتظار خارج شد.");
        TempData["Success"] = "متقاضی از لیست انتظار خارج شد.";
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>رسید ثبت‌نام نهایی — PDF رسمی فارسی (Phase 7.1.3.2 §4). دسترسی سمت سرور کنترل می‌شود؛ بدون اطلاعات حساس غیرضروری.</summary>
    [HttpGet]
    [HasPermission(Permissions.AdmissionView)]
    public async Task<IActionResult> EnrollmentReceiptPdf(Guid id)
    {
        var request = await db.AdmissionRequests.IgnoreQueryFilters().AsNoTracking()
            .Include(a => a.AcademicYear).Include(a => a.AssignedClassroom)
            .FirstOrDefaultAsync(a => a.Id == id && a.SchoolId == SchoolId && !a.IsDeleted);
        if (request is null) return NotFound();
        if (request.Status != AdmissionStatus.Enrolled)
        {
            TempData["Error"] = "رسید صرفاً برای درخواست‌های ثبت‌نام‌نهایی‌شده قابل دریافت است.";
            return RedirectToAction(nameof(Details), new { id });
        }
        var studentId = request.StudentId ?? request.ExistingStudentId;
        var student = studentId is Guid sid
            ? await db.Students.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(s => s.Id == sid && !s.IsDeleted)
            : null;
        if (student is null) return NotFound();

        var school = await db.Schools.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.SchoolId == request.SchoolId && !s.IsDeleted);
        byte[]? logo = null;
        if (!string.IsNullOrWhiteSpace(school?.LogoPath))
        {
            try { var ls = await fileStorage.OpenReadAsync(school!.LogoPath); if (ls is not null) { using (ls) { var ms = new MemoryStream(); await ls.CopyToAsync(ms); logo = ms.ToArray(); } } } catch { }
        }
        var registrar = request.StatusChangedBy is Guid rb
            ? await userManager.Users.AsNoTracking().Where(u => u.Id == rb).Select(u => u.FullName).FirstOrDefaultAsync()
            : null;
        var clsGrade = student.ClassroomId is Guid scid
            ? await db.Classrooms.IgnoreQueryFilters().AsNoTracking().Where(c => c.Id == scid).Select(c => c.GradeLevel).FirstOrDefaultAsync()
            : (int?)null;
        var header = new ReportSchoolHeader(school?.DisplayName ?? school?.Name ?? "مدرسه", school?.SchoolCode, school?.Address, school?.Phone, school?.Email, school?.Website, logo);
        var enrollmentNumber = $"ENR-{request.AcademicYear?.StartJalaliYear}-{student.FileNumber}";
        var input = new PersianReportInput(
            School: header,
            TitleFa: "رسید ثبت‌نام نهایی",
            SubtitleFa: $"{student.FirstName} {student.LastName} — پروندهٔ {student.FileNumber}",
            Style: new ReportDocumentStyle(DocumentNumber: enrollmentNumber, IssuedAtUtc: request.StatusChangedAt ?? DateTime.UtcNow),
            Sections:
            [
                new ReportSection("مشخصات ثبت‌نام",
                [
                    $"شمارهٔ رسید: {enrollmentNumber}",
                    $"کد رهگیری درخواست: {(string.IsNullOrWhiteSpace(request.TrackingCode) ? "—" : request.TrackingCode)}",
                    $"شمارهٔ پروندهٔ دانش‌آموز: {student.FileNumber}",
                    $"نام دانش‌آموز: {student.FirstName} {student.LastName}",
                ]),
                new ReportSection("مشخصات تحصیلی",
                [
                    $"سال تحصیلی: {request.AcademicYear?.Title ?? "—"}",
                    $"پایه: {GradeFa(clsGrade ?? request.DesiredGrade)}",
                    $"کلاس: {request.AssignedClassroom?.Name ?? "—"}",
                    $"تاریخ ثبت‌نام: {PersianDateHelper.ToJalaliDateTimeString(request.StatusChangedAt ?? DateTime.UtcNow)}",
                    $"مسئول ثبت‌نام: {registrar ?? "—"}",
                ]),
            ],
            Table: null,
            QrPayload: null,
            SignatureLineFa: "مهر و امضای مدرسه",
            FooterNotes: ["این رسید توسط سامانهٔ مدرسه‌یار تولید شده است."],
            PhotoBytes: null);
        return File(pdfReportService.Generate(input), "application/pdf", $"receipt-{student.FileNumber}.pdf");
    }

    /// <summary>ساخت مدل پروفایل ۳۶۰ متقاضی از داده‌های واقعی (Phase 7.1.2).</summary>
    private async Task<AdmissionDetailViewModel?> Build360ModelAsync(Guid id)
    {
        var request = await db.AdmissionRequests
            .Include(a => a.AcademicYear)
            .Include(a => a.AssignedClassroom)
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == id);
        if (request is null) return null;

        var history = await db.AuditLogs.AsNoTracking()
            .Where(a => a.EntityType == nameof(AdmissionRequest) && a.EntityId == id.ToString())
            .OrderByDescending(a => a.OccurredAt).Take(30)
            .ToListAsync();
        var docEvents = await db.AuditLogs.AsNoTracking()
            .Where(a => a.EntityType == nameof(Document) && a.EntityId == id.ToString())
            .OrderByDescending(a => a.OccurredAt).Take(20)
            .ToListAsync();

        var model = new AdmissionDetailViewModel
        {
            Request = request,
            AuditHistory = history,
            AllowedTransitions = AdmissionWorkflow.AllowedTargets(request.Status)
                .Select(t => new SelectListItem(AdmissionWorkflow.ToFa(t), t.ToString()))
                .ToList(),
            ClassroomOptions = await db.Classrooms
                .Where(c => c.SchoolId == request.SchoolId && c.IsActive && c.AcademicYearId == request.AcademicYearId)
                .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name)
                .Select(c => new SelectListItem(c.Name, c.Id.ToString()))
                .ToListAsync(),
            TrackingCode = string.IsNullOrWhiteSpace(request.TrackingCode) ? "—" : request.TrackingCode,
            ApplicationTypeFa = ApplicationTypeFa(request.ApplicationType),
            GradeFa = GradeFa(request.DesiredGrade),
            YearTitle = request.AcademicYear?.Title ?? "—",
            Initials = InitialsOf(request.ApplicantFirstName, request.ApplicantLastName),
            PhotoUrl = string.IsNullOrEmpty(request.PhotoPath)
                ? null
                : Url.Action("Photo", "Files", new { ownerType = DocumentOwnerType.AdmissionRequest, ownerId = id, thumb = false }),
            InfoCompletionPercent = ComputeInfoCompletion(request),
            WaitingFa = WaitFa(DateTime.UtcNow - request.CreatedAt),
        };

        if (request.ReviewerId is Guid rid)
        {
            var reviewer = await userManager.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == rid);
            model.ReviewerName = reviewer?.FullName ?? "—";
        }

        await AttachGuardiansAndNotesAsync(model, id);
        await AttachDocumentsAsync(model, id);
        model.Alerts = BuildAlerts(request, model);
        model.Stages = BuildStages(request, history);

        var studentId = request.StudentId ?? request.ExistingStudentId;
        if (studentId is Guid sidLink)
        {
            var student = await db.Students.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == sidLink && !s.IsDeleted);
            if (student is not null) { model.StudentLink = student.Id; model.StudentFileNumber = student.FileNumber; }
        }

        model.Timeline = history.Concat(docEvents)
            .OrderByDescending(a => a.OccurredAt).Take(40)
            .Select(a => new TimelineEventView
            {
                TimeJalali = PersianDateHelper.ToJalaliDateTimeString(a.OccurredAt),
                UserName = a.UserName ?? "سامانه",
                TitleFa = a.SummaryFa ?? a.Action.ToString(),
                Icon = TimelineIcon(a),
            }).ToList();
        model.RecentActivity = model.Timeline.Take(5).Select(t => t.TimeJalali + " — " + t.TitleFa).ToList();
        (model.NextActionFa, model.NextActionUrl) = NextActionFor(request, model);

        var perms = await PermsForUiAsync();
        model.CanEdit = request.Status == AdmissionStatus.Draft
            && (perms.Contains("*") || perms.Contains(Permissions.AdmissionCreate));
        model.CanReviewDocs = perms.Contains("*") || perms.Contains(Permissions.AdmissionProcess) || perms.Contains(Permissions.DocumentManage);
        model.CanManageDocTypes = perms.Contains("*") || perms.Contains(Permissions.DocumentManage);

        // ===== Phase 7.1.3 — تخصیص کلاس، ظرفیت و آمادگی ثبت‌نام نهایی =====
        await AttachCapacityAndReadinessAsync(model);
        model.CanManageCapacity = perms.Contains("*") || perms.Contains(Permissions.AdmissionProcess) || perms.Contains(Permissions.ClassroomManage);
        return model;
    }

    /// <summary>بارگذاری کارت‌های کلاس، چک‌لیست آمادگی، رزروها و لیست انتظار درخواست (Phase 7.1.3 §3/§4/§5/§6).</summary>
    private async Task AttachCapacityAndReadinessAsync(AdmissionDetailViewModel model)
    {
        var request = model.Request;
        model.AssignedClassroomName = request.AssignedClassroom?.Name;

        var classrooms = await db.Classrooms.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.SchoolId == request.SchoolId && c.AcademicYearId == request.AcademicYearId
                && c.GradeLevel == request.DesiredGrade && !c.IsDeleted)
            .OrderBy(c => c.Name).ToListAsync();
        var cards = new List<ClassAssignmentCard>();
        foreach (var c in classrooms)
        {
            var enrolled = await capacityService.GetEnrolledCountAsync(c.Id);
            var reserved = await capacityService.GetActiveReservationCountAsync(c.Id);
            var status = AdmissionCapacityService.ComputeStatus(c.Capacity, enrolled + reserved, c.IsActive);
            cards.Add(new ClassAssignmentCard
            {
                ClassroomId = c.Id,
                Name = c.Name,
                GradeLevel = c.GradeLevel,
                GradeFa = GradeFa(c.GradeLevel),
                Capacity = c.Capacity,
                Enrolled = enrolled,
                Reserved = reserved,
                Remaining = c.Capacity - enrolled - reserved,
                Occupancy = c.Capacity > 0 ? (int)Math.Round(100.0 * (enrolled + reserved) / c.Capacity) : 0,
                StatusFa = ClassroomCapacityRules.StatusFa(status),
                StatusClass = ClassroomCapacityRules.StatusBadge(status),
                IsAssigned = request.AssignedClassroomId == c.Id,
                Selectable = c.IsActive && status is ClassroomCapacityStatus.Available or ClassroomCapacityStatus.NearFull,
            });
        }
        model.ClassCards = cards;

        model.ReadinessChecks = await enrollmentService.BuildReadinessAsync(request, request.AssignedClassroomId);
        model.CanFinalEnroll = model.ReadinessChecks.Where(c => c.StateFa != "غیرضروری").All(c => c.StateFa == "تأیید شده");

        var waitEntries = await db.AdmissionWaitlistEntries.IgnoreQueryFilters().AsNoTracking()
            .Where(w => w.AdmissionRequestId == request.Id && w.Status != WaitlistEntryStatus.Removed && !w.IsDeleted)
            .OrderBy(w => w.Priority).ThenBy(w => w.EntryDateUtc).ToListAsync();
        var applicantName = request.ApplicantFirstName + " " + request.ApplicantLastName;
        model.WaitlistEntries = waitEntries.Select((w, i) => new WaitlistRow
        {
            Id = w.Id,
            AdmissionRequestId = w.AdmissionRequestId,
            ApplicantName = applicantName,
            GradeLevel = w.GradeLevel,
            Priority = w.Priority,
            Position = i + 1,
            EntryDateJalali = PersianDateHelper.ToJalaliString(w.EntryDateUtc),
            WaitingFa = WaitFa(DateTime.UtcNow - w.EntryDateUtc),
            StatusFa = AdmissionWaitlistEntry.ToFa(w.Status),
            Reason = w.ReasonFa,
        }).ToList();

        var reservations = await db.CapacityReservations.IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.AdmissionRequestId == request.Id && !r.IsDeleted)
            .Include(r => r.Classroom)
            .OrderByDescending(r => r.ReservedAtUtc).ToListAsync();
        model.Reservations = reservations.Select(r => new ReservationRow
        {
            Id = r.Id,
            ApplicantName = applicantName,
            ClassroomName = r.Classroom?.Name ?? "—",
            StatusFa = CapacityReservation.ToFa(r.Status),
            ReservedJalali = PersianDateHelper.ToJalaliDateTimeString(r.ReservedAtUtc),
            ExpiresJalali = r.ExpiresAtUtc is DateTime e ? PersianDateHelper.ToJalaliDateTimeString(e) : null,
            IsEffectivelyActive = r.IsEffectivelyActive,
        }).ToList();
    }

    private static string InitialsOf(string first, string last)
    {
        var f = (first ?? string.Empty).Trim();
        var l = (last ?? string.Empty).Trim();
        if (f.Length > 0) return f.Substring(0, 1);
        if (l.Length > 0) return l.Substring(0, 1);
        return "؟";
    }

    /// <summary>سرپرستان و یادداشت‌های پروفایل ۳۶۰.</summary>
    private async Task AttachGuardiansAndNotesAsync(AdmissionDetailViewModel model, Guid id)
    {
        var request = model.Request;
        model.PrimaryGuardianDisplay = request.GuardianFullName + " — " + RelationshipFa(request.GuardianRelationship) + " — " + request.GuardianMobile;
        var guardianRows = await db.AdmissionGuardians.AsNoTracking()
            .Where(g => g.AdmissionRequestId == id && !g.IsDeleted)
            .Include(g => g.Guardian)
            .OrderBy(g => g.ContactPriority).ThenBy(g => g.FullName)
            .ToListAsync();
        model.GuardianRows = guardianRows.Select(g => new AdmissionGuardianRow
        {
            Name = g.FullName,
            RelationshipFa = RelationshipFa(g.Relationship),
            Mobile = g.Mobile,
            IsEmergency = g.IsEmergency,
            ContactPriority = g.ContactPriority,
            LinkedToGuardian = g.GuardianId != null,
            SourceFa = g.GuardianId != null ? "اتصال به سرپرست ثبت‌شده" : "اطلاعات مستقل درخواست",
        }).ToList();

        var notes = await db.AdmissionNotes.AsNoTracking()
            .Where(n => n.AdmissionRequestId == id && !n.IsDeleted)
            .OrderByDescending(n => n.CreatedAt)
            .ToListAsync();
        var authorIds = notes.Select(n => n.CreatedByUserId).Where(x => x != null).Select(x => x!.Value).Distinct().ToList();
        var authors = authorIds.Count > 0
            ? await userManager.Users.AsNoTracking().Where(u => authorIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id)
            : new Dictionary<Guid, ApplicationUser>();
        model.NoteRows = notes.Select(n => new AdmissionNoteRow
        {
            Id = n.Id,
            Text = n.Text,
            TypeFa = AdmissionNoteRules.ToFa(n.NoteType),
            PriorityFa = AdmissionNoteRules.ToFa(n.Priority),
            FollowUpFa = AdmissionNoteRules.ToFa(n.FollowUpStatus),
            NextFollowUpJalali = n.NextFollowUpDate is DateTime fd && fd != default ? PersianDateHelper.ToJalaliString(fd) : null,
            AuthorName = n.CreatedByUserId is Guid aid && authors.TryGetValue(aid, out var au) ? au.FullName : "—",
            CreatedJalali = PersianDateHelper.ToJalaliDateTimeString(n.CreatedAt),
            IsInternal = n.NoteType == AdmissionNoteType.Internal,
        }).ToList();
    }

    private static readonly string[] GradeNamesFa =
        ["اول", "دوم", "سوم", "چهارم", "پنجم", "ششم", "هفتم", "هشتم", "نهم", "دهم", "یازدهم", "دوازدهم"];

    /// <summary>چک‌لیست واقعی مدارک درخواست (انواع مدرک + فایل‌ها) و درصد تکمیل — Phase 7.1.2 §6.</summary>
    private async Task AttachDocumentsAsync(AdmissionDetailViewModel model, Guid id)
    {
        var docTypes = await db.DocumentTypes.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.SchoolId == model.Request.SchoolId && !t.IsDeleted)
            .OrderByDescending(t => t.IsDefaultRequired).ThenBy(t => t.Name)
            .ToListAsync();
        model.HasDocTypes = docTypes.Count > 0;
        var docs = await db.Documents.IgnoreQueryFilters().AsNoTracking()
            .Where(d => d.OwnerType == DocumentOwnerType.AdmissionRequest && d.OwnerId == id && !d.IsDeleted)
            .OrderByDescending(d => d.UploadedAt)
            .ToListAsync();
        var validatorIds = docs.Select(d => d.ValidatedByUserId).Where(x => x != null).Select(x => x!.Value).Distinct().ToList();
        var validators = validatorIds.Count > 0
            ? await userManager.Users.AsNoTracking().Where(u => validatorIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id)
            : new Dictionary<Guid, ApplicationUser>();
        var docRows = new List<AdmissionDocRow>();
        foreach (var t in docTypes)
        {
            var doc = docs.FirstOrDefault(d => d.DocumentTypeId == t.Id);
            docRows.Add(new AdmissionDocRow
            {
                DocumentTypeId = t.Id,
                Name = t.Name,
                CategoryFa = DocumentRules.ToFa(t.Category),
                IsRequired = t.IsDefaultRequired,
                DocumentId = doc?.Id,
                HasFile = doc is not null,
                StatusFa = doc is null ? "دریافت نشده" : DocumentRules.ToFa(doc.ValidationStatus),
                StatusClass = doc is null ? "status-muted" : DocumentRules.BadgeClass(doc.ValidationStatus),
                ReceivedJalali = doc is null ? null : PersianDateHelper.ToJalaliDateTimeString(doc.UploadedAt),
                ValidatedJalali = doc?.ValidatedAt is DateTime va ? PersianDateHelper.ToJalaliDateTimeString(va) : null,
                ReviewerName = doc?.ValidatedByUserId is Guid vid && validators.TryGetValue(vid, out var vu) ? vu.FullName : null,
                Reason = doc?.RejectedReason,
                IsPreviewable = doc is not null && (doc.ContentType.Contains("pdf") || doc.ContentType.StartsWith("image/")),
            });
        }
        foreach (var orphan in docs.Where(d => d.DocumentTypeId is null || docTypes.All(t => t.Id != d.DocumentTypeId)))
        {
            docRows.Add(new AdmissionDocRow
            {
                Name = orphan.Title,
                CategoryFa = "—",
                IsRequired = false,
                DocumentId = orphan.Id,
                HasFile = true,
                StatusFa = DocumentRules.ToFa(orphan.ValidationStatus),
                StatusClass = DocumentRules.BadgeClass(orphan.ValidationStatus),
                ReceivedJalali = PersianDateHelper.ToJalaliDateTimeString(orphan.UploadedAt),
                ValidatedJalali = orphan.ValidatedAt is DateTime va2 ? PersianDateHelper.ToJalaliDateTimeString(va2) : null,
                ReviewerName = orphan.ValidatedByUserId is Guid vid2 && validators.TryGetValue(vid2, out var vu2) ? vu2.FullName : null,
                Reason = orphan.RejectedReason,
                IsPreviewable = orphan.ContentType.Contains("pdf") || orphan.ContentType.StartsWith("image/"),
            });
        }
        model.DocRows = docRows;
        var applicableRequired = docRows.Where(r => r.IsRequired && r.StatusFa != "معاف از ارائه").ToList();
        model.RequiredDocCount = applicableRequired.Count;
        model.ApprovedRequiredDocCount = applicableRequired.Count(r => r.StatusFa == "تأیید شده");
        model.DocCompletionPercent = model.RequiredDocCount == 0
            ? 0
            : (int)Math.Round(100.0 * model.ApprovedRequiredDocCount / model.RequiredDocCount);
        model.Deficiencies = docRows.Where(r => r.IsRequired && r.StatusFa is "دریافت نشده" or "نیازمند اصلاح" or "رد شده")
            .Select(r => "مدرک الزامی: " + r.Name).ToList();
        if (string.IsNullOrWhiteSpace(model.Request.NationalId)) model.Deficiencies.Add("کد ملی متقاضی وارد نشده است.");
        if (string.IsNullOrEmpty(model.Request.PhotoPath)) model.Deficiencies.Add("تصویر متقاضی بارگذاری نشده است.");
    }

    private static string GradeFa(int grade) =>
        grade is >= 1 and <= 12 ? "پایه " + GradeNamesFa[grade - 1] : "پایه " + grade;

    // ===== Phase 7.1.2 — اعتبارسنجی، کد رهگیری و مجوزهای UI =====

    /// <summary>اعتبارسنجی یکپارچه سمت سرور: اتصال ثبت‌نام مجدد، تکرار، و سرپرستان اضافی.</summary>
    private async Task<List<string>> ValidateApplicationAsync(AdmissionFormViewModel model)
    {
        var errors = new List<string>();
        if (model.ApplicationType == AdmissionApplicationType.ReEnrollment)
        {
            if (model.ExistingStudentId is null)
                errors.Add("برای ثبت‌نام مجدد، ابتدا دانش‌آموز موجود را جست‌وجو و انتخاب کنید.");
            else
            {
                var exists = await db.Students.IgnoreQueryFilters().AsNoTracking()
                    .AnyAsync(s => s.Id == model.ExistingStudentId && s.SchoolId == SchoolId && !s.IsDeleted);
                if (!exists) errors.Add("پروندهٔ دانش‌آموز انتخاب‌شده یافت نشد یا متعلق به این مدرسه نیست.");
            }
        }
        if (model.ApplicationType == AdmissionApplicationType.NewStudent && !string.IsNullOrWhiteSpace(model.NationalId))
        {
            var duplicateStudent = await db.Students.AsNoTracking()
                .AnyAsync(s => s.SchoolId == SchoolId && s.NationalId == model.NationalId.Trim());
            if (duplicateStudent)
                errors.Add("دانش‌آموزی با این کد ملی پیش‌تر در این مدرسه ثبت‌نام شده است. اگر دانش‌آموز فعلی مدرسه است، نوع «ثبت‌نام مجدد» و در صورت انتقال از مدرسهٔ دیگر، نوع «دانش‌آموز انتقالی» را انتخاب کنید.");
        }
        var seenMobiles = new HashSet<string>();
        if (!string.IsNullOrWhiteSpace(model.GuardianMobile)) seenMobiles.Add(model.GuardianMobile.Trim());
        for (var i = 0; i < model.Guardians.Count; i++)
        {
            var g = model.Guardians[i];
            var mobile = (g.Mobile ?? string.Empty).Trim();
            var name = (g.FullName ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(mobile)) continue; // ردیف خالی نادیده گرفته می‌شود
            if (string.IsNullOrWhiteSpace(name)) errors.Add("نام سرپرست اضافی (ردیف " + (i + 1) + ") وارد نشده است.");
            if (!System.Text.RegularExpressions.Regex.IsMatch(mobile, @"^09\d{9}$"))
                errors.Add("شماره همراه سرپرست اضافی (ردیف " + (i + 1) + ") معتبر نیست. مثال: 09121234567");
            else if (!seenMobiles.Add(mobile))
                errors.Add("شماره همراه تکراری برای سرپرستان (ردیف " + (i + 1) + ") — ایجاد سرپرست تکراری مجاز نیست.");
        }
        return errors;
    }

    /// <summary>همگام‌سازی سرپرستان اضافی درخواست (حذف ردیف‌های قدیم، درج ردیف‌های جدید).</summary>
    private async Task SyncGuardiansAsync(AdmissionRequest request, List<AdmissionGuardianInput> inputs)
    {
        var existing = await db.AdmissionGuardians
            .Where(g => g.AdmissionRequestId == request.Id)
            .ToListAsync();
        foreach (var g in existing) db.AdmissionGuardians.Remove(g); // حذف منطقی توسط DbContext
        foreach (var input in inputs)
        {
            var mobile = (input.Mobile ?? string.Empty).Trim();
            var name = (input.FullName ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(mobile)) continue;
            db.AdmissionGuardians.Add(new AdmissionGuardian
            {
                SchoolId = request.SchoolId,
                AdmissionRequestId = request.Id,
                GuardianId = input.GuardianId,
                FullName = name,
                Mobile = mobile,
                Relationship = input.Relationship,
                ContactPriority = input.ContactPriority,
                IsEmergency = input.IsEmergency,
                Notes = input.Notes?.Trim(),
            });
        }
        await db.SaveChangesAsync();
    }

    /// <summary>تولید کد رهگیری یکتا به شکل «سال-شماره» (Phase 7.1.2).</summary>
    private async Task<string> GenerateTrackingCodeAsync(Guid schoolId, Guid yearId)
    {
        var year = await db.AcademicYears.IgnoreQueryFilters().AsNoTracking()
            .Where(y => y.Id == yearId).Select(y => y.StartJalaliYear).FirstOrDefaultAsync();
        var prefix = year > 0 ? year.ToString() : "0000";
        var seq = await db.AdmissionRequests.IgnoreQueryFilters().AsNoTracking()
            .CountAsync(a => a.SchoolId == schoolId && a.AcademicYearId == yearId) + 1;
        string code;
        do
        {
            code = prefix + "-" + seq.ToString("D5");
            seq++;
        }
        while (await db.AdmissionRequests.IgnoreQueryFilters().AnyAsync(a => a.SchoolId == schoolId && a.TrackingCode == code));
        return code;
    }

    private Guid? UserId() =>
        Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    private async Task<HashSet<string>> PermsForUiAsync()
    {
        var uid = UserId();
        if (uid is null) return [];
        return await permissionEvaluator.GetEffectivePermissionsAsync(uid.Value, User.FindFirst("active_role")?.Value ?? "");
    }

    private static string ApplicationTypeFa(AdmissionApplicationType t) => t switch
    {
        AdmissionApplicationType.NewStudent => "دانش‌آموز جدید",
        AdmissionApplicationType.ReEnrollment => "ثبت‌نام مجدد",
        AdmissionApplicationType.Transfer => "دانش‌آموز انتقالی",
        _ => t.ToString(),
    };

    private static string RelationshipFa(GuardianRelationship r) => r switch
    {
        GuardianRelationship.Father => "پدر",
        GuardianRelationship.Mother => "مادر",
        GuardianRelationship.Grandfather => "پدربزرگ",
        GuardianRelationship.Grandmother => "مادربزرگ",
        GuardianRelationship.LegalGuardian => "قیم قانونی",
        GuardianRelationship.Custodian => "سرپرست",
        _ => "سایر",
    };

    private static string BadgeClassOf(AdmissionStatus s) => s switch
    {
        AdmissionStatus.DocumentsIncomplete => "status-danger",
        AdmissionStatus.Rejected => "status-danger",
        AdmissionStatus.Withdrawn => "status-danger",
        AdmissionStatus.Approved => "status-active",
        AdmissionStatus.ReadyForEnrollment => "status-active",
        AdmissionStatus.Enrolled => "status-active",
        AdmissionStatus.Submitted => "status-info",
        AdmissionStatus.UnderReview => "status-info",
        AdmissionStatus.DocumentsVerified => "status-info",
        _ => "status-pending",
    };

    private static string StatusIconOf(AdmissionStatus s) => s switch
    {
        AdmissionStatus.DocumentsIncomplete => "bi-exclamation-triangle",
        AdmissionStatus.Rejected => "bi-x-circle",
        AdmissionStatus.Withdrawn => "bi-arrow-return-left",
        AdmissionStatus.Approved => "bi-check-circle",
        AdmissionStatus.ReadyForEnrollment => "bi-person-check",
        AdmissionStatus.Enrolled => "bi-check2-circle",
        AdmissionStatus.Submitted => "bi-send",
        AdmissionStatus.UnderReview => "bi-search",
        AdmissionStatus.DocumentsVerified => "bi-file-earmark-check",
        AdmissionStatus.AssessmentPending => "bi-clipboard-check",
        AdmissionStatus.Waitlisted => "bi-hourglass-split",
        _ => "bi-pencil-square",
    };

    /// <summary>متن مدت انتظار با ارقام فارسی.</summary>
    private static string WaitFa(TimeSpan ts)
    {
        var fa = System.Globalization.CultureInfo.GetCultureInfo("fa-IR");
        if (ts.TotalDays >= 1)
            return ((int)ts.TotalDays).ToString(fa) + " روز و " + ts.Hours.ToString(fa) + " ساعت";
        return Math.Max(1, (int)ts.TotalMinutes).ToString(fa) + " دقیقه";
    }

    private static string TimelineIcon(AuditLog a)
    {
        var s = a.SummaryFa ?? string.Empty;
        if (s.Contains("تأیید") && s.Contains("مدرک")) return "bi-file-earmark-check";
        if (s.Contains("رد") && s.Contains("مدرک")) return "bi-file-earmark-x";
        if (s.Contains("مدرک")) return "bi-file-earmark-arrow-up";
        if (s.Contains("پیش‌نویس")) return "bi-save";
        if (s.Contains("یادداشت")) return "bi-sticky-note";
        if (s.Contains("ثبت‌نام نهایی")) return "bi-check2-circle";
        if (s.Contains("ایجاد")) return "bi-plus-circle";
        if (s.Contains("ویرایش")) return "bi-pencil-square";
        if (s.Contains("به «")) return "bi-signpost-split";
        return a.Action switch
        {
            AuditAction.Create => "bi-plus-circle",
            AuditAction.Update => "bi-pencil",
            _ => "bi-info-circle",
        };
    }

    /// <summary>اقدام بعدی هوشمند وابسته به وضعیت واقعی درخواست (Phase 7.1.2 §5).</summary>
    private (string Fa, string? Url) NextActionFor(AdmissionRequest request, AdmissionDetailViewModel model)
    {
        switch (request.Status)
        {
            case AdmissionStatus.Draft:
                return ("ادامه تکمیل درخواست و ارسال برای بررسی", Url.Action(nameof(Edit), new { id = request.Id }));
            case AdmissionStatus.DocumentsIncomplete:
                return ("مشاهده مدارک ناقص", "#documents");
            case AdmissionStatus.Submitted:
                return ("شروع بررسی درخواست", "#overview");
            case AdmissionStatus.UnderReview:
                return ("بررسی و تأیید مدارک", "#documents");
            case AdmissionStatus.DocumentsVerified:
                return ("ارزیابی و تصمیم پذیرش", "#overview");
            case AdmissionStatus.AssessmentPending:
                return ("ثبت نتیجه ارزیابی", "#overview");
            case AdmissionStatus.Waitlisted:
                return ("تصمیم‌گیری پذیرش", "#overview");
            case AdmissionStatus.Approved:
                return ("تخصیص کلاس و ثبت‌نام نهایی", "#overview");
            case AdmissionStatus.ReadyForEnrollment:
                return ("ثبت‌نام نهایی", "#overview");
            case AdmissionStatus.Enrolled:
                return model.StudentLink is not null
                    ? ("مشاهده پرونده دانش‌آموز", "#student")
                    : ("ثبت‌نام نهایی انجام شد", null);
            case AdmissionStatus.Rejected:
                return ("پروندهٔ ردشده — بایگانی", "#history");
            case AdmissionStatus.Withdrawn:
                return ("درخواست انصراف‌شده — بایگانی", "#history");
            default:
                return ("مشاهده پرونده", "#overview");
        }
    }

    private static string NextActionFa(AdmissionStatus s) => s switch
    {
        AdmissionStatus.Draft => "ارسال درخواست",
        AdmissionStatus.Submitted => "شروع بررسی",
        AdmissionStatus.UnderReview => "بررسی مدارک",
        AdmissionStatus.DocumentsIncomplete => "پیگیری نقص مدارک",
        AdmissionStatus.DocumentsVerified => "ارزیابی/مصاحبه",
        AdmissionStatus.AssessmentPending => "ثبت نتیجه ارزیابی",
        AdmissionStatus.Waitlisted => "تصمیم‌گیری پذیرش",
        AdmissionStatus.Approved => "تعیین کلاس",
        AdmissionStatus.ReadyForEnrollment => "ثبت‌نام نهایی",
        _ => "مشاهده پرونده",
    };

    /// <summary>هشدارهای عملیاتی پروندهٔ ۳۶۰ (Phase 7.1.2 §5).</summary>
    private static List<string> BuildAlerts(AdmissionRequest request, AdmissionDetailViewModel model)
    {
        var alerts = new List<string>();
        if (request.Status == AdmissionStatus.Rejected && !string.IsNullOrWhiteSpace(request.RejectionReason))
            alerts.Add("دلیل رد: " + request.RejectionReason);
        if (request.Status == AdmissionStatus.DocumentsIncomplete)
            alerts.Add("مدارک ناقص است — " + model.ApprovedRequiredDocCount + " از " + model.RequiredDocCount + " مدرک الزامی تأیید شده است.");
        if (request.ReviewerId is null && request.Status is not AdmissionStatus.Draft)
            alerts.Add("مسئول بررسی هنوز تعیین نشده است.");
        if (model.RequiredDocCount > 0 && model.DocCompletionPercent < 100
            && request.Status is AdmissionStatus.Submitted or AdmissionStatus.UnderReview)
            alerts.Add("بررسی مدارک تمام نشده است.");
        return alerts;
    }

    /// <summary>ساخت مراحل Stepper از وضعیت واقعی + تاریخچهٔ رویدادها (بدون پیشرفت ساختگی) — Phase 7.1.2 §3.</summary>
    private static List<AdmissionStageView> BuildStages(AdmissionRequest request, List<AuditLog> history)
    {
        var names = new[] { "تشکیل درخواست", "بررسی اولیه", "بررسی مدارک", "ارزیابی", "تصمیم پذیرش", "تخصیص کلاس", "ثبت‌نام نهایی" };
        var visited = new HashSet<AdmissionStatus> { request.Status };
        foreach (var h in history)
        {
            var s = h.SummaryFa;
            if (s is null) continue;
            var idx = s.IndexOf("به «", StringComparison.Ordinal);
            if (idx < 0) continue;
            var rest = s[(idx + 3)..];
            var end = rest.IndexOf("»", StringComparison.Ordinal);
            if (end < 0) continue;
            var toFa = rest[..end];
            foreach (var v in Enum.GetValues<AdmissionStatus>())
                if (AdmissionWorkflow.ToFa(v) == toFa) { visited.Add(v); break; }
        }
        static int StageOf(AdmissionStatus s) => s switch
        {
            AdmissionStatus.Draft => 0,
            AdmissionStatus.Submitted or AdmissionStatus.UnderReview => 1,
            AdmissionStatus.DocumentsIncomplete or AdmissionStatus.DocumentsVerified => 2,
            AdmissionStatus.AssessmentPending => 3,
            AdmissionStatus.Waitlisted or AdmissionStatus.Approved or AdmissionStatus.Rejected => 4,
            AdmissionStatus.ReadyForEnrollment => 5,
            AdmissionStatus.Enrolled => 6,
            _ => -1,
        };
        var current = StageOf(request.Status);
        var assessmentSeen = visited.Contains(AdmissionStatus.AssessmentPending);
        var stages = new List<AdmissionStageView>();
        for (var i = 0; i < names.Length; i++)
        {
            var st = new AdmissionStageView { Name = names[i] };
            if (request.Status == AdmissionStatus.Enrolled)
            {
                st.StateFa = "انجام‌شده"; st.StateClass = "stage-done"; st.Icon = "bi-check-circle";
            }
            else if (request.Status == AdmissionStatus.Rejected && i == 4)
            {
                st.StateFa = "رد شده"; st.StateClass = "stage-rejected"; st.Icon = "bi-x-circle";
            }
            else if (request.Status == AdmissionStatus.Withdrawn)
            {
                var frozen = visited.Select(StageOf).Where(o => o >= 0).DefaultIfEmpty(-1).Max();
                if (i <= frozen) { st.StateFa = "انجام‌شده"; st.StateClass = "stage-done"; st.Icon = "bi-check-circle"; }
                else st.StateFa = "در انتظار";
            }
            else if (i < current)
            {
                st.StateFa = "انجام‌شده"; st.StateClass = "stage-done"; st.Icon = "bi-check-circle";
            }
            else if (i == current)
            {
                if (request.Status == AdmissionStatus.DocumentsIncomplete)
                { st.StateFa = "نیازمند اصلاح"; st.StateClass = "stage-fix"; st.Icon = "bi-exclamation-triangle"; }
                else { st.StateFa = "مرحله فعلی"; st.StateClass = "stage-current"; st.Icon = "bi-dot"; }
            }
            else if (i == 3 && !assessmentSeen && current > 3)
            {
                st.StateFa = "غیرضروری"; st.StateClass = "stage-skipped"; st.Icon = "bi-dash-circle";
            }
            else st.StateFa = "در انتظار";
            stages.Add(st);
        }
        return stages;
    }

    /// <summary>درصد تکمیل اطلاعات درخواست (وزن‌دهی فیلدهای ضروری و تکمیلی).</summary>
    private static int ComputeInfoCompletion(AdmissionRequest request)
    {
        var checks = new (bool Ok, int Weight)[]
        {
            (!string.IsNullOrWhiteSpace(request.ApplicantFirstName), 2),
            (!string.IsNullOrWhiteSpace(request.ApplicantLastName), 2),
            (!string.IsNullOrWhiteSpace(request.NationalId), 2),
            (request.BirthDate != default, 1),
            (!string.IsNullOrWhiteSpace(request.GuardianFullName), 2),
            (!string.IsNullOrWhiteSpace(request.GuardianMobile), 2),
            (request.DesiredGrade is > 0, 1),
            (request.ApplicationType != AdmissionApplicationType.Transfer || !string.IsNullOrWhiteSpace(request.PreviousSchoolName), 1),
            (!string.IsNullOrEmpty(request.PhotoPath), 1),
            (!string.IsNullOrWhiteSpace(request.Notes), 1),
        };
        var total = checks.Sum(c => c.Weight);
        var done = checks.Where(c => c.Ok).Sum(c => c.Weight);
        return total == 0 ? 0 : (int)Math.Round(100.0 * done / total);
    }

    private static bool TryParseDate(string? input, out DateTime utc)
    {
        if (PersianDateHelper.TryParseJalali(input, out var jalali))
        {
            utc = PersianDateHelper.JalaliToUtc(jalali);
            return true;
        }
        utc = default;
        return false;
    }

    private async Task<IActionResult> FormWithErrorAsync(AdmissionFormViewModel model)
    {
        var fresh = await BuildFormModelAsync(null);
        fresh.Id = model.Id;
        fresh.StartStep = model.StartStep;
        fresh.ApplicantFirstName = model.ApplicantFirstName;
        fresh.ApplicantLastName = model.ApplicantLastName;
        fresh.NationalId = model.NationalId;
        fresh.BirthDateJalali = model.BirthDateJalali;
        fresh.Gender = model.Gender;
        fresh.GuardianRelationship = model.GuardianRelationship;
        fresh.GuardianFullName = model.GuardianFullName;
        fresh.GuardianMobile = model.GuardianMobile;
        fresh.DesiredGrade = model.DesiredGrade;
        fresh.Notes = model.Notes;
        fresh.AcademicYearId = model.AcademicYearId;
        fresh.ApplicationType = model.ApplicationType;
        fresh.PreviousSchoolName = model.PreviousSchoolName;
        fresh.HowHeardAboutSchool = model.HowHeardAboutSchool;
        fresh.InternalNote = model.InternalNote;
        fresh.ExistingStudentId = model.ExistingStudentId;
        fresh.Guardians = model.Guardians;
        fresh.PreviousProvince = model.PreviousProvince;
        fresh.PreviousCity = model.PreviousCity;
        fresh.PreviousGrade = model.PreviousGrade;
        fresh.PreviousAcademicYear = model.PreviousAcademicYear;
        fresh.TransferReason = model.TransferReason;
        fresh.HasPhoto = model.HasPhoto;
        if (fresh.Id is not null) await FillExistingStudentInfoAsync(fresh);
        return View("Wizard", fresh);
    }

    /// <summary>اعمال تصویر متقاضی از ویجت (base64 برش‌خورده) — پردازش امن سمت سرور + Thumbnail.</summary>
    private async Task ApplyPhotoAsync(AdmissionRequest request, string? photoDataUrl, string? removeFlag)
    {
        if (removeFlag == "true")
        {
            await DeletePhotoFilesAsync(request.PhotoPath, request.PhotoThumbnailPath);
            request.PhotoPath = null;
            request.PhotoThumbnailPath = null;
            await db.SaveChangesAsync();
            return;
        }
        if (string.IsNullOrWhiteSpace(photoDataUrl)) return;
        var comma = photoDataUrl.IndexOf(',');
        var base64 = comma >= 0 ? photoDataUrl[(comma + 1)..] : photoDataUrl;
        byte[] bytes;
        try { bytes = Convert.FromBase64String(base64); }
        catch { return; } // دادهٔ نامعتبر — تصویر موجود حفظ می‌شود
        if (bytes.Length == 0 || bytes.Length > 4 * 1024 * 1024) return;
        await using var ms = new MemoryStream(bytes);
        var result = await imageService.ProcessAsync(ms, "photo.jpg", new ImageProcessingOptions());
        if (!result.Success || result.ImageBytes is null) return;
        var oldMain = request.PhotoPath;
        var oldThumb = request.PhotoThumbnailPath;
        var stored = await fileStorage.SaveAsync(new MemoryStream(result.ImageBytes), "photo.jpg",
            "photos/AdmissionRequest", request.SchoolId, 4 * 1024 * 1024);
        request.PhotoPath = stored.RelativePath;
        request.PhotoThumbnailPath = null;
        if (result.ThumbnailBytes is { Length: > 0 } thumb)
        {
            var t = await fileStorage.SaveAsync(new MemoryStream(thumb), "thumb.jpg",
                "photos-thumbs/AdmissionRequest", request.SchoolId, 1024 * 1024);
            request.PhotoThumbnailPath = t.RelativePath;
        }
        await db.SaveChangesAsync();
        await DeletePhotoFilesAsync(oldMain, oldThumb);
    }

    private async Task DeletePhotoFilesAsync(string? main, string? thumb)
    {
        if (!string.IsNullOrEmpty(main)) await fileStorage.DeleteAsync(main);
        if (!string.IsNullOrEmpty(thumb)) await fileStorage.DeleteAsync(thumb);
    }

    private async Task<AdmissionFormViewModel> BuildFormModelAsync(AdmissionRequest? existing)
    {
        var sid = SchoolId;
        var model = new AdmissionFormViewModel();
        if (sid is null) return model;

        var years = await db.AcademicYears
            .Where(y => y.SchoolId == sid)
            .OrderByDescending(y => y.StartJalaliYear)
            .Select(y => new { y.Id, y.Title, y.IsCurrent })
            .ToListAsync();
        var current = years.FirstOrDefault(y => y.IsCurrent) ?? years.FirstOrDefault();
        if (current is not null)
            model.AcademicYearId = existing?.AcademicYearId ?? current.Id;

        model.YearOptions = years.Select(y => new SelectListItem(y.Title, y.Id.ToString(), y.Id == model.AcademicYearId)).ToList();

        // Phase 7.1.2 §6 — پایه‌های واقعی مدرسه در سال تحصیلی انتخاب‌شده (از کلاس‌های فعال)
        model.AvailableGrades = await GetAvailableGradesAsync(sid.Value, model.AcademicYearId);

        // Phase 7.1.1 §مرحلهٔ ۴: پیش‌نمایش چک‌لیست مدارک از انواع مدرک تعریف‌شدهٔ مدرسه (زیرسیستم مشترک مدارک)
        var docTypes = await db.DocumentTypes.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.SchoolId == sid && !t.IsDeleted)
            .OrderByDescending(t => t.IsDefaultRequired).ThenBy(t => t.Name)
            .Select(t => new { t.Name, t.Category, t.IsDefaultRequired })
            .ToListAsync();
        model.DocumentChecklist = docTypes
            .Select(t => new AdmissionDocChecklistItem { Name = t.Name, CategoryFa = DocumentRules.ToFa(t.Category), IsRequired = t.IsDefaultRequired })
            .ToList();

        if (existing is not null)
        {
            model.Id = existing.Id;
            model.ApplicantFirstName = existing.ApplicantFirstName;
            model.ApplicantLastName = existing.ApplicantLastName;
            model.NationalId = existing.NationalId;
            model.BirthDateJalali = existing.BirthDate != default ? PersianDateHelper.ToJalaliString(existing.BirthDate) : string.Empty;
            model.Gender = existing.Gender;
            model.GuardianRelationship = existing.GuardianRelationship;
            model.GuardianFullName = existing.GuardianFullName;
            model.GuardianMobile = existing.GuardianMobile;
            model.DesiredGrade = existing.DesiredGrade;
            model.Notes = existing.Notes;
            model.ApplicationType = existing.ApplicationType;
            model.PreviousSchoolName = existing.PreviousSchoolName;
            model.HowHeardAboutSchool = existing.HowHeardAboutSchool;
            model.InternalNote = existing.InternalNote;
            model.PreviousProvince = existing.PreviousProvince;
            model.PreviousCity = existing.PreviousCity;
            model.PreviousGrade = existing.PreviousGrade;
            model.PreviousAcademicYear = existing.PreviousAcademicYear;
            model.TransferReason = existing.TransferReason;
            model.ExistingStudentId = existing.ExistingStudentId;
            model.HasPhoto = !string.IsNullOrEmpty(existing.PhotoPath);
            await FillExistingStudentInfoAsync(model);
        }
        return model;
    }
}