using SchoolYar.Domain.Common;

namespace SchoolYar.Domain.Entities;

/// <summary>
/// چرخهٔ وضعیت یک برنامهٔ تولیدشدهٔ هوشمند (بند ۵ مأموریت موتور زمان‌بندی):
/// Draft → Queued → Solving → Generated | Failed | Cancelled → Approved → Published → Archived
/// </summary>
public enum TimetablePlanStatus
{
    /// <summary>پیش‌نویس ساخته شده اما هنوز در صف نیست.</summary>
    Draft = 0,
    /// <summary>در صف اجرای job پس‌زمینه.</summary>
    Queued = 1,
    /// <summary>job در حال حل است.</summary>
    Solving = 2,
    /// <summary>جواب معتبر تولید و اعتبارسنجی مستقل شده است.</summary>
    Generated = 3,
    /// <summary>تولید ناموفق (ناممکن، خطا، یا زمان تمام شد بدون جواب).</summary>
    Failed = 4,
    /// <summary>به درخواست کاربر لغو شد.</summary>
    Cancelled = 5,
    /// <summary>تأیید مدیر برای انتشار.</summary>
    Approved = 6,
    /// <summary>منتشر شد؛ زنگ‌های ScheduleSlots جایگزین شدند.</summary>
    Published = 7,
    /// <summary>با انتشار برنامهٔ جدیدتر بایگانی شد.</summary>
    Archived = 8,
}

/// <summary>
/// یک برنامهٔ هفتگی تولیدشده توسط موتور CP-SAT. هر «اجرای تولید» یک <see cref="GroupId"/>
/// مشترک دارد که حداکثر سه برنامهٔ پیشنهادی (پروفایل‌های A/B/C) را به هم پیوند می‌دهد.
/// </summary>
public class TimetablePlan : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid AcademicYearId { get; set; }
    public AcademicYear? AcademicYear { get; set; }

    /// <summary>شناسهٔ گروه تولید (اجرای مشترک سه پروفایل وزن).</summary>
    public Guid GroupId { get; set; } = Guid.NewGuid();

    /// <summary>عنوان نمایشی، مثلاً «برنامهٔ ۱۴۰۵-۱۴۰۶ — پروفایل A».</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>نام فارسی پروفایل وزنی مورد استفاده (A — کیفیت آموزشی و…).</summary>
    public string ProfileNameFa { get; set; } = string.Empty;

    public TimetablePlanStatus Status { get; set; } = TimetablePlanStatus.Draft;

    /// <summary>اسنپ‌شات وزن‌های نرم استفاده‌شده (JSON) — برای شفافیت و تکرارپذیری.</summary>
    public string? WeightsJson { get; set; }

    // ---------- متریک‌های حل (از TimetableSolution) ----------
    public double? ObjectiveValue { get; set; }
    public double? BestBound { get; set; }
    public double? SolveDurationSeconds { get; set; }
    /// <summary>زمان سپری‌شده تا اولین جواب معتبر (ثانیه) — متریک صادقانه.</summary>
    public double? FirstSolutionAtSeconds { get; set; }
    public int SolutionsFound { get; set; }

    /// <summary>تفکیک امتیاز به اجزای نرم (JSON از SoftMetric[]).</summary>
    public string? SoftBreakdownJson { get; set; }
    /// <summary>یادداشت‌های solver (JSON از string[]؛ شامل IIS در صورت ناممکن بودن).</summary>
    public string? SolverNotesJson { get; set; }
    /// <summary>نقض‌های اعتبارسنجی مستقل (JSON از Violation[]).</summary>
    public string? ValidationViolationsJson { get; set; }
    /// <summary>گزارش تحلیل امکان‌پذیری (JSON از FeasibilityIssue[]).</summary>
    public string? FeasibilityReportJson { get; set; }
    /// <summary>علت فارسی شکست/لغو (برای وضعیت Failed/Cancelled).</summary>
    public string? FailureReasonFa { get; set; }

    // ---------- انتشار ----------
    public int PublishedSlotCount { get; set; }
    public DateTime? PublishedAt { get; set; }

    public ICollection<TimetablePlanEntry> Entries { get; set; } = new List<TimetablePlanEntry>();
}

/// <summary>یک زنگ تخصیص‌یافته در یک <see cref="TimetablePlan"/> (خروجی موتور، پیش از انتشار).</summary>
public class TimetablePlanEntry : AuditableEntity, ISchoolScoped
{
    public Guid SchoolId { get; set; }
    public Guid PlanId { get; set; }
    public TimetablePlan? Plan { get; set; }
    public Guid ClassroomId { get; set; }
    public Classroom? Classroom { get; set; }
    public Guid SubjectId { get; set; }
    public Subject? Subject { get; set; }
    /// <summary>آموزش‌دهندهٔ تخصیص‌یافته (StaffMember). در خروجی موتور همیشه پر است.</summary>
    public Guid? TeacherStaffId { get; set; }
    public StaffMember? TeacherStaff { get; set; }
    /// <summary>روز هفته: 0=شنبه … 6=جمعه.</summary>
    public int DayOfWeek { get; set; }
    /// <summary>ordinal زنگ (1..MaxPeriods).</summary>
    public int PeriodIndex { get; set; }
}