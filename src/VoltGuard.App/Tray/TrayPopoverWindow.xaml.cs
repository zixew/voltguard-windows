using System.Windows;
using VoltGuard.App.ViewModels;

namespace VoltGuard.App.Tray;

public partial class TrayPopoverWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly Action _openDashboard;
    private readonly Action _quitApp;

    public TrayPopoverWindow(MainViewModel viewModel, Action openDashboard, Action quitApp)
    {
        InitializeComponent();
        _vm = viewModel;
        _openDashboard = openDashboard;
        _quitApp = quitApp;
        DataContext = _vm;
        Deactivated += (_, _) => Hide();
    }

    public void ToggleNearTaskbar()
    {
        if (IsVisible)
        {
            Hide();
            return;
        }

        var workArea = SystemParameters.WorkArea;
        UpdateLayout();
        Left = Math.Max(workArea.Left + 8, workArea.Right - Width - 12);
        Top = Math.Max(workArea.Top + 8, workArea.Bottom - ActualHeight - 12);
        Show();
        Activate();
    }

    private void OnOpenDashboardClick(object sender, RoutedEventArgs e)
    {
        Hide();
        _openDashboard();
    }

    private void OnPreset60Click(object sender, RoutedEventArgs e) => _vm.ApplyLimitPreset(60);
    private void OnPreset80Click(object sender, RoutedEventArgs e) => _vm.ApplyLimitPreset(80);
    private void OnPreset100Click(object sender, RoutedEventArgs e) => _vm.ApplyLimitPreset(100);
    private void OnTopUpClick(object sender, RoutedEventArgs e) => _vm.ToggleTopUpCommand();
    private void OnToggleGuardClick(object sender, RoutedEventArgs e) => _vm.ToggleLimitCommand();
    private void OnPowerSaverClick(object sender, RoutedEventArgs e) => _vm.SetPowerPlanSaver();
    private void OnBalancedPlanClick(object sender, RoutedEventArgs e) => _vm.SetPowerPlanBalanced();
    private void OnHighPerfPlanClick(object sender, RoutedEventArgs e) => _vm.SetPowerPlanHighPerf();

    private void OnQuitClick(object sender, RoutedEventArgs e)
    {
        Hide();
        _quitApp();
    }
}
