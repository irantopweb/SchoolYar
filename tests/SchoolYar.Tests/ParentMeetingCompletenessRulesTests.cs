using SchoolYar.Domain.Entities;

namespace SchoolYar.Tests;

/// <summary>
/// OR-07.2.2 TASK 03 — تست‌های خالص سیاست واحد «کامل بودن جلسه/صورت‌جلسه».
/// </summary>
public class ParentMeetingCompletenessRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    private static ParentMeetingRequest M(ParentMeetingStatus st, DateTime? start = null,
        string? outcome = null, ParentMeetingAttendance att = ParentMeetingAttendance.NotRecorded,
        string? topics = null)
        => new()
        {
            Status = st, ScheduledStartUtc = start, OutcomeFa = outcome, Attendance = att, MinutesTopicsFa = topics
        };

    [Fact]
    public void Completed_WithoutContent_IsIncomplete()
    {
        var m = M(ParentMeetingStatus.Completed);
        Assert.True(ParentMeetingCompletenessRules.IsMinutesIncomplete(m));
        Assert.False(ParentMeetingCompletenessRules.HasCompleteMinutes(m));
        Assert.Equal(ParentMeetingCompleteness.HeldIncomplete, ParentMeetingCompletenessRules.Classify(m, Now));
    }

    [Fact]
    public void Completed_WithOutcomeButNoAttendance_IsIncomplete()
    {
        var m = M(ParentMeetingStatus.Completed, outcome: "نتیجه");
        Assert.True(ParentMeetingCompletenessRules.IsMinutesIncomplete(m));
    }

    [Fact]
    public void Completed_WithAttendanceButNoContent_IsIncomplete()
    {
        var m = M(ParentMeetingStatus.Completed, att: ParentMeetingAttendance.Present);
        Assert.True(ParentMeetingCompletenessRules.IsMinutesIncomplete(m));
    }

    [Fact]
    public void Completed_WithOutcomeAndAttendance_IsComplete()
    {
        var m = M(ParentMeetingStatus.Completed, outcome: "نتیجه", att: ParentMeetingAttendance.Present);
        Assert.False(ParentMeetingCompletenessRules.IsMinutesIncomplete(m));
        Assert.True(ParentMeetingCompletenessRules.HasCompleteMinutes(m));
        Assert.Equal(ParentMeetingCompleteness.HeldComplete, ParentMeetingCompletenessRules.Classify(m, Now));
    }

    [Fact]
    public void Completed_WithTopicsOnlyAndAttendance_IsComplete()
    {
        var m = M(ParentMeetingStatus.Completed, att: ParentMeetingAttendance.Present, topics: "موضوعات");
        Assert.True(ParentMeetingCompletenessRules.HasCompleteMinutes(m));
    }

    [Fact]
    public void Accepted_Future_IsScheduled()
    {
        var m = M(ParentMeetingStatus.Accepted, Now.AddDays(2));
        Assert.Equal(ParentMeetingCompleteness.Scheduled, ParentMeetingCompletenessRules.Classify(m, Now));
    }

    [Fact]
    public void Accepted_Past_WithoutMinutes_IsHeldIncomplete()
    {
        var m = M(ParentMeetingStatus.Accepted, Now.AddHours(-2));
        Assert.Equal(ParentMeetingCompleteness.HeldIncomplete, ParentMeetingCompletenessRules.Classify(m, Now));
    }

    [Fact]
    public void CancelledOrRejected_IsCancelled()
    {
        Assert.Equal(ParentMeetingCompleteness.Cancelled,
            ParentMeetingCompletenessRules.Classify(M(ParentMeetingStatus.Cancelled), Now));
        Assert.Equal(ParentMeetingCompleteness.Cancelled,
            ParentMeetingCompletenessRules.Classify(M(ParentMeetingStatus.Rejected), Now));
    }

    [Fact]
    public void Requested_TimeProposed_AreInProgress()
    {
        Assert.Equal(ParentMeetingCompleteness.InProgress,
            ParentMeetingCompletenessRules.Classify(M(ParentMeetingStatus.Requested), Now));
        Assert.Equal(ParentMeetingCompleteness.InProgress,
            ParentMeetingCompletenessRules.Classify(M(ParentMeetingStatus.TimeProposed), Now));
    }

    [Fact]
    public void Labels_HavePersianText()
    {
        Assert.Contains("ناقص", ParentMeetingCompletenessRules.ToFa(ParentMeetingCompleteness.HeldIncomplete));
        Assert.Contains("تکمیل‌شده", ParentMeetingCompletenessRules.ToFa(ParentMeetingCompleteness.HeldComplete));
        Assert.Equal("status-danger", ParentMeetingCompletenessRules.BadgeClass(ParentMeetingCompleteness.HeldIncomplete));
    }

    [Fact]
    public void MeetingIsIncomplete_PropertyDelegatesToSamePolicy()
    {
        var m = M(ParentMeetingStatus.Completed);
        Assert.True(m.IsIncomplete); // از همان سیاست واحد
        var ok = M(ParentMeetingStatus.Completed, outcome: "ن", att: ParentMeetingAttendance.Present);
        Assert.False(ok.IsIncomplete);
    }
}
