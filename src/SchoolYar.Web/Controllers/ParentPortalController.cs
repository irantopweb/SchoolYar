using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Web.ViewModels;

namespace SchoolYar.Web.Controllers;

/// <summary>پنل والدین: فرزندان متصل و تجمیع نمرات/حضور/مالی/برنامه هر فرزند.</summary>
[Authorize]
public class ParentPortalController(SchoolYarDbContext db) : Controller
{
    private Guid? UserId =>
        Guid.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    private async Task<Guardian?> MyGuardianAsync()
    {
        var uid = UserId;
        return uid is null ? null : await db.Guardians.AsNoTracking().FirstOrDefaultAsync(g => g.UserId == uid);
    }

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var guardian = await MyGuardianAsync();
        if (guardian is null) return View("NoProfile");
        var links = await db.StudentGuardians.AsNoTracking().Where(l => l.GuardianId == guardian.Id).ToListAsync();
        var ids = links.Select(l => l.StudentId).ToList();
        var students = await db.Students.AsNoTracking()
            .Where(s => ids.Contains(s.Id))
            .Select(s => new ParentChildRow
            {
                StudentId = s.Id,
                FullName = s.FirstName + " " + s.LastName,
                FileNumber = s.FileNumber,
                ClassName = s.Classroom == null ? null : s.Classroom.Name,
            })
            .ToListAsync();
        var rel = links.ToDictionary(l => l.StudentId, l => l.Relationship.ToString());
        foreach (var c in students) c.RelationshipFa = rel.TryGetValue(c.StudentId, out var r) ? r : "";
        return View(students);
    }

    [HttpGet]
    public async Task<IActionResult> Child(Guid id)
    {
        var guardian = await MyGuardianAsync();
        if (guardian is null) return View("NoProfile");
        var allowed = await db.StudentGuardians.AsNoTracking().AnyAsync(l => l.GuardianId == guardian.Id && l.StudentId == id);
        if (!allowed) return NotFound();
        var student = await db.Students.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id);
        if (student is null) return NotFound();

        var model = new ParentChildDetailViewModel
        {
            StudentId = id,
            FullName = student.FirstName + " " + student.LastName,
            FileNumber = student.FileNumber,
            ClassName = student.Classroom == null ? null : student.Classroom.Name,
        };

        var grades = await (from sc in db.Scores.AsNoTracking()
                            join e in db.Exams.AsNoTracking() on sc.ExamId equals e.Id
                            where sc.StudentId == id
                            select new ParentGradeRow { Subject = e.Subject, ExamTitle = e.Title, Score = sc.ScoreValue, MaxScore = e.MaxScore }).ToListAsync();
        model.Grades = grades;
        if (grades.Count > 0)
            model.AverageScore = Math.Round(grades.Sum(g => g.MaxScore == 0 ? 0 : g.Score / g.MaxScore) / grades.Count * 20, 2);

        var att = await db.AttendanceRecords.AsNoTracking().Where(a => a.StudentId == id)
            .GroupBy(a => a.Status.ToString()).Select(g => new { g.Key, C = g.Count() }).ToListAsync();
        model.PresentCount = att.Where(x => x.Key == "Present").Sum(x => x.C);
        model.LateCount = att.Where(x => x.Key == "Late").Sum(x => x.C);
        model.AbsentCount = att.Where(x => x.Key == "Absent").Sum(x => x.C);

        var inst = await db.Installments.AsNoTracking().Where(i => i.Invoice.StudentId == id)
            .GroupBy(i => i.Status.ToString()).Select(g => new { g.Key, C = g.Count() }).ToListAsync();
        model.UnpaidInstallments = inst.Where(x => x.Key != "Paid").Sum(x => x.C);

        if (student.ClassroomId is Guid cid)
        {
            model.Schedule = await db.ScheduleSlots.AsNoTracking()
                .Where(s => s.ClassroomId == cid)
                .OrderBy(s => s.DayOfWeek).ThenBy(s => s.PeriodIndex)
                .Select(s => new ParentScheduleRow { Day = s.DayOfWeek, Period = s.PeriodIndex, Subject = s.Subject.Name })
                .ToListAsync();
        }
        return View(model);
    }
}