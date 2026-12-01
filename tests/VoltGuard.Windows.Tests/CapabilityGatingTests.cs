using VoltGuard.App.ViewModels;
using VoltGuard.Domain;
using VoltGuard.Infrastructure;
using Xunit;

namespace VoltGuard.Windows.Tests;

[Collection("ViewModelState")]
public class CapabilityGatingTests
{
    private static MainViewModel NewVm() => new(
        new JsonSettingsStore(),
        new WindowsBatteryTelemetryProvider(),
        new OemChargeLimitAdapter(),
        new WindowsPowerPlanService(),
        new ProcessEnergyMonitor(),
        new WindowsUpdateService(),
        new StartupRegistryService(),
        startTimers: false);

    [Fact]
    public void ThermalGuard_Unavailable_WhenSensorNeverReadsTemperature()
    {
        using var vm = NewVm();
        vm.ApplyTelemetrySnapshot(BatteryTelemetry.Empty with { Percentage = 60, HasBattery = true, TemperatureCelsius = 0 });

        Assert.False(vm.CanUseThermalGuard);
        Assert.True(vm.IsThermalUnavailable);
        Assert.NotEqual(GuardStatus.ThermalPaused, vm.GuardStatus);
    }

    [Fact]
    public void ThermalGuard_Available_OnceSensorReportsTemperature()
    {
        using var vm = NewVm();
        vm.ApplyTelemetrySnapshot(BatteryTelemetry.Empty with { Percentage = 60, HasBattery = true, TemperatureCelsius = 33.5 });

        Assert.True(vm.CanUseThermalGuard);
        Assert.False(vm.IsThermalUnavailable);
    }

    [Fact]
    public void BatteryFeatures_Unavailable_WhenDeviceHasNoBattery()
    {
        using var vm = NewVm();
        vm.ApplyTelemetrySnapshot(BatteryTelemetry.NoBattery("Desktop", DateTimeOffset.UtcNow));

        Assert.False(vm.IsBatteryPresent);
        Assert.False(vm.CanUseThermalGuard);

        vm.ToggleTopUpCommand();
        Assert.False(vm.TopUpActive);

        vm.StartCalibrationCommand();
        Assert.False(vm.TopUpActive);
    }
}
