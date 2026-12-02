using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Point = System.Windows.Point;

namespace VoltGuard.App.Controls;

public partial class TelemetrySparkline : System.Windows.Controls.UserControl
{
    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(TelemetrySparkline),
            new PropertyMetadata("Power Trend", (d, _) => ((TelemetrySparkline)d).TitleLabel.Text = ((TelemetrySparkline)d).Title));

    public static readonly DependencyProperty UnitSuffixProperty =
        DependencyProperty.Register(nameof(UnitSuffix), typeof(string), typeof(TelemetrySparkline),
            new PropertyMetadata("W"));

    public static readonly DependencyProperty SamplesProperty =
        DependencyProperty.Register(nameof(Samples), typeof(IEnumerable<double>), typeof(TelemetrySparkline),
            new PropertyMetadata(null, OnSamplesChanged));

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string UnitSuffix
    {
        get => (string)GetValue(UnitSuffixProperty);
        set => SetValue(UnitSuffixProperty, value);
    }

    public IEnumerable<double>? Samples
    {
        get => (IEnumerable<double>?)GetValue(SamplesProperty);
        set => SetValue(SamplesProperty, value);
    }

    public TelemetrySparkline()
    {
        InitializeComponent();
    }

    private static void OnSamplesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var chart = (TelemetrySparkline)d;
        if (e.OldValue is INotifyCollectionChanged oldCol)
            oldCol.CollectionChanged -= chart.OnCollectionChanged;
        if (e.NewValue is INotifyCollectionChanged newCol)
            newCol.CollectionChanged += chart.OnCollectionChanged;

        chart.Redraw();
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => Redraw();
    private void OnCanvasSizeChanged(object sender, SizeChangedEventArgs e) => Redraw();

    private void Redraw()
    {
        var pts = Samples as IReadOnlyList<double> ?? Samples?.ToList() ?? (IReadOnlyList<double>)[];
        var w = ChartCanvas.ActualWidth;
        var h = ChartCanvas.ActualHeight;

        if (w > 4 && h > 4)
        {
            GridLineTop.X1 = 0; GridLineTop.X2 = w; GridLineTop.Y1 = h * 0.25; GridLineTop.Y2 = h * 0.25;
            GridLineMid.X1 = 0; GridLineMid.X2 = w; GridLineMid.Y1 = h * 0.55; GridLineMid.Y2 = h * 0.55;
        }

        if (pts.Count == 0)
        {
            CurrentLabel.Text = $"-- {UnitSuffix}";
            StatsLabel.Text = "";
            LinePath.Data = Geometry.Empty;
            AreaPath.Data = Geometry.Empty;
            EndpointDot.Visibility = Visibility.Collapsed;
            return;
        }

        CurrentLabel.Text = $"{pts[^1]:F1} {UnitSuffix}";
        var min = pts.Min();
        var max = pts.Max();
        var avg = pts.Average();
        StatsLabel.Text = $"Min {min:F1} • Avg {avg:F1} • Peak {max:F1}";

        if (w <= 4 || h <= 4) return;
        if (pts.Count == 1)
            pts = [pts[0], pts[0]];

        var rawSpan = max - min;
        var isFlat = rawSpan < 0.25;
        var span = Math.Max(1.0, rawSpan);

        var lineGeo = new StreamGeometry();
        var areaGeo = new StreamGeometry();
        var lastPoint = new Point(w, h * 0.5);

        using (var lineCtx = lineGeo.Open())
        using (var areaCtx = areaGeo.Open())
        {
            areaCtx.BeginFigure(new Point(0, h), true, true);
            for (var i = 0; i < pts.Count; i++)
            {
                var x = (w - 6) * i / (pts.Count - 1);
                var y = isFlat
                    ? h * 0.52
                    : h - 7 - ((pts[i] - min) / span) * (h - 14);
                var p = new Point(x, y);
                lastPoint = p;

                if (i == 0)
                {
                    lineCtx.BeginFigure(p, false, false);
                    areaCtx.LineTo(p, false, false);
                }
                else
                {
                    lineCtx.LineTo(p, true, false);
                    areaCtx.LineTo(p, true, false);
                }
            }

            areaCtx.LineTo(new Point(lastPoint.X, h), false, false);
        }

        lineGeo.Freeze();
        LinePath.Data = lineGeo;

        areaGeo.Freeze();
        AreaPath.Data = areaGeo;

        EndpointDot.Visibility = Visibility.Visible;
        Canvas.SetLeft(EndpointDot, Math.Max(0, lastPoint.X - 4));
        Canvas.SetTop(EndpointDot, Math.Max(0, lastPoint.Y - 4));
    }
}
