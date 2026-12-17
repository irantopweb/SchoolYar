using SchoolYar.TimetableEngine;

namespace SchoolYar.TimetableEngine.Model;

/// <summary>
/// وضعیت حل — تمایز دقیق «ناممکن بودن» از «تمام‌شدن زمان» یا «لغو» (بند ۵ مأموریت).
/// <see cref="Infeasible"/> فقط وقتی گزارش می‌شود که solver اثبات قطعی ناممکن بودن داده باشد.
/// </summary>
public enum SolveStatus
{
    /// <summary>جواب بهینهٔ قطعی اثبات شد.</summary>
    Optimal,
    /// <summary>جواب قابل‌قبول (ممکن است بهینه نباشد)؛ زمان یا محدودیت جستجو تمام شد.</summary>
    Feasible,
    /// <summary>مسئله ناممکن است (اثبات قطعی توسط solver).</summary>
    Infeasible,
    /// <summary>وضعیت نامشخص (بدون جواب در زمان مجاز).</summary>
    Unknown,
    /// <summary>عملیات توسط کاربر لغو شد.</summary>
    Cancelled,
    /// <summary>مدل نامعتبر (ورودی خراب).</summary>
    ModelInvalid,
}

/// <summary>
/// مرحلهٔ شکست — برای تفکیک «ورودی نامعتبر»، «پیش‌بررسی (کسری ظرفیت قطعی)»،
/// «اثبات solver» و «پایان زمان جستجو». وضعیت واقعی solver در <see cref="SolveStatus"/>
/// و نتیجهٔ پیش‌بررسی جداگانه در این فیلد و PrecheckIssuesFa ثبت می‌شوند.
/// </summary>
public enum SolveFailureStage
{
    /// <summary>شکستی رخ نداده (جواب وجود دارد یا وضعیت نامشخص است).</summary>
    None,
    /// <summary>اعتبارسنجی ورودی/مدل پیش از ساخت (زنگ/روز/کلاس/درس نامعتبر).</summary>
    InputValidation,
    /// <summary>پیش‌بررسی کسری ظرفیت — solver اصلاً اجرا نشده است.</summary>
    Precheck,
    /// <summary>solver با اثبات قطعی مسئله را ناممکن اعلام کرد.</summary>
    Solver,
}

/// <summary>نوع فضای فیزیکی.</summary>
public enum RoomType
{
    General = 0,
    Lab = 1,
    Workshop = 2,
    Gym = 3,
}

/// <summary>ورودی کلاس (حداقل ساعات هفتگی هر درس).</summary>
public sealed record ClassroomInput
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    /// <summary>subjectId → تعداد زنگ الزامی در هفته.</summary>
    public required IReadOnlyDictionary<Guid, int> RequiredHours { get; init; }
    /// <summary>تعداد دانش‌آموزان مشغول کلاس — برای تحلیل دامنه اثر و KPI‌ها (Phase 2).</summary>
    public int StudentCount { get; init; }
}

/// <summary>ورودی درس.</summary>
public sealed record SubjectInput
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    /// <summary>درس نیازمند تمرکز (ریاضی/علوم) — ترجیح نرم: زنگ‌های ابتدایی روز.</summary>
    public bool MorningPreferred { get; init; }
    /// <summary>درس سنگین (ساعات بالا) — جلوگیری از تجمع در یک روز.</summary>
    public bool IsHeavy { get; init; }
    /// <summary>نوع فضای موردنیاز (null = کلاس معمولی).</summary>
    public RoomType? RequiredRoomType { get; init; }
}

/// <summary>ورودی معلم: صلاحیت، ظرفیت، محدودیت زمانی و ترجیحات.</summary>
public sealed record TeacherInput
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    /// <summary>دروس دارای صلاحیت تدریس.</summary>
    public required IReadOnlySet<Guid> QualifiedSubjectIds { get; init; }
    /// <summary>حداکثر زنگ تدریس در هفته (ظرفیت).</summary>
    public int MaxWeeklyPeriods { get; init; } = TimetableConstants.DefaultMaxTeachingWeeklyPeriods;
    /// <summary>زنگ‌های غیرقابل تدریس (روز، ordinal زنگ).</summary>
    public IReadOnlySet<(int Day, int Period)> UnavailableSlots { get; init; } = new HashSet<(int, int)>();
    /// <summary>subjectId → وزن ترجیح تدریس (نرم؛ ≥۰).</summary>
    public IReadOnlyDictionary<Guid, double> PreferenceWeights { get; init; } = new Dictionary<Guid, double>();
}

/// <summary>ورودی فضای فیزیکی (آزمایشگاه/کارگاه/سالن...).</summary>
public sealed record RoomInput
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required RoomType Type { get; init; }
    /// <summary>ظرفیت (تعداد دانش‌آموز) — برای کنترل تداخل فضاهای هم‌زمان.</summary>
    public int Capacity { get; init; } = 30;
}

/// <summary>زنگ قفل‌شده (تغییرناپذیر در تولید برنامه).</summary>
public sealed record LockedSlot
{
    public required Guid ClassroomId { get; init; }
    public required Guid SubjectId { get; init; }
    public required int DayOfWeek { get; init; }
    public required int PeriodIndex { get; init; }
    /// <summary>معلم اجباری (اختیاری).</summary>
    public Guid? TeacherId { get; init; }
}

/// <summary>زنگ برنامهٔ قبلی (برای حداقل‌سازی تغییرات و warm-start).</summary>
public sealed record PreviousSlot
{
    public required Guid ClassroomId { get; init; }
    public required Guid SubjectId { get; init; }
    public Guid? TeacherId { get; init; }
    public required int DayOfWeek { get; init; }
    public required int PeriodIndex { get; init; }
}

/// <summary>
/// اسلات مسدود (Phase 2 — بخش ۲): خانهٔ زمانی که در آن درس گذاشته نمی‌شود —
/// تعطیلی کلاس/بخشی از مدرسه/فضای تخصصی/روز. ClassroomId و SubjectId
/// null یعنی عموم (همهٔ کلاس‌ها/همهٔ دروس).
/// </summary>
public sealed record BlockedSlot
{
    public required int DayOfWeek { get; init; }
    public required int PeriodIndex { get; init; }
    /// <summary>کلاس هدف (null = همهٔ کلاس‌ها).</summary>
    public Guid? ClassroomId { get; init; }
    /// <summary>درس هدف (null = همهٔ دروس) — مثلاً تعطیلی آزمایشگاه: دروس نیازمند فضای Lab.</summary>
    public Guid? SubjectId { get; init; }
    /// <summary>علت فارسی (برای گزارش شفاف).</summary>
    public string ReasonFa { get; init; } = string.Empty;
}