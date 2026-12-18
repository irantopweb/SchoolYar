using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using QRCoder;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Services;

namespace SchoolYar.Infrastructure.Services;

/// <summary>ورودی سربرگ اسناد رسمی (از پروفایل مدرسه).</summary>
public sealed record ReportSchoolHeader(
    string DisplayName,
    string? SchoolCode,
    string? Address,
    string? Phone,
    string? Email,
    string? Website,
    byte[]? LogoBytes);

/// <summary>تنظیمات سند: جهت، اندازه، شماره و تاریخ صدور.</summary>
public sealed record ReportDocumentStyle(
    bool Landscape = false,
    bool A5 = false,
    string? DocumentNumber = null,
    DateTime? IssuedAtUtc = null);

/// <summary>جدول ساده (سرستون + ردیف‌ها) برای گزارش‌های لیستی.</summary>
public sealed record ReportTable(string[] Headers, List<string[]> Rows, float[]? ColumnWeights = null);

/// <summary>بخش متنی سند (عنوان + پاراگراف‌ها).</summary>
public sealed record ReportSection(string TitleFa, List<string> ParagraphsFa);

/// <summary>ورودی کامل یک سند رسمی فارسی.</summary>
public sealed record PersianReportInput(
    ReportSchoolHeader School,
    string TitleFa,
    string? SubtitleFa,
    ReportDocumentStyle Style,
    List<ReportSection> Sections,
    ReportTable? Table,
    string? QrPayload,
    string? SignatureLineFa,
    List<string>? FooterNotes,
    byte[]? PhotoBytes = null);

/// <summary>
/// تولیدکنندهٔ سند رسمی فارسی (QuestPDF + فونت Vazirmatn Embed شده).
/// متن فارسی/RTL، جدول‌ها، لوگو، سربرگ، شماره صفحه و تاریخ شمسی پشتیبانی می‌شود.
/// تصویربرداری از صفحهٔ وب هرگز استفاده نمی‌شود — سند واقعی و قابل ویرایش تولید می‌شود.
/// </summary>
public interface IPdfReportService
{
    byte[] Generate(PersianReportInput input);
    /// <summary>تولید PDF کارت دانش‌آموزی (نسبت CR80 — چاپ تکی یا گروهی).</summary>
    byte[] GenerateStudentCardPdf(StudentCardData card);
}

public sealed record StudentCardData(
    ReportSchoolHeader School,
    string FullNameFa,
    string FileNumber,
    string? GradeClassName,
    string AcademicYearFa,
    string? ExpiryFa,
    string QrPayload,
    byte[]? PhotoBytes);

public sealed class PdfReportService : IPdfReportService
{
    private static readonly object FontLock = new();

    private readonly string _fontDirectory;
    private bool _registered;

    public PdfReportService(Microsoft.AspNetCore.Hosting.IWebHostEnvironment env)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        _fontDirectory = Path.Combine(env.WebRootPath, "lib", "vazirmatn", "fonts", "ttf");
        RegisterFontsIfNeeded();
    }

    private void RegisterFontsIfNeeded()
    {
        lock (FontLock)
        {
            if (_registered) return;
            foreach (var file in new[] { "Vazirmatn-Regular.ttf", "Vazirmatn-Medium.ttf", "Vazirmatn-Bold.ttf" })
            {
                var path = Path.Combine(_fontDirectory, file);
                if (File.Exists(path))
                    QuestPDF.Drawing.FontManager.RegisterFont(File.OpenRead(path));
            }
            _registered = true;
        }
    }
    // ===================== تولید سند =====================

    public byte[] Generate(PersianReportInput input)
    {
        RegisterFontsIfNeeded();
        var doc = QuestPDF.Fluent.Document.Create(container =>
        {
            container.Page(page =>
            {
                var (w, h) = input.Style switch
                {
                    { Landscape: true, A5: true } => (595f, 420f),
                    { Landscape: true } => (842f, 595f),
                    { A5: true } => (420f, 595f),
                    _ => (595f, 842f),
                };
                page.Size(new PageSize(w, h));
                page.Margin(input.Style.A5 ? 24 : 36);
                var baseSize = input.Style.A5 ? 8f : 10f;
                page.DefaultTextStyle(x => x.FontSize(baseSize).FontFamily("Vazirmatn").FontColor("#1f2933"));

                page.Header().Element(c => ComposeHeader(c, input, baseSize));
                page.Content().PaddingVertical(8).Element(c => ComposeContent(c, input, baseSize));
                page.Footer().Element(c => ComposeFooter(c, input, baseSize));
            });
        });
        using var ms = new MemoryStream();
        doc.GeneratePdf(ms);
        return ms.ToArray();
    }

    private static void ComposeHeader(IContainer c, PersianReportInput input, float baseSize)
    {
        c.Column(col =>
        {
            col.Item().Row(row =>
            {
                row.RelativeItem().Column(info =>
                {
                    info.Item().Text(input.School.DisplayName).Bold().FontSize(baseSize + 4).FontColor("#0f4c81");
                    if (!string.IsNullOrWhiteSpace(input.School.SchoolCode))
                        info.Item().Text($"کد مدرسه: {input.School.SchoolCode}").FontSize(baseSize - 1);
                    var contact = string.Join(" | ", new[] { input.School.Address, input.School.Phone, input.School.Email, input.School.Website }
                        .Where(s => !string.IsNullOrWhiteSpace(s)));
                    if (contact.Length > 0)
                        info.Item().Text(contact).FontSize(baseSize - 2).FontColor("#52606d");
                });
                if (input.School.LogoBytes is { Length: > 0 } logo)
                    row.ConstantItem(64).Height(64).Image(logo);
            });
            col.Item().PaddingTop(4).LineHorizontal(1).LineColor("#0f4c81");
        });
    }

    private static void ComposeContent(IContainer c, PersianReportInput input, float baseSize)
    {
        c.Column(col =>
        {
            // تصویر دانش‌آموز/سند (Phase 3.2 §2) — در صورت وجود بالای عنوان
            if (input.PhotoBytes is { Length: > 0 } docPhoto)
                col.Item().AlignCenter().Width(84).Height(84).Padding(2).Image(docPhoto).FitArea();
            col.Item().Background("#eef4f8").Padding(6).AlignCenter()
                .Text(input.TitleFa).Bold().FontSize(baseSize + 5).FontColor("#0f4c81");
            if (!string.IsNullOrWhiteSpace(input.SubtitleFa))
                col.Item().PaddingTop(2).AlignCenter().Text(input.SubtitleFa).FontSize(baseSize).FontColor("#52606d");
            col.Item().PaddingTop(10);

            foreach (var section in input.Sections)
            {
                col.Item().Text(section.TitleFa).Bold().FontSize(baseSize + 1).FontColor("#1f2933");
                foreach (var p in section.ParagraphsFa)
                    col.Item().PaddingTop(2).Text(p).FontSize(baseSize);
                col.Item().PaddingTop(4);
            }

            if (input.Table is { } table)
                col.Item().Element(x => ComposeTable(x, table, baseSize));

            if (!string.IsNullOrWhiteSpace(input.QrPayload))
                col.Item().PaddingTop(8).Row(r =>
                {
                    r.ConstantItem(72).Height(72).Image(BuildQrPng(input.QrPayload!));
                    r.RelativeItem().PaddingLeft(6).AlignMiddle()
                        .Text("اعتبارسنجی از طریق QR — بدون اطلاعات شخصی").FontSize(baseSize - 2).FontColor("#52606d");
                });

            if (!string.IsNullOrWhiteSpace(input.SignatureLineFa))
                col.Item().PaddingTop(18).Text(input.SignatureLineFa).FontSize(baseSize);
        });
    }
    private static void ComposeTable(IContainer c, ReportTable table, float baseSize)
    {
        c.Table(t =>
        {
            t.ColumnsDefinition(cols =>
            {
                for (var i = 0; i < table.Headers.Length; i++)
                {
                    var weight = table.ColumnWeights is { Length: > 0 } cw && i < cw.Length ? cw[i] : 0f;
                    if (weight > 0) cols.ConstantColumn(weight);
                    else cols.RelativeColumn();
                }
            });
            t.Header(h =>
            {
                foreach (var header in table.Headers)
                    h.Cell().Background("#0f4c81").Padding(4)
                        .Text(header).Bold().FontColor("#ffffff").FontSize(baseSize);
            });
            var rowIndex = 0;
            foreach (var rowCells in table.Rows)
            {
                var bg = rowIndex++ % 2 == 0 ? "#ffffff" : "#f5f7fa";
                for (var i = 0; i < table.Headers.Length; i++)
                {
                    var value = i < rowCells.Length ? rowCells[i] : string.Empty;
                    t.Cell().Background(bg).Padding(3).Text(value).FontSize(baseSize - 1);
                }
            }
        });
    }

    private static void ComposeFooter(IContainer c, PersianReportInput input, float baseSize)
    {
        c.Row(row =>
        {
            row.RelativeItem().Column(col =>
            {
                if (input.FooterNotes is { Count: > 0 })
                    foreach (var note in input.FooterNotes)
                        col.Item().Text(note).FontSize(baseSize - 2).FontColor("#52606d");
            });
            row.ConstantItem(190).AlignRight().Column(col =>
            {
                if (!string.IsNullOrWhiteSpace(input.Style.DocumentNumber))
                    col.Item().Text($"شماره سند: {input.Style.DocumentNumber}").FontSize(baseSize - 2);
                var issued = input.Style.IssuedAtUtc is DateTime d
                    ? PersianDateHelper.ToJalaliString(d)
                    : PersianDateHelper.ToJalaliString(PersianDateHelper.TodayInTimeZone());
                col.Item().Text($"تاریخ صدور: {issued}").FontSize(baseSize - 2);
            });
            row.ConstantItem(70).AlignRight()
                .Text(text =>
                {
                    text.DefaultTextStyle(x => x.FontSize(baseSize - 2));
                    text.CurrentPageNumber();
                    text.Span(" از ");
                    text.TotalPages();
                });
        });
    }

    private static byte[] BuildQrPng(string payload)
    {
        using var qr = new QRCodeGenerator();
        using var data = qr.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        using var code = new PngByteQRCode(data);
        return code.GetGraphic(4);
    }

    // ===================== کارت دانش‌آموزی =====================

    /// <summary>تولید کارت دانش‌آموزی به‌صورت PDF تک‌صفحه‌ای با نسبت CR80 (برای چاپ تکی یا گروهی).</summary>
    public byte[] GenerateStudentCardPdf(StudentCardData card)
    {
        RegisterFontsIfNeeded();
        const float w = 85.6f * 72f / 25.4f;  // عرض CR80 (mm→pt)
        const float h = 54f * 72f / 25.4f;   // ارتفاع CR80
        var doc = QuestPDF.Fluent.Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(new PageSize(w, h));
                page.Margin(0);
                page.DefaultTextStyle(x => x.FontFamily("Vazirmatn"));
                page.Content().Element(c =>
                {
                    c.Column(col =>
                    {
                        col.Item().Background("#0f4c81").Padding(6).Row(row =>
                        {
                            if (card.School.LogoBytes is { Length: > 0 } logo)
                                row.ConstantItem(28).Height(28).Image(logo);
                            row.RelativeItem().AlignCenter().Column(t =>
                            {
                                t.Item().AlignCenter().Text(card.School.DisplayName).Bold().FontColor("#ffffff").FontSize(11);
                                t.Item().AlignCenter().Text("کارت دانش‌آموزی").FontColor("#cfe3f0").FontSize(8);
                            });
                            row.ConstantItem(28);
                        });
                        col.Item().Padding(8).Row(row =>
                        {
                            row.ConstantItem(64).Height(80).Background("#eef4f8")
                                .Element(photo =>
                                {
                                    if (card.PhotoBytes is { Length: > 0 } p) photo.Image(p).FitArea();
                                    else photo.AlignCenter().AlignMiddle().Text("بدون تصویر").FontSize(6).FontColor("#52606d");
                                });
                            row.RelativeItem().PaddingLeft(8).Column(info =>
                            {
                                info.Item().PaddingTop(2).Text(card.FullNameFa).Bold().FontSize(11).FontColor("#1f2933");
                                info.Item().PaddingTop(3).Text($"شماره پرونده: {card.FileNumber}").FontSize(8);
                                if (!string.IsNullOrWhiteSpace(card.GradeClassName))
                                    info.Item().Text($"پایه/کلاس: {card.GradeClassName}").FontSize(8);
                                info.Item().Text($"سال تحصیلی: {card.AcademicYearFa}").FontSize(8);
                                if (!string.IsNullOrWhiteSpace(card.ExpiryFa))
                                    info.Item().Text($"اعتبار: {card.ExpiryFa}").FontSize(7).FontColor("#52606d");
                            });
                            row.ConstantItem(58).AlignMiddle().Column(qr =>
                            {
                                qr.Item().Width(52).Height(52).Image(BuildQrPng(card.QrPayload));
                                qr.Item().AlignCenter().Text("اسکن برای اعتبارسنجی").FontSize(5).FontColor("#52606d");
                            });
                        });
                        col.Item().PaddingBottom(3).AlignCenter()
                            .Text("این کارت صرفاً به‌عنوان کارت دانش‌آموزی معتبر است و ارزش مالی ندارد.")
                            .FontSize(6).FontColor("#52606d");
                    });
                });
            });
        });
        using var ms = new MemoryStream();
        doc.GeneratePdf(ms);
        return ms.ToArray();
    }
}