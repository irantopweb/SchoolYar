using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

// ===================== OR-08.2: نظام مشاوره مدرسه =====================
// سه‌نوع دادهٔ متمایز (OR-08.2 TASK 05):
//   ۱) اطلاعات اداری پرونده/ارجاع (وضعیت، مسئول، تاریخ) → برای نقش‌های مجاز قابل مشاهده
//   ۲) یادداشت خصوصی/محرمانهٔ مشاور → فقط برای مشاور مسئول همان پرونده
//   ۳) توصیه‌های صریحاً منتشرشده برای فرد مشخص (والد/دانش‌آموز/معلم)
// هیچ تشخیص بیماری، امتیازدهی خطر یا تصمیم‌گیری خودکار دربارهٔ آیندهٔ تحصیلی انجام نمی‌شود.

/// <summary>OR-08.2 TASK 01: دسته‌بندی قابل‌تنظیم ارجاع مشاوره.</summary>
public enum CounselingCategory
{
    Academic = 0,           // مشاوره تحصیلی
    StudySkills = 1,        // مهارت‌های مطالعه و برنامه‌ریزی
    CareerGuidance = 2,     // هدایت تحصیلی و انتخاب رشته
    Behavioral = 3,         // مشکلات رفتاری و ارتباطی
    Adaptation = 4,         // سازگاری با محیط مدرسه
    Family = 5,             // مشاوره خانواده
    Psychosocial = 6,       // حمایت روانی و اجتماعی
    ExternalReferral = 7,   // ارجاع به متخصص خارج از مدرسه
    Other = 8,
}

/// <summary>OR-08.2 TASK 02: وضعیت گردش ارجاع مشاوره.</summary>
public enum CounselingReferralStatus
{
    New = 0,                // درخواست جدید
    UnderReview = 1,        // در بررسی (مدیر)
    Assigned = 2,           // تخصیص‌یافته به مشاور
    ReturnedForInfo = 3,    // برگشت‌خورده برای تکمیل اطلاعات (با دلیل)
    CaseOpened = 4,         // پرونده تشکیل شد
    Rejected = 5,           // ردشده (با دلیل)
    Cancelled = 6,          // لغوشده (با دلیل)
    AcceptedByCounselor = 7, // مشاور تخصیص را پذیرفته — آمادهٔ تشکیل پرونده
}

/// <summary>OR-08.2 TASK 03/07: وضعیت پروندهٔ مشاوره.</summary>
public enum CounselingCaseStatus
{
    Active = 0,             // فعال
    Closed = 1,             // خاتمه‌یافته
}

/// <summary>OR-08.2: اولویت ارجاع — تعیین‌شده توسط فرد مجاز (نه امتیازدهی خودکار).</summary>
public enum CounselingPriority
{
    Low = 0,
    Normal = 1,
    High = 2,
    Urgent = 3,
}

/// <summary>OR-08.2 TASK 02: منبع ثبت ارجاع.</summary>
public enum CounselingRequesterRole
{
    Student = 0,
    Parent = 1,
    Teacher = 2,
    SchoolAdmin = 3,
    Counselor = 4,
}

/// <summary>OR-08.2 TASK 05: مخاطب توصیهٔ منتشرشده.</summary>
public enum CounselingAudience
{
    Parent = 0,
    Student = 1,
    Teacher = 2,
}

/// <summary>
/// OR-08.2 TASK 02: ارجاع/درخواست مشاوره — ثبت توسط دانش‌آموز، والد، معلم، مدیر یا مشاور.
/// گردش: New → UnderReview → Assigned → (ReturnedForInfo | CaseOpened | Rejected | Cancelled).
/// </summary>
public class CounselingReferral : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid AcademicYearId { get; set; }
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }

    /// <summary>شمارهٔ یکتای ارجاع.</summary>
    public string ReferenceNumber { get; set; } = string.Empty;

    public string TitleFa { get; set; } = string.Empty;
    public CounselingCategory Category { get; set; } = CounselingCategory.Academic;
    public string? DescriptionFa { get; set; }
    public CounselingPriority Priority { get; set; } = CounselingPriority.Normal;

    public CounselingReferralStatus Status { get; set; } = CounselingReferralStatus.New;

    public CounselingRequesterRole RequestedByRole { get; set; } = CounselingRequesterRole.Teacher;
    public Guid? RequestedByUserId { get; set; }
    public DateTime RequestedAtUtc { get; set; } = DateTime.UtcNow;

    /// <summary>مشاور تخصیص‌یافته (StaffMember با سمت مشاور).</summary>
    public Guid? AssignedCounselorStaffId { get; set; }
    public StaffMember? AssignedCounselorStaff { get; set; }
    public Guid? AssignedByUserId { get; set; }
    public DateTime? AssignedAtUtc { get; set; }

    /// <summary>دلیل بازگشت برای تکمیل اطلاعات یا رد/لغو درخواست.</summary>
    public string? ReturnReasonFa { get; set; }
    public string? ReviewNoteFa { get; set; }

    public static string ToFa(CounselingReferralStatus s) => s switch
    {
        CounselingReferralStatus.New => "درخواست جدید",
        CounselingReferralStatus.UnderReview => "در بررسی",
        CounselingReferralStatus.Assigned => "تخصیص‌یافته به مشاور",
        CounselingReferralStatus.ReturnedForInfo => "برگشتی برای تکمیل اطلاعات",
        CounselingReferralStatus.CaseOpened => "پرونده تشکیل شد",
        CounselingReferralStatus.Rejected => "ردشده",
        CounselingReferralStatus.Cancelled => "لغوشده",
        CounselingReferralStatus.AcceptedByCounselor => "پذیرفته‌شده توسط مشاور",
        _ => s.ToString(),
    };

    public static string BadgeClass(CounselingReferralStatus s) => s switch
    {
        CounselingReferralStatus.Assigned => "status-active",
        CounselingReferralStatus.AcceptedByCounselor => "status-active",
        CounselingReferralStatus.CaseOpened => "status-info",
        CounselingReferralStatus.Rejected or CounselingReferralStatus.Cancelled => "status-danger",
        CounselingReferralStatus.ReturnedForInfo => "status-warning",
        _ => "status-pending",
    };

    public static string CategoryFa(CounselingCategory c) => c switch
    {
        CounselingCategory.Academic => "مشاوره تحصیلی",
        CounselingCategory.StudySkills => "مهارت‌های مطالعه و برنامه‌ریزی",
        CounselingCategory.CareerGuidance => "هدایت تحصیلی و انتخاب رشته",
        CounselingCategory.Behavioral => "مشکلات رفتاری و ارتباطی",
        CounselingCategory.Adaptation => "سازگاری با محیط مدرسه",
        CounselingCategory.Family => "مشاوره خانواده",
        CounselingCategory.Psychosocial => "حمایت روانی و اجتماعی",
        CounselingCategory.ExternalReferral => "ارجاع به متخصص خارج از مدرسه",
        _ => "سایر",
    };

    public static string PriorityFa(CounselingPriority p) => p switch
    {
        CounselingPriority.Low => "پایین",
        CounselingPriority.Normal => "عادی",
        CounselingPriority.High => "بالا",
        CounselingPriority.Urgent => "فوری",
        _ => p.ToString(),
    };

    public static string RequesterRoleFa(CounselingRequesterRole r) => r switch
    {
        CounselingRequesterRole.Student => "دانش‌آموز",
        CounselingRequesterRole.Parent => "والد",
        CounselingRequesterRole.Teacher => "معلم",
        CounselingRequesterRole.SchoolAdmin => "مدیر",
        CounselingRequesterRole.Counselor => "مشاور",
        _ => r.ToString(),
    };
}

/// <summary>
/// OR-08.2 TASK 03: پروندهٔ مشاوره — از ارجاع تأییدشده تشکیل می‌شود، تخصیص‌یافته به یک مشاور،
/// با اهداف حمایتی، خلاصه قابل‌اشتراک، خاتمه با دلیل و امکان بازگشایی.
/// </summary>
public class CounselingCase : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid AcademicYearId { get; set; }
    public Guid StudentId { get; set; }
    public Student? Student { get; set; }

    /// <summary>شمارهٔ یکتای پرونده.</summary>
    public string CaseNumber { get; set; } = string.Empty;

    /// <summary>ارجاع منبع (پروندهٔ تکراری برای یک ارجاع مجاز نیست).</summary>
    public Guid ReferralId { get; set; }
    public CounselingReferral? Referral { get; set; }

    /// <summary>مشاور مسئول پرونده.</summary>
    public Guid CounselorStaffId { get; set; }
    public StaffMember? CounselorStaff { get; set; }

    public string TitleFa { get; set; } = string.Empty;
    public CounselingCategory Category { get; set; } = CounselingCategory.Academic;

    public CounselingCaseStatus Status { get; set; } = CounselingCaseStatus.Active;

    /// <summary>اهداف حمایتی ثبت‌شده توسط مشاور (متن چندخطی).</summary>
    public string? SupportGoalsFa { get; set; }

    /// <summary>خلاصهٔ قابل‌اشتراک کلی پرونده با خانواده (نه یادداشت محرمانه).</summary>
    public string? SharedSummaryFa { get; set; }

    public DateTime OpenedAtUtc { get; set; } = DateTime.UtcNow;
    public Guid? OpenedByUserId { get; set; }

    // خاتمه و بازگشایی
    public DateTime? ClosedAtUtc { get; set; }
    public Guid? ClosedByUserId { get; set; }
    public string? ClosureReasonFa { get; set; }
    public string? FinalOutcomeFa { get; set; }
    public DateTime? ReopenedAtUtc { get; set; }
    public Guid? ReopenedByUserId { get; set; }
    public string? ReopenReasonFa { get; set; }

    public static string StatusFa(CounselingCaseStatus s) => s switch
    {
        CounselingCaseStatus.Active => "فعال",
        CounselingCaseStatus.Closed => "خاتمه‌یافته",
        _ => s.ToString(),
    };

    public static string BadgeClass(CounselingCaseStatus s) => s switch
    {
        CounselingCaseStatus.Active => "status-active",
        _ => "status-muted",
    };
}

/// <summary>
/// OR-08.2 TASK 05: توصیهٔ صریحاً منتشرشده برای یک مخاطب مشخص (والد/دانش‌آموز/معلم).
/// فقط متنی که مشاور صریحاً «منتشر» کرده به مخاطب تعیین‌شده نمایش داده می‌شود — جدا از یادداشت محرمانه.
/// </summary>
public class CounselingRecommendation : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid CaseId { get; set; }
    public CounselingCase? Case { get; set; }

    public string TextFa { get; set; } = string.Empty;
    public CounselingAudience Audience { get; set; } = CounselingAudience.Parent;

    /// <summary>والد هدف (مخاطب Parent) — اگر null باشد همهٔ سرپرستان دانش‌آموز.</summary>
    public Guid? TargetGuardianId { get; set; }
    /// <summary>معلم هدف (مخاطب Teacher) — اگر null باشد معلم جلسه می‌بیند.</summary>
    public Guid? TargetStaffId { get; set; }

    public Guid PublishedByStaffId { get; set; }
    public StaffMember? PublishedByStaff { get; set; }
    public DateTime PublishedAtUtc { get; set; } = DateTime.UtcNow;
    public bool IsRevoked { get; set; }

    public static string AudienceFa(CounselingAudience a) => a switch
    {
        CounselingAudience.Parent => "والد",
        CounselingAudience.Student => "دانش‌آموز",
        CounselingAudience.Teacher => "معلم",
        _ => a.ToString(),
    };
}

/// <summary>OR-08.2 TASK 04: وضعیت جلسهٔ مشاوره.</summary>
public enum CounselingSessionStatus
{
    Scheduled = 0,
    Held = 1,
    Cancelled = 2,
}

public enum CounselingSessionMode
{
    InPerson = 0,
    Online = 1,
}

public enum CounselingSessionKind
{
    Individual = 0,
    Family = 1,
}

/// <summary>
/// OR-08.2 TASK 04: جلسهٔ مشاوره — زمان‌بندی، حضور، زمان واقعی، خلاصه،
/// یادداشت خصوصی محرمانهٔ مشاور و توصیهٔ قابل‌اشتراک (تفکیک‌شده در فیلدهای مستقل).
/// </summary>
public class CounselingSession : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid CaseId { get; set; }
    public CounselingCase? Case { get; set; }

    public Guid CounselorStaffId { get; set; }
    public StaffMember? CounselorStaff { get; set; }

    public DateTime? ScheduledStartUtc { get; set; }
    public DateTime? ScheduledEndUtc { get; set; }

    public CounselingSessionMode Mode { get; set; } = CounselingSessionMode.InPerson;
    public CounselingSessionKind Kind { get; set; } = CounselingSessionKind.Individual;
    public CounselingSessionStatus Status { get; set; } = CounselingSessionStatus.Scheduled;

    public DateTime? ActualStartUtc { get; set; }
    public DateTime? ActualEndUtc { get; set; }
    public bool CounselorAttended { get; set; }
    public bool ParentAttended { get; set; }
    public bool StudentAttended { get; set; }

    /// <summary>خلاصهٔ قابل‌اشتراک جلسه (نتیجه).</summary>
    public string? SessionSummaryFa { get; set; }
    /// <summary>یادداشت خصوصی/محرمانهٔ مشاور — فقط مشاور مسئول پرونده.</summary>
    public string? PrivateNoteFa { get; set; }
    /// <summary>توصیهٔ قابل‌اشتراک این جلسه.</summary>
    public string? PublicRecommendationFa { get; set; }
    public string? CancelReasonFa { get; set; }

    public DateTime? NextSessionAtUtc { get; set; }
    public string? NextSessionNoteFa { get; set; }

    public static string StatusFa(CounselingSessionStatus s) => s switch
    {
        CounselingSessionStatus.Scheduled => "زمان‌بندی‌شده",
        CounselingSessionStatus.Held => "برگزارشده",
        CounselingSessionStatus.Cancelled => "لغوشده",
        _ => s.ToString(),
    };

    public static string BadgeClass(CounselingSessionStatus s) => s switch
    {
        CounselingSessionStatus.Held => "status-active",
        CounselingSessionStatus.Cancelled => "status-danger",
        _ => "status-info",
    };

    public static string ModeFa(CounselingSessionMode m) => m switch
    {
        CounselingSessionMode.Online => "آنلاین",
        _ => "حضوری",
    };

    public static string KindFa(CounselingSessionKind k) => k switch
    {
        CounselingSessionKind.Family => "خانوادگی",
        _ => "فردی",
    };
}

/// <summary>OR-08.2 TASK 06: وضعیت اقدام پیگیری پروندهٔ مشاوره (جدا از FollowUps عمومی جلسات اولیا).</summary>
public enum CounselingActionStatus
{
    Open = 0,
    InProgress = 1,
    Done = 2,
    Cancelled = 3,
}

/// <summary>OR-08.2 TASK 06: مسئول اقدام پیگیری مشاوره.</summary>
public enum CounselingActionOwnerKind
{
    Counselor = 0,
    Parent = 1,
    Student = 2,
    Teacher = 3,
}

/// <summary>
/// OR-08.2 TASK 06: اقدام پیگیری اختصاصی پروندهٔ مشاوره — از زیرساخت FollowUps عمومی استفاده نمی‌شود
/// (محرمانگی پرونده حفظ شود). مسئول، مهلت، وضعیت، پیشرفت و نتیجه را ثبت می‌کند.
/// </summary>
public class CounselingAction : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid CaseId { get; set; }
    public CounselingCase? Case { get; set; }

    public string TitleFa { get; set; } = string.Empty;
    public string? DescriptionFa { get; set; }
    public CounselingActionOwnerKind OwnerKind { get; set; } = CounselingActionOwnerKind.Counselor;
    public Guid? OwnerStaffId { get; set; }
    public Guid? OwnerGuardianId { get; set; }
    public Guid? OwnerStudentId { get; set; }
    public DateTime? DueAtUtc { get; set; }
    public CounselingActionStatus Status { get; set; } = CounselingActionStatus.Open;
    public string? ProgressNoteFa { get; set; }
    public string? ResultFa { get; set; }
    public DateTime? DoneAtUtc { get; set; }
    public Guid? CreatedByStaffId { get; set; }

    public static string StatusFa(CounselingActionStatus s) => s switch
    {
        CounselingActionStatus.Open => "باز",
        CounselingActionStatus.InProgress => "در حال انجام",
        CounselingActionStatus.Done => "انجام‌شده",
        CounselingActionStatus.Cancelled => "لغوشده",
        _ => s.ToString(),
    };

    public static string BadgeClass(CounselingActionStatus s) => s switch
    {
        CounselingActionStatus.Done => "status-active",
        CounselingActionStatus.InProgress => "status-info",
        CounselingActionStatus.Cancelled => "status-muted",
        _ => "status-pending",
    };

    public static string OwnerKindFa(CounselingActionOwnerKind k) => k switch
    {
        CounselingActionOwnerKind.Counselor => "مشاور",
        CounselingActionOwnerKind.Parent => "والد",
        CounselingActionOwnerKind.Student => "دانش‌آموز",
        CounselingActionOwnerKind.Teacher => "معلم",
        _ => k.ToString(),
    };

    public bool IsOpen => Status is CounselingActionStatus.Open or CounselingActionStatus.InProgress;
}
