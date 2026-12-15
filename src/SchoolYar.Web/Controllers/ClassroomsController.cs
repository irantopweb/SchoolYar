using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Services;
using SchoolYar.Web.Security;
using SchoolYar.Web.ViewModels;

namespace SchoolYar.Web.Controllers;

[Authorize]
public class ClassroomsController(SchoolYarDbContext db, IAuditService auditService) : Controller
{
    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    [HttpGet]
    [HasPermission(Permissions.ClassroomView)]
    public async Task<IActionResult> Index(Guid? yearId)
    {
        var sid = SchoolId;
        if (sid is null) return View(new List<ClassroomRow>());
        var query = db.Classrooms.AsNoTracking().Where(c => c.SchoolId == sid);
        if (yearId is Guid yid) query = query.Where(c => c.AcademicYearId == yid);
        var items = await query
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name)
            .Select(c => new ClassroomRow
            {
                Id = c.Id,
                Name = c.Name,
                GradeLevel = c.GradeLevel,
                Capacity = c.Capacity,
                StudentCount = db.Students.Count(s => s.ClassroomId == c.Id && !s.IsDeleted),
                TeacherName = c.TeacherUserId == null ? null : db.Users.Where(u => u.Id == c.TeacherUserId).Select(u => u.FirstName + " " + u.LastName).FirstOrDefault(),
                YearTitle = c.AcademicYear.Title,
                IsActive = c.IsActive,
            })
            .ToListAsync();
        ViewData["Years"] = await db.AcademicYears.AsNoTracking()
            .Where(y => y.SchoolId == sid)
            .OrderByDescending(y => y.StartJalaliYear)
            .Select(y => new SelectListItem(y.Title, y.Id.ToString(), y.IsCurrent))
            .ToListAsync();
        ViewData["SelectedYearId"] = yearId;
        return View(items);
    }

    [HttpPost]
    [HasPermission(Permissions.ClassroomManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ClassroomFormViewModel model)
    {
        if (SchoolId is null) { TempData["Error"] = "این کاربر به مدرسه‌ای متصل نیست."; return RedirectToAction(nameof(Index)); }
        if (!ModelState.IsValid) return View("Form", await BuildFormModelAsync(null, model));
        var sid = SchoolId.Value;
        if (await db.Classrooms.IgnoreQueryFilters().AnyAsync(c => c.SchoolId == sid && c.AcademicYearId == model.AcademicYearId && c.Name == model.Name.Trim()))
        {
            TempData["Error"] = "کلاسی با همین نام در این سال تحصیلی وجود دارد.";
            return RedirectToAction(nameof(Index));
        }
        var classroom = new Classroom
        {
            SchoolId = sid,
            AcademicYearId = model.AcademicYearId,
            Name = model.Name.Trim(),
            GradeLevel = model.GradeLevel,
            Capacity = model.Capacity,
            TeacherUserId = model.TeacherUserId,
            IsActive = true,
        };
        db.Classrooms.Add(classroom);
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(Classroom), classroom.Id.ToString(), AuditAction.Create,
            summaryFa: $"کلاس «{classroom.Name}» ایجاد شد.");
        TempData["Success"] = "کلاس ثبت شد.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [HasPermission(Permissions.ClassroomManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleActive(Guid id)
    {
        var classroom = await db.Classrooms.FirstOrDefaultAsync(c => c.Id == id);
        if (classroom is null) return NotFound();
        classroom.IsActive = !classroom.IsActive;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(Classroom), id.ToString(), AuditAction.Update,
            [new AuditFieldChange("فعال", "بله", classroom.IsActive ? "بله" : "خیر")],
            summaryFa: $"وضعیت فعال‌سازی کلاس «{classroom.Name}» تغییر کرد.");
        TempData["Success"] = "وضعیت کلاس تغییر کرد.";
        return RedirectToAction(nameof(Index));
    }
    [HttpGet]
    [HasPermission(Permissions.ClassroomManage)]
    public async Task<IActionResult> Create() => View("Form", await BuildFormModelAsync(null));

    [HttpGet]
    [HasPermission(Permissions.ClassroomManage)]
    public async Task<IActionResult> Edit(Guid id)
    {
        var classroom = await db.Classrooms.FirstOrDefaultAsync(c => c.Id == id);
        if (classroom is null) return NotFound();
        return View("Form", await BuildFormModelAsync(classroom));
    }

    [HttpPost]
    [HasPermission(Permissions.ClassroomManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, ClassroomFormViewModel model)
    {
        if (id != model.Id) return NotFound();
        if (!ModelState.IsValid) return View("Form", await BuildFormModelAsync(null, model));
        var classroom = await db.Classrooms.FirstOrDefaultAsync(c => c.Id == id);
        if (classroom is null) return NotFound();

        var sid = classroom.SchoolId;
        if (await db.Classrooms.IgnoreQueryFilters().AnyAsync(c => c.SchoolId == sid && c.AcademicYearId == model.AcademicYearId && c.Name == model.Name.Trim() && c.Id != id))
        {
            ModelState.AddModelError(nameof(model.Name), "کلاسی با همین نام در این سال تحصیلی وجود دارد.");
            return View("Form", await BuildFormModelAsync(null, model));
        }

        var before = new { classroom.Name, classroom.GradeLevel, classroom.Capacity, classroom.AcademicYearId, classroom.TeacherUserId };
        classroom.Name = model.Name.Trim();
        classroom.GradeLevel = model.GradeLevel;
        classroom.Capacity = model.Capacity;
        classroom.AcademicYearId = model.AcademicYearId;
        classroom.TeacherUserId = model.TeacherUserId;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(Classroom), id.ToString(), AuditAction.Update,
            AuditService.Diff(before, new { classroom.Name, classroom.GradeLevel, classroom.Capacity, classroom.AcademicYearId, classroom.TeacherUserId }),
            summaryFa: "اطلاعات کلاس ویرایش شد.");
        TempData["Success"] = "تغییرات کلاس ذخیره شد.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<ClassroomFormViewModel> BuildFormModelAsync(Classroom? classroom, ClassroomFormViewModel? submitted = null)
    {
        var sid = SchoolId;
        var model = submitted ?? new ClassroomFormViewModel();
        if (sid is null) return model;

        model.YearOptions = await db.AcademicYears
            .Where(y => y.SchoolId == sid)
            .OrderByDescending(y => y.StartJalaliYear)
            .Select(y => new SelectListItem(y.Title, y.Id.ToString(), y.IsCurrent))
            .ToListAsync();

        var userIds = await db.UserSchoolRoles.IgnoreQueryFilters()
            .Where(r => r.SchoolId == sid && r.Role != AppRoles.Parent && r.Role != AppRoles.Student)
            .Select(r => r.UserId).Distinct().ToListAsync();
        model.TeacherOptions = await db.Users
            .Where(u => userIds.Contains(u.Id))
            .OrderBy(u => u.FirstName).ThenBy(u => u.LastName)
            .Select(u => new SelectListItem(u.FirstName + " " + u.LastName, u.Id.ToString()))
            .ToListAsync();

        if (classroom is not null)
        {
            model.Id = classroom.Id;
            model.Name = classroom.Name;
            model.GradeLevel = classroom.GradeLevel;
            model.Capacity = classroom.Capacity;
            model.AcademicYearId = classroom.AcademicYearId;
            model.TeacherUserId = classroom.TeacherUserId;
        }
        else if (submitted is null)
        {
            var currentYear = model.YearOptions.FirstOrDefault(y => y.Selected == true)?.Value;
            if (Guid.TryParse(currentYear, out var parsedYear)) model.AcademicYearId = parsedYear;
        }

        return model;
    }
}