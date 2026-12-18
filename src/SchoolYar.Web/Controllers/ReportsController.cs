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
    IFileStorage storage) : Controller
{
    private Guid? SchoolId => Guid.TryParse(User.FindFirst("school_id")?.Value, out var id) ? id : null;

    /// <summary>فهرست گزارش‌های قابل تولید.</summary>
    [HttpGet]
    public IActionResult Index() => View();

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

        var guardians = await (from l in db.StudentGuardians.IgnoreQueryFilters().AsNoTracking()
                               join g in db.Guardians.IgnoreQueryFilters().AsNoTracking() on l.GuardianId equals g.Id
                               where l.StudentId == id && !l.IsDeleted
                               select new { g.FirstName, g.LastName, Rel = l.Relationship.ToString(), l.IsPrimary }).ToListAsync();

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
            FooterNotes: ["این سند توسط سامانهٔ مدرسه‌یار تولید شده است."]);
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

        var grades = await (from sc in db.Scores.IgnoreQueryFilters().AsNoTracking()
                            join e in db.Exams.IgnoreQueryFilters().AsNoTracking() on sc.ExamId equals e.Id
                            where sc.StudentId == id && !sc.IsDeleted && !e.IsDeleted
                            select new { e.Subject, e.Title, sc.ScoreValue, e.MaxScore }).ToListAsync();
        var avg = PortalRules.AverageFrom20(grades.Select(g => (g.ScoreValue, g.MaxScore)));

        var input = new PersianReportInput(
            School: await BuildSchoolHeaderAsync(),
            TitleFa: "کارنامهٔ دانش‌آموز",
            SubtitleFa: $"{student.FirstName} {student.LastName} — {student.AcademicYear?.Title ?? ""}",
            Style: new ReportDocumentStyle(DocumentNumber: "RC-" + student.FileNumber),
            Sections: [new ReportSection("مشخصات", [$"پایه/کلاس: {student.Classroom?.Name ?? "—"}", $"معدل کل (از ۲۰): {avg}"])],
            Table: new ReportTable(
                ["درس", "ارزشیابی", "نمره", "نمره کامل", "درصد"],
                grades.Select(g => new[] { g.Subject, g.Title, g.ScoreValue.ToString("0.##"), g.MaxScore.ToString("0.##"), GradingRules.Percentage(g.ScoreValue, g.MaxScore).ToString("0.1") + "٪" }).ToList()),
            QrPayload: null,
            SignatureLineFa: "امضا و مهر مدیر مدرسه",
            FooterNotes: ["معدل با روش میانگین جفت‌های (نمره، نمره کامل) محاسبه شده است."]);
        return File(pdf.Generate(input), "application/pdf", $"reportcard-{student.FileNumber}.pdf");
    }

    /// <summary>برنامهٔ هفتگی کلاس — PDF افقی.</summary>
    [HttpGet]
    public async Task<IActionResult> WeeklySchedulePdf(Guid classroomId)
    {
        var classroom = await db.Classrooms.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == classroomId && c.SchoolId == SchoolId && !c.IsDeleted);
        if (classroom is null) return NotFound();
        var slots = await db.ScheduleSlots.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.ClassroomId == classroomId)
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

    private static string StudentStatusFa(StudentStatus s) => s switch
    {
        StudentStatus.Active => "مشغول به تحصیل",
        StudentStatus.Pending => "در انتظار پذیرش",
        StudentStatus.Transferred => "منتقل‌شده",
        StudentStatus.Graduated => "فارغ‌التحصیل",
        StudentStatus.Withdrawn => "انصراف",
        _ => s.ToString(),
    };

    private static string RelationshipFa(string r) => r switch
    {
        "Father" => "پدر", "Mother" => "مادر", "Grandfather" => "پدربزرگ",
        "Grandmother" => "مادربزرگ", _ => "سایر",
    };
}
