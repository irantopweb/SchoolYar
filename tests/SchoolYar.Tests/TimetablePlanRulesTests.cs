using SchoolYar.Domain.Entities;
using Xunit;

namespace SchoolYar.Tests;

/// <summary>تست ماشین حالت خالص چرخهٔ عمر برنامهٔ هوشمند (TimetablePlanRules).</summary>
public class TimetablePlanRulesTests
{
    [Theory]
    [InlineData(TimetablePlanStatus.Draft, TimetablePlanStatus.Queued)]
    [InlineData(TimetablePlanStatus.Queued, TimetablePlanStatus.Solving)]
    [InlineData(TimetablePlanStatus.Queued, TimetablePlanStatus.Cancelled)]
    [InlineData(TimetablePlanStatus.Solving, TimetablePlanStatus.Generated)]
    [InlineData(TimetablePlanStatus.Solving, TimetablePlanStatus.Failed)]
    [InlineData(TimetablePlanStatus.Solving, TimetablePlanStatus.Cancelled)]
    [InlineData(TimetablePlanStatus.Generated, TimetablePlanStatus.Approved)]
    [InlineData(TimetablePlanStatus.Generated, TimetablePlanStatus.Queued)]
    [InlineData(TimetablePlanStatus.Generated, TimetablePlanStatus.Cancelled)]
    [InlineData(TimetablePlanStatus.Failed, TimetablePlanStatus.Queued)]
    [InlineData(TimetablePlanStatus.Failed, TimetablePlanStatus.Cancelled)]
    [InlineData(TimetablePlanStatus.Approved, TimetablePlanStatus.Published)]
    [InlineData(TimetablePlanStatus.Approved, TimetablePlanStatus.Generated)]
    [InlineData(TimetablePlanStatus.Approved, TimetablePlanStatus.Cancelled)]
    [InlineData(TimetablePlanStatus.Published, TimetablePlanStatus.Archived)]
    public void CanTransition_AllowsExplicitTransitions(TimetablePlanStatus from, TimetablePlanStatus to) =>
        Assert.True(TimetablePlanRules.CanTransition(from, to));

    [Theory]
    [InlineData(TimetablePlanStatus.Draft, TimetablePlanStatus.Solving)]       // باید از صف بگذرد
    [InlineData(TimetablePlanStatus.Draft, TimetablePlanStatus.Published)]
    [InlineData(TimetablePlanStatus.Queued, TimetablePlanStatus.Generated)]    // باید از حل بگذرد
    [InlineData(TimetablePlanStatus.Solving, TimetablePlanStatus.Approved)]    // باید اول تولید شود
    [InlineData(TimetablePlanStatus.Generated, TimetablePlanStatus.Published)] // باید اول تأیید شود
    [InlineData(TimetablePlanStatus.Failed, TimetablePlanStatus.Generated)]
    [InlineData(TimetablePlanStatus.Approved, TimetablePlanStatus.Solving)]
    [InlineData(TimetablePlanStatus.Published, TimetablePlanStatus.Generated)]
    [InlineData(TimetablePlanStatus.Published, TimetablePlanStatus.Queued)]
    [InlineData(TimetablePlanStatus.Archived, TimetablePlanStatus.Queued)]
    [InlineData(TimetablePlanStatus.Cancelled, TimetablePlanStatus.Queued)]
    [InlineData(TimetablePlanStatus.Solving, TimetablePlanStatus.Solving)]
    public void CanTransition_RejectsImplicitOrTerminalTransitions(TimetablePlanStatus from, TimetablePlanStatus to) =>
        Assert.False(TimetablePlanRules.CanTransition(from, to));

    [Fact]
    public void AssertTransition_ValidTransition_DoesNotThrow() =>
        TimetablePlanRules.AssertTransition(TimetablePlanStatus.Solving, TimetablePlanStatus.Generated);

    [Fact]
    public void AssertTransition_InvalidTransition_ThrowsPersianMessage()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => TimetablePlanRules.AssertTransition(TimetablePlanStatus.Draft, TimetablePlanStatus.Published));
        Assert.Contains("گذار مجاز نیست", ex.Message);
        Assert.Contains("پیش‌نویس", ex.Message);
        Assert.Contains("منتشر شده", ex.Message);
    }

    [Theory]
    [InlineData(TimetablePlanStatus.Draft, "پیش‌نویس")]
    [InlineData(TimetablePlanStatus.Queued, "در صف")]
    [InlineData(TimetablePlanStatus.Solving, "در حال حل")]
    [InlineData(TimetablePlanStatus.Generated, "تولید شده")]
    [InlineData(TimetablePlanStatus.Failed, "ناموفق")]
    [InlineData(TimetablePlanStatus.Cancelled, "لغو شده")]
    [InlineData(TimetablePlanStatus.Approved, "تأیید شده")]
    [InlineData(TimetablePlanStatus.Published, "منتشر شده")]
    [InlineData(TimetablePlanStatus.Archived, "بایگانی شده")]
    public void StatusFa_ReturnsPersianNames(TimetablePlanStatus status, string expected) =>
        Assert.Equal(expected, TimetablePlanRules.StatusFa(status));

    [Theory]
    [InlineData(TimetablePlanStatus.Published, true)]
    [InlineData(TimetablePlanStatus.Archived, true)]
    [InlineData(TimetablePlanStatus.Cancelled, true)]
    [InlineData(TimetablePlanStatus.Draft, false)]
    [InlineData(TimetablePlanStatus.Queued, false)]
    [InlineData(TimetablePlanStatus.Solving, false)]
    [InlineData(TimetablePlanStatus.Generated, false)]
    [InlineData(TimetablePlanStatus.Failed, false)]
    [InlineData(TimetablePlanStatus.Approved, false)]
    public void IsTerminal_MarksOnlyTerminalStates(TimetablePlanStatus status, bool expected) =>
        Assert.Equal(expected, TimetablePlanRules.IsTerminal(status));

    [Fact]
    public void FullHappyPath_DraftToPublished_IsChainOfValidTransitions()
    {
        TimetablePlanStatus[] path =
        [
            TimetablePlanStatus.Draft,
            TimetablePlanStatus.Queued,
            TimetablePlanStatus.Solving,
            TimetablePlanStatus.Generated,
            TimetablePlanStatus.Approved,
            TimetablePlanStatus.Published,
        ];
        for (int i = 1; i < path.Length; i++)
            TimetablePlanRules.AssertTransition(path[i - 1], path[i]);
        Assert.True(TimetablePlanRules.IsTerminal(path[^1]));
    }
}