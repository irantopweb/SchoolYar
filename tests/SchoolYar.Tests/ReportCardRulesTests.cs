using SchoolYar.Domain.Entities;

namespace SchoolYar.Tests;

/// <summary>تست قواعد خالص کارنامه: تجمیع درسی، معدل، رتبه و قبولی (فاز ۲-B).</summary>
public class ReportCardRulesTests
{
    [Theory]
    [InlineData(15, 20, 15.0)]
    [InlineData(10, 20, 10.0)]
    [InlineData(17, 20, 17.0)]
    [InlineData(25, 20, 20.0)] // محدود به ۲۰
    [InlineData(-5, 20, 0.0)]  // محدود به ۰
    public void ToTwenty_ScalesAndClamps(decimal score, decimal max, double expected)
        => Assert.Equal(expected, ReportCardRules.ToTwenty(score, max));

    [Fact]
    public void ToTwenty_ZeroMax_UsesDefaultTwenty()
        => Assert.Equal(10.0, ReportCardRules.ToTwenty(10m, 0m));

    [Fact]
    public void SubjectAverage_AveragesNormalizedScores()
    {
        var entries = new[]
        {
            new ScoreEntry("ریاضی", 16m, 20m),
            new ScoreEntry("ریاضی", 12m, 20m),
        };
        Assert.Equal(14.0, ReportCardRules.SubjectAverage(entries));
    }

    [Fact]
    public void SubjectAverage_Empty_ReturnsZero()
        => Assert.Equal(0, ReportCardRules.SubjectAverage(Array.Empty<ScoreEntry>()));

    [Fact]
    public void BuildSubjectReports_GroupsBySubject_PreservesOrder()
    {
        var entries = new[]
        {
            new ScoreEntry("ریاضی", 16m, 20m),
            new ScoreEntry("علوم", 18m, 20m),
            new ScoreEntry("ریاضی", 14m, 20m),
        };
        var reports = ReportCardRules.BuildSubjectReports(entries);
        Assert.Equal(2, reports.Count);
        Assert.Equal("ریاضی", reports[0].Subject);
        Assert.Equal(2, reports[0].ExamCount);
        Assert.Equal(15.0, reports[0].Average); // (16+14)/2
        Assert.Equal("علوم", reports[1].Subject);
        Assert.Equal(1, reports[1].ExamCount);
    }

    [Fact]
    public void BuildSubjectReports_MarksFailedBelowPassMark()
    {
        var entries = new[] { new ScoreEntry("ریاضی", 8m, 20m) }; // کمتر از ۱۰
        var reports = ReportCardRules.BuildSubjectReports(entries);
        Assert.False(reports[0].Passed);
        Assert.Equal("ضعیف", reports[0].Description);
    }

    [Fact]
    public void OverallGpa_IsAverageOfSubjectAverages()
    {
        var subjects = new[]
        {
            new SubjectReport("ریاضی", 16.0, 2, "خوب", true),
            new SubjectReport("علوم", 12.0, 1, "متوسط", true),
        };
        Assert.Equal(14.0, ReportCardRules.OverallGpa(subjects)); // (16+12)/2
    }

    [Fact]
    public void OverallGpa_Empty_ReturnsZero()
        => Assert.Equal(0, ReportCardRules.OverallGpa(Array.Empty<SubjectReport>()));

    [Fact]
    public void ComputeRank_StandardCompetitionWithTies()
    {
        var gpas = new[] { 20.0, 18.0, 18.0, 15.0 };
        Assert.Equal(1, ReportCardRules.ComputeRank(20.0, gpas));
        Assert.Equal(2, ReportCardRules.ComputeRank(18.0, gpas)); // تساوی ⇒ رتبه مشترک
        Assert.Equal(4, ReportCardRules.ComputeRank(15.0, gpas));
    }

    [Theory]
    [InlineData(10.0, true)]
    [InlineData(9.99, false)]
    [InlineData(15.0, true)]
    public void IsPassed_UsesPassMark(double avg, bool expected)
        => Assert.Equal(expected, ReportCardRules.IsPassed(avg));

    [Fact]
    public void IsOverallPassed_UsesPassMark()
    {
        Assert.True(ReportCardRules.IsOverallPassed(12.0));
        Assert.False(ReportCardRules.IsOverallPassed(8.0));
    }

    // ===================== OR-05 TASK A04: معدل وزنی با قاعدهٔ مشترک =====================

    [Fact]
    public void WeightedOverallGpa_Empty_ReturnsNull_NotZero()
        => Assert.Null(ReportCardRules.WeightedOverallGpaOrNull(Array.Empty<SubjectReport>()));

    [Fact]
    public void WeightedOverallGpa_WithoutCoefficients_EqualsSimpleAverage()
    {
        var subjects = new[]
        {
            new SubjectReport("ریاضی", 16.0, 2, "خوب", true),
            new SubjectReport("علوم", 12.0, 1, "متوسط", true),
        };
        // همهٔ ضرایب پیش‌فرض ۱ ⇒ وزن‌دار == میانگین ساده
        Assert.Equal(14.0, ReportCardRules.WeightedOverallGpaOrNull(subjects));
    }

    [Fact]
    public void WeightedOverallGpa_AppliesSubjectCoefficients()
    {
        var subjects = new[]
        {
            new SubjectReport("ریاضی", 15.0, 2, "خوب", true),   // ضریب ۲
            new SubjectReport("ورزش", 20.0, 1, "عالی", true),  // ضریب ۰.۵ (نامعتبر نیست ولی کوچک)
        };
        var coefficients = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase)
        {
            ["ریاضی"] = 2m,
            ["ورزش"] = 0.5m,
        };
        // (15*2 + 20*0.5) / (2 + 0.5) = 40 / 2.5 = 16
        var gpa = ReportCardRules.WeightedOverallGpaOrNull(subjects, name => coefficients.GetValueOrDefault(name));
        Assert.Equal(16.0, gpa);
    }

    [Fact]
    public void WeightedOverallGpa_InvalidCoefficient_FallsBackToOne()
    {
        var subjects = new[] { new SubjectReport("ریاضی", 17.0, 1, "خوب", true) };
        // ضریب صفر/منفی بدون قاعدهٔ معتبر ⇒ وزن ۱ (نتیجه همان معدل درس)
        var gpa = ReportCardRules.WeightedOverallGpaOrNull(subjects, _ => 0m);
        Assert.Equal(17.0, gpa);
        var gpaNegative = ReportCardRules.WeightedOverallGpaOrNull(subjects, _ => -3m);
        Assert.Equal(17.0, gpaNegative);
    }
}