using VoltGuard.Domain;

namespace VoltGuard.Infrastructure;

public sealed record HardwareApplyOutcome(
    ChargeControlMode ControlMode,
    bool OemLimitApplied,
    HardwareCapabilities Capabilities);

public sealed class HardwarePolicyCoordinator : IDisposable
{
    private readonly OemChargeLimitAdapter _oemAdapter;
    private readonly WindowsPowerPlanService _powerPlanService;
    private readonly SemaphoreSlim _hardwareApplyLock = new(1, 1);
    private bool _disposed;

    public HardwarePolicyCoordinator(
        OemChargeLimitAdapter oemAdapter,
        WindowsPowerPlanService powerPlanService)
    {
        _oemAdapter = oemAdapter;
        _powerPlanService = powerPlanService;
    }

    public async Task<HardwareApplyOutcome?> ApplyLimitAsync(
        AppSettings settings,
        bool topUpActive,
        bool isSailingHolding,
        CancellationToken ct = default)
    {
        if (_disposed) return null;
        await _hardwareApplyLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_disposed) return null;
            var policy = settings.ToPolicy(topUpActive);
            var forceSailingCutoff = settings.IsLimitEnabled && settings.IsSailingEnabled && isSailingHolding && !topUpActive;
            var effective = topUpActive
                ? 100
                : forceSailingCutoff
                    ? policy.SailingFloorPercent
                    : settings.ChargeLimitPercent;

            var (mode, applied, caps) = await Task.Run(() =>
                _oemAdapter.TryApplyHardwareLimit(effective, settings.IsLimitEnabled, forceSailingCutoff), ct)
                .ConfigureAwait(false);

            return new HardwareApplyOutcome(mode, applied, caps);
        }
        finally
        {
            _hardwareApplyLock.Release();
        }
    }

    public static bool ComputeSailingHoldState(
        BatteryTelemetry telemetry,
        AppSettings settings,
        ChargePolicy policy,
        bool currentSailingHolding)
    {
        if (!telemetry.HasBattery || !settings.IsSailingEnabled)
            return false;

        if (telemetry.Percentage >= policy.EffectiveTargetLimit)
            return true;
        if (telemetry.Percentage <= policy.SailingFloorPercent)
            return false;

        return currentSailingHolding;
    }

    public GuardStatus EvaluateAndSyncPowerPlan(
        BatteryTelemetry telemetry,
        ChargePolicy policy,
        bool isSailingHolding,
        CalibrationStage calibrationStage,
        bool supportsHardwareChargeLimit)
    {
        var guardStatus = policy.EvaluateStatus(telemetry, isSailingHolding, calibrationStage, supportsHardwareChargeLimit);
        if (guardStatus == GuardStatus.ThermalPaused)
            _powerPlanService.EnforceThermalOrDischargeProtection();
        else
            _powerPlanService.ReleaseThermalOrDischargeProtection();
        return guardStatus;
    }

    public void RestoreOnQuit(AppSettings settings)
    {
        if (settings.RestoreOnQuit)
        {
            _oemAdapter.TryApplyHardwareLimit(100, false);
            _powerPlanService.RestoreInitialPlan();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _hardwareApplyLock.Dispose();
    }
}
