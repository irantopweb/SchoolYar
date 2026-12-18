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
public class ReportCardsController(
    SchoolYarDbContext db,
    SchoolYar.Infrastructure.Services.IAcademicEvaluationService evaluation) : Controller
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

        var school = await db.Schools.AsNoTracking().FirstOrDefaultAsync(s => s.SchoolId == sid);

        // ---------- Phase 4 §4: ارزیابی مرکزی (نمرات معتبر، معدل، رتبه، شفاف‌سازی سال) ----------
        // Phase 7.1 §0-3: اگر سال صریح ارسال نشده، از سال نمایشی کاربر (منبع مشترک) استفاده کن
        var effectiveYear = yearId ?? await SchoolYar.Web.Services.AcademicYearContext.ResolveDisplayYearAsync(Request.Cookies, sid.Value, db);
        var evaluationResult = await evaluation.EvaluateAsync(student.Id, sid.Value, effectiveYear);

        var model = new ReportCardViewModel
        {
            StudentId = student.Id,
            YearId = evaluationResult.YearId,
            SchoolName = school?.Name ?? "مدرسه",
            PrincipalName = school?.PrincipalName,
            YearTitle = evaluationResult.YearTitle ?? "سال تحصیلی",
            StudentName = student.FirstName + " " + student.LastName,
            FileNumber = student.FileNumber,
            ClassName = student.Classroom?.Name,
            GradeLevel = student.Classroom?.GradeLevel ?? 0,
            Subjects = evaluationResult.Subjects,
            Gpa = evaluationResult.Gpa,
            Rank = evaluationResult.Rank,
            ClassSize = evaluationResult.ClassSize,
            OverallPassed = evaluationResult.Gpa is double g && ReportCardRules.IsOverallPassed(g),
            ReasonFa = evaluationResult.ReasonFa,
        };

        ViewData["Title"] = $"کارنامه {model.StudentName}";
        return View("Card", model);
    }

    private async Task FillYearOptionsAsync(Guid sid, Guid? selected)
    {
        // Phase 7.1 §0-3: پیش‌فرض سال = سال نمایشی کاربر (کوکی ← در غیر این صورت سال جاری)، نه صرفاً سال جاری
        var effective = selected ?? await SchoolYar.Web.Services.AcademicYearContext.ResolveDisplayYearAsync(Request.Cookies, sid, db);

        var years = await db.AcademicYears.AsNoTracking()
            .Where(y => y.SchoolId == sid)
            .OrderByDescending(y => y.StartJalaliYear)
            .Select(y => new { y.Id, y.Title })
            .ToListAsync();

        ViewData["Years"] = years.Select(y => new SelectListItem(y.Title, y.Id.ToString(), y.Id == effective)).ToList();
        ViewData["SelectedYearId"] = effective?.ToString();
    }
}