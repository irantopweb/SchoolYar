namespace SchoolYar.Domain.Entities;

/// <summary>قواعد خالص تجمیع برای پنل‌ها (قابل تست بدون EF/HTTP).</summary>
public static class PortalRules
{
    /// <summary>معدل تقریبی از ۲۰ بر پایه جفت‌های (نمره، نمره کامل).</summary>
    public static decimal AverageFrom20(IEnumerable<(decimal Score, decimal Max)> scores)
    {
        var list = scores.ToList();
        if (list.Count == 0) return 0m;
        return Math.Round(list.Sum(s => s.Max == 0 ? 0m : s.Score / s.Max) / list.Count * 20m, 2);
    }

    /// <summary>
    /// برچسب نوبت/ترم از نوع ارزشیابی (OR-04 TASK 06 باقی‌مانده). مدرسه فیلد جداگانهٔ «ترم» ندارد؛
    /// نوبت از نوع آزمون استنتاج می‌شود: میان‌ترم ← نوبت اول، پایانی ← نوبت دوم، سایر ← ارزشیابی مستمر.
    /// </summary>
    public static string TermFa(ExamType type) => type switch
    {
        ExamType.Midterm => "نوبت اول",
        ExamType.Final => "نوبت دوم",
        _ => "ارزشیابی مستمر",
    };
}