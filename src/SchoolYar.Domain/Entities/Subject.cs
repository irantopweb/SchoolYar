using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

/// <summary>درس ارائه‌شده در مدرسه (قابل استفاده در برنامه هفتگی و ارزشیابی).</summary>
public class Subject : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    /// <summary>نام درس، مثلاً «ریاضی».</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>کد درس (اختیاری).</summary>
    public string? Code { get; set; }
    /// <summary>ساعت هفتگی مصوب (تعداد زنگ).</summary>
    public int WeeklyHours { get; set; } = 4;
    /// <summary>
    /// ضریب درس در محاسبهٔ معدل وزنی کارنامه (OR-05 TASK A05). پیش‌فرض ۱؛
    /// فقط بزرگ‌تر از صفر معتبر است (در لایه کنترل رد می‌شود). تفاوتش را با وزن انواع ارزشیابی
    /// (GradebookConfig: تکالیف/آزمون/فعالیت/مستمر) نگه دارید — این ضریب سطح درس است، نه نوع ارزشیابی.
    /// </summary>
    public decimal Coefficient { get; set; } = 1m;
    public bool IsActive { get; set; } = true;

    // ---------- ورودی‌های موتور زمان‌بندی (مأموریت هوشمند برنامه‌ریزی) ----------
    /// <summary>درس سنگین (ساعات بالا) — موتور از تجمع آن‌ها در یک روز جریمه می‌گیرد (S3).</summary>
    public bool IsHeavy { get; set; }
    /// <summary>درس نیازمند تمرکز — ترجیحاً در زنگ‌های ابتدایی روز قرار گیرد (S4).</summary>
    public bool MorningPreferred { get; set; }
    /// <summary>نوع فضای موردنیاز درس (null = کلاس معمولی) — Phase 2: تعطیلی فضا و تداخل.</summary>
    public SpaceType? RequiredSpaceType { get; set; }
}