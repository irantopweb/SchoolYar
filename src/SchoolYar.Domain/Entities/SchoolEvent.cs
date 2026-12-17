using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

/// <summary>نوع رخداد اضطراری/عملیاتی (Phase 2 — بخش ۲).</summary>
public enum SchoolEventType
{
    /// <summary>غیبت یک یا چند معلم.</summary>
    TeacherAbsence = 0,
    /// <summary>تأخیر معلم (شروع دیرهنگام).</summary>
    TeacherLate = 1,
    /// <summary>خروج زودهنگام معلم.</summary>
    TeacherEarlyLeave = 2,
    /// <summary>تعطیلی کلاس.</summary>
    ClassCancellation = 3,
    /// <summary>خرابی تجهیزات.</summary>
    EquipmentFailure = 4,
    /// <summary>تعطیلی آزمایشگاه (یا فضای تخصصی).</summary>
    LabClosure = 5,
    /// <summary>تعطیلی بخشی از مدرسه.</summary>
    PartialSchoolClosure = 6,
    /// <summary>تعطیلی یک روز آموزشی.</summary>
    DayClosure = 7,
    /// <summary>برگزاری مراسم.</summary>
    Ceremony = 8,
    /// <summary>برگزاری امتحان.</summary>
    ExamEvent = 9,
    /// <summary>تغییر موقت ظرفیت منابع.</summary>
    TemporaryCapacityChange = 10,
}

/// <summary>وضعیت چرخهٔ عمر رخداد.</summary>
public enum SchoolEventStatus
{
    /// <summary>ثبت شده، هنوز اعمال نشده.</summary>
    Open = 0,
    /// <summary>تأیید اولیه/دیده شد.</summary>
    Acknowledged = 1,
    /// <summary>در حال بازبرنامه‌ریزی.</summary>
    InReschedule = 2,
    /// <summary>با بازبرنامه‌ریزی حل شد.</summary>
    Resolved = 3,
    /// <summary>لغو رخداد (بدون بازبرنامه‌ریزی).</summary>
    Cancelled = 4,
    /// <summary>پایان دورهٔ اعتبار رخداد.</summary>
    Expired = 5,
}

/// <summary>اولویت رخداد.</summary>
public enum SchoolEventPriority
{
    Low = 0,
    Normal = 1,
    High = 2,
    Critical = 3,
}

/// <summary>
/// رخداد مدرسه که بازبرنامه‌ریزی را برمی‌انگیزد (Phase 2 — بخش ۲).
/// دامنهٔ اثر در ScopeJson (شناسهٔ معلمان/کلاس‌ها/فضاها، روزهای تحت تأثیر،
/// بازهٔ زنگ‌ها و ظرفیت‌های جایگزین) نگهداری می‌شود.
/// </summary>
public class SchoolEvent : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid AcademicYearId { get; set; }
    public AcademicYear? AcademicYear { get; set; }

    public SchoolEventType Type { get; set; }
    /// <summary>زمان شروع رخداد.</summary>
    public DateTime StartAt { get; set; }
    /// <summary>زمان پایان (null = نامعلوم/بدون پایان مشخص).</summary>
    public DateTime? EndAt { get; set; }
    /// <summary>علت رخداد به فارسی.</summary>
    public string ReasonFa { get; set; } = string.Empty;
    /// <summary>دامنهٔ اثر (JSON: staffIds, classroomIds, spaceType, dayOfWeek, periodFrom/To, ...).</summary>
    public string ScopeJson { get; set; } = "{}";
    /// <summary>مسئول ثبت رخداد.</summary>
    public Guid? ReportedByUserId { get; set; }
    public SchoolEventStatus Status { get; set; } = SchoolEventStatus.Open;
    public SchoolEventPriority Priority { get; set; } = SchoolEventPriority.Normal;
    public DateTime? ResolvedAt { get; set; }
    /// <summary>شناسهٔ اجرای بازبرنامه‌ریزی مرتبط (در صورت وجود).</summary>
    public Guid? ResolvedByRunId { get; set; }
    public string? NotesFa { get; set; }
}