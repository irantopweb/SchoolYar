using SchoolYar.Domain.Entities;

namespace SchoolYar.Tests;

/// <summary>تست‌های متمرکز OR-06 TASK 03 — ساعت‌بندی روز آموزشی (قواعد خالص، بدون EF).</summary>
public class BellScheduleRulesTests
{
    private static BellScheduleRules.Row R(int order, int? period, BellPeriodKind kind, int sh, int sm, int eh, int em, string title)
        => new(order, period, kind, new TimeSpan(sh, sm, 0), new TimeSpan(eh, em, 0), title);

    private static List<BellScheduleRules.Row> ValidDay() =>
    [
        R(1, 1, BellPeriodKind.Lesson, 7, 30, 8, 15, "زنگ اول"),
        R(2, 2, BellPeriodKind.Lesson, 8, 15, 9, 0, "زنگ دوم"),
        R(3, null, BellPeriodKind.Break, 9, 0, 9, 20, "تفریح"),
        R(4, 3, BellPeriodKind.Lesson, 9, 20, 10, 5, "زنگ سوم"),
    ];

    [Fact]
    public void Validate_ValidSet_HasNoErrors()
        => Assert.Empty(BellScheduleRules.Validate(ValidDay()));

    [Fact]
    public void Validate_EmptySet_ReportsError()
        => Assert.NotEmpty(BellScheduleRules.Validate([]));

    [Fact]
    public void Validate_OverlapBetweenRows_ReportsOverlap()
    {
        var rows = new List<BellScheduleRules.Row>
        {
            R(1, 1, BellPeriodKind.Lesson, 7, 30, 8, 30, "زنگ اول"),
            R(2, 2, BellPeriodKind.Lesson, 8, 15, 9, 0, "زنگ دوم"),
        };
        var errors = BellScheduleRules.Validate(rows);
        Assert.Contains(errors, e => e.Contains("هم‌پوشانی"));
    }

    [Fact]
    public void Validate_AdjacentRows_TouchingBoundary_AreAllowed()
    {
        var rows = new List<BellScheduleRules.Row>
        {
            R(1, 1, BellPeriodKind.Lesson, 7, 30, 8, 15, "زنگ اول"),
            R(2, 2, BellPeriodKind.Lesson, 8, 15, 9, 0, "زنگ دوم"),
        };
        Assert.Empty(BellScheduleRules.Validate(rows));
    }

    [Fact]
    public void Validate_EndBeforeStart_ReportsError()
    {
        var rows = new List<BellScheduleRules.Row> { R(1, 1, BellPeriodKind.Lesson, 9, 0, 8, 0, "زنگ اول") };
        Assert.Contains(BellScheduleRules.Validate(rows), e => e.Contains("بعد از ساعت شروع"));
    }

    [Theory]
    [InlineData(3)]   // کمتر از حداقل (۵ دقیقه)
    [InlineData(300)] // بیش از حداکثر (۲۴۰ دقیقه)
    public void Validate_DurationOutOfRange_ReportsError(int minutes)
    {
        var start = new TimeSpan(7, 30, 0);
        var rows = new List<BellScheduleRules.Row>
        {
            new(1, 1, BellPeriodKind.Lesson, start, start.Add(TimeSpan.FromMinutes(minutes)), "زنگ اول"),
        };
        Assert.NotEmpty(BellScheduleRules.Validate(rows));
    }

    [Fact]
    public void Validate_PeriodIndicesNotSequential_ReportsError()
    {
        var rows = new List<BellScheduleRules.Row>
        {
            R(1, 1, BellPeriodKind.Lesson, 7, 30, 8, 15, "زنگ اول"),
            R(2, 3, BellPeriodKind.Lesson, 8, 15, 9, 0, "زنگ دوم"),
        };
        Assert.Contains(BellScheduleRules.Validate(rows), e => e.Contains("به ترتیب"));
    }

    [Fact]
    public void Validate_NoLessonRow_ReportsError()
    {
        var rows = new List<BellScheduleRules.Row> { R(1, null, BellPeriodKind.Break, 9, 0, 9, 20, "تفریح") };
        Assert.Contains(BellScheduleRules.Validate(rows), e => e.Contains("زنگ درسی"));
    }

    [Fact]
    public void Validate_BreakWithPeriodIndex_ReportsError()
    {
        var rows = new List<BellScheduleRules.Row>
        {
            R(1, 1, BellPeriodKind.Lesson, 7, 30, 8, 15, "زنگ اول"),
            R(2, 2, BellPeriodKind.Break, 8, 15, 8, 35, "تفریح"),
        };
        Assert.Contains(BellScheduleRules.Validate(rows), e => e.Contains("استراحت"));
    }

    [Fact]
    public void Validate_EmptyTitle_ReportsError()
    {
        var rows = new List<BellScheduleRules.Row> { R(1, 1, BellPeriodKind.Lesson, 7, 30, 8, 15, "  ") };
        Assert.Contains(BellScheduleRules.Validate(rows), e => e.Contains("عنوان"));
    }

    // ===================== انتخاب الگوی مؤثر (اولویت دامنه) =====================

    private static SchoolBellPeriod P(Guid? year, int? day, int order, int? period, BellPeriodKind kind, TimeSpan start, TimeSpan end, bool active = true)
        => new()
        {
            SchoolId = Guid.NewGuid(),
            AcademicYearId = year,
            DayOfWeek = day,
            OrderIndex = order,
            PeriodIndex = period,
            Kind = kind,
            Title = $"ردیف {order}",
            StartTime = start,
            EndTime = end,
            IsActive = active,
        };

    [Fact]
    public void ResolveDay_PrefersYearAndDay_OverDefaults()
    {
        var y = Guid.NewGuid();
        var all = new List<SchoolBellPeriod>
        {
            P(null, null, 1, 1, BellPeriodKind.Lesson, new TimeSpan(7, 0, 0), new TimeSpan(7, 45, 0)),
            P(y, 0, 1, 1, BellPeriodKind.Lesson, new TimeSpan(8, 0, 0), new TimeSpan(8, 45, 0)),
        };
        var rows = BellScheduleResolver.ResolveDay(all, y, 0);
        Assert.Single(rows);
        Assert.Equal(new TimeSpan(8, 0, 0), rows[0].StartTime);
    }

    [Fact]
    public void ResolveDay_FallsBackToSchoolDefault_WhenYearHasNoPattern()
    {
        var all = new List<SchoolBellPeriod>
        {
            P(null, null, 1, 1, BellPeriodKind.Lesson, new TimeSpan(7, 0, 0), new TimeSpan(7, 45, 0)),
        };
        var rows = BellScheduleResolver.ResolveDay(all, Guid.NewGuid(), 0);
        Assert.Single(rows);
        Assert.Equal(new TimeSpan(7, 0, 0), rows[0].StartTime);
    }

    [Fact]
    public void ResolveDay_IgnoresInactive()
    {
        var all = new List<SchoolBellPeriod>
        {
            P(null, null, 1, 1, BellPeriodKind.Lesson, new TimeSpan(7, 0, 0), new TimeSpan(7, 45, 0), active: false),
        };
        Assert.Empty(BellScheduleResolver.ResolveDay(all, null, 0));
    }

    [Fact]
    public void ResolveDay_ReturnsEmpty_WhenNoPatternExists()
        => Assert.Empty(BellScheduleResolver.ResolveDay([], null, 0));

    // ===================== زنگ جاری/بعدی =====================

    [Fact]
    public void CurrentLessonPeriod_InsideLesson_ReturnsIndex()
    {
        var day = BellScheduleResolver.ResolveDay(new List<SchoolBellPeriod>
        {
            P(null, null, 1, 1, BellPeriodKind.Lesson, new TimeSpan(7, 30, 0), new TimeSpan(8, 15, 0)),
            P(null, null, 2, 2, BellPeriodKind.Lesson, new TimeSpan(8, 15, 0), new TimeSpan(9, 0, 0)),
        }, null, 0);
        Assert.Equal(1, BellScheduleResolver.CurrentLessonPeriod(day, new TimeSpan(7, 45, 0)));
        Assert.Equal(2, BellScheduleResolver.CurrentLessonPeriod(day, new TimeSpan(8, 50, 0)));
    }

    [Fact]
    public void CurrentLessonPeriod_DuringBreak_ReturnsNull()
    {
        var day = BellScheduleResolver.ResolveDay(new List<SchoolBellPeriod>
        {
            P(null, null, 1, 1, BellPeriodKind.Lesson, new TimeSpan(7, 30, 0), new TimeSpan(8, 15, 0)),
            P(null, null, 2, null, BellPeriodKind.Break, new TimeSpan(8, 15, 0), new TimeSpan(8, 35, 0)),
            P(null, null, 3, 2, BellPeriodKind.Lesson, new TimeSpan(8, 35, 0), new TimeSpan(9, 20, 0)),
        }, null, 0);
        Assert.Null(BellScheduleResolver.CurrentLessonPeriod(day, new TimeSpan(8, 25, 0)));
    }

    [Fact]
    public void NextLessonPeriod_SkipsBreakAndPastLessons()
    {
        var day = BellScheduleResolver.ResolveDay(new List<SchoolBellPeriod>
        {
            P(null, null, 1, 1, BellPeriodKind.Lesson, new TimeSpan(7, 30, 0), new TimeSpan(8, 15, 0)),
            P(null, null, 2, null, BellPeriodKind.Break, new TimeSpan(8, 15, 0), new TimeSpan(8, 35, 0)),
            P(null, null, 3, 2, BellPeriodKind.Lesson, new TimeSpan(8, 35, 0), new TimeSpan(9, 20, 0)),
        }, null, 0);
        Assert.Equal(2, BellScheduleResolver.NextLessonPeriod(day, new TimeSpan(8, 20, 0)));
        Assert.Null(BellScheduleResolver.NextLessonPeriod(day, new TimeSpan(10, 0, 0)));
    }

    [Fact]
    public void LessonWindow_ReturnsStartAndEnd_OrNull()
    {
        var day = BellScheduleResolver.ResolveDay(new List<SchoolBellPeriod>
        {
            P(null, null, 1, 1, BellPeriodKind.Lesson, new TimeSpan(7, 30, 0), new TimeSpan(8, 15, 0)),
        }, null, 0);
        var w = BellScheduleResolver.LessonWindow(day, 1);
        Assert.NotNull(w);
        Assert.Equal(new TimeSpan(7, 30, 0), w!.Value.Start);
        Assert.Equal(new TimeSpan(8, 15, 0), w.Value.End);
        Assert.Null(BellScheduleResolver.LessonWindow(day, 5));
    }

    [Fact]
    public void KindFa_HasPersianLabels()
    {
        Assert.Equal("زنگ درس", BellPeriodKindFa.ToFa(BellPeriodKind.Lesson));
        Assert.Equal("زنگ تفریح", BellPeriodKindFa.ToFa(BellPeriodKind.Break));
        Assert.Equal("ناهار", BellPeriodKindFa.ToFa(BellPeriodKind.Lunch));
        Assert.Equal("نماز", BellPeriodKindFa.ToFa(BellPeriodKind.Prayer));
        Assert.Equal("همهٔ روزها", BellPeriodKindFa.DayFa(null));
        Assert.Equal("شنبه", BellPeriodKindFa.DayFa(0));
    }
}
