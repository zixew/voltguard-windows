using VoltGuard.Domain;
using Xunit;

namespace VoltGuard.Domain.Tests;

public class ChargePolicyTests
{
    [Fact]
    public void EvaluateStatus_ReturnsMonitoring_WhenNoBatteryPresent()
    {
        var policy = ChargePolicy.Default;
        var telemetry = BatteryTelemetry.NoBattery("Desktop", DateTimeOffset.UtcNow);

        var status = policy.EvaluateStatus(telemetry, isSailingHolding: false, CalibrationStage.Idle);

        Assert.Equal(GuardStatus.Monitoring, status);
    }

    [Fact]
    public void EvaluateStatus_ReturnsThermalPaused_WhenTempExceedsMax()
    {
        var policy = ChargePolicy.Default;
        var telemetry = BatteryTelemetry.Empty with { Percentage = 60, IsAcConnected = true, TemperatureCelsius = 44.5 };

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
    public void EvaluateStatus_ReturnsSailingHold_OnlyWhenHardwareChargeLimitSupported()
    {
        var policy = ChargePolicy.Default;
        var telemetry = BatteryTelemetry.Empty with { Percentage = 77, IsAcConnected = true, TemperatureCelsius = 30.0 };

        Assert.Equal(GuardStatus.SailingHold, policy.EvaluateStatus(telemetry, isSailingHolding: true, CalibrationStage.Idle, supportsHardwareChargeLimit: true));
        Assert.Equal(GuardStatus.ChargingAllowed, policy.EvaluateStatus(telemetry, isSailingHolding: true, CalibrationStage.Idle, supportsHardwareChargeLimit: false));
    }

    [Fact]
    public void FindDueRule_MatchesWithinToleranceAndMidnightWrap()
    {
        var rule = new ScheduleRule(
            Guid.NewGuid(),
            "Desk",
            [DayOfWeek.Monday],
            new TimeOnly(9, 0),
            80);

        var now = new DateTime(2026, 11, 30, 9, 0, 20);
        Assert.NotNull(ChargePolicy.FindDueRule([rule], now, TimeSpan.FromMinutes(1)));

        var midnightRule = new ScheduleRule(
            Guid.NewGuid(),
            "Midnight",
            [DayOfWeek.Monday],
            new TimeOnly(23, 59, 45),
            80);
        var wrappedNow = new DateTime(2026, 11, 30, 0, 0, 10);
        Assert.NotNull(ChargePolicy.FindDueRule([midnightRule], wrappedNow, TimeSpan.FromMinutes(1)));
    }

    [Fact]
    public void NegativeTelemetry_ZeroDesignCapacityAndMissingSensor_DoNotCrashOrTriggerThermal()
    {
        var t = BatteryTelemetry.Empty with { DesignCapacityMwh = 0, FullChargeCapacityMwh = 0, TemperatureCelsius = 0 };
        Assert.Equal(100.0, t.HealthPercentage);
        var status = ChargePolicy.Default.EvaluateStatus(t, isSailingHolding: false, calibrationStage: CalibrationStage.Idle, supportsHardwareChargeLimit: false);
        Assert.NotEqual(GuardStatus.ThermalPaused, status);
    }
}
