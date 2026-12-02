using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using VoltGuard.App.ViewModels;
using VoltGuard.Domain;

namespace VoltGuard.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _vm = viewModel;
        DataContext = _vm;
        _vm.PropertyChanged += OnViewModelPropertyChanged;
        Loaded += (_, _) =>
        {
            ApplyWallpaper();
            UpdateUiActive();
        };
        IsVisibleChanged += (_, _) => UpdateUiActive();
        StateChanged += (_, _) => UpdateUiActive();
    }

    private void UpdateUiActive()
    {
        _vm.IsUiActive = IsVisible && WindowState != WindowState.Minimized;
        if (!IsVisible)
        {
            if (WallpaperImage.Source != null)
                WallpaperImage.Source = null;
        }
        else if (WallpaperImage.Source == null && _vm.UseCustomWallpaper)
        {
            ApplyWallpaper();
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.WallpaperScrimOpacity))
        {
            WallpaperScrim.Opacity = _vm.WallpaperScrimOpacity;
            return;
        }

        if (e.PropertyName is nameof(MainViewModel.UseCustomWallpaper)
            or nameof(MainViewModel.CustomWallpaperPath))
            ApplyWallpaper();
    }

    private void ApplyWallpaper()
    {
        var path = _vm.CustomWallpaperPath;
        if (!_vm.UseCustomWallpaper || string.IsNullOrWhiteSpace(path) || !System.IO.File.Exists(path))
        {
            WallpaperImage.Source = null;
            WallpaperImage.Visibility = Visibility.Collapsed;
            WallpaperScrim.Visibility = Visibility.Collapsed;
            return;
        }

        try
        {
            var bmp = new System.Windows.Media.Imaging.BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = 1920;
            bmp.EndInit();
            bmp.Freeze();
            WallpaperImage.Source = bmp;
            WallpaperScrim.Opacity = _vm.WallpaperScrimOpacity;
            WallpaperImage.Visibility = Visibility.Visible;
            WallpaperScrim.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            WallpaperImage.Source = null;
            WallpaperImage.Visibility = Visibility.Collapsed;
            WallpaperScrim.Visibility = Visibility.Collapsed;
            _vm.ReportWallpaperError($"This image cannot be displayed: {ex.Message}", $"Gambar ini tidak bisa ditampilkan: {ex.Message}");
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Keep guard running in the system tray when the window is closed
        e.Cancel = true;
        Hide();
    }

    private void OnTabSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.Source, MainTabs) || !SystemParameters.ClientAreaAnimation) return;

        var fade = new DoubleAnimation(0.55, 1.0, TimeSpan.FromMilliseconds(210))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        var slide = new DoubleAnimation(8.0, 0.0, TimeSpan.FromMilliseconds(210))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        MainTabs.BeginAnimation(OpacityProperty, fade);
        TabSlideTransform.BeginAnimation(TranslateTransform.YProperty, slide);
    }

    private void OnBatteryCellLimitChanged(int newLimit) => _vm.ApplyLimitPreset(newLimit);
    private void OnCycleThemeClick(object sender, RoutedEventArgs e) => _vm.CycleThemeCommand();
    private void OnTopUpClick(object sender, RoutedEventArgs e) => _vm.ToggleTopUpCommand();
    private void OnOpenOemAppClick(object sender, RoutedEventArgs e) => _vm.OpenOemPowerAppCommand();
    private void OnRestartAsAdminClick(object sender, RoutedEventArgs e) => _vm.RestartAsAdministrator();
    private void OnToggleGuardClick(object sender, RoutedEventArgs e) => _vm.ToggleLimitCommand();
    private void OnPreset60Click(object sender, RoutedEventArgs e) => _vm.ApplyLimitPreset(60);
    private void OnPreset70Click(object sender, RoutedEventArgs e) => _vm.ApplyLimitPreset(70);
    private void OnPreset80Click(object sender, RoutedEventArgs e) => _vm.ApplyLimitPreset(80);
    private void OnPreset90Click(object sender, RoutedEventArgs e) => _vm.ApplyLimitPreset(90);
    private void OnPreset100Click(object sender, RoutedEventArgs e) => _vm.ApplyLimitPreset(100);
    private void OnApplyRecommendedTierClick(object sender, RoutedEventArgs e) => _vm.ApplyRecommendedTierCommand();
    private void OnTierTravelClick(object sender, RoutedEventArgs e) => _vm.ApplyProfileTier(BatteryProfileTier.Travel);
    private void OnTierBalancedClick(object sender, RoutedEventArgs e) => _vm.ApplyProfileTier(BatteryProfileTier.Balanced);
    private void OnTierDeskClick(object sender, RoutedEventArgs e) => _vm.ApplyProfileTier(BatteryProfileTier.DeskDocked);
    private void OnTierMaxLifespanClick(object sender, RoutedEventArgs e) => _vm.ApplyProfileTier(BatteryProfileTier.MaxLifespan);
    private void OnSaveCustomProfileClick(object sender, RoutedEventArgs e) => _vm.SaveCustomProfileCommand();
    private void OnApplyCustomProfileClick(object sender, RoutedEventArgs e) => _vm.ApplyCustomProfileCommand();
    private void OnThermalPresetAcClick(object sender, RoutedEventArgs e) => _vm.MaxTemperatureCelsius = 40.0;
    private void OnThermalPresetTropicalClick(object sender, RoutedEventArgs e) => _vm.MaxTemperatureCelsius = 44.0;
    private void OnAttachSupportMediaClick(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Multiselect = true,
            Filter = "Images & Videos|*.png;*.jpg;*.jpeg;*.webp;*.mp4;*.mov|All Files|*.*"
        };
        if (dlg.ShowDialog() == true)
        {
            _vm.AttachSupportFiles(dlg.FileNames);
        }
    }
    private void OnClearSupportMediaClick(object sender, RoutedEventArgs e) => _vm.ClearSupportAttachments();

    private void OnSidebarSupportClick(object sender, RoutedEventArgs e)
    {
        _vm.SelectedTabIndex = 5;
        Dispatcher.BeginInvoke(new Action(() => SupportSectionCard.BringIntoView()), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private async void OnSubmitSupportClick(object sender, RoutedEventArgs e) => await _vm.SubmitSupportTicketAsync();
    private void OnPowerSaverClick(object sender, RoutedEventArgs e) => _vm.SetPowerPlanSaver();
    private void OnBalancedPlanClick(object sender, RoutedEventArgs e) => _vm.SetPowerPlanBalanced();
    private void OnHighPerfPlanClick(object sender, RoutedEventArgs e) => _vm.SetPowerPlanHighPerf();
    private void OnStartCalibrationClick(object sender, RoutedEventArgs e) => _vm.StartCalibrationCommand();
    private void OnCancelCalibrationClick(object sender, RoutedEventArgs e) => _vm.CancelCalibrationCommand();

    private void OnThemeObsidianClick(object sender, RoutedEventArgs e) => _vm.SelectedTheme = AppThemeMode.ObsidianSlate;
    private void OnThemePaperClick(object sender, RoutedEventArgs e) => _vm.SelectedTheme = AppThemeMode.PaperLight;
    private void OnThemeNordicClick(object sender, RoutedEventArgs e) => _vm.SelectedTheme = AppThemeMode.NordicMist;
    private void OnThemeAmberClick(object sender, RoutedEventArgs e) => _vm.SelectedTheme = AppThemeMode.MidnightAmber;

    private void OnAccentEmeraldClick(object sender, RoutedEventArgs e) => _vm.AccentHex = "#10B981";
    private void OnAccentAmberClick(object sender, RoutedEventArgs e) => _vm.AccentHex = "#F59E0B";
    private void OnAccentSkyClick(object sender, RoutedEventArgs e) => _vm.AccentHex = "#0EA5E9";
    private void OnAccentRoseClick(object sender, RoutedEventArgs e) => _vm.AccentHex = "#EC4899";

    private void OnAddQuickScheduleClick(object sender, RoutedEventArgs e) =>
        _vm.AddCustomScheduleCommand();

    private void OnRemoveScheduleClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ScheduleRule rule })
            _vm.RemoveSchedule(rule);
    }

    private void OnKillProcessClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: EnergyProcessEntry entry })
            _vm.TerminateEnergyProcess(entry);
    }

    private async void OnCheckUpdatesClick(object sender, RoutedEventArgs e) =>
        await _vm.CheckForUpdatesAsync();

    private async void OnInstallUpdateClick(object sender, RoutedEventArgs e) =>
        await _vm.InstallUpdateAsync();

    private async void OnScanBatteryReportClick(object sender, RoutedEventArgs e) =>
        await _vm.ScanBatteryReportAsync();

    private void OnHistoryLiveClick(object sender, RoutedEventArgs e) => _vm.HistoryWindowMode = "Live";
    private void OnHistory24hClick(object sender, RoutedEventArgs e) => _vm.HistoryWindowMode = "24h";
    private void OnHistory7dClick(object sender, RoutedEventArgs e) => _vm.HistoryWindowMode = "7d";
    private void OnJumpToUpdatesClick(object sender, RoutedEventArgs e) => _vm.SelectedTabIndex = 6;
    private void OnMinimizeWindowClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnMaximizeWindowClick(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void OnCloseToTrayClick(object sender, RoutedEventArgs e) => Hide();
    private void OnInstallElevatedTaskClick(object sender, RoutedEventArgs e) => _vm.InstallElevatedOemTaskCommand();
    private void OnAddProcessProfileClick(object sender, RoutedEventArgs e) => _vm.AddProcessProfileCommand();
    private void OnRemoveProcessProfileClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ProcessProfileRule rule })
            _vm.RemoveProcessProfile(rule);
    }
    private void OnOnboardingDesk80Click(object sender, RoutedEventArgs e) => _vm.CompleteOnboardingCommand(BatteryProfileTier.Balanced);
    private void OnOnboardingTravel100Click(object sender, RoutedEventArgs e) => _vm.CompleteOnboardingCommand(BatteryProfileTier.Travel);
    private void OnOnboardingStorage60Click(object sender, RoutedEventArgs e) => _vm.CompleteOnboardingCommand(BatteryProfileTier.MaxLifespan);
    private void OnSetEnglishClick(object sender, RoutedEventArgs e) => _vm.IsIndonesian = false;
    private void OnSetIndonesianClick(object sender, RoutedEventArgs e) => _vm.IsIndonesian = true;
    private void OnQuitAppClick(object sender, RoutedEventArgs e) => System.Windows.Application.Current.Shutdown();
    private async void OnRunDiagnosticsClick(object sender, RoutedEventArgs e) => await _vm.RunDiagnosticsSelfTestAsync();
    private void OnCoachCalibrationClick(object sender, RoutedEventArgs e) => _vm.SelectedTabIndex = 3;
    private void OnCoachBalancedClick(object sender, RoutedEventArgs e) => _vm.ApplyLimitPreset(80);

    private void OnChooseWallpaperClick(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Images (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp"
        };
        if (dlg.ShowDialog() == true)
            _vm.SetCustomWallpaperFromFile(dlg.FileName);
    }

    private void OnClearWallpaperClick(object sender, RoutedEventArgs e)
    {
        _vm.UseCustomWallpaper = false;
        _vm.CustomWallpaperPath = string.Empty;
    }

    private void OnExportCsvClick(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "CSV Files (*.csv)|*.csv",
            FileName = $"voltguard-telemetry-{DateTime.Now:yyyyMMdd-HHmm}.csv",
            DefaultExt = ".csv"
        };
        if (dialog.ShowDialog() == true)
            _vm.ExportTelemetryCsv(dialog.FileName);
    }

    private void OnExportReportClick(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "HTML Report (*.html)|*.html",
            FileName = $"voltguard-health-report-{DateTime.Now:yyyyMMdd}.html",
            DefaultExt = ".html"
        };
        if (dialog.ShowDialog() == true)
        {
            var path = _vm.ExportHealthReport(dialog.FileName);
            try
            {
                using var _ = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = path,
                    UseShellExecute = true
                });
            }
            catch
            {
                // Ignore shell launch error if headless or default browser unavailable.
            }
        }
    }
}
