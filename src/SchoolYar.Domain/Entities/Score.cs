using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

/// <summary>
/// نمره یک دانش‌آموز در یک آزمون. یکتایی: به‌ازای هر دانش‌آموز حداکثر یک نمره در هر آزمون.
/// </summary>
public class Score : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid ExamId { get; set; }
    public Exam Exam { get; set; } = null!;
    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    /// <summary>نمره اخذ شده (۰ تا نمره کامل آزمون).</summary>
    public decimal ScoreValue { get; set; }
    public string? Comment { get; set; }
    public Guid? RecordedByUserId { get; set; }
}

/// <summary>
/// قواعد خالص ارزشیابی: درصد، معدل و تبدیل فارسی (قابل تست، بدون وابستگی).
/// </summary>
public static class GradingRules
{
    /// <summary>درصد نمره نسبت به نمره کامل (۰ تا ۱۰۰، یک رقم اعشار).</summary>
    public static double Percentage(decimal score, decimal maxScore)
    {
        if (maxScore <= 0) return 0;
        var pct = (double)(score / maxScore) * 100.0;
        if (pct < 0) pct = 0;
        if (pct > 100) pct = 100;
        return Math.Round(pct, 1);
    }

    /// <summary>معدل (میانگین) مجموعه نمرات؛ آرایه خالی → ۰.</summary>
    public static double Average(IEnumerable<decimal> scores)
    {
        var list = scores as IReadOnlyList<decimal> ?? scores.ToList();
        if (list.Count == 0) return 0;
        decimal sum = 0;
        foreach (var s in list) sum += s;
        return Math.Round((double)(sum / list.Count), 2);
    }

    /// <summary>تبدیل درصد به رتبه‌بندی/توصیف فارسی (برای کارنامه و داشبورد).</summary>
    public static string GradeDescription(double percentage) => percentage switch
    {
        >= 90 => "عالی",
        >= 80 => "خیلی خوب",
        >= 70 => "خوب",
        >= 50 => "متوسط",
        >= 35 => "ضعیف",
        _ => "نیاز به تلاش",
    };

    /// <summary>کلاس پیشرفت/رنگ بر اساس درصد (سبز/نارنجی/قرمز).</summary>
    public static string ProgressClass(double percentage) => percentage switch
    {
        >= 70 => "progress-good",
        >= 50 => "progress-mid",
        _ => "progress-low",
    };
}