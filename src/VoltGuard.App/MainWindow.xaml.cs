using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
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
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Keep guard running in the system tray when the window is closed
        e.Cancel = true;
        Hide();
    }

    private void OnTopUpClick(object sender, RoutedEventArgs e) => _vm.ToggleTopUpCommand();
    private void OnToggleGuardClick(object sender, RoutedEventArgs e) => _vm.ToggleLimitCommand();
    private void OnPowerSaverClick(object sender, RoutedEventArgs e) => _vm.SetPowerPlanSaver();
    private void OnBalancedPlanClick(object sender, RoutedEventArgs e) => _vm.SetPowerPlanBalanced();
    private void OnStartCalibrationClick(object sender, RoutedEventArgs e) => _vm.StartCalibrationCommand();
    private void OnCancelCalibrationClick(object sender, RoutedEventArgs e) => _vm.CancelCalibrationCommand();

    private void OnAddQuickScheduleClick(object sender, RoutedEventArgs e) =>
        _vm.AddQuickSchedule("Weekday Desk", 8, 30, 80, false);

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
}
