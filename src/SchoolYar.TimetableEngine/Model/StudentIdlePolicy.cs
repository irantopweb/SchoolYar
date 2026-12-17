namespace SchoolYar.TimetableEngine.Model;

/// <summary>
/// سیاست زنگ خالی دانش‌آموزان و ریتم روزانه (Phase 2 — بخش ۱).
/// همهٔ قوانین قابل تنظیم per مدرسه‌اند؛ مقدار پیش‌فرض «آسان‌گیرانه» است
/// (رفتار فعلی موتور بدون تغییر) تا سازگاری با داده‌های موجود حفظ شود.
/// </summary>
public sealed record StudentIdlePolicy
{
    /// <summary>ممنوعیت زنگ خالی میان درس‌ها (قید سخت H10): در یک روز،
    /// هر زنگ آموزش‌پذیرِ بین دو زنگ درس‌دار باید خودش درس داشته باشد.</summary>
    public bool NoIntermediateGaps { get; init; }

    /// <summary>الزام آغاز برنامه از اولین زنگ روز (قید سخت).</summary>
    public bool StartFromFirstPeriod { get; init; }

    /// <summary>حداکثر تعداد زنگ در روز (قید سخت؛ null = بدون محدودیت).</summary>
    public int? MaxPeriodsPerDay { get; init; }

    /// <summary>حداقل تعداد زنگ در روز (قید سخت؛ null = بدون محدودیت).</summary>
    public int? MinPeriodsPerDay { get; init; }

    /// <summary>توزیع متعادل ساعات آموزشی در روزها (جریمهٔ نرم انحراف از میانگین).</summary>
    public bool BalancedDailyHours { get; init; }

    /// <summary>جلوگیری از تشکیل روز آموزشی با دقیقاً یک زنگ (جریمهٔ نرم).</summary>
    public bool NoSinglePeriodDays { get; init; }

    /// <summary>زنگ‌های تفریح رسمی (1-based): در آن‌ها درس گذاشته نمی‌شود
    /// و زنگ خالی از میان آن‌ها شمرده نمی‌شود (استثنای استراحت رسمی).</summary>
    public IReadOnlySet<int> BreakPeriods { get; init; } = new HashSet<int>();

    /// <summary>سیاست آسان‌گیرانه (هیچ قید اضافه‌ای اعمال نمی‌شود) — رفتار پیش‌فرض موتور.</summary>
    public static StudentIdlePolicy Permissive { get; } = new();

    /// <summary>سیاست مدرسهٔ نمایشی: زنگ خالی میانی = محدودیت سخت (الزام Phase 2).</summary>
    public static StudentIdlePolicy DemoSchool { get; } = new() { NoIntermediateGaps = true };
}