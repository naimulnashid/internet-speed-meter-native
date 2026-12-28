using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using SpeedMeter.App.Theme;
using SpeedMeter.Core;
using SpeedMeter.Core.History;
using SpeedMeter.Core.View;
using Windows.Foundation;
using Windows.UI;

namespace SpeedMeter.App.Charting;

/// <summary>
/// The daily peaks of every day there is, as a line down and a line up: what
/// <see cref="DailyPeakChart"/> draws for a month, for more days than bars can
/// show. Each line has the soft fill Onyx gives one.
/// </summary>
/// <remarks>
/// A line runs straight across a time the meter never ran, and the tooltip
/// there says "Not recorded". It does not fall to zero, as a line of daily
/// totals does: no traffic is a total of nothing, but no measurement is not a
/// speed of nothing.
/// </remarks>
public sealed class DailyPeakLineChart(IReadOnlyList<(DateTime Day, DayStats? Stats)> points, UnitMode units, double height = 300, bool animate = true) : ChartSurface(height, animate)
{
    private const double Top = 8, Right = 28, Bottom = 4, Left = 4, YAxisWidth = 82, XAxisHeight = 28;

    private readonly List<double> _xs = [];
    private Line? _cursor;
    private Ellipse? _downDot, _upDot;
    private Func<double, double> _y = _ => 0;

    protected override void Draw(bool animate)
    {
        _xs.Clear();
        _cursor = null;
        if (points.Count < 2) return;
        var plotLeft = Left + YAxisWidth;
        var plotRight = W - Right;
        var plotBottom = H - Bottom - XAxisHeight;
        var plotW = Math.Max(1, plotRight - plotLeft);

        var peak = points.Max(p => p.Stats is { } s ? Math.Max(s.Down.BytesPerSecond, s.Up.BytesPerSecond) : 0);
        var top = Axes.RateGrid(Plot, peak, units, plotLeft, plotRight, Top, plotBottom);
        _y = v => plotBottom - (top > 0 ? v / top : 0) * (plotBottom - Top);
        for (var i = 0; i < points.Count; i++) _xs.Add(plotLeft + i * plotW / (points.Count - 1));
        ChartKit.CategoryLabels(Plot, [.. points.Select(p => Format.DayShort(p.Day))], _xs, plotBottom + 6 + 11, 0, W);

        var layer = new Canvas();
        AddLine(layer, s => s.Down.BytesPerSecond, Directions.Down, Directions.DownBrush, plotBottom);
        AddLine(layer, s => s.Up.BytesPerSecond, Directions.Up, Directions.UpBrush, plotBottom);
        Plot.Children.Add(layer);
        if (animate) ChartKit.RevealLeft(layer, W);

        _cursor = new Line { Stroke = OnyxTheme.TextFaintBrush, StrokeThickness = 1, StrokeDashArray = [4, 4], Y1 = Top, Y2 = plotBottom, Visibility = Visibility.Collapsed };
        _downDot = Dot(Directions.DownBrush);
        _upDot = Dot(Directions.UpBrush);
        Plot.Children.Add(_cursor);
        Plot.Children.Add(_downDot);
        Plot.Children.Add(_upDot);
    }

    private void AddLine(Canvas layer, Func<DayStats, double> value, Color colour, Brush brush, double baseline)
    {
        var line = new List<Point>();
        for (var i = 0; i < points.Count; i++)
            if (points[i].Stats is { } s) line.Add(new Point(_xs[i], _y(value(s))));
        if (line.Count < 2) return;

        var fill = ChartKit.MonotoneFigure(line);
        fill.Segments.Add(new LineSegment { Point = new Point(line[^1].X, baseline) });
        fill.Segments.Add(new LineSegment { Point = new Point(line[0].X, baseline) });
        fill.IsClosed = true;
        layer.Children.Add(new Microsoft.UI.Xaml.Shapes.Path
        {
            Data = new PathGeometry { Figures = { fill } },
            Fill = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1),
                GradientStops =
                {
                    new GradientStop { Color = OnyxTheme.WithAlpha(colour, 0.28), Offset = 0 },
                    new GradientStop { Color = OnyxTheme.WithAlpha(colour, 0.02), Offset = 1 },
                },
            },
        });
        layer.Children.Add(new Microsoft.UI.Xaml.Shapes.Path
        {
            Data = new PathGeometry { Figures = { ChartKit.MonotoneFigure(line) } },
            Stroke = brush,
            StrokeThickness = 2,
            StrokeLineJoin = PenLineJoin.Round,
        });
    }

    private static Ellipse Dot(Brush fill) =>
        new() { Width = 10, Height = 10, Fill = fill, Stroke = OnyxTheme.SurfaceBrush, StrokeThickness = 2, Visibility = Visibility.Collapsed };

    protected override void OnHover(Point at)
    {
        if (_cursor is null || _downDot is null || _upDot is null) return;
        var index = Enumerable.Range(0, _xs.Count).MinBy(i => Math.Abs(_xs[i] - at.X));
        _cursor.X1 = _cursor.X2 = _xs[index];
        _cursor.Visibility = Visibility.Visible;

        var title = Format.DayLong(points[index].Day);
        _downDot.Visibility = _upDot.Visibility = points[index].Stats is null ? Visibility.Collapsed : Visibility.Visible;
        if (points[index].Stats is not { } stats)
        {
            Tooltip.Show(at, title, note: "Not recorded");
            return;
        }
        Place(_downDot, stats.Down.BytesPerSecond);
        Place(_upDot, stats.Up.BytesPerSecond);
        Tooltip.Show(at, title, rows:
        [
            new TooltipRow("↓ Peak", Format.Rate(stats.Down.BytesPerSecond, units), Swatch: Directions.Down),
            new TooltipRow("↑ Peak", Format.Rate(stats.Up.BytesPerSecond, units), Swatch: Directions.Up),
            new TooltipRow("↓ Moved", Format.Bytes(stats.DownBytes)),
            new TooltipRow("↑ Moved", Format.Bytes(stats.UpBytes)),
        ], note: $"Recorded {Format.Duration(TimeSpan.FromSeconds(stats.Seconds))}");

        void Place(Ellipse dot, double value)
        {
            Canvas.SetLeft(dot, _xs[index] - 5);
            Canvas.SetTop(dot, _y(value) - 5);
        }
    }

    protected override void ClearHover()
    {
        base.ClearHover();
        foreach (var mark in new UIElement?[] { _cursor, _downDot, _upDot })
            if (mark is not null) mark.Visibility = Visibility.Collapsed;
    }
}
