using VoltGuard.Domain;
using Xunit;

namespace VoltGuard.Domain.Tests;

public sealed class BatteryInsightsTests
{
    [Fact]
    public void UnderpoweredDetector_RespectsDwellAndCooldown_AndIgnoresGuardHold()
    {
        var detector = new UnderpoweredChargerDetector(thresholdWatts: -2.0, dwellSeconds: 120, cooldownSeconds: 1800);
        var t0 = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);

        Assert.Equal(UnderpoweredChargerStatus.DrainingPending,
            detector.Evaluate(true, -5.0, GuardStatus.ChargingAllowed, t0));
        Assert.Equal(UnderpoweredChargerStatus.DrainingPending,
            detector.Evaluate(true, -4.0, GuardStatus.ChargingAllowed, t0.AddSeconds(60)));
        Assert.Equal(UnderpoweredChargerStatus.AlertTriggered,
            detector.Evaluate(true, -4.0, GuardStatus.ChargingAllowed, t0.AddSeconds(120)));
        Assert.Equal(UnderpoweredChargerStatus.AlertActive,
            detector.Evaluate(true, -4.0, GuardStatus.ChargingAllowed, t0.AddSeconds(180)));

        // Thermal or Calibration hold should not trigger underpowered warning
        Assert.Equal(UnderpoweredChargerStatus.Normal,
            detector.Evaluate(true, -12.0, GuardStatus.CalibrationActive, t0.AddSeconds(200)));
        // Unplugged resets detector
        Assert.Equal(UnderpoweredChargerStatus.Normal,
            detector.Evaluate(false, -10.0, GuardStatus.Monitoring, t0.AddSeconds(210)));
    }

    [Fact]
    public void LifespanEstimator_HandlesHealthyLowCyclesAndWorn()
    {
        var healthy = BatteryLifespanEstimator.Estimate(92.0, 160);
        Assert.False(healthy.AlreadyBelowThreshold);
        Assert.Equal(240, healthy.RemainingCyclesTo80);
        Assert.Equal(16, healthy.EstimatedMonthsTo80);

        var lowCycles = BatteryLifespanEstimator.Estimate(100.0, 5);
        Assert.False(lowCycles.AlreadyBelowThreshold);
        Assert.Null(lowCycles.RemainingCyclesTo80);

        var worn = BatteryLifespanEstimator.Estimate(78.0, 550);
        Assert.True(worn.AlreadyBelowThreshold);
        Assert.Equal(0, worn.RemainingCyclesTo80);
        Assert.Equal(0, worn.EstimatedMonthsTo80);
    }

    [Fact]
    public void HealthReportFormatter_EscapesOemModelAndIncludesPrintHook()
    {
        var telemetry = BatteryTelemetry.Empty with
        {
            HasBattery = true,
            Percentage = 80,
            CycleCount = 120,
            FullChargeCapacityMwh = 47000,
            DesignCapacityMwh = 50000,
            TemperatureCelsius = 33.4,
            VoltageVolts = 12.1,
            OemVendor = "ASUS"
        };
        var estimate = BatteryLifespanEstimator.Estimate(telemetry.HealthPercentage, telemetry.CycleCount);
        var html = HealthReportFormatter.FormatPrintableHtml("ZenBook<script>alert(1)</script>", telemetry, estimate, isIndonesian: false);

        Assert.Contains("<!DOCTYPE html>", html);
        Assert.Contains("window.print()", html);
        Assert.DoesNotContain("<script>alert(1)</script>", html);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", html);
    }

    [Fact]
    public void CliStatusFormatter_ProducesValidJsonAndHandlesNoBattery()
    {
        var telemetry = BatteryTelemetry.NoBattery("Desktop", DateTimeOffset.UtcNow);
        var settings = AppSettings.Default;
        var lifespan = BatteryLifespanEstimator.Estimate(telemetry.HealthPercentage, telemetry.CycleCount);

        var json = CliStatusFormatter.FormatStatusJson(telemetry, settings, GuardStatus.Monitoring, lifespan);
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        Assert.False(doc.RootElement.GetProperty("hasBattery").GetBoolean());
        Assert.Equal(VoltGuardReleaseInfo.CurrentVersion, doc.RootElement.GetProperty("version").GetString());
        Assert.Equal(settings.ChargeLimitPercent, doc.RootElement.GetProperty("chargeLimitPercent").GetInt32());
    }
}
