using System.Management;
using System.Security;
using Microsoft.Win32;
using VoltGuard.Domain;

namespace VoltGuard.Infrastructure;

public enum OemVendorFamily
{
    Generic,
    Lenovo,
    Asus,
    Dell,
    Hp,
    Msi,
    Acer,
    MicrosoftSurface
}

public sealed class OemChargeLimitAdapter
{
    private string? _cachedManufacturer;

    public string DetectManufacturer()
    {
        if (!string.IsNullOrWhiteSpace(_cachedManufacturer))
            return _cachedManufacturer;

        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT Manufacturer FROM Win32_ComputerSystem");
            using var results = searcher.Get();
            foreach (ManagementObject obj in results)
            {
                using (obj)
                {
                    var raw = obj["Manufacturer"]?.ToString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(raw))
                    {
                        _cachedManufacturer = raw;
                        return raw;
                    }
                }
            }
        }
        catch { }

        _cachedManufacturer = "Generic Windows PC";
        return _cachedManufacturer;
    }

    public static OemVendorFamily ClassifyVendor(string? manufacturer)
    {
        if (string.IsNullOrWhiteSpace(manufacturer))
            return OemVendorFamily.Generic;

        if (manufacturer.Contains("LENOVO", StringComparison.OrdinalIgnoreCase))
            return OemVendorFamily.Lenovo;
        if (manufacturer.Contains("ASUS", StringComparison.OrdinalIgnoreCase))
            return OemVendorFamily.Asus;
        if (manufacturer.Contains("DELL", StringComparison.OrdinalIgnoreCase))
            return OemVendorFamily.Dell;
        if (manufacturer.Contains("HP", StringComparison.OrdinalIgnoreCase) ||
            manufacturer.Contains("HEWLETT-PACKARD", StringComparison.OrdinalIgnoreCase))
            return OemVendorFamily.Hp;
        if (manufacturer.Contains("MSI", StringComparison.OrdinalIgnoreCase) ||
            manufacturer.Contains("MICRO-STAR", StringComparison.OrdinalIgnoreCase))
            return OemVendorFamily.Msi;
        if (manufacturer.Contains("ACER", StringComparison.OrdinalIgnoreCase))
            return OemVendorFamily.Acer;
        if (manufacturer.Contains("MICROSOFT", StringComparison.OrdinalIgnoreCase))
            return OemVendorFamily.MicrosoftSurface;

        return OemVendorFamily.Generic;
    }

    public (ChargeControlMode Mode, bool Applied, string DiagnosticNote) TryApplyHardwareLimit(int limitPercent, bool enabled)
    {
        var vendor = DetectManufacturer();
        var family = ClassifyVendor(vendor);
        var target = enabled ? Math.Clamp(limitPercent, 50, 100) : 100;
        var accessDenied = false;

        switch (family)
        {
            case OemVendorFamily.Lenovo:
                if (TrySetRegistryDword(@"SOFTWARE\Lenovo\PWRMGRV\Data", "ChargeStartControl", Math.Max(40, target - 5), out var lenovoDenied) &&
                    TrySetRegistryDword(@"SOFTWARE\Lenovo\PWRMGRV\Data", "ChargeStopControl", target, out _))
                {
                    return (ChargeControlMode.OemHardwareLimit, true, $"Lenovo threshold set to {target}%");
                }
                accessDenied |= lenovoDenied;
                break;

            case OemVendorFamily.Asus:
                if (TrySetRegistryDword(@"SOFTWARE\ASUS\ASUS System Control Interface\AsusBatteryHealthCharging", "ChargeLimit", target, out var asusDenied))
                    return (ChargeControlMode.OemHardwareLimit, true, $"ASUS battery care limit set to {target}%");
                accessDenied |= asusDenied;
                break;
        }

        if (accessDenied)
        {
            return (
                ChargeControlMode.UniversalPowerGuard,
                false,
                $"Universal Power Guard active ({vendor}). Run as Administrator for OEM firmware threshold control."
            );
        }

        return (
            ChargeControlMode.UniversalPowerGuard,
            false,
            $"Universal Power Guard active ({vendor}). Tray alerts, thermal cutoff & power plan guard active."
        );
    }

    private static bool TrySetRegistryDword(string subKeyPath, string name, int value, out bool accessDenied)
    {
        accessDenied = false;
        try
        {
            using var hklm64 = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = hklm64.OpenSubKey(subKeyPath, writable: true);
            if (key is null) return false;
            key.SetValue(name, value, RegistryValueKind.DWord);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException)
        {
            accessDenied = true;
            return false;
        }
        catch
        {
            return false;
        }
    }
}
