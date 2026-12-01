namespace VoltGuard.Domain;

public enum ChargeControlMode
{
    UniversalPowerGuard,
    OemHardwareLimit
}

public enum GuardStatus
{
    Monitoring,
    ChargingAllowed,
    LimitReachedPaused,
    SailingHold,
    ThermalPaused,
    TopUpOverride,
    CalibrationActive
}

public sealed record HardwareCapabilities(
    bool SupportsHardwareChargeLimit,
    string OemModel,
    string GuidanceMessage
)
{
    public static HardwareCapabilities UniversalDefault { get; } = new(
        SupportsHardwareChargeLimit: false,
        OemModel: "Windows PC",
        GuidanceMessage: "Windows 10/11 does not expose a universal hardware charge-cut API. Thermal Power Guard, Unplug Alerts, Energy Monitor, and Calibration remain active."
    );
}

public sealed record BatteryTelemetry(
    int Percentage,
    bool HasBattery,
    bool IsAcConnected,
    bool IsCharging,
    double PowerWatts,
    double VoltageVolts,
    double TemperatureCelsius,
    int DesignCapacityMwh,
    int FullChargeCapacityMwh,
    int RemainingCapacityMwh,
    int CycleCount,
    int EstimatedMinutesRemaining,
    string OemVendor,
    ChargeControlMode ControlMode,
    bool OemLimitApplied,
    DateTimeOffset SampledAt
)
{
    public static double SanitizeDouble(double value, double fallback = 0.0)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            return fallback;
        return value == 0.0 ? 0.0 : value;
    }

    public double HealthPercentage => DesignCapacityMwh > 0 && FullChargeCapacityMwh >= 0
        ? Math.Clamp(SanitizeDouble(Math.Round((double)FullChargeCapacityMwh / DesignCapacityMwh * 100.0, 1), 100.0), 0.0, 100.0)
        : 100.0;

    public double WearPercentage => SanitizeDouble(Math.Round(100.0 - HealthPercentage, 1));

    public BatteryTelemetry Sanitized() => this with
    {
        PowerWatts = SanitizeDouble(PowerWatts),
        VoltageVolts = SanitizeDouble(VoltageVolts),
        TemperatureCelsius = SanitizeDouble(TemperatureCelsius)
    };

    public static BatteryTelemetry Empty { get; } = new(
        Percentage: 0,
        HasBattery: true,
        IsAcConnected: false,
        IsCharging: false,
        PowerWatts: 0,
        VoltageVolts: 0,
        TemperatureCelsius: 0,
        DesignCapacityMwh: 0,
        FullChargeCapacityMwh: 0,
        RemainingCapacityMwh: 0,
        CycleCount: 0,
        EstimatedMinutesRemaining: 0,
        OemVendor: "Unknown",
        ControlMode: ChargeControlMode.UniversalPowerGuard,
        OemLimitApplied: false,
        SampledAt: DateTimeOffset.UtcNow
    );

    public static BatteryTelemetry NoBattery(string oemVendor, DateTimeOffset sampledAt) => new(
        Percentage: 0,
        HasBattery: false,
        IsAcConnected: true,
        IsCharging: false,
        PowerWatts: 0,
        VoltageVolts: 0,
        TemperatureCelsius: 0,
        DesignCapacityMwh: 0,
        FullChargeCapacityMwh: 0,
        RemainingCapacityMwh: 0,
        CycleCount: 0,
        EstimatedMinutesRemaining: 0,
        OemVendor: oemVendor,
        ControlMode: ChargeControlMode.UniversalPowerGuard,
        OemLimitApplied: false,
        SampledAt: sampledAt
    );
}
