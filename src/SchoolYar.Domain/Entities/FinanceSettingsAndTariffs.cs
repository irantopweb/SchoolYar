using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

// ===== Phase 7.1.5.1.1 — تنظیمات مالی و تعرفه‌های شهریه =====
// اصول: مبالغ همیشه decimal (ریال واحد پایهٔ ذخیره؛ تومان فقط واحد نمایش)؛ بدون Float/Double؛
// جداسازی مدرسه/سال تحصیلی؛ حذف نرم (هرگز حذف فیزیکی)؛ Version تعرفه برای Snapshot آیندهٔ صورتحساب.
// توجه: صورتحساب‌های صادرشده مبلغ (TotalAmount) را خود ذخیره می‌کنند؛ تغییر تعرفه تاریخی بر صورتحساب‌های قبلی اثر ندارد.

/// <summary>واحد نمایش مبالغ (ذخیره همیشه به ریال است؛ تبدیل فقط در لایهٔ نمایش).</summary>
public enum FinancialDisplayCurrency { Rial = 0, Toman = 1 }

/// <summary>روش گرد کردن مبالغ مالی (اعمال در فازهای بعد؛ فعلاً فقط ذخیره تنظیم).</summary>
public enum AmountRoundingMethod { None = 0, NearestToman = 1, NearestThousand = 2, NearestFiveThousand = 3 }

/// <summary>تنظیمات مالی مدرسه — یک ردیف به ازای هر مدرسه (در سطح مدرسه؛ سال تحصیلی نقطهٔ توسعهٔ آینده).</summary>
public class SchoolFinancialSettings : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }

    /// <summary>واحد پول پایهٔ ذخیره‌سازی — همیشه ریال.</summary>
    public string BaseCurrencyFa { get; set; } = "ریال";

    /// <summary>واحد نمایش مبالغ در فرم‌ها/گزارش‌ها/پیام‌ها (تغییر آن مبلغ ذخیره‌شده را تغییر نمی‌دهد).</summary>
    public FinancialDisplayCurrency DisplayCurrency { get; set; } = FinancialDisplayCurrency.Rial;

    public AmountRoundingMethod RoundingMethod { get; set; } = AmountRoundingMethod.None;

    /// <summary>امکان پذیرش/ثبت‌نام اقساطی.</summary>
    public bool InstallmentsAllowed { get; set; } = true;

    /// <summary>امکان اعمال تخفیف.</summary>
    public bool DiscountsAllowed { get; set; } = true;

    /// <summary>تخفیف نیازمند تأیید است.</summary>
    public bool DiscountApprovalRequired { get; set; }

    /// <summary>دریافت مالی نیازمند تأیید است.</summary>
    public bool ReceiptApprovalRequired { get; set; }

    /// <summary>ثبت‌نام با بدهی مجاز است.</summary>
    public bool AllowEnrollWithDebt { get; set; }

    /// <summary>حداقل پیش‌پرداخت ثبت‌نام (ریال).</summary>
    public decimal MinEnrollPrepayment { get; set; }

    /// <summary>حداکثر بدهی مجاز برای ثبت‌نام (ریال).</summary>
    public decimal? MaxEnrollDebt { get; set; }

    /// <summary>نیازمند تأیید مسئول مالی است.</summary>
    public bool FinanceApprovalRequired { get; set; }

    /// <summary>توضیحات مالی قابل ارائه به خانواده.</summary>
    public string? FamilyNotesFa { get; set; }
}

/// <summary>تعرفهٔ شهریه — بر پایهٔ مدرسه/سال تحصیلی/پایه/نوع درخواست. Version برای Snapshot آینده.</summary>
public class TuitionTariff : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid AcademicYearId { get; set; }
    public AcademicYear? AcademicYear { get; set; }

    /// <summary>پایهٔ تحصیلی — از ساختار واقعی مدرسه (Classrooms).</summary>
    public int GradeLevel { get; set; }

    /// <summary>نوع درخواست پذیرش؛ null = تعرفهٔ مشترک برای همهٔ انواع درخواست.</summary>
    public AdmissionApplicationType? ApplicationType { get; set; }

    public string TitleFa { get; set; } = string.Empty;

    /// <summary>مبلغ تعرفه — همیشه به ریال ذخیره می‌شود (صفر = تعرفهٔ رایگان مجاز).</summary>
    public decimal Amount { get; set; }

    public DateTime? ValidFromUtc { get; set; }
    public DateTime? ValidToUtc { get; set; }

    /// <summary>وضعیت فعال (غیرفعال‌سازی =软 حذف؛ رکورد حفظ می‌شود).</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>نسخهٔ تعرفه — با هر ویرایش افزایش می‌یابد (پیش‌بینی Snapshot برای صورتحساب‌های آتی).</summary>
    public int Version { get; set; } = 1;

    public string? DescriptionFa { get; set; }
}