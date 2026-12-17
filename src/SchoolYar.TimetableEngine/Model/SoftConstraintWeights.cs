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

    // ---------- وزن‌های جدید Phase 2 (همگی پیش‌فرض ۰ = غیرفعال؛ رفتار موجود حفظ می‌شود) ----------

    /// <summary>پاداش حفظ زنگ‌های عیناً مشابه برنامهٔ قبلی (حداقل تغییر برنامه — سناریوی A اضطراری).</summary>
    public double PreviousSlotRetention { get; init; } = 0.0;
    /// <summary>جریمهٔ هر زنگ بدون پوشش (حالت اضطراری). باید مقدار آن بسیار بزرگ‌تر
    /// از سایر وزن‌ها باشد تا اولیت واژگانی (lexicographic) تضمین شود:
    /// هیچ بهبود کیفی هرگز توجیه پوشش‌ندادن یک زنگ را ندارد.</summary>
    public double UncoveredSlotPenalty { get; init; } = 0.0;
    /// <summary>جریمهٔ نرم زنگ خالی بین درس‌ها (وقتی سیاست NoIntermediateGaps سخت نیست).</summary>
    public double SoftGapPenalty { get; init; } = 0.0;
    /// <summary>جریمهٔ نرم انحراف از توزیع متعادل ساعات روزانه.</summary>
    public double DailyBalancePenalty { get; init; } = 0.0;
    /// <summary>جریمهٔ نرم هر روز دارای دقیقاً یک زنگ.</summary>
    public double SinglePeriodDayPenalty { get; init; } = 0.0;
    /// <summary>جریمهٔ نرم ساعات اضافه‌کاری معلم (فراتر از ساعات موظفی
    /// <see cref="TimetableConstants.DefaultFullTimeWeeklyPeriods"/>) — مبنای سناریوی «کمترین هزینه عملیاتی».</summary>
    public double OvertimePenalty { get; init; } = 0.0;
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

    // ---------- پروفایل‌های بازبرنامه‌ریزی اضطراری (Phase 2 — بخش ۵) ----------
    // UncoveredSlotPenalty=1000 در همه: اولیت واژگانی — پوشش کامل همواره بر کیفیت/هزینه اولویت دارد.

    /// <summary>سناریوی A اضطراری — کمترین تغییر برنامه (حفظ حداکثری زنگ‌های پایه).</summary>
    public static SoftConstraintWeights EmergencyMinimumDisruption => new()
    {
        TeacherIdleGap = 1.0, SameDaySubjectCluster = 2.0, HeavySubjectCluster = 1.0,
        MorningPreferred = 1.0, LastPeriodFatigue = 1.0, TeacherPreference = 0.5, TeacherContinuity = 4.0,
        PreviousSlotRetention = 10.0, UncoveredSlotPenalty = 1000.0, OvertimePenalty = 2.0,
    };

    /// <summary>سناریوی B اضطراری — بیشترین کیفیت آموزشی (با پایداری جزئی).</summary>
    public static SoftConstraintWeights EmergencyMaximumQuality => new()
    {
        TeacherIdleGap = 3.0, SameDaySubjectCluster = 4.0, HeavySubjectCluster = 3.0,
        MorningPreferred = 5.0, LastPeriodFatigue = 3.0, TeacherPreference = 1.0, TeacherContinuity = 1.0,
        PreviousSlotRetention = 1.0, UncoveredSlotPenalty = 1000.0, OvertimePenalty = 1.0,
    };

    /// <summary>سناریوی C اضطراری — کمترین هزینه عملیاتی (حداقل اضافه‌کاری و جایگزینی).</summary>
    public static SoftConstraintWeights EmergencyMinimumCost => new()
    {
        TeacherIdleGap = 2.0, SameDaySubjectCluster = 2.0, HeavySubjectCluster = 2.0,
        MorningPreferred = 1.0, LastPeriodFatigue = 1.0, TeacherPreference = 0.5, TeacherContinuity = 2.0,
        PreviousSlotRetention = 2.0, UncoveredSlotPenalty = 1000.0, OvertimePenalty = 8.0,
    };

    /// <summary>
    /// ادغام جریمه‌های نرمِ سیاست مدرسه در وزن‌های یک پروفایل:
    /// جریمه‌های سیاست (زنگ خالی نرم/توازن/روز تک‌زنگ) باید بر همهٔ
    /// پروفایل‌ها اعمال شوند، نه فقط وزن پایه مسئله.
    /// </summary>
    public static SoftConstraintWeights ApplyPolicyPenalties(SoftConstraintWeights profile, SoftConstraintWeights policy) => new()
    {
        TeacherIdleGap = profile.TeacherIdleGap,
        SameDaySubjectCluster = profile.SameDaySubjectCluster,
        HeavySubjectCluster = profile.HeavySubjectCluster,
        MorningPreferred = profile.MorningPreferred,
        LastPeriodFatigue = profile.LastPeriodFatigue,
        TeacherPreference = profile.TeacherPreference,
        TeacherContinuity = profile.TeacherContinuity,
        PreviousSlotRetention = profile.PreviousSlotRetention,
        UncoveredSlotPenalty = profile.UncoveredSlotPenalty,
        SoftGapPenalty = policy.SoftGapPenalty > 0 ? policy.SoftGapPenalty : profile.SoftGapPenalty,
        DailyBalancePenalty = policy.DailyBalancePenalty > 0 ? policy.DailyBalancePenalty : profile.DailyBalancePenalty,
        SinglePeriodDayPenalty = policy.SinglePeriodDayPenalty > 0 ? policy.SinglePeriodDayPenalty : profile.SinglePeriodDayPenalty,
        OvertimePenalty = profile.OvertimePenalty,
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
    /// <summary>اسلات‌های مسدود (تعطیلی کلاس/فضا/روز — Phase 2 اضطراری).</summary>
    public IReadOnlyList<BlockedSlot> BlockedSlots { get; init; } = [];
    public SoftConstraintWeights Weights { get; init; } = new();
    /// <summary>
    /// سیاست زنگ خالی دانش‌آموزان و ریتم روزانه (Phase 2 — بخش ۱).
    /// پیش‌فرض: آسان‌گیرانه — رفتار موجود بدون تغییر می‌ماند.
    /// </summary>
    public StudentIdlePolicy IdlePolicy { get; init; } = StudentIdlePolicy.Permissive;
    /// <summary>
    /// حالت بازبرنامه‌ریزی اضطراری (Phase 2 — بخش ۵): اجازهٔ زنگ بدون پوشش.
    /// H1 از «تساوی ساعات» به «سقف ساعات + جریمهٔ سنگین هر زنگ بدون پوشش»
    /// تبدیل می‌شود تا موتور همیشه بهترین پوشش جزئی را تولید کند و زنگ‌های
    /// بدون پوشش صریحاً گزارش شوند (هرگز پنهان نمی‌شوند).
    /// </summary>
    public bool AllowUncoveredSlots { get; init; }
    /// <summary>محدودیت زمانی حل (ثانیه).</summary>
    public int TimeLimitSeconds { get; init; } = 60;
    /// <summary>تعداد workerهای جستجو (موازی).</summary>
    public int NumWorkers { get; init; } = 8;
    /// <summary>seed جستجو (تکرارپذیری).</summary>
    public int RandomSeed { get; init; } = 1405;
}