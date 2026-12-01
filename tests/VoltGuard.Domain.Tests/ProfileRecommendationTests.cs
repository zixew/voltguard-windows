using VoltGuard.Domain;
using Xunit;

namespace VoltGuard.Domain.Tests;

public class ProfileRecommendationTests
{
    [Fact]
    public void RecommendTier_AdaptsToTelemetryState()
    {
        var hotAc = BatteryTelemetry.Empty with { IsAcConnected = true, TemperatureCelsius = 43.0, Percentage = 80 };
        Assert.Equal(BatteryProfileTier.MaxLifespan, ProfileRecommendationService.RecommendTier(hotAc));

        var lowBattery = BatteryTelemetry.Empty with { IsAcConnected = false, Percentage = 25, TemperatureCelsius = 30.0 };
        Assert.Equal(BatteryProfileTier.Travel, ProfileRecommendationService.RecommendTier(lowBattery));

        var dockedAc = BatteryTelemetry.Empty with { IsAcConnected = true, Percentage = 80, TemperatureCelsius = 32.0 };
        Assert.Equal(BatteryProfileTier.DeskDocked, ProfileRecommendationService.RecommendTier(dockedAc));

        var normal = BatteryTelemetry.Empty with { IsAcConnected = false, Percentage = 65, TemperatureCelsius = 32.0 };
        Assert.Equal(BatteryProfileTier.Balanced, ProfileRecommendationService.RecommendTier(normal));
    }

    [Fact]
    public void ApplyTier_RespectsHardwareChargeLimitCapability()
    {
        var basePolicy = ChargePolicy.Default;

        var hwBalanced = ProfileRecommendationService.ApplyTier(basePolicy, BatteryProfileTier.Balanced, supportsHardwareLimit: true);
        Assert.Equal(80, hwBalanced.ChargeLimitPercent);
        Assert.True(hwBalanced.IsSailingEnabled);

        var noHwDesk = ProfileRecommendationService.ApplyTier(basePolicy, BatteryProfileTier.DeskDocked, supportsHardwareLimit: false);
        Assert.Equal(75, noHwDesk.ChargeLimitPercent);
        Assert.False(noHwDesk.IsSailingEnabled);
        Assert.Equal(41.0, noHwDesk.MaxTemperatureCelsius);
    }
}
