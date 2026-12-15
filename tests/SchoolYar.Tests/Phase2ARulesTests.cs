using SchoolYar.Domain.Entities;

namespace SchoolYar.Tests;

/// <summary>تست قواعد خالص حضور و غیاب (فاز ۲-A).</summary>
public class AttendanceRulesTests
{
    [Theory]
    [InlineData(AttendanceStatus.Present, true)]
    [InlineData(AttendanceStatus.Late, true)]
    [InlineData(AttendanceStatus.Absent, false)]
    [InlineData(AttendanceStatus.Excused, false)]
    public void IsPresent_OnlyPresentAndLate(AttendanceStatus status, bool expected)
        => Assert.Equal(expected, AttendanceRules.IsPresent(status));

    [Fact]
    public void IsUnexcusedAbsent_OnlyAbsent()
    {
        Assert.True(AttendanceRules.IsUnexcusedAbsent(AttendanceStatus.Absent));
        Assert.False(AttendanceRules.IsUnexcusedAbsent(AttendanceStatus.Excused));
        Assert.False(AttendanceRules.IsUnexcusedAbsent(AttendanceStatus.Present));
    }

    [Fact]
    public void ComputeAttendanceRate_CalculatesPercentage()
    {
        var statuses = new[] { AttendanceStatus.Present, AttendanceStatus.Present, AttendanceStatus.Late, AttendanceStatus.Absent };
        Assert.Equal(75.0, AttendanceRules.ComputeAttendanceRate(statuses)); // ۳ از ۴ حاضر
    }

    [Fact]
    public void ComputeAttendanceRate_Empty_ReturnsZero()
        => Assert.Equal(0, AttendanceRules.ComputeAttendanceRate(Array.Empty<AttendanceStatus>()));

    [Fact]
    public void ToFa_ReturnsPersianNames()
    {
        Assert.Equal("حاضر", AttendanceRules.ToFa(AttendanceStatus.Present));
        Assert.Equal("تأخیر", AttendanceRules.ToFa(AttendanceStatus.Late));
        Assert.Equal("غایب", AttendanceRules.ToFa(AttendanceStatus.Absent));
        Assert.Equal("مرخصی", AttendanceRules.ToFa(AttendanceStatus.Excused));
    }
}

/// <summary>تست قواعد خالص مالی: تقسیم اقساط، تخصیص پرداخت، وضعیت صورت‌حساب.</summary>
public class FinanceRulesTests
{
    [Fact]
    public void SplitInstallments_SumsToTotal_WithCorrectSequences()
    {
        var split = FinanceRules.SplitInstallments(100m, 3, new DateTime(2025, 9, 23));
        Assert.Equal(3, split.Count);
        Assert.Equal(100m, split.Sum(s => s.Amount)); // جمع اقساط دقیقاً برابر کل
        Assert.Equal(new[] { 1, 2, 3 }, split.Select(s => s.Sequence));
    }

    [Fact]
    public void SplitInstallments_DueDatesAreMonthly()
    {
        var start = new DateTime(2025, 9, 23);
        var split = FinanceRules.SplitInstallments(90m, 3, start);
        Assert.Equal(start, split[0].DueDate);
        Assert.Equal(start.AddMonths(1), split[1].DueDate);
        Assert.Equal(start.AddMonths(2), split[2].DueDate);
    }

    [Fact]
    public void ComputeSettledSequences_SettlesInOrder()
    {
        var unpaid = new[] { (1, 30m), (2, 30m), (3, 40m) };
        var settled = FinanceRules.ComputeSettledSequences(unpaid, 60m);
        Assert.Equal(new[] { 1, 2 }, settled);
    }

    [Fact]
    public void ComputeSettledSequences_StopsAtUncoveredInstallment()
    {
        var unpaid = new[] { (1, 30m), (2, 50m) };
        var settled = FinanceRules.ComputeSettledSequences(unpaid, 40m); // ۳۰ تسویه، ۵۰ پوشش داده نمی‌شود
        Assert.Equal(new[] { 1 }, settled);
    }

    [Fact]
    public void IsInstallmentOverdue_PastDueAndPending()
    {
        var today = new DateTime(2025, 12, 15);
        Assert.True(FinanceRules.IsInstallmentOverdue(today.AddDays(-5), InstallmentStatus.Pending, today));
        Assert.False(FinanceRules.IsInstallmentOverdue(today.AddDays(5), InstallmentStatus.Pending, today));
        Assert.False(FinanceRules.IsInstallmentOverdue(today.AddDays(-5), InstallmentStatus.Paid, today));
    }

    [Fact]
    public void ComputeInvoiceStatus_Logical()
    {
        Assert.Equal(InvoiceStatus.Paid, FinanceRules.ComputeInvoiceStatus(100m, 100m, false, true, false));
        Assert.Equal(InvoiceStatus.PartiallyPaid, FinanceRules.ComputeInvoiceStatus(100m, 40m, false, true, false));
        Assert.Equal(InvoiceStatus.Overdue, FinanceRules.ComputeInvoiceStatus(100m, 0m, true, true, false));
        Assert.Equal(InvoiceStatus.Issued, FinanceRules.ComputeInvoiceStatus(100m, 0m, false, true, false));
        Assert.Equal(InvoiceStatus.Draft, FinanceRules.ComputeInvoiceStatus(100m, 0m, false, false, false));
        Assert.Equal(InvoiceStatus.Cancelled, FinanceRules.ComputeInvoiceStatus(100m, 0m, false, true, true));
    }

    [Fact]
    public void ExpenseWorkflow_AllowsValidTransitionsOnly()
    {
        Assert.True(Expense.CanTransition(ExpenseStatus.PendingApproval, ExpenseStatus.Approved));
        Assert.True(Expense.CanTransition(ExpenseStatus.PendingApproval, ExpenseStatus.Rejected));
        Assert.True(Expense.CanTransition(ExpenseStatus.Approved, ExpenseStatus.Paid));
        Assert.False(Expense.CanTransition(ExpenseStatus.PendingApproval, ExpenseStatus.Paid)); // بدون تأیید
        Assert.False(Expense.CanTransition(ExpenseStatus.Paid, ExpenseStatus.Approved));
    }
}

/// <summary>تست قواعد خالص ارزشیابی: درصد، معدل، توصیف.</summary>
public class GradingRulesTests
{
    [Theory]
    [InlineData(15, 20, 75.0)]
    [InlineData(20, 20, 100.0)]
    [InlineData(0, 20, 0.0)]
    [InlineData(25, 20, 100.0)] // محدود به ۱۰۰
    public void Percentage_CalculatesAndClamps(decimal score, decimal max, double expected)
        => Assert.Equal(expected, GradingRules.Percentage(score, max));

    [Fact]
    public void Percentage_ZeroMax_ReturnsZero()
        => Assert.Equal(0, GradingRules.Percentage(10m, 0m));

    [Fact]
    public void Average_CalculatesMean()
    {
        Assert.Equal(15.0, GradingRules.Average(new[] { 10m, 20m }));
        Assert.Equal(0, GradingRules.Average(Array.Empty<decimal>()));
    }

    [Theory]
    [InlineData(95, "عالی")]
    [InlineData(85, "خیلی خوب")]
    [InlineData(50, "متوسط")]
    [InlineData(20, "نیاز به تلاش")]
    public void GradeDescription_MapsRanges(double pct, string expected)
        => Assert.Equal(expected, GradingRules.GradeDescription(pct));
}