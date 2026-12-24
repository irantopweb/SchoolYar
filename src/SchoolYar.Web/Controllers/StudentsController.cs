using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Domain.Services;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Services;
using SchoolYar.Web.Security;
using SchoolYar.Web.ViewModels;

namespace SchoolYar.Web.Controllers;

[Authorize]
public class StudentsController(
    SchoolYarDbContext db,
    IAuditService auditService,
    IImageService imageService,
    IFileStorage fileStorage,
    IPermissionEvaluator permissionEvaluator,
    SchoolYar.Infrastructure.Services.IAcademicEvaluationService evaluation) : Controller
{
    /// <summary>آیا کاربر مجوز مشاهده اطلاعات حساس (کد ملی/تماس والدین) را دارد؟ (Phase 6)</summary>
    private async Task<bool> CanViewSensitiveAsync()
    {
        var uid = UserId;
        if (uid is null) return false;
        var role = User.FindFirst("active_role")?.Value ?? "";
        var perms = await permissionEvaluator.GetEffectivePermissionsAsync(uid.Value, role);
        return perms.Contains("*") || perms.Contains(Permissions.StudentSensitiveView) || perms.Contains(Permissions.GuardianView);
    }
    private static readonly Dictionary<string, string> SortableColumns = new()
    {
        ["fileNumber"] = "FileNumber",
        ["name"] = "LastName",
        ["birthDate"] = "BirthDate",
        ["status"] = "Status",
    };

    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    private Guid? UserId =>
        Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    // ---------- فهرست: جستجو، مرتب‌سازی، صفحه‌بندی در دیتابیس (بند 08) ----------
    [HttpGet]
    [HasPermission(Permissions.StudentView)]
    public async Task<IActionResult> Index(
        string? search, string? sortBy, bool sortDesc = false,
        int page = 1, int pageSize = 25, string? status = null,
        Guid? yearId = null, int? grade = null, Guid? classroomId = null,
        string? gender = null, string? fileComplete = null)
    {
        pageSize = PagedListViewModel<StudentListRow>.AllowedPageSizes.Contains(pageSize) ? pageSize : 25;
        page = Math.Max(1, page);

        var query = db.Students.AsNoTracking().AsQueryable();

        // جست‌وجوی نرمال‌شده (ارقام فارسی/عربی + شکل حروف) — نام، نام خانوادگی، شماره پرونده، کد ملی
        var normalized = PersianSearchNormalizer.Normalize(search ?? string.Empty);
        if (!string.IsNullOrWhiteSpace(normalized))
        {
            var s = normalized;
            if (await CanViewSensitiveAsync())
                // کاربران مجاز: جست‌وجو در شماره تماس والدین/سرپرستان نیز انجام می‌شود.
                query = query.Where(x =>
                    x.FirstName.Contains(s) || x.LastName.Contains(s) ||
                    x.FileNumber.Contains(s) || (x.NationalId != null && x.NationalId.Contains(s)) ||
                    x.GuardianLinks.Any(l => !l.IsDeleted && l.Guardian.Mobile.Contains(s)));
            else
                query = query.Where(x =>
                    x.FirstName.Contains(s) || x.LastName.Contains(s) ||
                    x.FileNumber.Contains(s) || (x.NationalId != null && x.NationalId.Contains(s)));
        }

        // فیلترهای پیشرفته
        if (yearId is Guid yid) query = query.Where(x => x.AcademicYearId == yid);
        if (grade is int gl) query = query.Where(x => x.Classroom != null && x.Classroom.GradeLevel == gl);
        if (classroomId is Guid cid) query = query.Where(x => x.ClassroomId == cid);
        if (!string.IsNullOrWhiteSpace(gender) && Enum.TryParse<Gender>(gender, out var genderEnum))
            query = query.Where(x => x.Gender == genderEnum);
        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<StudentStatus>(status, out var statusEnum))
            query = query.Where(x => x.Status == statusEnum);
        // فیلتر کامل/ناقص بودن پرونده (نماینده: فیلدهای کلیدی خالی)
        if (fileComplete == "incomplete")
            query = query.Where(x => x.NationalId == null || x.PhotoPath == null || x.Address == null || (x.HomePhone == null && x.Mobile == null));
        else if (fileComplete == "complete")
            query = query.Where(x => x.NationalId != null && x.PhotoPath != null && x.Address != null && (x.HomePhone != null || x.Mobile != null));

        // شاخص‌های بالای صفحه — یک کوئری تجمیعی (بدون N+1)
        var kpi = await db.Students.AsNoTracking().AsQueryable()
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Active = g.Count(x => x.Status == StudentStatus.Active),
                IncompleteRegistration = g.Count(x => x.Status == StudentStatus.Pending),
                IncompleteFile = g.Count(x => x.NationalId == null || x.PhotoPath == null || x.Address == null
                    || (x.HomePhone == null && x.Mobile == null)),
            })
            .FirstOrDefaultAsync();

        if (SortableColumns.TryGetValue(sortBy ?? "", out var column))
        {
            query = column switch
            {
                "LastName" => sortDesc ? query.OrderByDescending(x => x.LastName).ThenBy(x => x.FirstName)
                                       : query.OrderBy(x => x.LastName).ThenBy(x => x.FirstName),
                "BirthDate" => sortDesc ? query.OrderByDescending(x => x.BirthDate) : query.OrderBy(x => x.BirthDate),
                "Status" => sortDesc ? query.OrderByDescending(x => x.Status) : query.OrderBy(x => x.Status),
                _ => sortDesc ? query.OrderByDescending(x => x.FileNumber) : query.OrderBy(x => x.FileNumber),
            };
        }
        else
        {
            query = query.OrderBy(x => x.FileNumber);
        }

        var total = await query.CountAsync();
        var entities = await query
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.FileNumber,
                x.FirstName,
                x.LastName,
                x.NationalId,
                x.BirthDate,
                x.Gender,
                x.Status,
                x.PhotoPath,
                ClassName = x.Classroom != null ? x.Classroom.Name : null,
                GradeLevel = x.Classroom != null ? x.Classroom.GradeLevel : 0,
                FileIncomplete = x.NationalId == null || x.PhotoPath == null || x.Address == null
                    || (x.HomePhone == null && x.Mobile == null),
            })
            .ToListAsync();
        var items = entities.Select(x => new StudentListRow
        {
            Id = x.Id,
            FileNumber = x.FileNumber,
            FullName = x.FirstName + " " + x.LastName,
            NationalId = x.NationalId,
            BirthDateJalali = PersianDateHelper.ToJalaliString(x.BirthDate),
            GenderFa = x.Gender == Gender.Male ? "پسر" : "دختر",
            StatusFa = StatusFa(x.Status),
            ClassName = x.ClassName,
            PhotoPath = x.PhotoPath,
            GradeLevel = x.GradeLevel,
            GradeName = GradeNameFa(x.GradeLevel),
            FileIncomplete = x.FileIncomplete,
        }).ToList();

        var model = new PagedListViewModel<StudentListRow> { Items = items, TotalCount = total, Page = page, PageSize = pageSize };
        ViewData["Query"] = new ListQueryParameters
        {
            Search = search, SortBy = sortBy ?? "", SortDescending = sortDesc,
            Page = page, PageSize = pageSize, Status = status,
            YearId = yearId?.ToString(), Grade = grade?.ToString(), ClassroomId = classroomId?.ToString(),
            Gender = gender, FileComplete = fileComplete,
        };
        ViewData["StatusOptions"] = Enum.GetValues<StudentStatus>()
            .Select(s => new SelectListItem(StatusFa(s), s.ToString(), s.ToString() == status));
        ViewData["KpiTotal"] = kpi?.Total ?? 0;
        ViewData["KpiActive"] = kpi?.Active ?? 0;
        ViewData["KpiIncompleteReg"] = kpi?.IncompleteRegistration ?? 0;
        ViewData["KpiIncompleteFile"] = kpi?.IncompleteFile ?? 0;
        ViewData["CanSensitive"] = await CanViewSensitiveAsync();

        // گزینه‌های فیلتر: سال‌های تحصیلی و کلاس‌های فعال (با پایه)
        var sid = SchoolId;
        ViewData["YearOptions"] = sid is Guid s2
            ? await db.AcademicYears.AsNoTracking()
                .Where(y => y.SchoolId == s2 && !y.IsDeleted)
                .OrderByDescending(y => y.StartJalaliYear)
                .Select(y => new { y.Id, y.Title, y.IsCurrent })
                .ToListAsync()
            : new List<object>();
        ViewData["ClassOptions"] = await db.Classrooms.AsNoTracking()
            .Where(c => c.IsActive && !c.IsDeleted)
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name)
            .Select(c => new { c.Id, c.Name, c.GradeLevel })
            .ToListAsync();
        return View(model);
    }

    /// <summary>نام فارسی پایه (Phase 6).</summary>
    private static string GradeNameFa(int grade) => grade switch
    {
        7 => "هفتم", 8 => "هشتم", 9 => "نهم", 10 => "دهم", 11 => "یازدهم", 12 => "دوازدهم",
        _ => grade > 0 ? $"پایه {grade}" : "—",
    };

    /// <summary>نام ماه شمسی (Phase 6 — نمودار روند نمرات). ماه ۱=مهر … ۱۲=شهریور.</summary>
    private static string PersianMonthFa(int jalaliMonth) => jalaliMonth switch
    {
        1 => "مهر", 2 => "آبان", 3 => "آذر", 4 => "دی", 5 => "بهمن", 6 => "اسفند",
        7 => "فروردین", 8 => "اردیبهشت", 9 => "خرداد", 10 => "تیر", 11 => "مرداد", 12 => "شهریور",
        _ => $"ماه {jalaliMonth}",
    };

    // ---------- خروجی Excel با مجوز جداگانه (بند 08.10) ----------
    [HttpGet]
    [HasPermission(Permissions.StudentExport)]
    public async Task<IActionResult> Export(string? search, string? status)
    {
        var query = db.Students.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            query = query.Where(x => x.FirstName.Contains(s) || x.LastName.Contains(s) || x.FileNumber.Contains(s));
        }
        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<StudentStatus>(status, out var statusEnum))
            query = query.Where(x => x.Status == statusEnum);

        var rows = await query.OrderByDescending(x => x.FileNumber).Take(10000).ToListAsync();
        var bytes = ExcelExporter.Export(rows,
        [
            new ExcelColumn("شماره پرونده", x => ((Student)x).FileNumber),
            new ExcelColumn("نام و نام خانوادگی", x => ((Student)x).FirstName + " " + ((Student)x).LastName),
            new ExcelColumn("کد ملی", x => ((Student)x).NationalId),
            new ExcelColumn("تاریخ تولد", x => PersianDateHelper.ToJalaliString(((Student)x).BirthDate)),
            new ExcelColumn("جنسیت", x => ((Student)x).Gender == Gender.Male ? "پسر" : "دختر"),
            new ExcelColumn("وضعیت", x => StatusFa(((Student)x).Status)),
            new ExcelColumn("کلاس", x => ((Student)x).Classroom?.Name),
        ], "دانش‌آموزان");

        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"danesh-amoozan-{DateTime.UtcNow:yyyyMMdd-HHmm}.xlsx");
    }

    // ---------- فرم ایجاد ----------
    [HttpGet]
    [HasPermission(Permissions.StudentCreate)]
    public async Task<IActionResult> Create() => View("Form", await BuildFormModelAsync(null));

    [HttpPost]
    [HasPermission(Permissions.StudentCreate)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(StudentFormViewModel model)
    {
        if (SchoolId is null)
        {
            ModelState.AddModelError(string.Empty, "این کاربر به مدرسه‌ای متصل نیست.");
            return await FormWithErrorAsync(model);
        }

        if (!TryParseBirthDate(model, out var birthUtc))
        {
            ModelState.AddModelError(nameof(model.BirthDateJalali), "تاریخ تولد شمسی معتبر نیست. مثال: 1404-05-10");
            return await FormWithErrorAsync(model);
        }

        var sid = SchoolId.Value;
        if (await db.Students.AnyAsync(x => x.SchoolId == sid && x.FileNumber == model.FileNumber.Trim()))
        {
            ModelState.AddModelError(nameof(model.FileNumber), "شماره پرونده تکراری است.");
            return await FormWithErrorAsync(model);
        }

        var student = new Student
        {
            SchoolId = sid,
            FileNumber = model.FileNumber.Trim(),
            FirstName = model.FirstName.Trim(),
            LastName = model.LastName.Trim(),
            NationalId = model.NationalId?.Trim(),
            BirthDate = birthUtc,
            Gender = model.Gender,
            BirthPlace = model.BirthPlace?.Trim(),
            Address = model.Address?.Trim(),
            AcademicYearId = model.AcademicYearId,
            ClassroomId = model.ClassroomId,
            Status = model.Status,
            FatherName = model.FatherName?.Trim(),
            MotherName = model.MotherName?.Trim(),
            BirthCertificateNumber = model.BirthCertificateNumber?.Trim(),
            BirthCertificateIssuingPlace = model.BirthCertificateIssuingPlace?.Trim(),
            Citizenship = string.IsNullOrWhiteSpace(model.Citizenship) ? "ایران" : model.Citizenship.Trim(),
            ForeignIdNumber = model.ForeignIdNumber?.Trim(),
            HomePhone = model.HomePhone?.Trim(),
            Mobile = model.Mobile?.Trim(),
            PostalCode = model.PostalCode?.Trim(),
            Province = model.Province?.Trim(),
            City = model.City?.Trim(),
            EmergencyContactName = model.EmergencyContactName?.Trim(),
            EmergencyContactPhone = model.EmergencyContactPhone?.Trim(),
            EmergencyContactRelationship = model.EmergencyContactRelationship?.Trim(),
            PreviousSchool = model.PreviousSchool?.Trim(),
            Notes = model.Notes?.Trim(),
        };
        if (PersianDateHelper.TryParseJalali(model.EnrollmentDateJalali, out var enrollDay))
            student.EnrollmentDate = enrollDay;
        db.Students.Add(student);
        await db.SaveChangesAsync();

        // تصویر فرم (ویجت برش): پردازش و ذخیرهٔ امن + حذف تصویر قدیمی
        await ApplyPhotoAsync(student, model.PhotoDataUrl, model.RemovePhoto);

        // اولین سابقهٔ ثبت‌نام (تاریخچهٔ تحصیلی)
        if (student.AcademicYearId is Guid enrollYear)
        {
            var cls = student.ClassroomId is Guid crId
                ? await db.Classrooms.IgnoreQueryFilters().FirstOrDefaultAsync(c => c.Id == crId)
                : null;
            db.StudentEnrollments.Add(new StudentEnrollment
            {
                SchoolId = sid,
                StudentId = student.Id,
                AcademicYearId = enrollYear,
                ClassroomId = cls?.Id,
                GradeLevel = cls?.GradeLevel,
                EnrollmentDate = student.EnrollmentDate ?? PersianDateHelper.TodayInTimeZone(),
                Status = EnrollmentStatus.Active,
                IsCurrent = true,
            });
            await db.SaveChangesAsync();
        }

        await auditService.LogAsync(nameof(Student), student.Id.ToString(), AuditAction.Create,
            summaryFa: $"دانش‌آموز «{student.FirstName} {student.LastName}» با پرونده {student.FileNumber} ایجاد شد.");
        TempData["Success"] = "دانش‌آموز با موفقیت ثبت شد.";
        return RedirectToAction(nameof(Details), new { id = student.Id });
    }

    // ---------- فرم ویرایش با کنترل هم‌زمانی ----------
    [HttpGet]
    [HasPermission(Permissions.StudentEdit)]
    public async Task<IActionResult> Edit(Guid id)
    {
        var student = await db.Students.FirstOrDefaultAsync(x => x.Id == id);
        if (student is null) return NotFound();
        var model = await BuildFormModelAsync(student);
        model.Id = student.Id;
        model.RowVersionToken = Convert.ToBase64String(student.RowVersion ?? []);
        return View("Form", model);
    }

    [HttpPost]
    [HasPermission(Permissions.StudentEdit)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, StudentFormViewModel model)
    {
        if (id != model.Id) return NotFound();
        if (!TryParseBirthDate(model, out var birthUtc))
        {
            ModelState.AddModelError(nameof(model.BirthDateJalali), "تاریخ تولد شمسی معتبر نیست.");
            return await FormWithErrorAsync(model, id);
        }

        var student = await db.Students.FirstOrDefaultAsync(x => x.Id == id);
        if (student is null) return NotFound();

        var before = Snapshot(student);

        if (await db.Students.AnyAsync(x => x.SchoolId == student.SchoolId && x.FileNumber == model.FileNumber.Trim() && x.Id != id))
        {
            ModelState.AddModelError(nameof(model.FileNumber), "شماره پرونده تکراری است.");
            return await FormWithErrorAsync(model, id);
        }

        var oldYear = student.AcademicYearId;
        var oldClassroom = student.ClassroomId;
        student.FileNumber = model.FileNumber.Trim();
        student.FirstName = model.FirstName.Trim();
        student.LastName = model.LastName.Trim();
        student.NationalId = model.NationalId?.Trim();
        student.BirthDate = birthUtc;
        student.Gender = model.Gender;
        student.BirthPlace = model.BirthPlace?.Trim();
        student.Address = model.Address?.Trim();
        student.AcademicYearId = model.AcademicYearId;
        student.ClassroomId = model.ClassroomId;
        student.FatherName = model.FatherName?.Trim();
        student.MotherName = model.MotherName?.Trim();
        student.BirthCertificateNumber = model.BirthCertificateNumber?.Trim();
        student.BirthCertificateIssuingPlace = model.BirthCertificateIssuingPlace?.Trim();
        student.Citizenship = string.IsNullOrWhiteSpace(model.Citizenship) ? "ایران" : model.Citizenship.Trim();
        student.ForeignIdNumber = model.ForeignIdNumber?.Trim();
        student.HomePhone = model.HomePhone?.Trim();
        student.Mobile = model.Mobile?.Trim();
        student.PostalCode = model.PostalCode?.Trim();
        student.Province = model.Province?.Trim();
        student.City = model.City?.Trim();
        student.EmergencyContactName = model.EmergencyContactName?.Trim();
        student.EmergencyContactPhone = model.EmergencyContactPhone?.Trim();
        student.EmergencyContactRelationship = model.EmergencyContactRelationship?.Trim();
        student.PreviousSchool = model.PreviousSchool?.Trim();
        student.Notes = model.Notes?.Trim();
        if (PersianDateHelper.TryParseJalali(model.EnrollmentDateJalali, out var enrollDay2))
            student.EnrollmentDate = enrollDay2;

        var oldStatus = student.Status;
        student.Status = model.Status;

        await db.SaveChangesAsync();

        // تصویر: تعویض/حذف/حفظ (ویرایش سایر اطلاعات تصویر را حفظ می‌کند)
        await ApplyPhotoAsync(student, model.PhotoDataUrl, model.RemovePhoto);

        // تاریخچهٔ ثبت‌نام: تغییر سال/کلاس → بستن رکورد جاری + رکورد جدید
        if ((oldYear != student.AcademicYearId || oldClassroom != student.ClassroomId)
            && student.AcademicYearId is Guid newYear)
        {
            var current = await db.StudentEnrollments.IgnoreQueryFilters()
                .FirstOrDefaultAsync(e => e.StudentId == id && e.IsCurrent && !e.IsDeleted);
            if (current is not null)
            {
                current.IsCurrent = false;
                current.LeaveDate = PersianDateHelper.TodayInTimeZone();
                current.ReasonFa = oldClassroom != student.ClassroomId && oldYear == student.AcademicYearId
                    ? "تغییر کلاس در همان سال" : "تغییر سال تحصیلی/کلاس";
                if (oldClassroom != student.ClassroomId && oldYear != student.AcademicYearId)
                    current.Status = EnrollmentStatus.Transferred;
            }
            var cls = student.ClassroomId is Guid c2
                ? await db.Classrooms.IgnoreQueryFilters().FirstOrDefaultAsync(c => c.Id == c2)
                : null;
            db.StudentEnrollments.Add(new StudentEnrollment
            {
                SchoolId = student.SchoolId, StudentId = id, AcademicYearId = newYear,
                ClassroomId = cls?.Id, GradeLevel = cls?.GradeLevel,
                EnrollmentDate = PersianDateHelper.TodayInTimeZone(),
                Status = EnrollmentStatus.Active, IsCurrent = true,
                ReasonFa = "ثبت از فرم ویرایش",
            });
            await db.SaveChangesAsync();
        }

        var changes = AuditService.Diff(before, Snapshot(student));
        await auditService.LogAsync(nameof(Student), id.ToString(), AuditAction.Update, changes,
            summaryFa: "اطلاعات دانش‌آموز ویرایش شد.");

        if (oldStatus != student.Status)
            await auditService.LogStatusChangeAsync(nameof(Student), id.ToString(), StatusFa(oldStatus), StatusFa(student.Status));

        TempData["Success"] = "تغییرات دانش‌آموز ذخیره شد.";
        return RedirectToAction(nameof(Details), new { id });
    }

    // ---------- جزئیات با تاریخچه تغییرات (بند 10) ----------
    [HttpGet]
    [HasPermission(Permissions.StudentView)]
    public async Task<IActionResult> Details(Guid id)
    {
        var student = await db.Students
            .Include(x => x.GuardianLinks).ThenInclude(l => l.Guardian)
            .Include(x => x.Classroom)
            .Include(x => x.AcademicYear)
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id);
        if (student is null) return NotFound();

        var history = await db.AuditLogs.AsNoTracking()
            .Where(a => a.EntityType == nameof(Student) && a.EntityId == id.ToString())
            .OrderByDescending(a => a.OccurredAt)
            .Take(50)
            .ToListAsync();

        var model = new StudentDetailViewModel
        {
            Student = student,
            Guardians = student.GuardianLinks.Select(l => (l.Guardian, l.Relationship, l.IsPrimary)).ToList(),
            AuditHistory = history,
            RowVersionToken = string.Empty,
        };

        // ---------- Phase 3.1: آمار نمای کلی و درصد تکمیل پرونده ----------
        var primaryGuardian = student.GuardianLinks
            .OrderByDescending(l => l.IsPrimary).ThenBy(l => l.ContactPriority)
            .Select(l => l.Guardian).FirstOrDefault();
        var hasEnrollHistory = await db.StudentEnrollments.AnyAsync(e => e.StudentId == id);
        // Phase 6.2 §5: درصد تکمیل و ریزه‌کاری آن از یک منبع مشترک (ComputeBreakdown) محاسبه می‌شوند
        var completionItems = ProfileCompleteness.ComputeBreakdown(
            student.FirstName, student.LastName, student.FileNumber,
            student.NationalId, student.BirthDate, (int)student.Gender,
            student.FatherName, student.BirthCertificateNumber,
            student.Address, student.HomePhone ?? student.Mobile,
            primaryGuardian is null ? null : primaryGuardian.FirstName + " " + primaryGuardian.LastName,
            student.Province, student.City,
            student.EnrollmentDate is not null ? "" : null,
            !string.IsNullOrEmpty(student.PhotoPath),
            hasEnrollHistory);
        int compTotal = completionItems.Sum(i => i.Weight);
        int compFilled = completionItems.Where(i => i.Filled).Sum(i => i.Weight);
        ViewData["Completion"] = compTotal == 0 ? 0 : (int)Math.Round(compFilled * 100.0 / compTotal);
        ViewData["CompletionItems"] = completionItems;

        // Phase 6.2 §5: خلاصه وضعیت مدارک برای مودال تکمیل پرونده (الزامی/دریافت‌نشده و وضعیت بررسی)
        var reqDocTypeIds = await db.DocumentTypes.IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.SchoolId == student.SchoolId && !t.IsDeleted && t.IsDefaultRequired)
            .Select(t => t.Id).ToListAsync();
        var stuDocStates = await db.Documents.IgnoreQueryFilters().AsNoTracking()
            .Where(d => d.OwnerType == DocumentOwnerType.Student && d.OwnerId == id && !d.IsDeleted)
            .Select(d => new { d.DocumentTypeId, d.ValidationStatus }).ToListAsync();
        ViewData["DocSummary"] = new DocSummaryRow
        {
            RequiredTotal = reqDocTypeIds.Count,
            RequiredReceived = reqDocTypeIds.Count(t => stuDocStates.Any(d => d.DocumentTypeId == t)),
            PendingReview = stuDocStates.Count(d => d.ValidationStatus == DocumentValidationStatus.Pending),
            Exempt = stuDocStates.Count(d => d.ValidationStatus == DocumentValidationStatus.Exempt),
            Rejected = stuDocStates.Count(d => d.ValidationStatus == DocumentValidationStatus.Rejected),
        };

        // ---------- Phase 6: معدل از سرویس محاسبه کارنامه + روند نمرات + آخرین نمرات ----------
        var sidForEval = SchoolId ?? student.SchoolId;
        // Phase 7.1 §0-3: سال نمایشی از منبع مشترک AcademicYearContext (کوکی کاربر ← در غیر این صورت سال جاری مدرسه)
        // تا پرونده، کارنامه و سربرگ همواره یک سال را نشان دهند و معدل سال قبل جای سال انتخاب‌شده را نگیرد.
        var displayYearId = await SchoolYar.Web.Services.AcademicYearContext.ResolveDisplayYearAsync(Request.Cookies, sidForEval, db);
        var evaluationResult = await evaluation.EvaluateAsync(id, sidForEval, displayYearId ?? student.AcademicYearId);
        ViewData["Gpa"] = evaluationResult.Gpa;              // double? — null یعنی «محاسبه نشده»
        ViewData["GpaReasonFa"] = evaluationResult.ReasonFa;
        ViewData["HasValidScores"] = evaluationResult.HasValidScores;
        ViewData["EvalYearTitle"] = evaluationResult.YearTitle;
        ViewData["EvalYearId"] = evaluationResult.YearId;

        // Phase 6.1 §2: نمراتِ «آخرین نمرات» و «روند» دقیقاً برای همان سال تحصیلیِ معدل فیلتر می‌شوند
        // تا پروفایل با کارنامهٔ رسمی هم‌راستا باشد (منبع واحد: AcademicEvaluationService). سال قبلی
        // هرگز بی‌اطلاع کاربر جای سال جاری نمی‌نشیند؛ عنوان سال صریحاً نمایش داده می‌شود.
        var evalYearId = evaluationResult.YearId;
        var scoreQuery = db.Scores.IgnoreQueryFilters().AsNoTracking()
            .Where(sc => sc.StudentId == id && !sc.IsDeleted && !sc.Exam.IsDeleted)
            .Join(db.Exams.IgnoreQueryFilters().AsNoTracking(), sc => sc.ExamId, e => e.Id, (sc, e) => new
            {
                sc.ScoreValue,
                e.MaxScore,
                e.Date,
                Subject = e.Subject,
                e.Title,
                e.Type,
                sc.Comment,
                e.AcademicYearId,
            });
        if (evalYearId is Guid evalYear)
            scoreQuery = scoreQuery.Where(x => x.AcademicYearId == evalYear);
        var scoreRows = await scoreQuery.ToListAsync();

        ViewData["LatestGrades"] = scoreRows
            .OrderByDescending(x => x.Date)
            .Take(8)
            .Select(x => new LatestGradeRow(
                x.Subject,
                x.Title,
                Exam.ToFa(x.Type),
                x.ScoreValue,
                x.MaxScore,
                PersianDateHelper.ToJalaliString(x.Date),
                x.Comment))
            .ToList();

        // روند نمرات: میانگین درصد در هر ماه شمسی (به‌ترتیب ماه‌های شمسی؛ ماه بدون نمره حذف می‌شود)
        var jalaliOrder = new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 }; // مهر..شهریور
        var byMonth = scoreRows
            .GroupBy(x => { var jy = PersianDateHelper.ToJalaliString(x.Date); return jy.Length >= 7 ? int.TryParse(jy.Substring(5, 2), out var m) ? m : 0 : 0; })
            .Where(g => g.Key > 0)
            .ToDictionary(g => g.Key, g => Math.Round(g.Average(x => GradingRules.Percentage(x.ScoreValue, x.MaxScore)), 1));
        ViewData["GradeTrend"] = jalaliOrder
            .Where(m => byMonth.ContainsKey(m))
            .Select(m => new GradeTrendPoint(m, PersianMonthFa(m), byMonth[m]))
            .ToList();

        var attStatuses = await db.AttendanceRecords.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.StudentId == id).Select(a => a.Status).ToListAsync();
        ViewData["AttendanceRate"] = AttendanceRules.ComputeAttendanceRate(attStatuses);
        ViewData["AttendanceTotal"] = attStatuses.Count;

        ViewData["PendingHomework"] = await db.HomeworkSubmissions.IgnoreQueryFilters().AsNoTracking()
            .CountAsync(s => s.StudentId == id
                && (s.Status == SubmissionStatus.NotSubmitted || s.Status == SubmissionStatus.Draft
                    || s.Status == SubmissionStatus.Late || s.Status == SubmissionStatus.ReturnedForRevision));

        ViewData["VirtualUpcoming"] = await db.VirtualClassSessions.IgnoreQueryFilters().AsNoTracking()
            .CountAsync(v => v.ClassroomId == student.ClassroomId
                && (v.Status == VirtualSessionStatus.Scheduled || v.Status == VirtualSessionStatus.WaitingForTeacher)
                && v.ScheduledStartUtc >= DateTime.UtcNow.AddHours(-2));

        // ---------- Phase 6: تکالیف باز/معوق، مانده شهریه و تایم‌لاین فعالیت‌ها ----------
        var nowUtc = DateTime.UtcNow;
        ViewData["OverdueHomework"] = await db.HomeworkSubmissions.IgnoreQueryFilters().AsNoTracking()
            .CountAsync(s => s.StudentId == id
                && (s.Status == SubmissionStatus.NotSubmitted || s.Status == SubmissionStatus.Draft
                    || s.Status == SubmissionStatus.Late || s.Status == SubmissionStatus.ReturnedForRevision)
                && s.Homework.DueAtUtc != null && s.Homework.DueAtUtc < nowUtc && !s.Homework.IsDeleted);

        // مانده شهریه — فقط با مجوز مالی؛ مبنای معتبر: صورت‌حساب‌های صادرشده منهای پرداخت‌های ثبت‌شده.
        var canFinance = await CanViewFinanceAsync();
        ViewData["CanFinance"] = canFinance;
        if (canFinance)
        {
            var billed = await db.TuitionInvoices.IgnoreQueryFilters().AsNoTracking()
                .Where(i => i.StudentId == id && !i.IsDeleted
                    && i.Status != InvoiceStatus.Draft && i.Status != InvoiceStatus.Cancelled)
                .SumAsync(i => i.TotalAmount);
            var paid = await db.Payments.IgnoreQueryFilters().AsNoTracking()
                .Where(p => p.Invoice.StudentId == id && !p.IsDeleted)
                .SumAsync(p => p.Amount);
            ViewData["TuitionBalance"] = Math.Max(0m, billed - paid);
        }

        // تایم‌لاین واقعی فعالیت‌های اخیر (چند منبع) — حداکثر ۱۰ مورد، بدون اطلاعات حساس.
        var activities = new List<StudentActivityItem>();
        var recentScores = await db.Scores.IgnoreQueryFilters().AsNoTracking()
            .Where(sc => sc.StudentId == id && !sc.IsDeleted && !sc.Exam.IsDeleted)
            .Join(db.Exams.IgnoreQueryFilters().AsNoTracking(), sc => sc.ExamId, e => e.Id, (sc, e) => new { sc.Id, e.Title, e.Subject, e.Date, sc.ScoreValue, e.MaxScore })
            .OrderByDescending(x => x.Date).Take(4).ToListAsync();
        foreach (var s in recentScores)
            activities.Add(new StudentActivityItem("bi-pencil-square", "ثبت نمره", $"{s.Subject} — {s.Title}", s.Date, $"نمره: {s.ScoreValue} از {s.MaxScore}", "/Grading"));
        var recentSubs = await db.HomeworkSubmissions.IgnoreQueryFilters().AsNoTracking()
            .Where(h => h.StudentId == id && !h.IsDeleted && h.SubmittedAtUtc != null)
            .Join(db.Homeworks.IgnoreQueryFilters().AsNoTracking(), h => h.HomeworkId, hw => hw.Id, (h, hw) => new { h.SubmittedAtUtc, hw.Title, h.Status })
            .OrderByDescending(x => x.SubmittedAtUtc).Take(3).ToListAsync();
        foreach (var s in recentSubs)
            activities.Add(new StudentActivityItem("bi-journal-check", "تحویل تکلیف", s.Title, s.SubmittedAtUtc!.Value, SubmissionStatusFa(s.Status), "/Homework"));
        var recentAtt = await db.AttendanceRecords.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.StudentId == id && a.Status == AttendanceStatus.Absent)
            .OrderByDescending(a => a.Date).Take(3).Select(a => new { a.Date }).ToListAsync();
        foreach (var a in recentAtt)
            activities.Add(new StudentActivityItem("bi-person-x", "ثبت غیبت", "غیبت در مدرسه", a.Date, "—", "/Attendance/Report"));
        var recentPay = await db.Payments.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.Invoice.StudentId == id && !p.IsDeleted)
            .OrderByDescending(p => p.PaidAt).Take(3).Select(p => new { p.PaidAt, p.Amount }).ToListAsync();
        foreach (var p in recentPay)
            activities.Add(new StudentActivityItem("bi-cash-stack", "پرداخت شهریه", "پرداخت شهریه", p.PaidAt, $"{p.Amount:#,0} ریال", canFinance ? "/Finance" : "#"));
        if (student.EnrollmentDate is DateTime ed)
            activities.Add(new StudentActivityItem("bi-clipboard-check", "ثبت‌نام", "ثبت‌نام دانش‌آموز", ed, "شروع فعالیت", "/Students"));
        ViewData["Activities"] = activities
            .OrderByDescending(a => a.Date)
            .Take(10)
            .ToList();

        return View(model);
    }

    /// <summary>آیا کاربر مجوز مشاهده مالی را دارد؟ (Phase 6)</summary>
    private async Task<bool> CanViewFinanceAsync()
    {
        var uid = UserId;
        if (uid is null) return false;
        var role = User.FindFirst("active_role")?.Value ?? "";
        var perms = await permissionEvaluator.GetEffectivePermissionsAsync(uid.Value, role);
        return perms.Contains("*") || perms.Contains(Permissions.FinanceView);
    }

    /// <summary>مجوزهای مؤثر نقش فعال کاربر (Phase 6 — گیت‌های تب سلامت/انضباطی).</summary>
    private async Task<HashSet<string>> GetPermissionsAsync()
    {
        var uid = UserId;
        if (uid is null) return [];
        var role = User.FindFirst("active_role")?.Value ?? "";
        return await permissionEvaluator.GetEffectivePermissionsAsync(uid.Value, role);
    }

    private static string? TrimToNull(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static string SubmissionStatusFa(SubmissionStatus s) => s switch
    {
        SubmissionStatus.Submitted => "تحویل شده",
        SubmissionStatus.Late => "تحویل دیرهنگام",
        SubmissionStatus.Graded => "ارزشیابی شده",
        SubmissionStatus.ReturnedForRevision => "بازخورد برای اصلاح",
        _ => "در انتظار",
    };

    // ---------- حذف منطقی با تأیید دومرحله‌ای (بند 09.08) ----------
    [HttpPost]
    [HasPermission(Permissions.StudentDelete)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Deactivate(Guid id, string? confirmation)
    {
        if (confirmation != "تأیید")
        {
            TempData["Error"] = "برای حذف منطقی باید عبارت «تأیید» را وارد کنید.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var student = await db.Students.FirstOrDefaultAsync(x => x.Id == id);
        if (student is null) return NotFound();

        db.Students.Remove(student); // interceptor => حذف منطقی
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(Student), id.ToString(), AuditAction.SoftDelete,
            summaryFa: $"دانش‌آموز «{student.FirstName} {student.LastName}» غیرفعال (حذف منطقی) شد.");
        TempData["Success"] = "دانش‌آموز غیرفعال شد.";
        return RedirectToAction(nameof(Index));
    }

    // ---------- کمکی‌ها ----------
    private static bool TryParseBirthDate(StudentFormViewModel model, out DateTime birthDate)
    {
        // تاریخ تولد فقط شمسی وارد می‌شود؛ fallback میلادیِ عمومی حذف شده
        // چون رشتهٔ شمسی (مثل ۱۴۰۵/۰۹/۲۵) را به‌عنوان سال میلادی ۱۴۰۵ می‌پذیرفت.
        // خروج به‌صورت «روز تقویمی» است (نه UTC) تا با دادهٔ موجود، نمایش ToJalaliString و الگوی
        // EnrollmentDate سازگار باشد و باز کردن+ذخیرهٔ فرم بدون تغییر، تاریخ تولد را جابه‌جا نکند
        // (JalaliToUtc برای منطقهٔ ایران روز را یک روز جابه‌جا می‌کرد و با دادهٔ Seed ناسازگار بود).
        if (PersianDateHelper.TryParseJalali(model.BirthDateJalali, out var jalali))
        {
            birthDate = jalali.Date;
            return true;
        }
        birthDate = default;
        return false;
    }

    private async Task<IActionResult> FormWithErrorAsync(StudentFormViewModel model, Guid? keepId = null)
    {
        var fresh = await BuildFormModelAsync(null, keepId);
        fresh.Id = model.Id;
        fresh.FileNumber = model.FileNumber;
        fresh.FirstName = model.FirstName;
        fresh.LastName = model.LastName;
        fresh.NationalId = model.NationalId;
        fresh.BirthDateJalali = model.BirthDateJalali;
        fresh.Gender = model.Gender;
        fresh.BirthPlace = model.BirthPlace;
        fresh.Address = model.Address;
        fresh.AcademicYearId = model.AcademicYearId;
        fresh.ClassroomId = model.ClassroomId;
        fresh.Status = model.Status;
        fresh.FatherName = model.FatherName;
        fresh.MotherName = model.MotherName;
        fresh.BirthCertificateNumber = model.BirthCertificateNumber;
        fresh.BirthCertificateIssuingPlace = model.BirthCertificateIssuingPlace;
        fresh.Citizenship = model.Citizenship;
        fresh.ForeignIdNumber = model.ForeignIdNumber;
        fresh.HomePhone = model.HomePhone;
        fresh.Mobile = model.Mobile;
        fresh.PostalCode = model.PostalCode;
        fresh.Province = model.Province;
        fresh.City = model.City;
        fresh.EmergencyContactName = model.EmergencyContactName;
        fresh.EmergencyContactPhone = model.EmergencyContactPhone;
        fresh.EmergencyContactRelationship = model.EmergencyContactRelationship;
        fresh.Notes = model.Notes;
        fresh.EnrollmentDateJalali = model.EnrollmentDateJalali;
        fresh.PreviousSchool = model.PreviousSchool;
        fresh.HasPhoto = model.HasPhoto;
        fresh.GuardianSummary = model.GuardianSummary;
        fresh.DocumentCount = model.DocumentCount;
        fresh.RowVersionToken = model.RowVersionToken;
        return View("Form", fresh);
    }

    private async Task<StudentFormViewModel> BuildFormModelAsync(Student? student, Guid? keepId = null)
    {
        var sid = SchoolId;
        var model = new StudentFormViewModel();
        if (sid is null) return model;

        model.YearOptions = await db.AcademicYears
            .Where(y => y.SchoolId == sid)
            .OrderByDescending(y => y.StartJalaliYear)
            .Select(y => new SelectListItem(y.Title, y.Id.ToString(), y.IsCurrent))
            .ToListAsync();

        var currentYearValue = model.YearOptions.FirstOrDefault(y => y.Selected == true)?.Value;
        if (student?.AcademicYearId is Guid studentYear)
            model.AcademicYearId = studentYear;
        else if (Guid.TryParse(currentYearValue, out var parsedYear))
            model.AcademicYearId = parsedYear;

        // هم‌راستاسازی گزینهٔ انتخاب‌شدهٔ سال با مقدار مدل — رفع تداخل Selected=IsCurrent با asp-for
        // که در حالت ویرایش باعث «کلاس انتخاب‌نشده» می‌شد (سال اشتباه → فیلتر شدن کلاس دانش‌آموز)
        if (model.AcademicYearId is Guid selYear)
            foreach (var yOpt in model.YearOptions)
                yOpt.Selected = (yOpt.Value == selYear.ToString());

        var classroomQuery = db.Classrooms.Where(c => c.SchoolId == sid && c.IsActive);
        if (model.AcademicYearId is Guid ay)
            classroomQuery = classroomQuery.Where(c => c.AcademicYearId == ay);

        model.ClassroomOptions = await classroomQuery
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name)
            .Select(c => new SelectListItem(c.Name, c.Id.ToString()))
            .ToListAsync();

        model.StatusOptions = Enum.GetValues<StudentStatus>()
            .Select(s => new SelectListItem(StatusFa(s), s.ToString()))
            .ToList();

        if (student is not null)
        {
            model.AcademicYearId = student.AcademicYearId;
            model.ClassroomId = student.ClassroomId;
            model.Status = student.Status; // رفع ایراد TASK03: وضعیت جاری رکورد باید در فرم ویرایش بارگذاری شود؛ در غیر این صورت همیشه «در انتظار پذیرش» (مقدار پیش‌فرض) نشان داده می‌شد و ذخیرهٔ فرم بدون تغییر، وضعیت واقعی را خراب می‌کرد
            // بارگذاری اطلاعات هویتی (رفع ایراد TASK03: بدون این، فرم ویرایش هویت را خالی نشان می‌داد و ذخیره آن، اطلاعات هویتی و تاریخ تولد را بازنویسی/خطا می‌کرد)
            model.FileNumber = student.FileNumber;
            model.FirstName = student.FirstName;
            model.LastName = student.LastName;
            model.NationalId = student.NationalId;
            model.BirthDateJalali = student.BirthDate is DateTime bd ? PersianDateHelper.ToJalaliString(bd) : string.Empty;
            model.Gender = student.Gender;
            model.BirthPlace = student.BirthPlace;
            model.Address = student.Address;
            model.FatherName = student.FatherName;
            model.MotherName = student.MotherName;
            model.BirthCertificateNumber = student.BirthCertificateNumber;
            model.BirthCertificateIssuingPlace = student.BirthCertificateIssuingPlace;
            model.Citizenship = student.Citizenship;
            model.ForeignIdNumber = student.ForeignIdNumber;
            model.HomePhone = student.HomePhone;
            model.Mobile = student.Mobile;
            model.PostalCode = student.PostalCode;
            model.Province = student.Province;
            model.City = student.City;
            model.EmergencyContactName = student.EmergencyContactName;
            model.EmergencyContactPhone = student.EmergencyContactPhone;
            model.EmergencyContactRelationship = student.EmergencyContactRelationship;
            model.Notes = student.Notes;
            model.HasPhoto = !string.IsNullOrEmpty(student.PhotoPath);
            model.PreviousSchool = student.PreviousSchool;
            if (student.EnrollmentDate is DateTime ed)
                model.EnrollmentDateJalali = PersianDateHelper.ToJalaliString(ed);
            var guardianNames = await db.StudentGuardians
                .Where(l => l.StudentId == student.Id)
                .Select(l => l.Guardian.FirstName + " " + l.Guardian.LastName)
                .ToListAsync();
            model.GuardianSummary = string.Join("، ", guardianNames);
            model.DocumentCount = await db.Documents
                .CountAsync(d => d.OwnerType == DocumentOwnerType.Student && d.OwnerId == student.Id);
        }

        // متادیتای همهٔ کلاس‌های فعال (JS بر اساس سال/پایه انتخابی فیلتر می‌کند)
        model.ClassroomOptionsMeta = await db.Classrooms
            .Where(c => c.SchoolId == sid && c.IsActive)
            .Select(c => new ClassroomOption(c.Id, c.Name, c.GradeLevel, c.AcademicYearId))
            .ToListAsync();

        return model;
    }

    private static object Snapshot(Student s) => new
    {
        s.FileNumber, s.FirstName, s.LastName, s.NationalId, s.BirthDate,
        s.Gender, s.BirthPlace, s.Address, s.AcademicYearId, s.ClassroomId, s.Status,
        s.FatherName, s.MotherName, s.BirthCertificateNumber, s.BirthCertificateIssuingPlace,
        s.Citizenship, s.ForeignIdNumber, s.HomePhone, s.Mobile, s.PostalCode, s.Province, s.City,
        s.EmergencyContactName, s.EmergencyContactPhone, s.EmergencyContactRelationship,
        s.EnrollmentDate, s.PreviousSchool, s.Notes,
    };

    public static string StatusFa(StudentStatus status) => status switch
    {
        StudentStatus.Pending => "در انتظار پذیرش",
        StudentStatus.Active => "مشغول به تحصیل",
        StudentStatus.Transferred => "منتقل‌شده",
        StudentStatus.Graduated => "فارغ‌التحصیل",
        StudentStatus.Deceased => "فوت‌شده",
        StudentStatus.Withdrawn => "انصراف‌کرده",
        StudentStatus.DroppedOut => "ترک تحصیل",
        StudentStatus.Archived => "بایگانی‌شده",
        _ => status.ToString(),
    };
    // ===================== Phase 3: پروندهٔ جامع دانش‌آموز (Student 360) =====================

    [HttpGet]
    [HasPermission(Permissions.StudentView)]
    public async Task<IActionResult> Profile(Guid id)
    {
        var student = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .Include(s => s.Classroom).Include(s => s.AcademicYear)
            .FirstOrDefaultAsync(s => s.Id == id && !s.IsDeleted);
        if (student is null || (SchoolId is Guid sid && student.SchoolId != sid)) return NotFound();

        var guardians = await (from l in db.StudentGuardians.IgnoreQueryFilters().AsNoTracking()
                               join g in db.Guardians.IgnoreQueryFilters().AsNoTracking() on l.GuardianId equals g.Id
                               where l.StudentId == id && !l.IsDeleted
                               orderby l.ContactPriority
                               select new GuardianRow { Name = g.FirstName + " " + g.LastName, Relationship = l.Relationship.ToString(), IsPrimary = l.IsPrimary, CanPickup = l.CanPickup, Mobile = g.Mobile }).ToListAsync();

        var enrollments = await db.StudentEnrollments.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.StudentId == id)
            .Include(e => e.AcademicYear).Include(e => e.Classroom)
            .OrderByDescending(e => e.EnrollmentDate).ToListAsync();

        var scoreRows = await (from sc in db.Scores.AsNoTracking()
                               join e in db.Exams.AsNoTracking() on sc.ExamId equals e.Id
                               where sc.StudentId == id
                               select new ScoreRow { Subject = e.Subject, Exam = e.Title, Score = sc.ScoreValue, Max = e.MaxScore }).ToListAsync();

        var att = await db.AttendanceRecords.AsNoTracking().Where(a => a.StudentId == id)
            .GroupBy(a => a.Status).Select(g => new { g.Key, C = g.Count() }).ToListAsync();

        var primaryGuardian = guardians.FirstOrDefault(g => g.IsPrimary) ?? guardians.FirstOrDefault();
        var completion = ProfileCompleteness.ComputePercent(
            student.FirstName, student.LastName, student.FileNumber,
            student.NationalId, student.BirthDate, (int)student.Gender,
            student.FatherName, student.BirthCertificateNumber,
            student.Address, student.HomePhone ?? student.Mobile,
            primaryGuardian?.Name, student.Province, student.City,
            enrollments.Count > 0 ? "" : null,
            !string.IsNullOrEmpty(student.PhotoPath), enrollments.Count > 0);

        ViewData["Guardians"] = guardians;
        ViewData["Enrollments"] = enrollments;
        ViewData["Scores"] = scoreRows;
        ViewData["Average"] = PortalRules.AverageFrom20(scoreRows.Select(s => (s.Score, s.Max)));
        ViewData["PresentCount"] = att.Where(x => x.Key == AttendanceStatus.Present).Sum(x => x.C);
        ViewData["LateCount"] = att.Where(x => x.Key == AttendanceStatus.Late).Sum(x => x.C);
        ViewData["AbsentCount"] = att.Where(x => x.Key == AttendanceStatus.Absent).Sum(x => x.C);
        ViewData["ExcusedCount"] = att.Where(x => x.Key == AttendanceStatus.Excused).Sum(x => x.C);
        ViewData["Completion"] = completion;
        ViewData["Docs"] = await db.Documents.IgnoreQueryFilters().AsNoTracking()
            .Where(d => d.OwnerType == DocumentOwnerType.Student && d.OwnerId == id && !d.IsDeleted)
            .OrderByDescending(d => d.UploadedAt).Select(d => new { d.Id, d.Title, d.UploadedAt, Status = d.ValidationStatus.ToString() }).ToListAsync();
        // OR-07.2.1 TASK 02: سابقهٔ جلسات اولیا–معلم در پروندهٔ ۳۶۰ دانش‌آموز (از همان منبع ParentMeetingRequest)
        ViewData["Meetings"] = await db.ParentMeetingRequests.IgnoreQueryFilters().AsNoTracking()
            .Include(m => m.TeacherStaff).Include(m => m.FollowUpOwnerStaff)
            .Where(m => m.StudentId == id && !m.IsDeleted)
            .OrderByDescending(m => m.RequestedAtUtc)
            .Select(m => new
            {
                m.Id, m.Status,
                StatusFa = ParentMeetingRequest.ToFa(m.Status),
                Badge = ParentMeetingRequest.BadgeClass(m.Status),
                m.ScheduledStartUtc, m.ActualStartUtc, m.ActualEndUtc,
                Teacher = m.TeacherStaff == null ? "—" : m.TeacherStaff.FirstName + " " + m.TeacherStaff.LastName,
                m.ReasonFa, m.TitleFa, m.OutcomeFa, m.SharedSummaryFa, m.FollowUpActionsFa,
                Owner = m.FollowUpOwnerStaff == null ? null : m.FollowUpOwnerStaff.FirstName + " " + m.FollowUpOwnerStaff.LastName,
                m.FollowUpDueUtc,
                Incomplete = m.Status == ParentMeetingStatus.Completed && (m.OutcomeFa == null || m.OutcomeFa == "")
            }).ToListAsync();
        return View(student);
    }

    public sealed class GuardianRow
    {
        public string Name { get; set; } = string.Empty;
        public string Relationship { get; set; } = string.Empty;
        public bool IsPrimary { get; set; }
        public bool CanPickup { get; set; }
        public string Mobile { get; set; } = string.Empty;
    }

    public sealed class ScoreRow
    {
        public string Subject { get; set; } = string.Empty;
        public string Exam { get; set; } = string.Empty;
        public decimal Score { get; set; }
        public decimal Max { get; set; }
    }

    // ===================== Phase 3.1: تصویر، حذف و تب‌های پرونده =====================

    /// <summary>اعمال تصویر فرم: حذف با تأیید یا ذخیرهٔ تصویر برش‌خوردهٔ ویجت.
    /// بدون تغییر، تصویر موجود حفظ می‌شود (ویرایش سایر اطلاعات تصویر را از بین نمی‌برد).</summary>
    private async Task ApplyPhotoAsync(Student student, string? photoDataUrl, string? removeFlag)
    {
        if (removeFlag == "true")
        {
            await DeletePhotoFilesAsync(student.PhotoPath, student.PhotoThumbnailPath);
            student.PhotoPath = null;
            student.PhotoThumbnailPath = null;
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
        var oldMain = student.PhotoPath;
        var oldThumb = student.PhotoThumbnailPath;
        var stored = await fileStorage.SaveAsync(new MemoryStream(result.ImageBytes), "photo.jpg",
            "photos/Student", student.SchoolId, 4 * 1024 * 1024);
        student.PhotoPath = stored.RelativePath;
        student.PhotoThumbnailPath = null;
        if (result.ThumbnailBytes is { Length: > 0 } thumb)
        {
            var t = await fileStorage.SaveAsync(new MemoryStream(thumb), "thumb.jpg",
                "photos-thumbs/Student", student.SchoolId, 1024 * 1024);
            student.PhotoThumbnailPath = t.RelativePath;
        }
        await db.SaveChangesAsync();
        // سیاست نگهداری: فایل قدیمی پس از موفقیت عملیات جدید حذف می‌شود
        await DeletePhotoFilesAsync(oldMain, oldThumb);
    }

    private async Task DeletePhotoFilesAsync(string? main, string? thumb)
    {
        if (!string.IsNullOrEmpty(main)) await fileStorage.DeleteAsync(main);
        if (!string.IsNullOrEmpty(thumb)) await fileStorage.DeleteAsync(thumb);
    }

    /// <summary>حذف تصویر با تأیید صریح (از صفحهٔ پرونده).</summary>
    [HttpPost]
    [HasPermission(Permissions.StudentEdit)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeletePhoto(Guid id, string confirmation)
    {
        if (confirmation != "تأیید حذف تصویر")
        {
            TempData["Error"] = "برای حذف تصویر باید عبارت «تأیید حذف تصویر» را وارد کنید.";
            return RedirectToAction(nameof(Details), new { id });
        }
        var student = await db.Students.FirstOrDefaultAsync(s => s.Id == id);
        if (student is null) return NotFound();
        await DeletePhotoFilesAsync(student.PhotoPath, student.PhotoThumbnailPath);
        student.PhotoPath = null;
        student.PhotoThumbnailPath = null;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(Student), id.ToString(), AuditAction.Update, summaryFa: "تصویر دانش‌آموز حذف شد.");
        TempData["Success"] = "تصویر حذف شد.";
        return RedirectToAction(nameof(Details), new { id });
    }

    private async Task<bool> HasFinancePermissionAsync()
    {
        var uid = UserId;
        if (uid is null) return false;
        var evaluator = HttpContext.RequestServices.GetRequiredService<IPermissionEvaluator>();
        var role = User.FindFirst("active_role")?.Value ?? "";
        var perms = await evaluator.GetEffectivePermissionsAsync(uid.Value, role);
        return perms.Contains("*") || perms.Contains(Permissions.FinanceView);
    }

    /// <summary>محتوای تب‌های پروندهٔ جامع (Lazy Loading) — فقط دادهٔ تب درخواستی کوئری می‌شود.</summary>
    [HttpGet("Students/TabContent/{id:guid}/{tab}")]
    [HasPermission(Permissions.StudentView)]
    public async Task<IActionResult> TabContent(Guid id, string tab)
    {
        var student = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .Include(s => s.Classroom).Include(s => s.AcademicYear)
            .FirstOrDefaultAsync(s => s.Id == id && !s.IsDeleted);
        if (student is null || (SchoolId is Guid sid && student.SchoolId != sid)) return NotFound();

        var model = new StudentTabModel { Tab = tab, Student = student };
        switch (tab)
        {
            case "personal":
                break; // خود Student داده است
            case "guardians":
                model.Guardians = await (from l in db.StudentGuardians.IgnoreQueryFilters().AsNoTracking()
                                         join g in db.Guardians.IgnoreQueryFilters().AsNoTracking() on l.GuardianId equals g.Id
                                         where l.StudentId == id && !l.IsDeleted
                                         orderby l.ContactPriority
                                         select new GuardianTabRow
                                         {
                                             Name = g.FirstName + " " + g.LastName,
                                             Relationship = l.Relationship.ToString(),
                                             IsPrimary = l.IsPrimary,
                                             CanPickup = l.CanPickup,
                                             Mobile = g.Mobile,
                                             Notifications = l.IsNotificationEnabled,
                                         }).ToListAsync();
                break;
            case "enrollment":
                model.Enrollments = await db.StudentEnrollments.IgnoreQueryFilters().AsNoTracking()
                    .Where(e => e.StudentId == id)
                    .Include(e => e.AcademicYear).Include(e => e.Classroom)
                    .OrderByDescending(e => e.EnrollmentDate).ToListAsync();
                break;
            case "schedule":
                if (student.ClassroomId is Guid cid)
                    model.Schedule = await db.ScheduleSlots.IgnoreQueryFilters().AsNoTracking()
                        .Where(s => s.ClassroomId == cid)
                        .OrderBy(s => s.DayOfWeek).ThenBy(s => s.PeriodIndex)
                        .Select(s => new ScheduleTabRow { Day = (DayOfWeek)((s.DayOfWeek + 6) % 7), Period = s.PeriodIndex, Subject = s.Subject!.Name, Teacher = s.TeacherStaff == null ? null : s.TeacherStaff.FirstName + " " + s.TeacherStaff.LastName })
                        .ToListAsync();
                break;
            case "attendance":
                var records = await db.AttendanceRecords.IgnoreQueryFilters().AsNoTracking()
                    .Where(a => a.StudentId == id)
                    .OrderByDescending(a => a.Date).Take(60).ToListAsync();
                model.Attendance = records.Select(a => new AttendanceTabRow { Date = a.Date, Status = a.Status.ToString(), Note = a.Note }).ToList();
                model.AttendanceRate = AttendanceRules.ComputeAttendanceRate(records.Select(a => a.Status));
                break;
            case "homework":
                model.Homework = await (from sub in db.HomeworkSubmissions.IgnoreQueryFilters().AsNoTracking()
                                        join hw in db.Homeworks.IgnoreQueryFilters().AsNoTracking() on sub.HomeworkId equals hw.Id
                                        where sub.StudentId == id && !hw.IsDeleted && hw.Status != HomeworkStatus.Draft && hw.Status != HomeworkStatus.Scheduled
                                        orderby hw.DueAtUtc
                                        select new HomeworkTabRow
                                        {
                                            Title = hw.Title, Subject = hw.Subject!.Name, DueAtUtc = hw.DueAtUtc,
                                            Status = sub.Status.ToString(),
                                            Score = sub.Status == SubmissionStatus.PublishedResult ? sub.Score : null,
                                        }).ToListAsync();
                break;
            case "grades":
            case "reportcards":
                model.Scores = await (from sc in db.Scores.IgnoreQueryFilters().AsNoTracking()
                                      join e in db.Exams.IgnoreQueryFilters().AsNoTracking() on sc.ExamId equals e.Id
                                      where sc.StudentId == id && !sc.IsDeleted
                                      select new ScoreTabRow { Subject = e.Subject, Exam = e.Title, Score = sc.ScoreValue, Max = e.MaxScore }).ToListAsync();
                model.Average = PortalRules.AverageFrom20(model.Scores.Select(s => (s.Score, s.Max)));
                break;
            case "virtual":
                if (student.ClassroomId is Guid vcid)
                    model.VirtualSessions = await db.VirtualClassSessions.IgnoreQueryFilters().AsNoTracking()
                        .Where(v => v.ClassroomId == vcid)
                        .OrderByDescending(v => v.ScheduledStartUtc).Take(20)
                        .Select(v => new VirtualTabRow
                        {
                            Title = v.Title ?? v.Classroom!.Name,
                            StartUtc = v.ScheduledStartUtc,
                            EndUtc = v.ScheduledEndUtc,
                            Status = v.Status.ToString(),
                            Teacher = v.TeacherStaff == null ? null : v.TeacherStaff.FirstName + " " + v.TeacherStaff.LastName,
                        }).ToListAsync();
                break;
            case "documents":
                var studentDocs = await db.Documents.IgnoreQueryFilters().AsNoTracking()
                    .Where(d => d.OwnerType == DocumentOwnerType.Student && d.OwnerId == id && !d.IsDeleted)
                    .OrderByDescending(d => d.UploadedAt)
                    .ToListAsync();
                model.Documents = studentDocs
                    .Select(d => new DocumentTabRow { Id = d.Id, Title = d.Title, SizeBytes = d.SizeBytes, UploadedAt = d.UploadedAt, Status = d.ValidationStatus.ToString() })
                    .ToList();
                // Phase 6.2 §4: چک‌لیست انواع مدرک مدرسه — حتی اگر بارگذاری نشده‌اند نمایش داده می‌شوند
                var docTypes = await db.DocumentTypes.IgnoreQueryFilters().AsNoTracking()
                    .Where(t => t.SchoolId == student.SchoolId && !t.IsDeleted)
                    .OrderBy(t => t.Name)
                    .ToListAsync();
                model.DocumentChecklist = docTypes.Select(t =>
                {
                    var match = studentDocs.FirstOrDefault(d => d.DocumentTypeId == t.Id);
                    return new DocumentChecklistRow
                    {
                        TypeId = t.Id,
                        Name = t.Name,
                        IsRequired = t.IsDefaultRequired,
                        Received = match is not null,
                        ReceivedAt = match?.UploadedAt,
                        ValidationStatusFa = match is null ? null : DocumentRules.ToFa(match.ValidationStatus),
                        DocumentId = match?.Id,
                    };
                }).ToList();
                break;
            case "finance":
                if (!await HasFinancePermissionAsync()) return Forbid();
                model.Finance = await db.TuitionInvoices.IgnoreQueryFilters().AsNoTracking()
                    .Where(inv => inv.StudentId == id && !inv.IsDeleted)
                    .Select(inv => new FinanceTabRow
                    {
                        Description = inv.Description ?? "شهریه",
                        TotalAmount = inv.TotalAmount,
                        Status = inv.Status.ToString(),
                        PaidAmount = db.Installments.IgnoreQueryFilters()
                            .Where(i => i.InvoiceId == inv.Id && i.PaidAt != null).Sum(i => (decimal?)i.Amount) ?? 0m,
                    }).ToListAsync();
                break;
            case "health":
                {
                    // اطلاعات سلامت دادهٔ حساس است: فقط مجوز StudentSensitiveView (مسئول سلامت/مدیر) — Phase 6 §7
                    var hPerms = await GetPermissionsAsync();
                    if (!hPerms.Contains("*") && !hPerms.Contains(Permissions.StudentSensitiveView))
                        return Forbid();
                    model.Health = await db.StudentHealthRecords.IgnoreQueryFilters().AsNoTracking()
                        .Where(h => h.StudentId == id && !h.IsDeleted)
                        .OrderByDescending(h => h.RecordedAt)
                        .FirstOrDefaultAsync();
                    model.CanEditHealth = hPerms.Contains("*") || hPerms.Contains(Permissions.StudentSensitiveView);
                    break;
                }
            case "discipline":
                {
                    var dPerms = await GetPermissionsAsync();
                    if (!dPerms.Contains("*") && !dPerms.Contains(Permissions.StudentDisciplineView)
                        && !dPerms.Contains(Permissions.StudentDisciplineManage))
                        return Forbid();
                    model.Discipline = await db.StudentDisciplineRecords.IgnoreQueryFilters().AsNoTracking()
                        .Where(d => d.StudentId == id && !d.IsDeleted)
                        .OrderByDescending(d => d.Date).ThenByDescending(d => d.CreatedAt)
                        .ToListAsync();
                    model.CanManageDiscipline = dPerms.Contains("*") || dPerms.Contains(Permissions.StudentDisciplineManage);
                    break;
                }
            case "history":
                model.History = await db.AuditLogs.IgnoreQueryFilters().AsNoTracking()
                    .Where(a => a.EntityType == nameof(Student) && a.EntityId == id.ToString())
                    .OrderByDescending(a => a.OccurredAt).Take(40).ToListAsync();
                break;
            default:
                return NotFound();
        }
        return PartialView("TabContent", model);
    }

    // ===================== Phase 6 §7: اطلاعات سلامت و سوابق انضباطی/تشویقی =====================

    /// <summary>ثبت/به‌روزرسانی اطلاعات سلامت دانش‌آموز (دادهٔ حساس — فقط StudentSensitiveView).</summary>
    [HttpPost]
    [HasPermission(Permissions.StudentSensitiveView)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveHealth(Guid id, HealthFormModel form)
    {
        var student = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == id && !s.IsDeleted);
        if (student is null || (SchoolId is Guid sid && student.SchoolId != sid)) return NotFound();

        var record = await db.StudentHealthRecords.IgnoreQueryFilters()
            .FirstOrDefaultAsync(h => h.StudentId == id && !h.IsDeleted);
        if (record is null)
        {
            record = new StudentHealthRecord { SchoolId = student.SchoolId, StudentId = id };
            db.StudentHealthRecords.Add(record);
        }
        record.AllergiesOrSensitivities = TrimToNull(form.AllergiesOrSensitivities);
        record.PhysicalActivityLimitations = TrimToNull(form.PhysicalActivityLimitations);
        record.ConditionsRequiringAttention = TrimToNull(form.ConditionsRequiringAttention);
        record.EmergencyInstructions = TrimToNull(form.EmergencyInstructions);
        record.HealthOfficerNotes = TrimToNull(form.HealthOfficerNotes);
        record.EmergencyInstructionsApproved = form.EmergencyInstructionsApproved;
        if (form.EmergencyInstructionsApproved && record.ApprovedAt is null)
        {
            record.ApprovedByUserId = UserId;
            record.ApprovedAt = DateTime.UtcNow;
        }
        record.RecordedByUserId = UserId ?? record.RecordedByUserId;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(StudentHealthRecord), id.ToString(), AuditAction.Update,
            summaryFa: "اطلاعات سلامت دانش‌آموز به‌روزرسانی شد.");
        TempData["Success"] = "اطلاعات سلامت ذخیره شد.";
        return RedirectToAction(nameof(Details), new { id, tab = "health" });
    }

    /// <summary>ثبت رویداد انضباطی/تشویقی برای دانش‌آموز (Phase 6 §7).</summary>
    [HttpPost]
    [HasPermission(Permissions.StudentDisciplineManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddDiscipline(Guid id, DisciplineFormModel form)
    {
        var student = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == id && !s.IsDeleted);
        if (student is null || (SchoolId is Guid sid && student.SchoolId != sid)) return NotFound();

        if (string.IsNullOrWhiteSpace(form.Title))
        {
            TempData["Error"] = "عنوان رویداد الزامی است.";
            return RedirectToAction(nameof(Details), new { id, tab = "discipline" });
        }
        if (!PersianDateHelper.TryParseJalali(form.DateJalali, out var day))
        {
            TempData["Error"] = "تاریخ رویداد شمسی معتبر نیست. مثال: 1404-05-10";
            return RedirectToAction(nameof(Details), new { id, tab = "discipline" });
        }

        var record = new StudentDisciplineRecord
        {
            SchoolId = student.SchoolId,
            StudentId = id,
            EventType = form.EventType,
            Date = day.Date,
            Title = form.Title.Trim(),
            Description = TrimToNull(form.Description),
            ActionTaken = TrimToNull(form.ActionTaken),
            CanParentView = form.CanParentView,
            RecordedByUserId = UserId,
        };
        db.StudentDisciplineRecords.Add(record);
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(StudentDisciplineRecord), record.Id.ToString(), AuditAction.Create,
            summaryFa: $"رویداد «{StudentDisciplineRecord.ToFa(record.EventType)}» برای دانش‌آموز ثبت شد.");
        TempData["Success"] = "رویداد ثبت شد.";
        return RedirectToAction(nameof(Details), new { id, tab = "discipline" });
    }

    /// <summary>تغییر وضعیت پیگیری رویداد انضباطی/تشویقی (Phase 6 §7).</summary>
    [HttpPost]
    [HasPermission(Permissions.StudentDisciplineManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateDisciplineStatus(Guid id, Guid recordId, DisciplineFollowUpStatus status)
    {
        var record = await db.StudentDisciplineRecords.IgnoreQueryFilters()
            .FirstOrDefaultAsync(d => d.Id == recordId && d.StudentId == id && !d.IsDeleted);
        if (record is null) return NotFound();
        record.FollowUpStatus = status;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(StudentDisciplineRecord), recordId.ToString(), AuditAction.Update,
            summaryFa: $"وضعیت پیگیری رویداد انضباطی به «{DisciplineRules.ToFa(status)}» تغییر کرد.");
        TempData["Success"] = "وضعیت پیگیری به‌روزرسانی شد.";
        return RedirectToAction(nameof(Details), new { id, tab = "discipline" });
    }

    /// <summary>حذف منطقی رویداد انضباطی/تشویقی (Phase 6 §7).</summary>
    [HttpPost]
    [HasPermission(Permissions.StudentDisciplineManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteDisciplineRecord(Guid id, Guid recordId)
    {
        var record = await db.StudentDisciplineRecords.IgnoreQueryFilters()
            .FirstOrDefaultAsync(d => d.Id == recordId && d.StudentId == id && !d.IsDeleted);
        if (record is null) return NotFound();
        db.StudentDisciplineRecords.Remove(record); // interceptor => حذف منطقی
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(StudentDisciplineRecord), recordId.ToString(), AuditAction.SoftDelete,
            summaryFa: "رویداد انضباطی/تشویقی حذف (منطقی) شد.");
        TempData["Success"] = "رویداد حذف شد.";
        return RedirectToAction(nameof(Details), new { id, tab = "discipline" });
    }

    public sealed class StudentTabModel
    {
        public string Tab { get; set; } = string.Empty;
        public Student? Student { get; set; }
        public List<GuardianTabRow>? Guardians { get; set; }
        public List<StudentEnrollment>? Enrollments { get; set; }
        public List<ScheduleTabRow>? Schedule { get; set; }
        public List<AttendanceTabRow>? Attendance { get; set; }
        public double AttendanceRate { get; set; }
        public List<HomeworkTabRow>? Homework { get; set; }
        public List<ScoreTabRow>? Scores { get; set; }
        public decimal Average { get; set; }
        public List<VirtualTabRow>? VirtualSessions { get; set; }
        public List<DocumentTabRow>? Documents { get; set; }
        public List<DocumentChecklistRow>? DocumentChecklist { get; set; }
        public List<FinanceTabRow>? Finance { get; set; }
        public StudentHealthRecord? Health { get; set; }
        public bool CanEditHealth { get; set; }
        public List<StudentDisciplineRecord>? Discipline { get; set; }
        public bool CanManageDiscipline { get; set; }
        public List<AuditLog>? History { get; set; }
    }

    public sealed class GuardianTabRow
    {
        public string Name { get; set; } = string.Empty;
        public string Relationship { get; set; } = string.Empty;
        public bool IsPrimary { get; set; }
        public bool CanPickup { get; set; }
        public string Mobile { get; set; } = string.Empty;
        public bool Notifications { get; set; }
    }

    public sealed class ScheduleTabRow
    {
        public DayOfWeek Day { get; set; }
        public int Period { get; set; }
        public string Subject { get; set; } = string.Empty;
        public string? Teacher { get; set; }
    }

    public sealed class AttendanceTabRow
    {
        public DateTime Date { get; set; }
        public string Status { get; set; } = string.Empty;
        public string? Note { get; set; }
    }

    public sealed class HomeworkTabRow
    {
        public string Title { get; set; } = string.Empty;
        public string Subject { get; set; } = string.Empty;
        public DateTime? DueAtUtc { get; set; }
        public string Status { get; set; } = string.Empty;
        public decimal? Score { get; set; }
    }

    public sealed class ScoreTabRow
    {
        public string Subject { get; set; } = string.Empty;
        public string Exam { get; set; } = string.Empty;
        public decimal Score { get; set; }
        public decimal Max { get; set; }
    }

    public sealed class VirtualTabRow
    {
        public string Title { get; set; } = string.Empty;
        public DateTime StartUtc { get; set; }
        public DateTime? EndUtc { get; set; }
        public string Status { get; set; } = string.Empty;
        public string? Teacher { get; set; }
    }

    public sealed class DocumentTabRow
    {
        public Guid Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public long SizeBytes { get; set; }
        public DateTime UploadedAt { get; set; }
        public string Status { get; set; } = string.Empty;
    }

    /// <summary>ردیف چک‌لیست انواع مدرک (Phase 6.2 §4) — حتی اگر مدرک بارگذاری نشده باشد.</summary>
    public sealed class DocumentChecklistRow
    {
        public Guid TypeId { get; set; }
        public string Name { get; set; } = string.Empty;
        public bool IsRequired { get; set; }
        public bool Received { get; set; }
        public DateTime? ReceivedAt { get; set; }
        public string? ValidationStatusFa { get; set; }
        public Guid? DocumentId { get; set; }
    }

    /// <summary>خلاصه وضعیت مدارک برای مودال تکمیل پرونده (Phase 6.2 §5).</summary>
    public sealed class DocSummaryRow
    {
        public int RequiredTotal { get; set; }
        public int RequiredReceived { get; set; }
        public int PendingReview { get; set; }
        public int Exempt { get; set; }
        public int Rejected { get; set; }
    }

    public sealed class FinanceTabRow
    {
        public string Description { get; set; } = string.Empty;
        public decimal TotalAmount { get; set; }
        public string Status { get; set; } = string.Empty;
        public decimal PaidAmount { get; set; }
    }

    /// <summary>فرم اطلاعات سلامت دانش‌آموز (Phase 6 §7 — دادهٔ حساس).</summary>
    public sealed class HealthFormModel
    {
        public string? AllergiesOrSensitivities { get; set; }
        public string? PhysicalActivityLimitations { get; set; }
        public string? ConditionsRequiringAttention { get; set; }
        public string? EmergencyInstructions { get; set; }
        public string? HealthOfficerNotes { get; set; }
        public bool EmergencyInstructionsApproved { get; set; }
    }

    /// <summary>فرم رویداد انضباطی/تشویقی (Phase 6 §7).</summary>
    public sealed class DisciplineFormModel
    {
        public DisciplineEventType EventType { get; set; } = DisciplineEventType.Violation;
        public string DateJalali { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string? ActionTaken { get; set; }
        public bool CanParentView { get; set; }
    }
}