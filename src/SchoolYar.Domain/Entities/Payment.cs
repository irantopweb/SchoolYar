using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

/// <summary>روش پرداخت.</summary>
public enum PaymentMethod
{
    /// <summary>نقد</summary>
    Cash = 0,
    /// <summary>کارت‌به‌کارت / حواله بانکی</summary>
    BankTransfer = 1,
    /// <summary>درگاه آنلاین / اینترنتی</summary>
    Online = 2,
    /// <summary>چک</summary>
    Check = 3,
    /// <summary>سایر</summary>
    Other = 4,
}

/// <summary>
/// یک پرداخت واقعی انجام‌شده روی صورت‌حساب شهریه.
/// پرداخت می‌تواند کل صورت‌حساب یا یک/چند قسط مشخص را پوشش دهد.
/// </summary>
public class Payment : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid InvoiceId { get; set; }
    public TuitionInvoice Invoice { get; set; } = null!;

    /// <summary>مبلغ پرداخت‌شده.</summary>
    public decimal Amount { get; set; }
    /// <summary>زمان/تاریخ پرداخت (روز تقویمی + زمان ثبت).</summary>
    public DateTime PaidAt { get; set; }
    public PaymentMethod Method { get; set; } = PaymentMethod.Cash;
    /// <summary>شماره فیش / کد پیگیری بانکی.</summary>
    public string? Reference { get; set; }
    public string? Description { get; set; }
    /// <summary>کاربر ثبت‌کننده پرداخت (مسئول مالی).</summary>
    public Guid? ReceivedByUserId { get; set; }

    public static string MethodFa(PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => "نقد",
        PaymentMethod.BankTransfer => "کارت‌به‌کارت/حواله",
        PaymentMethod.Online => "اینترنتی",
        PaymentMethod.Check => "چک",
        PaymentMethod.Other => "سایر",
        _ => method.ToString(),
    };
}