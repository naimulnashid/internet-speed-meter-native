using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using SpeedMeter.App.Theme;
using SpeedMeter.Core.View;
using Windows.Foundation;
using Windows.UI;

namespace SpeedMeter.App.Charting;

/// <summary>
/// The base every chart builds on: a fixed-height canvas that redraws itself
/// to its width, plus the hover plumbing.
/// </summary>
/// <remarks>
/// Charts are drawn with plain XAML shapes, not a chart library, so they can
/// match the web's Recharts charts exactly (rulebook: components, "Charts").
/// Lifted from Data Usage Native and made generic: a chart takes values and
/// formatters, and knows nothing of bytes or apps.
/// </remarks>
public abstract class ChartSurface : Grid
{
    protected readonly Canvas Plot = new() { Background = OnyxTheme.TransparentBrush };
    protected readonly ChartTooltip Tooltip;
    private double _lastWidth = -1;
    private bool _animateNext;

    protected ChartSurface(double height, bool animate)
    {
        Height = height;
        _animateNext = animate && OnyxMotion.Enabled;
        Children.Add(Plot);
        Tooltip = new ChartTooltip(this);
        SizeChanged += (_, e) =>
        {
            if (Math.Abs(e.NewSize.Width - _lastWidth) < 0.5) return;
            _lastWidth = e.NewSize.Width;
            Redraw();
        };
        Plot.PointerMoved += (_, e) => OnHover(e.GetCurrentPoint(Plot).Position);
        Plot.PointerExited += (_, _) => ClearHover();
        Plot.PointerCanceled += (_, _) => ClearHover();
    }

    protected double W => ActualWidth;
    protected double H => Height;

    /// <summary>Redraws in place at the current size, for a chart whose data changes while it is shown (a live leg of a speed test).</summary>
    public void Refresh() => Redraw();

    private void Redraw()
    {
        Plot.Children.Clear();
        // A skeleton hides the plot behind a plain block: drawing it would only slow the page it stands in for.
        if (W <= 0 || Plot.Visibility == Visibility.Collapsed) return;
        Draw(_animateNext);
        // Animate the first draw only; a resize just redraws in place.
        _animateNext = false;
    }

    /// <summary>Rebuilds every shape for the current size.</summary>
    protected abstract void Draw(bool animate);

    protected virtual void OnHover(Point at) { }

    protected virtual void ClearHover() => Tooltip.Hide();
}

/// <summary>Drawing helpers shared by every chart. The axis arithmetic is <see cref="ChartScale"/>.</summary>
public static class ChartKit
{
    /// <summary>Axis text is the small style, never smaller (rulebook: components, "Charts").</summary>
    public const TextStyle AxisStyle = TextStyle.Small;

    /// <summary>The room a value axis takes, and the room under a category axis.</summary>
    public const double YAxisWidth = 72, XAxisHeight = 30;

    public static double MeasureText(string text, TextStyle style = AxisStyle)
    {
        var block = OnyxText.Of(text, style, numeric: true);
        block.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return block.DesiredSize.Width;
    }

    /// <summary>Places a label with its anchor at (x, y): align -1 left, 0 centre, 1 right edge.</summary>
    public static TextBlock Label(Canvas canvas, string text, double x, double y, int align, TextStyle style = AxisStyle, Brush? brush = null)
    {
        // Axis labels sit on the hover surface: not selectable.
        var block = OnyxText.Of(text, style, brush ?? OnyxTheme.TextFaintBrush, numeric: true, selectable: false);
        block.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(block, align switch { < 0 => x, 0 => x - block.DesiredSize.Width / 2, _ => x - block.DesiredSize.Width });
        Canvas.SetTop(block, y - block.DesiredSize.Height / 2);
        canvas.Children.Add(block);
        return block;
    }

    public static Line HLine(double x1, double x2, double y, Brush brush) => new() { X1 = x1, X2 = x2, Y1 = y, Y2 = y, Stroke = brush, StrokeThickness = 1 };
    public static Line VLine(double x, double y1, double y2, Brush brush) => new() { X1 = x, X2 = x, Y1 = y1, Y2 = y2, Stroke = brush, StrokeThickness = 1 };

    /// <summary>
    /// Horizontal grid lines and their labels on round ticks. Returns the value
    /// at the top of the plot: the axis fits the data, never a fixed ceiling.
    /// </summary>
    public static double YGrid(Canvas canvas, double max, Func<double, string> formatTick, double plotLeft, double plotRight, double plotTop, double plotBottom)
    {
        var ticks = ChartScale.NiceTicks(max);
        var top = ticks[^1];
        foreach (var tick in ticks)
        {
            var y = plotBottom - (top > 0 ? tick / top : 0) * (plotBottom - plotTop);
            canvas.Children.Add(HLine(plotLeft, plotRight, y, OnyxTheme.ChartGridBrush));
            Label(canvas, formatTick(tick), plotLeft - 10, y, 1);
        }
        return top;
    }

    /// <summary>Labels under a category axis. With <paramref name="every"/> all are shown while they fit, then every second or third; without it they are thinned so none overlap, the last kept.</summary>
    public static void CategoryLabels(Canvas canvas, IReadOnlyList<string> labels, IReadOnlyList<double> centres, double y, double left, double right, bool every = false)
    {
        var widths = labels.Select(l => MeasureText(l)).ToList();
        var step = every ? ChartScale.LabelStep(centres, widths, 6) : 1;
        var keep = every ? null : ChartScale.ThinLabels(centres, widths, 28, left, right);
        for (var i = 0; i < labels.Count; i++)
            if (keep is null ? i % step == 0 : keep.Contains(i)) Label(canvas, labels[i], every ? centres[i] : ChartScale.ClampCentre(centres[i], widths[i], left, right), y, 0);
    }

    /// <summary>d3's curveMonotoneX: a smooth line that never overshoots the data, as the web's "monotone" curves.</summary>
    public static PathFigure MonotoneFigure(IReadOnlyList<Point> points)
    {
        var figure = new PathFigure { StartPoint = points[0], IsClosed = false, IsFilled = true };
        var n = points.Count;
        if (n < 2) return figure;
        if (n == 2)
        {
            figure.Segments.Add(new LineSegment { Point = points[1] });
            return figure;
        }

        static double Sign(double x) => x < 0 ? -1 : 1;
        var tangents = new double[n];
        for (var i = 1; i < n - 1; i++)
        {
            var h0 = points[i].X - points[i - 1].X;
            var h1 = points[i + 1].X - points[i].X;
            var s0 = h0 != 0 ? (points[i].Y - points[i - 1].Y) / h0 : 0;
            var s1 = h1 != 0 ? (points[i + 1].Y - points[i].Y) / h1 : 0;
            var p = (s0 * h1 + s1 * h0) / (h0 + h1);
            var t = (Sign(s0) + Sign(s1)) * Math.Min(Math.Min(Math.Abs(s0), Math.Abs(s1)), 0.5 * Math.Abs(p));
            tangents[i] = double.IsFinite(t) ? t : 0;
        }
        static double Slope2(Point a, Point b, double t)
        {
            var h = b.X - a.X;
            return h != 0 ? (3 * (b.Y - a.Y) / h - t) / 2 : t;
        }
        tangents[0] = Slope2(points[0], points[1], tangents[1]);
        tangents[n - 1] = Slope2(points[n - 2], points[n - 1], tangents[n - 2]);

        for (var i = 0; i < n - 1; i++)
        {
            var a = points[i];
            var b = points[i + 1];
            var dx = (b.X - a.X) / 3;
            figure.Segments.Add(new BezierSegment
            {
                Point1 = new Point(a.X + dx, a.Y + dx * tangents[i]),
                Point2 = new Point(b.X - dx, b.Y - dx * tangents[i + 1]),
                Point3 = b,
            });
        }
        return figure;
    }

    /// <summary>A rectangle with only its top corners rounded: the end of a column.</summary>
    public static Geometry RoundedTop(Rect r, double radius)
    {
        radius = Math.Max(0, Math.Min(radius, Math.Min(r.Width / 2, r.Height)));
        var figure = new PathFigure { StartPoint = new Point(r.Left, r.Bottom), IsClosed = true };
        figure.Segments.Add(new LineSegment { Point = new Point(r.Left, r.Top + radius) });
        figure.Segments.Add(new ArcSegment { Point = new Point(r.Left + radius, r.Top), Size = new Size(radius, radius), SweepDirection = SweepDirection.Clockwise });
        figure.Segments.Add(new LineSegment { Point = new Point(r.Right - radius, r.Top) });
        figure.Segments.Add(new ArcSegment { Point = new Point(r.Right, r.Top + radius), Size = new Size(radius, radius), SweepDirection = SweepDirection.Clockwise });
        figure.Segments.Add(new LineSegment { Point = new Point(r.Right, r.Bottom) });
        return new PathGeometry { Figures = { figure } };
    }

    /// <summary>
    /// A bar in two halves with one rounded end between them, <paramref name="first"/>
    /// long from the axis and the rest the second. The end is cut from the whole
    /// bar, so a second half thinner than the corner, or none, still leaves it
    /// round. Null for a half with no length.
    /// </summary>
    /// <param name="up">A column growing up, rounded at its top; otherwise a bar growing right.</param>
    public static (Geometry? First, Geometry? Second) SplitBar(Rect r, double first, double radius, bool up)
    {
        var length = up ? r.Height : r.Width;
        var breadth = up ? r.Width : r.Height;
        radius = Math.Max(0, Math.Min(radius, Math.Min(length, breadth / 2)));
        var shoulder = length - radius;
        first = Math.Clamp(first, 0, length);

        Point At(double along, double across) => up ? new Point(r.Left + across, r.Bottom - along) : new Point(r.Left + along, r.Top + across);
        // How far the rounded end has come in from the bar's side at this length.
        double Inset(double along)
        {
            var past = along - shoulder;
            return past <= 0 ? 0 : radius - Math.Sqrt(Math.Max(0, radius * radius - past * past));
        }
        Geometry? Part(double from, double to)
        {
            if (to - from <= 0) return null;
            var figure = new PathFigure { StartPoint = At(from, Inset(from)), IsClosed = true };
            void Line(double along, double across) => figure.Segments.Add(new LineSegment { Point = At(along, across) });
            void Arc(double along, double across) => figure.Segments.Add(new ArcSegment { Point = At(along, across), Size = new Size(radius, radius), SweepDirection = SweepDirection.Clockwise });
            if (to <= shoulder)
            {
                Line(to, 0);
                Line(to, breadth);
            }
            else
            {
                if (from < shoulder) Line(shoulder, 0);
                Arc(to, Inset(to));
                Line(to, breadth - Inset(to));
                var back = Math.Max(from, shoulder);
                Arc(back, breadth - Inset(back));
            }
            if (from < shoulder) Line(from, breadth);
            return new PathGeometry { Figures = { figure } };
        }
        return (Part(0, first), Part(first, length));
    }

    private static void Animate(DependencyObject target, string property, int ms, int delayMs = 0)
    {
        var grow = new DoubleAnimation
        {
            From = 0, To = 1, BeginTime = TimeSpan.FromMilliseconds(delayMs),
            Duration = new Duration(TimeSpan.FromMilliseconds(ms)),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        Storyboard.SetTarget(grow, target);
        Storyboard.SetTargetProperty(grow, property);
        var story = new Storyboard();
        story.Children.Add(grow);
        story.Begin();
    }

    /// <summary>Grows a layer up from the baseline: columns.</summary>
    public static void GrowUp(UIElement layer, double baseline, int ms = 800)
    {
        var scale = new ScaleTransform { ScaleY = 0, CenterY = baseline };
        layer.RenderTransform = scale;
        Animate(scale, "ScaleY", ms);
    }

    /// <summary>Grows a layer out from its left edge: horizontal bars.</summary>
    public static void GrowRight(UIElement layer, double left, int ms = 800)
    {
        var scale = new ScaleTransform { ScaleX = 0, CenterX = left };
        layer.RenderTransform = scale;
        Animate(scale, "ScaleX", ms);
    }

    /// <summary>Reveals a layer from the left, the way the web's areas draw in.</summary>
    public static void RevealLeft(UIElement layer, double width, int ms = 900, int delayMs = 0)
    {
        var transform = new ScaleTransform { ScaleX = 0, CenterX = 0 };
        layer.Clip = new RectangleGeometry { Rect = new Rect(0, -10, width + 20, 10_000), Transform = transform };
        Animate(transform, "ScaleX", ms, delayMs);
    }

    /// <summary>Fades a layer in: the donut's ring.</summary>
    public static void FadeIn(UIElement layer, int ms = 500)
    {
        layer.Opacity = 0;
        Animate(layer, "Opacity", ms);
    }

    public static Border Swatch(Color color, double size = 10) => new()
    {
        Width = size, Height = size, CornerRadius = new CornerRadius(3),
        Background = new SolidColorBrush(color), VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>
    /// The colour a band or a bar takes: its own first; without one, the
    /// accent, and then the accent's hue turned a step further for each later
    /// thing, so two things never share a colour (see the web's bandColors).
    /// </summary>
    public static Color OwnOrTurned(string? own, ref int unowned)
    {
        if (OnyxTheme.Parse(own) is { } color) return color;
        var turn = 72 * unowned++;
        return turn == 0 ? OnyxTheme.AccentColor : TurnHue(OnyxTheme.AccentColor, turn);
    }

    /// <summary>The same lightness and chroma, the hue turned by <paramref name="degrees"/> in OKLCH.</summary>
    public static Color TurnHue(Color c, double degrees)
    {
        static double ToLinear(byte v) { var x = v / 255.0; return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
        static byte FromLinear(double x) { x = Math.Clamp(x, 0, 1); return (byte)Math.Round(255 * (x <= 0.0031308 ? 12.92 * x : 1.055 * Math.Pow(x, 1 / 2.4) - 0.055)); }
        double r = ToLinear(c.R), g = ToLinear(c.G), b = ToLinear(c.B);
        var l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
        var m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
        var s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
        var okL = 0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s;
        var okA = 1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s;
        var okB = 0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s;
        var chroma = Math.Sqrt(okA * okA + okB * okB);
        var hue = Math.Atan2(okB, okA) + degrees * Math.PI / 180;
        okA = chroma * Math.Cos(hue);
        okB = chroma * Math.Sin(hue);
        var l2 = Math.Pow(okL + 0.3963377774 * okA + 0.2158037573 * okB, 3);
        var m2 = Math.Pow(okL - 0.1055613458 * okA - 0.0638541728 * okB, 3);
        var s2 = Math.Pow(okL - 0.0894841775 * okA - 1.2914855480 * okB, 3);
        return Color.FromArgb(255,
            FromLinear(4.0767416621 * l2 - 3.3077115913 * m2 + 0.2309699292 * s2),
            FromLinear(-1.2684380046 * l2 + 2.6097574011 * m2 - 0.3413193965 * s2),
            FromLinear(-0.0041960863 * l2 - 0.7034186147 * m2 + 1.7076147010 * s2));
    }
}

/// <summary>One fact in a tooltip: a label, its value, and optionally its share.</summary>
public sealed record TooltipRow(string Label, string Value, string? Share = null, Color? Swatch = null);

/// <summary>
/// The one chart tooltip, the same as the web's ChartTooltip: a title, the
/// figure in the accent with an optional tag beside it, one fact per line
/// with labels, values and shares each in a column, and a note last.
/// </summary>
/// <remarks>
/// A <see cref="Popup"/>, not an element inside the chart: charts sit in a
/// scrolling page, and anything drawn inside the scroller is clipped at its
/// edge. It is opaque, follows the theme, and flips to the other side of the
/// pointer when it would run off the window.
/// </remarks>
public sealed class ChartTooltip
{
    private readonly FrameworkElement _host;
    private readonly Popup _popup = new() { IsHitTestVisible = false, ShouldConstrainToRootBounds = true };
    private readonly Border _card;

    public ChartTooltip(FrameworkElement host)
    {
        _host = host;
        _card = new Border
        {
            Background = OnyxTheme.PopoverBrush,
            BorderBrush = OnyxTheme.BorderStrongBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(OnyxMetrics.RadiusSm),
            Padding = new Thickness(15, 12, 15, 12),
        };
        _popup.Child = _card;
        host.Unloaded += (_, _) => Hide();
    }

    public void Show(
        Point pointInHost, string title, string? figure = null, string? tag = null,
        IReadOnlyList<TooltipRow>? rows = null, string? note = null, Color? mark = null)
    {
        if (_host.XamlRoot is null) return;
        _card.Child = Build(title, figure, tag, rows, note, mark);
        _popup.XamlRoot = _host.XamlRoot;
        _card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        // A popup sits outside the zoomed page, so it scales itself to match.
        var zoom = OnyxTheme.PopupScale();
        _card.RenderTransform = new ScaleTransform { ScaleX = zoom, ScaleY = zoom };
        var size = new Size(_card.DesiredSize.Width * zoom, _card.DesiredSize.Height * zoom);
        var window = _host.XamlRoot.Size;
        var at = _host.TransformToVisual(null).TransformPoint(pointInHost);

        var x = at.X + 16;
        var y = at.Y + 16;
        if (x + size.Width > window.Width - 8) x = at.X - size.Width - 16;
        if (y + size.Height > window.Height - 8) y = at.Y - size.Height - 16;
        _popup.HorizontalOffset = Math.Max(8, x);
        _popup.VerticalOffset = Math.Max(8, y);
        _popup.IsOpen = true;
    }

    public void Hide() => _popup.IsOpen = false;

    private static StackPanel Build(string title, string? figure, string? tag, IReadOnlyList<TooltipRow>? rows, string? note, Color? mark)
    {
        var body = new StackPanel { MinWidth = 180 };

        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9, Margin = new Thickness(0, 0, 0, 8) };
        if (mark is { } m) head.Children.Add(ChartKit.Swatch(m));
        head.Children.Add(OnyxText.Of(title, TextStyle.Small, weight: 600));
        body.Children.Add(head);

        if (figure is not null)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            line.Children.Add(OnyxText.Of(figure, TextStyle.H2, OnyxTheme.AccentBrightBrush, 650, numeric: true));
            if (tag is not null)
            {
                var beside = OnyxText.Of(tag, TextStyle.Small, OnyxTheme.TextDimBrush, 500);
                beside.VerticalAlignment = VerticalAlignment.Bottom;
                beside.Margin = new Thickness(0, 0, 0, 3);
                line.Children.Add(beside);
            }
            body.Children.Add(line);
        }

        if (rows is { Count: > 0 })
        {
            // Three shared columns, so the values of every line start and end on the same edges.
            var grid = new Grid { ColumnSpacing = 12, RowSpacing = 3, Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            for (var c = 0; c < 3; c++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            for (var r = 0; r < rows.Count; r++)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var label = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 };
                if (rows[r].Swatch is { } swatch) label.Children.Add(ChartKit.Swatch(swatch));
                label.Children.Add(OnyxText.Of(rows[r].Label, TextStyle.Small, OnyxTheme.TextDimBrush));
                Place(grid, label, r, 0);
                var value = OnyxText.Of(rows[r].Value, TextStyle.Small, weight: 600, numeric: true);
                value.HorizontalAlignment = HorizontalAlignment.Right;
                Place(grid, value, r, 1);
                if (rows[r].Share is { } share)
                {
                    var part = OnyxText.Of(share, TextStyle.Small, OnyxTheme.TextFaintBrush, numeric: true);
                    part.HorizontalAlignment = HorizontalAlignment.Right;
                    Place(grid, part, r, 2);
                }
            }
            body.Children.Add(grid);
        }

        if (note is not null)
        {
            var last = OnyxText.Of(note, TextStyle.Caption, OnyxTheme.TextFaintBrush);
            last.Margin = new Thickness(0, figure is null && rows is null ? 0 : 6, 0, 0);
            body.Children.Add(last);
        }
        return body;
    }

    private static void Place(Grid grid, FrameworkElement element, int row, int column)
    {
        Grid.SetRow(element, row);
        Grid.SetColumn(element, column);
        grid.Children.Add(element);
    }
}

/// <summary>One entry of a chart's key.</summary>
public sealed record LegendItem(string Name, Color Color, double Value = 0, bool Last = false);

/// <summary>
/// The key of a multi-series chart: centred under the plot, sorted high to
/// low, the remainder last, wrapping onto more rows when it has to.
/// </summary>
public sealed class ChartLegend : Panel
{
    private const double GapX = 18, GapY = 6;

    public ChartLegend(IEnumerable<LegendItem> items, Func<double, string>? format = null)
    {
        Margin = new Thickness(0, OnyxMetrics.Space3, 0, 0);
        var ranked = Charts.Rank(items, i => i.Value);
        foreach (var item in ranked.Where(i => !i.Last).Concat(ranked.Where(i => i.Last)))
        {
            var entry = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7 };
            entry.Children.Add(ChartKit.Swatch(item.Color));
            entry.Children.Add(OnyxText.Of(item.Name, TextStyle.Small, OnyxTheme.TextDimBrush));
            if (format is not null) entry.Children.Add(OnyxText.Of(format(item.Value), TextStyle.Small, OnyxTheme.TextFaintBrush, numeric: true));
            Children.Add(entry);
        }
    }

    private List<List<UIElement>> Rows(double width)
    {
        var rows = new List<List<UIElement>> { new() };
        var used = 0.0;
        foreach (var child in Children)
        {
            var w = child.DesiredSize.Width;
            if (rows[^1].Count > 0 && used + GapX + w > width)
            {
                rows.Add([]);
                used = 0;
            }
            used += (rows[^1].Count > 0 ? GapX : 0) + w;
            rows[^1].Add(child);
        }
        return rows;
    }

    protected override Size MeasureOverride(Size available)
    {
        foreach (var child in Children) child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var rows = Rows(available.Width);
        var height = rows.Sum(r => r.Count == 0 ? 0 : r.Max(c => c.DesiredSize.Height)) + GapY * Math.Max(0, rows.Count - 1);
        return new Size(double.IsFinite(available.Width) ? available.Width : rows.Max(r => r.Sum(c => c.DesiredSize.Width)), height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var y = 0.0;
        foreach (var row in Rows(final.Width))
        {
            if (row.Count == 0) continue;
            var rowWidth = row.Sum(c => c.DesiredSize.Width) + GapX * (row.Count - 1);
            var rowHeight = row.Max(c => c.DesiredSize.Height);
            var x = Math.Max(0, (final.Width - rowWidth) / 2);
            foreach (var child in row)
            {
                child.Arrange(new Rect(x, y + (rowHeight - child.DesiredSize.Height) / 2, child.DesiredSize.Width, child.DesiredSize.Height));
                x += child.DesiredSize.Width + GapX;
            }
            y += rowHeight + GapY;
        }
        return final;
    }
}
