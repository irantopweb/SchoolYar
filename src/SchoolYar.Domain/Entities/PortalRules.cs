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
}