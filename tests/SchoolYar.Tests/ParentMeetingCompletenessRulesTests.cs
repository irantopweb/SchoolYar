using SchoolYar.Domain.Entities;

namespace SchoolYar.Tests;

/// <summary>
/// OR-07.2.2 TASK 03 — تست‌های خالص سیاست واحد «کامل بودن جلسه/صورت‌جلسه».
/// </summary>
public class ParentMeetingCompletenessRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>جلسهٔ پایه؛ برای «کامل» بودن، زمان واقعی و حضور فردی باید داده شود (OR-07.2.3 TASK 02).</summary>
    private static ParentMeetingRequest M(ParentMeetingStatus st, DateTime? start = null,
        string? outcome = null, ParentMeetingAttendance att = ParentMeetingAttendance.NotRecorded,
        string? topics = null, bool actuals = false, bool individualAttendance = false)
        => new()
        {
            Status = st, ScheduledStartUtc = start, OutcomeFa = outcome, Attendance = att, MinutesTopicsFa = topics,
            ActualStartUtc = actuals ? Now.AddHours(-2) : null,
            ActualEndUtc = actuals ? Now.AddHours(-1) : null,
            TeacherAttendance = individualAttendance ? ParentMeetingAttendance.Present : ParentMeetingAttendance.NotRecorded,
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
        // OR-07.2.3 TASK 02: «کامل» علاوه بر نتیجه و حضور، زمان واقعی و حضور فردی هم می‌خواهد
        var m = M(ParentMeetingStatus.Completed, outcome: "نتیجه", att: ParentMeetingAttendance.Present,
            actuals: true, individualAttendance: true);
        Assert.False(ParentMeetingCompletenessRules.IsMinutesIncomplete(m));
        Assert.True(ParentMeetingCompletenessRules.HasCompleteMinutes(m));
        Assert.Equal(ParentMeetingCompleteness.HeldComplete, ParentMeetingCompletenessRules.Classify(m, Now));
    }

    [Fact]
    public void Completed_WithoutActualTiming_IsIncomplete()
    {
        // نمونهٔ OR071-T7: صورت‌جلسه پر است اما زمان واقعی/حضور فردی ثبت نشده → ناقص
        var m = M(ParentMeetingStatus.Completed, outcome: "نتیجه", att: ParentMeetingAttendance.Present);
        Assert.True(ParentMeetingCompletenessRules.IsMinutesIncomplete(m));
        Assert.Equal(ParentMeetingCompleteness.HeldIncomplete, ParentMeetingCompletenessRules.Classify(m, Now));
    }

    [Fact]
    public void Completed_WithActualsButNoIndividualAttendance_IsIncomplete()
    {
        var m = M(ParentMeetingStatus.Completed, outcome: "نتیجه", att: ParentMeetingAttendance.Present, actuals: true);
        Assert.True(ParentMeetingCompletenessRules.IsMinutesIncomplete(m));
    }

    [Fact]
    public void Completed_WithTopicsOnlyAndAttendance_IsComplete()
    {
        var m = M(ParentMeetingStatus.Completed, att: ParentMeetingAttendance.Present, topics: "موضوعات",
            actuals: true, individualAttendance: true);
        Assert.True(ParentMeetingCompletenessRules.HasCompleteMinutes(m));
    }

    [Fact]
    public void Accepted_Future_IsScheduled()
    {
        var m = M(ParentMeetingStatus.Accepted, Now.AddDays(2));
        Assert.Equal(ParentMeetingCompleteness.Scheduled, ParentMeetingCompletenessRules.Classify(m, Now));
    }

    [Fact]
    public void Accepted_Past_WithoutMinutes_IsPastNoOutcome()
    {
        // OR-07.2.3 TASK 02: گذشتن موعد به معنی برگزاری نیست → «موعد گذشته؛ وضعیت برگزاری مشخص نشده»
        var m = M(ParentMeetingStatus.Accepted, Now.AddHours(-2));
        Assert.Equal(ParentMeetingCompleteness.PastNoOutcome, ParentMeetingCompletenessRules.Classify(m, Now));
    }

    [Fact]
    public void Accepted_Past_WithAbsentAttendance_IsNotHeld()
    {
        var m = M(ParentMeetingStatus.Accepted, Now.AddHours(-2), att: ParentMeetingAttendance.Absent);
        Assert.Equal(ParentMeetingCompleteness.NotHeld, ParentMeetingCompletenessRules.Classify(m, Now));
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
    public void Requested_IsInProgress_TimeProposed_IsAwaitingConfirmation()
    {
        Assert.Equal(ParentMeetingCompleteness.InProgress,
            ParentMeetingCompletenessRules.Classify(M(ParentMeetingStatus.Requested), Now));
        // OR-07.2.3 TASK 02: «در انتظار تأیید طرفین»
        Assert.Equal(ParentMeetingCompleteness.AwaitingConfirmation,
            ParentMeetingCompletenessRules.Classify(M(ParentMeetingStatus.TimeProposed), Now));
        Assert.Equal(ParentMeetingCompleteness.AwaitingConfirmation,
            ParentMeetingCompletenessRules.Classify(M(ParentMeetingStatus.Rescheduled), Now));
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
        var ok = M(ParentMeetingStatus.Completed, outcome: "ن", att: ParentMeetingAttendance.Present,
            actuals: true, individualAttendance: true);
        Assert.False(ok.IsIncomplete);
    }

    // ---------- OR-07.2.3: Classify با اقدامات پیگیری (مصوبات باز / تکمیل‌شده) ----------

    [Fact]
    public void Completed_WithOpenAction_IsOpenActions()
    {
        var m = M(ParentMeetingStatus.Completed, outcome: "ن", att: ParentMeetingAttendance.Present,
            actuals: true, individualAttendance: true);
        var action = new MeetingFollowUpAction { MeetingId = m.Id, Status = FollowUpActionStatus.InProgress };
        Assert.Equal(ParentMeetingCompleteness.OpenActions,
            ParentMeetingCompletenessRules.Classify(m, Now, new[] { action }));
    }

    [Fact]
    public void Completed_WithAllFinalActions_IsActionsCompleted()
    {
        var m = M(ParentMeetingStatus.Completed, outcome: "ن", att: ParentMeetingAttendance.Present,
            actuals: true, individualAttendance: true);
        var action = new MeetingFollowUpAction { MeetingId = m.Id, Status = FollowUpActionStatus.Approved };
        Assert.Equal(ParentMeetingCompleteness.ActionsCompleted,
            ParentMeetingCompletenessRules.Classify(m, Now, new[] { action }));
    }

    // ---------- OR-07.2.3: اعتبارسنجی زمان گذشته (TASK 01) ----------

    [Fact]
    public void ValidateProposedSlots_RejectsPastOnlySlots()
    {
        // ۱۴۰۵/۱۰/۰۲ ۱۰:۰۰ (گذشته نسبت به Now که ۱۴۰۵/۱۰/۰۴ است)
        var err = ParentMeetingTimingRules.ValidateProposedSlotsFa("1405/10/02 10:00", Now);
        Assert.NotNull(err);
        Assert.Contains("گذشته", err);
    }

    [Fact]
    public void ValidateProposedSlots_AllowsFutureSlot()
    {
        var err = ParentMeetingTimingRules.ValidateProposedSlotsFa("1405/10/20 10:00", Now);
        Assert.Null(err);
    }

    [Fact]
    public void ValidateAcceptableSlot_RejectsPast()
    {
        var err = ParentMeetingTimingRules.ValidateAcceptableSlotFa(Now.AddHours(-1), Now);
        Assert.NotNull(err);
        Assert.Null(ParentMeetingTimingRules.ValidateAcceptableSlotFa(Now.AddHours(1), Now));
    }
}
