using SchoolYar.TimetableEngine;

namespace SchoolYar.TimetableEngine.Model;

/// <summary>
/// وزن‌های محدودیت‌های نرم (بند ۳ مأموریت). مقدار ۰ = غیرفعال.
/// همهٔ وزن‌ها قابل تنظیم توسط کاربر (UI/پیکربندی) و با مقیاس <see cref="TimetableConstants.WeightScale"/>
/// به ضرایب صحیح CP-SAT تبدیل می‌شوند.
/// </summary>
public sealed class SoftConstraintWeights
{
    /// <summary>کاهش ساعات بیکاری (شکاف) معلمان.</summary>
    public double TeacherIdleGap { get; init; } = 3.0;
    /// <summary>تجمع چند زنگ یک درس در یک روز (توزیع مناسب در هفته).</summary>
    public double SameDaySubjectCluster { get; init; } = 2.0;
    /// <summary>تجمع دروس سنگین در یک روز.</summary>
    public double HeavySubjectCluster { get; init; } = 2.0;
    /// <summary>ترجیح دروس نیازمند تمرکز در زنگ‌های ابتدایی روز.</summary>
    public double MorningPreferred { get; init; } = 1.5;
    /// <summary>خستگی زنگ آخر روز.</summary>
    public double LastPeriodFatigue { get; init; } = 1.0;
    /// <summary>تحقق ترجیحات معلمان (پاداش).</summary>
    public double TeacherPreference { get; init; } = 2.0;
    /// <summary>تداوم معلم نسبت به برنامهٔ قبلی (کاهش تغییرات).</summary>
    public double TeacherContinuity { get; init; } = 1.0;
}

/// <summary>پروفایل‌های وزن برای تولید برنامه‌های پیشنهادی متفاوت (بند ۶).</summary>
public static class PlanProfiles
{
    /// <summary>برنامهٔ A — تمرکز بر کیفیت آموزشی.</summary>
    public static SoftConstraintWeights EducationQuality => new()
    {
        TeacherIdleGap = 3.0, SameDaySubjectCluster = 4.0, HeavySubjectCluster = 3.0,
        MorningPreferred = 5.0, LastPeriodFatigue = 3.0, TeacherPreference = 1.0, TeacherContinuity = 0.5,
    };

    /// <summary>برنامهٔ B — تمرکز بر رضایت و بهره‌وری معلمان.</summary>
    public static SoftConstraintWeights TeacherSatisfaction => new()
    {
        TeacherIdleGap = 5.0, SameDaySubjectCluster = 1.0, HeavySubjectCluster = 1.0,
        MorningPreferred = 1.0, LastPeriodFatigue = 2.0, TeacherPreference = 6.0, TeacherContinuity = 4.0,
    };

    /// <summary>برنامهٔ C — تمرکز بر استفادهٔ بهینه از منابع مدرسه.</summary>
    public static SoftConstraintWeights ResourceEfficiency => new()
    {
        TeacherIdleGap = 2.0, SameDaySubjectCluster = 2.0, HeavySubjectCluster = 4.0,
        MorningPreferred = 2.0, LastPeriodFatigue = 1.0, TeacherPreference = 1.0, TeacherContinuity = 5.0,
    };
}

/// <summary>مسئلهٔ زمان‌بندی: ورودی کامل موتور (بدون EF/HTTP — قابل تست). Record برای کپی با <c>with</c> در تولید برنامه‌های جایگزین.</summary>
public sealed record TimetableProblem
{
    /// <summary>روزهای تحصیلی (0=شنبه … 5=پنجشنبه).</summary>
    public required IReadOnlyList<int> SchoolDays { get; init; }
    /// <summary>تعداد زنگ در روز (1..8).</summary>
    public required int PeriodsPerDay { get; init; }
    public required IReadOnlyList<ClassroomInput> Classrooms { get; init; }
    public required IReadOnlyList<SubjectInput> Subjects { get; init; }
    public required IReadOnlyList<TeacherInput> Teachers { get; init; }
    /// <summary>فضاهای فیزیکی (تحلیل امکان‌پذیری از آن‌ها استفاده می‌کند؛ تخصیص فضا در v1).</summary>
    public IReadOnlyList<RoomInput> Rooms { get; init; } = [];
    public IReadOnlyList<LockedSlot> LockedSlots { get; init; } = [];
    public IReadOnlyList<PreviousSlot> PreviousPlan { get; init; } = [];
    public SoftConstraintWeights Weights { get; init; } = new();
    /// <summary>محدودیت زمانی حل (ثانیه).</summary>
    public int TimeLimitSeconds { get; init; } = 60;
    /// <summary>تعداد workerهای جستجو (موازی).</summary>
    public int NumWorkers { get; init; } = 8;
    /// <summary>seed جستجو (تکرارپذیری).</summary>
    public int RandomSeed { get; init; } = 1405;
}