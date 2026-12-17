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
}