using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace VoltGuard.App.Controls;

public partial class HealthGaugeRing : System.Windows.Controls.UserControl
{
    public static readonly DependencyProperty HealthPercentProperty =
        DependencyProperty.Register(nameof(HealthPercent), typeof(double), typeof(HealthGaugeRing),
            new PropertyMetadata(100.0, OnHealthChanged));

    public double HealthPercent
    {
        get => (double)GetValue(HealthPercentProperty);
        set => SetValue(HealthPercentProperty, value);
    }

    public HealthGaugeRing()
    {
        InitializeComponent();
        UpdateArc();
    }

    private static void OnHealthChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is HealthGaugeRing ring)
            ring.UpdateArc();
    }

    private void UpdateArc()
    {
        var raw = double.IsNaN(HealthPercent) || double.IsInfinity(HealthPercent) ? 100.0 : HealthPercent;
        var pct = Math.Clamp(raw == 0.0 ? 0.0 : raw, 0.0, 100.0);
        ValueText.Text = $"{pct:F0}%";

        // Geometry center (41,41), radius 33.5
        const double cx = 41.0;
        const double cy = 41.0;
        const double r = 33.5;

        var angle = Math.Min(359.5, pct / 100.0 * 360.0);
        if (angle <= 0.5)
        {
            ArcPath.Data = Geometry.Empty;
            return;
        }

        var startAngleRad = -Math.PI / 2.0;
        var endAngleRad = startAngleRad + (angle * Math.PI / 180.0);

        var start = new Point(cx + r * Math.Cos(startAngleRad), cy + r * Math.Sin(startAngleRad));
        var end = new Point(cx + r * Math.Cos(endAngleRad), cy + r * Math.Sin(endAngleRad));

        var figure = new PathFigure { StartPoint = start, IsClosed = false };
        figure.Segments.Add(new ArcSegment
        {
            Point = end,
            Size = new Size(r, r),
            IsLargeArc = angle > 180.0,
            SweepDirection = SweepDirection.Clockwise
        });

        var geo = new PathGeometry();
        geo.Figures.Add(figure);
        geo.Freeze();
        ArcPath.Data = geo;
    }
}
