using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

/// <summary>OR-07.2.1 TASK 04: وضعیت‌های گردش اجرایی یک اقدام پیگیری جلسه.</summary>
public enum FollowUpActionStatus
{
    /// <summary>در انتظار انجام (ایجادشده)</summary>
    Pending = 0,
    /// <summary>در حال انجام</summary>
    InProgress = 1,
    /// <summary>نتیجه ارسال شد — در انتظار تأیید مدیر</summary>
    SubmittedForApproval = 2,
    /// <summary>تأیید نهایی شد</summary>
    Approved = 3,
    /// <summary>مدیر با ذکر دلیل برای اصلاح بازگرداند</summary>
    NeedsRevision = 4,
    /// <summary>لغوشده</summary>
    Cancelled = 5,
}

/// <summary>OR-07.2.1 TASK 04: اولویت اقدام پیگیری.</summary>
public enum FollowUpPriority
{
    Low = 0,
    Normal = 1,
    High = 2,
    Urgent = 3,
}

/// <summary>OR-07.2.1 TASK 04: نوع مسئول انجام اقدام پیگیری (برای نمایش و دسترسی).</summary>
public enum FollowUpOwnerKind
{
    Staff = 0,      // مدیر/معلم/مشاور
    Parent = 1,     // والد/سرپرست
    Student = 2,    // دانش‌آموز
}

/// <summary>
/// OR-07.2.1 TASK 04: یک «اقدام پیگیری» مستقل برای جلسه — چند اقدام به‌ازای هر جلسه.
/// شامل عنوان/شرح/مسئول/اولویت/مهلت/وضعیت/مستندات انجام/نتیجه/تأییدکننده/تاریخ‌ها.
/// </summary>
public class MeetingFollowUpAction : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid MeetingId { get; set; }
    public ParentMeetingRequest? Meeting { get; set; }

    public string TitleFa { get; set; } = string.Empty;
    public string? DescriptionFa { get; set; }
    public FollowUpPriority Priority { get; set; } = FollowUpPriority.Normal;
    public DateTime? DueAtUtc { get; set; }

    // مسئول انجام (یکی از سه مورد فعال است)
    public FollowUpOwnerKind OwnerKind { get; set; } = FollowUpOwnerKind.Staff;
    public Guid? OwnerStaffId { get; set; }
    public StaffMember? OwnerStaff { get; set; }
    public Guid? OwnerGuardianId { get; set; }
    public Guardian? OwnerGuardian { get; set; }
    public Guid? OwnerStudentId { get; set; }
    public Student? OwnerStudent { get; set; }

    public FollowUpActionStatus Status { get; set; } = FollowUpActionStatus.Pending;

    /// <summary>نتیجهٔ اعلام‌شده توسط مسئول (هنگام ارسال برای تأیید).</summary>
    public string? ResultFa { get; set; }
    /// <summary>مستندات انجام (توضیح متنی/نام مدرک)).</summary>
    public string? EvidenceFa { get; set; }
    /// <summary>تاریخ انجام/ارسال نتیجه (UTC).</summary>
    public DateTime? SubmittedForApprovalAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }

    // تأییدکننده/بازبینی مدیر
    public Guid? ReviewedByUserId { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
    public string? ReviewNoteFa { get; set; }
    public string? RevisionReasonFa { get; set; }
    public string? CancellationReasonFa { get; set; }

    public static string ToFa(FollowUpActionStatus s) => s switch
    {
        FollowUpActionStatus.Pending => "در انتظار انجام",
        FollowUpActionStatus.InProgress => "در حال انجام",
        FollowUpActionStatus.SubmittedForApproval => "در انتظار تأیید مدیر",
        FollowUpActionStatus.Approved => "تأیید نهایی",
        FollowUpActionStatus.NeedsRevision => "نیازمند اصلاح",
        FollowUpActionStatus.Cancelled => "لغوشده",
        _ => s.ToString(),
    };

    public static string BadgeClass(FollowUpActionStatus s) => s switch
    {
        FollowUpActionStatus.Approved => "status-active",
        FollowUpActionStatus.SubmittedForApproval => "status-info",
        FollowUpActionStatus.NeedsRevision => "status-danger",
        FollowUpActionStatus.Cancelled => "status-muted",
        _ => "status-pending",
    };

    public static string PriorityFa(FollowUpPriority p) => p switch
    {
        FollowUpPriority.Urgent => "فوری",
        FollowUpPriority.High => "بالا",
        FollowUpPriority.Low => "پایین",
        _ => "عادی",
    };

    public static string OwnerKindFa(FollowUpOwnerKind k) => k switch
    {
        FollowUpOwnerKind.Parent => "والد/سرپرست",
        FollowUpOwnerKind.Student => "دانش‌آموز",
        _ => "کادر/معلم",
    };

    /// <summary>OR-07.2.1 TASK 04: آیا این اقدام «معوق» است؟ (مهلت گذشته و هنوز تأیید نهایی/لغو نشده).</summary>
    public bool IsOverdue(DateTime nowUtc) => DueAtUtc is DateTime d && d < nowUtc
        && Status is FollowUpActionStatus.Pending or FollowUpActionStatus.InProgress or FollowUpActionStatus.NeedsRevision;

    public bool IsOpen => Status is FollowUpActionStatus.Pending or FollowUpActionStatus.InProgress
        or FollowUpActionStatus.SubmittedForApproval or FollowUpActionStatus.NeedsRevision;
}

/// <summary>
/// OR-07.2.1 TASK 04: ماشین حالت خالص اقدام پیگیری (قابل تست).
/// گردش: در انتظار انجام ← در حال انجام ← ارسال برای تأیید ← تأیید نهایی؛
/// با امکان بازگرداندن برای اصلاح (NeedsRevision) و لغو (Cancelled) از وضعیت‌های باز.
/// </summary>
public static class FollowUpWorkflow
{
    public static bool CanTransition(FollowUpActionStatus from, FollowUpActionStatus to) => (from, to) switch
    {
        (FollowUpActionStatus.Pending, FollowUpActionStatus.InProgress) => true,
        (FollowUpActionStatus.Pending, FollowUpActionStatus.SubmittedForApproval) => true,
        (FollowUpActionStatus.InProgress, FollowUpActionStatus.SubmittedForApproval) => true,
        (FollowUpActionStatus.NeedsRevision, FollowUpActionStatus.SubmittedForApproval) => true,
        (FollowUpActionStatus.NeedsRevision, FollowUpActionStatus.InProgress) => true,
        (FollowUpActionStatus.SubmittedForApproval, FollowUpActionStatus.Approved) => true,
        (FollowUpActionStatus.SubmittedForApproval, FollowUpActionStatus.NeedsRevision) => true,
        (FollowUpActionStatus.Pending, FollowUpActionStatus.Cancelled) => true,
        (FollowUpActionStatus.InProgress, FollowUpActionStatus.Cancelled) => true,
        (FollowUpActionStatus.NeedsRevision, FollowUpActionStatus.Cancelled) => true,
        (FollowUpActionStatus.SubmittedForApproval, FollowUpActionStatus.Cancelled) => true,
        // OR-07.2.4 TASK 04: «بازگرداندن پس از تأیید نهایی» — فقط مدیر با ذکر دلیل (تاریخچهٔ اصلاحات ثبت می‌شود)
        (FollowUpActionStatus.Approved, FollowUpActionStatus.NeedsRevision) => true,
        _ => false,
    };

    /// <summary>آیا امکان ورود به وضعیت «در حال انجام» هست (توسط مسئول)؟</summary>
    public static bool CanStart(FollowUpActionStatus s) => s is FollowUpActionStatus.Pending or FollowUpActionStatus.NeedsRevision;

    /// <summary>آیا مسئول می‌تواند نتیجه را برای تأیید ارسال کند؟ (باید در وضعیت باز باشد)</summary>
    public static bool CanSubmit(FollowUpActionStatus s) => s is FollowUpActionStatus.Pending or FollowUpActionStatus.InProgress
        or FollowUpActionStatus.NeedsRevision;

    /// <summary>آیا مدیر می‌تواند بر روی این وضعیت تصمیم تأیید/بازگرداندن بگیرد؟</summary>
    public static bool CanReview(FollowUpActionStatus s) => s == FollowUpActionStatus.SubmittedForApproval;

    /// <summary>وضعیت نهایی تاریخچه‌دار (تأیید نهایی یا لغو)</summary>
    public static bool IsFinal(FollowUpActionStatus s) => s is FollowUpActionStatus.Approved or FollowUpActionStatus.Cancelled;
}
