using System.Runtime.InteropServices;

namespace VoltGuard.Infrastructure;

public sealed class WindowsPowerPlanService
{
    public const string BalancedGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";
    public const string PowerSaverGuid = "a1841308-3541-4fab-bc81-f71556f20b4a";
    public const string HighPerformanceGuid = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";

    // Windows 10/11 Power Mode Overlay GUIDs (Better Battery / Balanced / Best Performance)
    private static readonly Guid BetterBatteryOverlay = Guid.Parse("961cc777-2547-4f9d-8174-7d86181b8a7a");
    private static readonly Guid BalancedOverlay = Guid.Parse("00000000-0000-0000-0000-000000000000");

    [DllImport("powrprof.dll")]
    private static extern uint PowerGetActiveScheme(IntPtr userRootPowerKey, out IntPtr activePolicyGuid);

    [DllImport("powrprof.dll")]
    private static extern uint PowerSetActiveScheme(IntPtr userRootPowerKey, ref Guid schemeGuid);

    [DllImport("powrprof.dll")]
    private static extern uint PowerSetActiveOverlayScheme(Guid overlaySchemeGuid);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr hMem);

    private Guid? _originalPlanGuid;
    private bool _thermalOrDischargeEnforced;

    public string? GetActivePlanGuid()
    {
        try
        {
            if (PowerGetActiveScheme(IntPtr.Zero, out var ptr) != 0 || ptr == IntPtr.Zero)
                return null;

            try
            {
                var guid = Marshal.PtrToStructure<Guid>(ptr);
                return guid.ToString("D");
            }
            finally
            {
                LocalFree(ptr);
            }
        }
        catch
        {
            return null;
        }
    }

    public void CaptureInitialPlan()
    {
        if (_originalPlanGuid.HasValue) return;
        var current = GetActivePlanGuid();
        if (Guid.TryParse(current, out var parsed))
            _originalPlanGuid = parsed;
    }

    public bool SetPowerPlan(string planGuid)
    {
        if (!Guid.TryParse(planGuid, out var guid))
            return false;

        try
        {
            var result = PowerSetActiveScheme(IntPtr.Zero, ref guid);
            if (result == 0) return true;

            if (string.Equals(planGuid, PowerSaverGuid, StringComparison.OrdinalIgnoreCase))
            {
                TrySetOverlay(BetterBatteryOverlay);
                if (Guid.TryParse(BalancedGuid, out var balanced))
                    return PowerSetActiveScheme(IntPtr.Zero, ref balanced) == 0;
            }
            return false;
        }
        catch
        {
            return false;
        }
    }

    public void EnforceThermalOrDischargeProtection()
    {
        if (_thermalOrDischargeEnforced) return;
        CaptureInitialPlan();
        _thermalOrDischargeEnforced = true;
        TrySetOverlay(BetterBatteryOverlay);
        SetPowerPlan(PowerSaverGuid);
    }

    public void ReleaseThermalOrDischargeProtection()
    {
        if (!_thermalOrDischargeEnforced) return;
        _thermalOrDischargeEnforced = false;
        TrySetOverlay(BalancedOverlay);
        RestoreInitialPlan();
    }

    public void RestoreInitialPlan()
    {
        if (_originalPlanGuid.HasValue)
            SetPowerPlan(_originalPlanGuid.Value.ToString("D"));
    }

    private static void TrySetOverlay(Guid overlayGuid)
    {
        try { _ = PowerSetActiveOverlayScheme(overlayGuid); }
        catch { }
    }
}
