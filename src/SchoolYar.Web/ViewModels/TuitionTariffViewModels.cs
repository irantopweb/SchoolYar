namespace SchoolYar.Web.ViewModels;

// ===== Phase 7.1.5.1.1 — ViewModel و قرارداد واقعی فرم تعرفهٔ شهریه =====
// نکتهٔ مهم (TASK 01): AuditableEntity.Id از نوع Guid غیرnullable با مقدارگذاری خودکار است؛
// بنابراین bind مستقیم موجودیت برای تشخیص «ایجاد یا ویرایش» غیرقابل‌اعتماد است.
// قرارداد صریح: Id = null یعنی رکورد جدید؛ presence یعنی ویرایش. چک‌باکس‌ها به‌صورت پارامتر
// مستقل bool به اکشن داده می‌شوند (فیلد تیک‌نرفته در POST غایب است و binder آن را false می‌گیرد).

/// <summary>فرم ایجاد/ویرایش تعرفهٔ شهریه.</summary>
public sealed class TuitionTariffForm
{
    /// <summary>null = ایجاد تعرفهٔ جدید؛ در غیر این صورت = ویرایش رکورد موجود.</summary>
    public Guid? Id { get; set; }

    public Guid AcademicYearId { get; set; }

    /// <summary>پایهٔ تحصیلی — باید از ساختار واقعی مدرسه انتخاب شود.</summary>
    public int GradeLevel { get; set; }

    /// <summary>نوع درخواست پذیرش (نام enum)؛ null/خالی = مشترک برای همهٔ انواع.</summary>
    public string? ApplicationType { get; set; }

    public string TitleFa { get; set; } = string.Empty;

    /// <summary>مبلغ به‌صورت متن خام — سمت سرور نرمال‌سازی و اعتبارسنجی می‌شود (ارقام فارسی/انگلیسی + جداکننده هزارگان).</summary>
    public string Amount { get; set; } = "0";

    /// <summary>تاریخ شروع اعتبار (شمسی).</summary>
    public string? ValidFromJalali { get; set; }

    /// <summary>تاریخ پایان اعتبار (شمسی).</summary>
    public string? ValidToJalali { get; set; }

    public string? DescriptionFa { get; set; }
}