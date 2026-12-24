using SchoolYar.Domain.Entities;

namespace SchoolYar.Tests;

/// <summary>
/// OR-07.2.1 TASK 04 — تست‌های خالص گردش اجرایی اقدامات پیگیری (FollowUpWorkflow).
/// </summary>
public class FollowUpWorkflowTests
{
    [Theory]
    [InlineData(FollowUpActionStatus.Pending, FollowUpActionStatus.InProgress, true)]
    [InlineData(FollowUpActionStatus.Pending, FollowUpActionStatus.SubmittedForApproval, true)]
    [InlineData(FollowUpActionStatus.InProgress, FollowUpActionStatus.SubmittedForApproval, true)]
    [InlineData(FollowUpActionStatus.NeedsRevision, FollowUpActionStatus.SubmittedForApproval, true)]
    [InlineData(FollowUpActionStatus.NeedsRevision, FollowUpActionStatus.InProgress, true)]
    [InlineData(FollowUpActionStatus.SubmittedForApproval, FollowUpActionStatus.Approved, true)]
    [InlineData(FollowUpActionStatus.SubmittedForApproval, FollowUpActionStatus.NeedsRevision, true)]
    [InlineData(FollowUpActionStatus.Pending, FollowUpActionStatus.Cancelled, true)]
    [InlineData(FollowUpActionStatus.InProgress, FollowUpActionStatus.Cancelled, true)]
    [InlineData(FollowUpActionStatus.SubmittedForApproval, FollowUpActionStatus.Cancelled, true)]
    [InlineData(FollowUpActionStatus.NeedsRevision, FollowUpActionStatus.Cancelled, true)]
    [InlineData(FollowUpActionStatus.Approved, FollowUpActionStatus.Cancelled, false)]
    [InlineData(FollowUpActionStatus.Approved, FollowUpActionStatus.SubmittedForApproval, false)]
    [InlineData(FollowUpActionStatus.Cancelled, FollowUpActionStatus.Approved, false)]
    [InlineData(FollowUpActionStatus.Pending, FollowUpActionStatus.Approved, false)]
    public void CanTransition_MatchesStateMachine(FollowUpActionStatus from, FollowUpActionStatus to, bool expected)
        => Assert.Equal(expected, FollowUpWorkflow.CanTransition(from, to));

    [Fact]
    public void CanReview_OnlyWhenSubmittedForApproval()
    {
        Assert.True(FollowUpWorkflow.CanReview(FollowUpActionStatus.SubmittedForApproval));
        Assert.False(FollowUpWorkflow.CanReview(FollowUpActionStatus.Pending));
        Assert.False(FollowUpWorkflow.CanReview(FollowUpActionStatus.Approved));
    }

    [Fact]
    public void CanSubmit_ForOpenStates()
    {
        Assert.True(FollowUpWorkflow.CanSubmit(FollowUpActionStatus.Pending));
        Assert.True(FollowUpWorkflow.CanSubmit(FollowUpActionStatus.InProgress));
        Assert.True(FollowUpWorkflow.CanSubmit(FollowUpActionStatus.NeedsRevision));
        Assert.False(FollowUpWorkflow.CanSubmit(FollowUpActionStatus.SubmittedForApproval));
        Assert.False(FollowUpWorkflow.CanSubmit(FollowUpActionStatus.Approved));
        Assert.False(FollowUpWorkflow.CanSubmit(FollowUpActionStatus.Cancelled));
    }

    [Fact]
    public void IsOverdue_True_WhenDuePassedAndOpen()
    {
        var now = new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);
        var a = new MeetingFollowUpAction { DueAtUtc = now.AddDays(-1), Status = FollowUpActionStatus.Pending };
        Assert.True(a.IsOverdue(now));
        a.Status = FollowUpActionStatus.Approved;
        Assert.False(a.IsOverdue(now));
        a.Status = FollowUpActionStatus.Cancelled;
        Assert.False(a.IsOverdue(now));
        a.Status = FollowUpActionStatus.InProgress;
        Assert.True(a.IsOverdue(now));
    }

    [Fact]
    public void Labels_FaAndBadge()
    {
        Assert.Equal("در انتظار انجام", MeetingFollowUpAction.ToFa(FollowUpActionStatus.Pending));
        Assert.Equal("تأیید نهایی", MeetingFollowUpAction.ToFa(FollowUpActionStatus.Approved));
        Assert.Equal("نیازمند اصلاح", MeetingFollowUpAction.ToFa(FollowUpActionStatus.NeedsRevision));
        Assert.Equal("status-active", MeetingFollowUpAction.BadgeClass(FollowUpActionStatus.Approved));
    }
}
