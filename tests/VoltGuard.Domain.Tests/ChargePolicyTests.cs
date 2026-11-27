using VoltGuard.Domain;
using Xunit;

namespace VoltGuard.Domain.Tests;

public class ChargePolicyTests
{
    [Fact]
    public void EvaluateStatus_ReturnsThermalPaused_WhenTempExceedsMax()
    {
        var policy = ChargePolicy.Default;
        var telemetry = BatteryTelemetry.Empty with { Percentage = 60, IsAcConnected = true, TemperatureCelsius = 39.5 };

        var status = policy.EvaluateStatus(telemetry, isSailingHolding: false, CalibrationStage.Idle);

        Assert.Equal(GuardStatus.ThermalPaused, status);
    }

    [Fact]
    public void EvaluateStatus_ReturnsLimitReachedPaused_WhenAtOrAboveTarget()
    {
        var policy = ChargePolicy.Default;
        var telemetry = BatteryTelemetry.Empty with { Percentage = 80, IsAcConnected = true, TemperatureCelsius = 31.0 };

        var status = policy.EvaluateStatus(telemetry, isSailingHolding: false, CalibrationStage.Idle);

        Assert.Equal(GuardStatus.LimitReachedPaused, status);
    }

    [Fact]
    public void EvaluateStatus_ReturnsSailingHold_WhenAboveFloorAndHolding()
    {
        var policy = ChargePolicy.Default;
        var telemetry = BatteryTelemetry.Empty with { Percentage = 77, IsAcConnected = true, TemperatureCelsius = 30.0 };

        var status = policy.EvaluateStatus(telemetry, isSailingHolding: true, CalibrationStage.Idle);

        Assert.Equal(GuardStatus.SailingHold, status);
    }

    [Fact]
    public void FindDueRule_MatchesWithinTolerance()
    {
        var rule = new ScheduleRule(
            Guid.NewGuid(),
            "Desk",
            [DayOfWeek.Monday],
            new TimeOnly(9, 0),
            80);

        // 2026-11-30 is Monday
        var now = new DateTime(2026, 11, 30, 9, 0, 20);
        var matched = ChargePolicy.FindDueRule([rule], now, TimeSpan.FromMinutes(1));

        Assert.NotNull(matched);
        Assert.Equal("Desk", matched!.Name);
    }
}
