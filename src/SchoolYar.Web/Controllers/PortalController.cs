using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Web.ViewModels;
using SchoolYar.Domain.Security;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Web.Security;

namespace SchoolYar.Web.Controllers;

[Authorize]
public class PortalController(SchoolYarDbContext db) : Controller
{
    private Guid? UserId =>
        Guid.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    /// <summary>پنل معلم: برنامه هفتگی تدریس و کلاس‌های من (از طریق لینک StaffMember.UserId).</summary>
    [HttpGet]
    [HasPermission(Permissions.ScheduleView)]
    public async Task<IActionResult> Index()
    {
        var uid = UserId;
        var staff = uid is null
            ? null
            : await db.StaffMembers.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == uid);
        ViewData["TeacherName"] = staff is null ? null : staff.FirstName + " " + staff.LastName;

        List<ScheduleSlot> slots = [];
        if (staff is not null)
        {
            slots = await db.ScheduleSlots.AsNoTracking()
                .Where(s => s.TeacherStaffId == staff.Id)
                .Include(s => s.Subject).Include(s => s.Classroom)
                .OrderBy(s => s.DayOfWeek).ThenBy(s => s.PeriodIndex)
                .ToListAsync();
        }
        return View(slots);
    }
    [HttpGet]
    public async Task<IActionResult> Roster(Guid classroomId)
    {
        var uid = UserId;
        var staff = uid is null ? null : await db.StaffMembers.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == uid);
        if (staff is null) return NotFound();
        var teaches = await db.ScheduleSlots.AsNoTracking()
            .AnyAsync(s => s.TeacherStaffId == staff.Id && s.ClassroomId == classroomId);
        if (!teaches) return NotFound();
        var classroom = await db.Classrooms.AsNoTracking().FirstOrDefaultAsync(c => c.Id == classroomId);
        ViewData["ClassName"] = classroom?.Name;
        var students = await db.Students.AsNoTracking().Where(s => s.ClassroomId == classroomId)
            .OrderBy(s => s.FileNumber)
            .Select(s => new RosterRow { StudentId = s.Id, Name = s.FirstName + " " + s.LastName, FileNumber = s.FileNumber })
            .ToListAsync();
        var avgs = await (from sc in db.Scores.AsNoTracking()
                          join e in db.Exams.AsNoTracking() on sc.ExamId equals e.Id
                          join st in db.Students.AsNoTracking() on sc.StudentId equals st.Id
                          where st.ClassroomId == classroomId
                          group new { sc.ScoreValue, e.MaxScore } by sc.StudentId into g
                          select new { StudentId = g.Key, Avg = Math.Round(g.Sum(x => x.MaxScore == 0 ? 0 : x.ScoreValue / x.MaxScore) / g.Count() * 20, 1) }).ToListAsync();
        foreach (var s in students) s.Average = avgs.FirstOrDefault(a => a.StudentId == s.StudentId)?.Avg ?? 0;
        return View(students);
    }
}