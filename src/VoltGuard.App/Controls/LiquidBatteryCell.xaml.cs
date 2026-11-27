using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace VoltGuard.App.Controls;

public partial class LiquidBatteryCell : System.Windows.Controls.UserControl
{
    private const double InnerMaxHeight = 113.0;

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

    public LiquidBatteryCell()
    {
        InitializeComponent();
        UpdateVisuals();
    }

    private static void OnVisualChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is LiquidBatteryCell cell)
            cell.UpdateVisuals();
    }

    private void UpdateVisuals()
    {
        var pct = HasBattery ? Math.Clamp(Percentage, 0, 100) : 100;
        var limit = Math.Clamp(LimitPercent, 50, 100);

        PercentLabel.Text = HasBattery ? $"{pct}%" : "AC";
        SubLabel.Text = StatusText;

        var targetHeight = InnerMaxHeight * (pct / 100.0);
        var anim = new DoubleAnimation(targetHeight, TimeSpan.FromMilliseconds(350))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        LiquidFill.BeginAnimation(HeightProperty, anim);

        var limitBottom = InnerMaxHeight * (limit / 100.0);
        LimitLine.Margin = new Thickness(0, 0, 0, Math.Max(0, limitBottom - 1));
        LimitLine.Visibility = HasBattery ? Visibility.Visible : Visibility.Collapsed;
    }
}
