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

    public List<BellScheduleRowInput> Rows { get; set; } = [];
    public List<SelectListItem> Years { get; set; } = [];
    public List<SelectListItem> Days { get; set; } = [];
    public List<SchoolBellPeriod> Existing { get; set; } = [];

    public string? ErrorFa { get; set; }
    public string? SuccessFa { get; set; }

    public static string KindFa(int kind) => BellPeriodKindFa.ToFa((BellPeriodKind)kind);
}
