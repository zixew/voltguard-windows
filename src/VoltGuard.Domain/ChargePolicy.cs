namespace VoltGuard.Domain;

public sealed record ScheduleRule(
    Guid Id,
    string Name,
    DayOfWeek[] Days,
    TimeOnly TriggerTime,
    int TargetLimitPercent,
    bool StartCalibration = false,
    bool IsEnabled = true
);

public sealed record ProcessProfileRule(
    Guid Id,
    string ProcessName,
    string PowerPlanName,
    double MaxTempCelsius,
    int? TargetLimitPercent = null,
    bool IsEnabled = true
)
{
    public static ProcessProfileRule? FindMatchingRule(
        IEnumerable<ProcessProfileRule> rules,
        IEnumerable<string> runningProcessNames)
    {
        var running = new HashSet<string>(
            runningProcessNames.Select(n => Path.GetFileNameWithoutExtension(n).Trim()),
            StringComparer.OrdinalIgnoreCase);

        foreach (var rule in rules)
        {
            if (!rule.IsEnabled || string.IsNullOrWhiteSpace(rule.ProcessName)) continue;
            var target = Path.GetFileNameWithoutExtension(rule.ProcessName).Trim();
            if (running.Contains(target))
                return rule;
        }
        return null;
    }
}

public enum CoachActionKind
{
    None,
    RunCalibration,
    ApplyBalancedLimit,
    CoolDownTip
}

public sealed record BatteryHealthCoachAdvice(
    CoachActionKind Action,
    double HealthPercent,
    int CycleCount
);

public static class BatteryHealthCoachEvaluator
{
    public static BatteryHealthCoachAdvice Evaluate(
        BatteryTelemetry telemetry,
        int limitPercent,
        double maxTempCelsius,
        bool hasRecentCalibration)
    {
        if (telemetry.HasBattery && telemetry.TemperatureCelsius >= maxTempCelsius && telemetry.TemperatureCelsius > 0)
            return new BatteryHealthCoachAdvice(CoachActionKind.CoolDownTip, telemetry.HealthPercentage, telemetry.CycleCount);
        if (limitPercent > 85)
            return new BatteryHealthCoachAdvice(CoachActionKind.ApplyBalancedLimit, telemetry.HealthPercentage, telemetry.CycleCount);
        if (!hasRecentCalibration && telemetry.CycleCount >= 80)
            return new BatteryHealthCoachAdvice(CoachActionKind.RunCalibration, telemetry.HealthPercentage, telemetry.CycleCount);
        return new BatteryHealthCoachAdvice(CoachActionKind.None, telemetry.HealthPercentage, telemetry.CycleCount);
    }
}

public sealed record ChargePolicy(
    int ChargeLimitPercent,
    bool IsLimitEnabled,
    bool IsSailingEnabled,
    int SailingHysteresisPercent,
    bool IsThermalGuardEnabled,
    double MaxTemperatureCelsius,
    bool TopUpTo100Active
)
{
    public static ChargePolicy Default { get; } = new(
        ChargeLimitPercent: 80,
        IsLimitEnabled: true,
        IsSailingEnabled: true,
        SailingHysteresisPercent: 5,
        IsThermalGuardEnabled: true,
        MaxTemperatureCelsius: 38.0,
        TopUpTo100Active: false
    );

    public int EffectiveTargetLimit => TopUpTo100Active ? 100 : Math.Clamp(ChargeLimitPercent, 50, 100);

    public int SailingFloorPercent => Math.Max(40, EffectiveTargetLimit - Math.Clamp(SailingHysteresisPercent, 2, 15));

    public GuardStatus EvaluateStatus(
        BatteryTelemetry telemetry,
        bool isSailingHolding,
        CalibrationStage calibrationStage,
        bool supportsHardwareChargeLimit = true)
    {
        if (!telemetry.HasBattery)
            return GuardStatus.Monitoring;

        if (calibrationStage is not CalibrationStage.Idle and not CalibrationStage.Completed)
            return GuardStatus.CalibrationActive;

        if (!IsLimitEnabled)
            return GuardStatus.Monitoring;

        if (IsThermalGuardEnabled && telemetry.TemperatureCelsius >= MaxTemperatureCelsius && telemetry.TemperatureCelsius > 0)
            return GuardStatus.ThermalPaused;

        if (TopUpTo100Active)
            return telemetry.Percentage >= 100 ? GuardStatus.LimitReachedPaused : GuardStatus.TopUpOverride;

        if (!telemetry.IsAcConnected)
            return GuardStatus.Monitoring;

        if (telemetry.Percentage >= EffectiveTargetLimit)
            return GuardStatus.LimitReachedPaused;

        if (supportsHardwareChargeLimit && IsSailingEnabled && isSailingHolding && telemetry.Percentage > SailingFloorPercent)
            return GuardStatus.SailingHold;

        return GuardStatus.ChargingAllowed;
    }

    public static ScheduleRule? FindDueRule(IEnumerable<ScheduleRule> rules, DateTime nowLocal, TimeSpan tolerance)
    {
        var currentDay = nowLocal.DayOfWeek;
        var currentTime = TimeOnly.FromDateTime(nowLocal);
        var fullDay = TimeSpan.FromHours(24);

        foreach (var rule in rules)
        {
            if (!rule.IsEnabled) continue;
            if (!rule.Days.Contains(currentDay)) continue;

            var delta = (currentTime.ToTimeSpan() - rule.TriggerTime.ToTimeSpan()).Duration();
            if (delta > TimeSpan.FromHours(12))
                delta = fullDay - delta;

            if (delta <= tolerance)
                return rule;
        }
        return null;
    }
}

public enum CoachActionKind
{
    None,
    RunCalibration,
    ApplyBalancedLimit,
    CoolDownTip
}

public sealed record BatteryHealthCoachAdvice(
    CoachActionKind Action,
    double HealthPercent,
    int CycleCount
);

public static class BatteryHealthCoachEvaluator
{
    public static BatteryHealthCoachAdvice Evaluate(
        BatteryTelemetry telemetry,
        int limitPercent,
        double maxTempCelsius,
        bool hasRecentCalibration)
    {
        if (telemetry.HasBattery && telemetry.TemperatureCelsius >= maxTempCelsius && telemetry.TemperatureCelsius > 0)
            return new BatteryHealthCoachAdvice(CoachActionKind.CoolDownTip, telemetry.HealthPercentage, telemetry.CycleCount);
        if (limitPercent > 85)
            return new BatteryHealthCoachAdvice(CoachActionKind.ApplyBalancedLimit, telemetry.HealthPercentage, telemetry.CycleCount);
        if (!hasRecentCalibration && telemetry.CycleCount >= 80)
            return new BatteryHealthCoachAdvice(CoachActionKind.RunCalibration, telemetry.HealthPercentage, telemetry.CycleCount);
        return new BatteryHealthCoachAdvice(CoachActionKind.None, telemetry.HealthPercentage, telemetry.CycleCount);
    }
}
