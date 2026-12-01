using System.Text.Json;

namespace VoltGuard.Domain;

public sealed record CliStatusSnapshot(
    string Version,
    string Build,
    bool HasBattery,
    int Percentage,
    bool IsAcConnected,
    bool IsCharging,
    double HealthPercent,
    int CycleCount,
    double TemperatureCelsius,
    double PowerWatts,
    int ChargeLimitPercent,
    bool IsLimitEnabled,
    string GuardStatus,
    int? RemainingCyclesTo80,
    int? EstimatedMonthsTo80
);

public static class CliStatusFormatter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static string FormatStatusJson(
        BatteryTelemetry telemetry,
        AppSettings settings,
        GuardStatus guardStatus,
        BatteryLifespanEstimate lifespan)
    {
        var snapshot = new CliStatusSnapshot(
            Version: VoltGuardReleaseInfo.CurrentVersion,
            Build: VoltGuardReleaseInfo.CurrentBuild,
            HasBattery: telemetry.HasBattery,
            Percentage: telemetry.Percentage,
            IsAcConnected: telemetry.IsAcConnected,
            IsCharging: telemetry.IsCharging,
            HealthPercent: telemetry.HealthPercentage,
            CycleCount: telemetry.CycleCount,
            TemperatureCelsius: Math.Round(telemetry.TemperatureCelsius, 1),
            PowerWatts: Math.Round(telemetry.PowerWatts, 2),
            ChargeLimitPercent: settings.ChargeLimitPercent,
            IsLimitEnabled: settings.IsLimitEnabled,
            GuardStatus: guardStatus.ToString(),
            RemainingCyclesTo80: lifespan.RemainingCyclesTo80,
            EstimatedMonthsTo80: lifespan.EstimatedMonthsTo80
        );
        return JsonSerializer.Serialize(snapshot, JsonOptions);
    }
}
