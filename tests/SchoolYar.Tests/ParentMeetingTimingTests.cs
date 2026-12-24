using SchoolYar.Domain.Entities;

namespace SchoolYar.Tests;

/// <summary>
/// OR-07.2.1 TASK 01 — تست‌های خالص زمان‌بندی/خاتمهٔ جلسه:
/// خاتمهٔ جلسهٔ آینده باید رد شود؛ خاتمهٔ جلسهٔ بی‌زمان رد شود؛ خاتمهٔ جلسهٔ گذشته مجاز.
/// </summary>
public class ParentMeetingTimingTests
{
    private static readonly DateTime Now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    private static ParentMeetingRequest Make(ParentMeetingStatus st, DateTime? start)
        => new() { Status = st, ScheduledStartUtc = start, ScheduledEndUtc = start?.AddHours(1) };

    [Fact]
    public void CanMarkCompleted_False_ForFutureAcceptedMeeting()
    {
        var m = Make(ParentMeetingStatus.Accepted, Now.AddDays(3));
        Assert.False(ParentMeetingTimingRules.HasElapsed(m, Now));
        Assert.True(ParentMeetingTimingRules.IsFuture(m, Now));
        Assert.False(ParentMeetingTimingRules.CanMarkCompleted(m, Now));
        Assert.Contains("هنوز برگزار نشده", ParentMeetingTimingRules.CompletionBlockReasonFa(m, Now));
    }

    [Fact]
    public void CanMarkCompleted_True_ForPastAcceptedMeeting()
    {
        var m = Make(ParentMeetingStatus.Accepted, Now.AddHours(-1));
        Assert.True(ParentMeetingTimingRules.HasElapsed(m, Now));
        Assert.True(ParentMeetingTimingRules.CanMarkCompleted(m, Now));
        Assert.Equal("", ParentMeetingTimingRules.CompletionBlockReasonFa(m, Now));
    }

    [Fact]
    public void CanMarkCompleted_False_WhenNoSchedule()
    {
        var m = Make(ParentMeetingStatus.Accepted, null);
        Assert.False(ParentMeetingTimingRules.CanMarkCompleted(m, Now));
        Assert.Contains("زمان تأییدشده‌ای ندارد", ParentMeetingTimingRules.CompletionBlockReasonFa(m, Now));
    }

    [Fact]
    public void CanMarkCompleted_False_WhenNotAccepted()
    {
        var m = Make(ParentMeetingStatus.Requested, Now.AddHours(-1));
        Assert.False(ParentMeetingTimingRules.CanMarkCompleted(m, Now));
    }

    [Fact]
    public void CanMarkCompleted_True_WhenStartEqualsNow()
    {
        var m = Make(ParentMeetingStatus.Accepted, Now);
        Assert.True(ParentMeetingTimingRules.HasElapsed(m, Now));
        Assert.True(ParentMeetingTimingRules.CanMarkCompleted(m, Now));
    }
}
