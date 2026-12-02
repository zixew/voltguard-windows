using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace VoltGuard.App.Controls;

public partial class PowerTopologyCard : System.Windows.Controls.UserControl
{
    private readonly DispatcherTimer _flowTimer;
    private Window? _hostWindow;
    private double _progress;

    public static readonly DependencyProperty IsAcConnectedProperty =
        DependencyProperty.Register(nameof(IsAcConnected), typeof(bool), typeof(PowerTopologyCard),
            new PropertyMetadata(true, OnChanged));

    public static readonly DependencyProperty IsChargingProperty =
        DependencyProperty.Register(nameof(IsCharging), typeof(bool), typeof(PowerTopologyCard),
            new PropertyMetadata(false, OnChanged));

    public static readonly DependencyProperty BatteryTextProperty =
        DependencyProperty.Register(nameof(BatteryText), typeof(string), typeof(PowerTopologyCard),
            new PropertyMetadata("80%", OnChanged));

    public static readonly DependencyProperty SystemTextProperty =
        DependencyProperty.Register(nameof(SystemText), typeof(string), typeof(PowerTopologyCard),
            new PropertyMetadata("0.0 W", OnChanged));

    public bool IsAcConnected
    {
        get => (bool)GetValue(IsAcConnectedProperty);
        set => SetValue(IsAcConnectedProperty, value);
    }

    public bool IsCharging
    {
        get => (bool)GetValue(IsChargingProperty);
        set => SetValue(IsChargingProperty, value);
    }

    public string BatteryText
    {
        get => (string)GetValue(BatteryTextProperty);
        set => SetValue(BatteryTextProperty, value);
    }

    public string SystemText
    {
        get => (string)GetValue(SystemTextProperty);
        set => SetValue(SystemTextProperty, value);
    }

    public PowerTopologyCard()
    {
        InitializeComponent();
        _flowTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _flowTimer.Tick += OnFlowTick;

        IsVisibleChanged += (_, _) => UpdateTimerState();
        Loaded += (_, _) =>
        {
            if (_hostWindow is null && Window.GetWindow(this) is { } win)
            {
                _hostWindow = win;
                win.StateChanged += OnHostStateChanged;
            }
            UpdateTimerState();
        };
        Unloaded += (_, _) =>
        {
            _flowTimer.Stop();
            if (_hostWindow is not null)
            {
                _hostWindow.StateChanged -= OnHostStateChanged;
                _hostWindow = null;
            }
        };
        LeftFlowCanvas.SizeChanged += (_, e) => LeftLine.X2 = e.NewSize.Width;
        RightFlowCanvas.SizeChanged += (_, e) => RightLine.X2 = e.NewSize.Width;
        UpdateLabels();
    }

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PowerTopologyCard card)
        {
            card.UpdateLabels();
            card.UpdateTimerState();
        }
    }

    private void UpdateLabels()
    {
        AcLabel.Text = IsAcConnected ? "Online" : "Unplugged";
        SystemLabel.Text = SystemText;
        BatteryLabel.Text = BatteryText;
    }

    private void OnHostStateChanged(object? sender, EventArgs e) => UpdateTimerState();

    private void UpdateTimerState()
    {
        var isMinimized = (_hostWindow ?? Window.GetWindow(this))?.WindowState == WindowState.Minimized;
        if (!IsVisible || isMinimized || !SystemParameters.ClientAreaAnimation)
        {
            _flowTimer.Stop();
            return;
        }
        if (!_flowTimer.IsEnabled)
            _flowTimer.Start();
    }

    private void OnFlowTick(object? sender, EventArgs e)
    {
        _progress = (_progress + 0.03) % 1.0;
        var p2 = (_progress + 0.5) % 1.0;

        var leftWidth = Math.Max(20, LeftFlowCanvas.ActualWidth - 8);
        var rightWidth = Math.Max(20, RightFlowCanvas.ActualWidth - 8);

        if (IsAcConnected)
        {
            LeftDot1.Visibility = Visibility.Visible;
            LeftDot2.Visibility = Visibility.Visible;
            Canvas.SetLeft(LeftDot1, _progress * leftWidth);
            Canvas.SetLeft(LeftDot2, p2 * leftWidth);
        }
        else
        {
            LeftDot1.Visibility = Visibility.Collapsed;
            LeftDot2.Visibility = Visibility.Collapsed;
        }

        RightDot1.Visibility = Visibility.Visible;
        RightDot2.Visibility = Visibility.Visible;
        if (IsCharging)
        {
            RightDot1.Opacity = 1.0;
            RightDot2.Opacity = 0.65;
            Canvas.SetLeft(RightDot1, _progress * rightWidth);
            Canvas.SetLeft(RightDot2, p2 * rightWidth);
        }
        else if (!IsAcConnected)
        {
            // Discharging from battery -> system
            RightDot1.Opacity = 1.0;
            RightDot2.Opacity = 0.65;
            Canvas.SetLeft(RightDot1, (1.0 - _progress) * rightWidth);
            Canvas.SetLeft(RightDot2, (1.0 - p2) * rightWidth);
        }
        else
        {
            // Trickle / AC standby monitoring pulse so flow remains visibly alive at 100% AC
            RightDot1.Opacity = 0.45;
            RightDot2.Opacity = 0.25;
            Canvas.SetLeft(RightDot1, _progress * rightWidth);
            Canvas.SetLeft(RightDot2, p2 * rightWidth);
        }
    }
}
