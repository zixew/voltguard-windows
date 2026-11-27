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
    private bool _ownsMutex;
    private TrayIconController? _tray;
    private MainViewModel? _viewModel;
    private MainWindow? _mainWindow;
    private bool _cleanedUp;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, "VoltGuard_Windows_SingleInstance", out _ownsMutex);
        if (!_ownsMutex)
        {
            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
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
        _viewModel.TelemetryUpdated += OnTelemetryUpdated;
        _viewModel.NotificationRequested += OnNotificationRequested;
        _viewModel.UpdateInstallerLaunched += QuitGracefully;

        _tray = new TrayIconController();
        _tray.OpenDashboardRequested += ShowMainWindow;
        _tray.ToggleLimitRequested += OnTrayToggleLimit;
        _tray.TopUpRequested += OnTrayTopUp;
        _tray.CheckUpdatesRequested += OnTrayCheckUpdates;
        _tray.QuitRequested += QuitGracefully;

        _mainWindow = new MainWindow(_viewModel);

        if (!e.Args.Contains("--minimized", StringComparer.OrdinalIgnoreCase))
            _mainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        CleanupResources();
        base.OnExit(e);
    }

    private void OnTelemetryUpdated(BatteryTelemetry telemetry, GuardStatus status)
    {
        if (_viewModel is not null)
            _tray?.UpdateTelemetry(telemetry, status, _viewModel.Settings);
    }

    private void OnNotificationRequested(string title, string body)
    {
        if (_viewModel?.Settings.EnableTrayNotifications == true)
            _tray?.ShowBalloon(title, body);
    }

    private void OnTrayToggleLimit() => _viewModel?.ToggleLimitCommand();
    private void OnTrayTopUp() => _viewModel?.ToggleTopUpCommand();

    private void OnTrayCheckUpdates()
    {
        ShowMainWindow();
        if (_viewModel is null) return;
        _viewModel.SelectedTabIndex = 6;
        _ = _viewModel.CheckForUpdatesAsync();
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
        CleanupResources();
        Shutdown();
    }

    private void CleanupResources()
    {
        if (_cleanedUp) return;
        _cleanedUp = true;

        if (_viewModel is not null)
        {
            _viewModel.ThemeChanged -= ApplyTheme;
            _viewModel.TelemetryUpdated -= OnTelemetryUpdated;
            _viewModel.NotificationRequested -= OnNotificationRequested;
            _viewModel.UpdateInstallerLaunched -= QuitGracefully;
            _viewModel.CleanupOnQuit();
            _viewModel.Dispose();
        }

        if (_tray is not null)
        {
            _tray.OpenDashboardRequested -= ShowMainWindow;
            _tray.ToggleLimitRequested -= OnTrayToggleLimit;
            _tray.TopUpRequested -= OnTrayTopUp;
            _tray.CheckUpdatesRequested -= OnTrayCheckUpdates;
            _tray.QuitRequested -= QuitGracefully;
            _tray.Dispose();
        }

        if (_singleInstanceMutex is not null)
        {
            if (_ownsMutex)
            {
                try { _singleInstanceMutex.ReleaseMutex(); } catch { }
            }
            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
        }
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
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        res[key] = brush;
    }
}
