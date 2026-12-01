using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using VoltGuard.App.Tray;
using VoltGuard.App.ViewModels;
using VoltGuard.Domain;
using VoltGuard.Infrastructure;
using Application = System.Windows.Application;

namespace VoltGuard.App;

public partial class App : Application
{
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int dwProcessId);

    private const int AttachParentProcess = -1;

    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaSystemBackdropType = 38;
    private const int DwmsbtMainWindow = 2; // Mica on Windows 11 22H2+

    private Mutex? _singleInstanceMutex;
    private bool _ownsMutex;
    private TrayIconController? _tray;
    private TrayPopoverWindow? _popover;
    private MainViewModel? _viewModel;
    private MainWindow? _mainWindow;
    private bool _cleanedUp;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Contains("--status", StringComparer.OrdinalIgnoreCase))
        {
            AttachConsole(AttachParentProcess);
            var cliSettings = new JsonSettingsStore().Load();
            var cliTelemetry = new WindowsBatteryTelemetryProvider().ReadTelemetry("Windows PC", ChargeControlMode.UniversalPowerGuard, false);
            var cliLifespan = BatteryLifespanEstimator.Estimate(cliTelemetry.HealthPercentage, cliTelemetry.CycleCount);
            if (e.Args.Contains("--json", StringComparer.OrdinalIgnoreCase))
            {
                Console.WriteLine(CliStatusFormatter.FormatStatusJson(cliTelemetry, cliSettings, GuardStatus.Monitoring, cliLifespan));
            }
            else
            {
                Console.WriteLine($"VoltGuard v{VoltGuardReleaseInfo.CurrentVersion} | Battery: {cliTelemetry.Percentage}% | Health: {cliTelemetry.HealthPercentage:F1}% | Limit: {cliSettings.ChargeLimitPercent}%");
            }
            Shutdown(0);
            return;
        }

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
        var sleepControl = new SleepControlService();

        _viewModel = new MainViewModel(
            settingsStore,
            telemetryProvider,
            oemAdapter,
            powerPlanService,
            processMonitor,
            updateService,
            startupService,
            sleepControl);

        ApplyCliAutomationArgs(e.Args, _viewModel);

        ApplyTheme(_viewModel.Settings);
        _viewModel.ThemeSettingsChanged += OnThemeSettingsChanged;
        _viewModel.TelemetryUpdated += OnTelemetryUpdated;
        _viewModel.NotificationRequested += OnNotificationRequested;
        _viewModel.UpdateInstallerLaunched += QuitGracefully;

        _tray = new TrayIconController();
        _tray.TrayLeftClicked += OnTrayLeftClicked;
        _tray.OpenDashboardRequested += ShowMainWindow;
        _tray.ToggleLimitRequested += OnTrayToggleLimit;
        _tray.TopUpRequested += OnTrayTopUp;
        _tray.CheckUpdatesRequested += OnTrayCheckUpdates;
        _tray.QuitRequested += QuitGracefully;

        _mainWindow = new MainWindow(_viewModel);
        _mainWindow.SourceInitialized += (_, _) => SyncTitleBarTheme(_mainWindow, _viewModel.Settings.Theme);
        _popover = new TrayPopoverWindow(_viewModel, ShowMainWindow, QuitGracefully);

        if (!e.Args.Contains("--minimized", StringComparer.OrdinalIgnoreCase))
            _mainWindow.Show();
    }

    public static void ApplyCliAutomationArgs(string[] args, MainViewModel vm)
    {
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i].Equals("--limit", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length && int.TryParse(args[i + 1], out var pct))
                vm.ApplyLimitPreset(Math.Clamp(pct, 50, 100));
            else if (args[i].Equals("--topup", StringComparison.OrdinalIgnoreCase))
                vm.TopUpActive = true;
            else if (args[i].Equals("--power-saver", StringComparison.OrdinalIgnoreCase))
                vm.SetPowerPlanSaver();
            else if (args[i].Equals("--balanced", StringComparison.OrdinalIgnoreCase))
                vm.SetPowerPlanBalanced();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        CleanupResources();
        base.OnExit(e);
    }

    private void OnThemeSettingsChanged(AppSettings settings)
    {
        ApplyTheme(settings);
        if (_mainWindow is not null)
            SyncTitleBarTheme(_mainWindow, settings.Theme);
    }

    private void OnTrayLeftClicked() => _popover?.ToggleNearTaskbar();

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
        SyncTitleBarTheme(_mainWindow, _viewModel?.Settings.Theme ?? AppThemeMode.ObsidianSlate);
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
            _viewModel.ThemeSettingsChanged -= OnThemeSettingsChanged;
            _viewModel.TelemetryUpdated -= OnTelemetryUpdated;
            _viewModel.NotificationRequested -= OnNotificationRequested;
            _viewModel.UpdateInstallerLaunched -= QuitGracefully;
            _viewModel.CleanupOnQuit();
            _viewModel.Dispose();
        }

        if (_tray is not null)
        {
            _tray.TrayLeftClicked -= OnTrayLeftClicked;
            _tray.OpenDashboardRequested -= ShowMainWindow;
            _tray.ToggleLimitRequested -= OnTrayToggleLimit;
            _tray.TopUpRequested -= OnTrayTopUp;
            _tray.CheckUpdatesRequested -= OnTrayCheckUpdates;
            _tray.QuitRequested -= QuitGracefully;
            _tray.Dispose();
        }

        _popover?.Close();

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

    public static void SyncTitleBarTheme(Window window, AppThemeMode mode)
    {
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;
            var useDark = mode == AppThemeMode.PaperLight ? 0 : 1;
            _ = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref useDark, sizeof(int));

            if (Environment.OSVersion.Version.Build >= 22621)
            {
                var backdrop = DwmsbtMainWindow;
                _ = DwmSetWindowAttribute(hwnd, DwmwaSystemBackdropType, ref backdrop, sizeof(int));
            }
        }
        catch { }
    }

    public static void ApplyTheme(AppSettings settings)
    {
        var res = Current.Resources;
        var (bg, surface, alt, border, primary, secondary, defaultAccent, warning, danger) = settings.Theme switch
        {
            AppThemeMode.PaperLight => ("#F4F6F9", "#FFFFFF", "#EAEFF5", "#CBD5E1", "#0F172A", "#475569", "#047857", "#B45309", "#B91C1C"),
            AppThemeMode.NordicMist => ("#141A22", "#1E2632", "#273140", "#38465A", "#F1F5F9", "#B6C3D4", "#2DD4BF", "#FBBF24", "#F87171"),
            AppThemeMode.MidnightAmber => ("#13100D", "#1F1A15", "#29221B", "#3E3429", "#FAF6F0", "#CBBFB1", "#F59E0B", "#FB923C", "#F87171"),
            _ => ("#11151B", "#1A2029", "#232B36", "#323D4E", "#F4F7FB", "#B8C2D0", "#10B981", "#F59E0B", "#EF4444")
        };

        var accent = IsValidHexColor(settings.AccentHex) ? settings.AccentHex : defaultAccent;

        SetColor(res, "BgBaseBrush", bg);
        SetColor(res, "BgSidebarBrush", surface);
        SetColor(res, "BgCardBrush", surface);
        SetColor(res, "BgCardAltBrush", alt);
        SetColor(res, "BorderHairBrush", border);
        SetColor(res, "TextPrimaryBrush", primary);
        SetColor(res, "TextMutedBrush", secondary);
        SetColor(res, "AccentBrush", accent);
        SetColor(res, "WarningBrush", warning);
        SetColor(res, "DangerBrush", danger);
        res["CardCornerRadius"] = new CornerRadius(Math.Clamp(settings.CornerRadius, 6, 20));
    }

    private static bool IsValidHexColor(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return false;
        var clean = hex.Trim().TrimStart('#');
        return clean.Length == 6 && clean.All(Uri.IsHexDigit);
    }

    private static void SetColor(ResourceDictionary res, string key, string hex)
    {
        var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        res[key] = brush;
    }
}
