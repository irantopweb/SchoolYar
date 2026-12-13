using ClosedXML.Excel;
using SchoolYar.Infrastructure.Services;

namespace SchoolYar.Tests;

/// <summary>تست خروجی Excel: سرستون فارسی و محافظت فرمول تزریقی (بند 08.13).</summary>
public class ExcelExporterTests
{
    private record Row(string Name, string Note);

    [Fact]
    public void Export_ProducesValidXlsxWithPersianHeaders()
    {
        var rows = new[]
        {
            new Row("علی", "=SUM(A1)"),      // تلاش تزریق فرمول
            new Row("زهرا", "عادی"),
        };
        var bytes = ExcelExporter.Export(rows,
        [
            new ExcelColumn("نام", x => ((Row)x).Name),
            new ExcelColumn("یادداشت", x => ((Row)x).Note),
        ], "تست");

        using var stream = new MemoryStream(bytes);
        using var workbook = new XLWorkbook(stream);
        var sheet = workbook.Worksheet("تست");
        Assert.Equal("نام", sheet.Cell(1, 1).GetString());
        Assert.Equal("علی", sheet.Cell(2, 1).GetString());
        // مقدار تزریقی باید به‌صورت متن امن ذخیره شود، نه فرمول
        var note = sheet.Cell(2, 2);
        var noteText = note.GetString();
        Assert.Contains("SUM", noteText);
        Assert.False(note.HasFormula, "مقدار تزریقی نباید به‌صورت فرمول ذخیره شود");
    }

    [Fact]
    public void Export_EmptyRows_ProducesHeaderOnly()
    {
        var bytes = ExcelExporter.Export(Array.Empty<Row>(),
        [
            new ExcelColumn("نام", x => ((Row)x).Name),
        ]);
        using var stream = new MemoryStream(bytes);
        using var workbook = new XLWorkbook(stream);
        Assert.Equal(1, workbook.Worksheets.Count);
    }
}