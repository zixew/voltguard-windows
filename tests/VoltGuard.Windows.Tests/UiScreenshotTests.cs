using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using VoltGuard.App;
using VoltGuard.App.Tray;
using VoltGuard.App.ViewModels;
using VoltGuard.Domain;
using VoltGuard.Infrastructure;
using Xunit;
using Application = System.Windows.Application;

namespace VoltGuard.Windows.Tests;

public class UiScreenshotTests
{
    [Fact]
    public void RenderAllPagesAndPopover_InDarkAndLightThemes_ProducesScreenshots()
    {
        Exception? threadEx = null;
        var outDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "screenshots"));
        Directory.CreateDirectory(outDir);

        var thread = new Thread(() =>
        {
            try
            {
                if (Application.Current is null)
                {
                    _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                }

                var dict = new ResourceDictionary
                {
                    Source = new Uri("pack://application:,,,/VoltGuard;component/Theme/Colors.xaml", UriKind.Absolute)
                };
                Application.Current.Resources.MergedDictionaries.Clear();
                Application.Current.Resources.MergedDictionaries.Add(dict);

                using var vm = new MainViewModel(
                    new JsonSettingsStore(),
                    new WindowsBatteryTelemetryProvider(),
                    new OemChargeLimitAdapter(),
                    new WindowsPowerPlanService(),
                    new ProcessEnergyMonitor(),
                    new WindowsUpdateService(),
                    new StartupRegistryService(),
                    startTimers: false);

                for (var i = 0; i < 12; i++)
                {
                    vm.ApplyTelemetrySnapshot(new BatteryTelemetry(
                        Percentage: 76,
                        HasBattery: true,
                        IsAcConnected: true,
                        IsCharging: true,
                        PowerWatts: 16.0 + (i % 5) * 1.1,
                        VoltageVolts: 12.64,
                        TemperatureCelsius: 33.4 + (i % 4) * 0.4,
                        DesignCapacityMwh: 53000,
                        FullChargeCapacityMwh: 51100,
                        RemainingCapacityMwh: 38836,
                        CycleCount: 42,
                        EstimatedMinutesRemaining: 48,
                        OemVendor: "Acer Aspire 14 (A14-51M)",
                        ControlMode: ChargeControlMode.OemHardwareLimit,
                        OemLimitApplied: true,
                        SampledAt: DateTimeOffset.Now
                    ));
                }

                var window = new MainWindow(vm)
                {
                    Width = 1020,
                    Height = 700,
                    ShowInTaskbar = false,
                    WindowStartupLocation = WindowStartupLocation.Manual,
                    Left = -32000,
                    Top = -32000
                };
                window.Show();

                var tabNames = new[] { "01-overview", "02-power", "03-energy", "04-calibration", "05-appearance", "06-system", "07-updates" };

                vm.SelectedTheme = AppThemeMode.ObsidianSlate;
                VoltGuard.App.App.ApplyTheme(vm.Settings);
                for (var t = 0; t < tabNames.Length; t++)
                {
                    vm.SelectedTabIndex = t;
                    window.UpdateLayout();
                    RenderElement(window, Path.Combine(outDir, $"dark-{tabNames[t]}.png"));
                }

                vm.SelectedTheme = AppThemeMode.PaperLight;
                VoltGuard.App.App.ApplyTheme(vm.Settings);
                vm.SelectedTabIndex = 0;
                window.UpdateLayout();
                RenderElement(window, Path.Combine(outDir, "light-01-overview.png"));

                var popover = new TrayPopoverWindow(vm, () => { }, () => { })
                {
                    Left = -32000,
                    Top = -32000
                };
                popover.Show();
                popover.UpdateLayout();
                RenderElement(popover, Path.Combine(outDir, "light-popover.png"));

                popover.Close();
                window.Hide();
            }
            catch (Exception ex)
            {
                threadEx = ex;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(threadEx);
        Assert.True(File.Exists(Path.Combine(outDir, "dark-01-overview.png")));
        Assert.True(File.Exists(Path.Combine(outDir, "light-01-overview.png")));
        Assert.True(File.Exists(Path.Combine(outDir, "light-popover.png")));
    }

    private static void RenderElement(FrameworkElement element, string filePath)
    {
        element.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        var w = Math.Max(1, (int)Math.Ceiling(element.ActualWidth > 0 ? element.ActualWidth : element.DesiredSize.Width));
        var h = Math.Max(1, (int)Math.Ceiling(element.ActualHeight > 0 ? element.ActualHeight : element.DesiredSize.Height));

        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(element);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(filePath);
        encoder.Save(fs);
    }
}
