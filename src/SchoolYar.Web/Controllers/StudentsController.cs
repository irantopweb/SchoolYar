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
    IAuditService auditService) : Controller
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
        };
        db.Students.Add(student);
        await db.SaveChangesAsync();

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

        var oldStatus = student.Status;
        student.Status = model.Status;

        await db.SaveChangesAsync();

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
        }

        return model;
    }

    private static object Snapshot(Student s) => new
    {
        s.FileNumber, s.FirstName, s.LastName, s.NationalId, s.BirthDate,
        s.Gender, s.BirthPlace, s.Address, s.AcademicYearId, s.ClassroomId, s.Status,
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
}