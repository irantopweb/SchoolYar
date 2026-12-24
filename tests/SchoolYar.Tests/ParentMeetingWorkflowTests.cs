using SchoolYar.Domain.Entities;

namespace SchoolYar.Tests;

/// <summary>
/// OR-07.1 TASK 03 — تست‌های خالص ماشین حالت گردش کار جلسهٔ اولیا–معلم.
/// </summary>
public class ParentMeetingWorkflowTests
{
    [Theory]
    [InlineData(ParentMeetingStatus.Requested, ParentMeetingStatus.UnderReview, true)]
    [InlineData(ParentMeetingStatus.Requested, ParentMeetingStatus.TimeProposed, true)]
    [InlineData(ParentMeetingStatus.Requested, ParentMeetingStatus.Rejected, true)]
    [InlineData(ParentMeetingStatus.Requested, ParentMeetingStatus.Cancelled, true)]
    [InlineData(ParentMeetingStatus.TimeProposed, ParentMeetingStatus.Accepted, true)]
    [InlineData(ParentMeetingStatus.Accepted, ParentMeetingStatus.Completed, true)]
    [InlineData(ParentMeetingStatus.Accepted, ParentMeetingStatus.Cancelled, true)]
    [InlineData(ParentMeetingStatus.Accepted, ParentMeetingStatus.TimeProposed, true)]
    [InlineData(ParentMeetingStatus.Completed, ParentMeetingStatus.Requested, false)]
    [InlineData(ParentMeetingStatus.Rejected, ParentMeetingStatus.Accepted, false)]
    [InlineData(ParentMeetingStatus.Cancelled, ParentMeetingStatus.Accepted, false)]
    [InlineData(ParentMeetingStatus.Completed, ParentMeetingStatus.Completed, false)]
    public void CanTransition_MatchesStateMachine(ParentMeetingStatus from, ParentMeetingStatus to, bool expected)
        => Assert.Equal(expected, ParentMeetingWorkflow.CanTransition(from, to));

    [Fact]
    public void IsTerminal_OnlyCompletedRejectedCancelled()
    {
        Assert.True(ParentMeetingWorkflow.IsTerminal(ParentMeetingStatus.Completed));
        Assert.True(ParentMeetingWorkflow.IsTerminal(ParentMeetingStatus.Rejected));
        Assert.True(ParentMeetingWorkflow.IsTerminal(ParentMeetingStatus.Cancelled));
        Assert.False(ParentMeetingWorkflow.IsTerminal(ParentMeetingStatus.Requested));
        Assert.False(ParentMeetingWorkflow.IsTerminal(ParentMeetingStatus.TimeProposed));
        Assert.False(ParentMeetingWorkflow.IsTerminal(ParentMeetingStatus.Accepted));
    }

    [Fact]
    public void IsOpen_TrueForActiveStatuses()
    {
        Assert.True(ParentMeetingWorkflow.IsOpen(ParentMeetingStatus.Requested));
        Assert.True(ParentMeetingWorkflow.IsOpen(ParentMeetingStatus.UnderReview));
        Assert.True(ParentMeetingWorkflow.IsOpen(ParentMeetingStatus.TimeProposed));
        Assert.True(ParentMeetingWorkflow.IsOpen(ParentMeetingStatus.Rescheduled));
        Assert.True(ParentMeetingWorkflow.IsOpen(ParentMeetingStatus.Accepted));
        Assert.False(ParentMeetingWorkflow.IsOpen(ParentMeetingStatus.Completed));
        Assert.False(ParentMeetingWorkflow.IsOpen(ParentMeetingStatus.Rejected));
        Assert.False(ParentMeetingWorkflow.IsOpen(ParentMeetingStatus.Cancelled));
    }

    [Fact]
    public void TimeProposed_HasPersianLabelAndBadge()
    {
        Assert.Contains("زمان پیشنهادی", ParentMeetingRequest.ToFa(ParentMeetingStatus.TimeProposed));
        Assert.Equal("status-warning", ParentMeetingRequest.BadgeClass(ParentMeetingStatus.TimeProposed));
    }

    [Fact]
    public void ModeAndAttendance_HavePersianLabels()
    {
        Assert.Equal("حضوری", ParentMeetingRequest.ModeFa(ParentMeetingMode.InPerson));
        Assert.Equal("آنلاین", ParentMeetingRequest.ModeFa(ParentMeetingMode.Online));
        Assert.Equal("حاضر", ParentMeetingRequest.AttendanceFa(ParentMeetingAttendance.Present));
        Assert.Equal("غایب", ParentMeetingRequest.AttendanceFa(ParentMeetingAttendance.Absent));
        Assert.Equal("ثبت نشده", ParentMeetingRequest.AttendanceFa(ParentMeetingAttendance.NotRecorded));
    }
}
