using System.Management;
using Microsoft.Win32;
using VoltGuard.Domain;

namespace VoltGuard.Infrastructure;

public sealed class OemChargeLimitAdapter
{
    public string DetectManufacturer()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT Manufacturer FROM Win32_ComputerSystem");
            foreach (ManagementObject obj in searcher.Get())
            {
                var raw = obj["Manufacturer"]?.ToString()?.Trim();
                if (!string.IsNullOrWhiteSpace(raw)) return raw;
            }
        }
        catch { }
        return "Generic Windows PC";
    }

    public (ChargeControlMode Mode, bool Applied, string DiagnosticNote) TryApplyHardwareLimit(int limitPercent, bool enabled)
    {
        var vendor = DetectManufacturer();
        var target = enabled ? Math.Clamp(limitPercent, 50, 100) : 100;

        if (vendor.Contains("LENOVO", StringComparison.OrdinalIgnoreCase))
        {
            if (TryApplyLenovoThreshold(target))
                return (ChargeControlMode.OemHardwareLimit, true, $"Lenovo ACPI threshold set to {target}%");
        }
        else if (vendor.Contains("ASUS", StringComparison.OrdinalIgnoreCase))
        {
            if (TryApplyAsusLimit(target))
                return (ChargeControlMode.OemHardwareLimit, true, $"ASUS battery care limit set to {target}%");
        }

        return (
            ChargeControlMode.UniversalPowerGuard,
            false,
            $"Universal Power Guard active ({vendor}). Alerts, thermal cutoff & power plan guard active."
        );
    }

    private static bool TryApplyLenovoThreshold(int targetPercent)
    {
        try
        {
            // Standard Lenovo Vantage / PowerMgr registry preference used by Lenovo Battery Gauge
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Lenovo\PWRMGRV\Data", writable: true);
            if (key is null) return false;
            key.SetValue("ChargeStartControl", Math.Max(40, targetPercent - 5), RegistryValueKind.DWord);
            key.SetValue("ChargeStopControl", targetPercent, RegistryValueKind.DWord);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryApplyAsusLimit(int targetPercent)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\ASUS\ASUS System Control Interface\AsusBatteryHealthCharging", writable: true);
            if (key is null) return false;
            key.SetValue("ChargeLimit", targetPercent, RegistryValueKind.DWord);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
