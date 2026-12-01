namespace VoltGuard.Domain;

public enum BatteryProfileTier
{
    Travel,
    Balanced,
    DeskDocked,
    MaxLifespan
}

public sealed record ProfilePresetSpec(
    BatteryProfileTier Tier,
    int LimitPercent,
    bool SailingEnabled,
    double MaxTemperatureCelsius
);

public static class ProfileRecommendationService
{
    public static ProfilePresetSpec GetSpec(BatteryProfileTier tier, bool supportsHardwareLimit) => tier switch
    {
        BatteryProfileTier.Travel => new(tier, 100, false, 44.0),
        BatteryProfileTier.Balanced => new(tier, 80, supportsHardwareLimit, 42.0),
        BatteryProfileTier.DeskDocked => new(tier, 75, supportsHardwareLimit, 41.0),
        BatteryProfileTier.MaxLifespan => new(tier, 60, supportsHardwareLimit, 40.0),
        _ => new(BatteryProfileTier.Balanced, 80, supportsHardwareLimit, 42.0)
    };

    public static BatteryProfileTier RecommendTier(BatteryTelemetry telemetry)
    {
        if (telemetry.IsAcConnected && telemetry.TemperatureCelsius >= 42.0)
            return BatteryProfileTier.MaxLifespan;
        if (!telemetry.IsAcConnected && telemetry.Percentage <= 35)
            return BatteryProfileTier.Travel;
        if (telemetry.IsAcConnected && telemetry.Percentage >= 75)
            return BatteryProfileTier.DeskDocked;
        return BatteryProfileTier.Balanced;
    }

    public static ChargePolicy ApplyTier(ChargePolicy current, BatteryProfileTier tier, bool supportsHardwareLimit)
    {
        var spec = GetSpec(tier, supportsHardwareLimit);
        return current with
        {
            ChargeLimitPercent = spec.LimitPercent,
            IsLimitEnabled = true,
            IsSailingEnabled = spec.SailingEnabled,
            MaxTemperatureCelsius = spec.MaxTemperatureCelsius,
            TopUpTo100Active = false
        };
    }
}
