using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

/// <summary>دسته‌بندی هزینه.</summary>
public enum ExpenseCategory
{
    /// <summary>حقوق و دستمزد</summary>
    Salary = 0,
    /// <summary>قبض و مشترکات (آب، برق، گاز)</summary>
    Utilities = 1,
    /// <summary>تعمیرات و نگهداری</summary>
    Maintenance = 2,
    /// <summary>سرویس و رفت‌وآمد</summary>
    Transportation = 3,
    /// <summary>ملزومات و تجهیزات</summary>
    Supplies = 4,
    /// <summary>فوق‌برنامه و فرهنگی</summary>
    Cultural = 5,
    /// <summary>سایر</summary>
    Other = 6,
}

/// <summary>وضعیت گردش کار هزینه (ثبت → تأیید → پرداخت).</summary>
public enum ExpenseStatus
{
    /// <summary>در انتظار تأیید مدیر</summary>
    PendingApproval = 0,
    /// <summary>تأیید شده</summary>
    Approved = 1,
    /// <summary>رد شده</summary>
    Rejected = 2,
    /// <summary>پرداخت شده</summary>
    Paid = 3,
}

/// <summary>
/// سند هزینه مدرسه با گردش تأیید. ثبت هزینه توسط مسئول مالی و تأیید توسط مدیر.
/// </summary>
public class Expense : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public ExpenseCategory Category { get; set; } = ExpenseCategory.Other;
    public string Title { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    /// <summary>تاریخ هزینه (روز تقویمی).</summary>
    public DateTime Date { get; set; }
    public string? Description { get; set; }

    public ExpenseStatus Status { get; set; } = ExpenseStatus.PendingApproval;
    /// <summary>کاربر ثبت‌کننده درخواست.</summary>
    public Guid? RequestedByUserId { get; set; }
    /// <summary>کاربر تأییدکننده (مدیر) و زمان/یادداشت تأیید یا رد.</summary>
    public Guid? ApprovedByUserId { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public string? ApprovalNote { get; set; }
    public DateTime? PaidAt { get; set; }

    public static string CategoryFa(ExpenseCategory category) => category switch
    {
        ExpenseCategory.Salary => "حقوق و دستمزد",
        ExpenseCategory.Utilities => "قبض و مشترکات",
        ExpenseCategory.Maintenance => "تعمیرات و نگهداری",
        ExpenseCategory.Transportation => "سرویس و رفت‌وآمد",
        ExpenseCategory.Supplies => "ملزومات و تجهیزات",
        ExpenseCategory.Cultural => "فوق‌برنامه و فرهنگی",
        ExpenseCategory.Other => "سایر",
        _ => category.ToString(),
    };

    public static string StatusFa(ExpenseStatus status) => status switch
    {
        ExpenseStatus.PendingApproval => "در انتظار تأیید",
        ExpenseStatus.Approved => "تأیید شده",
        ExpenseStatus.Rejected => "رد شده",
        ExpenseStatus.Paid => "پرداخت شده",
        _ => status.ToString(),
    };

    /// <summary>گذارهای مجاز گردش کار هزینه.</summary>
    public static bool CanTransition(ExpenseStatus from, ExpenseStatus to) => (from, to) switch
    {
        (ExpenseStatus.PendingApproval, ExpenseStatus.Approved) => true,
        (ExpenseStatus.PendingApproval, ExpenseStatus.Rejected) => true,
        (ExpenseStatus.Approved, ExpenseStatus.Paid) => true,
        (ExpenseStatus.Approved, ExpenseStatus.Rejected) => true,
        _ => false,
    };
}