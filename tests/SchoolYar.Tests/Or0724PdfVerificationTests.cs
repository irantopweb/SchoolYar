using UglyToad.PdfPig.Content;

namespace SchoolYar.Tests;

/// <summary>
/// OR-07.2.4 TASK 01 — راستی‌آزمایی واقعی فایل‌های PDF صورت‌جلسه (عمومی/داخلی) با PdfPig.
/// فایل‌ها در پوشهٔ artifacts/or0724_pdf (خارج از Git) قرار دارند و از سرور واقعی Test
/// با نشست مدیر دانلود شده‌اند. اگر فایل‌ها نباشند (محیط‌های CI بدون artifacts)، تست بدون خطا برمی‌گردد.
/// </summary>
public class Or0724PdfVerificationTests
{
    private static string? FindPdf(string name)
    {
        var dir = AppContext.BaseDirectory;
        // از bin/... بالا تا ریشهٔ مخزن (جایی که artifacts/ است)
        var cur = new DirectoryInfo(dir);
        while (cur is not null)
        {
            var candidate = Path.Combine(cur.FullName, "artifacts", "or0724_pdf", name);
            if (File.Exists(candidate)) return candidate;
            cur = cur.Parent;
        }
        return null;
    }

    private static string ExtractTextAndCheckBounds(string path, out bool outOfBounds)
    {
        using var doc = UglyToad.PdfPig.PdfDocument.Open(path);
        var sb = new System.Text.StringBuilder();
        outOfBounds = false;
        for (var i = 1; i <= doc.NumberOfPages; i++)
        {
            var page = doc.GetPage(i);
            var pw = page.Width;
            var ph = page.Height;
            foreach (var w in page.GetWords())
            {
                sb.Append(w.Text).Append(' ');
                // OR-07.2.4 TASK 01: متن نباید از محدودهٔ صفحه خارج شود (با کمی حاشیه)
                foreach (var l in w.Letters)
                {
                    if (l.GlyphRectangle.Left < -1 || l.GlyphRectangle.Bottom < -1
                        || l.GlyphRectangle.Right > pw + 1 || l.GlyphRectangle.Top > ph + 1)
                        outOfBounds = true;
                }
            }
            sb.AppendLine();
        }
        return sb.ToString();
    }

    [Fact]
    public void PublicAndInternalMinutesPdf_RealFiles_HaveExpectedMarkers_AndConfidentiality()
    {
        var pubPath = FindPdf("meeting-minutes-public.pdf");
        var intPath = FindPdf("meeting-minutes-internal.pdf");
        if (pubPath is null || intPath is null) return; // بدون artifacts: تست skip می‌شود

        var pubText = Normalize(ExtractTextAndCheckBounds(pubPath, out var pubOob));
        var intText = Normalize(ExtractTextAndCheckBounds(intPath, out var intOob));

        // ۱) هر دو فایل PDF معتبر و دارای متن قابل استخراج
        Assert.True(pubText.Length > 100, "متن PDF عمومی باید قابل استخراج باشد");
        Assert.True(intText.Length > 100, "متن PDF داخلی باید قابل استخراج باشد");

        // ۲) PUBLIC در PDF عمومی و SECRET در PDF داخلی
        Assert.Contains("OR0722", pubText);
        Assert.Contains("PUBLIC", pubText);
        // ۳) PDF عمومی به هیچ شکل حاوی نشانگر محرمانه نیست
        Assert.DoesNotContain("SECRET", pubText);
        Assert.DoesNotContain("محرمانه", pubText);
        // ۴) PDF داخلی حاوی نشانگر محرمانه است
        Assert.Contains("SECRET", intText);

        // ۵) فونت فارسی/RTL سالم (شکل‌دهی حروف Presentation Forms)
        Assert.Contains(pubText.ToArray(), ch => ch >= '\uFE70' && ch <= '\uFEFC');
        // ۶) متن از محدودهٔ صفحه خارج نشده است
        Assert.False(pubOob, "متن PDF عمومی از محدودهٔ صفحه خارج شده است");
        Assert.False(intOob, "متن PDF داخلی از محدودهٔ صفحه خارج شده است");
    }

    /// <summary>نرمال‌سازی متن استخراجی (حذف فاصله/شکست خط برای جستجوی زیررشته).</summary>
    private static string Normalize(string s) => System.Text.RegularExpressions.Regex.Replace(s, "\\s+", " ");
}
