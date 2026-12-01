using VoltGuard.App.ViewModels;
using VoltGuard.Domain;
using VoltGuard.Infrastructure;
using Xunit;

namespace VoltGuard.Windows.Tests;

[Collection("ViewModelState")]
public class ViewModelStabilityTests
{
    [Fact]
    public void ApplyTelemetrySnapshot_300Ticks_HandlesBatteryThemesAndNoBatteryCleanly()
    {
        using var vm = new MainViewModel(
            new JsonSettingsStore(),
            new WindowsBatteryTelemetryProvider(),
            new OemChargeLimitAdapter(),
            new WindowsPowerPlanService(),
            new ProcessEnergyMonitor(),
            new WindowsUpdateService(),
            new StartupRegistryService(),
            startTimers: false);

        foreach (var theme in Enum.GetValues<AppThemeMode>())
        {
            vm.SelectedTheme = theme;
            Assert.Equal(theme, vm.SelectedTheme);
        }

        vm.SelectedTheme = AppThemeMode.ObsidianSlate;
        vm.CycleThemeCommand();
        Assert.Equal(AppThemeMode.PaperLight, vm.SelectedTheme);

        for (var i = 0; i < 300; i++)
        {
            var snap = i % 2 == 0
                ? BatteryTelemetry.Empty with { Percentage = 50 + (i % 51), HasBattery = true, IsAcConnected = true, TemperatureCelsius = 32.0 + (i % 10), PowerWatts = 18.5 }
                : BatteryTelemetry.NoBattery("TestPC", DateTimeOffset.UtcNow);

            vm.ApplyTelemetrySnapshot(snap);
        }

        Assert.Equal(30, vm.WattageHistory.Count);
        Assert.Equal(30, vm.TemperatureHistory.Count);

        vm.ApplyLimitPreset(60);
        Assert.Equal(60, vm.ChargeLimitPercent);

        vm.TopUpActive = true;
        vm.ApplyTelemetrySnapshot(BatteryTelemetry.Empty with { Percentage = 85, HasBattery = true, IsAcConnected = true });
        Assert.Equal("Top-Up Active (100%)", vm.LimitSummaryText);

        vm.ApplyTelemetrySnapshot(BatteryTelemetry.NoBattery("Desktop", DateTimeOffset.UtcNow));
        Assert.Equal("AC Only", vm.BatteryLevelHeadline);
        Assert.Equal(GuardStatus.Monitoring, vm.GuardStatus);
    }
}
