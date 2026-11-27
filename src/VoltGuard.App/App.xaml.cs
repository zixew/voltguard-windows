using System.Windows;
using System.Windows.Media;
using VoltGuard.App.Tray;
using VoltGuard.App.ViewModels;
using VoltGuard.Domain;
using VoltGuard.Infrastructure;
using Application = System.Windows.Application;

namespace VoltGuard.App;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private TrayIconController? _tray;
    private MainViewModel? _viewModel;
    private MainWindow? _mainWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, "VoltGuard_Windows_SingleInstance", out var createdNew);
        if (!createdNew)
        {
            Shutdown();
            return;
        }

        var updateService = new WindowsUpdateService();
        updateService.CleanupOldInstallers();

        var settingsStore = new JsonSettingsStore();
        var telemetryProvider = new WindowsBatteryTelemetryProvider();
        var oemAdapter = new OemChargeLimitAdapter();
        var powerPlanService = new WindowsPowerPlanService();
        var processMonitor = new ProcessEnergyMonitor();
        var startupService = new StartupRegistryService();

        _viewModel = new MainViewModel(
            settingsStore,
            telemetryProvider,
            oemAdapter,
            powerPlanService,
            processMonitor,
            updateService,
            startupService);

        ApplyTheme(_viewModel.Settings.Theme);
        _viewModel.ThemeChanged += ApplyTheme;

        _tray = new TrayIconController();
        _tray.OpenDashboardRequested += ShowMainWindow;
        _tray.ToggleLimitRequested += () => _viewModel.ToggleLimitCommand();
        _tray.TopUpRequested += () => _viewModel.ToggleTopUpCommand();
        _tray.CheckUpdatesRequested += () =>
        {
            ShowMainWindow();
            _viewModel.SelectedTabIndex = 6;
            _ = _viewModel.CheckForUpdatesAsync();
        };
        _tray.QuitRequested += QuitGracefully;

        _viewModel.TelemetryUpdated += (telemetry, status) =>
            _tray?.UpdateTelemetry(telemetry, status, _viewModel.Settings);

        _viewModel.NotificationRequested += (title, body) =>
        {
            if (_viewModel.Settings.EnableTrayNotifications)
                _tray?.ShowBalloon(title, body);
        };

        _mainWindow = new MainWindow(_viewModel);

        if (!e.Args.Contains("--minimized", StringComparer.OrdinalIgnoreCase))
            _mainWindow.Show();
    }

    private void ShowMainWindow()
    {
        if (_mainWindow is null) return;
        _mainWindow.Show();
        if (_mainWindow.WindowState == WindowState.Minimized)
            _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Activate();
    }

    private void QuitGracefully()
    {
        _viewModel?.CleanupOnQuit();
        _tray?.Dispose();
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        Shutdown();
    }

    public static void ApplyTheme(AppThemeMode mode)
    {
        var res = Current.Resources;
        if (mode == AppThemeMode.PaperLight)
        {
            SetColor(res, "BgBaseBrush", "#F6F8FA");
            SetColor(res, "BgSidebarBrush", "#EEF2F6");
            SetColor(res, "BgCardBrush", "#FFFFFF");
            SetColor(res, "BgCardAltBrush", "#F1F5F9");
            SetColor(res, "BorderHairBrush", "#D0D7DE");
            SetColor(res, "TextPrimaryBrush", "#161B22");
            SetColor(res, "TextMutedBrush", "#57606A");
            SetColor(res, "AccentBrush", "#1D74C8");
        }
        else
        {
            SetColor(res, "BgBaseBrush", "#0F141A");
            SetColor(res, "BgSidebarBrush", "#131920");
            SetColor(res, "BgCardBrush", "#161D26");
            SetColor(res, "BgCardAltBrush", "#1B2430");
            SetColor(res, "BorderHairBrush", "#26313E");
            SetColor(res, "TextPrimaryBrush", "#F0F4F8");
            SetColor(res, "TextMutedBrush", "#93A1B2");
            SetColor(res, "AccentBrush", "#3898EC");
        }
    }

    private static void SetColor(ResourceDictionary res, string key, string hex)
    {
        var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
        res[key] = new SolidColorBrush(color);
    }
}
