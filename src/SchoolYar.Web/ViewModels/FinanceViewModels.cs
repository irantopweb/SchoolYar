using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using SchoolYar.Domain.Entities;

namespace SchoolYar.Web.ViewModels;

// ===================== فهرست صورت‌حساب‌ها =====================
public class FinanceIndexViewModel
{
    public List<InvoiceListRow> Invoices { get; set; } = [];
    /// <summary>مجموع مطالبات (مانده تمام صورت‌حساب‌های فعال).</summary>
    public decimal TotalReceivable { get; set; }
    /// <summary>مجموع دریافت‌شده‌ها.</summary>
    public decimal TotalCollected { get; set; }
    /// <summary>مبلغ معوق (اقساط سررسیدگذشته پرداخت‌نشده).</summary>
    public decimal OverdueAmount { get; set; }
    public int OverdueInvoiceCount { get; set; }
    // ===== Phase 7.1.5.1.1 — آمار زیرساخت تعرفه/تنظیمات برای داشبورد مالی =====
    /// <summary>تعداد کل تعرفه‌های فعال مدرسه.</summary>
    public int ActiveTariffCount { get; set; }
    /// <summary>تعداد پایه‌های دارای تعرفهٔ فعال (سال تحصیلی جاری).</summary>
    public int GradesWithTariffCount { get; set; }
    /// <summary>تعداد پایه‌های فاقد تعرفهٔ فعال.</summary>
    public int GradesWithoutTariffCount { get; set; }
    /// <summary>آیا تنظیمات مالی مدرسه پیکربندی شده است.</summary>
    public bool SettingsConfigured { get; set; }
    public List<SelectListItem> StatusOptions { get; set; } = [];
    public string? Status { get; set; }
    public string? Search { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 25;
    public int TotalCount { get; set; }
    public int TotalPages => PageSize <= 0 ? 1 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}

public class InvoiceListRow
{
    public Guid Id { get; set; }
    public string StudentName { get; set; } = string.Empty;
    public string FileNumber { get; set; } = string.Empty;
    public decimal TotalAmount { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal Balance { get; set; }
    public string StatusFa { get; set; } = string.Empty;
    public string StatusKey { get; set; } = string.Empty;
    public string BadgeClass { get; set; } = string.Empty;
    public string? Description { get; set; }
}

// ===================== جزئیات صورت‌حساب =====================
public class InvoiceDetailViewModel
{
    public required TuitionInvoice Invoice { get; init; }
    public string StudentName { get; set; } = string.Empty;
    public string FileNumber { get; set; } = string.Empty;
    public decimal PaidAmount { get; set; }
    public decimal Balance { get; set; }
    public List<Installment> Installments { get; set; } = [];
    public List<Payment> Payments { get; set; } = [];
    public List<SelectListItem> MethodOptions { get; set; } = [];
}

// ===================== فرم صدور صورت‌حساب =====================
public class InvoiceFormViewModel
{
    public List<SelectListItem> StudentOptions { get; set; } = [];
    public List<SelectListItem> YearOptions { get; set; } = [];

    [Required(ErrorMessage = "دانش‌آموز الزامی است.")]
    [Display(Name = "دانش‌آموز")]
    public Guid StudentId { get; set; }

    [Display(Name = "سال تحصیلی")]
    public Guid? AcademicYearId { get; set; }

    [Range(0, 1_000_000_000, ErrorMessage = "مبلغ شهریه نامعتبر است.")]
    [Display(Name = "مجموع شهریه")]
    public decimal TotalAmount { get; set; }

    [Range(1, 12, ErrorMessage = "تعداد اقساط باید بین ۱ تا ۱۲ باشد.")]
    [Display(Name = "تعداد اقساط")]
    public int InstallmentCount { get; set; } = 1;

    [Display(Name = "توضیح")]
    [StringLength(500)]
    public string? Description { get; set; }

    /// <summary>سررسید قسط اول (شمسی). اقساط بعدی ماهانه پس از آن تعیین می‌شوند.</summary>
    [Display(Name = "سررسید قسط اول (شمسی)")]
    public string FirstDueDateJalali { get; set; } = string.Empty;
}

// ===================== فرم ثبت پرداخت =====================
public class RecordPaymentForm
{
    public Guid InvoiceId { get; set; }

    [Range(0.01, 1_000_000_000, ErrorMessage = "مبلغ پرداخت نامعتبر است.")]
    [Display(Name = "مبلغ پرداخت")]
    public decimal Amount { get; set; }

    [Display(Name = "روش پرداخت")]
    public PaymentMethod Method { get; set; } = PaymentMethod.Cash;

    [Display(Name = "شماره فیش / پیگیری")]
    [StringLength(100)]
    public string? Reference { get; set; }

    [StringLength(500)]
    public string? Description { get; set; }

    [Display(Name = "تاریخ پرداخت (شمسی)")]
    public string PaidAtJalali { get; set; } = string.Empty;
}

// ===================== فهرست هزینه‌ها =====================
public class ExpenseListViewModel
{
    public List<ExpenseRow> Expenses { get; set; } = [];
    public decimal PendingTotal { get; set; }
    public decimal ApprovedTotal { get; set; }
    public List<SelectListItem> StatusOptions { get; set; } = [];
    public string? Status { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 25;
    public int TotalCount { get; set; }
    public int TotalPages => PageSize <= 0 ? 1 : (int)Math.Ceiling(TotalCount / (double)PageSize);
    public bool CanApprove { get; set; }
}

public class ExpenseRow
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string CategoryFa { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string DateJalali { get; set; } = string.Empty;
    public string StatusFa { get; set; } = string.Empty;
    public string StatusKey { get; set; } = string.Empty;
    public string BadgeClass { get; set; } = string.Empty;
}

// ===================== فرم ثبت هزینه =====================
public class ExpenseFormViewModel
{
    public List<SelectListItem> CategoryOptions { get; set; } = [];

    [Required(ErrorMessage = "عنوان هزینه الزامی است.")]
    [StringLength(200)]
    [Display(Name = "عنوان هزینه")]
    public string Title { get; set; } = string.Empty;

    [Display(Name = "دسته‌بندی")]
    public ExpenseCategory Category { get; set; } = ExpenseCategory.Other;

    [Range(0.01, 1_000_000_000, ErrorMessage = "مبلغ هزینه نامعتبر است.")]
    [Display(Name = "مبلغ")]
    public decimal Amount { get; set; }

    [Display(Name = "تاریخ هزینه (شمسی)")]
    public string DateJalali { get; set; } = string.Empty;

    [StringLength(1000)]
    [Display(Name = "توضیحات")]
    public string? Description { get; set; }
}