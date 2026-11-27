using System.Runtime.InteropServices;

namespace VoltGuard.Infrastructure;

public sealed class WindowsPowerPlanService
{
    public const string BalancedGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";
    public const string PowerSaverGuid = "a1841308-3541-4fab-bc81-f71556f20b4a";
    public const string HighPerformanceGuid = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";

    [DllImport("powrprof.dll")]
    private static extern uint PowerGetActiveScheme(IntPtr userRootPowerKey, out IntPtr activePolicyGuid);

    [DllImport("powrprof.dll")]
    private static extern uint PowerSetActiveScheme(IntPtr userRootPowerKey, ref Guid schemeGuid);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr hMem);

    private Guid? _originalPlanGuid;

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

            // Modern Standby (S0ix) laptops may omit PowerSaverGuid; fall back to Balanced
            if (string.Equals(planGuid, PowerSaverGuid, StringComparison.OrdinalIgnoreCase) &&
                Guid.TryParse(BalancedGuid, out var balanced))
            {
                return PowerSetActiveScheme(IntPtr.Zero, ref balanced) == 0;
            }
            return false;
        }
        catch
        {
            return false;
        }
    }

    public void RestoreInitialPlan()
    {
        if (_originalPlanGuid.HasValue)
            SetPowerPlan(_originalPlanGuid.Value.ToString("D"));
    }
}
