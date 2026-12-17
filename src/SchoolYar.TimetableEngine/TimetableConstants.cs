namespace SchoolYar.TimetableEngine;

/// <summary>
/// تعریف دقیق واحدهای زمان‌بندی (مأموریت موتور زمان‌بندی، بند ۱):
/// یک «زنگ» = یک «ساعت آموزشی» (واحد شمارش ساعات هفتگی دروس و ظرفیت معلمان).
/// </summary>
public static class TimetableConstants
{
    /// <summary>حداقل مدت زنگ (دقیقه).</summary>
    public const int MinPeriodLengthMinutes = 30;
    /// <summary>مدت پیش‌فرض زنگ (دقیقه) — قابل تنظیم در پیکربندی مدرسه.</summary>
    public const int DefaultPeriodLengthMinutes = 45;
    /// <summary>حداکثر مدت زنگ (دقیقه).</summary>
    public const int MaxPeriodLengthMinutes = 90;

    /// <summary>حداکثر زنگ در روز (مطابق <c>TimetableRules.MaxPeriods</c>).</summary>
    public const int MaxPeriodsPerDay = 8;
    /// <summary>تعداد زنگ پیش‌فرض در روز (مدرسهٔtypical ایران: ۶).</summary>
    public const int DefaultPeriodsPerDay = 6;

    /// <summary>بعد از کدام زنگ زنگ تفریح بزرگ قرار دارد (۱-based).</summary>
    public const int BreakAfterPeriodIndex = 4;
    /// <summary>مدت زنگ تفریح بزرگ (دقیقه).</summary>
    public const int BreakDurationMinutes = 20;

    /// <summary>ساعات موظفی معلم تمام‌وقت (زنگ در هفته) — مبنای ظرفیت پیش‌فرض.</summary>
    public const int DefaultFullTimeWeeklyPeriods = 24;
    /// <summary>سقف مجاز تدریس (موظفی + اختیاری) — مبنای پیش‌فرض MaxWeeklyPeriods.</summary>
    public const int DefaultMaxTeachingWeeklyPeriods = 28;

    /// <summary>روزهای تحصیلی ایران: شنبه(0) تا پنجشنبه(5)؛ جمعه(6) تعطیل.</summary>
    public static readonly int[] IranianSchoolDays = [0, 1, 2, 3, 4, 5];

    /// <summary>ضریب مقیاس وزن‌های نرم (CP-SAT فقط ضرایب صحیح می‌پذیرد): وزن × 100.</summary>
    public const int WeightScale = 100;

    /// <summary>مقیاس‌کردن وزن صحیح (روند به نزدیک‌ترین عدد صحیح).</summary>
    public static int ScaleWeight(double weight) => (int)Math.Round(weight * WeightScale, MidpointRounding.AwayFromZero);
}