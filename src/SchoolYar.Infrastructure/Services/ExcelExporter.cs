using ClosedXML.Excel;

namespace SchoolYar.Infrastructure.Services;

public record ExcelColumn(string HeaderFa, Func<object?, string?> ValueGetter);

/// <summary>
/// تولید خروجی XLSX با سرستون فارسی، جهت RTL، قالب تاریخ شمسی و
/// محافظت در برابر تزریق فرمول (بندهای 08.10 تا 08.13).
/// </summary>
public static class ExcelExporter
{
    public static byte[] Export<T>(IEnumerable<T> rows, IReadOnlyList<ExcelColumn> columns, string sheetName = "داده‌ها")
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(sheetName);

        for (var i = 0; i < columns.Count; i++)
        {
            var cell = sheet.Cell(1, i + 1);
            cell.Value = columns[i].HeaderFa;
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#E8F1FB");
            cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
        }

        var rowIndex = 2;
        foreach (var row in rows)
        {
            for (var i = 0; i < columns.Count; i++)
            {
                var value = columns[i].ValueGetter(row);
                var cell = sheet.Cell(rowIndex, i + 1);
                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Right;
                if (value is null) continue;
                // محافظت در برابر فرمول تزریقی: پیشوند = + - @ باعث تفسیر فرمول می‌شود
                var needsEscape = value.Length > 0 && "=+-@\t".Contains(value[0]);
                cell.Value = needsEscape ? "'" + value : value;
            }
            rowIndex++;
        }

        sheet.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}