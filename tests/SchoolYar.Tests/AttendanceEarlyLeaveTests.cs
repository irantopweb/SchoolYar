using SchoolYar.Domain.Entities;

namespace SchoolYar.Tests;

/// <summary>تست‌های متمرکز OR-06 TASK 05 — خروج زودهنگام و قواعد مرتبط (بدون EF/HTTP).</summary>
public class AttendanceEarlyLeaveTests
{
    [Fact]
    public void ToFa_EarlyLeave_HasPersianLabel()
        => Assert.Equal("خروج زودهنگام", AttendanceRules.ToFa(AttendanceStatus.EarlyLeave));

    [Fact]
    public void IsPresent_EarlyLeaveCountsAsPartialPresence_NotLikeAbsent()
    {
        Assert.True(AttendanceRules.IsPresent(AttendanceStatus.EarlyLeave));
        Assert.False(AttendanceRules.IsPresent(AttendanceStatus.Absent));
        Assert.False(AttendanceRules.IsUnexcusedAbsent(AttendanceStatus.EarlyLeave));
    }

    [Fact]
    public void BadgeAndIcon_EarlyLeave_AreDefined()
    {
        Assert.Equal("status-warning", AttendanceRules.BadgeClass(AttendanceStatus.EarlyLeave));
        Assert.Equal("bi-box-arrow-right", AttendanceRules.Icon(AttendanceStatus.EarlyLeave));
    }

    [Fact]
    public void ComputeAttendanceRate_EarlyLeaveNotTreatedAsAbsence()
        => Assert.Equal(100.0, AttendanceRules.ComputeAttendanceRate([AttendanceStatus.Present, AttendanceStatus.EarlyLeave]));
}