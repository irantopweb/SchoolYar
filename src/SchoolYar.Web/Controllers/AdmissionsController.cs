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
using SchoolYar.Web.ViewModels;

namespace SchoolYar.Web.Controllers;

[Authorize]
public class AdmissionsController(
    SchoolYarDbContext db,
    IAuditService auditService,
    IMessageService messageService,
    UserManager<ApplicationUser> userManager) : Controller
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

        // Phase 7.1.1 §مرحلهٔ ۲: جلوگیری از تکرار — برای نوع «دانش‌آموز جدید»، دانش‌آموز موجود با همین کد ملی
        if (model.ApplicationType == AdmissionApplicationType.NewStudent && !string.IsNullOrWhiteSpace(model.NationalId))
        {
            var duplicateStudent = await db.Students.AsNoTracking()
                .AnyAsync(s => s.SchoolId == SchoolId.Value && s.NationalId == model.NationalId.Trim());
            if (duplicateStudent)
            {
                ModelState.AddModelError(nameof(model.NationalId),
                    "دانش‌آموزی با این کد ملی پیش‌تر در این مدرسه ثبت‌نام شده است. اگر دانش‌آموز فعلی مدرسه است، نوع «ثبت‌نام مجدد» و در صورت انتقال از مدرسهٔ دیگر، نوع «دانش‌آموز انتقالی» را انتخاب کنید.");
                return await FormWithErrorAsync(model);
            }
        }

        var request = new AdmissionRequest
        {
            SchoolId = SchoolId.Value,
            AcademicYearId = model.AcademicYearId ?? throw new InvalidOperationException("سال تحصیلی فعال تعریف نشده است."),
            ApplicantFirstName = model.ApplicantFirstName.Trim(),
            ApplicantLastName = model.ApplicantLastName.Trim(),
            NationalId = model.NationalId?.Trim(),
            BirthDate = birth,
            Gender = model.Gender,
            GuardianRelationship = model.GuardianRelationship,
            GuardianFullName = model.GuardianFullName.Trim(),
            GuardianMobile = model.GuardianMobile.Trim(),
            DesiredGrade = model.DesiredGrade,
            Notes = model.Notes?.Trim(),
            ApplicationType = model.ApplicationType,
            PreviousSchoolName = model.PreviousSchoolName?.Trim(),
            HowHeardAboutSchool = model.HowHeardAboutSchool?.Trim(),
            InternalNote = model.InternalNote?.Trim(),
            Status = AdmissionStatus.Draft,
            StatusChangedAt = DateTime.UtcNow,
            StatusChangedBy = Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var actorId) ? actorId : null,
        };
        db.AdmissionRequests.Add(request);
        await db.SaveChangesAsync();

        await auditService.LogAsync(nameof(AdmissionRequest), request.Id.ToString(), AuditAction.Create,
            summaryFa: $"درخواست پذیرش «{request.ApplicantFirstName} {request.ApplicantLastName}» ایجاد شد.");
        TempData["Success"] = "درخواست ثبت شد. برای ارسال به صف بررسی، آن را ارسال کنید.";
        return RedirectToAction(nameof(Details), new { id = request.Id });
    }

    [HttpGet]
    [HasPermission(Permissions.AdmissionView)]
    public async Task<IActionResult> Details(Guid id)
    {
        var request = await db.AdmissionRequests
            .Include(a => a.AcademicYear)
            .Include(a => a.AssignedClassroom)
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == id);
        if (request is null) return NotFound();

        var history = await db.AuditLogs.AsNoTracking()
            .Where(a => a.EntityType == nameof(AdmissionRequest) && a.EntityId == id.ToString())
            .OrderByDescending(a => a.OccurredAt).Take(30)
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
        };
        return View(model);
    }

    /// <summary>
    /// اجرای گذار گردش کار با اعتبارسنجی قوانین کسب‌وکار،
    /// ثبت Audit، و اعلان به مسئول مربوط (بندهای 04 و 12.04).
    /// </summary>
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

        var from = request.Status;
        request.Status = to;
        request.StatusChangedAt = DateTime.UtcNow;
        request.StatusChangedBy = Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var uid) ? uid : null;
        if (to == AdmissionStatus.Enrolled)
            request.AssignedClassroomId = classroomId;

        // ثبت‌نام نهایی: ایجاد پرونده دانش‌آموز و والد
        if (to == AdmissionStatus.Enrolled)
        {
            var maxFile = await db.Students
                .Where(s => s.SchoolId == request.SchoolId)
                .Select(s => s.FileNumber).OrderByDescending(f => f).FirstOrDefaultAsync();
            var nextNumber = int.TryParse(maxFile?.TrimStart('S'), out var n) ? n + 1 : 1001;

            var guardian = new Guardian
            {
                SchoolId = request.SchoolId,
                FirstName = request.GuardianFullName.Contains(' ') ? request.GuardianFullName.Split(' ')[0] : request.GuardianFullName,
                LastName = request.GuardianFullName.Contains(' ') ? request.GuardianFullName.Split(' ')[^1] : string.Empty,
                Mobile = request.GuardianMobile,
                IsActive = true,
            };
            db.Guardians.Add(guardian);

            var student = new Student
            {
                SchoolId = request.SchoolId,
                FileNumber = $"S{nextNumber}",
                FirstName = request.ApplicantFirstName,
                LastName = request.ApplicantLastName,
                NationalId = request.NationalId,
                BirthDate = request.BirthDate,
                Gender = request.Gender,
                Status = StudentStatus.Active,
                AcademicYearId = request.AcademicYearId,
                ClassroomId = classroomId,
            };
            db.Students.Add(student);
            await db.SaveChangesAsync();

            db.StudentGuardians.Add(new StudentGuardian
            {
                SchoolId = request.SchoolId,
                StudentId = student.Id,
                GuardianId = guardian.Id,
                Relationship = request.GuardianRelationship,
                IsPrimary = true,
            });
            request.StudentId = student.Id;
        }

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

    // ===== Phase 7.1 §3: کمکی‌های نمایشی شبکه پذیرش =====
    private static string InitialsOf(string first, string last)
    {
        var f = (first ?? string.Empty).Trim();
        var l = (last ?? string.Empty).Trim();
        if (f.Length > 0) return f.Substring(0, 1);
        if (l.Length > 0) return l.Substring(0, 1);
        return "؟";
    }

    private static readonly string[] GradeNamesFa =
        ["اول", "دوم", "سوم", "چهارم", "پنجم", "ششم", "هفتم", "هشتم", "نهم", "دهم", "یازدهم", "دوازدهم"];

    private static string GradeFa(int grade) =>
        grade is >= 1 and <= 12 ? "پایه " + GradeNamesFa[grade - 1] : "پایه " + grade;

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
        return View("Wizard", fresh);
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

        // Phase 7.1.1 §مرحلهٔ ۴: پیش‌نمایش چک‌لیست مدارک از انواع مدرک تعریف‌شدهٔ مدرسه (زیرسیستم مشترک مدارک)
        var docTypes = await db.DocumentTypes.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.SchoolId == sid && !t.IsDeleted)
            .OrderByDescending(t => t.IsDefaultRequired).ThenBy(t => t.Name)
            .Select(t => new { t.Name, t.Category, t.IsDefaultRequired })
            .ToListAsync();
        model.DocumentChecklist = docTypes
            .Select(t => new AdmissionDocChecklistItem { Name = t.Name, CategoryFa = DocumentRules.ToFa(t.Category), IsRequired = t.IsDefaultRequired })
            .ToList();
        return model;
    }
}