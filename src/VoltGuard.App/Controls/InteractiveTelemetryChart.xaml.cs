using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace VoltGuard.App.Controls;

public partial class InteractiveTelemetryChart : System.Windows.Controls.UserControl
{
    private readonly List<System.Windows.Point> _plottedPoints = [];
    private readonly List<double> _plottedValues = [];

    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(InteractiveTelemetryChart),
            new PropertyMetadata("Telemetry", (d, e) => ((InteractiveTelemetryChart)d).TitleBlock.Text = (string)e.NewValue));

    public static readonly DependencyProperty UnitSuffixProperty =
        DependencyProperty.Register(nameof(UnitSuffix), typeof(string), typeof(InteractiveTelemetryChart),
            new PropertyMetadata("W", (d, _) => ((InteractiveTelemetryChart)d).Redraw()));

    public static readonly DependencyProperty SamplesProperty =
        DependencyProperty.Register(nameof(Samples), typeof(ObservableCollection<double>), typeof(InteractiveTelemetryChart),
            new PropertyMetadata(null, OnSamplesChanged));

    public InteractiveTelemetryChart()
    {
        InitializeComponent();
    }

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

    public ObservableCollection<double>? Samples
    {
        get => (ObservableCollection<double>?)GetValue(SamplesProperty);
        set => SetValue(SamplesProperty, value);
    }

    private static void OnSamplesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var ctrl = (InteractiveTelemetryChart)d;
        if (e.OldValue is ObservableCollection<double> oldCol)
            oldCol.CollectionChanged -= ctrl.OnCollectionChanged;
        if (e.NewValue is ObservableCollection<double> newCol)
            newCol.CollectionChanged += ctrl.OnCollectionChanged;
        ctrl.Redraw();
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => Redraw();
    private void OnCanvasSizeChanged(object sender, SizeChangedEventArgs e) => Redraw();

    private void Redraw()
    {
        var w = ChartCanvas.ActualWidth;
        var h = ChartCanvas.ActualHeight;
        if (w <= 10 || h <= 10) return;

        SetLine(GridTop, 0, h * 0.16, w, h * 0.16);
        SetLine(GridMid, 0, h * 0.52, w, h * 0.52);
        SetLine(GridBot, 0, h * 0.86, w, h * 0.86);

        _plottedPoints.Clear();
        _plottedValues.Clear();

        if (Samples is null || Samples.Count == 0)
        {
            LineSeries.Points.Clear();
            AreaFill.Points.Clear();
            EndpointDot.Visibility = Visibility.Collapsed;
            StatsBlock.Text = string.Empty;
            LatestBlock.Text = $"-- {UnitSuffix}";
            return;
        }

        var list = Samples.ToList();
        var min = list.Min();
        var max = list.Max();
        var avg = list.Average();
        var isFlat = (max - min) < 0.05;
        var span = isFlat ? 1.0 : (max - min);

        LatestBlock.Text = $"{list[^1]:F1} {UnitSuffix}";
        StatsBlock.Text = $"Min {min:F1} • Avg {avg:F1} • Peak {max:F1}";

        var pts = new PointCollection();
        var areaPts = new PointCollection();
        var count = list.Count;

        for (var i = 0; i < count; i++)
        {
            var x = count == 1 ? w : (double)i / (count - 1) * w;
            var y = isFlat
                ? h * 0.52
                : h - 6 - ((list[i] - min) / span) * (h - 14);
            var pt = new System.Windows.Point(x, y);
            pts.Add(pt);
            areaPts.Add(pt);
            _plottedPoints.Add(pt);
            _plottedValues.Add(list[i]);
        }

        if (count == 1)
        {
            var startPt = new System.Windows.Point(0, pts[0].Y);
            pts.Insert(0, startPt);
            areaPts.Insert(0, startPt);
        }

        areaPts.Add(new System.Windows.Point(w, h));
        areaPts.Add(new System.Windows.Point(0, h));

        LineSeries.Points = pts;
        AreaFill.Points = areaPts;

        var last = pts[^1];
        Canvas.SetLeft(EndpointDot, last.X - 4);
        Canvas.SetTop(EndpointDot, last.Y - 4);
        EndpointDot.Visibility = Visibility.Visible;
    }

    private void OnChartMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (_plottedPoints.Count == 0) return;
        var pos = e.GetPosition(ChartCanvas);
        var bestIdx = 0;
        var bestDist = double.MaxValue;
        for (var i = 0; i < _plottedPoints.Count; i++)
        {
            var dx = Math.Abs(_plottedPoints[i].X - pos.X);
            if (dx < bestDist)
            {
                bestDist = dx;
                bestIdx = i;
            }
        }

        var pt = _plottedPoints[bestIdx];
        var val = _plottedValues[bestIdx];
        HoverLine.X1 = pt.X;
        HoverLine.X2 = pt.X;
        HoverLine.Y1 = 0;
        HoverLine.Y2 = ChartCanvas.ActualHeight;
        HoverLine.Visibility = Visibility.Visible;

        Canvas.SetLeft(HoverDot, pt.X - 4.5);
        Canvas.SetTop(HoverDot, pt.Y - 4.5);
        HoverDot.Visibility = Visibility.Visible;

        HoverText.Text = $"#{bestIdx + 1}: {val:F1} {UnitSuffix}";
        HoverBadge.Visibility = Visibility.Visible;
    }

    private void OnChartMouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        HoverLine.Visibility = Visibility.Collapsed;
        HoverDot.Visibility = Visibility.Collapsed;
        HoverBadge.Visibility = Visibility.Collapsed;
    }

    private static void SetLine(System.Windows.Shapes.Line line, double x1, double y1, double x2, double y2)
    {
        line.X1 = x1;
        line.Y1 = y1;
        line.X2 = x2;
        line.Y2 = y2;
    }
}
