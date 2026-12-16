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
public class SchedulesController(SchoolYarDbContext db, IAuditService auditService) : Controller
{
    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    [HttpGet]
    [HasPermission(Permissions.ScheduleView)]
    public async Task<IActionResult> Index(Guid? classroomId)
    {
        var sid = SchoolId;
        ViewData["Classrooms"] = await db.Classrooms.AsNoTracking()
            .Where(c => c.SchoolId == sid)
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name)
            .Select(c => new SelectListItem(c.Name, c.Id.ToString(), c.Id == classroomId))
            .ToListAsync();
        ViewData["SelectedClassroomId"] = classroomId;

        var grid = new Dictionary<int, List<ScheduleCellViewModel>>();
        for (int d = 0; d <= 6; d++)
            grid[d] = Enumerable.Range(0, TimetableRules.MaxPeriods)
                .Select(_ => new ScheduleCellViewModel()).ToList();

        if (sid is not null && classroomId is Guid cid)
        {
            var slots = await db.ScheduleSlots.AsNoTracking()
                .Where(s => s.SchoolId == sid && s.ClassroomId == cid)
                .Include(s => s.Subject).Include(s => s.TeacherStaff)
                .ToListAsync();
            foreach (var slot in slots)
            {
                if (slot.PeriodIndex < 1 || slot.PeriodIndex > TimetableRules.MaxPeriods) continue;
                grid[slot.DayOfWeek][slot.PeriodIndex - 1] = new ScheduleCellViewModel
                {
                    SlotId = slot.Id,
                    SubjectName = slot.Subject.Name,
                    TeacherName = slot.TeacherStaff == null ? null : slot.TeacherStaff.FirstName + " " + slot.TeacherStaff.LastName,
                    Room = slot.Room,
                };
            }
        }
        return View(grid);
    }

    [HttpGet]
    [HasPermission(Permissions.ScheduleManage)]
    public async Task<IActionResult> Create(Guid? classroomId, int? day, int? period)
    {
        var model = await BuildSlotFormAsync(null);
        if (classroomId is Guid c) model.ClassroomId = c;
        if (day is int d) model.DayOfWeek = d;
        if (period is int p) model.PeriodIndex = p;
        return View("Form", model);
    }

    [HttpPost]
    [HasPermission(Permissions.ScheduleManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ScheduleSlotFormViewModel model)
    {
        if (SchoolId is null) { TempData["Error"] = "این کاربر به مدرسه‌ای متصل نیست."; return RedirectToAction(nameof(Index)); }
        if (!ModelState.IsValid) return View("Form", await BuildSlotFormAsync(null, model));
        var sid = SchoolId.Value;
        var candidate = new ScheduleSlot
        {
            SchoolId = sid,
            ClassroomId = model.ClassroomId,
            SubjectId = model.SubjectId,
            TeacherStaffId = model.TeacherStaffId,
            DayOfWeek = model.DayOfWeek,
            PeriodIndex = model.PeriodIndex,
            Room = string.IsNullOrWhiteSpace(model.Room) ? null : model.Room.Trim(),
        };
        var existing = await db.ScheduleSlots.Where(s => s.SchoolId == sid).ToListAsync();
        if (TimetableRules.ClassConflicts(existing, candidate).Any())
        {
            ModelState.AddModelError(string.Empty, "این کلاس در این روز و زنگدرس دیگری دارد.");
            return View("Form", await BuildSlotFormAsync(null, model));
        }
        if (TimetableRules.TeacherConflicts(existing, candidate).Any())
        {
            ModelState.AddModelError(string.Empty, "این آموزش‌دهنده در این روز و زنگ، در کلاس دیگری مشغول تدریس است.");
            return View("Form", await BuildSlotFormAsync(null, model));
        }
        db.ScheduleSlots.Add(candidate);
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(ScheduleSlot), candidate.Id.ToString(), AuditAction.Create,
            summaryFa: "زنگ برنامه برای کلاس ثبت شد.");
        TempData["Success"] = "زنگ برنامه ثبت شد.";
        return RedirectToAction(nameof(Index), new { classroomId = model.ClassroomId });
    }
    [HttpGet]
    [HasPermission(Permissions.ScheduleManage)]
    public async Task<IActionResult> Edit(Guid id)
    {
        var slot = await db.ScheduleSlots.FirstOrDefaultAsync(s => s.Id == id);
        if (slot is null) return NotFound();
        return View("Form", await BuildSlotFormAsync(slot));
    }

    [HttpPost]
    [HasPermission(Permissions.ScheduleManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, ScheduleSlotFormViewModel model)
    {
        if (id != model.Id) return NotFound();
        if (!ModelState.IsValid) return View("Form", await BuildSlotFormAsync(null, model));
        var slot = await db.ScheduleSlots.FirstOrDefaultAsync(s => s.Id == id);
        if (slot is null) return NotFound();
        var before = new { slot.ClassroomId, slot.SubjectId, slot.TeacherStaffId, slot.DayOfWeek, slot.PeriodIndex, slot.Room };
        slot.ClassroomId = model.ClassroomId;
        slot.SubjectId = model.SubjectId;
        slot.TeacherStaffId = model.TeacherStaffId;
        slot.DayOfWeek = model.DayOfWeek;
        slot.PeriodIndex = model.PeriodIndex;
        slot.Room = string.IsNullOrWhiteSpace(model.Room) ? null : model.Room.Trim();
        var existing = await db.ScheduleSlots.Where(s => s.SchoolId == slot.SchoolId).ToListAsync();
        if (TimetableRules.ClassConflicts(existing, slot).Any() || TimetableRules.TeacherConflicts(existing, slot).Any())
        {
            ModelState.AddModelError(string.Empty, "تداخل برنامه (کلاس یا آموزش‌دهنده) در این روز و زنگ وجود دارد.");
            return View("Form", await BuildSlotFormAsync(slot, model));
        }
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(ScheduleSlot), id.ToString(), AuditAction.Update,
            AuditService.Diff(before, new { slot.ClassroomId, slot.SubjectId, slot.TeacherStaffId, slot.DayOfWeek, slot.PeriodIndex, slot.Room }),
            summaryFa: "زنگ برنامه ویرایش شد.");
        TempData["Success"] = "تغییرات زنگ برنامه ذخیره شد.";
        return RedirectToAction(nameof(Index), new { classroomId = slot.ClassroomId });
    }

    [HttpPost]
    [HasPermission(Permissions.ScheduleManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(Guid id, Guid? classroomId)
    {
        var slot = await db.ScheduleSlots.FirstOrDefaultAsync(s => s.Id == id);
        if (slot is null) return NotFound();
        var back = classroomId ?? slot.ClassroomId;
        db.ScheduleSlots.Remove(slot);
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(ScheduleSlot), id.ToString(), AuditAction.SoftDelete,
            summaryFa: "زنگ برنامه حذف شد.");
        TempData["Success"] = "زنگ برنامه حذف شد.";
        return RedirectToAction(nameof(Index), new { classroomId = back });
    }

    private async Task<ScheduleSlotFormViewModel> BuildSlotFormAsync(ScheduleSlot? slot, ScheduleSlotFormViewModel? submitted = null)
    {
        var sid = SchoolId;
        var model = submitted ?? new ScheduleSlotFormViewModel();
        if (sid is null) return model;

        model.ClassroomOptions = await db.Classrooms
            .Where(c => c.SchoolId == sid && c.IsActive)
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name)
            .Select(c => new SelectListItem(c.Name, c.Id.ToString()))
            .ToListAsync();
        model.SubjectOptions = await db.Subjects
            .Where(s => s.SchoolId == sid && s.IsActive)
            .OrderBy(s => s.Name)
            .Select(s => new SelectListItem(s.Name, s.Id.ToString()))
            .ToListAsync();
        model.TeacherOptions = await db.StaffMembers
            .Where(s => s.SchoolId == sid)
            .OrderBy(s => s.FirstName).ThenBy(s => s.LastName)
            .Select(s => new SelectListItem(s.FirstName + " " + s.LastName, s.Id.ToString()))
            .ToListAsync();

        if (slot is not null)
        {
            model.Id = slot.Id;
            model.ClassroomId = slot.ClassroomId;
            model.SubjectId = slot.SubjectId;
            model.TeacherStaffId = slot.TeacherStaffId;
            model.DayOfWeek = slot.DayOfWeek;
            model.PeriodIndex = slot.PeriodIndex;
            model.Room = slot.Room;
        }
        return model;
    }
}