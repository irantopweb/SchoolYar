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

    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    /// <summary>پروفایل کارمندی کاربر جاری (در محدودهٔ مدرسهٔ کاربر، فقط فعال).</summary>
    private async Task<StaffMember?> GetStaffAsync()
    {
        var uid = UserId;
        if (uid is null) return null;
        var query = db.StaffMembers.AsNoTracking().Where(s => s.UserId == uid && s.IsActive);
        var sid = SchoolId;
        if (sid is not null) query = query.Where(s => s.SchoolId == sid);
        return await query.FirstOrDefaultAsync();
    }

    /// <summary>پنل معلم: برنامه هفتگی تدریس و کلاس‌های من (از طریق لینک StaffMember.UserId).</summary>
    [HttpGet]
    [HasPermission(Permissions.ScheduleView)]
    public async Task<IActionResult> Index()
    {
        var staff = await GetStaffAsync();
        ViewData["TeacherName"] = staff is null ? null : staff.FirstName + " " + staff.LastName;

        var model = new PortalIndexViewModel();
        if (staff is not null)
        {
            var slots = await db.ScheduleSlots.AsNoTracking()
                .Where(s => s.TeacherStaffId == staff.Id)
                .Include(s => s.Subject).Include(s => s.Classroom)
                .OrderBy(s => s.DayOfWeek).ThenBy(s => s.PeriodIndex)
                .ToListAsync();
            model.Slots = slots;
            // تجمیع با کلید اسکالر (ClassroomId)؛Distinct روی موجودیت‌های EF بدون tracking
            // به‌خاطر تساوی مرجعی هر زنگ را کلاس یکتا جا می‌زد (باگ تکرار لینک رستری).
            model.Classes = slots
                .Where(s => s.Classroom is not null)
                .GroupBy(s => s.Classroom!.Id)
                .Select(g => new PortalClassGroup
                {
                    ClassroomId = g.Key,
                    ClassName = g.First().Classroom!.Name,
                    SubjectNames = g.Select(s => s.Subject?.Name)
                        .Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().ToList()!,
                    SlotCount = g.Count(),
                })
                .OrderBy(g => g.ClassName, StringComparer.Ordinal)
                .ToList();
        }
        return View(model);
    }

    /// <summary>فهرست دانش‌آموزان کلاس: فقط کلاس‌هایی که معلم واقعاً آن‌ها را تدریس می‌کند.</summary>
    [HttpGet]
    [HasPermission(Permissions.ScheduleView)]
    public async Task<IActionResult> Roster(Guid classroomId)
    {
        var staff = await GetStaffAsync();
        if (staff is null) return NotFound();
        var teaches = await db.ScheduleSlots.AsNoTracking()
            .AnyAsync(s => s.TeacherStaffId == staff.Id && s.ClassroomId == classroomId);
        if (!teaches) return NotFound();
        var classroom = await db.Classrooms.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == classroomId && c.SchoolId == staff.SchoolId && c.IsActive);
        if (classroom is null) return NotFound();
        ViewData["ClassName"] = classroom.Name;
        var students = await db.Students.AsNoTracking()
            .Where(s => s.SchoolId == staff.SchoolId && s.ClassroomId == classroomId && s.Status == StudentStatus.Active)
            .OrderBy(s => s.FileNumber)
            .Select(s => new RosterRow { StudentId = s.Id, Name = s.FirstName + " " + s.LastName, FileNumber = s.FileNumber })
            .ToListAsync();
        var avgs = await (from sc in db.Scores.AsNoTracking()
                          join e in db.Exams.AsNoTracking() on sc.ExamId equals e.Id
                          join st in db.Students.AsNoTracking() on sc.StudentId equals st.Id
                          where st.SchoolId == staff.SchoolId && st.ClassroomId == classroomId
                          group new { sc.ScoreValue, e.MaxScore } by sc.StudentId into g
                          select new { StudentId = g.Key, Avg = Math.Round(g.Sum(x => x.MaxScore == 0 ? 0 : x.ScoreValue / x.MaxScore) / g.Count() * 20, 1) }).ToListAsync();
        foreach (var s in students) s.Average = avgs.FirstOrDefault(a => a.StudentId == s.StudentId)?.Avg ?? 0;
        return View(students);
    }
}