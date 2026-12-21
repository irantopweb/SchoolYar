using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Domain.Services;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Services;
using SchoolYar.Web.Security;

namespace SchoolYar.Web.Controllers;

/// <summary>
/// چاپ حرفه‌ای و تولید PDF (Phase 3.8) — زیرساخت مشترک گزارش‌های فارسی/RTL با
/// QuestPDF + فونت Vazirmatn (Embed). سند واقعی تولید می‌شود (نه تصویر صفحهٔ وب)؛
/// سربرگ با لوگو و اطلاعات مدرسه، تاریخ صدور شمسی، شماره صفحه و جای امضا.
/// </summary>
[Authorize]
[HasPermission(Permissions.ReportPrint)]
public class ReportsController(
    SchoolYarDbContext db,
    IPdfReportService pdf,
    IFileStorage storage,
    SchoolYar.Infrastructure.Services.IAcademicEvaluationService evaluation,
    SchoolYar.Web.Services.IEducationAccessService access) : Controller
{
    private Guid? SchoolId => Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    // ===== OR-06 TASK 01: سیاست مشترک دسترسی برای گزارش‌ها (معلم فقط محدودهٔ تدریس خود) =====
    private string ActiveRoleClaim => User.FindFirst("active_role")?.Value ?? "";

    /// <summary>دیدنی دانش‌آموز در گزارش‌ها: معلم فقط دانش‌آموزان کلاس‌های تحت تدریس خود؛ مدیر/کادر همه.</summary>
    private async Task<bool> CanViewStudentInReportsAsync(Guid studentId)
    {
        var uid = Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var g) ? g : (Guid?)null;
        var (isTeacher, staffId) = await access.GetTeacherScopeAsync(ActiveRoleClaim, uid);
        if (!isTeacher || staffId is null) return true;
        var taught = await access.TaughtClassroomIdsAsync(staffId.Value);
        return await db.Students.IgnoreQueryFilters().AsNoTracking()
            .AnyAsync(s => s.Id == studentId && s.ClassroomId != null && taught.Contains(s.ClassroomId.Value) && !s.IsDeleted);
    }

    /// <summary>همان سیاست برای کلاس (رستری/برنامهٔ هفتگی کلاس).</summary>
    private async Task<bool> CanViewClassroomInReportsAsync(Guid classroomId)
    {
        var uid = Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var g) ? g : (Guid?)null;
        var (isTeacher, staffId) = await access.GetTeacherScopeAsync(ActiveRoleClaim, uid);
        if (!isTeacher || staffId is null) return true;
        var taught = await access.TaughtClassroomIdsAsync(staffId.Value);
        return taught.Contains(classroomId);
    }

    /// <summary>فهرست گزارش‌های قابل تولید + انتخابگر دانش‌آموز/کلاس/سال (داده واقعی از پایگاه داده).</summary>
    [HttpGet]
    public async Task<IActionResult> Index(Guid? yearId, int? grade, Guid? classroomId, string? search)
    {
        var sid = SchoolId;
        var model = new SchoolYar.Web.ViewModels.ReportsIndexViewModel
        {
            SelectedYearId = yearId?.ToString(),
            SelectedGrade = grade?.ToString(),
            SelectedClassId = classroomId?.ToString(),
            SearchTerm = search,
        };
        if (sid is null) return View(model);

        // OR-06 TASK 01: فهرست گزارش‌ها برای معلم فقط کلاس‌ها و دانش‌آموزان تحت تدریس اوست
        var (isTeacherR, staffIdR) = await access.GetTeacherScopeAsync(ActiveRoleClaim,
            Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var uidR) ? uidR : null);
        var restrict = isTeacherR && staffIdR is not null;
        List<Guid> restrictedTo = [];
        if (restrict && staffIdR is not null) restrictedTo = await access.TaughtClassroomIdsAsync(staffIdR.Value);

        // سال‌های تحصیلی مدرسه (برای فیلتر نمایشی)
        var years = await db.AcademicYears.IgnoreQueryFilters().AsNoTracking()
            .Where(y => y.SchoolId == sid && !y.IsDeleted)
            .OrderByDescending(y => y.StartJalaliYear)
            .Select(y => new { y.Id, y.Title, y.IsCurrent })
            .ToListAsync();
        model.Years = years.Select(y => new SchoolYar.Web.ViewModels.ReportYearOption { Id = y.Id, Title = y.Title, IsCurrent = y.IsCurrent }).ToList();

        // کلاس‌های فعال (+پایه برای فیلتر زنجیره‌ای)
        var classrooms = await db.Classrooms.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.SchoolId == sid && c.IsActive && !c.IsDeleted)
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name)
            .Select(c => new { c.Id, c.Name, c.GradeLevel })
            .ToListAsync();
        if (restrict) classrooms = classrooms.Where(c => restrictedTo.Contains(c.Id)).ToList();
        model.Classrooms = classrooms.Select(c => new SchoolYar.Web.ViewModels.ReportClassroomOption { Id = c.Id, Name = c.Name, GradeLevel = c.GradeLevel }).ToList();
        model.GradeLevels = model.Classrooms.Select(c => c.GradeLevel).Distinct().OrderBy(g => g).ToList();
        if (model.Classrooms.Count == 0)
            model.ClassroomsEmptyReason = "کلاس فعالی در این مدرسه تعریف نشده است. از صفحه «پایه‌ها و کلاس‌ها» کلاس فعال کنید.";

        // دانش‌آموزان فعال (با کلاس و پایه برای فیلتر)
        var studentQuery = db.Students.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.SchoolId == sid && s.Status == StudentStatus.Active && !s.IsDeleted);
        if (classroomId is Guid cid) studentQuery = studentQuery.Where(s => s.ClassroomId == cid);
        if (grade is int gl) studentQuery = studentQuery.Where(s => s.Classroom != null && s.Classroom.GradeLevel == gl);
        if (restrict) studentQuery = studentQuery.Where(s => s.ClassroomId != null && restrictedTo.Contains(s.ClassroomId.Value));
        var students = await studentQuery
            .OrderBy(s => s.FileNumber)
            .Select(s => new { s.Id, Name = s.FirstName + " " + s.LastName, s.FileNumber, s.ClassroomId, ClassroomName = s.Classroom != null ? s.Classroom.Name : null, GradeLevel = s.Classroom != null ? s.Classroom.GradeLevel : 0 })
            .ToListAsync();
        model.Students = students.Select(s => new SchoolYar.Web.ViewModels.ReportStudentOption { Id = s.Id, Name = s.Name, FileNumber = s.FileNumber, ClassroomId = s.ClassroomId, ClassroomName = s.ClassroomName, GradeLevel = s.GradeLevel }).ToList();
        if (model.Students.Count == 0)
        {
            model.StudentsEmptyReason = (grade is not null || classroomId is not null)
                ? "با فیلترهای انتخاب‌شده دانش‌آموز فعالی یافت نشد. فیلتر پایه/کلاس را تغییر دهید یا جست‌وجو را خالی کنید."
                : "دانش‌آموز فعالی ثبت نشده است. ابتدا از صفحه «دانش‌آموزان» دانش‌آموز ثبت یا فعال کنید.";
        }
        return View(model);
    }

    private async Task<ReportSchoolHeader> BuildSchoolHeaderAsync()
    {
        var school = await db.Schools.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.SchoolId == SchoolId);
        byte[]? logo = null;
        if (!string.IsNullOrWhiteSpace(school?.LogoPath))
        {
            try
            {
                var s = await storage.OpenReadAsync(school.LogoPath);
                if (s is not null) { using (s) { var ms = new MemoryStream(); await s.CopyToAsync(ms); logo = ms.ToArray(); } }
            }
            catch { /* لوگوی قدیمی/نامعتبر */ }
        }
        return new ReportSchoolHeader(
            school?.DisplayName ?? school?.Name ?? "مدرسه‌یار",
            school?.SchoolCode ?? school?.ShortName,
            school?.Address, school?.Phone, school?.Email, school?.Website, logo);
    }

    /// <summary>پروندهٔ کامل دانش‌آموز — PDF رسمی (با سربرگ و تاریخ شمسی).</summary>
    [HttpGet]
    public async Task<IActionResult> StudentProfilePdf(Guid id)
    {
        var student = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .Include(s => s.Classroom).Include(s => s.AcademicYear)
            .FirstOrDefaultAsync(s => s.Id == id && s.SchoolId == SchoolId && !s.IsDeleted);
        if (student is null) return NotFound();
        if (!await CanViewStudentInReportsAsync(id)) return Forbid(); // OR-06 TASK 01

        var guardians = await (from l in db.StudentGuardians.IgnoreQueryFilters().AsNoTracking()
                               join g in db.Guardians.IgnoreQueryFilters().AsNoTracking() on l.GuardianId equals g.Id
                               where l.StudentId == id && !l.IsDeleted
                               select new { g.FirstName, g.LastName, Rel = l.Relationship.ToString(), l.IsPrimary }).ToListAsync();

        // تصویر دانش‌آموز در سند پرونده (Phase 3.2 §2 — «نمایش تصویر»)
        byte[]? profilePhoto = null;
        if (!string.IsNullOrWhiteSpace(student.PhotoPath))
        {
            try
            {
                var s = await storage.OpenReadAsync(student.PhotoPath);
                if (s is not null) { using (s) { var ms = new MemoryStream(); await s.CopyToAsync(ms); profilePhoto = ms.ToArray(); } }
            }
            catch { }
        }

        var input = new PersianReportInput(
            School: await BuildSchoolHeaderAsync(),
            TitleFa: "پروندهٔ کامل دانش‌آموز",
            SubtitleFa: $"{student.FirstName} {student.LastName} — پروندهٔ {student.FileNumber}",
            Style: new ReportDocumentStyle(DocumentNumber: "PRF-" + student.FileNumber),
            Sections:
            [
                new ReportSection("اطلاعات هویتی",
                [
                    $"نام و نام خانوادگی: {student.FirstName} {student.LastName}",
                    $"نام پدر: {student.FatherName ?? "—"}    کد ملی: {student.NationalId ?? "—"}",
                    $"تاریخ تولد: {PersianDateHelper.ToJalaliString(student.BirthDate)}    محل تولد: {student.BirthPlace ?? "—"}",
                    $"شناسنامه: {student.BirthCertificateNumber ?? "—"}    محل صدور: {student.BirthCertificateIssuingPlace ?? "—"}",
                    $"تابعیت: {student.Citizenship}    وضعیت: {StudentStatusFa(student.Status)}",
                ]),
                new ReportSection("اطلاعات تماس",
                [
                    $"تلفن منزل: {student.HomePhone ?? "—"}    همراه: {student.Mobile ?? "—"}",
                    $"آدرس: {student.Address ?? "—"}",
                    $"استان: {student.Province ?? "—"}    شهر: {student.City ?? "—"}    کد پستی: {student.PostalCode ?? "—"}",
                    $"تماس اضطراری: {student.EmergencyContactName ?? "—"} {student.EmergencyContactPhone ?? "—"}",
                ]),
                new ReportSection("اطلاعات آموزشی",
                [
                    $"سال تحصیلی: {student.AcademicYear?.Title ?? "—"}    پایه/کلاس: {student.Classroom?.Name ?? "—"}",
                    $"تاریخ ثبت‌نام: {(student.EnrollmentDate is DateTime ed ? PersianDateHelper.ToJalaliString(ed) : "—")}",
                    $"والدین/سرپرستان: {string.Join("، ", guardians.Select(g => $"{g.FirstName} {g.LastName} ({RelationshipFa(g.Rel)})"))}",
                ]),
            ],
            Table: null,
            QrPayload: null,
            SignatureLineFa: "امضا و مهر مدیر مدرسه",
            FooterNotes: ["این سند توسط سامانهٔ مدرسه‌یار تولید شده است."],
            PhotoBytes: profilePhoto);
        return File(pdf.Generate(input), "application/pdf", $"profile-{student.FileNumber}.pdf");
    }

    /// <summary>کارنامهٔ دانش‌آموز — PDF (جدول نمرات + معدل).</summary>
    [HttpGet]
    public async Task<IActionResult> ReportCardPdf(Guid id)
    {
        var student = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .Include(s => s.Classroom).Include(s => s.AcademicYear)
            .FirstOrDefaultAsync(s => s.Id == id && s.SchoolId == SchoolId && !s.IsDeleted);
        if (student is null) return NotFound();
        if (!await CanViewStudentInReportsAsync(id)) return Forbid(); // OR-06 TASK 01

        // Phase 4 §4: معدل/رتبه با سرویس مرکزی (قواعد یکسان با کارنامهٔ صفحه‌ای)
        var evaluationResult = await evaluation.EvaluateAsync(student.Id, SchoolId!.Value);
        var gradesQuery = db.Scores.IgnoreQueryFilters().AsNoTracking()
            .Where(sc => sc.StudentId == id && !sc.IsDeleted && !sc.Exam.IsDeleted);
        if (evaluationResult.YearId is Guid ey) gradesQuery = gradesQuery.Where(sc => sc.Exam.AcademicYearId == ey);
        var grades = await gradesQuery
            .Select(sc => new { sc.Exam.Subject, sc.Exam.Title, sc.ScoreValue, sc.Exam.MaxScore }).ToListAsync();

        var input = new PersianReportInput(
            School: await BuildSchoolHeaderAsync(),
            TitleFa: "کارنامهٔ دانش‌آموز",
            SubtitleFa: $"{student.FirstName} {student.LastName} — {evaluationResult.YearTitle ?? student.AcademicYear?.Title ?? ""}",
            Style: new ReportDocumentStyle(DocumentNumber: "RC-" + student.FileNumber),
            Sections: [new ReportSection("مشخصات", [$"پایه/کلاس: {student.Classroom?.Name ?? "—"}", $"معدل کل (از ۲۰): {(evaluationResult.Gpa?.ToString("0.##") ?? "محاسبه نشده")}"])],
            Table: new ReportTable(
                ["درس", "ارزشیابی", "نمره", "نمره کامل", "درصد"],
                grades.Select(g => new[] { g.Subject, g.Title, g.ScoreValue.ToString("0.##"), g.MaxScore.ToString("0.##"), GradingRules.Percentage(g.ScoreValue, g.MaxScore).ToString("0.#") + "٪" }).ToList()),
            QrPayload: null,
            SignatureLineFa: "امضا و مهر مدیر مدرسه",
            FooterNotes: grades.Count > 0
                ? ["معدل با میانگین نمره‌های نرمال‌شده به مقیاس ۲۰ محاسبه شده است.", evaluationResult.ReasonFa ?? ""]
                : [evaluationResult.ReasonFa ?? "نمرهٔ معتبری برای این دانش‌آموز در این سال تحصیلی ثبت نشده است."]);
        return File(pdf.Generate(input), "application/pdf", $"reportcard-{student.FileNumber}.pdf");
    }

    /// <summary>برنامهٔ هفتگی کلاس — PDF افقی.</summary>
    [HttpGet]
    public async Task<IActionResult> WeeklySchedulePdf(Guid id)
    {
        var classroom = await db.Classrooms.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id && c.SchoolId == SchoolId && !c.IsDeleted);
        if (classroom is null) return NotFound();
        if (!await CanViewClassroomInReportsAsync(id)) return Forbid(); // OR-06 TASK 01
        var slots = await db.ScheduleSlots.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.ClassroomId == id)
            .Include(s => s.Subject).Include(s => s.TeacherStaff)
            .OrderBy(s => s.DayOfWeek).ThenBy(s => s.PeriodIndex).ToListAsync();

        var rows = new List<string[]>();
        for (var p = 1; p <= 8; p++)
        {
            var row = new string[7];
            row[0] = "زنگ " + p.ToString("00");
            for (var d = 0; d < 6; d++)
            {
                var slot = slots.FirstOrDefault(s => s.DayOfWeek == d && s.PeriodIndex == p);
                row[d + 1] = slot is null ? "—" : $"{slot.Subject?.Name}";
            }
            rows.Add(row);
        }
        var input = new PersianReportInput(
            School: await BuildSchoolHeaderAsync(),
            TitleFa: "برنامهٔ هفتگی کلاس",
            SubtitleFa: classroom.Name,
            Style: new ReportDocumentStyle(Landscape: true, DocumentNumber: "WS-" + classroom.Id.ToString("N")[..6]),
            Sections: [],
            Table: new ReportTable(["زنگ", "شنبه", "یکشنبه", "دوشنبه", "سه‌شنبه", "چهارشنبه", "پنجشنبه"], rows),
            QrPayload: null,
            SignatureLineFa: "امضا و مهر مدرسه",
            FooterNotes: null);
        return File(pdf.Generate(input), "application/pdf", $"schedule-{classroom.Name}.pdf");
    }

    /// <summary>کارت دانش‌آموزی — PDF با QR (توکن تصادفی، بدون اطلاعات شخصی).</summary>
    [HttpGet]
    public async Task<IActionResult> StudentCardPdf(Guid id)
    {
        var student = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .Include(s => s.Classroom).Include(s => s.AcademicYear)
            .FirstOrDefaultAsync(s => s.Id == id && s.SchoolId == SchoolId && !s.IsDeleted);
        if (student is null) return NotFound();
        if (!await CanViewStudentInReportsAsync(id)) return Forbid(); // OR-06 TASK 01

        // توکن کارت: get-or-create (تصادفی، قابل ابطال، فاقد اطلاعات شخصی)
        var token = await db.StudentCardTokens.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(t => t.StudentId == id && t.RevokedAtUtc == null
                && (t.ExpiresAtUtc == null || t.ExpiresAtUtc > DateTime.UtcNow));
        if (token is null)
        {
            token = new StudentCardToken
            {
                SchoolId = SchoolId!.Value, StudentId = id,
                Token = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24))
                    .TrimEnd('=').Replace('+', '-').Replace('/', '_'),
                IssuedAtUtc = DateTime.UtcNow,
            };
            db.StudentCardTokens.Add(token);
            await db.SaveChangesAsync();
        }

        byte[]? photo = null;
        if (!string.IsNullOrWhiteSpace(student.PhotoPath))
        {
            try
            {
                var s = await storage.OpenReadAsync(student.PhotoPath);
                if (s is not null) { using (s) { var ms = new MemoryStream(); await s.CopyToAsync(ms); photo = ms.ToArray(); } }
            }
            catch { }
        }

        var card = new StudentCardData(
            School: await BuildSchoolHeaderAsync(),
            FullNameFa: student.FirstName + " " + student.LastName,
            FileNumber: student.FileNumber,
            GradeClassName: student.Classroom?.Name,
            AcademicYearFa: student.AcademicYear?.Title ?? "—",
            ExpiryFa: token.ExpiresAtUtc is DateTime exp ? PersianDateHelper.ToJalaliString(exp) : null,
            QrPayload: "SchoolYar:Card:" + token.Token,
            PhotoBytes: photo);
        return File(pdf.GenerateStudentCardPdf(card), "application/pdf", $"card-{student.FileNumber}.pdf");
    }

    // ===================== Phase 3.1: اسناد رسمی جدید =====================

    /// <summary>خلاصهٔ پروندهٔ دانش‌آموز — PDF یک‌صفحه‌ای.</summary>
    [HttpGet]
    public async Task<IActionResult> StudentSummaryPdf(Guid id)
    {
        var student = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .Include(s => s.Classroom).Include(s => s.AcademicYear)
            .FirstOrDefaultAsync(s => s.Id == id && s.SchoolId == SchoolId && !s.IsDeleted);
        if (student is null) return NotFound();
        if (!await CanViewStudentInReportsAsync(id)) return Forbid(); // OR-06 TASK 01
        var guardians = await (from l in db.StudentGuardians.IgnoreQueryFilters().AsNoTracking()
                               join g in db.Guardians.IgnoreQueryFilters().AsNoTracking() on l.GuardianId equals g.Id
                               where l.StudentId == id && !l.IsDeleted
                               select g.FirstName + " " + g.LastName + " (" + RelationshipFa(l.Relationship.ToString()) + ")").ToListAsync();
        var input = new PersianReportInput(
            School: await BuildSchoolHeaderAsync(),
            TitleFa: "خلاصهٔ پروندهٔ دانش‌آموز",
            SubtitleFa: $"{student.FirstName} {student.LastName} — پروندهٔ {student.FileNumber}",
            Style: new ReportDocumentStyle(DocumentNumber: "SUM-" + student.FileNumber),
            Sections:
            [
                new ReportSection("مشخصات",
                [
                    $"نام و نام خانوادگی: {student.FirstName} {student.LastName}",
                    $"کد ملی: {student.NationalId ?? "—"}    تاریخ تولد: {PersianDateHelper.ToJalaliString(student.BirthDate)}",
                    $"کلاس: {student.Classroom?.Name ?? "—"}    سال تحصیلی: {student.AcademicYear?.Title ?? "—"}",
                    $"والدین/سرپرستان: {(guardians.Count > 0 ? string.Join("، ", guardians) : "—")}",
                ]),
            ],
            Table: null, QrPayload: null,
            SignatureLineFa: "امضا و مهر مدیر مدرسه",
            FooterNotes: ["این خلاصه برای ارائهٔ سریع وضعیت دانش‌آموز است."]);
        return File(pdf.Generate(input), "application/pdf", $"summary-{student.FileNumber}.pdf");
    }

    /// <summary>فرم ثبت‌نام دانش‌آموز — PDF رسمی با جدول فیلدها و جای امضا.</summary>
    [HttpGet]
    public async Task<IActionResult> EnrollmentFormPdf(Guid id)
    {
        var student = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .Include(s => s.Classroom).Include(s => s.AcademicYear)
            .FirstOrDefaultAsync(s => s.Id == id && s.SchoolId == SchoolId && !s.IsDeleted);
        if (student is null) return NotFound();
        if (!await CanViewStudentInReportsAsync(id)) return Forbid(); // OR-06 TASK 01
        var rows = new List<string[]>
        {
            new[] { "نام و نام خانوادگی", student.FirstName + " " + student.LastName },
            new[] { "نام پدر", student.FatherName ?? "—" },
            new[] { "کد ملی", student.NationalId ?? "—" },
            new[] { "تاریخ تولد", PersianDateHelper.ToJalaliString(student.BirthDate) },
            new[] { "شماره پرونده", student.FileNumber },
            new[] { "پایه/کلاس", student.Classroom?.Name ?? "—" },
            new[] { "سال تحصیلی", student.AcademicYear?.Title ?? "—" },
            new[] { "تاریخ ثبت‌نام", student.EnrollmentDate is DateTime ed ? PersianDateHelper.ToJalaliString(ed) : "—" },
            new[] { "آدرس", student.Address ?? "—" },
            new[] { "تلفن تماس", student.Mobile ?? student.HomePhone ?? "—" },
        };
        var input = new PersianReportInput(
            School: await BuildSchoolHeaderAsync(),
            TitleFa: "فرم ثبت‌نام دانش‌آموز",
            SubtitleFa: $"شماره پروندهٔ {student.FileNumber}",
            Style: new ReportDocumentStyle(DocumentNumber: "EF-" + student.FileNumber),
            Sections: [],
            Table: new ReportTable(["فیلد", "مقدار"], rows),
            QrPayload: null,
            SignatureLineFa: "امضا و مهر مدیر مدرسه — تاریخ صدور: " + PersianDateHelper.ToJalaliString(PersianDateHelper.TodayInTimeZone()),
            FooterNotes: null);
        return File(pdf.Generate(input), "application/pdf", $"enrollment-form-{student.FileNumber}.pdf");
    }

    /// <summary>گواهی اشتغال به تحصیل — PDF رسمی.</summary>
    [HttpGet]
    public async Task<IActionResult> CertificatePdf(Guid id)
    {
        var student = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .Include(s => s.Classroom).Include(s => s.AcademicYear)
            .FirstOrDefaultAsync(s => s.Id == id && s.SchoolId == SchoolId && !s.IsDeleted);
        if (student is null) return NotFound();
        if (!await CanViewStudentInReportsAsync(id)) return Forbid(); // OR-06 TASK 01
        var today = PersianDateHelper.TodayInTimeZone();
        var input = new PersianReportInput(
            School: await BuildSchoolHeaderAsync(),
            TitleFa: "گواهی اشتغال به تحصیل",
            SubtitleFa: null,
            Style: new ReportDocumentStyle(DocumentNumber: "CRT-" + today.ToString("yyyyMMdd") + "-" + student.FileNumber),
            Sections:
            [
                new ReportSection("متن گواهی",
                [
                    $"این گواهی تأیید می‌کند که خانم/آقای {student.FirstName} {student.LastName} با کد ملی {student.NationalId ?? "—"}،",
                    $"دانش‌آموز پایهٔ {student.Classroom?.Name ?? "—"} در سال تحصیلی {student.AcademicYear?.Title ?? "—"} می‌باشد.",
                    $"این گواهی بر اساس درخواست وی صادر شده و ارزش دیگری ندارد.",
                    $"تاریخ صدور: {PersianDateHelper.ToJalaliString(today)}",
                ]),
            ],
            Table: null, QrPayload: null,
            SignatureLineFa: "امضا و مهر مدرسه",
            FooterNotes: ["این گواهی فقط با مهر و امضای مدرسه اعتبار دارد."]);
        return File(pdf.Generate(input), "application/pdf", $"certificate-{student.FileNumber}.pdf");
    }

    /// <summary>گزارش حضور و غیاب دانش‌آموز — PDF (جدول رکوردها + خلاصه).</summary>
    [HttpGet]
    public async Task<IActionResult> AttendanceReportPdf(Guid id, string? from, string? to)
    {
        var student = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .Include(s => s.Classroom)
            .FirstOrDefaultAsync(s => s.Id == id && s.SchoolId == SchoolId && !s.IsDeleted);
        if (student is null) return NotFound();
        if (!await CanViewStudentInReportsAsync(id)) return Forbid(); // OR-06 TASK 01
        var query = db.AttendanceRecords.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.StudentId == id);
        if (PersianDateHelper.TryParseJalali(from, out var f)) query = query.Where(a => a.Date >= f);
        if (PersianDateHelper.TryParseJalali(to, out var t)) query = query.Where(a => a.Date <= t);
        var records = await query.OrderByDescending(a => a.Date).Take(200).ToListAsync();
        var present = records.Count(r => r.Status is AttendanceStatus.Present or AttendanceStatus.Late);
        var rows = records.Select(r => new[]
        {
            PersianDateHelper.ToJalaliString(r.Date),
            AttendanceRules.ToFa(r.Status),
            r.Note ?? "—",
        }).ToList();
        var input = new PersianReportInput(
            School: await BuildSchoolHeaderAsync(),
            TitleFa: "گزارش حضور و غیاب",
            SubtitleFa: $"{student.FirstName} {student.LastName} — {student.Classroom?.Name ?? ""}" +
                       (from is not null || to is not null ? $" — بازه: {(from ?? "آغاز")} تا {(to ?? "امروز")}" : ""),
            Style: new ReportDocumentStyle(DocumentNumber: "ATT-" + student.FileNumber),
            Sections: [new ReportSection("خلاصه",
            [
                $"تعداد رکورد: {records.Count}",
                $"حضور (شامل تأخیر): {present}",
                $"نرخ حضور: {(records.Count == 0 ? 0 : Math.Round(present * 100.0 / records.Count, 1))}٪",
            ])],
            Table: rows.Count > 0 ? new ReportTable(["تاریخ", "وضعیت", "توضیح"], rows) : null,
            QrPayload: null,
            SignatureLineFa: "امضا و مهر مدرسه",
            FooterNotes: null);
        return File(pdf.Generate(input), "application/pdf", $"attendance-{student.FileNumber}.pdf");
    }

    /// <summary>فهرست دانش‌آموزان کلاس — PDF (بدون اطلاعات حساس).</summary>
    [HttpGet]
    public async Task<IActionResult> ClassRosterPdf(Guid id)
    {
        var classroom = await db.Classrooms.IgnoreQueryFilters().AsNoTracking()
            .Include(c => c.AcademicYear)
            .FirstOrDefaultAsync(c => c.Id == id && c.SchoolId == SchoolId && !c.IsDeleted);
        if (classroom is null) return NotFound();
        if (!await CanViewClassroomInReportsAsync(id)) return Forbid(); // OR-06 TASK 01
        var students = await db.Students.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.ClassroomId == id && s.Status == StudentStatus.Active && !s.IsDeleted)
            .OrderBy(s => s.FileNumber).ToListAsync();
        var rows = students.Select((s, i) => new[]
        {
            (i + 1).ToString("00"),
            s.FirstName + " " + s.LastName,
            s.FileNumber,
            s.Gender == Gender.Male ? "پسر" : "دختر",
        }).ToList();
        var input = new PersianReportInput(
            School: await BuildSchoolHeaderAsync(),
            TitleFa: "فهرست دانش‌آموزان کلاس",
            SubtitleFa: $"{classroom.Name} — سال تحصیلی {classroom.AcademicYear?.Title ?? ""}",
            Style: new ReportDocumentStyle(DocumentNumber: "RST-" + classroom.Id.ToString("N")[..6]),
            Sections: [new ReportSection("آمار", [$"تعداد دانش‌آموزان مشغول به تحصیل: {students.Count}"])],
            Table: rows.Count > 0 ? new ReportTable(["ردیف", "نام و نام خانوادگی", "شماره پرونده", "جنسیت"], rows) : null,
            QrPayload: null,
            SignatureLineFa: "امضا و مهر مدرسه",
            FooterNotes: ["این فهرست فاقد اطلاعات حساس دانش‌آموزان است."]);
        return File(pdf.Generate(input), "application/pdf", $"roster-{classroom.Name}.pdf");
    }

    private static string StudentStatusFa(StudentStatus s) => s switch
    {
        StudentStatus.Active => "مشغول به تحصیل",
        StudentStatus.Pending => "در انتظار پذیرش",
        StudentStatus.Transferred => "منتقل‌شده",
        StudentStatus.Graduated => "فارغ‌التحصیل",
        StudentStatus.Withdrawn => "انصراف",
        StudentStatus.Deceased => "فوت‌شده",
        StudentStatus.DroppedOut => "ترک تحصیل",
        StudentStatus.Archived => "بایگانی‌شده",
        _ => s.ToString(),
    };

    private static string RelationshipFa(string r) => r switch
    {
        "Father" => "پدر", "Mother" => "مادر", "Grandfather" => "پدربزرگ",
        "Grandmother" => "مادربزرگ", _ => "سایر",
    };
}
