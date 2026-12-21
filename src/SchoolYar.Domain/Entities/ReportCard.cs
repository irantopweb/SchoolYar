namespace SchoolYar.Domain.Entities;

/// <summary>ورودی خالص یک نمره برای تجمیع کارنامه (بدون وابستگی به EF/HTTP).</summary>
/// <param name="Subject">نام درس.</param>
/// <param name="Score">نمره اخذ شده.</param>
/// <param name="MaxScore">نمره کامل آزمون.</param>
public sealed record ScoreEntry(string Subject, decimal Score, decimal MaxScore);

/// <summary>سطر یک درس در کارنامه.</summary>
/// <param name="Subject">نام درس.</param>
/// <param name="Average">معدل درس (از ۲۰).</param>
/// <param name="ExamCount">تعداد ارزشیابی‌های ثبت‌شده.</param>
/// <param name="Description">توصیف فارسی بر اساس درصد.</param>
/// <param name="Passed">آیا درس قبولی شده است (≥ نمره پذیرش).</param>
public sealed record SubjectReport(string Subject, double Average, int ExamCount, string Description, bool Passed);

/// <summary>
/// قواعد خالص کارنامه: تجمیع نمرات به تفکیک درس، معدل کل و رتبه.
/// نمرات بر مبنای مقیاس ۲۰ (استاندارد کارنامه‌های ایرانی)؛ قابل تست بدون EF/HTTP.
/// </summary>
public static class ReportCardRules
{
    /// <summary>نمره کامل پیش‌فرض وقتی آزمون مقدار نامعتبر دارد.</summary>
    public const decimal DefaultMaxScore = 20m;

    /// <summary>کف نمره پذیرش در هر درس و معدل کل (از ۲۰).</summary>
    public const double PassMark = 10.0;

    /// <summary>تبدیل نمره به مقیاس ۲۰ (۰ تا ۲۰، دو رقم اعشار) با محدودسازی به بازه.</summary>
    public static double ToTwenty(decimal score, decimal maxScore)
    {
        if (maxScore <= 0) maxScore = DefaultMaxScore;
        var v = (double)(score / maxScore) * 20.0;
        if (v < 0) v = 0;
        if (v > 20) v = 20;
        return Math.Round(v, 2);
    }

    /// <summary>معدل یک درس: میانگین نمره‌های نرمال‌شده به مقیاس ۲۰؛ آرایه خالی → ۰.</summary>
    public static double SubjectAverage(IEnumerable<ScoreEntry> entries)
    {
        double sum = 0;
        var count = 0;
        foreach (var e in entries)
        {
            sum += ToTwenty(e.Score, e.MaxScore);
            count++;
        }
        return count == 0 ? 0 : Math.Round(sum / count, 2);
    }

    /// <summary>تجمیع ورودی‌ها به تفکیک درس با حفظ ترتیب اولین ظهور؛ هر درس با معدل/توصیف/قبولی.</summary>
    public static List<SubjectReport> BuildSubjectReports(IEnumerable<ScoreEntry> entries)
    {
        var groups = new Dictionary<string, List<ScoreEntry>>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();
        foreach (var e in entries)
        {
            if (!groups.TryGetValue(e.Subject, out var list))
            {
                list = [];
                groups[e.Subject] = list;
                order.Add(e.Subject);
            }
            list.Add(e);
        }

        var reports = new List<SubjectReport>();
        foreach (var subject in order)
        {
            var list = groups[subject];
            var avg = SubjectAverage(list);
            var pct = avg / 20.0 * 100.0;
            reports.Add(new SubjectReport(subject, avg, list.Count, GradingRules.GradeDescription(pct), IsPassed(avg)));
        }
        return reports;
    }

    /// <summary>معدل کل: میانگین ساده‌ی مضاعف‌های دروسی (هر درس با وزن برابر)؛ از ۲۰.</summary>
    public static double OverallGpa(IEnumerable<SubjectReport> subjects)
    {
        double sum = 0;
        var count = 0;
        foreach (var s in subjects)
        {
            sum += s.Average;
            count++;
        }
        return count == 0 ? 0 : Math.Round(sum / count, 2);
    }

    /// <summary>رتبه (۱-based) با رتبه‌بندی استاندارد (مقادیر مساوی ⇒ رتبه مشترک).</summary>
    public static int ComputeRank(double gpa, IEnumerable<double> allGpas)
    {
        var better = 0;
        foreach (var v in allGpas) if (v > gpa) better++;
        return better + 1;
    }

    // ===================== Phase 4 §4: محاسبهٔ Aware از فقدان نمره =====================
    // تفاوت «نمرهٔ صفر واقعی» با «فقدان نمرهٔ معتبر» — برای پرهیز از رتبه/معدل مصنوعی.

    /// <summary>معدل کل با تشخیص فقدان: اگر هیچ درسی وجود نداشته باشد → null (محاسبه نشده).</summary>
    public static double? OverallGpaOrNull(IEnumerable<SubjectReport> subjects)
    {
        var list = subjects.ToList();
        return list.Count == 0 ? null : OverallGpa(list);
    }

    /// <summary>
    /// معدل کل وزنی (OR-05 TASK A04): معدل هر درس در ضرب ضریب آن درس؛ تقسیم بر جمع ضرایب.
    /// قاعدهٔ مشترک کارنامهٔ وب، PDF و پنل والد/دانش‌آموز:
    /// نبود درس → null (محاسبه نشده)؛ ضریب نامعریف یا نامعتبر (≤۰) → وزن ۱.
    /// </summary>
    public static double? WeightedOverallGpaOrNull(
        IEnumerable<SubjectReport> subjects,
        Func<string, decimal?>? coefficientLookup = null)
    {
        var list = subjects.ToList();
        if (list.Count == 0) return null;
        decimal weightedSum = 0m, weightTotal = 0m;
        foreach (var s in list)
        {
            var coef = coefficientLookup?.Invoke(s.Subject);
            if (coef is null || coef <= 0m) coef = 1m;
            weightedSum += (decimal)s.Average * coef.Value;
            weightTotal += coef.Value;
        }
        return weightTotal <= 0m ? null : Math.Round((double)(weightedSum / weightTotal), 2);
    }

    /// <summary>
    /// رتبه با تشخیص فقدان: فقط بین دانش‌آموزان دارای نمرهٔ معتبر رتبه‌بندی می‌شود.
    /// اگر معدل خودِ دانش‌آموز null (بدون نمرهٔ معتبر) باشد → null (رتبه محاسبه نشده).
    /// </summary>
    public static int? ComputeRankOrNull(double? gpa, IEnumerable<double?> allGpas)
    {
        if (gpa is null) return null; // فاقد نمرهٔ معتبر ⇒ رتبه محاسبه نشده
        // فقط GPAهای معتبر (غیر null) در مبنای رتبه‌بندی لحاظ می‌شوند
        var valid = allGpas.Where(v => v.HasValue).Select(v => v!.Value).ToList();
        if (valid.Count == 0) return null;
        var better = valid.Count(v => v > gpa.Value);
        return better + 1;
    }

    /// <summary>آیا این معدل/رتبه برای نمایش است؟ (فقدان نمره ⇒ نه معدل، نه رتبه).</summary>
    public static bool IsComputed(double? gpa) => gpa.HasValue;

    /// <summary>پذیرفته بودن یک درس (معدل درس ≥ نمره پذیرش).</summary>
    public static bool IsPassed(double subjectAverage) => subjectAverage >= PassMark;

    /// <summary>پذیرفته بودن کل بر اساس معدل (ساده‌سازی‌شده: معدل ≥ نمره پذیرش).</summary>
    public static bool IsOverallPassed(double gpa) => gpa >= PassMark;
}