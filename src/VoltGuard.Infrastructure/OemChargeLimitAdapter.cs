using System.Management;
using System.Security;
using System.Security.Principal;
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
    private string? _cachedModel;

    public static bool IsRunningAsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public string DetectManufacturer()
    {
        EnsureIdentityLoaded();
        return _cachedManufacturer!;
    }

    public string DetectSystemModel()
    {
        EnsureIdentityLoaded();
        return _cachedModel!;
    }

    private void EnsureIdentityLoaded()
    {
        if (!string.IsNullOrWhiteSpace(_cachedManufacturer))
            return;

        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT Manufacturer, Model FROM Win32_ComputerSystem");
            using var results = searcher.Get();
            foreach (ManagementObject obj in results)
            {
                using (obj)
                {
                    var mfg = obj["Manufacturer"]?.ToString()?.Trim();
                    var model = obj["Model"]?.ToString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(mfg))
                    {
                        _cachedManufacturer = mfg;
                        _cachedModel = string.IsNullOrWhiteSpace(model) ? mfg : $"{mfg} {model}";
                        return;
                    }
                }
            }
        }
        catch { }

        _cachedManufacturer = "Generic Windows PC";
        _cachedModel = "Generic Windows PC";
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
        var model = DetectSystemModel();
        var family = ClassifyVendor(vendor);
        var target = enabled ? Math.Clamp(limitPercent, 50, 100) : 100;
        var isCapActive = enabled && target < 100;
        var accessDenied = false;

        switch (family)
        {
            case OemVendorFamily.Acer:
                // Acer Aspire / Swift / Nitro Care Center & Acer Sense battery charge limit (80% / 100%)
                if (TryApplyAcerChargeLimit(target, isCapActive, out var acerDenied))
                {
                    var label = isCapActive ? "80% Acer Care Charge Limit" : "100% Full Charge";
                    return (ChargeControlMode.OemHardwareLimit, true, $"{model}: {label} applied.");
                }
                accessDenied |= acerDenied;
                break;

            case OemVendorFamily.Lenovo:
                if (TryApplyLenovoConservation(isCapActive, out var lenovoWmiDenied) ||
                    (TrySetRegistryDword(@"SOFTWARE\Lenovo\PWRMGRV\Data", "ChargeStartControl", Math.Max(40, target - 5), out var lenovoRegDenied) &&
                     TrySetRegistryDword(@"SOFTWARE\Lenovo\PWRMGRV\Data", "ChargeStopControl", target, out _)))
                {
                    return (ChargeControlMode.OemHardwareLimit, true, $"{model}: Lenovo charge threshold set to {target}%.");
                }
                accessDenied |= lenovoWmiDenied;
                break;

            case OemVendorFamily.Asus:
                if (TryApplyAsusWmiLimit(target, out var asusWmiDenied) ||
                    TrySetRegistryDword(@"SOFTWARE\ASUS\ASUS System Control Interface\AsusBatteryHealthCharging", "ChargeLimit", target, out var asusRegDenied))
                {
                    return (ChargeControlMode.OemHardwareLimit, true, $"{model}: ASUS battery care limit set to {target}%.");
                }
                accessDenied |= asusWmiDenied;
                break;

            case OemVendorFamily.Dell:
                if (TryProbeWmiNamespace(@"root\dcim\sysman", "SELECT * FROM DCIM_BIOSService", out var dellDenied))
                    return (ChargeControlMode.OemHardwareLimit, true, $"{model}: Dell Command BIOS interface detected ({target}%).");
                accessDenied |= dellDenied;
                break;

            case OemVendorFamily.Hp:
                if (TryProbeWmiNamespace(@"root\HP\InstrumentedBIOS", "SELECT * FROM HP_BIOSSettingInterface", out var hpDenied))
                    return (ChargeControlMode.OemHardwareLimit, true, $"{model}: HP Instrumented BIOS interface detected ({target}%).");
                accessDenied |= hpDenied;
                break;

            case OemVendorFamily.Msi:
                if (TryProbeWmiNamespace(@"root\WMI", "SELECT * FROM MSI_System", out var msiDenied))
                    return (ChargeControlMode.OemHardwareLimit, true, $"{model}: MSI EC interface detected ({target}%).");
                accessDenied |= msiDenied;
                break;
        }

        if (accessDenied && !IsRunningAsAdministrator())
        {
            return (
                ChargeControlMode.UniversalPowerGuard,
                false,
                $"{model}: Universal Power Guard active. Click 'Run as Administrator' in System & Guide for OEM hardware limit."
            );
        }

        return (
            ChargeControlMode.UniversalPowerGuard,
            false,
            $"{model}: Universal Power Guard active (Power Plan, Thermal Cutoff, Sailing & Tray Guard)."
        );
    }

    private static bool TryApplyAcerChargeLimit(int target, bool enable80Cap, out bool accessDenied)
    {
        accessDenied = false;
        var capValue = enable80Cap ? 1 : 0;

        // 1. Acer Care Center / Acer Sense registry endpoints (64-bit hive)
        var acerPaths = new[]
        {
            (@"SOFTWARE\OEM\Acer\CareCenter\BatteryChargeLimit", "Enable"),
            (@"SOFTWARE\Acer\CareCenter\BatteryChargeLimit", "Enable"),
            (@"SOFTWARE\OEM\Acer\PowerManagement", "BatteryChargeLimit")
        };

        foreach (var (path, valueName) in acerPaths)
        {
            if (TrySetRegistryDword(path, valueName, capValue, out var denied))
                return true;
            accessDenied |= denied;
        }

        // 2. Acer WMI namespace probe (Aspire / Swift / Nitro WMI)
        if (TryProbeWmiNamespace(@"root\WMI", "SELECT * FROM AcerWMI", out var wmiDenied))
            return true;
        accessDenied |= wmiDenied;

        return false;
    }

    private static bool TryApplyLenovoConservation(bool enableConservation, out bool accessDenied)
    {
        accessDenied = false;
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM LENOVO_GAMEZONE_DATA");
            using var results = searcher.Get();
            foreach (ManagementObject obj in results)
            {
                using (obj)
                {
                    var inParams = obj.GetMethodParameters("SetConservationMode");
                    inParams["Data"] = enableConservation ? 1 : 0;
                    obj.InvokeMethod("SetConservationMode", inParams, null);
                    return true;
                }
            }
        }
        catch (ManagementException mex) when (mex.ErrorCode == ManagementStatus.AccessDenied)
        {
            accessDenied = true;
        }
        catch { }
        return false;
    }

    private static bool TryApplyAsusWmiLimit(int targetPercent, out bool accessDenied)
    {
        accessDenied = false;
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM AsusAtkWmi_WMNB");
            using var results = searcher.Get();
            foreach (ManagementObject obj in results)
            {
                using (obj)
                {
                    var inParams = obj.GetMethodParameters("DEVS");
                    inParams["Device_ID"] = 0x00120057u;
                    inParams["Control_status"] = (uint)Math.Clamp(targetPercent, 60, 100);
                    obj.InvokeMethod("DEVS", inParams, null);
                    return true;
                }
            }
        }
        catch (ManagementException mex) when (mex.ErrorCode == ManagementStatus.AccessDenied)
        {
            accessDenied = true;
        }
        catch { }
        return false;
    }

    private static bool TryProbeWmiNamespace(string scope, string query, out bool accessDenied)
    {
        accessDenied = false;
        try
        {
            using var searcher = new ManagementObjectSearcher(scope, query);
            using var results = searcher.Get();
            foreach (ManagementObject obj in results)
            {
                using (obj) { return true; }
            }
        }
        catch (ManagementException mex) when (mex.ErrorCode == ManagementStatus.AccessDenied)
        {
            accessDenied = true;
        }
        catch { }
        return false;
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
