using Opplat.Domain.Entities.Administration;
using Opplat.Domain.Services;

namespace Opplat.UnitTest.Store;

public sealed class OnlineStoreChargesTests
{
    private static StoreTrafficPlan Starter() => new()
    {
        MonthlyPrice = 9m,
        MaxMonthlyPageViews = 20_000,
        OverageBlockViews = 10_000,
        OverageBlockPrice = 1.50m,
        OverageCapMultiplier = 3m
    };

    [Fact]
    public void DomainClientPrice_AddsMarkupAndHandlingFee()
    {
        Assert.Equal(16.40m, OnlineStoreCharges.DomainClientPrice(12m, 20m, 2m));
    }

    [Theory]
    [InlineData(20_000, 0)]
    [InlineData(20_001, 1.50)]
    [InlineData(30_000, 1.50)]
    [InlineData(35_000, 3.00)]
    public void TrafficOverage_IsBilledPerStartedBlock(long views, double expected)
    {
        Assert.Equal((decimal)expected, OnlineStoreCharges.TrafficOverage(Starter(), views));
    }

    [Fact]
    public void TrafficOverage_IsCappedAtMultipleOfPlanFee()
    {
        Assert.Equal(27m, OnlineStoreCharges.TrafficOverage(Starter(), 10_000_000));
    }

    [Fact]
    public void TrafficOverage_IsZeroForHardCappedPlan()
    {
        var free = new StoreTrafficPlan { HardCap = true, MaxMonthlyPageViews = 2_000, OverageBlockViews = 10_000, OverageBlockPrice = 1m };
        Assert.Equal(0m, OnlineStoreCharges.TrafficOverage(free, 50_000));
    }

    [Fact]
    public void UpgradeProration_ChargesRemainingShareOfPriceDifference()
    {
        var start = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc);
        var end = start.AddDays(30);
        Assert.Equal(10m, OnlineStoreCharges.UpgradeProration(9m, 29m, start.AddDays(15), start, end));
    }

    [Fact]
    public void UpgradeProration_IsZeroForDowngrade()
    {
        var start = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc);
        Assert.Equal(0m, OnlineStoreCharges.UpgradeProration(29m, 9m, start.AddDays(5), start, start.AddDays(30)));
    }
}
