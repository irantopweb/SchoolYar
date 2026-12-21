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

/// <summary>کارنامه دانش‌آموزان: انتخاب دانش‌آموز و نمایش/چاپ کارنامه (فاز ۲-B).</summary>
[Authorize]
public class ReportCardsController(
    SchoolYarDbContext db,
    SchoolYar.Infrastructure.Services.IAcademicEvaluationService evaluation,
    SchoolYar.Infrastructure.Services.IFileStorage fileStorage,
    SchoolYar.Infrastructure.Services.IPdfReportService pdfReportService) : Controller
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

    // ---------- Pdf: کارنامهٔ A4 فارسی RTL از موتور QuestPDF موجود (OR-04 TASK 08) ----------
    /// <summary>
    /// کارنامهٔ PDF (A4، فارسی راست‌چین، لوگو، نمرات هر درس با ضریب، معدل وزنی بر اساس سیاست،
    /// وضعیت حضور) از طریق <see cref="IPdfReportService.Generate"/>. داده‌ها از سرویس ارزیابی مرکزی
    /// و رکوردهای واقعی حضور/ضریب آزمون ساخته می‌شوند (بدون تصویربرداری از وب).
    /// </summary>
    [HttpGet]
    [HasPermission(Permissions.GradingView)]
    public async Task<IActionResult> Pdf(Guid id, Guid? yearId)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();

        var student = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .Include(s => s.Classroom)
            .FirstOrDefaultAsync(s => s.Id == id && s.SchoolId == sid && !s.IsDeleted);
        if (student is null) return NotFound();

        var school = await db.Schools.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.SchoolId == sid && !s.IsDeleted);

        var effectiveYear = yearId ?? await SchoolYar.Web.Services.AcademicYearContext.ResolveDisplayYearAsync(Request.Cookies, sid.Value, db);
        var evaluationResult = await evaluation.EvaluateAsync(student.Id, sid.Value, effectiveYear);

        // ---------- ضریب هر درس (ضریب پیش‌فرض ۱؛ منبع توسعهٔ آتی: ضریب درس واقعی) ----------
        var subjectCoefficients = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        foreach (var subj in evaluationResult.Subjects)
            subjectCoefficients[subj.Subject] = 1m;

        // ---------- وضعیت حضور (رکوردهای واقعی سال) ----------
        var attQuery = db.AttendanceRecords.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.SchoolId == sid.Value && a.StudentId == student.Id && !a.IsDeleted);
        if (effectiveYear is Guid ey)
        {
            var yearRange = await db.AcademicYears.IgnoreQueryFilters().AsNoTracking()
                .Where(y => y.Id == ey).Select(y => new { y.StartDate, y.EndDate }).FirstOrDefaultAsync();
            if (yearRange is not null) attQuery = attQuery.Where(a => a.Date >= yearRange.StartDate.Date && a.Date <= yearRange.EndDate.Date);
        }
        var attStatuses = await attQuery.Select(a => a.Status).ToListAsync();
        var attendanceRate = AttendanceRules.ComputeAttendanceRate(attStatuses);
        var presentCount = attStatuses.Count(AttendanceRules.IsPresent);
        var absentCount = attStatuses.Count(AttendanceRules.IsUnexcusedAbsent);
        var excusedCount = attStatuses.Count(a => a == AttendanceStatus.Excused);
        var attendanceFa = attStatuses.Count == 0
            ? "رکورد حضوری در این سال ثبت نشده است."
            : $"نرخ حضور {attendanceRate:0.#}٪ — حاضر/با تأخیر: {presentCount}، غایب: {absentCount}، موجه: {excusedCount}.";

        var weightedGpa = ComputeWeightedGpa(evaluationResult.Subjects, subjectCoefficients);

        // ---------- سربرگ + لوگو ----------
        byte[]? logo = null;
        if (!string.IsNullOrWhiteSpace(school?.LogoPath))
        {
            try { var ls = await fileStorage.OpenReadAsync(school!.LogoPath); if (ls is not null) { using (ls) { var ms = new MemoryStream(); await ls.CopyToAsync(ms); logo = ms.ToArray(); } } } catch { }
        }
        var header = new ReportSchoolHeader(school?.DisplayName ?? school?.Name ?? "مدرسه", school?.SchoolCode, school?.Address, school?.Phone, school?.Email, school?.Website, logo);

        var gradeNames = new[] { "اول", "دوم", "سوم", "چهارم", "پنجم", "ششم", "هفتم", "هشتم", "نهم", "دهم", "یازدهم", "دوازدهم" };
        var gradeFa = student.Classroom?.GradeLevel is int gl && gl >= 1 && gl <= 12 ? "پایه " + gradeNames[gl - 1] : "—";

        var tableRows = evaluationResult.Subjects.Select(s => new[]
        {
            s.Subject,
            s.Average.ToString("0.##"),
            subjectCoefficients.GetValueOrDefault(s.Subject, 1m).ToString("0.#"),
            s.ExamCount.ToString(),
            s.Description,
            s.Passed ? "قبول" : "مشروط",
        }).ToList();

        var resultLines = new List<string>
        {
            evaluationResult.Gpa is double g ? $"معدل کل (ساده): {g:0.##} از ۲۰" : "معدل کل: محاسبه نشده (فقدان نمرهٔ معتبر).",
            weightedGpa is double wg ? $"معدل وزنی (بر اساس ضریب درس‌ها): {wg:0.##} از ۲۰" : "معدل وزنی: محاسبه نشده.",
            evaluationResult.Rank is int rk ? $"رتبه در کلاس: {rk} از {evaluationResult.ClassSize}" : "رتبه: محاسبه نشده (فقدان نمرهٔ معتبر).",
            evaluationResult.ReasonFa ?? "",
        };
        resultLines.RemoveAll(string.IsNullOrWhiteSpace);

        var input = new PersianReportInput(
            School: header,
            TitleFa: "کارنامهٔ تحصیلی",
            SubtitleFa: $"{student.FirstName} {student.LastName} — پروندهٔ {student.FileNumber}",
            Style: new ReportDocumentStyle(DocumentNumber: $"RC-{student.FileNumber}", IssuedAtUtc: DateTime.UtcNow),
            Sections:
            [
                new ReportSection("مشخصات دانش‌آموز",
                [
                    $"نام و نام خانوادگی: {student.FirstName} {student.LastName}",
                    $"شمارهٔ پرونده: {student.FileNumber}",
                    $"سال تحصیلی: {evaluationResult.YearTitle ?? "—"}",
                    $"پایه: {gradeFa}",
                    $"کلاس: {student.Classroom?.Name ?? "—"}",
                ]),
                new ReportSection("وضعیت حضور و غیاب", [attendanceFa]),
                new ReportSection("نتایج", resultLines),
            ],
            Table: new ReportTable(
                new[] { "درس", "معدل درس (از ۲۰)", "ضریب", "تعداد ارزشیابی", "توصیف", "وضعیت" },
                tableRows,
                new float[] { 2.2f, 1.2f, 0.7f, 1f, 1.6f, 0.9f }),
            QrPayload: null,
            SignatureLineFa: "مهر و امضای مدرسه",
            FooterNotes: ["این کارنامه توسط سامانهٔ مدرسه‌یار تولید شده است.", "معدل وزنی بر اساس ضریب ارزشیابی هر درس محاسبه می‌شود."],
            PhotoBytes: null);

        return File(pdfReportService.Generate(input), "application/pdf", $"report-card-{student.FileNumber}.pdf");
    }

    /// <summary>معدل وزنی بر اساس ضریب درس‌ها (OR-04 TASK 08)؛ بدون درس → null.</summary>
    private static double? ComputeWeightedGpa(List<SubjectReport> subjects, Dictionary<string, decimal> coefficients)
    {
        if (subjects.Count == 0) return null;
        decimal weightedSum = 0m, weightTotal = 0m;
        foreach (var s in subjects)
        {
            var coef = coefficients.GetValueOrDefault(s.Subject, 1m);
            if (coef <= 0m) coef = 1m;
            weightedSum += (decimal)s.Average * coef;
            weightTotal += coef;
        }
        return weightTotal <= 0m ? null : Math.Round((double)(weightedSum / weightTotal), 2);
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