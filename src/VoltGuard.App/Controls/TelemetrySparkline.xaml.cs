using System.Collections.Specialized;
using System.Windows;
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
        var pts = Samples?.ToList() ?? [];
        var w = ChartCanvas.ActualWidth;
        var h = ChartCanvas.ActualHeight;

        if (pts.Count == 0)
        {
            CurrentLabel.Text = $"-- {UnitSuffix}";
            LinePath.Data = Geometry.Empty;
            AreaPath.Data = Geometry.Empty;
            return;
        }

        CurrentLabel.Text = $"{pts[^1]:F1} {UnitSuffix}";
        if (w <= 4 || h <= 4 || pts.Count < 2) return;

        var min = pts.Min();
        var max = pts.Max();
        var span = Math.Max(1.0, max - min);

        var lineFig = new PathFigure { IsClosed = false };
        var areaFig = new PathFigure { StartPoint = new Point(0, h), IsClosed = true };

        for (var i = 0; i < pts.Count; i++)
        {
            var x = w * i / (pts.Count - 1);
            var norm = (pts[i] - min) / span;
            var y = h - 4 - norm * (h - 8);
            var p = new Point(x, y);

            if (i == 0)
            {
                lineFig.StartPoint = p;
                areaFig.Segments.Add(new LineSegment(p, false));
            }
            else
            {
                lineFig.Segments.Add(new LineSegment(p, true));
                areaFig.Segments.Add(new LineSegment(p, true));
            }
        }

        areaFig.Segments.Add(new LineSegment(new Point(w, h), false));

        var lineGeo = new PathGeometry();
        lineGeo.Figures.Add(lineFig);
        lineGeo.Freeze();
        LinePath.Data = lineGeo;

        var areaGeo = new PathGeometry();
        areaGeo.Figures.Add(areaFig);
        areaGeo.Freeze();
        AreaPath.Data = areaGeo;
    }
}
