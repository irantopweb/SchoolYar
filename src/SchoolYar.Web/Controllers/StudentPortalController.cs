using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Web.ViewModels;

namespace SchoolYar.Web.Controllers;

/// <summary>پنل دانش‌آموز: نمرات، حضور و برنامه هفتگی خود دانش‌آموز.</summary>
[Authorize]
public class StudentPortalController(SchoolYarDbContext db) : Controller
{
    private Guid? UserId =>
        Guid.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var uid = UserId;
        var student = uid is null ? null : await db.Students.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == uid);
        if (student is null) return View("NoProfile");

        var model = new ParentChildDetailViewModel
        {
            StudentId = student.Id,
            FullName = student.FirstName + " " + student.LastName,
            FileNumber = student.FileNumber,
            ClassName = student.Classroom == null ? null : student.Classroom.Name,
        };

        var grades = await (from sc in db.Scores.AsNoTracking()
                            join e in db.Exams.AsNoTracking() on sc.ExamId equals e.Id
                            where sc.StudentId == student.Id
                            select new ParentGradeRow { Subject = e.Subject, ExamTitle = e.Title, Score = sc.ScoreValue, MaxScore = e.MaxScore }).ToListAsync();
        model.Grades = grades;
        if (grades.Count > 0)
            model.AverageScore = PortalRules.AverageFrom20(grades.Select(g => (g.Score, g.MaxScore)));

        var att = await db.AttendanceRecords.AsNoTracking().Where(a => a.StudentId == student.Id)
            .GroupBy(a => a.Status.ToString()).Select(g => new { g.Key, C = g.Count() }).ToListAsync();
        model.PresentCount = att.Where(x => x.Key == "Present").Sum(x => x.C);
        model.LateCount = att.Where(x => x.Key == "Late").Sum(x => x.C);
        model.AbsentCount = att.Where(x => x.Key == "Absent").Sum(x => x.C);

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