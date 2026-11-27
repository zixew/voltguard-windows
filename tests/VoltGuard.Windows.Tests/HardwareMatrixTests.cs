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
}
