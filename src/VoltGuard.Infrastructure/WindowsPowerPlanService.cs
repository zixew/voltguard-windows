using System.Diagnostics;

namespace VoltGuard.Infrastructure;

public sealed class WindowsPowerPlanService
{
    public const string BalancedGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";
    public const string PowerSaverGuid = "a1841308-3541-4fab-bc81-f71556f20b4a";
    public const string HighPerformanceGuid = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";

    private string? _originalPlanGuid;

    public string? GetActivePlanGuid()
    {
        try
        {
            var output = RunPowerCfg("/getactivescheme");
            var idx = output.IndexOf("GUID:", StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return null;
            var parts = output[(idx + 5)..].Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length > 0 ? parts[0].Trim() : null;
        }
        catch
        {
            return null;
        }
    }

    public void CaptureInitialPlan()
    {
        _originalPlanGuid ??= GetActivePlanGuid();
    }

    public void SetPowerPlan(string planGuid)
    {
        try
        {
            RunPowerCfg($"/setactive {planGuid}");
        }
        catch { }
    }

    public void RestoreInitialPlan()
    {
        if (!string.IsNullOrWhiteSpace(_originalPlanGuid))
            SetPowerPlan(_originalPlanGuid);
    }

    private static string RunPowerCfg(string arguments)
    {
        using var proc = Process.Start(new ProcessStartInfo
        {
            FileName = "powercfg.exe",
            Arguments = arguments,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            CreateNoWindow = true
        });
        if (proc is null) return string.Empty;
        var text = proc.StandardOutput.ReadToEnd();
        proc.WaitForExit(1500);
        return text;
    }
}
