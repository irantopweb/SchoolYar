using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Web.Security;
using SchoolYar.Web.ViewModels;

namespace SchoolYar.Web.Controllers;

/// <summary>کارنامه دانش‌آموزان: انتخاب دانش‌آموز و نمایش/چاپ کارنامه (فاز ۲-B).</summary>
[Authorize]
public class ReportCardsController(SchoolYarDbContext db) : Controller
{
    private Guid? SchoolId =>
        Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    // ---------- Index: انتخاب دانش‌آموز ----------
    [HttpGet]
    [HasPermission(Permissions.GradingView)]
    public async Task<IActionResult> Index(Guid? yearId)
    {
        var sid = SchoolId;
        if (sid is null) return View(new List<ReportCardIndexRow>());

        var students = await db.Students.AsNoTracking()
            .Where(s => s.SchoolId == sid && s.Status == StudentStatus.Active && s.ClassroomId != null)
            .OrderBy(s => s.Classroom!.GradeLevel).ThenBy(s => s.LastName).ThenBy(s => s.FirstName)
            .Select(s => new ReportCardIndexRow
            {
                Id = s.Id,
                FullName = s.FirstName + " " + s.LastName,
                FileNumber = s.FileNumber,
                ClassName = s.Classroom!.Name,
            })
            .ToListAsync();

        await FillYearOptionsAsync(sid.Value, yearId);
        ViewData["Title"] = "کارنامه";
        ViewData["PageDescription"] = "مشاهده و چاپ کارنامه دانش‌آموزان";
        return View(students);
    }

    // ---------- Card: کارنامه قابل چاپ ----------
    [HttpGet]
    [HasPermission(Permissions.GradingView)]
    public async Task<IActionResult> Card(Guid id, Guid? yearId)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();

        var student = await db.Students.AsNoTracking()
            .Include(s => s.Classroom)
            .FirstOrDefaultAsync(s => s.Id == id && s.SchoolId == sid);
        if (student is null) return NotFound();

        // تعیین سال تحصیلی: پارامتر ← سال دانش‌آموز ← سال جاری
        var resolvedYearId = yearId ?? student.AcademicYearId;
        if (resolvedYearId is null)
            resolvedYearId = await db.AcademicYears.AsNoTracking()
                .Where(y => y.SchoolId == sid && y.IsCurrent)
                .Select(y => (Guid?)y.Id).FirstOrDefaultAsync();

        var year = resolvedYearId is Guid yid
            ? await db.AcademicYears.AsNoTracking().FirstOrDefaultAsync(y => y.Id == yid && y.SchoolId == sid)
            : null;
        var school = await db.Schools.AsNoTracking().FirstOrDefaultAsync(s => s.SchoolId == sid);

        // نمرات این دانش‌آموز (نرمال‌شده به ورودی خالص)
        var scoresQuery = db.Scores.AsNoTracking().Where(sc => sc.SchoolId == sid && sc.StudentId == id);
        if (resolvedYearId is Guid ry) scoresQuery = scoresQuery.Where(sc => sc.Exam.AcademicYearId == ry);
        var raw = await scoresQuery
            .Select(sc => new { sc.Exam.Subject, sc.ScoreValue, sc.Exam.MaxScore })
            .ToListAsync();
        var entries = raw.Select(x => new ScoreEntry(x.Subject, x.ScoreValue, x.MaxScore)).ToList();

        var subjects = ReportCardRules.BuildSubjectReports(entries);
        var gpa = ReportCardRules.OverallGpa(subjects);

        // رتبه در کلاس: معدل همه‌ی دانش‌آموزان فعال همان کلاس
        var rank = 0;
        var classSize = 0;
        if (student.ClassroomId is Guid cid)
        {
            var classmates = await db.Students.AsNoTracking()
                .Where(s => s.SchoolId == sid && s.ClassroomId == cid && s.Status == StudentStatus.Active)
                .Select(s => s.Id).ToListAsync();
            classSize = classmates.Count;

            var classScoresQuery = db.Scores.AsNoTracking()
                .Where(sc => sc.SchoolId == sid && classmates.Contains(sc.StudentId));
            if (resolvedYearId is Guid ry2) classScoresQuery = classScoresQuery.Where(sc => sc.Exam.AcademicYearId == ry2);
            var classRaw = await classScoresQuery
                .Select(sc => new { sc.StudentId, sc.Exam.Subject, sc.ScoreValue, sc.Exam.MaxScore })
                .ToListAsync();
            var gpas = classRaw.GroupBy(x => x.StudentId)
                .Select(g => ReportCardRules.OverallGpa(
                    ReportCardRules.BuildSubjectReports(g.Select(x => new ScoreEntry(x.Subject, x.ScoreValue, x.MaxScore)))))
                .ToList();
            rank = ReportCardRules.ComputeRank(gpa, gpas);
        }

        var model = new ReportCardViewModel
        {
            StudentId = student.Id,
            YearId = resolvedYearId,
            SchoolName = school?.Name ?? "مدرسه",
            PrincipalName = school?.PrincipalName,
            YearTitle = year?.Title ?? "سال تحصیلی",
            StudentName = student.FirstName + " " + student.LastName,
            FileNumber = student.FileNumber,
            ClassName = student.Classroom?.Name,
            GradeLevel = student.Classroom?.GradeLevel ?? 0,
            Subjects = subjects,
            Gpa = gpa,
            Rank = rank,
            ClassSize = classSize,
            OverallPassed = subjects.Count > 0 && ReportCardRules.IsOverallPassed(gpa),
        };

        ViewData["Title"] = $"کارنامه {model.StudentName}";
        return View("Card", model);
    }

    private async Task FillYearOptionsAsync(Guid sid, Guid? selected)
    {
        var currentYearId = await db.AcademicYears.AsNoTracking()
            .Where(y => y.SchoolId == sid && y.IsCurrent)
            .Select(y => (Guid?)y.Id).FirstOrDefaultAsync();
        var effective = selected ?? currentYearId;

        var years = await db.AcademicYears.AsNoTracking()
            .Where(y => y.SchoolId == sid)
            .OrderByDescending(y => y.StartJalaliYear)
            .Select(y => new { y.Id, y.Title })
            .ToListAsync();

        ViewData["Years"] = years.Select(y => new SelectListItem(y.Title, y.Id.ToString(), y.Id == effective)).ToList();
        ViewData["SelectedYearId"] = effective?.ToString();
    }
}