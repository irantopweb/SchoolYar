namespace SchoolYar.TimetableEngine.Model;

/// <summary>یک زنگ تخصیص‌یافته در برنامهٔ تولیدشده.</summary>
public sealed class SlotAssignment
{
    public required Guid ClassroomId { get; init; }
    public required string ClassroomName { get; init; }
    public required Guid SubjectId { get; init; }
    public required string SubjectName { get; init; }
    public required Guid TeacherId { get; init; }
    public required string TeacherName { get; init; }
    /// <summary>روز هفته: 0=شنبه … 5=پنجشنبه.</summary>
    public required int DayOfWeek { get; init; }
    /// <summary>ordinal زنگ (1..PeriodsPerDay).</summary>
    public required int PeriodIndex { get; init; }
    /// <summary>فضای فیزیکی تخصیص‌یافته (در v1 پر نمی‌شود).</summary>
    public Guid? RoomId { get; init; }
}

/// <summary>یک جزء از شکست محدودیت‌های نرم (برای نمایش شفاف امتیاز).</summary>
public sealed class SoftMetric
{
    public required string NameFa { get; init; }
    /// <summary>مقدار نقض (قبل از اعمال وزن).</summary>
    public required double Violation { get; init; }
    /// <summary>وزن اعمال‌شده.</summary>
    public required double Weight { get; init; }
    /// <summary>سهم از امتیاز کل (نقض × وزن).</summary>
    public double Contribution => Violation * Weight;
}

/// <summary>یک زوج (کلاس، درس) با زنگ‌های بدون پوشش در حالت بازبرنامه‌ریزی اضطراری (Phase 2 — بخش ۵).</summary>
public sealed class UncoveredPair
{
    public required Guid ClassroomId { get; init; }
    public required string ClassroomName { get; init; }
    public required Guid SubjectId { get; init; }
    public required string SubjectName { get; init; }
    /// <summary>تعداد زنگ‌های بدون پوشش (هرگز پنهان نمی‌شود؛ صریحاً گزارش می‌گردد).</summary>
    public required int UncoveredCount { get; init; }
    /// <summary>معلم مسئول زوج (z) — حتی اگر زنگی پوشش نیافته باشد (برای شفافیت کامل امتیاز).</summary>
    public Guid TeacherId { get; init; }
    public string TeacherName { get; init; } = string.Empty;
}

/// <summary>جواب موتور: وضعیت، زنگ‌ها، امتیاز و متریک‌های کیفیت.</summary>
public sealed class TimetableSolution
{
    public required SolveStatus Status { get; init; }
    /// <summary>زنگ‌های برنامه (خالی در صورت Infeasible/Cancelled بدون جواب).</summary>
    public IReadOnlyList<SlotAssignment> Slots { get; init; } = [];
    /// <summary>امتیاز کل (جمع سهم نرم‌ها؛ کمتر = بهتر).</summary>
    public double ObjectiveValue { get; init; }
    /// <summary>کران پایین بهینه (اگر solver در دسترس باشد) — برای محاسبهٔ Gap.</summary>
    public double? BestBound { get; init; }
    /// <summary>درصد فاصله تا کران (null اگر کران یا جواب نامعین).</summary>
    public double? GapPercent =>
        BestBound is double bb && bb > 0.0 && ObjectiveValue > 0.0
            ? (ObjectiveValue - bb) / ObjectiveValue * 100.0
            : null;
    public TimeSpan SolveDuration { get; init; }
    /// <summary>زمان سپری‌شده تا اولین جواب معتبر (ثانیه) — متریک صادقانهٔ «تولید برنامه».</summary>
    public double? FirstSolutionAtSeconds { get; init; }
    /// <summary>تعداد جواب‌های مشاهده‌شده در حین جستجو (callback).</summary>
    public int SolutionsFound { get; init; }
    /// <summary>تفکیک امتیاز به اجزای نرم.</summary>
    public IReadOnlyList<SoftMetric> SoftBreakdown { get; init; } = [];
    /// <summary>یادداشت‌های solver (شامل IIS در صورت ناممکن بودن).</summary>
    public IReadOnlyList<string> SolverNotes { get; set; } = [];
    /// <summary>آیا جواب معتبر است (خالی نبودن زنگ‌ها در وضعیت موفق).</summary>
    public bool HasSolution => Slots.Count > 0;
    /// <summary>
    /// زنگ‌های بدون پوشش (فقط در حالت AllowUncoveredSlots). اگر فهرست خالی نباشد،
    /// برنامه «کامل» محسوب نمی‌شود و نباید بدون اذعان صریح کاربر منتشر گردد.
    /// </summary>
    public IReadOnlyList<UncoveredPair> UncoveredPairs { get; init; } = [];
    /// <summary>آیا پوشش کامل برقرار است (هیچ زنگ بدون پوششی نمانده).</summary>
    public bool FullyCovered => UncoveredPairs.Count == 0;
    /// <summary>مرحلهٔ شکست (ورودی/پیش‌بررسی/solver) — جدا از وضعیت واقعی solver.</summary>
    public SolveFailureStage FailureStage { get; init; } = SolveFailureStage.None;
    /// <summary>مسائل قطعی پیش‌بررسی (کسری ظرفیت و …) — جدا از وضعیت solver ثبت می‌شوند.</summary>
    public IReadOnlyList<string> PrecheckIssuesFa { get; init; } = [];
    /// <summary>تعداد متغیرهای تصمیم مدل (۰ اگر solver اجرا نشده باشد).</summary>
    public int NumVariables { get; init; }
    /// <summary>تعداد محدودیت‌های مدل (۰ اگر solver اجرا نشده باشد).</summary>
    public int NumConstraints { get; init; }
}