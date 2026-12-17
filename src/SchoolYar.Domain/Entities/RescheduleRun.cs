using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

/// <summary>وضعیت چرخهٔ عمر اجرای بازبرنامه‌ریزی اضطراری (Phase 2 — بخش ۲ و ۸).</summary>
public enum RescheduleRunStatus
{
    /// <summary>در صف اجرای job پس‌زمینه.</summary>
    Queued = 0,
    /// <summary>در حال حل سناریوها.</summary>
    Solving = 1,
    /// <summary>سناریوها تولید و آمادهٔ بررسی/تأیید.</summary>
    Completed = 2,
    /// <summary>تولید ناموفق.</summary>
    Failed = 3,
    /// <summary>لغو شد.</summary>
    Cancelled = 4,
    /// <summary>برنامهٔ اضطراری منتشر و در اعتبار است.</summary>
    Published = 5,
    /// <summary>به برنامهٔ پایه بازگشت (دستی یا پس از پایان اعتبار).</summary>
    RolledBack = 6,
    /// <summary>پایان اعتبار — بازگشت خودکار به برنامهٔ پایه انجام شد.</summary>
    Expired = 7,
}

/// <summary>نوع تغییر یک زنگ نسبت به برنامهٔ پایه (برای رنگ‌بندی مرکز فرماندهی — بخش ۶).</summary>
public enum RescheduleChangeType
{
    /// <summary>زنگ معتبر و بدون تغییر (سبز).</summary>
    Unchanged = 0,
    /// <summary>زنگ جابه‌جا شده (آبی).</summary>
    Moved = 1,
    /// <summary>معلم جایگزین دارد (نارنجی).</summary>
    TeacherReplaced = 2,
    /// <summary>زنگ حذف شده (قرمز — بدون پوشش).</summary>
    Removed = 3,
    /// <summary>زنگ جدید (خارج از برنامهٔ پایه).</summary>
    Added = 4,
}

/// <summary>
/// اجرای بازبرنامه‌ریزی اضطراری: از رخدادهای محرک تا سناریوهای جایگزین،
/// تأیید مدیر، انتشار موقت با تاریخ اعتبار، و بازگشت خودکار به برنامهٔ پایه
/// (Phase 2 — بخش‌های ۲، ۵ و ۸). برنامهٔ پایه هرگز بازنویسی نمی‌شود.
/// </summary>
public class RescheduleRun : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid AcademicYearId { get; set; }
    public AcademicYear? AcademicYear { get; set; }

    /// <summary>برنامهٔ پایه (منتشرشده) که بازبرنامه‌ریزی روی آن انجام می‌شود.</summary>
    public Guid BasePlanId { get; set; }
    public TimetablePlan? BasePlan { get; set; }

    /// <summary>رخداد‌های محرک (JSON از شناسه‌ها).</summary>
    public string TriggerEventIdsJson { get; set; } = "[]";
    /// <summary>تحلیل دامنهٔ اثر (JSON: کلاس‌ها/معلمان/دانش‌آموزان/زنگ‌های مختل/منابع/گزینه‌های جایگزینی).</summary>
    public string ImpactSummaryJson { get; set; } = "{}";
    public RescheduleRunStatus Status { get; set; } = RescheduleRunStatus.Queued;

    /// <summary>نتیجهٔ سه سناریو (JSON: نام، KPIهای مشترک، زنگ‌ها، زنگ‌های بدون پوشش، زمان محاسبه).</summary>
    public string? ScenariosJson { get; set; }
    /// <summary>سناریوی انتخاب‌شده توسط مدیر (نام فارسی).</summary>
    public string? SelectedScenarioFa { get; set; }

    public Guid? ApprovedByUserId { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime? PublishedAt { get; set; }
    /// <summary>شروع اعتبار برنامهٔ اضطراری.</summary>
    public DateTime? ValidFrom { get; set; }
    /// <summary>پایان اعتبار — پس از آن بازگشت خودکار به برنامهٔ پایه (بخش ۸).</summary>
    public DateTime? ValidUntil { get; set; }

    public string? FailureReasonFa { get; set; }
    public ICollection<RescheduleRunEntry> Entries { get; set; } = new List<RescheduleRunEntry>();
}

/// <summary>یک زنگ در یکی از سناریوهای بازبرنامه‌ریزی (با نوع تغییر نسبت به برنامهٔ پایه).</summary>
public class RescheduleRunEntry : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid RunId { get; set; }
    public RescheduleRun? Run { get; set; }
    /// <summary>نام فارسی سناریو (A/B/C) — هر سناریو زنگ‌های خودش را دارد.</summary>
    public string ScenarioFa { get; set; } = string.Empty;
    public Guid ClassroomId { get; set; }
    public Classroom? Classroom { get; set; }
    public Guid SubjectId { get; set; }
    public Subject? Subject { get; set; }
    public Guid? TeacherStaffId { get; set; }
    public StaffMember? TeacherStaff { get; set; }
    public int DayOfWeek { get; set; }
    public int PeriodIndex { get; set; }
    public RescheduleChangeType ChangeType { get; set; } = RescheduleChangeType.Unchanged;
    /// <summary>زنگ بدون پوشش (در سناریوهای اضطراری صریحاً گزارش می‌شود).</summary>
    public bool IsUncovered { get; set; }
}