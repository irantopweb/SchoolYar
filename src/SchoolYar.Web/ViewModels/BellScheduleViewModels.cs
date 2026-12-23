using Microsoft.AspNetCore.Mvc.Rendering;
using SchoolYar.Domain.Entities;

namespace SchoolYar.Web.ViewModels;

/// <summary>یک ردیف ورودی ساعت‌بندی (OR-06 TASK 03) — از فرم مدیریت زنگ‌ها.</summary>
public class BellScheduleRowInput
{
    public int OrderIndex { get; set; }
    public int? PeriodIndex { get; set; }
    /// <summary>مقدار عددی BellPeriodKind (۰=زنگ درس، ۱=تفریح، ۲=ناهار، ۳=نماز).</summary>
    public int Kind { get; set; }
    public string Title { get; set; } = string.Empty;
    /// <summary>ساعت شروع به قالب HH:mm (ارقام فارسی هم پذیرفته می‌شود).</summary>
    public string Start { get; set; } = string.Empty;
    public string End { get; set; } = string.Empty;
}

/// <summary>فرم مدیریت ساعت‌بندی روز آموزشی مدرسه.</summary>
public class BellScheduleFormViewModel
{
    /// <summary>سال تحصیلی هدف؛ null = الگوی پیش‌فرض همهٔ سال‌ها.</summary>
    public Guid? YearId { get; set; }
    /// <summary>۰=شنبه … ۶=جمعه؛ null = همهٔ روزها.</summary>
    public int? DayOfWeek { get; set; }

    /// <summary>اگر مقدار داشته باشد، ردیف‌ها برای یک استثنای تاریخ‌محور (امتحانات/تغییر موقت) ویرایش می‌شوند.</summary>
    public Guid? OverrideId { get; set; }
    public string? OverrideTitleFa { get; set; }
    public bool OverrideIsHoliday { get; set; }

    public List<BellScheduleRowInput> Rows { get; set; } = [];
    public List<SelectListItem> Years { get; set; } = [];
    public List<SelectListItem> Days { get; set; } = [];
    public List<SchoolBellPeriod> Existing { get; set; } = [];

    /// <summary>فهرست استثناهای تاریخ‌محور مدرسه (تعطیلی/امتحانات/تغییر موقت).</summary>
    public List<SchoolBellScheduleOverride> Overrides { get; set; } = [];

    /// <summary>OR-06.1 TASK 03: منبع الگوی نمایش‌داده‌شده (عمومی/سالانه/روزانه/استثنا) برای شفافیت اولویت‌ها.</summary>
    public string? EffectiveSourceFa { get; set; }
    /// <summary>OR-06.1 TASK 03: آیا در این دامنه ردیفی تعریف شده است؟ (برای پیام راهنمای مدیر)</summary>
    public bool HasOwnRows { get; set; }

    public string? ErrorFa { get; set; }
    public string? SuccessFa { get; set; }

    public static string KindFa(int kind) => BellPeriodKindFa.ToFa((BellPeriodKind)kind);
    public static string OverrideKindFa(int kind) => BellScheduleOverrideKindFa.ToFa((BellScheduleOverrideKind)kind);
}

/// <summary>ورودی فرم افزودن/ویرایش استثنای تاریخ‌محور ساعت‌بندی.</summary>
public class BellScheduleOverrideInput
{
    public Guid? Id { get; set; }
    public string Title { get; set; } = string.Empty;
    /// <summary>۰=تعطیل، ۱=امتحانات، ۲=تغییر موقت.</summary>
    public int Kind { get; set; }
    /// <summary>تاریخ شروع شمسی (مثل 1405/10/12).</summary>
    public string FromJalali { get; set; } = string.Empty;
    public string ToJalali { get; set; } = string.Empty;
    public string? Note { get; set; }
    public bool IsActive { get; set; } = true;
}
