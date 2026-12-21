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
        // کادر آموزشی (معلم) همهٔ رویدادها را می‌بیند — مدیریت عملیاتی
        Assert.True(CalendarRules.IsVisibleTo(evt, "Teacher"));
        var open = new SchoolCalendarEvent { Title = "t", AudienceCsv = "" };
        Assert.True(CalendarRules.IsVisibleTo(open, "Teacher")); // خالی = همه
    }

    [Fact]
    public void CalendarRules_StaffAlwaysSeesAll()
    {
        // رفع باگ Phase 3.1: تقویم برای مدیر/معلم خالی نمایش داده نمی‌شد چون audience رویدادهای خودکار
        // «Student,Parent» بود — کادر باید همهٔ رویدادها را ببیند.
        var evt = new SchoolCalendarEvent { Title = "مهلت تکلیف", AudienceCsv = "Student,Parent" };
        Assert.True(CalendarRules.IsVisibleTo(evt, "SchoolAdmin"));
        Assert.True(CalendarRules.IsVisibleTo(evt, "Principal"));
        Assert.True(CalendarRules.IsVisibleTo(evt, "DeputyEducation"));
        Assert.True(CalendarRules.IsVisibleTo(evt, "Teacher"));
        // OR-06 (TASK 10) اصلاح تست بر اساس سیاست واقعی تقویم: این رویداد دقیقاً به مخاطبِ
        // «Student,Parent» نوشته شده و طبق سیاست مستند در IsVisibleTo (یادداشت TASK 06: نام نقش
        // دانش‌آموز «StudentRole» است ولی رویدادها «Student» را به کار می‌برند)، دانش‌آموز و والد
        // باید رویدادهای خطاب به خودشان را ببینند؛ انتظار قبلی نسبت به این سیاست معکوس بود.
        Assert.True(CalendarRules.IsVisibleTo(evt, "StudentRole")); // مخاطب Student ⇒ قابل دیدن برای دانش‌آموز
        Assert.True(CalendarRules.IsVisibleTo(evt, "Parent"));      // مخاطب Parent ⇒ قابل دیدن برای والد
        // رویدادِ خطاب‌شده فقط به والدین نباید برای نقش‌های غیرمخاطب دیده شود (تقویت، نه تضعیف):
        var onlyParents = new SchoolCalendarEvent { Title = "جلسهٔ اولیا", AudienceCsv = "Parent" };
        Assert.False(CalendarRules.IsVisibleTo(onlyParents, "StudentRole"));
        Assert.True(CalendarRules.IsVisibleTo(onlyParents, "Parent"));
        Assert.True(CalendarRules.IsVisibleTo(onlyParents, "Teacher"));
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
    /// <summary>مسیر فونت‌های Vazirmatn در پروژهٔ وب (اگر در دسترس باشد).</summary>
    private static string? ResolveFontDirectory()
    {
        var dir = AppContext.BaseDirectory;
        for (var i = 0; i < 8; i++)
        {
            var candidate = System.IO.Path.Combine(dir, "src", "SchoolYar.Web", "wwwroot", "lib", "vazirmatn", "fonts", "ttf");
            if (System.IO.Directory.Exists(candidate)) return candidate;
            var parent = System.IO.Directory.GetParent(dir);
            if (parent is null) break;
            dir = parent.FullName;
        }
        return null;
    }

    private sealed class FakeEnv(string webRoot) : Microsoft.AspNetCore.Hosting.IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "SchoolYar.Tests";
        public string ContentRootPath { get; set; } = "/nonexistent";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
        public string WebRootPath { get; set; } = webRoot;
        public Microsoft.Extensions.FileProviders.IFileProvider WebRootFileProvider { get; set; } = null!;
    }

    private static PersianReportInput SampleInput(string filler = "این پاراگراف فارسی است و باید درست رندر شود.") =>
        new(
            School: new ReportSchoolHeader("مدرسهٔ آزمون", "کد-۱", "تهران", "021", null, null, null),
            TitleFa: "گزارش آزمون فارسی",
            SubtitleFa: "بررسی راست‌به‌چپ و شکل حروف",
            Style: new ReportDocumentStyle(DocumentNumber: "T-1"),
            Sections: [new ReportSection("بخش اول", [filler, " Iran test"])],
            Table: new ReportTable(["ستون ۱", "ستون ۲"], [["مقدار", "۱۲۳"]]),
            QrPayload: "SchoolYar:Card:TESTTOKEN",
            SignatureLineFa: "امضا",
            FooterNotes: ["یادداشت"]);

    [Fact]
    public void PdfReport_GeneratesPersianDocument()
    {
        var svc = new PdfReportService(new FakeEnv(ResolveFontDirectory() ?? "/nonexistent"));
        var bytes = svc.Generate(SampleInput());
        Assert.NotNull(bytes);
        Assert.True(bytes.Length > 1000, "PDF باید حداقل چند کیلوبایت باشد");
        Assert.Equal((char)bytes[0], '%'); // هدر %PDF
        Assert.Equal((char)bytes[1], 'P');
        Assert.Equal((char)bytes[2], 'D');
        Assert.Equal((char)bytes[3], 'F');
    }

    // ===================== Phase 3.2: پرتال‌ها، زمان و گردش کار =====================

    [Fact]
    public void PersianDateHelper_LocalUtc_RoundTrip()
    {
        // قرارداد زمانی Phase 3.2 §2: LocalToUtc/UtcToLocal باید وارون یکدیگر باشند
        var local = new DateTime(1405, 9, 27, 12, 23, 0, new System.Globalization.PersianCalendar());
        var utc = SchoolYar.Domain.Services.PersianDateHelper.LocalToUtc(local);
        var back = SchoolYar.Domain.Services.PersianDateHelper.UtcToLocal(utc);
        Assert.Equal(local, back);
        // UTC باید کمتر از زمان محلی تهران باشد (UTC+3:30)
        Assert.True(utc < local);
    }

    [Fact]
    public void ParentMeeting_WorkflowStates()
    {
        // گردش کار درخواست جلسه (§6): همهٔ وضعیت‌ها برچسب و کلاس دارند
        foreach (ParentMeetingStatus s in Enum.GetValues<ParentMeetingStatus>())
        {
            Assert.False(string.IsNullOrWhiteSpace(ParentMeetingRequest.ToFa(s)));
            Assert.False(string.IsNullOrWhiteSpace(ParentMeetingRequest.BadgeClass(s)));
        }
        Assert.Equal("تأیید شده", ParentMeetingRequest.ToFa(ParentMeetingStatus.Accepted));
        Assert.Equal("status-active", ParentMeetingRequest.BadgeClass(ParentMeetingStatus.Accepted));
    }

    [Fact]
    public void GradebookConfig_DefaultWeights()
    {
        var cfg = new GradebookConfig();
        Assert.Equal(30, cfg.HomeworkWeight);
        Assert.Equal(50, cfg.ExamWeight);
        Assert.Equal(10, cfg.ParticipationWeight);
        Assert.Equal(10, cfg.ContinuousWeight);
        Assert.Equal(100, cfg.TotalWeight);
    }

    [Fact]
    public void CalendarEventSource_HasParentMeeting()
    {
        // منبع رویداد جلسات والدین (§6) — Dedupe با (Source,SourceId)
        Assert.Equal(4, (int)CalendarEventSource.ParentMeeting);
        Assert.Equal(4, (int)CalendarEventCategory.ParentMeeting);
    }
    // ===================== Phase 4 §4: معدل/رتبه با تشخیص فقدان نمره =====================

    [Fact]
    public void ReportCardRules_NullSafeGpa_NoScoresMeansNotComputed()
    {
        // فقدان نمره ⇒ معدل «محاسبه نشده» (null)، نه صفر مصنوعی
        var gpa = ReportCardRules.OverallGpaOrNull([]);
        Assert.Null(gpa);
    }

    [Fact]
    public void ReportCardRules_NullSafeGpa_RealZeroIsComputed()
    {
        // نمرهٔ صفر واقعی (با وجود آزمون) ⇒ معدل محاسبه می‌شود (۰)، نه null
        var subjects = ReportCardRules.BuildSubjectReports([new ScoreEntry("ریاضی", 0m, 20m)]);
        var gpa = ReportCardRules.OverallGpaOrNull(subjects);
        Assert.NotNull(gpa);
        Assert.Equal(0d, gpa!.Value);
    }

    [Fact]
    public void ReportCardRules_NullSafeRank_NoScoresMeansNoRank()
    {
        // دانش‌آموز بدون نمره ⇒ رتبه «محاسبه نشده» (null)، نه رتبهٔ اول مصنوعی
        var rank = ReportCardRules.ComputeRankOrNull(null, [null, null, null]);
        Assert.Null(rank);
    }

    [Fact]
    public void ReportCardRules_RankOnlyAmongStudentsWithScores()
    {
        // رتبه‌بندی فقط بین دارای‌نمره: معدل‌های null از مبنای رتبه حذف می‌شوند
        var gpa = 15.0;
        var all = new double?[] { 18.0, 16.0, null, null, null };
        var rank = ReportCardRules.ComputeRankOrNull(gpa, all);
        Assert.Equal(3, rank); // دو نفر بهتر ⇒ رتبه ۳ (فقط بین دارای‌نمره)
    }

    /// <summary>
    /// بررسی محتوای PDF واقعی (الزام Phase 3.1): شکل حروف فارسی باید در سند اعمال شده باشد
    /// (حضور کاراکترهای Arabic Presentation Forms) و صفحه‌بندی چندصفحه‌ای کار کند.
    /// نکته: استخراج متن PDFهای RTL به‌صورت ترتیب بصری (وارونه) انجام می‌شود — محدودیت شناخته‌شده
    /// استخراج، نه رندر؛ نمایش چشمی سند صحیح است (شکل حروف تأییدشده).
    /// </summary>
    [Fact]
    public void PdfReport_PersianContent_Extractable_And_Paginated()
    {
        var fontDir = ResolveFontDirectory();
        var svc = new PdfReportService(new FakeEnv(fontDir ?? "/nonexistent"));

        // ۱) شکل حروف: استخراج باید کاراکترهای فرم‌یافتهٔ عربی (Presentation Forms-B) داشته باشد
        var bytes = svc.Generate(SampleInput());
        using var doc = UglyToad.PdfPig.PdfDocument.Open(bytes);
        var text = ExtractAllText(doc);
        Assert.False(string.IsNullOrWhiteSpace(text), "متن PDF باید قابل استخراج باشد");
        var hasShapedForms = text.Any(ch => ch >= '\uFE70' && ch <= '\uFEFC');
        Assert.True(hasShapedForms, "شکل حروف فارسی باید در PDF اعمال شده باشد (Presentation Forms)");

        // ۲) صفحه‌بندی: محتوای بلند باید چند صفحه تولید کند و ارقام پانوشت بیاید
        var longFiller = string.Join(" ", Enumerable.Repeat("این یک پاراگراف بلند فارسی برای آزمون صفحه‌بندی است تا سند چندصفحه‌ای تولید شود.", 60));
        var multi = svc.Generate(SampleInput(longFiller));
        using var doc2 = UglyToad.PdfPig.PdfDocument.Open(multi);
        Assert.True(doc2.NumberOfPages >= 2, $"تعداد صفحات باید ≥۲ باشد (was {doc2.NumberOfPages})");
        var text2 = ExtractAllText(doc2);
        Assert.Contains("۱", text2); // ارقام پانوشت/شماره صفحه
    }

    private static string ExtractAllText(UglyToad.PdfPig.PdfDocument doc)
    {
        var sb = new System.Text.StringBuilder();
        for (var i = 1; i <= doc.NumberOfPages; i++) // GetPage در PdfPig یک‌مبناست
        {
            var page = doc.GetPage(i);
            foreach (var word in page.GetWords())
                sb.Append(word.Text);
            sb.Append(' ');
        }
        return sb.ToString();
    }

    [Fact]
    public void PdfReport_StudentCard_Generates()
    {
        var svc = new PdfReportService(new FakeEnv(ResolveFontDirectory() ?? "/nonexistent"));
        var card = new StudentCardData(
            School: new ReportSchoolHeader("مدرسهٔ آزمون", null, null, null, null, null, null),
            FullNameFa: "دانش‌آموز آزمایشی", FileNumber: "S9999", GradeClassName: "نهم الف",
            AcademicYearFa: "۱۴۰۵-۱۴۰۶", ExpiryFa: null, QrPayload: "SchoolYar:Card:ABC123", PhotoBytes: null);
        var bytes = svc.GenerateStudentCardPdf(card);
        Assert.True(bytes.Length > 500);
        Assert.Equal((char)bytes[0], '%');
    }
}