using System.Text.Json;
using System.Text.Json.Serialization;
using VoltGuard.Domain;
using Xunit;

namespace VoltGuard.Domain.Tests;

public class Wave1RemediationTests
{
    [Fact]
    public void AppSettings_LegacyJsonMissingBools_DefaultsGuardAndNotificationsToTrue()
    {
        const string legacyJson = """
            {
              "ChargeLimitPercent": 75,
              "Theme": "NordicMist",
              "Language": "Indonesian"
            }
            """;

        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            Converters = { new JsonStringEnumConverter(allowIntegerValues: true) }
        };

        var loaded = JsonSerializer.Deserialize<AppSettings>(legacyJson, options);

        Assert.NotNull(loaded);
        Assert.Equal(75, loaded!.ChargeLimitPercent);
        Assert.Equal(AppThemeMode.NordicMist, loaded.Theme);
        Assert.Equal(AppLanguage.Indonesian, loaded.Language);
        Assert.True(loaded.IsLimitEnabled);
        Assert.True(loaded.IsSailingEnabled);
        Assert.True(loaded.IsThermalGuardEnabled);
        Assert.True(loaded.EnableTrayNotifications);
        Assert.True(loaded.AutoCheckUpdates);
        Assert.True(loaded.EnableSoundAlerts);
    }

    [Fact]
    public void FindDueRule_NullDaysArray_DoesNotThrow()
    {
        var ruleWithNullDays = new ScheduleRule(
            Id: Guid.NewGuid(),
            Name: "Legacy Rule",
            Days: null!,
            TriggerTime: new TimeOnly(9, 0),
            TargetLimitPercent: 80,
            StartCalibration: false,
            IsEnabled: true
        );

        var due = ChargePolicy.FindDueRule(
            [ruleWithNullDays],
            new DateTime(2026, 12, 1, 9, 0, 0),
            TimeSpan.FromMinutes(1));

        Assert.Null(due);
    }

    [Theory]
    [InlineData(-0.0, 0.0)]
    [InlineData(double.NaN, 0.0)]
    [InlineData(double.PositiveInfinity, 0.0)]
    [InlineData(double.NegativeInfinity, 0.0)]
    public void TelemetrySanitize_HandlesNegativeZeroNaNAndInfinity(double raw, double expected)
    {
        var sanitized = BatteryTelemetry.SanitizeDouble(raw);
        Assert.Equal(expected, sanitized);
        Assert.False(double.IsNegative(sanitized));
        Assert.False(double.IsNaN(sanitized));
        Assert.False(double.IsInfinity(sanitized));

        var telemetry = (BatteryTelemetry.Empty with
        {
            PowerWatts = raw,
            VoltageVolts = raw,
            TemperatureCelsius = raw
        }).Sanitized();

        Assert.Equal(expected, telemetry.PowerWatts);
        Assert.Equal(expected, telemetry.VoltageVolts);
        Assert.Equal(expected, telemetry.TemperatureCelsius);
    }

    [Fact]
    public void LifespanEstimator_NaNAndInfinity_DoesNotPropagateNaN()
    {
        var nanEstimate = BatteryLifespanEstimator.Estimate(double.NaN, 100);
        Assert.False(nanEstimate.AlreadyBelowThreshold);
        Assert.Null(nanEstimate.RemainingCyclesTo80);

        var infEstimate = BatteryLifespanEstimator.Estimate(double.PositiveInfinity, 100);
        Assert.False(infEstimate.AlreadyBelowThreshold);
        Assert.Null(infEstimate.RemainingCyclesTo80);
    }
}
