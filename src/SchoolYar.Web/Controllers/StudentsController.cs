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
    IFileStorage fileStorage) : Controller
{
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
        int page = 1, int pageSize = 25, string? status = null)
    {
        pageSize = PagedListViewModel<StudentListRow>.AllowedPageSizes.Contains(pageSize) ? pageSize : 25;
        page = Math.Max(1, page);

        var query = db.Students.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            query = query.Where(x =>
                x.FirstName.Contains(s) || x.LastName.Contains(s) ||
                x.FileNumber.Contains(s) || (x.NationalId != null && x.NationalId.Contains(s)));
        }

        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<StudentStatus>(status, out var statusEnum))
            query = query.Where(x => x.Status == statusEnum);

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
                ClassName = x.Classroom!.Name,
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
        }).ToList();

        var model = new PagedListViewModel<StudentListRow> { Items = items, TotalCount = total, Page = page, PageSize = pageSize };
        ViewData["Query"] = new ListQueryParameters
        {
            Search = search, SortBy = sortBy ?? "", SortDescending = sortDesc,
            Page = page, PageSize = pageSize, Status = status,
        };
        ViewData["StatusOptions"] = Enum.GetValues<StudentStatus>()
            .Select(s => new SelectListItem(StatusFa(s), s.ToString(), s.ToString() == status));
        return View(model);
    }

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
        ViewData["Completion"] = ProfileCompleteness.ComputePercent(
            student.FirstName, student.LastName, student.FileNumber,
            student.NationalId, student.BirthDate, (int)student.Gender,
            student.FatherName, student.BirthCertificateNumber,
            student.Address, student.HomePhone ?? student.Mobile,
            primaryGuardian is null ? null : primaryGuardian.FirstName + " " + primaryGuardian.LastName,
            student.Province, student.City,
            student.EnrollmentDate is not null ? "" : null,
            !string.IsNullOrEmpty(student.PhotoPath),
            await db.StudentEnrollments.AnyAsync(e => e.StudentId == id));

        var scorePairs = await db.Scores.IgnoreQueryFilters().AsNoTracking()
            .Where(sc => sc.StudentId == id)
            .Join(db.Exams.IgnoreQueryFilters().AsNoTracking(), sc => sc.ExamId, e => e.Id, (sc, e) => new { sc.ScoreValue, e.MaxScore })
            .ToListAsync();
        ViewData["Average"] = PortalRules.AverageFrom20(scorePairs.Select(x => (x.ScoreValue, x.MaxScore)));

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

        return View(model);
    }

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
    private static bool TryParseBirthDate(StudentFormViewModel model, out DateTime utc)
    {
        // تاریخ تولد فقط شمسی وارد می‌شود؛ fallback میلادیِ عمومی حذف شده
        // چون رشتهٔ شمسی (مثل ۱۴۰۵/۰۹/۲۵) را به‌عنوان سال میلادی ۱۴۰۵ می‌پذیرفت.
        if (PersianDateHelper.TryParseJalali(model.BirthDateJalali, out var jalali))
        {
            utc = PersianDateHelper.JalaliToUtc(jalali);
            return true;
        }
        utc = default;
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
        s.EnrollmentDate, s.Notes,
    };

    public static string StatusFa(StudentStatus status) => status switch
    {
        StudentStatus.Pending => "در انتظار پذیرش",
        StudentStatus.Active => "مشغول به تحصیل",
        StudentStatus.Transferred => "منتقل‌شده",
        StudentStatus.Graduated => "فارغ‌التحصیل",
        StudentStatus.Deceased => "فوت‌شده",
        StudentStatus.Withdrawn => "انصراف‌کرده",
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
                model.Documents = await db.Documents.IgnoreQueryFilters().AsNoTracking()
                    .Where(d => d.OwnerType == DocumentOwnerType.Student && d.OwnerId == id && !d.IsDeleted)
                    .OrderByDescending(d => d.UploadedAt)
                    .Select(d => new DocumentTabRow { Id = d.Id, Title = d.Title, SizeBytes = d.SizeBytes, UploadedAt = d.UploadedAt, Status = d.ValidationStatus.ToString() })
                    .ToListAsync();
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
        public List<FinanceTabRow>? Finance { get; set; }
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

    public sealed class FinanceTabRow
    {
        public string Description { get; set; } = string.Empty;
        public decimal TotalAmount { get; set; }
        public string Status { get; set; } = string.Empty;
        public decimal PaidAmount { get; set; }
    }
}