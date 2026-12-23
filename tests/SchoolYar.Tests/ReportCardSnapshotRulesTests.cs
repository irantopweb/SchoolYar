using System.Text.Json;
using SchoolYar.Domain.Entities;

namespace SchoolYar.Tests;

/// <summary>تست‌های متمرکز OR-06 TASK 07 — نسخه‌بندی اسنپ‌شات کارنامهٔ رسمی (قواعد خالص).</summary>
public class ReportCardSnapshotRulesTests
{
    private static ReportCardSnapshot S(int version, ReportCardSnapshotStatus status = ReportCardSnapshotStatus.Final)
        => new() { Version = version, Status = status, StudentName = "سارا سمیعی", FileNumber = "S1001" };

    [Fact]
    public void NextVersion_NoSnapshots_IsOne()
        => Assert.Equal(1, ReportCardSnapshotRules.NextVersion([]));

    [Fact]
    public void NextVersion_IncrementsFromMax()
        => Assert.Equal(3, ReportCardSnapshotRules.NextVersion([S(1, ReportCardSnapshotStatus.Superseded), S(2)]));

    [Fact]
    public void RequiresReason_False_WhenOnlySupersededOrEmpty()
    {
        Assert.False(ReportCardSnapshotRules.RequiresReason([]));
        Assert.False(ReportCardSnapshotRules.RequiresReason([S(1, ReportCardSnapshotStatus.Superseded)]));
    }

    [Fact]
    public void RequiresReason_True_WhenAFinalExists()
        => Assert.True(ReportCardSnapshotRules.RequiresReason([S(1), S(2, ReportCardSnapshotStatus.Superseded)]));

    [Fact]
    public void StatusFa_HasPersianLabels()
    {
        Assert.Equal("نهایی", ReportCardSnapshotRules.StatusFa(ReportCardSnapshotStatus.Final));
        Assert.Equal("بایگانی‌شده (نسخهٔ قبلی)", ReportCardSnapshotRules.StatusFa(ReportCardSnapshotStatus.Superseded));
    }

    [Fact]
    public void VersionFa_IncludesVersionAndStatus()
    {
        var text = ReportCardSnapshotRules.VersionFa(S(2, ReportCardSnapshotStatus.Superseded));
        Assert.Contains("۲", text.Replace("2", "۲"));
        Assert.Contains("بایگانی", text);
    }

    [Fact]
    public void SnapshotRow_RoundTripsThroughJson_PreservingCoefficient()
    {
        var rows = new List<ReportCardSnapshotRow>
        {
            new("ریاضی", 18.5m, 2m, 3, "خوب", true),
            new("علوم", 12.0m, 1m, 2, "متوسط", true),
        };
        var json = JsonSerializer.Serialize(rows);
        var back = JsonSerializer.Deserialize<List<ReportCardSnapshotRow>>(json)!;

        Assert.Equal(2, back.Count);
        Assert.Equal("ریاضی", back[0].Subject);
        Assert.Equal(18.5m, back[0].Average);
        Assert.Equal(2m, back[0].Coefficient);
        Assert.Equal(3, back[0].ExamCount);
        Assert.True(back[0].Passed);
        // ضریب ذخیره‌شده در اسنپ‌شات مستقل از رویداد آیندهٔ Subject.Coefficient است
        Assert.Equal(1m, back[1].Coefficient);
    }
}
