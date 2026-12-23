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
    SchoolYar.Infrastructure.Services.IPdfReportService pdfReportService,
    SchoolYar.Web.Services.IReportCardSnapshotService snapshots) : Controller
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
            WeightedGpa = evaluationResult.WeightedGpa,
            SubjectCoefficients = evaluationResult.SubjectCoefficients,
            Rank = evaluationResult.Rank,
            ClassSize = evaluationResult.ClassSize,
            OverallPassed = evaluationResult.Gpa is double g && ReportCardRules.IsOverallPassed(g),
            ReasonFa = evaluationResult.ReasonFa,
        };

        // OR-06 TASK 07: نسخه‌های نهایی‌شده و نسخهٔ معتبر فعلی
        var snapList = await snapshots.ListAsync(student.Id, evaluationResult.YearId);
        ViewData["Snapshots"] = snapList;
        ViewData["FinalSnapshot"] = snapList.FirstOrDefault(s => s.Status == ReportCardSnapshotStatus.Final);
        ViewData["RequiresReason"] = ReportCardSnapshotRules.RequiresReason(snapList);

        // OR-06.2 TASK 02: شرط صدور کارنامهٔ رسمی (هم‌راستا با اعتبارسنجی سمت سرور در FinalizeOfficial):
        // فقدان نمرهٔ معتبر منتشرشده = مانع؛ دکمهٔ نهایی‌سازی در UI غیرفعال + پیام دلیل فارسی نمایش داده می‌شود.
        var hasValidScores = evaluationResult.Subjects.Count > 0;
        ViewData["CanFinalize"] = hasValidScores;
        ViewData["FinalizeBlockReasonFa"] = hasValidScores
            ? null
            : "برای این دانش‌آموز در سال انتخاب‌شده نمرهٔ معتبرِ منتشرشده‌ای وجود ندارد؛ ابتدا نمرات را ثبت و منتشر کنید، سپس کارنامه را نهایی کنید."
                + (string.IsNullOrWhiteSpace(evaluationResult.ReasonFa) ? "" : $" ({evaluationResult.ReasonFa})");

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

        // ---------- ضریب هر درس از سرویس مرکزی (OR-05 TASK A04/A05؛ منبع واقعی: Subject.Coefficient) ----------
        var subjectCoefficients = evaluationResult.SubjectCoefficients;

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

        // OR-05 TASK A04: معدل وزنی از قاعدهٔ مشترک سرویس مرکزی — یکسان با کارنامه وب و پنل والد/دانش‌آموز
        var weightedGpa = evaluationResult.WeightedGpa;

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
                null),
            QrPayload: null,
            SignatureLineFa: "مهر و امضای مدرسه",
            FooterNotes: ["این کارنامه توسط سامانهٔ مدرسه‌یار تولید شده است.", "معدل وزنی بر اساس ضریب تعریف‌شدهٔ هر درس محاسبه می‌شود (پیش‌فرض ۱)."],
            PhotoBytes: null);

        return File(pdfReportService.Generate(input), "application/pdf", $"report-card-{student.FileNumber}.pdf");
    }

    // ---------- OR-06 TASK 07: نهایی‌سازی کارنامهٔ رسمی ----------
    [HttpPost]
    [HasPermission(Permissions.GradingManage)]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> FinalizeOfficial(Guid id, Guid? yearId, string? reasonFa)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();

        // OR-06.2 TASK 02: هم‌راستایی با ویو Card و PDF — سال نمایشی کاربر (کوکی) وقتی yearId صریح نیست
        // (پیش‌تر FinalizeOfficial سال دانش‌آموز را می‌گرفت و با آنچه کاربر در UI می‌دید اختلاف داشت).
        var effectiveYear = yearId ?? await SchoolYar.Web.Services.AcademicYearContext.ResolveDisplayYearAsync(Request.Cookies, sid.Value, db);

        var finalBefore = await snapshots.GetFinalAsync(id, effectiveYear);
        if (finalBefore is not null && string.IsNullOrWhiteSpace(reasonFa))
        {
            TempData["Error"] = "برای صدور مجدد (اصلاح) کارنامهٔ نهایی، ثبت دلیل الزامی است.";
            return RedirectToAction(nameof(Card), new { id, yearId = effectiveYear });
        }

        // OR-06.1 TASK 06 / OR-06.2 TASK 02: اعتبارسنجی سمت سرور (نه فقط غیرفعال‌کردن دکمه در UI)
        // کارنامهٔ فاقد نمرهٔ معتبرِ منتشرشده نباید به‌عنوان کارنامهٔ رسمی نهایی صادر شود.
        var evalCheck = await evaluation.EvaluateAsync(id, sid.Value, effectiveYear);
        if (evalCheck.Subjects.Count == 0)
        {
            TempData["Error"] = "برای این دانش‌آموز در سال انتخاب‌شده نمرهٔ معتبرِ منتشرشده‌ای وجود ندارد؛ ابتدا نمرات را ثبت و منتشر کنید، سپس کارنامه را نهایی کنید."
                + (string.IsNullOrWhiteSpace(evalCheck.ReasonFa) ? "" : $" ({evalCheck.ReasonFa})");
            return RedirectToAction(nameof(Card), new { id, yearId = effectiveYear });
        }

        try
        {
            var issuedBy = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "";
            var issuedByName = User.FindFirst("full_name")?.Value ?? User.Identity?.Name ?? "";
            var snap = await snapshots.FinalizeAsync(sid.Value, id, effectiveYear, reasonFa, issuedBy, issuedByName);
            TempData["Success"] = $"کارنامهٔ رسمی (نسخهٔ {snap.Version}) صادر و ثبت شد.";
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Card), new { id, yearId = effectiveYear });
    }

    /// <summary>نمایش یک نسخهٔ نهایی‌شدهٔ کارنامه (قابل چاپ) + فهرست نسخه‌ها.</summary>
    [HttpGet]
    [HasPermission(Permissions.GradingView)]
    public async Task<IActionResult> Snapshot(Guid id)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();

        var snap = await snapshots.GetAsync(id);
        if (snap is null || snap.SchoolId != sid.Value) return NotFound();

        var school = await db.Schools.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.SchoolId == sid.Value);
        var versions = await snapshots.ListAsync(snap.StudentId, snap.AcademicYearId);

        var vm = new ReportCardSnapshotViewModel
        {
            Snapshot = snap,
            Rows = snapshots.ReadRows(snap),
            SchoolName = school?.DisplayName ?? school?.Name ?? "مدرسه",
            PrincipalName = school?.PrincipalName,
            Versions = versions,
        };
        ViewData["Title"] = $"کارنامهٔ نهایی — {snap.StudentName}";
        return View(vm);
    }

    /// <summary>PDF کارنامهٔ نهایی‌شده از دادهٔ اسنپ‌شات (مستقل از ضریب و سیاست جاری).</summary>
    [HttpGet]
    [HasPermission(Permissions.GradingView)]
    public async Task<IActionResult> SnapshotPdf(Guid id)
    {
        var sid = SchoolId;
        if (sid is null) return NotFound();

        var snap = await snapshots.GetAsync(id);
        if (snap is null || snap.SchoolId != sid.Value) return NotFound();

        var school = await db.Schools.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.SchoolId == sid.Value);
        byte[]? logo = null;
        if (!string.IsNullOrWhiteSpace(school?.LogoPath))
        {
            try { var ls = await fileStorage.OpenReadAsync(school!.LogoPath); if (ls is not null) { using (ls) { var ms = new MemoryStream(); await ls.CopyToAsync(ms); logo = ms.ToArray(); } } } catch { }
        }
        var header = new ReportSchoolHeader(school?.DisplayName ?? school?.Name ?? "مدرسه", school?.SchoolCode, school?.Address, school?.Phone, school?.Email, school?.Website, logo);

        var rows = snapshots.ReadRows(snap);
        var tableRows = rows.Select(r => new[]
        {
            r.Subject,
            r.Average.ToString("0.##"),
            r.Coefficient.ToString("0.#"),
            r.ExamCount.ToString(),
            r.Description,
            r.Passed ? "قبول" : "مشروط",
        }).ToList();

        var resultLines = new List<string>
        {
            snap.Gpa is decimal g ? $"معدل کل (ساده): {g:0.##} از ۲۰" : "معدل کل: محاسبه نشده (فقدان نمرهٔ معتبر).",
            snap.WeightedGpa is decimal wg ? $"معدل وزنی (بر اساس ضریب درس‌ها): {wg:0.##} از ۲۰" : "معدل وزنی: محاسبه نشده.",
            snap.Rank is int rk ? $"رتبه در کلاس: {rk} از {snap.ClassSize}" : "رتبه: محاسبه نشده (فقدان نمرهٔ معتبر).",
        };

        var input = new PersianReportInput(
            School: header,
            TitleFa: "کارنامهٔ تحصیلی — نسخهٔ نهایی",
            SubtitleFa: $"{snap.StudentName} — پروندهٔ {snap.FileNumber} — نسخهٔ {snap.Version}",
            Style: new ReportDocumentStyle(DocumentNumber: $"RC-{snap.FileNumber}-V{snap.Version}", IssuedAtUtc: snap.IssuedAtUtc),
            Sections:
            [
                new ReportSection("مشخصات دانش‌آموز",
                [
                    $"نام و نام خانوادگی: {snap.StudentName}",
                    $"شمارهٔ پرونده: {snap.FileNumber}",
                    $"سال تحصیلی: {snap.AcademicYearTitle}",
                    $"کلاس: {snap.ClassName ?? "—"}",
                ]),
                new ReportSection("نتیجهٔ نهایی", resultLines),
            ],
            Table: new ReportTable(
                ["درس", "معدل درس (از ۲۰)", "ضریب", "تعداد ارزشیابی", "توصیف", "وضعیت"],
                tableRows, null),
            QrPayload: null,
            SignatureLineFa: "مهر و امضای مدرسه",
            FooterNotes:
            [
                $"این نسخه در تاریخ {SchoolYar.Domain.Services.PersianDateHelper.ToJalaliDateTimeString(snap.IssuedAtUtc)} صادر شده است.",
                snap.PolicyNoteFa ?? "",
            ],
            PhotoBytes: null);

        return File(pdfReportService.Generate(input), "application/pdf", $"report-card-final-{snap.FileNumber}-v{snap.Version}.pdf");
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