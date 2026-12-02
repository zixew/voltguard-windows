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
    private readonly object _identityLock = new();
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
        lock (_identityLock)
        {
            EnsureIdentityLoadedLocked();
            return _cachedManufacturer!;
        }
    }

    public string DetectSystemModel()
    {
        lock (_identityLock)
        {
            EnsureIdentityLoadedLocked();
            return _cachedModel!;
        }
    }

    private void EnsureIdentityLoadedLocked()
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

    public static string BuildOemGuidance(OemVendorFamily family, string model, bool hardwareCapApplied, bool accessDenied)
    {
        if (hardwareCapApplied)
            return $"{model}: Hardware charge limit active via OEM firmware interface.";

        if (accessDenied && !IsRunningAsAdministrator())
            return $"{model}: Administrator access required for OEM hardware charge control. Thermal Power Guard & Unplug Alerts remain active.";

        return family switch
        {
            OemVendorFamily.Acer => $"{model}: Acer does not expose a public Windows charge-cut API; Sailing Mode is disabled. Use Acer Care Center / Acer Sense for the built-in 80% EC limit. VoltGuard handles Thermal Power Guard, Unplug Alerts & Energy Monitor.",
            OemVendorFamily.Dell => $"{model}: Use Dell Power Manager / Dell Optimizer for BIOS charge cutoff; Sailing Mode is disabled. VoltGuard handles Thermal Power Guard, Unplug Alerts & Energy Monitor.",
            OemVendorFamily.Hp => $"{model}: Use HP Battery Health Manager / myHP for firmware charge cutoff; Sailing Mode is disabled. VoltGuard handles Thermal Power Guard, Unplug Alerts & Energy Monitor.",
            OemVendorFamily.Msi => $"{model}: Use MSI Center (Battery Master) for EC charge cutoff; Sailing Mode is disabled. VoltGuard handles Thermal Power Guard, Unplug Alerts & Energy Monitor.",
            OemVendorFamily.MicrosoftSurface => $"{model}: Surface manages Smart Charging in firmware; Sailing Mode is disabled. VoltGuard handles Thermal Power Guard, Unplug Alerts & Energy Monitor.",
            _ => $"{model}: Firmware did not expose writable charge-cut control; Sailing Mode is disabled. Thermal Power Guard, Unplug Alerts & Energy Monitor remain active."
        };
    }

    public (ChargeControlMode Mode, bool Applied, HardwareCapabilities Capabilities) TryApplyHardwareLimit(int limitPercent, bool enabled, bool forceSailingCutoff = false)
    {
        var vendor = DetectManufacturer();
        var model = DetectSystemModel();
        var family = ClassifyVendor(vendor);
        var target = enabled ? Math.Clamp(limitPercent, 50, 100) : 100;
        var isCapActive = enabled && (target < 100 || forceSailingCutoff);
        var accessDenied = false;

        switch (family)
        {
            case OemVendorFamily.Lenovo:
                if (TryApplyLenovoConservation(isCapActive, out var lenovoWmiDenied) ||
                    (TrySetRegistryDword(@"SOFTWARE\Lenovo\PWRMGRV\Data", "ChargeStartControl", Math.Max(40, target - 5), out var lenovoRegDenied) &&
                     TrySetRegistryDword(@"SOFTWARE\Lenovo\PWRMGRV\Data", "ChargeStopControl", target, out _)))
                {
                    var caps = new HardwareCapabilities(true, model, BuildOemGuidance(family, model, true, false));
                    return (ChargeControlMode.OemHardwareLimit, true, caps);
                }
                accessDenied |= lenovoWmiDenied;
                break;

            case OemVendorFamily.Asus:
                if (TryApplyAsusWmiLimit(target, out var asusWmiDenied) ||
                    TrySetRegistryDword(@"SOFTWARE\ASUS\ASUS System Control Interface\AsusBatteryHealthCharging", "ChargeLimit", target, out _))
                {
                    var caps = new HardwareCapabilities(true, model, BuildOemGuidance(family, model, true, false));
                    return (ChargeControlMode.OemHardwareLimit, true, caps);
                }
                accessDenied |= asusWmiDenied;
                break;

            case OemVendorFamily.Acer:
                // Only report OemHardwareLimit when a writable Acer Care Center key actually exists and succeeds
                if (TryApplyAcerCareRegistry(isCapActive, out var acerDenied))
                {
                    var caps = new HardwareCapabilities(true, model, BuildOemGuidance(family, model, true, false));
                    return (ChargeControlMode.OemHardwareLimit, true, caps);
                }
                accessDenied |= acerDenied;
                break;
        }

        var fallbackCaps = new HardwareCapabilities(false, model, BuildOemGuidance(family, model, false, accessDenied));
        return (ChargeControlMode.UniversalPowerGuard, false, fallbackCaps);
    }

    public string GetRecommendedOemAppName() => ClassifyVendor(DetectManufacturer()) switch
    {
        OemVendorFamily.Acer => "Acer Care Center / Acer Sense",
        OemVendorFamily.Lenovo => "Lenovo Vantage",
        OemVendorFamily.Asus => "MyASUS",
        OemVendorFamily.Dell => "Dell Power Manager / Optimizer",
        OemVendorFamily.Hp => "HP Power Manager / myHP",
        OemVendorFamily.Msi => "MSI Center",
        OemVendorFamily.MicrosoftSurface => "Surface App",
        _ => "Windows Power Settings"
    };

    public bool TryLaunchOemPowerApp()
    {
        var family = ClassifyVendor(DetectManufacturer());
        var candidates = family switch
        {
            OemVendorFamily.Acer => new[] { "acercarecenter:", "acersense:", "ms-settings:powersleep" },
            OemVendorFamily.Lenovo => new[] { "lenovo-vantage3:", "ms-settings:powersleep" },
            OemVendorFamily.Asus => new[] { "myasus:", "ms-settings:powersleep" },
            OemVendorFamily.Dell => new[] { "ms-settings:powersleep" },
            OemVendorFamily.Hp => new[] { "ms-settings:powersleep" },
            OemVendorFamily.Msi => new[] { "ms-settings:powersleep" },
            _ => new[] { "ms-settings:powersleep" }
        };

        foreach (var uri in candidates)
        {
            try
            {
                using var proc = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = uri,
                    UseShellExecute = true
                });
                return true;
            }
            catch { }
        }
        return false;
    }

    private static bool TryApplyAcerCareRegistry(bool enable80Cap, out bool accessDenied)
    {
        accessDenied = false;
        var capValue = enable80Cap ? 1 : 0;
        var acerPaths = new[]
        {
            (@"SOFTWARE\OEM\Acer\CareCenter\BatteryChargeLimit", "Enable"),
            (@"SOFTWARE\Acer\CareCenter\BatteryChargeLimit", "Enable")
        };

        foreach (var (path, valueName) in acerPaths)
        {
            if (TrySetRegistryDword(path, valueName, capValue, out var denied))
                return true;
            accessDenied |= denied;
        }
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
                    using var inParams = obj.GetMethodParameters("SetConservationMode");
                    inParams["Data"] = enableConservation ? 1 : 0;
                    using var _ = obj.InvokeMethod("SetConservationMode", inParams, null);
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
                    using var inParams = obj.GetMethodParameters("DEVS");
                    inParams["Device_ID"] = 0x00120057u;
                    inParams["Control_status"] = (uint)Math.Clamp(targetPercent, 60, 100);
                    using var _ = obj.InvokeMethod("DEVS", inParams, null);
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
