using SchoolYar.Domain.Entities;

namespace SchoolYar.Tests;

/// <summary>تست‌های متمرکز OR-06 TASK 03 (ادامه) — استثناهای تاریخ‌محور ساعت‌بندی (تعطیلی/امتحانات/تغییر موقت).</summary>
public class BellScheduleOverrideRulesTests
{
    private static SchoolBellScheduleOverride Ovh(BellScheduleOverrideKind kind, DateTime from, DateTime to,
        bool active = true, Guid? year = null, string title = "استثنا")
        => new()
        {
            SchoolId = Guid.NewGuid(),
            Kind = kind,
            Title = title,
            FromDate = from,
            ToDate = to,
            IsActive = active,
            AcademicYearId = year,
        };

    private static SchoolBellPeriod Row(Guid? overrideId, int period, TimeSpan start, TimeSpan end, bool active = true)
        => new()
        {
            SchoolId = Guid.NewGuid(),
            OverrideId = overrideId,
            PeriodIndex = period,
            Kind = BellPeriodKind.Lesson,
            Title = $"زنگ {period}",
            StartTime = start,
            EndTime = end,
            IsActive = active,
        };

    // ===================== اعتبارسنجی =====================

    [Fact]
    public void Validate_Valid_NoErrors()
        => Assert.Empty(BellScheduleOverrideRules.Validate("تعطیلی", new DateTime(2026, 12, 20), new DateTime(2026, 12, 22)));

    [Fact]
    public void Validate_EmptyTitle_ReportsError()
        => Assert.Contains(BellScheduleOverrideRules.Validate("  ", new DateTime(2026, 12, 20), new DateTime(2026, 12, 20)),
            e => e.Contains("عنوان"));

    [Fact]
    public void Validate_ToBeforeFrom_ReportsError()
        => Assert.Contains(BellScheduleOverrideRules.Validate("تعطیلی", new DateTime(2026, 12, 22), new DateTime(2026, 12, 20)),
            e => e.Contains("پایان"));

    [Fact]
    public void Validate_SameDay_IsAllowed()
        => Assert.Empty(BellScheduleOverrideRules.Validate("تعطیلی", new DateTime(2026, 12, 20), new DateTime(2026, 12, 20)));

    // ===================== پوشش تاریخ =====================

    [Fact]
    public void Covers_InsideRange_True()
    {
        var o = Ovh(BellScheduleOverrideKind.Holiday, new DateTime(2026, 12, 20), new DateTime(2026, 12, 22));
        Assert.True(BellScheduleOverrideRules.Covers(o, null, new DateTime(2026, 12, 21)));
        Assert.True(BellScheduleOverrideRules.Covers(o, null, new DateTime(2026, 12, 20)));
        Assert.True(BellScheduleOverrideRules.Covers(o, null, new DateTime(2026, 12, 22)));
    }

    [Fact]
    public void Covers_OutsideRange_False()
    {
        var o = Ovh(BellScheduleOverrideKind.Holiday, new DateTime(2026, 12, 20), new DateTime(2026, 12, 22));
        Assert.False(BellScheduleOverrideRules.Covers(o, null, new DateTime(2026, 12, 19)));
        Assert.False(BellScheduleOverrideRules.Covers(o, null, new DateTime(2026, 12, 23)));
    }

    [Fact]
    public void Covers_Inactive_False()
    {
        var o = Ovh(BellScheduleOverrideKind.Holiday, new DateTime(2026, 12, 20), new DateTime(2026, 12, 22), active: false);
        Assert.False(BellScheduleOverrideRules.Covers(o, null, new DateTime(2026, 12, 21)));
    }

    [Fact]
    public void Covers_YearMismatch_False()
    {
        var y1 = Guid.NewGuid();
        var y2 = Guid.NewGuid();
        var o = Ovh(BellScheduleOverrideKind.Holiday, new DateTime(2026, 12, 20), new DateTime(2026, 12, 22), year: y1);
        Assert.True(BellScheduleOverrideRules.Covers(o, y1, new DateTime(2026, 12, 21)));
        Assert.False(BellScheduleOverrideRules.Covers(o, y2, new DateTime(2026, 12, 21)));
    }

    [Fact]
    public void PickForDate_PrefersLatestFromDate()
    {
        var older = Ovh(BellScheduleOverrideKind.Temporary, new DateTime(2026, 12, 1), new DateTime(2026, 12, 31), title: "قدیمی");
        var newer = Ovh(BellScheduleOverrideKind.Holiday, new DateTime(2026, 12, 20), new DateTime(2026, 12, 20), title: "جدید");
        var pick = BellScheduleOverrideRules.PickForDate([older, newer], null, new DateTime(2026, 12, 20));
        Assert.NotNull(pick);
        Assert.Equal("جدید", pick!.Title);
    }

    [Fact]
    public void PickForDate_None_ReturnsNull()
        => Assert.Null(BellScheduleOverrideRules.PickForDate(
            [Ovh(BellScheduleOverrideKind.Holiday, new DateTime(2026, 12, 1), new DateTime(2026, 12, 2))], null, new DateTime(2026, 12, 20)));

    // ===================== حل الگوی تاریخ‌محور =====================

    [Fact]
    public void ResolveForDate_Holiday_ReturnsEmptyAndHolidayFlag()
    {
        var ov = Ovh(BellScheduleOverrideKind.Holiday, new DateTime(2026, 12, 20), new DateTime(2026, 12, 20), title: "تعطیلی رسمی");
        var normal = new List<SchoolBellPeriod> { Row(null, 1, new TimeSpan(7, 30, 0), new TimeSpan(8, 15, 0)) };

        var p = BellScheduleResolver.ResolveForDate(normal, [ov], null, 0, new DateTime(2026, 12, 20));

        Assert.True(p.IsHoliday);
        Assert.Empty(p.Rows);
        Assert.Equal("تعطیلی رسمی", p.OverrideTitleFa);
    }

    [Fact]
    public void ResolveForDate_SpecialPattern_UsesOnlyOverrideRows()
    {
        var ov = Ovh(BellScheduleOverrideKind.Exam, new DateTime(2026, 12, 25), new DateTime(2026, 12, 28), title: "امتحانات");
        var periods = new List<SchoolBellPeriod>
        {
            Row(null, 1, new TimeSpan(7, 30, 0), new TimeSpan(8, 15, 0)),
            Row(ov.Id, 1, new TimeSpan(9, 0, 0), new TimeSpan(11, 0, 0)),
        };

        var p = BellScheduleResolver.ResolveForDate(periods, [ov], null, 0, new DateTime(2026, 12, 26));

        Assert.False(p.IsHoliday);
        Assert.Single(p.Rows);
        Assert.Equal(new TimeSpan(9, 0, 0), p.Rows[0].StartTime);
        Assert.Equal("امتحانات", p.OverrideTitleFa);
    }

    [Fact]
    public void ResolveForDate_OutsideOverride_FallsBackToNormalPattern()
    {
        var ov = Ovh(BellScheduleOverrideKind.Holiday, new DateTime(2026, 12, 20), new DateTime(2026, 12, 20));
        var periods = new List<SchoolBellPeriod> { Row(null, 1, new TimeSpan(7, 30, 0), new TimeSpan(8, 15, 0)) };

        var p = BellScheduleResolver.ResolveForDate(periods, [ov], null, 0, new DateTime(2026, 12, 21));

        Assert.False(p.IsHoliday);
        Assert.Single(p.Rows);
        Assert.Null(p.Override);
    }

    [Fact]
    public void ResolveDay_ExcludesOverrideScopedRows()
    {
        var ovId = Guid.NewGuid();
        var periods = new List<SchoolBellPeriod>
        {
            Row(null, 1, new TimeSpan(7, 30, 0), new TimeSpan(8, 15, 0)),
            Row(ovId, 1, new TimeSpan(9, 0, 0), new TimeSpan(11, 0, 0)),
        };

        var rows = BellScheduleResolver.ResolveDay(periods, null, 0);

        Assert.Single(rows);
        Assert.Equal(new TimeSpan(7, 30, 0), rows[0].StartTime);
    }

    [Fact]
    public void KindFa_HasPersianLabels()
    {
        Assert.Equal("روز تعطیل", BellScheduleOverrideKindFa.ToFa(BellScheduleOverrideKind.Holiday));
        Assert.Equal("برنامهٔ امتحانات", BellScheduleOverrideKindFa.ToFa(BellScheduleOverrideKind.Exam));
        Assert.Equal("تغییر موقت", BellScheduleOverrideKindFa.ToFa(BellScheduleOverrideKind.Temporary));
    }
}
