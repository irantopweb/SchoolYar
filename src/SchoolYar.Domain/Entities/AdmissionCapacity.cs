using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

/// <summary>وضعیت رزرو ظرفیت (Phase 7.1.3 §4).</summary>
public enum CapacityReservationStatus
{
    /// <summary>فعال — ظرفیت را اشغال می‌کند</summary>
    Active = 0,
    /// <summary>منقضی — ظرفیت را آزاد می‌کند</summary>
    Expired = 1,
    /// <summary>لغوشده — ظرفیت را آزاد می‌کند</summary>
    Cancelled = 2,
    /// <summary>تبدیل‌شده به ثبت‌نام قطعی</summary>
    Converted = 3,
}

/// <summary>
/// رزرو ظرفیت کلاس برای یک درخواست پذیرش (Phase 7.1.3 §4). اختیاری و قابل تنظیم؛
/// رزرو منقضی/لغوشده ظرفیت را اشغال نمی‌کند و تبدیل آن به ثبت‌نام قطعی ظرفیت را دوبار کاهش نمی‌دهد.
/// </summary>
public class CapacityReservation : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid AdmissionRequestId { get; set; }
    public AdmissionRequest AdmissionRequest { get; set; } = null!;
    public Guid ClassroomId { get; set; }
    public Classroom Classroom { get; set; } = null!;
    public DateTime ReservedAtUtc { get; set; }
    /// <summary>زمان انقضا (null = بدون انقضا تا لغو/تبدیل).</summary>
    public DateTime? ExpiresAtUtc { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public CapacityReservationStatus Status { get; set; } = CapacityReservationStatus.Active;
    public string? ReasonFa { get; set; }

    /// <summary>آیا رزرو عملاً ظرفیت را اشغال می‌کند؟ (فعال و منقضی‌نشده)</summary>
    public bool IsEffectivelyActive => Status == CapacityReservationStatus.Active
        && (ExpiresAtUtc is null || ExpiresAtUtc > DateTime.UtcNow);

    public static string ToFa(CapacityReservationStatus s) => s switch
    {
        CapacityReservationStatus.Active => "فعال",
        CapacityReservationStatus.Expired => "منقضی",
        CapacityReservationStatus.Cancelled => "لغوشده",
        CapacityReservationStatus.Converted => "تبدیل‌شده به ثبت‌نام",
        _ => s.ToString(),
    };
}

/// <summary>وضعیت ورود به لیست انتظار پذیرش (Phase 7.1.3 §5).</summary>
public enum WaitlistEntryStatus
{
    /// <summary>در انتظار</summary>
    Waiting = 0,
    /// <summary>برای بررسی ارتقا پیشنهاد شده</summary>
    Promoted = 1,
    /// <summary>ثبت‌نام نهایی شده</summary>
    Enrolled = 2,
    /// <summary>حذف/انصراف</summary>
    Removed = 3,
}

/// <summary>
/// ورود به لیست انتظار پذیرش (Phase 7.1.3 §5). آزاد شدن ظرفیت، متقاضیان واجد را برای
/// بررسی به مسئول پذیرش معرفی می‌کند؛ ثبت‌نام قطعی خودکار انجام نمی‌شود.
/// </summary>
public class AdmissionWaitlistEntry : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid AdmissionRequestId { get; set; }
    public AdmissionRequest AdmissionRequest { get; set; } = null!;
    public Guid AcademicYearId { get; set; }
    public int GradeLevel { get; set; }
    public DateTime EntryDateUtc { get; set; }
    /// <summary>اولویت (عدد کمتر = اولویت بالاتر).</summary>
    public int Priority { get; set; } = 0;
    public string? ReasonFa { get; set; }
    public WaitlistEntryStatus Status { get; set; } = WaitlistEntryStatus.Waiting;
    public Guid? DecidedByUserId { get; set; }
    public DateTime? DecidedAtUtc { get; set; }
    public string? DecisionNoteFa { get; set; }

    public static string ToFa(WaitlistEntryStatus s) => s switch
    {
        WaitlistEntryStatus.Waiting => "در انتظار",
        WaitlistEntryStatus.Promoted => "پیشنهاد ارتقا",
        WaitlistEntryStatus.Enrolled => "ثبت‌نام شده",
        WaitlistEntryStatus.Removed => "حذف شده",
        _ => s.ToString(),
    };
}

/// <summary>وضعیت ظرفیت کلاس برای نمایش (Phase 7.1.3 §2).</summary>
public static class ClassroomCapacityRules
{
    /// <summary>آستانه «نزدیک به تکمیل» بر اساس درصد اشغال.</summary>
    public const int NearFullThresholdPercent = 80;

    public static string StatusFa(ClassroomCapacityStatus s) => s switch
    {
        ClassroomCapacityStatus.NotDefined => "تعریف نشده",
        ClassroomCapacityStatus.Closed => "بسته برای پذیرش",
        ClassroomCapacityStatus.OverCapacity => "بیش از ظرفیت",
        ClassroomCapacityStatus.Full => "تکمیل ظرفیت",
        ClassroomCapacityStatus.NearFull => "نزدیک به تکمیل",
        ClassroomCapacityStatus.Available => "دارای ظرفیت",
        _ => s.ToString(),
    };

    public static string StatusBadge(ClassroomCapacityStatus s) => s switch
    {
        ClassroomCapacityStatus.Available => "status-active",
        ClassroomCapacityStatus.NearFull => "status-pending",
        ClassroomCapacityStatus.Full => "status-info",
        ClassroomCapacityStatus.OverCapacity => "status-danger",
        ClassroomCapacityStatus.Closed => "status-muted",
        _ => "status-muted",
    };
}

/// <summary>وضعیت ظرفیت کلاس.</summary>
public enum ClassroomCapacityStatus
{
    /// <summary>ظرفیت مصوب تعریف نشده (ظرفیت نامحدود فرض نمی‌شود)</summary>
    NotDefined = 0,
    /// <summary>کلاس برای پذیرش بسته است</summary>
    Closed = 1,
    /// <summary>اشغال بیش از ظرفیت مصوب</summary>
    OverCapacity = 2,
    /// <summary>ظرفیت تکمیل شده</summary>
    Full = 3,
    /// <summary>نزدیک به تکمیل</summary>
    NearFull = 4,
    /// <summary>دارای ظرفیت آزاد</summary>
    Available = 5,
}