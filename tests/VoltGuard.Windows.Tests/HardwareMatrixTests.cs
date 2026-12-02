using System.IO;
using System.Security.Cryptography;
using VoltGuard.Domain;
using VoltGuard.Infrastructure;
using Xunit;

namespace VoltGuard.Windows.Tests;

public class HardwareMatrixTests
{
    [Theory]
    [InlineData("LENOVO", OemVendorFamily.Lenovo)]
    [InlineData("ASUSTeK COMPUTER INC.", OemVendorFamily.Asus)]
    [InlineData("Dell Inc.", OemVendorFamily.Dell)]
    [InlineData("HP", OemVendorFamily.Hp)]
    [InlineData("Hewlett-Packard", OemVendorFamily.Hp)]
    [InlineData("Micro-Star International Co., Ltd.", OemVendorFamily.Msi)]
    [InlineData("Acer", OemVendorFamily.Acer)]
    [InlineData("Microsoft Corporation", OemVendorFamily.MicrosoftSurface)]
    [InlineData("QEMU", OemVendorFamily.Generic)]
    public void ClassifyVendor_MatchesAllMajorOems(string rawVendor, OemVendorFamily expected)
    {
        Assert.Equal(expected, OemChargeLimitAdapter.ClassifyVendor(rawVendor));
    }

    [Fact]
    public void BuildOemGuidance_ForAcerWithoutEcApi_ExplainsCareCenterAndDisabledSailing()
    {
        var note = OemChargeLimitAdapter.BuildOemGuidance(OemVendorFamily.Acer, "Acer Aspire 14", false, false);
        Assert.Contains("Acer Care Center", note);
        Assert.Contains("Sailing Mode is disabled", note);
    }

    [Fact]
    public void SleepControl_And_TrayFormat_WorkAcrossStyles()
    {
        using var sleep = new SleepControlService();
        sleep.SetPreventSleep(true);
        Assert.True(sleep.IsPreventingSleep);
        sleep.SetPreventSleep(false);
        Assert.False(sleep.IsPreventingSleep);

        var t = BatteryTelemetry.Empty with { Percentage = 82, PowerWatts = 19.4, TemperatureCelsius = 35.2 };
        Assert.Equal("82", VoltGuard.App.Tray.TrayIconController.FormatTrayLabel(t, TrayIconStyle.Percentage));
        Assert.Equal("19W", VoltGuard.App.Tray.TrayIconController.FormatTrayLabel(t, TrayIconStyle.Wattage));
        Assert.Equal("35°", VoltGuard.App.Tray.TrayIconController.FormatTrayLabel(t, TrayIconStyle.Temperature));

        var legacy = AppSettings.Default with { CornerRadius = 0, AccentHex = "" };
        var sanitized = JsonSettingsStore.Sanitize(legacy);
        Assert.Equal(12.0, sanitized.CornerRadius);
        Assert.Equal("#10B981", sanitized.AccentHex);
    }

    [Fact]
    public void ProcessEnergyMonitor_ProtectsCriticalSystemAndSelfProcesses()
    {
        Assert.True(ProcessEnergyMonitor.IsProtectedProcess(4, "System"));
        Assert.True(ProcessEnergyMonitor.IsProtectedProcess(Environment.ProcessId, "testhost"));
        Assert.True(ProcessEnergyMonitor.IsProtectedProcess(800, "csrss"));
        Assert.True(ProcessEnergyMonitor.IsProtectedProcess(900, "lsass"));
        Assert.False(ProcessEnergyMonitor.IsProtectedProcess(12345, "notepad"));
    }

    [Fact]
    public void WindowsTelemetryAndPowerPlan_ExecuteSafelyWithoutThrowing()
    {
        var provider = new WindowsBatteryTelemetryProvider();
        var adapter = new OemChargeLimitAdapter();
        var planService = new WindowsPowerPlanService();

        var vendor = adapter.DetectManufacturer();
        var telemetry = provider.ReadTelemetry(vendor, ChargeControlMode.UniversalPowerGuard, false);
        var activePlan = planService.GetActivePlanGuid();

        Assert.False(string.IsNullOrWhiteSpace(vendor));
        Assert.InRange(telemetry.Percentage, 0, 100);
        Assert.True(activePlan is null || Guid.TryParse(activePlan, out _));
    }

    [Fact]
    public void VerifySha256Stream_ValidatesAndFailsClosed()
    {
        var data = "VoltGuardInstallerStreamPayload"u8.ToArray();
        var expected = Convert.ToHexString(SHA256.HashData(data));
        using var ms = new MemoryStream(data);

        Assert.True(AppcastManifest.VerifySha256Stream(ms, expected));
        ms.Position = 0;
        Assert.False(AppcastManifest.VerifySha256Stream(ms, null));
        ms.Position = 0;
        Assert.False(AppcastManifest.VerifySha256Stream(ms, "deadbeef"));
    }

    [Fact]
    public async Task TelemetryHistoryStore_PersistsAndExportsCsv()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"vg-hist-{Guid.NewGuid():N}");
        var histPath = Path.Combine(tempDir, "history.json");
        var csvPath = Path.Combine(tempDir, "export.csv");
        try
        {
            var store = new TelemetryHistoryStore(histPath);
            await store.WaitForInitialLoadAsync();
            var sample = BatteryTelemetry.Empty with
            {
                HasBattery = true,
                Percentage = 80,
                PowerWatts = 15.2,
                TemperatureCelsius = 34.5,
                FullChargeCapacityMwh = 46349,
                DesignCapacityMwh = 53049
            };
            store.Record(sample, forceSave: false);
            await store.SaveAsync();

            var reloaded = new TelemetryHistoryStore(histPath);
            await reloaded.WaitForInitialLoadAsync();
            Assert.Single(reloaded.Samples);
            Assert.Equal(80, reloaded.Samples[0].Percentage);

            reloaded.ExportCsv(csvPath);
            var csv = File.ReadAllText(csvPath);
            Assert.Contains("TimestampUtc,Percentage,PowerWatts", csv);
            Assert.Contains("15.20", csv);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void BatteryReportService_ParsesPowercfgXmlCorrectly()
    {
        const string xml = """
        <BatteryReport xmlns="http://schemas.microsoft.com/battery/2012">
          <SystemInformation>
            <SystemManufacturer>Acer</SystemManufacturer>
            <SystemProductName>Aspire A14-51M</SystemProductName>
            <BIOSVersion>V1.14</BIOSVersion>
            <OSBuild>22631</OSBuild>
            <ConnectedStandby>Supported</ConnectedStandby>
          </SystemInformation>
          <Batteries>
            <Battery>
              <DesignCapacity>53049</DesignCapacity>
              <FullChargeCapacity>46349</FullChargeCapacity>
              <CycleCount>222</CycleCount>
            </Battery>
          </Batteries>
          <RecentUsage>
            <UsageEntry Timestamp="2026-11-28T04:00:00Z" EntryType="Active" AC="1" ChargeCapacity="46349" />
          </RecentUsage>
        </BatteryReport>
        """;

        var summary = BatteryReportService.ParseXml(xml);
        Assert.True(summary.Success);
        Assert.Equal("Acer Aspire A14-51M", summary.SystemModel);
        Assert.Equal("V1.14", summary.BiosVersion);
        Assert.Equal(222, summary.CycleCount);
        Assert.Single(summary.RecentSessions);
        Assert.Equal("AC", summary.RecentSessions[0].Source);
    }

    [Fact]
    public void ProcessProfileRule_MatchesRunningExecutableIgnoringExtension()
    {
        var rules = new[]
        {
            new ProcessProfileRule(Guid.NewGuid(), "blender.exe", "HighPerf", 36.5, null, true),
            new ProcessProfileRule(Guid.NewGuid(), "notepad", "Saver", 38.0, null, false)
        };

        var matched = ProcessProfileRule.FindMatchingRule(rules, ["chrome", "Blender"]);
        Assert.NotNull(matched);
        Assert.Equal("HighPerf", matched!.PowerPlanName);

        var none = ProcessProfileRule.FindMatchingRule(rules, ["notepad"]);
        Assert.Null(none);
    }

    [Fact]
    public void SailingModeAndHealthCoach_BehaveCorrectlyAcrossPositiveAndNegativeCases()
    {
        var policy = ChargePolicy.Default with { ChargeLimitPercent = 80, SailingHysteresisPercent = 5, IsSailingEnabled = true };
        Assert.Equal(75, policy.SailingFloorPercent);

        // Positive case: OEM EC supported, battery at 78% while holding -> SailingHold
        var acBattery = BatteryTelemetry.Empty with { HasBattery = true, Percentage = 78, IsAcConnected = true, TemperatureCelsius = 32.0 };
        Assert.Equal(GuardStatus.SailingHold, policy.EvaluateStatus(acBattery, isSailingHolding: true, CalibrationStage.Idle, supportsHardwareChargeLimit: true));

        // Negative case: OEM EC unsupported (e.g. Acer Aspire A14-51M) -> falls back to ChargingAllowed, never claims SailingHold
        Assert.Equal(GuardStatus.ChargingAllowed, policy.EvaluateStatus(acBattery, isSailingHolding: true, CalibrationStage.Idle, supportsHardwareChargeLimit: false));

        var hot = acBattery with { TemperatureCelsius = 40.0 };
        Assert.Equal(CoachActionKind.CoolDownTip, BatteryHealthCoachEvaluator.Evaluate(hot, 80, 38.0, true).Action);
    }
}
