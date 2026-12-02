using System.IO;
using VoltGuard.App.ViewModels;
using VoltGuard.Domain;
using VoltGuard.Infrastructure;
using Xunit;

namespace VoltGuard.Windows.Tests;

[Collection("ViewModelState")]
public class ParityAndHistoryTests
{
    private static MainViewModel CreateVm() => new(
        new JsonSettingsStore(),
        new WindowsBatteryTelemetryProvider(),
        new OemChargeLimitAdapter(),
        new WindowsPowerPlanService(),
        new ProcessEnergyMonitor(),
        new WindowsUpdateService(),
        new StartupRegistryService(),
        startTimers: false);

    [Fact]
    public void CustomProfile_SaveAndApply_RestoresSavedValues()
    {
        using var vm = CreateVm();
        vm.ChargeLimitPercent = 70;
        vm.IsLimitEnabled = true;
        vm.MaxTemperatureCelsius = 40.5;
        vm.SaveCustomProfileCommand();

        Assert.True(vm.HasCustomProfile);

        vm.ApplyLimitPreset(95);
        vm.MaxTemperatureCelsius = 45.0;
        Assert.Equal(95, vm.ChargeLimitPercent);

        vm.ApplyCustomProfileCommand();
        Assert.Equal(70, vm.ChargeLimitPercent);
        Assert.Equal(40.5, vm.MaxTemperatureCelsius);
    }

    [Fact]
    public void DischargeToggles_UpdateSettingsAndStatusText()
    {
        using var vm = CreateVm();
        vm.ManualDischarge = true;
        vm.AutoDischarge = true;
        vm.ClamshellDischarge = false;

        Assert.True(vm.Settings.ManualDischarge);
        Assert.True(vm.Settings.AutoDischarge);
        Assert.False(vm.Settings.ClamshellDischarge);
        Assert.Contains("Manual", vm.DischargeModeStatusText);
        Assert.Contains("Auto", vm.DischargeModeStatusText);
    }

    [Fact]
    public async Task TelemetryHistoryStore_AsyncLoadAndSaveSnapshot_IsThreadSafe()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "voltguard-history-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        var historyPath = Path.Combine(tempDir, "history.json");

        try
        {
            var store = new TelemetryHistoryStore(historyPath);
            await store.WaitForInitialLoadAsync();

            var writers = Enumerable.Range(0, 8).Select(i => Task.Run(async () =>
            {
                var snap = BatteryTelemetry.Empty with
                {
                    HasBattery = true,
                    Percentage = 60 + i,
                    PowerWatts = 15.0 + i,
                    TemperatureCelsius = 34.0 + i
                };
                store.Record(snap, forceSave: true);
                await store.SaveAsync();
            }));

            await Task.WhenAll(writers);
            Assert.True(File.Exists(historyPath));
            Assert.NotEmpty(store.Samples);

            var reloaded = new TelemetryHistoryStore(historyPath);
            await reloaded.WaitForInitialLoadAsync();
            Assert.NotEmpty(reloaded.Samples);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }
}
