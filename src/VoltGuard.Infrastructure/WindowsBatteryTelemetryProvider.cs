using System.Management;
using System.Runtime.InteropServices;
using VoltGuard.Domain;

namespace VoltGuard.Infrastructure;

public sealed class WindowsBatteryTelemetryProvider
{
    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out SystemPowerStatus lpSystemPowerStatus);

    public BatteryTelemetry ReadTelemetry(string oemVendor, ChargeControlMode mode, bool oemLimitApplied)
    {
        GetSystemPowerStatus(out var status);

        var percentage = status.BatteryLifePercent <= 100 ? (int)status.BatteryLifePercent : 100;
        var isAc = status.ACLineStatus == 1;
        var isCharging = (status.BatteryFlag & 8) != 0;
        var minutesRemaining = status.BatteryLifeTime > 0 ? status.BatteryLifeTime / 60 : 0;

        var (designCap, fullCap, remainingCap, voltageVolts, watts, wmiCharging, cycleCount) = ReadWmiBatteryData();
        var tempCelsius = ReadThermalZoneCelsius();

        if (wmiCharging.HasValue)
            isCharging = wmiCharging.Value;

        return new BatteryTelemetry(
            Percentage: percentage,
            IsAcConnected: isAc,
            IsCharging: isCharging,
            PowerWatts: Math.Round(watts, 1),
            VoltageVolts: Math.Round(voltageVolts, 2),
            TemperatureCelsius: Math.Round(tempCelsius, 1),
            DesignCapacityMwh: designCap,
            FullChargeCapacityMwh: fullCap,
            RemainingCapacityMwh: remainingCap,
            CycleCount: cycleCount,
            EstimatedMinutesRemaining: minutesRemaining,
            OemVendor: oemVendor,
            ControlMode: mode,
            OemLimitApplied: oemLimitApplied,
            SampledAt: DateTimeOffset.Now
        );
    }

    private static (int design, int full, int remaining, double volts, double watts, bool? charging, int cycles) ReadWmiBatteryData()
    {
        int design = 0, full = 0, remaining = 0, cycles = 0;
        double volts = 0, watts = 0;
        bool? charging = null;

        try
        {
            using var staticSearcher = new ManagementObjectSearcher(@"root\WMI", "SELECT DesignedCapacity FROM BatteryStaticData");
            foreach (ManagementObject obj in staticSearcher.Get())
            {
                design = Convert.ToInt32(obj["DesignedCapacity"] ?? 0);
                break;
            }
        }
        catch { /* BatteryStaticData unavailable on desktop or restricted systems */ }

        try
        {
            using var fullSearcher = new ManagementObjectSearcher(@"root\WMI", "SELECT FullChargedCapacity FROM BatteryFullChargedCapacity");
            foreach (ManagementObject obj in fullSearcher.Get())
            {
                full = Convert.ToInt32(obj["FullChargedCapacity"] ?? 0);
                break;
            }
        }
        catch { }

        try
        {
            using var statusSearcher = new ManagementObjectSearcher(@"root\WMI", "SELECT Voltage, ChargeRate, DischargeRate, RemainingCapacity, Charging FROM BatteryStatus");
            foreach (ManagementObject obj in statusSearcher.Get())
            {
                var mv = Convert.ToInt32(obj["Voltage"] ?? 0);
                volts = mv / 1000.0;
                remaining = Convert.ToInt32(obj["RemainingCapacity"] ?? 0);
                var chargeMw = Convert.ToInt32(obj["ChargeRate"] ?? 0);
                var dischargeMw = Convert.ToInt32(obj["DischargeRate"] ?? 0);
                charging = Convert.ToBoolean(obj["Charging"] ?? false);
                watts = charging == true ? chargeMw / 1000.0 : -(dischargeMw / 1000.0);
                break;
            }
        }
        catch { }

        try
        {
            using var cycleSearcher = new ManagementObjectSearcher(@"root\WMI", "SELECT CycleCount FROM BatteryCycleCount");
            foreach (ManagementObject obj in cycleSearcher.Get())
            {
                cycles = Convert.ToInt32(obj["CycleCount"] ?? 0);
                break;
            }
        }
        catch { }

        return (design, full, remaining, volts, watts, charging, cycles);
    }

    private static double ReadThermalZoneCelsius()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature");
            double maxC = 0;
            foreach (ManagementObject obj in searcher.Get())
            {
                var tenthsKelvin = Convert.ToDouble(obj["CurrentTemperature"] ?? 0);
                var celsius = (tenthsKelvin / 10.0) - 273.15;
                if (celsius is > 10 and < 115 && celsius > maxC)
                    maxC = celsius;
            }
            return maxC;
        }
        catch
        {
            return 0;
        }
    }
}
