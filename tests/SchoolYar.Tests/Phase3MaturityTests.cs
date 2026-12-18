using SchoolYar.Domain.Entities;
using SchoolYar.Infrastructure.Services;
using Xunit;

namespace SchoolYar.Tests;

/// <summary>
/// آزمون‌های سبک Phase 3 (قواعد دامنه + تصویر + PDF) — بدون موتور و بدون دیتابیس.
/// اجرای سبک: dotnet test --filter "Category!=Engine&amp;Category!=Benchmark"
/// </summary>
public class Phase3MaturityTests
{
    // ---------- چرخهٔ حیات تکلیف ----------
    [Fact]
    public void HomeworkRules_Transitions()
    {
        Assert.True(HomeworkRules.CanTransition(HomeworkStatus.Draft, HomeworkStatus.Published));
        Assert.True(HomeworkRules.CanTransition(HomeworkStatus.Published, HomeworkStatus.Closed));
        Assert.True(HomeworkRules.CanTransition(HomeworkStatus.Closed, HomeworkStatus.Published)); // بازگشایی
        Assert.False(HomeworkRules.CanTransition(HomeworkStatus.Draft, HomeworkStatus.Closed));
        Assert.False(HomeworkRules.CanTransition(HomeworkStatus.Archived, HomeworkStatus.Published));
    }

    [Fact]
    public void HomeworkRules_CanSubmit()
    {
        var hw = new Homework { Status = HomeworkStatus.Published, DueAtUtc = DateTime.UtcNow.AddDays(1), AllowLateSubmission = true, AllowResubmission = false };
        Assert.True(HomeworkRules.CanSubmit(hw, SubmissionStatus.NotSubmitted, DateTime.UtcNow));
        Assert.False(HomeworkRules.CanSubmit(hw, SubmissionStatus.Graded, DateTime.UtcNow));
        Assert.False(HomeworkRules.CanSubmit(hw, SubmissionStatus.Submitted, DateTime.UtcNow));
        hw.Status = HomeworkStatus.Draft;
        Assert.False(HomeworkRules.CanSubmit(hw, SubmissionStatus.NotSubmitted, DateTime.UtcNow)); // پیش‌نویس قابل تحویل نیست
    }

    [Fact]
    public void HomeworkRules_LateDetection()
    {
        var hw = new Homework { Status = HomeworkStatus.Published, DueAtUtc = DateTime.UtcNow.AddHours(-1) };
        Assert.True(HomeworkRules.IsLate(hw, DateTime.UtcNow));
        hw.DueAtUtc = DateTime.UtcNow.AddDays(1);
        Assert.False(HomeworkRules.IsLate(hw, DateTime.UtcNow));
    }

    // ---------- تقویم ----------
    [Fact]
    public void CalendarRules_RecurrenceExpansion()
    {
        var evt = new SchoolCalendarEvent
        {
            Title = "t", StartUtc = new DateTime(2026, 1, 1, 8, 0, 0, DateTimeKind.Utc),
            Recurrence = CalendarRecurrence.Daily, RecurrenceUntilUtc = new DateTime(2026, 1, 6, 0, 0, 0, DateTimeKind.Utc),
        };
        var occurrences = CalendarRules.ExpandOccurrences(evt, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 1, 10, 0, 0, 0, DateTimeKind.Utc));
        Assert.Equal(5, occurrences.Count); // ۱ تا ۵ ژانویه (until=۵)
    }

    [Fact]
    public void CalendarRules_AudienceFilter()
    {
        var evt = new SchoolCalendarEvent { Title = "t", AudienceCsv = "Student,Parent" };
        Assert.True(CalendarRules.IsVisibleTo(evt, "Student"));
        Assert.True(CalendarRules.IsVisibleTo(evt, "Parent"));
        Assert.False(CalendarRules.IsVisibleTo(evt, "Teacher"));
        var open = new SchoolCalendarEvent { Title = "t", AudienceCsv = "" };
        Assert.True(CalendarRules.IsVisibleTo(open, "Teacher")); // خالی = همه
    }

    // ---------- مدارک و فایل‌ها ----------
    [Fact]
    public void DocumentRules_Extensions()
    {
        Assert.True(DocumentRules.IsExtensionAllowed("photo.JPG"));
        Assert.True(DocumentRules.IsExtensionAllowed("report.pdf"));
        Assert.False(DocumentRules.IsExtensionAllowed("malware.exe"));   // اجرایی هرگز مجاز نیست
        Assert.False(DocumentRules.IsExtensionAllowed("script.ps1"));
        Assert.False(DocumentRules.IsExtensionAllowed("noextension"));
        Assert.True(DocumentRules.IsExtensionAllowed("doc.docx", ["docx"]));
        Assert.False(DocumentRules.IsExtensionAllowed("doc.pdf", ["docx"]));
    }

    // ---------- تکمیل پرونده ----------
    [Fact]
    public void ProfileCompleteness_Weighted()
    {
        int empty = ProfileCompleteness.ComputePercent(null, null, null, null, null, -1, null, null, null, null, null, null, null, null, false, false);
        Assert.Equal(0, empty);
        int full = ProfileCompleteness.ComputePercent("علی", "رضایی", "S1000", "0073571296", new DateTime(2010, 1, 1), 0,
            "حسین", "شماره", "آدرس", "09121234567", "پدر", "تهران", "تهران", "ندارد", true, true);
        Assert.Equal(100, full);
    }

    // ---------- پردازش تصویر (ImageSharp) ----------
    private static readonly byte[] ValidPng1x1 = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    [Fact]
    public async Task ImageService_ValidPng_Processed()
    {
        var svc = new ImageSharpImageService();
        var result = await svc.ProcessAsync(new MemoryStream(ValidPng1x1), "photo.png");
        Assert.True(result.Success, result.ErrorFa);
        Assert.NotNull(result.ImageBytes);
        Assert.NotNull(result.ThumbnailBytes); // thumbnail خودکار
        Assert.Equal("image/jpeg", result.ContentType); // خروجی پیش‌فرض jpeg (Metadata حذف شده)
    }

    [Fact]
    public async Task ImageService_FakeImage_Rejected()
    {
        var svc = new ImageSharpImageService();
        // محتوای متنی با پسوند png — نوع واقعی JPEG/PNG/WebP نیست → رد می‌شود
        var result = await svc.ProcessAsync(new MemoryStream(System.Text.Encoding.UTF8.GetBytes("not an image")), "fake.png");
        Assert.False(result.Success);
        Assert.Contains("پشتیبانی نمی‌شود", result.ErrorFa);
    }

    [Fact]
    public async Task ImageService_Oversize_Rejected()
    {
        var svc = new ImageSharpImageService();
        var result = await svc.ProcessAsync(new MemoryStream(ValidPng1x1), "p.png", new ImageProcessingOptions(MaxBytes: 10));
        Assert.False(result.Success);
        Assert.Contains("بیش از حد مجاز", result.ErrorFa);
    }
}
/// <summary>آزمون دودمان تولید PDF فارسی (QuestPDF) — smoke؛ بدون سرور و دیتابیس.</summary>
public class Phase3PdfSmokeTests
{
    private sealed class FakeEnv : Microsoft.AspNetCore.Hosting.IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "SchoolYar.Tests";
        public string ContentRootPath { get; set; } = "/nonexistent";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
        public string WebRootPath { get; set; } = "/nonexistent"; // فونت یافت نمی‌شود → فونت پیش‌فرض QuestPDF
        public Microsoft.Extensions.FileProviders.IFileProvider WebRootFileProvider { get; set; } = null!;
    }

    [Fact]
    public void PdfReport_GeneratesPersianDocument()
    {
        var svc = new PdfReportService(new FakeEnv());
        var input = new PersianReportInput(
            School: new ReportSchoolHeader("مدرسهٔ آزمون", "کد-۱", "تهران", "021", null, null, null),
            TitleFa: "گزارش آزمون فارسی",
            SubtitleFa: "بررسی راست‌به‌چپ و شکل حروف",
            Style: new ReportDocumentStyle(DocumentNumber: "T-1"),
            Sections: [new ReportSection("بخش اول", ["این پاراگراف فارسی است و باید درست رندر شود.", " Iran test"])],
            Table: new ReportTable(["ستون ۱", "ستون ۲"], [["مقدار", "۱۲۳"]]),
            QrPayload: "SchoolYar:Card:TESTTOKEN",
            SignatureLineFa: "امضا",
            FooterNotes: ["یادداشت"]);
        var bytes = svc.Generate(input);
        Assert.NotNull(bytes);
        Assert.True(bytes.Length > 1000, "PDF باید حداقل چند کیلوبایت باشد");
        Assert.Equal((char)bytes[0], '%'); // هدر %PDF
        Assert.Equal((char)bytes[1], 'P');
        Assert.Equal((char)bytes[2], 'D');
        Assert.Equal((char)bytes[3], 'F');
    }

    [Fact]
    public void PdfReport_StudentCard_Generates()
    {
        var svc = new PdfReportService(new FakeEnv());
        var card = new StudentCardData(
            School: new ReportSchoolHeader("مدرسهٔ آزمون", null, null, null, null, null, null),
            FullNameFa: "دانش‌آموز آزمایشی", FileNumber: "S9999", GradeClassName: "نهم الف",
            AcademicYearFa: "۱۴۰۵-۱۴۰۶", ExpiryFa: null, QrPayload: "SchoolYar:Card:ABC123", PhotoBytes: null);
        var bytes = svc.GenerateStudentCardPdf(card);
        Assert.True(bytes.Length > 500);
        Assert.Equal((char)bytes[0], '%');
    }
}