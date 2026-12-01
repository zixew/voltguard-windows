using System.IO;
using System.Xml.Linq;
using VoltGuard.App.ViewModels;
using VoltGuard.Infrastructure;
using Xunit;

namespace VoltGuard.Windows.Tests;

[CollectionDefinition("ViewModelState", DisableParallelization = true)]
public class ViewModelStateCollection { }

[Collection("ViewModelState")]
public class WallpaperAndLayoutTests
{
    private static readonly byte[] OnePixelPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");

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
    public void SetCustomWallpaperFromFile_CopiesImageAndEnablesWallpaper()
    {
        var src = Path.Combine(Path.GetTempPath(), $"vg-wall-{Guid.NewGuid():N}.png");
        File.WriteAllBytes(src, OnePixelPng);
        using var vm = NewVm();
        try
        {
            vm.SetCustomWallpaperFromFile(src);

            Assert.True(vm.UseCustomWallpaper);
            Assert.True(File.Exists(vm.CustomWallpaperPath));
            Assert.NotEqual(src, vm.CustomWallpaperPath);
            Assert.Equal(string.Empty, vm.WallpaperStatusText);
        }
        finally
        {
            vm.CustomWallpaperPath = string.Empty;
            File.Delete(src);
        }
    }

    [Fact]
    public void SetCustomWallpaperFromFile_ReportsErrorWhenFileMissing()
    {
        using var vm = NewVm();
        vm.SetCustomWallpaperFromFile(Path.Combine(Path.GetTempPath(), "does-not-exist.png"));

        Assert.False(string.IsNullOrWhiteSpace(vm.WallpaperStatusText));
    }

    [Theory]
    [InlineData("src/VoltGuard.App/MainWindow.xaml")]
    [InlineData("src/VoltGuard.App/Tray/TrayPopoverWindow.xaml")]
    [InlineData("src/VoltGuard.App/Controls/InteractiveTelemetryChart.xaml")]
    public void DockPanels_DoNotStretchTheirLastDockedChild(string relativePath)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "VoltGuard.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);

        XNamespace ns = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        var doc = XDocument.Load(Path.Combine(dir!.FullName, relativePath));
        var offenders = new List<string>();
        foreach (var panel in doc.Descendants(ns + "DockPanel"))
        {
            if ((string?)panel.Attribute("LastChildFill") == "False") continue;
            var last = panel.Elements().LastOrDefault(e => !e.Name.LocalName.Contains('.'));
            if (last?.Attribute("DockPanel.Dock") is not null)
                offenders.Add($"{last.Name.LocalName} Dock={last.Attribute("DockPanel.Dock")!.Value}");
        }

        Assert.True(offenders.Count == 0, "DockPanel fills its last child despite DockPanel.Dock: " + string.Join("; ", offenders));
    }
}
