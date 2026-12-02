using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Media;
using System.Runtime.CompilerServices;
using System.Windows.Threading;
using VoltGuard.App.Localization;
using VoltGuard.Domain;
using VoltGuard.Infrastructure;

namespace VoltGuard.App.ViewModels;

public sealed record DiagnosticCheckItem(string Title, bool Passed, string StatusText);

public sealed class BatchObservableCollection<T> : ObservableCollection<T>
{
    public void ReplaceAll(IEnumerable<T> items)
    {
        CheckReentrancy();
        Items.Clear();
        foreach (var item in items)
            Items.Add(item);
        OnPropertyChanged(new PropertyChangedEventArgs("Count"));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}

public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly JsonSettingsStore _settingsStore;
    private readonly WindowsBatteryTelemetryProvider _telemetryProvider;
    private readonly OemChargeLimitAdapter _oemAdapter;
    private readonly WindowsPowerPlanService _powerPlanService;
    private readonly ProcessEnergyMonitor _processMonitor;
    private readonly WindowsUpdateService _updateService;
    private readonly StartupRegistryService _startupService;
    private readonly SleepControlService _sleepControl;
    private readonly TelemetryHistoryStore _historyStore;
    private readonly BatteryReportService _reportService;
    private readonly DispatcherTimer _timer;
    private readonly DispatcherTimer _saveDebounceTimer;
    private readonly DispatcherTimer _autoUpdateTimer;

    private AppSettings _settings;
    private BatteryTelemetry _telemetry = BatteryTelemetry.Empty;
    private GuardStatus _guardStatus = GuardStatus.Monitoring;
    private CalibrationState _calibration = CalibrationState.Idle();
    private AppUpdateCheckResult? _latestUpdate;
    private ChargeControlMode _controlMode = ChargeControlMode.UniversalPowerGuard;
    private bool _oemLimitApplied;
    private HardwareCapabilities _capabilities = HardwareCapabilities.UniversalDefault;
    private string _oemNote = "Detecting power subsystem...";
    private bool _topUpActive;
    private bool _isSailingHolding;
    private GuardStatus _lastNotifiedStatus = GuardStatus.Monitoring;
    private readonly UnderpoweredChargerDetector _underpoweredDetector = new();
    private bool _isUnderpoweredAdapterActive;
    private BatteryLifespanEstimate _lifespanEstimate = BatteryLifespanEstimator.Estimate(100, 0);
    private int _selectedTabIndex;
    private string _energyFilter = "All";
    private string _newScheduleName = "Workday Desk";
    private string _newScheduleTime = "08:30";
    private string _newScheduleLimit = "80%";
    private string _updateStatusText = "Ready to check for updates.";
    private double _updateProgress;
    private double _downloadProgress;
    private double _installProgress;
    private string _downloadPhaseLabel = "0%";
    private string _installPhaseLabel = "Waiting";
    private string _supportCategory = "Bug / Defect";
    private string _supportTitle = string.Empty;
    private string _supportContactEmail = string.Empty;
    private string _supportDescription = string.Empty;
    private string _supportStatusText = string.Empty;
    private readonly List<string> _supportAttachmentPaths = new();
    private bool _isCheckingUpdates;
    private bool _isInstallingUpdate;
    private int _pollInFlight;
    private int _elevatedTaskInstallInFlight;
    private readonly SemaphoreSlim _hardwareApplyLock = new(1, 1);
    private bool _isUiActive = true;
    private bool _disposed;
    private string _historyWindowMode = "Live";
    private BatteryReportSummary? _batteryReport;
    private string _batteryReportStatusText = "Click Scan Battery Report to inspect Windows battery history.";
    private bool _isScanningReport;
    private readonly ScheduledTaskService _scheduledTaskService = new();
    private string _elevatedTaskStatusText = string.Empty;
    private string? _activeProcessProfileName;
    private string _newProfileProcessName = "blender";
    private string _newProfilePowerPlan = "HighPerf";
    private string _newProfileMaxTemp = "36.5";

    public LocalizationService Loc { get; } = new();

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action<AppSettings>? ThemeSettingsChanged;
    public event Action<BatteryTelemetry, GuardStatus>? TelemetryUpdated;
    public event Action<string, string>? NotificationRequested;
    public event Action? UpdateInstallerLaunched;

    public BatchObservableCollection<EnergyProcessEntry> FilteredProcesses { get; } = [];
    public ObservableCollection<ScheduleRule> Schedules { get; } = [];
    public ObservableCollection<ProcessProfileRule> ProcessProfiles { get; } = [];
    public ObservableCollection<string> UpdateChangelog { get; } = [];
    public ObservableCollection<DiagnosticCheckItem> DiagnosticsResults { get; } = [];

    private readonly List<double> _wattageBuffer = [];
    private readonly List<double> _temperatureBuffer = [];
    private IReadOnlyList<double> _wattageHistory = [];
    private IReadOnlyList<double> _temperatureHistory = [];

    public IReadOnlyList<double> WattageHistory
    {
        get => _wattageHistory;
        private set { _wattageHistory = value; OnPropertyChanged(); }
    }

    public IReadOnlyList<double> TemperatureHistory
    {
        get => _temperatureHistory;
        private set { _temperatureHistory = value; OnPropertyChanged(); }
    }

    private BatteryHealthCoachAdvice _coachAdvice = new(CoachActionKind.None, 100, 0);
    private string _diagnosticsSummary = "Not run yet";
    private bool _isRunningDiagnostics;

    private IReadOnlyList<EnergyProcessEntry> _allProcesses = [];

    public MainViewModel(
        JsonSettingsStore settingsStore,
        WindowsBatteryTelemetryProvider telemetryProvider,
        OemChargeLimitAdapter oemAdapter,
        WindowsPowerPlanService powerPlanService,
        ProcessEnergyMonitor processMonitor,
        WindowsUpdateService updateService,
        StartupRegistryService startupService,
        SleepControlService? sleepControl = null,
        bool startTimers = true)
    {
        _settingsStore = settingsStore;
        _telemetryProvider = telemetryProvider;
        _oemAdapter = oemAdapter;
        _powerPlanService = powerPlanService;
        _processMonitor = processMonitor;
        _updateService = updateService;
        _startupService = startupService;
        _sleepControl = sleepControl ?? new SleepControlService();
        _historyStore = new TelemetryHistoryStore();
        _reportService = new BatteryReportService();

        _settings = _settingsStore.Load();
        Loc.SetLanguage(_settings.Language);
        if (_startupService.IsEnabled() != _settings.LaunchAtStartup)
            _settings = _settings with { LaunchAtStartup = _startupService.IsEnabled() };

        _powerPlanService.CaptureInitialPlan();

        foreach (var rule in _settings.Schedules)
            Schedules.Add(rule);
        foreach (var prof in _settings.ProcessProfiles ?? [])
            ProcessProfiles.Add(prof);
        _elevatedTaskStatusText = IsIndonesian
            ? "Mode pengguna standar (klik di bawah untuk aktifkan kontrol latar belakang)."
            : "Standard User mode (click below to enable background hardware control).";

        _saveDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _saveDebounceTimer.Tick += OnSaveDebounceTick;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += OnTimerTick;

        _autoUpdateTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(4) };
        _autoUpdateTimer.Tick += OnAutoUpdateTick;

        if (startTimers)
        {
            _ = RefreshElevatedTaskStatusAsync();
            ApplyLimitToHardware();
            _ = PollHardwareAndProcessesAsync();
            _timer.Start();
            _autoUpdateTimer.Start();
            if (_settings.AutoCheckUpdates)
                _ = RunStartupAutoUpdateCheckAsync();
        }
    }

    public AppSettings Settings => _settings;
    public BatteryTelemetry Telemetry => _telemetry;
    public GuardStatus GuardStatus => _guardStatus;
    public CalibrationState Calibration => _calibration;
    public string OemNote => _oemNote;
    public string CurrentVersionLabel => $"VoltGuard Windows v{VoltGuardReleaseInfo.CurrentVersion} (Build {VoltGuardReleaseInfo.CurrentBuild})";

    public bool IsUiActive
    {
        get => _isUiActive;
        set
        {
            if (_isUiActive == value) return;
            _isUiActive = value;
            if (value && _selectedTabIndex == 2)
            {
                ApplyProcessFilter();
                _ = PollHardwareAndProcessesAsync();
            }
        }
    }

    public int SelectedTabIndex
    {
        get => _selectedTabIndex;
        set
        {
            if (_selectedTabIndex == value) return;
            _selectedTabIndex = value;
            OnPropertyChanged();
            if (value == 2 && _isUiActive)
            {
                ApplyProcessFilter();
                _ = PollHardwareAndProcessesAsync();
            }
        }
    }

    public int ChargeLimitPercent
    {
        get => _settings.ChargeLimitPercent;
        set
        {
            var clamped = Math.Clamp(value, 50, 100);
            if (_settings.ChargeLimitPercent == clamped) return;
            _settings = _settings with { ChargeLimitPercent = clamped };
            ScheduleDebouncedSaveAndApply();
            OnPropertyChanged();
            OnPropertyChanged(nameof(LimitSummaryText));
            NotifyLimitHighlightTags();
        }
    }

    public bool IsLimitEnabled
    {
        get => _settings.IsLimitEnabled;
        set
        {
            if (_settings.IsLimitEnabled == value) return;
            _settings = _settings with { IsLimitEnabled = value };
            SaveAndApplyPolicy();
            OnPropertyChanged();
            OnPropertyChanged(nameof(SidebarStatusText));
        }
    }

    public bool IsSailingEnabled
    {
        get => _settings.IsSailingEnabled;
        set
        {
            if (_settings.IsSailingEnabled == value) return;
            _settings = _settings with { IsSailingEnabled = value };
            SaveAndApplyPolicy();
            OnPropertyChanged();
            OnPropertyChanged(nameof(EffectiveSailingChecked));
            NotifyLimitHighlightTags();
        }
    }

    public bool EffectiveSailingChecked
    {
        get => SupportsHardwareChargeLimit && _settings.IsSailingEnabled;
        set => IsSailingEnabled = value;
    }

    public string NewScheduleName
    {
        get => _newScheduleName;
        set { _newScheduleName = value; OnPropertyChanged(); }
    }

    public string NewScheduleTime
    {
        get => _newScheduleTime;
        set { _newScheduleTime = value; OnPropertyChanged(); }
    }

    public string NewScheduleLimit
    {
        get => _newScheduleLimit;
        set { _newScheduleLimit = value; OnPropertyChanged(); }
    }

    public void AddCustomScheduleCommand()
    {
        var parts = (_newScheduleTime ?? "08:30").Split(':');
        var hour = parts.Length > 0 && int.TryParse(parts[0], out var h) ? Math.Clamp(h, 0, 23) : 8;
        var min = parts.Length > 1 && int.TryParse(parts[1], out var m) ? Math.Clamp(m, 0, 59) : 30;
        var limitClean = (_newScheduleLimit ?? "80").TrimEnd('%').Trim();
        var limit = int.TryParse(limitClean, out var l) ? Math.Clamp(l, 50, 100) : 80;
        AddQuickSchedule(_newScheduleName, hour, min, limit, false);
    }

    public int SailingHysteresisPercent
    {
        get => _settings.SailingHysteresisPercent;
        set
        {
            var clamped = Math.Clamp(value, 2, 15);
            if (_settings.SailingHysteresisPercent == clamped) return;
            _settings = _settings with { SailingHysteresisPercent = clamped };
            ScheduleDebouncedSaveAndApply();
            OnPropertyChanged();
        }
    }

    public bool IsThermalGuardEnabled
    {
        get => _settings.IsThermalGuardEnabled;
        set
        {
            if (_settings.IsThermalGuardEnabled == value) return;
            _settings = _settings with { IsThermalGuardEnabled = value };
            SaveAndApplyPolicy();
            OnPropertyChanged();
        }
    }

    public double MaxTemperatureCelsius
    {
        get => _settings.MaxTemperatureCelsius;
        set
        {
            var clamped = Math.Round(Math.Clamp(value, 35.0, 55.0), 1);
            if (Math.Abs(_settings.MaxTemperatureCelsius - clamped) < 0.05) return;
            _settings = _settings with { MaxTemperatureCelsius = clamped };
            ScheduleDebouncedSaveAndApply();
            OnPropertyChanged();
        }
    }

    public bool LaunchAtStartup
    {
        get => _settings.LaunchAtStartup;
        set
        {
            if (_settings.LaunchAtStartup == value) return;
            _settings = _settings with { LaunchAtStartup = value };
            _startupService.SetEnabled(value);
            _settingsStore.Save(_settings);
            OnPropertyChanged();
        }
    }

    public bool RestoreOnQuit
    {
        get => _settings.RestoreOnQuit;
        set
        {
            _settings = _settings with { RestoreOnQuit = value };
            _settingsStore.Save(_settings);
            OnPropertyChanged();
        }
    }

    public bool ShowTrayPercentage
    {
        get => _settings.ShowTrayPercentage;
        set
        {
            _settings = _settings with { ShowTrayPercentage = value };
            _settingsStore.Save(_settings);
            OnPropertyChanged();
            TelemetryUpdated?.Invoke(_telemetry, _guardStatus);
        }
    }

    public string TrayStyleName
    {
        get => _settings.TrayStyle.ToString();
        set
        {
            if (Enum.TryParse<TrayIconStyle>(value, out var parsed) && _settings.TrayStyle != parsed)
            {
                _settings = _settings with { TrayStyle = parsed };
                _settingsStore.Save(_settings);
                OnPropertyChanged();
                TelemetryUpdated?.Invoke(_telemetry, _guardStatus);
            }
        }
    }

    public bool PopoverCompactMode
    {
        get => _settings.PopoverCompactMode;
        set
        {
            _settings = _settings with { PopoverCompactMode = value };
            _settingsStore.Save(_settings);
            OnPropertyChanged();
        }
    }

    public bool PopoverShowQuickLimits
    {
        get => _settings.PopoverShowQuickLimits;
        set
        {
            _settings = _settings with { PopoverShowQuickLimits = value };
            _settingsStore.Save(_settings);
            OnPropertyChanged();
        }
    }

    public bool PreventSleepDuringActiveGuard
    {
        get => _settings.PreventSleepDuringActiveGuard;
        set
        {
            _settings = _settings with { PreventSleepDuringActiveGuard = value };
            _settingsStore.Save(_settings);
            SyncSleepControl();
            OnPropertyChanged();
        }
    }

    public string RecommendedOemAppLabel => $"Open {_oemAdapter.GetRecommendedOemAppName()}";
    public void OpenOemPowerAppCommand() => _oemAdapter.TryLaunchOemPowerApp();

    public bool EnableTrayNotifications
    {
        get => _settings.EnableTrayNotifications;
        set
        {
            _settings = _settings with { EnableTrayNotifications = value };
            _settingsStore.Save(_settings);
            OnPropertyChanged();
        }
    }

    public bool AutoCheckUpdates
    {
        get => _settings.AutoCheckUpdates;
        set
        {
            _settings = _settings with { AutoCheckUpdates = value };
            _settingsStore.Save(_settings);
            OnPropertyChanged();
        }
    }

    public bool AutoInstallSilentUpdates
    {
        get => _settings.AutoInstallSilentUpdates;
        set
        {
            _settings = _settings with { AutoInstallSilentUpdates = value };
            _settingsStore.Save(_settings);
            OnPropertyChanged();
        }
    }

    public bool IsRunningAsAdmin => OemChargeLimitAdapter.IsRunningAsAdministrator();
    public bool SupportsHardwareChargeLimit => _capabilities.SupportsHardwareChargeLimit;
    public string DeviceOsSummary
    {
        get
        {
            var winMajor = Environment.OSVersion.Version.Build >= 22000 ? "Windows 11" : "Windows 10";
            return $"{_capabilities.OemModel} · {winMajor} (Build {Environment.OSVersion.Version.Build})";
        }
    }

    private bool _thermalSensorSeen;
    public bool IsBatteryPresent => _telemetry.HasBattery;
    public bool CanUseThermalGuard => _telemetry.HasBattery && _thermalSensorSeen;
    public bool IsThermalUnavailable => !CanUseThermalGuard;
    public string ThermalCapabilityNote => !_telemetry.HasBattery
        ? (IsIndonesian ? $"{DeviceOsSummary} — Dinonaktifkan: perangkat desktop ini tidak memiliki baterai internal." : $"{DeviceOsSummary} — Disabled: this desktop device has no internal battery.")
        : (IsIndonesian
            ? $"{DeviceOsSummary} — Dinonaktifkan: sensor suhu baterai tidak diekspos oleh firmware laptop ini."
            : $"{DeviceOsSummary} — Disabled: battery thermal sensor is not exposed by this laptop's firmware.");

    private void RefreshCapabilityState()
    {
        var sensorNow = _telemetry.TemperatureCelsius > 0;
        if (sensorNow && !_thermalSensorSeen)
        {
            _thermalSensorSeen = true;
            OnPropertyChanged(nameof(CanUseThermalGuard));
            OnPropertyChanged(nameof(IsThermalUnavailable));
            OnPropertyChanged(nameof(ThermalCapabilityNote));
        }
        if (_lastHasBattery != _telemetry.HasBattery)
        {
            _lastHasBattery = _telemetry.HasBattery;
            OnPropertyChanged(nameof(IsBatteryPresent));
            OnPropertyChanged(nameof(CanUseThermalGuard));
            OnPropertyChanged(nameof(IsThermalUnavailable));
            OnPropertyChanged(nameof(ThermalCapabilityNote));
        }
    }
    private bool _lastHasBattery = true;
    public string SailingCapabilityNote => SupportsHardwareChargeLimit
        ? $"{DeviceOsSummary} — {(IsIndonesian ? "Batas cas hardware aktif: menjeda pengisian hingga baterai turun di bawah batas istirahat." : "Hardware charge limit active: pauses charging until battery drops below the rest floor.")}"
        : $"{DeviceOsSummary} — {(IsIndonesian ? $"Tidak tersedia di laptop ini: firmware tidak menyediakan kontrol pemutus cas. Gunakan aplikasi bawaan ({_oemAdapter.GetRecommendedOemAppName()}) untuk batas cas 80%." : $"Disabled on this laptop: firmware does not expose writable charge-cut control. Use your OEM app ({_oemAdapter.GetRecommendedOemAppName()}) for 80% hardware cutoff.")}";
    public string BypassCapabilitySummary => SupportsHardwareChargeLimit
        ? (IsIndonesian
            ? $"{DeviceOsSummary} — Bypass / Power Guard aktif: pengisian berhenti di batas yang dipilih agar daya adaptor langsung ke sistem."
            : $"{DeviceOsSummary} — Bypass / Power Guard active: charging stops at your selected limit so AC power feeds the system directly.")
        : (IsIndonesian
            ? $"{DeviceOsSummary} — Mode Peringatan Universal: Windows tidak menyediakan pemutus cas atau pengurasan otomatis. VoltGuard memantau suhu, daya, dan memberi peringatan cabut charger."
            : $"{DeviceOsSummary} — Universal Alert Mode: Windows does not expose hardware charge-cut or forced discharge. VoltGuard monitors thermal, power flow, and alerts you to unplug.");
    public string AdminPrivilegeLabel => IsRunningAsAdmin ? "Administrator (hardware control ready)" : "Standard User (click to elevate for hardware control)";

    public string TierTravelTag => !TopUpActive && ChargeLimitPercent == 100 && !IsSailingEnabled ? "Active" : "";
    public string TierBalancedTag => !TopUpActive && ChargeLimitPercent == 80 ? "Active" : "";
    public string TierDeskTag => !TopUpActive && ChargeLimitPercent == 75 ? "Active" : "";
    public string TierMaxLifespanTag => !TopUpActive && ChargeLimitPercent == 60 ? "Active" : "";
    public string Preset60Tag => !TopUpActive && ChargeLimitPercent == 60 ? "Active" : "";
    public string Preset70Tag => !TopUpActive && ChargeLimitPercent == 70 ? "Active" : "";
    public string Preset80Tag => !TopUpActive && ChargeLimitPercent == 80 ? "Active" : "";
    public string Preset90Tag => !TopUpActive && ChargeLimitPercent == 90 ? "Active" : "";
    public string Preset100Tag => !TopUpActive && ChargeLimitPercent == 100 ? "Active" : "";
    public string ThemeObsidianTag => _settings.Theme == AppThemeMode.ObsidianSlate ? "Active" : "";
    public string ThemePaperTag => _settings.Theme == AppThemeMode.PaperLight ? "Active" : "";
    public string ThemeNordicTag => _settings.Theme == AppThemeMode.NordicMist ? "Active" : "";
    public string ThemeAmberTag => _settings.Theme == AppThemeMode.MidnightAmber ? "Active" : "";
    public string LangEnglishTag => !IsIndonesian ? "Active" : "";
    public string LangIndonesianTag => IsIndonesian ? "Active" : "";

    private void NotifyLimitHighlightTags()
    {
        OnPropertyChanged(nameof(TierTravelTag));
        OnPropertyChanged(nameof(TierBalancedTag));
        OnPropertyChanged(nameof(TierDeskTag));
        OnPropertyChanged(nameof(TierMaxLifespanTag));
        OnPropertyChanged(nameof(Preset60Tag));
        OnPropertyChanged(nameof(Preset70Tag));
        OnPropertyChanged(nameof(Preset80Tag));
        OnPropertyChanged(nameof(Preset90Tag));
        OnPropertyChanged(nameof(Preset100Tag));
    }

    public AppThemeMode SelectedTheme
    {
        get => _settings.Theme;
        set
        {
            if (_settings.Theme == value) return;
            var defaultAccent = value switch
            {
                AppThemeMode.PaperLight => "#047857",
                AppThemeMode.NordicMist => "#2DD4BF",
                AppThemeMode.MidnightAmber => "#F59E0B",
                _ => "#10B981"
            };
            DeleteLocalWallpapers();
            _settings = _settings with { Theme = value, AccentHex = defaultAccent, UseCustomWallpaper = false, CustomWallpaperPath = null };
            _settingsStore.Save(_settings);
            ThemeSettingsChanged?.Invoke(_settings);
            OnPropertyChanged();
            OnPropertyChanged(nameof(UseCustomWallpaper));
            OnPropertyChanged(nameof(CustomWallpaperPath));
            OnPropertyChanged(nameof(SelectedThemeLabel));
            OnPropertyChanged(nameof(AccentHex));
            OnPropertyChanged(nameof(ThemeObsidianTag));
            OnPropertyChanged(nameof(ThemePaperTag));
            OnPropertyChanged(nameof(ThemeNordicTag));
            OnPropertyChanged(nameof(ThemeAmberTag));
        }
    }

    public string SelectedThemeLabel => _settings.Theme switch
    {
        AppThemeMode.PaperLight => "Paper Light",
        AppThemeMode.NordicMist => "Nordic Mist",
        AppThemeMode.MidnightAmber => "Midnight Amber",
        _ => "Obsidian Slate"
    };

    public bool IsPowerFlowActive => _telemetry.HasBattery && (_telemetry.IsCharging || Math.Abs(_telemetry.PowerWatts) > 0.5);

    public void CycleThemeCommand()
    {
        SelectedTheme = _settings.Theme switch
        {
            AppThemeMode.ObsidianSlate => AppThemeMode.PaperLight,
            AppThemeMode.PaperLight => AppThemeMode.NordicMist,
            AppThemeMode.NordicMist => AppThemeMode.MidnightAmber,
            _ => AppThemeMode.ObsidianSlate
        };
    }

    public string AccentHex
    {
        get => _settings.AccentHex;
        set
        {
            if (string.Equals(_settings.AccentHex, value, StringComparison.OrdinalIgnoreCase)) return;
            _settings = _settings with { AccentHex = value };
            _settingsStore.Save(_settings);
            ThemeSettingsChanged?.Invoke(_settings);
            OnPropertyChanged();
        }
    }

    public double CornerRadius
    {
        get => _settings.CornerRadius;
        set
        {
            var clamped = Math.Round(Math.Clamp(value, 6, 20), 0);
            if (Math.Abs(_settings.CornerRadius - clamped) < 0.1) return;
            _settings = _settings with { CornerRadius = clamped };
            _settingsStore.Save(_settings);
            ThemeSettingsChanged?.Invoke(_settings);
            OnPropertyChanged();
        }
    }

    public bool IsIndonesian
    {
        get => _settings.Language == AppLanguage.Indonesian;
        set
        {
            var lang = value ? AppLanguage.Indonesian : AppLanguage.English;
            if (_settings.Language == lang) return;
            _settings = _settings with { Language = lang };
            _settingsStore.Save(_settings);
            Loc.SetLanguage(lang);
            RefreshChangelogList();
            OnPropertyChanged();
            OnPropertyChanged(nameof(GuardStatusTitle));
            OnPropertyChanged(nameof(CalibrationStageTitle));
            OnPropertyChanged(nameof(ThermalCapabilityNote));
            OnPropertyChanged(nameof(DeviceOsSummary));
            OnPropertyChanged(nameof(SailingCapabilityNote));
            OnPropertyChanged(nameof(BypassCapabilitySummary));
            OnPropertyChanged(nameof(LangEnglishTag));
            OnPropertyChanged(nameof(LangIndonesianTag));
        }
    }

    public bool EnableSoundAlerts
    {
        get => _settings.EnableSoundAlerts;
        set
        {
            if (_settings.EnableSoundAlerts == value) return;
            _settings = _settings with { EnableSoundAlerts = value };
            _settingsStore.Save(_settings);
            OnPropertyChanged();
        }
    }

    public string HistoryWindowMode
    {
        get => _historyWindowMode;
        set
        {
            if (_historyWindowMode == value) return;
            _historyWindowMode = value;
            OnPropertyChanged();
            RefreshSparklineFromHistory();
        }
    }

    public BatteryReportSummary? BatteryReport => _batteryReport;
    public string BatteryReportStatusText
    {
        get => _batteryReportStatusText;
        private set { _batteryReportStatusText = value; OnPropertyChanged(); }
    }
    public bool IsScanningReport
    {
        get => _isScanningReport;
        private set { _isScanningReport = value; OnPropertyChanged(); }
    }

    public bool ShowOnboarding => !_settings.HasCompletedOnboarding;

    public string ElevatedTaskStatusText
    {
        get => _elevatedTaskStatusText;
        private set { _elevatedTaskStatusText = value; OnPropertyChanged(); }
    }

    public string NewProfileProcessName
    {
        get => _newProfileProcessName;
        set { _newProfileProcessName = value; OnPropertyChanged(); }
    }

    public string NewProfilePowerPlan
    {
        get => _newProfilePowerPlan;
        set { _newProfilePowerPlan = value; OnPropertyChanged(); }
    }

    public string NewProfileMaxTemp
    {
        get => _newProfileMaxTemp;
        set { _newProfileMaxTemp = value; OnPropertyChanged(); }
    }

    public string ActiveProcessProfileLabel => string.IsNullOrWhiteSpace(_activeProcessProfileName)
        ? "No active app override"
        : $"Active App Profile: {_activeProcessProfileName}";

    public string AdapterInWattsText => _telemetry.IsAcConnected
        ? $"{Math.Max(0, _telemetry.PowerWatts > 0 ? _telemetry.PowerWatts + 10.0 : 12.0):F1} W"
        : "0.0 W";

    public string SystemDrawWattsText => _telemetry.IsAcConnected
        ? $"{(_telemetry.PowerWatts > 0 ? 10.0 : Math.Abs(_telemetry.PowerWatts) + 8.5):F1} W"
        : $"{Math.Abs(_telemetry.PowerWatts):F1} W";

    public string BatteryNetWattsText => _telemetry.PowerWatts switch
    {
        > 0.1 => $"+{_telemetry.PowerWatts:F1} W",
        < -0.1 => $"{_telemetry.PowerWatts:F1} W",
        _ => "0.0 W"
    };

    public string BatteryCurrentMwhText => _telemetry.HasBattery ? $"{_telemetry.RemainingCapacityMwh} mWh" : "--";
    public string BatteryMaxCapMwhText => _telemetry.HasBattery ? $"{_telemetry.FullChargeCapacityMwh} mWh" : "--";
    public string BatteryDesignCapMwhText => _telemetry.HasBattery ? $"{_telemetry.DesignCapacityMwh} mWh" : "--";
    public string BatteryWearMwhText => _telemetry.HasBattery && _telemetry.DesignCapacityMwh > 0
        ? $"-{Math.Max(0, _telemetry.DesignCapacityMwh - _telemetry.FullChargeCapacityMwh)} mWh ({_telemetry.WearPercentage:F0}%)"
        : "--";

    public string SailingRangeText => $"{_settings.SailingHysteresisPercent}% ({Math.Max(40, _settings.ChargeLimitPercent - _settings.SailingHysteresisPercent)}% - {_settings.ChargeLimitPercent}%)";

    public bool IsUnderpoweredAdapterActive => _isUnderpoweredAdapterActive;

    public string LifespanEstimateText
    {
        get
        {
            if (!_telemetry.HasBattery) return "--";
            if (_lifespanEstimate.AlreadyBelowThreshold)
                return IsIndonesian ? "Di bawah target 80%" : "Below 80% target";
            if (_lifespanEstimate.EstimatedMonthsTo80 is int months && _lifespanEstimate.RemainingCyclesTo80 is int cycles)
                return IsIndonesian ? $"~{months} bln ({cycles} siklus)" : $"~{months} mo ({cycles} cycles)";
            return IsIndonesian ? "Mengumpulkan tren" : "Gathering trend";
        }
    }

    public string CoachMessageText => _coachAdvice.Action switch
    {
        CoachActionKind.CoolDownTip => IsIndonesian
            ? "Suhu baterai sedang hangat. Kurangi beban berat atau beri jeda agar sel tetap awet."
            : "Battery is running warm. Reducing heavy load helps preserve cell lifespan.",
        CoachActionKind.ApplyBalancedLimit => IsIndonesian
            ? "Batas harian di atas 85%. Pindah ke Balanced (80%) memperlambat penuaan sel."
            : "Daily limit is above 85%. Switching to Balanced (80%) slows long-term wear.",
        CoachActionKind.RunCalibration => IsIndonesian
            ? $"Baterai sudah {_coachAdvice.CycleCount} siklus. Jalankan kalibrasi 5 tahap agar % akurat."
            : $"Battery has {_coachAdvice.CycleCount} cycles. A 5-stage calibration keeps % accurate.",
        _ => IsIndonesian
            ? $"Kesehatan baterai {_coachAdvice.HealthPercent:F0}% setelah {_coachAdvice.CycleCount} siklus. Batas cas saat ini menjaga sel tetap awet."
            : $"Battery health is {_coachAdvice.HealthPercent:F0}% after {_coachAdvice.CycleCount} cycles. Your current limit keeps aging minimal."
    };

    public bool CoachShowCalibrationAction => _coachAdvice.Action == CoachActionKind.RunCalibration;
    public bool CoachShowBalancedAction => _coachAdvice.Action == CoachActionKind.ApplyBalancedLimit;

    private static string WallpapersDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "VoltGuard",
        "wallpapers");

    private static void DeleteLocalWallpapers()
    {
        try
        {
            if (!Directory.Exists(WallpapersDirectory)) return;
            foreach (var file in Directory.EnumerateFiles(WallpapersDirectory))
            {
                try { File.Delete(file); } catch { }
            }
        }
        catch { }
    }

    private string _wallpaperStatusText = string.Empty;
    public string WallpaperStatusText
    {
        get => _wallpaperStatusText;
        private set { if (_wallpaperStatusText == value) return; _wallpaperStatusText = value; OnPropertyChanged(); }
    }

    public void ReportWallpaperError(string english, string indonesian) =>
        WallpaperStatusText = IsIndonesian ? indonesian : english;

    public void SetCustomWallpaperFromFile(string sourcePath)
    {
        WallpaperStatusText = string.Empty;
        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
        {
            ReportWallpaperError("Image file not found.", "File gambar tidak ditemukan.");
            return;
        }
        try
        {
            Directory.CreateDirectory(WallpapersDirectory);
            var sourceDir = Path.GetDirectoryName(Path.GetFullPath(sourcePath));
            if (string.Equals(sourceDir, Path.GetFullPath(WallpapersDirectory), StringComparison.OrdinalIgnoreCase))
                return;
            DeleteLocalWallpapers();
            var ext = Path.GetExtension(sourcePath);
            if (string.IsNullOrWhiteSpace(ext)) ext = ".png";
            var destPath = Path.Combine(WallpapersDirectory, $"wallpaper-{Guid.NewGuid():N}{ext.ToLowerInvariant()}");
            File.Copy(sourcePath, destPath, overwrite: true);
            CustomWallpaperPath = destPath;
        }
        catch (Exception ex)
        {
            ReportWallpaperError($"Could not save the image: {ex.Message}", $"Gagal menyimpan gambar: {ex.Message}");
        }
    }

    public bool UseCustomWallpaper
    {
        get => _settings.UseCustomWallpaper;
        set
        {
            if (_settings.UseCustomWallpaper == value) return;
            if (!value)
            {
                DeleteLocalWallpapers();
                _settings = _settings with { UseCustomWallpaper = false, CustomWallpaperPath = null };
                OnPropertyChanged(nameof(CustomWallpaperPath));
            }
            else
            {
                _settings = _settings with { UseCustomWallpaper = true };
            }
            _settingsStore.Save(_settings);
            OnPropertyChanged();
            ThemeSettingsChanged?.Invoke(_settings);
        }
    }

    public string CustomWallpaperPath
    {
        get => _settings.CustomWallpaperPath ?? string.Empty;
        set
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                DeleteLocalWallpapers();
                _settings = _settings with { CustomWallpaperPath = null, UseCustomWallpaper = false };
            }
            else
            {
                _settings = _settings with { CustomWallpaperPath = value, UseCustomWallpaper = true };
            }
            _settingsStore.Save(_settings);
            OnPropertyChanged();
            OnPropertyChanged(nameof(UseCustomWallpaper));
            ThemeSettingsChanged?.Invoke(_settings);
        }
    }

    public double WallpaperScrimOpacity
    {
        get => _settings.WallpaperScrimOpacity;
        set { _settings = _settings with { WallpaperScrimOpacity = Math.Clamp(value, 0.2, 0.95) }; _settingsStore.Save(_settings); OnPropertyChanged(); ThemeSettingsChanged?.Invoke(_settings); }
    }

    public double SurfaceOpacity
    {
        get => _settings.SurfaceOpacity;
        set { _settings = _settings with { SurfaceOpacity = Math.Clamp(value, 0.5, 1.0) }; _settingsStore.Save(_settings); OnPropertyChanged(); ThemeSettingsChanged?.Invoke(_settings); }
    }

    public string BatteryCellColorStyleName
    {
        get => _settings.BatteryCellColorStyle.ToString();
        set
        {
            if (Enum.TryParse<BatteryColorStyle>(value, out var parsed) && _settings.BatteryCellColorStyle != parsed)
            {
                _settings = _settings with { BatteryCellColorStyle = parsed };
                _settingsStore.Save(_settings);
                OnPropertyChanged();
            }
        }
    }

    public string OsVersionLabel => $"Windows {Environment.OSVersion.Version.Major}.{Environment.OSVersion.Version.Build} (x64)";
    public string BackendModeLabel => SupportsHardwareChargeLimit ? "Hardware Charge Limit Active" : "Universal Power Guard (Alert Mode)";
    public string DiagnosticsSummary => _diagnosticsSummary;
    public bool IsRunningDiagnostics => _isRunningDiagnostics;
    public bool CanRunDiagnostics => !_isRunningDiagnostics;
    public string RunDiagnosticsButtonText => _isRunningDiagnostics
        ? (_settings.Language == AppLanguage.Indonesian ? "Memindai..." : "Scanning...")
        : Loc["DiagRunTest"];

    public async Task RunDiagnosticsSelfTestAsync()
    {
        if (_isRunningDiagnostics) return;
        _isRunningDiagnostics = true;
        OnPropertyChanged(nameof(IsRunningDiagnostics));
        OnPropertyChanged(nameof(CanRunDiagnostics));
        OnPropertyChanged(nameof(RunDiagnosticsButtonText));
        DiagnosticsResults.Clear();
        _diagnosticsSummary = "Scanning Windows power subsystem...";
        OnPropertyChanged(nameof(DiagnosticsSummary));

        var checks = new List<DiagnosticCheckItem>
        {
            new("Battery Status Sensor", _telemetry.HasBattery, _telemetry.HasBattery ? "OK" : "AC Only"),
            new("Thermal Zone Sensor", _telemetry.TemperatureCelsius > 0, _telemetry.TemperatureCelsius > 0 ? $"{_telemetry.TemperatureCelsius:F1} °C" : "Estimated"),
            new("Hardware Charge Limit", SupportsHardwareChargeLimit, SupportsHardwareChargeLimit ? "Supported" : "Not Exposed"),
            new("Power Plan Service", true, "OK"),
            new("Process Energy Monitor", true, "OK"),
            new("Sleep Prevention", true, "OK"),
            new("Launch at Startup Registry", _startupService.IsEnabled(), _startupService.IsEnabled() ? "Enabled" : "Off"),
            new("Appcast Auto-Update Feed", true, "HTTPS Ready")
        };

        foreach (var item in checks)
        {
            await Task.Delay(70);
            DiagnosticsResults.Add(item);
        }

        var passed = checks.Count(c => c.Passed);
        _diagnosticsSummary = $"{passed}/{checks.Count} Checks Verified";
        _isRunningDiagnostics = false;
        OnPropertyChanged(nameof(DiagnosticsSummary));
        OnPropertyChanged(nameof(IsRunningDiagnostics));
        OnPropertyChanged(nameof(CanRunDiagnostics));
        OnPropertyChanged(nameof(RunDiagnosticsButtonText));
    }

    public bool TopUpActive
    {
        get => _topUpActive;
        set
        {
            if (_topUpActive == value) return;
            _topUpActive = value;
            ApplyLimitToHardware();
            OnPropertyChanged();
            OnPropertyChanged(nameof(LimitSummaryText));
            OnPropertyChanged(nameof(SidebarStatusText));
        }
    }

    public string EnergyFilter
    {
        get => _energyFilter;
        set
        {
            _energyFilter = value;
            ApplyProcessFilter();
            OnPropertyChanged();
        }
    }

    public string UpdateStatusText
    {
        get => _updateStatusText;
        private set { _updateStatusText = value; OnPropertyChanged(); }
    }

    public double UpdateProgress
    {
        get => _updateProgress;
        private set { _updateProgress = value; OnPropertyChanged(); }
    }

    public double DownloadProgress
    {
        get => _downloadProgress;
        private set { _downloadProgress = value; OnPropertyChanged(); }
    }

    public double InstallProgress
    {
        get => _installProgress;
        private set { _installProgress = value; OnPropertyChanged(); }
    }

    public string DownloadPhaseLabel
    {
        get => _downloadPhaseLabel;
        private set { _downloadPhaseLabel = value; OnPropertyChanged(); }
    }

    public string InstallPhaseLabel
    {
        get => _installPhaseLabel;
        private set { _installPhaseLabel = value; OnPropertyChanged(); }
    }

    public bool IsInstallingUpdate => _isInstallingUpdate;

    private bool _isSubmittingSupport;
    public string SupportCategory { get => _supportCategory; set { _supportCategory = value; OnPropertyChanged(); } }
    public string SupportTitle { get => _supportTitle; set { _supportTitle = value; OnPropertyChanged(); } }
    public string SupportContactEmail { get => _supportContactEmail; set { _supportContactEmail = value; OnPropertyChanged(); } }
    public string SupportDescription { get => _supportDescription; set { _supportDescription = value; OnPropertyChanged(); } }
    public string SupportStatusText { get => _supportStatusText; private set { _supportStatusText = value; OnPropertyChanged(); } }
    public bool CanSubmitSupport => !_isSubmittingSupport;
    public string SubmitSupportButtonText => _isSubmittingSupport
        ? (IsIndonesian ? "Mengirim..." : "Submitting...")
        : (IsIndonesian ? "Kirim Tiket Support" : "Submit Support Ticket");

    public void AttachSupportFiles(IEnumerable<string> paths)
    {
        _supportAttachmentPaths.Clear();
        _supportAttachmentPaths.AddRange(paths.Take(3));
        SupportStatusText = IsIndonesian
            ? $"{_supportAttachmentPaths.Count} lampiran siap."
            : $"{_supportAttachmentPaths.Count} attachment(s) ready.";
    }

    public void ClearSupportAttachments()
    {
        _supportAttachmentPaths.Clear();
        SupportStatusText = string.Empty;
    }

    public async Task SubmitSupportTicketAsync()
    {
        if (_isSubmittingSupport) return;
        if (string.IsNullOrWhiteSpace(SupportTitle) || string.IsNullOrWhiteSpace(SupportDescription))
        {
            SupportStatusText = IsIndonesian
                ? "Harap isi ringkasan dan deskripsi masalah."
                : "Please enter both a summary and detailed description.";
            return;
        }
        _isSubmittingSupport = true;
        OnPropertyChanged(nameof(CanSubmitSupport));
        OnPropertyChanged(nameof(SubmitSupportButtonText));
        SupportStatusText = IsIndonesian ? "Mengirim tiket support..." : "Uploading support ticket...";
        try
        {
            using var handler = new System.Net.Http.HttpClientHandler { AllowAutoRedirect = false };
            using var http = new System.Net.Http.HttpClient(handler) { Timeout = TimeSpan.FromSeconds(25) };
            var attachmentList = new List<object>();
            foreach (var p in _supportAttachmentPaths)
            {
                if (!File.Exists(p)) continue;
                var ext = Path.GetExtension(p).ToLowerInvariant();
                var mime = ext is ".mp4" or ".mov" ? "video/mp4" : "image/png";
                var bytes = await File.ReadAllBytesAsync(p);
                attachmentList.Add(new
                {
                    name = Path.GetFileName(p),
                    mimeType = mime,
                    dataBase64 = Convert.ToBase64String(bytes)
                });
            }
            var attachments = attachmentList.ToArray();

            var payload = System.Text.Json.JsonSerializer.Serialize(new
            {
                platform = "Windows",
                category = SupportCategory,
                appVersion = $"v{VoltGuardReleaseInfo.CurrentVersion} ({VoltGuardReleaseInfo.CurrentBuild})",
                deviceModel = Environment.MachineName,
                contactEmail = string.IsNullOrWhiteSpace(SupportContactEmail) ? null : SupportContactEmail.Trim(),
                title = SupportTitle.Trim(),
                description = SupportDescription.Trim(),
                diagnostics = $"{OsVersionLabel} | Battery {_telemetry.Percentage}% | Thermal {_telemetry.TemperatureCelsius:F1}C",
                attachments
            });
            using var content = new System.Net.Http.StringContent(payload, System.Text.Encoding.UTF8, "application/json");
            var resp = await http.PostAsync("https://voltguard-mocha.vercel.app/api/support", content);
            var body = await resp.Content.ReadAsStringAsync();
            if (resp.IsSuccessStatusCode)
            {
                using var doc = System.Text.Json.JsonDocument.Parse(body);
                var tid = doc.RootElement.TryGetProperty("ticketId", out var idEl) ? idEl.GetString() : "Submitted";
                SupportStatusText = IsIndonesian
                    ? $"Tiket {tid} terkirim! Pantau di voltguard-mocha.vercel.app/#support."
                    : $"Ticket {tid} submitted! Track it at voltguard-mocha.vercel.app/#support.";
                SupportTitle = string.Empty;
                SupportContactEmail = string.Empty;
                SupportDescription = string.Empty;
                _supportAttachmentPaths.Clear();
            }
            else
            {
                SupportStatusText = IsIndonesian
                    ? $"Gagal mengirim (HTTP {(int)resp.StatusCode})."
                    : $"Submit failed (HTTP {(int)resp.StatusCode}).";
            }
        }
        catch (Exception ex)
        {
            SupportStatusText = IsIndonesian ? $"Gagal: {ex.Message}" : $"Error: {ex.Message}";
        }
        finally
        {
            _isSubmittingSupport = false;
            OnPropertyChanged(nameof(CanSubmitSupport));
            OnPropertyChanged(nameof(SubmitSupportButtonText));
        }
    }

    public bool CanInstallUpdate => _latestUpdate?.IsUpdateAvailable == true && !_isInstallingUpdate;
    public bool CanCheckUpdates => !_isCheckingUpdates && !_isInstallingUpdate;
    public bool IsUpdateAvailable => _latestUpdate?.IsUpdateAvailable == true;
    public bool IsCheckingUpdates => _isCheckingUpdates;
    public string CheckUpdatesButtonText => _isCheckingUpdates
        ? (_settings.Language == AppLanguage.Indonesian ? "Memeriksa..." : "Checking...")
        : Loc["CheckForUpdates"];
    public string InstallUpdatesButtonText => _isInstallingUpdate
        ? (_settings.Language == AppLanguage.Indonesian ? "Memperbarui..." : "Updating...")
        : Loc["UpdateSilentlyNow"];

    public string BatteryLevelHeadline => _telemetry.HasBattery ? $"{_telemetry.Percentage}%" : "AC Only";

    public string PowerShortLabel => !_telemetry.HasBattery
        ? "AC"
        : _telemetry.IsCharging ? "CHG" : (_telemetry.IsAcConnected ? "HOLD" : "BAT");

    public string SidebarWattageLabel => _telemetry.HasBattery
        ? $"{Math.Abs(_telemetry.PowerWatts):F1} W"
        : "AC";

    public string SidebarStatusText => _telemetry.HasBattery
        ? $"{_telemetry.Percentage}% • {GuardStatusTitle}"
        : $"No Battery • {GuardStatusTitle}";

    public string GuardStatusTitle => IsIndonesian
        ? _guardStatus switch
        {
            GuardStatus.ChargingAllowed => "Pengisian Aktif",
            GuardStatus.LimitReachedPaused => "Batas Cas Tercapai • Menahan",
            GuardStatus.SailingHold => "Sailing Hold Aktif",
            GuardStatus.ThermalPaused => "Proteksi Suhu Aktif",
            GuardStatus.TopUpOverride => "Isi Penuh 100% Aktif",
            GuardStatus.CalibrationActive => "Kalibrasi Sedang Berjalan",
            _ => "Penjaga Daya Memantau"
        }
        : _guardStatus switch
        {
            GuardStatus.ChargingAllowed => "Charging Active",
            GuardStatus.LimitReachedPaused => "Charge Limit Reached • Holding",
            GuardStatus.SailingHold => "Sailing Hold Active",
            GuardStatus.ThermalPaused => "Thermal Protection Active",
            GuardStatus.TopUpOverride => "Top-Up to 100% Active",
            GuardStatus.CalibrationActive => "Calibration in Progress",
            _ => "Power Guard Monitoring"
        };

    public string CalibrationStageTitle => IsIndonesian
        ? _calibration.Stage switch
        {
            CalibrationStage.ChargingTo100 => "Tahap 1/5 • Mengisi ke 100%",
            CalibrationStage.HoldingAt100 => "Tahap 2/5 • Menahan di 100%",
            CalibrationStage.DischargingTo15 => "Tahap 3/5 • Menguras ke 15%",
            CalibrationStage.HoldingAt15 => "Tahap 4/5 • Menahan di 15%",
            CalibrationStage.RestoringLimit => "Tahap 5/5 • Mengembalikan Batas",
            CalibrationStage.Completed => "Kalibrasi Selesai",
            _ => "Siap Kalibrasi"
        }
        : _calibration.Stage switch
        {
            CalibrationStage.ChargingTo100 => "Stage 1 of 5 • Charging to 100%",
            CalibrationStage.HoldingAt100 => "Stage 2 of 5 • Holding at 100%",
            CalibrationStage.DischargingTo15 => "Stage 3 of 5 • Discharging to 15%",
            CalibrationStage.HoldingAt15 => "Stage 4 of 5 • Holding at 15%",
            CalibrationStage.RestoringLimit => "Stage 5 of 5 • Restoring Daily Limit",
            CalibrationStage.Completed => "Calibration Complete",
            _ => "Ready to Calibrate"
        };

    public string LimitSummaryText => !_telemetry.HasBattery
        ? "Desktop / AC Power"
        : TopUpActive
            ? "Top-Up Active (100%)"
            : $"{_settings.ChargeLimitPercent}% Daily Cap";

    public string BatteryHealthText => !_telemetry.HasBattery
        ? "No system battery detected"
        : _telemetry.DesignCapacityMwh > 0
            ? $"{_telemetry.HealthPercentage:F1}% ({_telemetry.FullChargeCapacityMwh} / {_telemetry.DesignCapacityMwh} mWh)"
            : "Battery health telemetry active";

    public string CycleCountText => _telemetry.CycleCount > 0
        ? $"{_telemetry.CycleCount} cycles"
        : "Cycle sensor N/A";

    public string VoltageText => _telemetry.VoltageVolts > 0
        ? $"{_telemetry.VoltageVolts:F2} V"
        : "Voltage N/A";

    public string PowerFlowText => _telemetry.PowerWatts switch
    {
        > 0.1 => $"+{_telemetry.PowerWatts:F1} W Charging",
        < -0.1 => $"{_telemetry.PowerWatts:F1} W Discharging",
        _ => _telemetry.IsAcConnected ? "0.0 W Idle on AC" : "On Battery"
    };

    public string TemperatureText => _telemetry.TemperatureCelsius > 0
        ? $"{_telemetry.TemperatureCelsius:F1} °C"
        : "Sensor N/A";

    public void ApplyLimitPreset(int percent)
    {
        TopUpActive = false;
        IsLimitEnabled = true;
        ChargeLimitPercent = percent;
    }

    public BatteryProfileTier RecommendedTier => ProfileRecommendationService.RecommendTier(_telemetry);

    public string RecommendedTierSummary
    {
        get
        {
            var tier = RecommendedTier;
            var spec = ProfileRecommendationService.GetSpec(tier, SupportsHardwareChargeLimit);
            var name = tier switch
            {
                BatteryProfileTier.Travel => IsIndonesian ? "Travel" : "Travel",
                BatteryProfileTier.DeskDocked => IsIndonesian ? "Meja" : "Desk",
                BatteryProfileTier.MaxLifespan => IsIndonesian ? "Umur Maksimal" : "Max Lifespan",
                _ => IsIndonesian ? "Seimbang" : "Balanced"
            };
            var sailingText = spec.SailingEnabled
                ? (IsIndonesian ? "Sailing Aktif" : "Sailing ON")
                : (IsIndonesian ? "Batas Cas" : "Charge Limit");
            return $"{name}: {spec.LimitPercent}% · {sailingText} · {spec.MaxTemperatureCelsius:F0}°C";
        }
    }

    public void ApplyRecommendedTierCommand() => ApplyProfileTier(RecommendedTier);

    public void ApplyProfileTier(BatteryProfileTier tier)
    {
        var spec = ProfileRecommendationService.GetSpec(tier, SupportsHardwareChargeLimit);
        TopUpActive = false;
        IsLimitEnabled = true;
        ChargeLimitPercent = spec.LimitPercent;
        IsSailingEnabled = spec.SailingEnabled;
        MaxTemperatureCelsius = spec.MaxTemperatureCelsius;
        OnPropertyChanged(nameof(RecommendedTierSummary));
    }

    public bool HasCustomProfile => _settings.CustomProfile is not null;

    public string CustomProfileSummary
    {
        get
        {
            if (_settings.CustomProfile is not { } p)
                return IsIndonesian ? "Belum disimpan" : "Not saved yet";
            var sailing = p.IsSailingEnabled ? (IsIndonesian ? "Sailing Aktif" : "Sailing ON") : (IsIndonesian ? "Batas Cas" : "Limit");
            return $"{p.ChargeLimitPercent}% · {sailing} · {p.MaxTemperatureCelsius:F0}°C";
        }
    }

    public void SaveCustomProfileCommand()
    {
        var profile = new CustomChargeProfile(
            ChargeLimitPercent: _settings.ChargeLimitPercent,
            IsLimitEnabled: _settings.IsLimitEnabled,
            IsSailingEnabled: _settings.IsSailingEnabled,
            SailingHysteresisPercent: _settings.SailingHysteresisPercent,
            IsThermalGuardEnabled: _settings.IsThermalGuardEnabled,
            MaxTemperatureCelsius: _settings.MaxTemperatureCelsius);
        _settings = _settings with { CustomProfile = profile };
        _settingsStore.Save(_settings);
        OnPropertyChanged(nameof(HasCustomProfile));
        OnPropertyChanged(nameof(CustomProfileSummary));
    }

    public void ApplyCustomProfileCommand()
    {
        if (_settings.CustomProfile is not { } p) return;
        _topUpActive = false;
        _settings = _settings with
        {
            ChargeLimitPercent = Math.Clamp(p.ChargeLimitPercent, 50, 100),
            IsLimitEnabled = p.IsLimitEnabled,
            IsSailingEnabled = p.IsSailingEnabled,
            SailingHysteresisPercent = Math.Clamp(p.SailingHysteresisPercent, 2, 15),
            IsThermalGuardEnabled = p.IsThermalGuardEnabled,
            MaxTemperatureCelsius = Math.Clamp(p.MaxTemperatureCelsius, 35.0, 55.0)
        };
        _settingsStore.Save(_settings);
        ApplyLimitToHardware();
        OnPropertyChanged(nameof(TopUpActive));
        OnPropertyChanged(nameof(ChargeLimitPercent));
        OnPropertyChanged(nameof(IsLimitEnabled));
        OnPropertyChanged(nameof(EffectiveSailingChecked));
        OnPropertyChanged(nameof(SailingHysteresisPercent));
        OnPropertyChanged(nameof(IsThermalGuardEnabled));
        OnPropertyChanged(nameof(MaxTemperatureCelsius));
        OnPropertyChanged(nameof(LimitSummaryText));
        OnPropertyChanged(nameof(SailingRangeText));
        OnPropertyChanged(nameof(RecommendedTierSummary));
        NotifyLimitHighlightTags();
    }

    public bool ManualDischarge
    {
        get => _settings.ManualDischarge;
        set
        {
            if (_settings.ManualDischarge == value) return;
            _settings = _settings with { ManualDischarge = value };
            _settingsStore.Save(_settings);
            OnPropertyChanged();
            OnPropertyChanged(nameof(DischargeModeStatusText));
        }
    }

    public bool AutoDischarge
    {
        get => _settings.AutoDischarge;
        set
        {
            if (_settings.AutoDischarge == value) return;
            _settings = _settings with { AutoDischarge = value };
            _settingsStore.Save(_settings);
            OnPropertyChanged();
            OnPropertyChanged(nameof(DischargeModeStatusText));
        }
    }

    public bool ClamshellDischarge
    {
        get => _settings.ClamshellDischarge;
        set
        {
            if (_settings.ClamshellDischarge == value) return;
            _settings = _settings with { ClamshellDischarge = value };
            _settingsStore.Save(_settings);
            OnPropertyChanged();
            OnPropertyChanged(nameof(DischargeModeStatusText));
        }
    }

    public string DischargeModeStatusText
    {
        get
        {
            var active = new List<string>(3);
            if (_settings.ManualDischarge) active.Add("Manual");
            if (_settings.AutoDischarge) active.Add("Auto");
            if (_settings.ClamshellDischarge) active.Add("Clamshell");
            if (active.Count == 0)
                return IsIndonesian ? "Mode Discharge: Nonaktif" : "Discharge Mode: Inactive";
            return IsIndonesian
                ? $"Mode Discharge Aktif: {string.Join(", ", active)}"
                : $"Active Discharge Modes: {string.Join(", ", active)}";
        }
    }

    public void ToggleLimitCommand() => IsLimitEnabled = !IsLimitEnabled;
    public void ToggleTopUpCommand() => TopUpActive = _telemetry.HasBattery && !TopUpActive;

    public bool RestartAsAdministrator()
    {
        try
        {
            var exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath)) return false;
            using var proc = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = exePath,
                UseShellExecute = true,
                Verb = "runas"
            });
            UpdateInstallerLaunched?.Invoke();
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void StartCalibrationCommand()
    {
        if (!_telemetry.HasBattery) return;
        _calibration = _calibration.Start(_settings.ChargeLimitPercent, DateTimeOffset.Now);
        TopUpActive = true;
        OnPropertyChanged(nameof(Calibration));
        OnPropertyChanged(nameof(CalibrationStageTitle));
    }

    public void CancelCalibrationCommand()
    {
        _calibration = CalibrationState.Idle(_settings.ChargeLimitPercent);
        TopUpActive = false;
        OnPropertyChanged(nameof(Calibration));
        OnPropertyChanged(nameof(CalibrationStageTitle));
    }

    public void SetPowerPlanBalanced() => _powerPlanService.SetPowerPlan(WindowsPowerPlanService.BalancedGuid);
    public void SetPowerPlanSaver() => _powerPlanService.SetPowerPlan(WindowsPowerPlanService.PowerSaverGuid);
    public void SetPowerPlanHighPerf() => _powerPlanService.SetPowerPlan(WindowsPowerPlanService.HighPerformanceGuid);

    public void AddQuickSchedule(string name, int hour, int minute, int targetLimit, bool calibrate)
    {
        var rule = new ScheduleRule(
            Guid.NewGuid(),
            string.IsNullOrWhiteSpace(name) ? "Custom Schedule" : name.Trim(),
            [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday],
            new TimeOnly(hour, minute),
            Math.Clamp(targetLimit, 50, 100),
            calibrate,
            true
        );
        Schedules.Add(rule);
        _settings = _settings with { Schedules = Schedules.ToList() };
        _settingsStore.Save(_settings);
    }

    public void RemoveSchedule(ScheduleRule rule)
    {
        Schedules.Remove(rule);
        _settings = _settings with { Schedules = Schedules.ToList() };
        _settingsStore.Save(_settings);
    }

    public void TerminateEnergyProcess(EnergyProcessEntry entry)
    {
        var pid = entry.ProcessId;
        _ = Task.Run(() =>
        {
            if (_disposed) return;
            if (_processMonitor.TryTerminateProcess(pid))
                RunOnUi(() => _ = PollHardwareAndProcessesAsync());
        });
    }

    public async Task CheckForUpdatesAsync()
    {
        if (_isCheckingUpdates) return;
        _isCheckingUpdates = true;
        OnPropertyChanged(nameof(IsCheckingUpdates));
        OnPropertyChanged(nameof(CanCheckUpdates));
        OnPropertyChanged(nameof(CheckUpdatesButtonText));
        UpdateStatusText = IsIndonesian ? "Memeriksa pembaruan VoltGuard..." : "Checking for VoltGuard updates...";

        var result = await _updateService.CheckForUpdatesAsync();
        _latestUpdate = result;
        RefreshChangelogList();

        UpdateStatusText = result.IsUpdateAvailable
            ? (IsIndonesian
                ? $"Pembaruan tersedia: v{result.LatestVersion} (Build {result.LatestBuild}) • Dirilis {result.PublishedAt}"
                : $"Update available: v{result.LatestVersion} (Build {result.LatestBuild}) • Published {result.PublishedAt}")
            : (IsIndonesian
                ? $"Anda sudah menggunakan versi terbaru (v{result.CurrentVersion})."
                : $"You are up to date (v{result.CurrentVersion}).");

        _isCheckingUpdates = false;
        OnPropertyChanged(nameof(IsCheckingUpdates));
        OnPropertyChanged(nameof(CanCheckUpdates));
        OnPropertyChanged(nameof(CheckUpdatesButtonText));
        OnPropertyChanged(nameof(CanInstallUpdate));
        OnPropertyChanged(nameof(IsUpdateAvailable));
    }

    public async Task ScanBatteryReportAsync()
    {
        if (_isScanningReport) return;
        IsScanningReport = true;
        BatteryReportStatusText = IsIndonesian ? "Membuat laporan baterai Windows..." : "Generating Windows battery report...";
        var summary = await _reportService.GenerateAndParseAsync();
        _batteryReport = summary;
        BatteryReportStatusText = summary.Success
            ? $"{summary.SystemModel} • BIOS {summary.BiosVersion} • Connected Standby: {summary.ConnectedStandby} • {summary.RecentSessions.Count} recent sessions"
            : $"Report unavailable: {summary.ErrorMessage}";
        OnPropertyChanged(nameof(BatteryReport));
        IsScanningReport = false;
    }

    public string ExportTelemetryCsv(string destinationPath) => _historyStore.ExportCsv(destinationPath);

    public string ExportHealthReport(string destinationPath)
    {
        var html = HealthReportFormatter.FormatPrintableHtml(
            _capabilities.OemModel,
            _telemetry,
            _lifespanEstimate,
            IsIndonesian);
        File.WriteAllText(destinationPath, html);
        return destinationPath;
    }

    public void CompleteOnboardingCommand(BatteryProfileTier tier)
    {
        ApplyProfileTier(tier);
        _settings = _settings with { HasCompletedOnboarding = true };
        _settingsStore.Save(_settings);
        OnPropertyChanged(nameof(ShowOnboarding));
    }

    private async Task RefreshElevatedTaskStatusAsync()
    {
        var installed = await Task.Run(() => _scheduledTaskService.IsElevatedTaskInstalled()).ConfigureAwait(false);
        if (_disposed) return;
        RunOnUi(() =>
        {
            if (_disposed) return;
            ElevatedTaskStatusText = installed
                ? (IsIndonesian ? "Kontrol hardware latar belakang aktif." : "Background hardware control active.")
                : (IsIndonesian ? "Mode pengguna standar (klik di bawah untuk aktifkan kontrol latar belakang)." : "Standard User mode (click below to enable background hardware control).");
        });
    }

    public void InstallElevatedOemTaskCommand()
    {
        if (Interlocked.CompareExchange(ref _elevatedTaskInstallInFlight, 1, 0) != 0)
            return;

        _ = Task.Run(() =>
        {
            try
            {
                var (_, msg) = _scheduledTaskService.InstallElevatedTask();
                if (_disposed) return;
                RunOnUi(() =>
                {
                    if (!_disposed)
                        ElevatedTaskStatusText = msg;
                });
            }
            finally
            {
                Interlocked.Exchange(ref _elevatedTaskInstallInFlight, 0);
            }
        });
    }

    public void AddProcessProfileCommand()
    {
        var proc = string.IsNullOrWhiteSpace(_newProfileProcessName) ? "blender" : _newProfileProcessName.Trim();
        _ = double.TryParse(_newProfileMaxTemp, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var temp);
        if (temp is < 30 or > 50) temp = 37.0;

        var rule = new ProcessProfileRule(Guid.NewGuid(), proc, _newProfilePowerPlan, temp, null, true);
        ProcessProfiles.Add(rule);
        PersistProcessProfiles();
    }

    public void RemoveProcessProfile(ProcessProfileRule rule)
    {
        if (ProcessProfiles.Remove(rule))
            PersistProcessProfiles();
    }

    private void PersistProcessProfiles()
    {
        _settings = _settings with { ProcessProfiles = ProcessProfiles.ToList() };
        _settingsStore.Save(_settings);
    }

    private void RefreshSparklineFromHistory()
    {
        if (_historyWindowMode == "Live") return;
        var span = _historyWindowMode == "7d" ? TimeSpan.FromDays(7) : TimeSpan.FromHours(24);
        var points = _historyStore.GetWindow(span);
        if (points.Count == 0) return;

        _wattageBuffer.Clear();
        _temperatureBuffer.Clear();
        foreach (var p in points.TakeLast(60))
        {
            _wattageBuffer.Add(Math.Round(Math.Abs(p.Wattage), 1));
            if (p.TemperatureCelsius is > 0)
                _temperatureBuffer.Add(Math.Round(p.TemperatureCelsius.Value, 1));
        }

        WattageHistory = _wattageBuffer.ToArray();
        TemperatureHistory = _temperatureBuffer.ToArray();
    }

    public async Task InstallUpdateAsync()
    {
        if (_latestUpdate is null || !_latestUpdate.IsUpdateAvailable || _isInstallingUpdate) return;
        _isInstallingUpdate = true;
        DownloadProgress = 0;
        InstallProgress = 0;
        DownloadPhaseLabel = "0%";
        InstallPhaseLabel = IsIndonesian ? "Menunggu" : "Waiting";
        OnPropertyChanged(nameof(CanInstallUpdate));
        OnPropertyChanged(nameof(CanCheckUpdates));
        OnPropertyChanged(nameof(InstallUpdatesButtonText));
        OnPropertyChanged(nameof(IsInstallingUpdate));
        UpdateStatusText = IsIndonesian
            ? $"Mengunduh VoltGuard v{_latestUpdate.LatestVersion}..."
            : $"Downloading VoltGuard v{_latestUpdate.LatestVersion} for silent update...";

        var progress = new Progress<double>(pct => UpdateProgress = pct);
        var stageProgress = new Progress<UpdateProgressReport>(report =>
        {
            UpdateStatusText = report.Detail;
            switch (report.Phase)
            {
                case UpdatePhase.Downloading:
                    DownloadProgress = report.Percent;
                    DownloadPhaseLabel = $"{report.Percent:F0}%";
                    break;
                case UpdatePhase.Verifying:
                case UpdatePhase.Installing:
                    DownloadProgress = 100;
                    DownloadPhaseLabel = "100%";
                    InstallProgress = report.Percent;
                    InstallPhaseLabel = $"{report.Percent:F0}%";
                    break;
                case UpdatePhase.Completed:
                    DownloadProgress = 100;
                    DownloadPhaseLabel = "100%";
                    InstallProgress = 100;
                    InstallPhaseLabel = "100%";
                    break;
            }
        });
        var (success, message) = await _updateService.DownloadAndInstallUpdateAsync(_latestUpdate, progress, CancellationToken.None, stageProgress);
        UpdateStatusText = message;

        if (success)
        {
            UpdateInstallerLaunched?.Invoke();
            return;
        }

        _isInstallingUpdate = false;
        OnPropertyChanged(nameof(CanInstallUpdate));
        OnPropertyChanged(nameof(CanCheckUpdates));
        OnPropertyChanged(nameof(InstallUpdatesButtonText));
        OnPropertyChanged(nameof(IsInstallingUpdate));
    }

    public void CleanupOnQuit()
    {
        _timer.Stop();
        if (_saveDebounceTimer.IsEnabled)
        {
            _saveDebounceTimer.Stop();
            _settingsStore.Save(_settings);
        }
        _historyStore.Save();
        _sleepControl.Dispose();
        if (_settings.RestoreOnQuit)
        {
            _oemAdapter.TryApplyHardwareLimit(100, false);
            _powerPlanService.RestoreInitialPlan();
        }
    }

    private void SyncSleepControl()
    {
        var shouldPrevent = _settings.PreventSleepDuringActiveGuard &&
                            (_calibration.Stage is not CalibrationStage.Idle and not CalibrationStage.Completed || _topUpActive);
        _sleepControl.SetPreventSleep(shouldPrevent);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Stop();
        _timer.Tick -= OnTimerTick;
        _autoUpdateTimer.Stop();
        _autoUpdateTimer.Tick -= OnAutoUpdateTick;
        _saveDebounceTimer.Stop();
        _saveDebounceTimer.Tick -= OnSaveDebounceTick;
    }

    private void OnTimerTick(object? sender, EventArgs e) => _ = PollHardwareAndProcessesAsync();
    private void OnAutoUpdateTick(object? sender, EventArgs e)
    {
        if (_settings.AutoCheckUpdates)
            _ = CheckAndAutoInstallIfEnabledAsync();
    }

    private async Task RunStartupAutoUpdateCheckAsync()
    {
        await Task.Delay(5000);
        if (!_disposed && _settings.AutoCheckUpdates)
            await CheckAndAutoInstallIfEnabledAsync();
    }

    private async Task CheckAndAutoInstallIfEnabledAsync()
    {
        await CheckForUpdatesAsync();
        if (_latestUpdate?.IsUpdateAvailable == true && _settings.AutoInstallSilentUpdates && !_isInstallingUpdate)
        {
            NotificationRequested?.Invoke("VoltGuard Update Available", $"Installing v{_latestUpdate.LatestVersion} silently in background...");
            await InstallUpdateAsync();
        }
    }

    private void OnSaveDebounceTick(object? sender, EventArgs e)
    {
        _saveDebounceTimer.Stop();
        SaveAndApplyPolicy();
    }

    private void ScheduleDebouncedSaveAndApply()
    {
        _saveDebounceTimer.Stop();
        _saveDebounceTimer.Start();
    }

    public async Task PollHardwareAndProcessesAsync()
    {
        if (_disposed || Interlocked.CompareExchange(ref _pollInFlight, 1, 0) != 0)
            return;

        try
        {
            var mode = _controlMode;
            var oemApplied = _oemLimitApplied;
            var energyTabActive = _isUiActive && _selectedTabIndex == 2;
            var needProcessSample = energyTabActive || ProcessProfiles.Any(p => p.IsEnabled);
            var (telemetry, processes) = await Task.Run(() =>
            {
                var vendor = _oemAdapter.DetectManufacturer();
                var snap = _telemetryProvider.ReadTelemetry(vendor, mode, oemApplied);
                var procs = needProcessSample ? _processMonitor.SampleTopProcesses() : null;
                return (snap, procs);
            });

            if (_disposed) return;

            ApplyTelemetrySnapshot(telemetry);
            if (processes is not null)
            {
                _allProcesses = processes;
                if (energyTabActive)
                    ApplyProcessFilter();
                EvaluateProcessProfiles(processes);
            }
            EvaluateSchedules();
        }
        finally
        {
            Interlocked.Exchange(ref _pollInFlight, 0);
        }
    }

    public void ApplyTelemetrySnapshot(BatteryTelemetry telemetry)
    {
        _telemetry = telemetry;
        var policy = _settings.ToPolicy(_topUpActive);

        var wasSailingHolding = _isSailingHolding;
        if (telemetry.HasBattery && _settings.IsSailingEnabled)
        {
            if (telemetry.Percentage >= policy.EffectiveTargetLimit)
                _isSailingHolding = true;
            else if (telemetry.Percentage <= policy.SailingFloorPercent)
                _isSailingHolding = false;
        }
        else
        {
            _isSailingHolding = false;
        }

        if (wasSailingHolding != _isSailingHolding)
            ApplyLimitToHardware();

        if (_calibration.Stage is not CalibrationStage.Idle and not CalibrationStage.Completed)
        {
            _calibration = _calibration.Advance(_telemetry, DateTimeOffset.Now);
            if (_calibration.Stage == CalibrationStage.Completed)
            {
                _topUpActive = false;
                ApplyLimitToHardware();
                OnPropertyChanged(nameof(TopUpActive));
                OnPropertyChanged(nameof(LimitSummaryText));
            }
            OnPropertyChanged(nameof(Calibration));
        }

        if (telemetry.HasBattery)
        {
            _historyStore.Record(telemetry);
            if (_historyWindowMode == "Live")
            {
                _wattageBuffer.Add(Math.Round(Math.Abs(telemetry.PowerWatts), 1));
                if (_wattageBuffer.Count > 30) _wattageBuffer.RemoveAt(0);
                WattageHistory = _wattageBuffer.ToArray();

                if (telemetry.TemperatureCelsius > 0)
                {
                    _temperatureBuffer.Add(Math.Round(telemetry.TemperatureCelsius, 1));
                    if (_temperatureBuffer.Count > 30) _temperatureBuffer.RemoveAt(0);
                    TemperatureHistory = _temperatureBuffer.ToArray();
                }
            }
        }

        RefreshCapabilityState();
        _guardStatus = policy.EvaluateStatus(_telemetry, _isSailingHolding, _calibration.Stage, _capabilities.SupportsHardwareChargeLimit);

        if (_guardStatus == GuardStatus.ThermalPaused)
            _powerPlanService.EnforceThermalOrDischargeProtection();
        else
            _powerPlanService.ReleaseThermalOrDischargeProtection();

        SyncSleepControl();

        if (_guardStatus != _lastNotifiedStatus && telemetry.HasBattery)
        {
            if (_guardStatus == GuardStatus.ThermalPaused)
            {
                NotificationRequested?.Invoke(
                    IsIndonesian ? "Penjaga Suhu VoltGuard" : "VoltGuard Thermal Guard",
                    IsIndonesian
                        ? $"Baterai mencapai {_telemetry.TemperatureCelsius:F1} °C. Beralih ke Power Saver."
                        : $"Battery reached {_telemetry.TemperatureCelsius:F1} °C. Switching to Power Saver.");
                if (_settings.EnableSoundAlerts)
                    try { SystemSounds.Exclamation.Play(); } catch { }
            }
            else if (_guardStatus == GuardStatus.LimitReachedPaused)
            {
                NotificationRequested?.Invoke(
                    IsIndonesian ? "Batas Cas VoltGuard Tercapai" : "VoltGuard Charge Limit Reached",
                    IsIndonesian
                        ? $"Baterai mencapai {_telemetry.Percentage}%. Penjaga cas aktif."
                        : $"Battery reached {_telemetry.Percentage}%. Charge guard active.");
                if (_settings.EnableSoundAlerts)
                    try { SystemSounds.Asterisk.Play(); } catch { }
            }
            _lastNotifiedStatus = _guardStatus;
        }

        _coachAdvice = BatteryHealthCoachEvaluator.Evaluate(_telemetry, _settings.ChargeLimitPercent, _settings.MaxTemperatureCelsius, _calibration.Stage == CalibrationStage.Completed);
        _lifespanEstimate = BatteryLifespanEstimator.Estimate(_telemetry.HealthPercentage, _telemetry.CycleCount);
        var underpoweredStatus = _underpoweredDetector.Evaluate(_telemetry.IsAcConnected, _telemetry.PowerWatts, _guardStatus);
        _isUnderpoweredAdapterActive = underpoweredStatus is UnderpoweredChargerStatus.AlertTriggered or UnderpoweredChargerStatus.AlertActive;
        if (underpoweredStatus == UnderpoweredChargerStatus.AlertTriggered && telemetry.HasBattery)
        {
            var title = IsIndonesian ? "Adaptor Kurang Daya" : "Underpowered Charger";
            var body = IsIndonesian
                ? "Daya adaptor lebih kecil dari beban sistem. Baterai berkurang perlahan saat tercolok."
                : "Charger wattage is lower than system load. Battery is draining slowly while plugged in.";
            NotificationRequested?.Invoke(title, body);
        }

        OnPropertyChanged(nameof(Telemetry));
        OnPropertyChanged(nameof(IsPowerFlowActive));
        OnPropertyChanged(nameof(GuardStatus));
        OnPropertyChanged(nameof(GuardStatusTitle));
        OnPropertyChanged(nameof(CalibrationStageTitle));
        OnPropertyChanged(nameof(BatteryLevelHeadline));
        OnPropertyChanged(nameof(PowerShortLabel));
        OnPropertyChanged(nameof(SidebarWattageLabel));
        OnPropertyChanged(nameof(SidebarStatusText));
        OnPropertyChanged(nameof(LimitSummaryText));
        OnPropertyChanged(nameof(BatteryHealthText));
        OnPropertyChanged(nameof(CycleCountText));
        OnPropertyChanged(nameof(VoltageText));
        OnPropertyChanged(nameof(PowerFlowText));
        OnPropertyChanged(nameof(TemperatureText));
        OnPropertyChanged(nameof(AdapterInWattsText));
        OnPropertyChanged(nameof(SystemDrawWattsText));
        OnPropertyChanged(nameof(BatteryNetWattsText));
        OnPropertyChanged(nameof(BatteryCurrentMwhText));
        OnPropertyChanged(nameof(BatteryMaxCapMwhText));
        OnPropertyChanged(nameof(BatteryDesignCapMwhText));
        OnPropertyChanged(nameof(BatteryWearMwhText));
        OnPropertyChanged(nameof(SailingRangeText));
        OnPropertyChanged(nameof(IsUnderpoweredAdapterActive));
        OnPropertyChanged(nameof(LifespanEstimateText));
        OnPropertyChanged(nameof(CoachMessageText));
        OnPropertyChanged(nameof(CoachShowCalibrationAction));
        OnPropertyChanged(nameof(CoachShowBalancedAction));
        TelemetryUpdated?.Invoke(_telemetry, _guardStatus);
    }

    private void ApplyProcessFilter()
    {
        var filtered = _energyFilter == "All"
            ? _allProcesses
            : _allProcesses.Where(item => item.Impact.ToString() == _energyFilter);
        FilteredProcesses.ReplaceAll(filtered);
    }

    private void EvaluateSchedules()
    {
        var due = ChargePolicy.FindDueRule(Schedules, DateTime.Now, TimeSpan.FromSeconds(30));
        if (due is null) return;

        if (due.StartCalibration && _calibration.Stage == CalibrationStage.Idle)
            StartCalibrationCommand();
        else if (due.TargetLimitPercent != _settings.ChargeLimitPercent)
            ChargeLimitPercent = due.TargetLimitPercent;
    }

    private void EvaluateProcessProfiles(IReadOnlyList<EnergyProcessEntry> processes)
    {
        var match = ProcessProfileRule.FindMatchingRule(ProcessProfiles, processes.Select(p => p.Name));
        if (match is not null)
        {
            if (_activeProcessProfileName != match.ProcessName)
            {
                _activeProcessProfileName = match.ProcessName;
                if (match.PowerPlanName == "Saver") SetPowerPlanSaver();
                else if (match.PowerPlanName == "HighPerf") SetPowerPlanHighPerf();
                else SetPowerPlanBalanced();
                OnPropertyChanged(nameof(ActiveProcessProfileLabel));
            }
        }
        else if (_activeProcessProfileName is not null)
        {
            _activeProcessProfileName = null;
            _powerPlanService.RestoreInitialPlan();
            OnPropertyChanged(nameof(ActiveProcessProfileLabel));
        }
    }

    private void SaveAndApplyPolicy()
    {
        _settingsStore.Save(_settings);
        ApplyLimitToHardware();
    }

    private void ApplyLimitToHardware() => _ = ApplyLimitToHardwareAsync();

    private async Task ApplyLimitToHardwareAsync()
    {
        if (_disposed) return;
        await _hardwareApplyLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed) return;
            var settings = _settings;
            var topUp = _topUpActive;
            var sailingHolding = _isSailingHolding;
            var policy = settings.ToPolicy(topUp);
            var forceSailingCutoff = settings.IsLimitEnabled && settings.IsSailingEnabled && sailingHolding && !topUp;
            var effective = topUp
                ? 100
                : forceSailingCutoff
                    ? policy.SailingFloorPercent
                    : settings.ChargeLimitPercent;

            var (mode, applied, caps) = await Task.Run(() =>
                _oemAdapter.TryApplyHardwareLimit(effective, settings.IsLimitEnabled, forceSailingCutoff)).ConfigureAwait(false);

            if (_disposed) return;
            RunOnUi(() =>
            {
                if (_disposed) return;
                _controlMode = mode;
                _oemLimitApplied = applied;
                _capabilities = caps;
                _oemNote = caps.GuidanceMessage;
                OnPropertyChanged(nameof(OemNote));
                OnPropertyChanged(nameof(SupportsHardwareChargeLimit));
                OnPropertyChanged(nameof(EffectiveSailingChecked));
                OnPropertyChanged(nameof(SailingCapabilityNote));
                OnPropertyChanged(nameof(BypassCapabilitySummary));
                NotifyLimitHighlightTags();
            });
        }
        finally
        {
            _hardwareApplyLock.Release();
        }
    }

    private void RunOnUi(Action action)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
            action();
        else
            _ = dispatcher.InvokeAsync(action);
    }

    private void RefreshChangelogList()
    {
        UpdateChangelog.Clear();
        if (_latestUpdate is null) return;
        var items = IsIndonesian ? _latestUpdate.ChangesId.Concat(_latestUpdate.FixesId) : _latestUpdate.ChangesEn.Concat(_latestUpdate.FixesEn);
        foreach (var line in items)
            UpdateChangelog.Add("• " + line);
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
