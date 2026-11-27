using System.Diagnostics;
using System.Runtime.InteropServices;
using VoltGuard.App.Tray;
using VoltGuard.Domain;
using Xunit;

namespace VoltGuard.Windows.Tests;

public class TrayIconLeakTests
{
    [DllImport("user32.dll")]
    private static extern uint GetGuiResources(IntPtr hProcess, uint uiFlags);

    private const uint GrGdiObjects = 0;

    [Fact]
    public void CreatePercentageIcon_200Iterations_DoesNotLeakGdiHandles()
    {
        var proc = Process.GetCurrentProcess().Handle;

        // Warm up GDI font/drawing subsystem
        using (var warmup = TrayIconController.CreatePercentageIcon(80, GuardStatus.ChargingAllowed))
        {
            Assert.NotNull(warmup);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        var baseline = GetGuiResources(proc, GrGdiObjects);

        for (var i = 0; i < 200; i++)
        {
            using var icon = TrayIconController.CreatePercentageIcon(i % 101, (GuardStatus)(i % 4));
            Assert.NotNull(icon);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        var after = GetGuiResources(proc, GrGdiObjects);

        Assert.True(after <= baseline + 4, $"GDI handle leak detected: baseline={baseline}, after={after}");
    }
}
