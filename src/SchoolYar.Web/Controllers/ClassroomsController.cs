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
        if (SchoolId is null || !ModelState.IsValid) return RedirectToAction(nameof(Index));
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
}