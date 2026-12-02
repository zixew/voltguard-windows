using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Point = System.Windows.Point;

namespace VoltGuard.App.Controls;

public partial class LiquidBatteryCell : System.Windows.Controls.UserControl
{
    private const double CellWidth = 84.0;
    private const double CellHeight = 117.0;

    private readonly DispatcherTimer _waveTimer;
    private Window? _hostWindow;
    private double _phase;
    private double _bubbleOffset;
    private double _animatedFillFraction = 0.8;
    private bool _isDragging;

    public event Action<int>? LimitChanged;

    public static readonly DependencyProperty PercentageProperty =
        DependencyProperty.Register(nameof(Percentage), typeof(int), typeof(LiquidBatteryCell),
            new PropertyMetadata(80, OnVisualChanged));

    public static readonly DependencyProperty LimitPercentProperty =
        DependencyProperty.Register(nameof(LimitPercent), typeof(int), typeof(LiquidBatteryCell),
            new PropertyMetadata(80, OnVisualChanged));

    public static readonly DependencyProperty StatusTextProperty =
        DependencyProperty.Register(nameof(StatusText), typeof(string), typeof(LiquidBatteryCell),
            new PropertyMetadata("AC", OnVisualChanged));

    public static readonly DependencyProperty HasBatteryProperty =
        DependencyProperty.Register(nameof(HasBattery), typeof(bool), typeof(LiquidBatteryCell),
            new PropertyMetadata(true, OnVisualChanged));

    public static readonly DependencyProperty IsActiveFlowProperty =
        DependencyProperty.Register(nameof(IsActiveFlow), typeof(bool), typeof(LiquidBatteryCell),
            new PropertyMetadata(false, OnVisualChanged));

    public int Percentage
    {
        get => (int)GetValue(PercentageProperty);
        set => SetValue(PercentageProperty, value);
    }

    public int LimitPercent
    {
        get => (int)GetValue(LimitPercentProperty);
        set => SetValue(LimitPercentProperty, value);
    }

    public string StatusText
    {
        get => (string)GetValue(StatusTextProperty);
        set => SetValue(StatusTextProperty, value);
    }

    public bool HasBattery
    {
        get => (bool)GetValue(HasBatteryProperty);
        set => SetValue(HasBatteryProperty, value);
    }

    public bool IsActiveFlow
    {
        get => (bool)GetValue(IsActiveFlowProperty);
        set => SetValue(IsActiveFlowProperty, value);
    }

    public LiquidBatteryCell()
    {
        InitializeComponent();

        _waveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _waveTimer.Tick += OnWaveTick;

        IsVisibleChanged += (_, _) => UpdateTimerState();
        Unloaded += (_, _) =>
        {
            _waveTimer.Stop();
            if (_hostWindow is not null)
            {
                _hostWindow.StateChanged -= OnHostStateChanged;
                _hostWindow = null;
            }
        };
        Loaded += (_, _) =>
        {
            if (_hostWindow is null && Window.GetWindow(this) is { } win)
            {
                _hostWindow = win;
                win.StateChanged += OnHostStateChanged;
            }
            UpdateTimerState();
        };

        BodyBorder.MouseLeftButtonDown += OnDragStart;
        BodyBorder.MouseMove += OnDragMove;
        BodyBorder.MouseLeftButtonUp += OnDragEnd;

        UpdateStaticLabels();
        RenderWaveFrame();
    }

    private static void OnVisualChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is LiquidBatteryCell cell)
        {
            cell.UpdateStaticLabels();
            cell.UpdateTimerState();
        }
    }

    private void OnHostStateChanged(object? sender, EventArgs e) => UpdateTimerState();

    private void UpdateTimerState()
    {
        var isMinimized = (_hostWindow ?? Window.GetWindow(this))?.WindowState == WindowState.Minimized;
        if (!IsVisible || isMinimized || !SystemParameters.ClientAreaAnimation)
        {
            _waveTimer.Stop();
            return;
        }

        _waveTimer.Interval = TimeSpan.FromMilliseconds(33);
        if (!_waveTimer.IsEnabled)
            _waveTimer.Start();
    }

    private void OnWaveTick(object? sender, EventArgs e)
    {
        var target = (HasBattery ? Math.Clamp(Percentage, 0, 100) : 100) / 100.0;
        _animatedFillFraction += (target - _animatedFillFraction) * 0.16;
        _phase = (_phase + (IsActiveFlow ? 0.24 : 0.12)) % (Math.PI * 2);
        _bubbleOffset = (_bubbleOffset + (IsActiveFlow ? 1.8 : 0.85)) % CellHeight;
        RenderWaveFrame();
    }

    private void UpdateStaticLabels()
    {
        var pct = HasBattery ? Math.Clamp(Percentage, 0, 100) : 100;
        var limit = Math.Clamp(LimitPercent, 50, 100);

        PercentLabel.Text = HasBattery ? $"{pct}%" : "AC";
        SubLabel.Text = StatusText;

        var limitBottom = CellHeight * (limit / 100.0);
        LimitLine.Margin = new Thickness(0, 0, 0, Math.Max(0, limitBottom - 1));
        LimitLine.Visibility = HasBattery ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RenderWaveFrame()
    {
        var baseTopY = CellHeight * (1.0 - Math.Clamp(_animatedFillFraction, 0.04, 0.96));
        var amp = IsActiveFlow ? 4.4 : 3.2;

        FrontWavePath.Data = BuildWaveGeometry(baseTopY, amp, _phase);
        BackWavePath.Data = BuildWaveGeometry(baseTopY - 1.8, amp * 0.85, _phase + 1.8);

        if (HasBattery)
        {
            Bubble1.Visibility = Visibility.Visible;
            Bubble2.Visibility = Visibility.Visible;
            Bubble3.Visibility = Visibility.Visible;

            var range = Math.Max(16.0, CellHeight - baseTopY);
            Canvas.SetLeft(Bubble1, 18 + Math.Sin(_phase) * 4);
            Canvas.SetTop(Bubble1, CellHeight - ((_bubbleOffset * 1.1) % range) - 4);
            Canvas.SetLeft(Bubble2, 46 + Math.Cos(_phase * 1.3) * 5);
            Canvas.SetTop(Bubble2, CellHeight - (((_bubbleOffset + 35) * 0.9) % range) - 4);
            Canvas.SetLeft(Bubble3, 64 + Math.Sin(_phase * 0.8) * 3);
            Canvas.SetTop(Bubble3, CellHeight - (((_bubbleOffset + 70) * 1.2) % range) - 4);
        }
        else
        {
            Bubble1.Visibility = Visibility.Collapsed;
            Bubble2.Visibility = Visibility.Collapsed;
            Bubble3.Visibility = Visibility.Collapsed;
        }
    }

    private static Geometry BuildWaveGeometry(double baseY, double amplitude, double phase)
    {
        var geo = new StreamGeometry();
        using (var ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(0, CellHeight), true, true);
            ctx.LineTo(new Point(0, baseY + Math.Sin(phase) * amplitude), false, false);

            const int steps = 16;
            for (var i = 1; i <= steps; i++)
            {
                var x = CellWidth * i / steps;
                var angle = phase + (i / (double)steps) * Math.PI * 2.2;
                var y = Math.Clamp(baseY + Math.Sin(angle) * amplitude, 0, CellHeight);
                ctx.LineTo(new Point(x, y), true, false);
            }

            ctx.LineTo(new Point(CellWidth, CellHeight), false, false);
        }
        geo.Freeze();
        return geo;
    }

    private void OnDragStart(object sender, MouseButtonEventArgs e)
    {
        if (!HasBattery) return;
        _isDragging = true;
        BodyBorder.CaptureMouse();
        DragBadge.Visibility = Visibility.Visible;
        ApplyDragPosition(e.GetPosition(BodyBorder).Y);
    }

    private void OnDragMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isDragging) return;
        ApplyDragPosition(e.GetPosition(BodyBorder).Y);
    }

    private void OnDragEnd(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging) return;
        _isDragging = false;
        BodyBorder.ReleaseMouseCapture();
        DragBadge.Visibility = Visibility.Collapsed;
        LimitChanged?.Invoke(LimitPercent);
    }

    private void ApplyDragPosition(double y)
    {
        var fraction = 1.0 - Math.Clamp(y / CellHeight, 0.0, 1.0);
        var rawPct = (int)Math.Round(fraction * 100.0 / 5.0) * 5;
        var clamped = Math.Clamp(rawPct, 50, 100);
        LimitPercent = clamped;
        DragBadgeText.Text = $"Cap {clamped}%";
    }
}
