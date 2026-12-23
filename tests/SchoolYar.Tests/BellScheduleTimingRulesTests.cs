using SchoolYar.Domain.Entities;

namespace SchoolYar.Tests;

/// <summary>تست‌های متمرکز OR-06 TASK 04 — وضعیت زمانی زنگ‌ها و بازهٔ روز آموزشی.</summary>
public class BellScheduleTimingRulesTests
{
    private static SchoolBellPeriod P(int? period, BellPeriodKind kind, int sh, int sm, int eh, int em)
        => new()
        {
            SchoolId = Guid.NewGuid(),
            PeriodIndex = period,
            Kind = kind,
            Title = $"ردیف {period}",
            StartTime = new TimeSpan(sh, sm, 0),
            EndTime = new TimeSpan(eh, em, 0),
        };

    private static List<SchoolBellPeriod> Day() =>
    [
        P(1, BellPeriodKind.Lesson, 7, 30, 8, 15),
        P(null, BellPeriodKind.Break, 8, 15, 8, 35),
        P(2, BellPeriodKind.Lesson, 8, 35, 9, 20),
    ];

    [Fact]
    public void LessonState_BeforeStart_IsUpcoming()
        => Assert.Equal(LessonTimeState.Upcoming, BellScheduleTimingRules.LessonState(Day(), 1, new TimeSpan(7, 0, 0)));

    [Fact]
    public void LessonState_AtStart_IsOngoing()
        => Assert.Equal(LessonTimeState.Ongoing, BellScheduleTimingRules.LessonState(Day(), 1, new TimeSpan(7, 30, 0)));

    [Fact]
    public void LessonState_InsideLesson_IsOngoing()
        => Assert.Equal(LessonTimeState.Ongoing, BellScheduleTimingRules.LessonState(Day(), 2, new TimeSpan(8, 50, 0)));

    [Fact]
    public void LessonState_DuringBreak_SecondLessonIsUpcoming_FirstIsOngoingNotDone()
    {
        var day = Day();
        var t = new TimeSpan(8, 20, 0);
        Assert.Equal(LessonTimeState.ScheduledEnded, BellScheduleTimingRules.LessonState(day, 1, t));
        Assert.Equal(LessonTimeState.Upcoming, BellScheduleTimingRules.LessonState(day, 2, t));
    }

    [Fact]
    public void LessonState_AfterLessonEnd_IsScheduledEnded_NotConfirmedHeld()
        => Assert.Equal(LessonTimeState.ScheduledEnded, BellScheduleTimingRules.LessonState(Day(), 1, new TimeSpan(8, 15, 0)));

    [Fact]
    public void LessonState_AfterLessonEnd_WithAttendance_IsConfirmedHeld()
        => Assert.Equal(LessonTimeState.ConfirmedHeld,
            BellScheduleTimingRules.LessonState(Day(), 1, new TimeSpan(9, 0, 0), attendanceConfirmed: true));

    [Fact]
    public void LessonState_UnknownPeriod_IsNotScheduled()
        => Assert.Equal(LessonTimeState.NotScheduled, BellScheduleTimingRules.LessonState(Day(), 7, new TimeSpan(9, 0, 0)));

    [Fact]
    public void LessonState_NoBellPattern_IsNotScheduled_NotCancelled()
        => Assert.Equal(LessonTimeState.NotScheduled, BellScheduleTimingRules.LessonState([], 1, new TimeSpan(8, 0, 0)));

    [Fact]
    public void LessonState_Holiday_IsHoliday_ForAnyPeriod()
    {
        Assert.Equal(LessonTimeState.Holiday, BellScheduleTimingRules.LessonState(Day(), 1, new TimeSpan(8, 0, 0), isHoliday: true));
        Assert.Equal(LessonTimeState.Holiday, BellScheduleTimingRules.LessonState([], 1, new TimeSpan(8, 0, 0), isHoliday: true));
    }

    [Fact]
    public void LessonState_Rescheduled_WinsOverTimeBasedState()
        => Assert.Equal(LessonTimeState.Rescheduled,
            BellScheduleTimingRules.LessonState(Day(), 1, new TimeSpan(7, 0, 0), rescheduled: true));

    [Fact]
    public void DayWindow_ReturnsFirstStartAndLastEnd()
    {
        var w = BellScheduleTimingRules.DayWindow(Day());
        Assert.NotNull(w);
        Assert.Equal(new TimeSpan(7, 30, 0), w!.Value.Start);
        Assert.Equal(new TimeSpan(9, 20, 0), w.Value.End);
    }

    [Fact]
    public void DayWindow_Empty_ReturnsNull()
        => Assert.Null(BellScheduleTimingRules.DayWindow([]));

    [Fact]
    public void LessonStateFa_HasPersianLabelsAndClasses()
    {
        Assert.Equal("در حال برگزاری", LessonTimeStateFa.ToFa(LessonTimeState.Ongoing));
        Assert.Equal("برگزارشده", LessonTimeStateFa.ToFa(LessonTimeState.ConfirmedHeld));
        Assert.Equal("پایان ساعت (تأییدنشده)", LessonTimeStateFa.ToFa(LessonTimeState.ScheduledEnded));
        Assert.Equal("زمان‌بندی نشده", LessonTimeStateFa.ToFa(LessonTimeState.NotScheduled));
        Assert.Equal("پیش رو", LessonTimeStateFa.ToFa(LessonTimeState.Upcoming));
        Assert.Equal("لغوشده", LessonTimeStateFa.ToFa(LessonTimeState.Cancelled));
        Assert.Equal("تعطیل", LessonTimeStateFa.ToFa(LessonTimeState.Holiday));
        Assert.Equal("جابه‌جاشده", LessonTimeStateFa.ToFa(LessonTimeState.Rescheduled));

        Assert.Equal("status-active", LessonTimeStateFa.BadgeClass(LessonTimeState.Ongoing));
        Assert.Equal("status-active", LessonTimeStateFa.BadgeClass(LessonTimeState.ConfirmedHeld));
        Assert.Equal("status-neutral", LessonTimeStateFa.BadgeClass(LessonTimeState.ScheduledEnded));
        Assert.Equal("status-neutral", LessonTimeStateFa.BadgeClass(LessonTimeState.NotScheduled));
        Assert.Equal("status-danger", LessonTimeStateFa.BadgeClass(LessonTimeState.Cancelled));
        Assert.Equal("status-pending", LessonTimeStateFa.BadgeClass(LessonTimeState.Holiday));
    }
}
