using System.Text.Json;
using VoltGuard.Domain;
using Xunit;

namespace VoltGuard.Domain.Tests;

public sealed class LTSRegressionTests
{
    public static IEnumerable<object[]> ChargePolicyEvaluateMatrix()
    {
        int[] percentages = [10, 75, 80, 95, 100];
        double[] temps = [0.0, 32.0, 43.0, 46.0];
        bool[] acStates = [false, true];
        bool[] sailingHoldStates = [false, true];
        bool[] hwLimitStates = [false, true];
        bool[] topUpStates = [false, true];

        foreach (var pct in percentages)
        foreach (var temp in temps)
        foreach (var ac in acStates)
        foreach (var sailingHold in sailingHoldStates)
        foreach (var hwLimit in hwLimitStates)
        foreach (var topUp in topUpStates)
        {
            yield return [pct, temp, ac, sailingHold, hwLimit, topUp];
        }
    }

    [Theory]
    [MemberData(nameof(ChargePolicyEvaluateMatrix))]
    public void ChargePolicy_EvaluateStatus_CombinatorialMatrix(
        int percentage,
        double temperatureCelsius,
        bool isAcConnected,
        bool isSailingHolding,
        bool supportsHardwareChargeLimit,
        bool topUpActive)
    {
        var policy = ChargePolicy.Default with { TopUpTo100Active = topUpActive };
        var telemetry = BatteryTelemetry.Empty with
        {
            HasBattery = true,
            Percentage = percentage,
            TemperatureCelsius = temperatureCelsius,
            IsAcConnected = isAcConnected
        };

        var actual = policy.EvaluateStatus(
            telemetry,
            isSailingHolding,
            CalibrationStage.Idle,
            supportsHardwareChargeLimit);

        GuardStatus expected;
        if (temperatureCelsius >= policy.MaxTemperatureCelsius && temperatureCelsius > 0)
            expected = GuardStatus.ThermalPaused;
        else if (topUpActive)
            expected = percentage >= 100 ? GuardStatus.LimitReachedPaused : GuardStatus.TopUpOverride;
        else if (!isAcConnected)
            expected = GuardStatus.Monitoring;
        else if (percentage >= policy.EffectiveTargetLimit)
            expected = GuardStatus.LimitReachedPaused;
        else if (supportsHardwareChargeLimit && policy.IsSailingEnabled && isSailingHolding && percentage > policy.SailingFloorPercent)
            expected = GuardStatus.SailingHold;
        else
            expected = GuardStatus.ChargingAllowed;

        Assert.Equal(expected, actual);
    }

    public static IEnumerable<object[]> ChargePolicyClampingData()
    {
        int[] limits = [20, 49, 50, 60, 70, 80, 90, 100, 120];
        int[] hystereses = [0, 1, 2, 5, 10, 15, 25];
        bool[] topUps = [false, true];

        foreach (var limit in limits)
        foreach (var hyst in hystereses)
        foreach (var topUp in topUps)
        {
            yield return [limit, hyst, topUp];
        }
    }

    [Theory]
    [MemberData(nameof(ChargePolicyClampingData))]
    public void ChargePolicy_EffectiveTargetAndSailingFloor_ClampCorrectly(int limit, int hysteresis, bool topUp)
    {
        var policy = ChargePolicy.Default with
        {
            ChargeLimitPercent = limit,
            SailingHysteresisPercent = hysteresis,
            TopUpTo100Active = topUp
        };

        var expectedTarget = topUp ? 100 : Math.Clamp(limit, 50, 100);
        var expectedFloor = Math.Max(40, expectedTarget - Math.Clamp(hysteresis, 2, 15));

        Assert.Equal(expectedTarget, policy.EffectiveTargetLimit);
        Assert.Equal(expectedFloor, policy.SailingFloorPercent);
        Assert.InRange(policy.EffectiveTargetLimit, 50, 100);
        Assert.InRange(policy.SailingFloorPercent, 40, 98);
    }

    public static IEnumerable<object[]> ScheduleRuleMatrix()
    {
        DayOfWeek[] days =
        [
            DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday,
            DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday
        ];
        int[] offsetSeconds = [-120, -45, 0, 45, 120];
        bool[] enabledStates = [false, true];

        foreach (var day in days)
        foreach (var offset in offsetSeconds)
        foreach (var enabled in enabledStates)
        {
            yield return [day, offset, enabled];
        }
    }

    [Theory]
    [MemberData(nameof(ScheduleRuleMatrix))]
    public void ChargePolicy_FindDueRule_RespectsDayToleranceAndEnabled(
        DayOfWeek ruleDay,
        int offsetSeconds,
        bool isEnabled)
    {
        var baseMonday = new DateTime(2026, 11, 30, 9, 0, 0); // Monday
        var daysSinceMonday = ((int)ruleDay - (int)DayOfWeek.Monday + 7) % 7;
        var now = baseMonday.AddDays(daysSinceMonday).AddSeconds(offsetSeconds);

        var rule = new ScheduleRule(
            Guid.NewGuid(),
            $"Rule-{ruleDay}",
            [ruleDay],
            new TimeOnly(9, 0),
            80,
            IsEnabled: isEnabled);

        var found = ChargePolicy.FindDueRule([rule], now, TimeSpan.FromMinutes(1));

        if (isEnabled && Math.Abs(offsetSeconds) <= 60)
            Assert.NotNull(found);
        else
            Assert.Null(found);
    }

    public static IEnumerable<object[]> UnderpoweredDetectorMatrix()
    {
        bool[] acStates = [false, true];
        double[] watts = [-12.0, -2.5, -2.0, 0.0, 15.0];
        GuardStatus[] statuses =
        [
            GuardStatus.Monitoring,
            GuardStatus.ChargingAllowed,
            GuardStatus.LimitReachedPaused,
            GuardStatus.SailingHold,
            GuardStatus.ThermalPaused,
            GuardStatus.TopUpOverride,
            GuardStatus.CalibrationActive
        ];
        int[] dwellOffsets = [0, 60, 120];

        foreach (var ac in acStates)
        foreach (var w in watts)
        foreach (var status in statuses)
        foreach (var dwell in dwellOffsets)
        {
            yield return [ac, w, status, dwell];
        }
    }

    [Theory]
    [MemberData(nameof(UnderpoweredDetectorMatrix))]
    public void UnderpoweredChargerDetector_CombinatorialMatrix(
        bool isAcConnected,
        double batteryPowerWatts,
        GuardStatus status,
        int elapsedSeconds)
    {
        var detector = new UnderpoweredChargerDetector(thresholdWatts: -2.0, dwellSeconds: 120, cooldownSeconds: 1800);
        var t0 = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);

        var first = detector.Evaluate(isAcConnected, batteryPowerWatts, status, t0);
        var second = detector.Evaluate(isAcConnected, batteryPowerWatts, status, t0.AddSeconds(elapsedSeconds));

        var isBlockedStatus = status is GuardStatus.CalibrationActive
            or GuardStatus.LimitReachedPaused
            or GuardStatus.SailingHold
            or GuardStatus.ThermalPaused;

        if (!isAcConnected || isBlockedStatus || batteryPowerWatts >= -2.0)
        {
            Assert.Equal(UnderpoweredChargerStatus.Normal, first);
            Assert.Equal(UnderpoweredChargerStatus.Normal, second);
        }
        else if (elapsedSeconds < 120)
        {
            Assert.Equal(UnderpoweredChargerStatus.DrainingPending, first);
            Assert.Equal(UnderpoweredChargerStatus.DrainingPending, second);
        }
        else
        {
            Assert.Equal(UnderpoweredChargerStatus.DrainingPending, first);
            Assert.Equal(UnderpoweredChargerStatus.AlertTriggered, second);
        }
    }

    public static IEnumerable<object[]> LifespanEstimatorMatrix()
    {
        double[] healthValues = [55.0, 75.0, 80.0, 80.5, 85.0, 90.0, 95.0, 99.5, 100.0, 105.0];
        int[] cycleCounts = [0, 5, 14, 15, 40, 120, 250, 500, 1200];

        foreach (var health in healthValues)
        foreach (var cycles in cycleCounts)
        {
            yield return [health, cycles];
        }
    }

    [Theory]
    [MemberData(nameof(LifespanEstimatorMatrix))]
    public void BatteryLifespanEstimator_CombinatorialMatrix(double healthPercent, int cycleCount)
    {
        var estimate = BatteryLifespanEstimator.Estimate(healthPercent, cycleCount);
        var clamped = Math.Clamp(healthPercent, 0.0, 100.0);

        if (clamped <= 80.0)
        {
            Assert.True(estimate.AlreadyBelowThreshold);
            Assert.Equal(0, estimate.RemainingCyclesTo80);
            Assert.Equal(0, estimate.EstimatedMonthsTo80);
        }
        else if (cycleCount < 15)
        {
            Assert.False(estimate.AlreadyBelowThreshold);
            Assert.Null(estimate.RemainingCyclesTo80);
            Assert.Null(estimate.EstimatedMonthsTo80);
        }
        else
        {
            Assert.False(estimate.AlreadyBelowThreshold);
            Assert.NotNull(estimate.RemainingCyclesTo80);
            Assert.NotNull(estimate.EstimatedMonthsTo80);
            Assert.InRange(estimate.RemainingCyclesTo80!.Value, 1, 5000);
            Assert.True(estimate.EstimatedMonthsTo80!.Value >= 1);
        }
    }

    public static IEnumerable<object[]> HealthReportMatrix()
    {
        string[] models = ["", "ThinkPad X1", "ROG<script>alert(1)</script>", "XPS & \"Pro\""];
        bool[] languages = [false, true];
        int[] designCaps = [50000];
        int[] fullCaps = [38000, 45000, 50000];
        int[] cycles = [5, 150, 600];

        foreach (var model in models)
        foreach (var isId in languages)
        foreach (var designCap in designCaps)
        foreach (var fullCap in fullCaps)
        foreach (var cycle in cycles)
        {
            yield return [model, isId, designCap, fullCap, cycle];
        }
    }

    [Theory]
    [MemberData(nameof(HealthReportMatrix))]
    public void HealthReportFormatter_CombinatorialMatrix(
        string oemModel,
        bool isIndonesian,
        int designCap,
        int fullCap,
        int cycleCount)
    {
        var telemetry = BatteryTelemetry.Empty with
        {
            HasBattery = true,
            Percentage = 80,
            CycleCount = cycleCount,
            DesignCapacityMwh = designCap,
            FullChargeCapacityMwh = fullCap,
            TemperatureCelsius = 34.2,
            VoltageVolts = 11.9,
            OemVendor = "LENOVO"
        };
        var estimate = BatteryLifespanEstimator.Estimate(telemetry.HealthPercentage, cycleCount);

        var html = HealthReportFormatter.FormatPrintableHtml(
            oemModel,
            telemetry,
            estimate,
            isIndonesian,
            new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));

        Assert.StartsWith("<!DOCTYPE html>", html);
        Assert.Contains(isIndonesian ? "lang=\"id\"" : "lang=\"en\"", html);
        Assert.Contains("window.print()", html);
        Assert.DoesNotContain("<script>", html);
        if (string.IsNullOrWhiteSpace(oemModel))
            Assert.Contains("Windows PC", html);
    }

    public static IEnumerable<object[]> CliStatusMatrix()
    {
        bool[] hasBatteryStates = [false, true];
        int[] percentages = [25, 80, 100];
        GuardStatus[] statuses =
        [
            GuardStatus.Monitoring,
            GuardStatus.ChargingAllowed,
            GuardStatus.LimitReachedPaused,
            GuardStatus.SailingHold,
            GuardStatus.ThermalPaused,
            GuardStatus.TopUpOverride,
            GuardStatus.CalibrationActive
        ];
        int[] limits = [70, 80, 100];

        foreach (var hasBat in hasBatteryStates)
        foreach (var pct in percentages)
        foreach (var status in statuses)
        foreach (var limit in limits)
        {
            yield return [hasBat, pct, status, limit];
        }
    }

    [Theory]
    [MemberData(nameof(CliStatusMatrix))]
    public void CliStatusFormatter_CombinatorialMatrix(
        bool hasBattery,
        int percentage,
        GuardStatus guardStatus,
        int chargeLimitPercent)
    {
        var telemetry = hasBattery
            ? BatteryTelemetry.Empty with
            {
                HasBattery = true,
                Percentage = percentage,
                IsAcConnected = true,
                IsCharging = guardStatus == GuardStatus.ChargingAllowed,
                TemperatureCelsius = 35.44,
                PowerWatts = 24.567,
                DesignCapacityMwh = 60000,
                FullChargeCapacityMwh = 54000,
                CycleCount = 90
            }
            : BatteryTelemetry.NoBattery("Desktop", DateTimeOffset.UtcNow);

        var settings = AppSettings.Default with { ChargeLimitPercent = chargeLimitPercent };
        var lifespan = BatteryLifespanEstimator.Estimate(telemetry.HealthPercentage, telemetry.CycleCount);

        var json = CliStatusFormatter.FormatStatusJson(telemetry, settings, guardStatus, lifespan);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        Assert.Equal("3.0.1", root.GetProperty("version").GetString());
        Assert.Equal("25", root.GetProperty("build").GetString());
        Assert.Equal(hasBattery, root.GetProperty("hasBattery").GetBoolean());
        Assert.Equal(chargeLimitPercent, root.GetProperty("chargeLimitPercent").GetInt32());
        Assert.Equal(guardStatus.ToString(), root.GetProperty("guardStatus").GetString());
    }

    public static IEnumerable<object[]> AppSettingsRoundTripMatrix()
    {
        AppThemeMode[] themes =
        [
            AppThemeMode.ObsidianSlate,
            AppThemeMode.PaperLight,
            AppThemeMode.NordicMist,
            AppThemeMode.MidnightAmber
        ];
        AppLanguage[] languages = [AppLanguage.English, AppLanguage.Indonesian];
        TrayIconStyle[] trayStyles =
        [
            TrayIconStyle.Percentage,
            TrayIconStyle.Wattage,
            TrayIconStyle.Temperature,
            TrayIconStyle.Shield
        ];
        BatteryColorStyle[] colorStyles =
        [
            BatteryColorStyle.AdaptiveSpectrum,
            BatteryColorStyle.ThermalReactive,
            BatteryColorStyle.ThemeAccent
        ];

        foreach (var theme in themes)
        foreach (var lang in languages)
        foreach (var trayStyle in trayStyles)
        foreach (var colorStyle in colorStyles)
        {
            yield return [theme, lang, trayStyle, colorStyle];
        }
    }

    [Theory]
    [MemberData(nameof(AppSettingsRoundTripMatrix))]
    public void AppSettings_JsonSerializationRoundTrip_PreservesAllFields(
        AppThemeMode theme,
        AppLanguage language,
        TrayIconStyle trayStyle,
        BatteryColorStyle batteryColorStyle)
    {
        var original = AppSettings.Default with
        {
            ChargeLimitPercent = 75,
            IsLimitEnabled = false,
            IsSailingEnabled = false,
            SailingHysteresisPercent = 8,
            IsThermalGuardEnabled = true,
            MaxTemperatureCelsius = 41.5,
            Theme = theme,
            Language = language,
            TrayStyle = trayStyle,
            BatteryCellColorStyle = batteryColorStyle,
            AccentHex = "#06B6D4",
            CornerRadius = 14.0,
            HasCompletedOnboarding = true,
            UseCustomWallpaper = true,
            CustomWallpaperPath = @"C:\Users\Test\wallpaper.png",
            ManualDischarge = true,
            AutoDischarge = false,
            ClamshellDischarge = true,
            StopChargingOnSleep = true
        };

        var json = JsonSerializer.Serialize(original);
        var deserialized = JsonSerializer.Deserialize<AppSettings>(json);

        Assert.NotNull(deserialized);
        Assert.Equal(original.ChargeLimitPercent, deserialized!.ChargeLimitPercent);
        Assert.Equal(original.IsLimitEnabled, deserialized.IsLimitEnabled);
        Assert.Equal(original.Theme, deserialized.Theme);
        Assert.Equal(original.Language, deserialized.Language);
        Assert.Equal(original.TrayStyle, deserialized.TrayStyle);
        Assert.Equal(original.BatteryCellColorStyle, deserialized.BatteryCellColorStyle);
        Assert.Equal(original.AccentHex, deserialized.AccentHex);
        Assert.Equal(original.CornerRadius, deserialized.CornerRadius);
        Assert.Equal(original.CustomWallpaperPath, deserialized.CustomWallpaperPath);
        Assert.Equal(original.ManualDischarge, deserialized.ManualDischarge);
        Assert.Equal(original.ClamshellDischarge, deserialized.ClamshellDischarge);
        Assert.Equal(original.StopChargingOnSleep, deserialized.StopChargingOnSleep);
        Assert.Equal(original.Schedules.Count, deserialized.Schedules.Count);
        Assert.Equal(original.ProcessProfiles?.Count, deserialized.ProcessProfiles?.Count);
    }
}
