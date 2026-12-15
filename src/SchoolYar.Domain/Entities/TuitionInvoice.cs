using System.ComponentModel.DataAnnotations.Schema;
using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

/// <summary>وضعیت صورت‌حساب شهریه.</summary>
public enum InvoiceStatus
{
    /// <summary>پیش‌نویس (هنوز صادر نشده)</summary>
    Draft = 0,
    /// <summary>صادر شده و دارای اقساط سررسید</summary>
    Issued = 1,
    /// <summary>پرداخت جزئی</summary>
    PartiallyPaid = 2,
    /// <summary>تسویه کامل</summary>
    Paid = 3,
    /// <summary>معوق (قسط سررسید گذشته پرداخت نشده)</summary>
    Overdue = 4,
    /// <summary>لغو شده</summary>
    Cancelled = 5,
}

/// <summary>وضعیت یک قسط.</summary>
public enum InstallmentStatus
{
    /// <summary>در انتظار پرداخت</summary>
    Pending = 0,
    /// <summary>پرداخت شده</summary>
    Paid = 1,
    /// <summary>سررسید گذشته و پرداخت نشده</summary>
    Overdue = 2,
    /// <summary>لغو شده</summary>
    Cancelled = 3,
}

/// <summary>
/// صورت‌حساب شهریه یک دانش‌آموز در یک سال تحصیلی؛ متشکل از اقساط و پرداخت‌ها.
/// مبالغ به واحد پول مدرسه (School.Currency) است.
/// </summary>
public class TuitionInvoice : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;
    public Guid AcademicYearId { get; set; }
    public AcademicYear AcademicYear { get; set; } = null!;

    /// <summary>مجموع شهریه.</summary>
    public decimal TotalAmount { get; set; }
    /// <summary>تعداد اقساط پیش‌بینی‌شده.</summary>
    public int InstallmentCount { get; set; } = 1;
    public InvoiceStatus Status { get; set; } = InvoiceStatus.Draft;
    public DateTime? IssuedAt { get; set; }
    /// <summary>توضیح (مثلاً «شهریه ترم اول»).</summary>
    public string? Description { get; set; }

    public ICollection<Installment> Installments { get; set; } = new List<Installment>();
    public ICollection<Payment> Payments { get; set; } = new List<Payment>();

    /// <summary>مجموع مبالغ پرداخت‌شده (محاسباتی، نگاشت نمی‌شود).</summary>
    [NotMapped]
    public decimal PaidAmount => Payments.Where(p => !p.IsDeleted).Sum(p => p.Amount);
    /// <summary>مانده قابل پرداخت (محاسباتی، نگاشت نمی‌شود).</summary>
    [NotMapped]
    public decimal Balance => TotalAmount - PaidAmount;
}

/// <summary>یک قسط از صورت‌حساب شهریه با سررسید مشخص.</summary>
public class Installment : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid InvoiceId { get; set; }
    public TuitionInvoice Invoice { get; set; } = null!;
    /// <summary>شماره قسط (۱-based).</summary>
    public int Sequence { get; set; }
    public decimal Amount { get; set; }
    /// <summary>تاریخ سررسید (روز تقویمی).</summary>
    public DateTime DueDate { get; set; }
    public InstallmentStatus Status { get; set; } = InstallmentStatus.Pending;
    public DateTime? PaidAt { get; set; }
    /// <summary>شناسه پرداختی که این قسط را تسویه کرده (اختیاری).</summary>
    public Guid? SettledByPaymentId { get; set; }
}