using SchoolYar.Domain.Entities;
using Xunit;

namespace SchoolYar.Tests;

public class PortalRulesTests
{
    [Fact]
    public void AverageFrom20_Empty_IsZero() =>
        Assert.Equal(0m, PortalRules.AverageFrom20([]));

    [Fact]
    public void AverageFrom20_Single_ScalesTo20() =>
        Assert.Equal(17.5m, PortalRules.AverageFrom20([(17.5m, 20m)]));

    [Fact]
    public void AverageFrom20_Multiple_Averages() =>
        // (10/20 + 20/20) / 2 * 20 = 15
        Assert.Equal(15m, PortalRules.AverageFrom20([(10m, 20m), (20m, 20m)]));

    [Fact]
    public void AverageFrom20_ZeroMax_TreatedAsZero() =>
        Assert.Equal(0m, PortalRules.AverageFrom20([(5m, 0m)]));
}