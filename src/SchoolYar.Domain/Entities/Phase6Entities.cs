using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

/// <summary>
/// اطلاعات سلامت دانش‌آموز (Phase 6 §7) — دادهٔ حساس با سطح دسترسی مستقل.
/// فقط کاربران دارای مجوز StudentSensitiveView/مسئول سلامت مشاهده می‌کنند؛
/// در نمای عمومی پرونده، گزارش‌های عمومی و خروجی‌های عادی نمایش داده نمی‌شود.
/// </summary>
public class StudentHealthRecord : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    /// <summary>حساسیت‌های اعلام‌شده (مثلاً حساسیت غذایی/دارویی).</summary>
    public string? AllergiesOrSensitivities { get; set; }
    /// <summary>محدودیت فعالیت بدنی.</summary>
    public string? PhysicalActivityLimitations { get; set; }
    /// <summary>شرایط نیازمند توجه (بیماری خاص، نیازمند مراقبت و …).</summary>
    public string? ConditionsRequiringAttention { get; set; }
    /// <summary>دستورالعمل اضطراری تأییدشده توسط سرپرست یا مسئول مجاز.</summary>
    public string? EmergencyInstructions { get; set; }
    /// <summary>توضیحات مسئول سلامت.</summary>
    public string? HealthOfficerNotes { get; set; }
    /// <summary>آیا دستورالعمل اضطراری توسط مسئول مجاز تأیید شده؟</summary>
    public bool EmergencyInstructionsApproved { get; set; }
    public Guid? ApprovedByUserId { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime RecordedAt { get; set; } = DateTime.UtcNow;
    public Guid? RecordedByUserId { get; set; }
}

/// <summary>نوع رویداد انضباطی/تشویقی.</summary>
public enum DisciplineEventType
{
    /// <summary>تذکر</summary>
    Warning = 0,
    /// <summary>رویداد انضباطی</summary>
    Violation = 1,
    /// <summary>تشویق</summary>
    Reward = 2,
    /// <summary>رویداد مثبت</summary>
    PositiveEvent = 3,
}

/// <summary>
/// سابقه انضباطی/تشویقی دانش‌آموز (Phase 6 §7).
/// اطلاعات حساس (تذکر/رویداد منفی) در Activity عمومی نمایش داده نمی‌شود؛
/// نمایش به والدین فقط در صورت CanParentView.
/// </summary>
public class StudentDisciplineRecord : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid StudentId { get; set; }
    public Student Student { get; set; } = null!;

    public DisciplineEventType EventType { get; set; } = DisciplineEventType.Violation;
    /// <summary>تاریخ رویداد (روز تقویمی).</summary>
    public DateTime Date { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    /// <summary>اقدام انجام‌شده.</summary>
    public string? ActionTaken { get; set; }
    /// <summary>وضعیت پیگیری.</summary>
    public DisciplineFollowUpStatus FollowUpStatus { get; set; } = DisciplineFollowUpStatus.Open;
    /// <summary>آیا این رویداد برای والدین قابل مشاهده است؟</summary>
    public bool CanParentView { get; set; }
    public Guid? RecordedByUserId { get; set; }

    public static string ToFa(DisciplineEventType t) => t switch
    {
        DisciplineEventType.Warning => "تذکر",
        DisciplineEventType.Violation => "رویداد انضباطی",
        DisciplineEventType.Reward => "تشویق",
        DisciplineEventType.PositiveEvent => "رویداد مثبت",
        _ => t.ToString(),
    };

    /// <summary>کلاس badge نمایش نوع رویداد (Phase 6 §7).</summary>
    public static string BadgeClass(DisciplineEventType t) => t switch
    {
        DisciplineEventType.Warning => "status-pending",
        DisciplineEventType.Violation => "status-danger",
        DisciplineEventType.Reward => "status-active",
        DisciplineEventType.PositiveEvent => "status-active",
        _ => "status-info",
    };
}

/// <summary>وضعیت پیگیری سابقه انضباطی.</summary>
public enum DisciplineFollowUpStatus
{
    /// <summary>باز (در حال پیگیری)</summary>
    Open = 0,
    /// <summary>پیگیری شد</summary>
    FollowedUp = 1,
    /// <summary>بسته شد</summary>
    Closed = 2,
}

/// <summary>
/// قواعد نمایش و دسترسی سوابق انضباطی/تشویقی (Phase 6 §7):
/// - رویدادهای منفی (تذکر/رویداد انضباطی) در تایم‌لاین عمومی Activity نمایش داده نمی‌شوند؛
/// - به والدین فقط در صورت CanParentView نشان داده می‌شود.
/// </summary>
public static class DisciplineRules
{
    public static string ToFa(DisciplineFollowUpStatus s) => s switch
    {
        DisciplineFollowUpStatus.Open => "باز",
        DisciplineFollowUpStatus.FollowedUp => "پیگیری شد",
        DisciplineFollowUpStatus.Closed => "بسته شد",
        _ => s.ToString(),
    };

    public static string BadgeClass(DisciplineFollowUpStatus s) => s switch
    {
        DisciplineFollowUpStatus.Open => "status-pending",
        DisciplineFollowUpStatus.FollowedUp => "status-info",
        DisciplineFollowUpStatus.Closed => "status-active",
        _ => "status-pending",
    };

    /// <summary>آیا این رویداد برای والدین قابل مشاهده است؟ (فقط با صریحاً علامت‌گذاری شدن)</summary>
    public static bool IsParentVisible(StudentDisciplineRecord r)
        => r is { IsDeleted: false, CanParentView: true };
}