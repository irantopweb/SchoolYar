using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

/// <summary>نوع فضای فیزیکی (متناظر با RoomType موتور).</summary>
public enum SpaceType
{
    General = 0,
    Lab = 1,
    Workshop = 2,
    Gym = 3,
}

/// <summary>فضای فیزیکی مدرسه (آزمایشگاه/کارگاه/سالن... — Phase 2؛ تحلیل تداخل و تعطیلی‌ها).</summary>
public class PhysicalSpace : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public string Name { get; set; } = string.Empty;
    public SpaceType Type { get; set; } = SpaceType.General;
    /// <summary>ظرفیت (تعداد دانش‌آموز).</summary>
    public int Capacity { get; set; } = 30;
    public bool IsActive { get; set; } = true;
}

/// <summary>
/// سیاست زنگ خالی و ریتم روزانهٔ مدرسه (Phase 2 — بخش ۱):
/// نگاشت مستقیم به StudentIdlePolicy موتور. یک ردیف به‌ازای هر مدرسه.
/// </summary>
public class SchoolTimetablePolicy : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    /// <summary>ممنوعیت زنگ خالی بین کلاس‌ها (قید سخت H10).</summary>
    public bool NoIntermediateGaps { get; set; }
    /// <summary>الزام آغاز برنامه از زنگ اول روز.</summary>
    public bool StartFromFirstPeriod { get; set; }
    /// <summary>حداکثر تعداد زنگ روزانه (null = بدون محدودیت).</summary>
    public int? MaxPeriodsPerDay { get; set; }
    /// <summary>حداقل تعداد زنگ روزانه (null = بدون محدودیت).</summary>
    public int? MinPeriodsPerDay { get; set; }
    /// <summary>توزیع متعادل ساعات آموزشی در روزها (جریمهٔ نرم).</summary>
    public bool BalancedDailyHours { get; set; }
    /// <summary>جلوگیری از روز آموزشی با یک زنگ (جریمهٔ نرم).</summary>
    public bool NoSinglePeriodDays { get; set; }
    /// <summary>زنگ‌های تفریح رسمی (CSV؛ مثلاً «4» یا «4,5») — استثنای زنگ خالی.</summary>
    public string BreakPeriodsCsv { get; set; } = string.Empty;
    /// <summary>جریمهٔ نرم زنگ خالی (وقتی NoIntermediateGaps سخت نیست).</summary>
    public double? SoftGapPenalty { get; set; }
    /// <summary>جریمهٔ نرم انحراف از توزیع متعادل.</summary>
    public double? DailyBalancePenalty { get; set; }
    /// <summary>جریمهٔ نرم روزهای تک‌زنگ.</summary>
    public double? SinglePeriodDayPenalty { get; set; }
}