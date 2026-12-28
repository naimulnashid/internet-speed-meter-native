using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using SpeedMeter.App.Charting;
using SpeedMeter.App.Controls;
using SpeedMeter.App.Theme;
using SpeedMeter.Core;
using SpeedMeter.Core.View;

namespace SpeedMeter.App.Views;

/// <summary>Pieces more than one page draws.</summary>
public static class Parts
{
    /// <summary>The small uppercase label over a figure.</summary>
    public static TextBlock StatLabel(string text)
    {
        var label = Ui.Caps(text);
        label.IsTextSelectionEnabled = false;
        return label;
    }

    /// <summary>
    /// A rate in the stat style with its unit set smaller - "234 Mbps" -
    /// counting up to its value in the final unit, so it never passes through
    /// a different one. The unit is a fraction of the figure, never a size of its own.
    /// </summary>
    public static StackPanel RateValue(double bytesPerSecond, UnitMode units, Brush? brush = null)
    {
        var size = OnyxText.Size(TextStyle.Stat);
        var (text, unit) = Format.SplitRate(bytesPerSecond, units);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = size * 0.14 };
        var value = Ui.Text(text, TextStyle.Stat, 650, brush ?? OnyxTheme.TextBrush, -0.035, numeric: true);
        if (double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var number))
        {
            var decimals = text.Contains('.') ? text.Split('.')[1].Length : 0;
            CountUp.Apply(value, number, v => v.ToString("F" + decimals, System.Globalization.CultureInfo.InvariantCulture));
        }
        row.Children.Add(value);
        var unitText = Ui.Text(unit, TextStyle.Stat, 600, OnyxTheme.TextDimBrush);
        unitText.FontSize = size * 0.42;
        unitText.VerticalAlignment = VerticalAlignment.Bottom;
        unitText.Margin = new Thickness(0, 0, 0, size * 0.14);
        row.Children.Add(unitText);
        return row;
    }

    /// <summary>A plain figure ("49", "ms") in the same type as <see cref="RateValue"/>.</summary>
    public static StackPanel Figure(string value, string? unit, Brush? brush = null)
    {
        var size = OnyxText.Size(TextStyle.Stat);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = size * 0.14 };
        row.Children.Add(Ui.Text(value, TextStyle.Stat, 650, brush ?? OnyxTheme.TextBrush, -0.035, numeric: true));
        if (unit is not null)
        {
            var unitText = Ui.Text(unit, TextStyle.Stat, 600, OnyxTheme.TextDimBrush);
            unitText.FontSize = size * 0.42;
            unitText.VerticalAlignment = VerticalAlignment.Bottom;
            unitText.Margin = new Thickness(0, 0, 0, size * 0.14);
            row.Children.Add(unitText);
        }
        return row;
    }

    /// <summary>A figure card: label (with an optional icon at the right), the value, and lines under it.</summary>
    public static Border FigureCard(string label, UIElement value, IEnumerable<string?> lines, int delay = 0, UIElement? icon = null, UIElement? footer = null, (string Name, Action Open)? link = null)
    {
        var stack = new StackPanel();
        var head = new Microsoft.UI.Xaml.Controls.Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var name = StatLabel(label);
        name.IsTextTrimmedChanged += (_, _) => ToolTipService.SetToolTip(name, name.IsTextTrimmed ? Ui.TipContent(label) : null);
        head.Children.Add(name);
        if (icon is FrameworkElement i)
        {
            Microsoft.UI.Xaml.Controls.Grid.SetColumn(i, 1);
            head.Children.Add(i);
        }
        stack.Children.Add(head);
        if (value is FrameworkElement fe) fe.Margin = new Thickness(0, 8, 0, 0);
        stack.Children.Add(value);
        var first = true;
        foreach (var line in lines)
        {
            // A blank line keeps its place, so a card does not grow when its figures land.
            var text = Ui.Text(line ?? " ", TextStyle.Small, 400, first ? OnyxTheme.TextDimBrush : OnyxTheme.TextFaintBrush, wrap: true, numeric: true);
            text.Margin = new Thickness(0, first ? 6 : 3, 0, 0);
            stack.Children.Add(text);
            first = false;
        }
        if (footer is FrameworkElement f)
        {
            f.Margin = new Thickness(0, 16, 0, 0);
            stack.Children.Add(f);
        }
        // A card with a chart in it does not lift: the chart would move under the pointer reading it.
        var card = Ui.Card(stack, new Thickness(25.6), hover: footer is null);
        if (link is { } to) Ui.Clickable(card, to.Name, to.Open);
        Ui.Rise(card, delay);
        return card;
    }

    /// <summary>A chart's highest value, at the top right of its head: when it was, and what it was.</summary>
    public static StackPanel Callout(string label, string date, string value)
    {
        var box = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9, HorizontalAlignment = HorizontalAlignment.Right };
        var l = Ui.Caps(label);
        l.VerticalAlignment = VerticalAlignment.Bottom;
        head.Children.Add(l);
        head.Children.Add(Ui.Text(date, TextStyle.Small, 500, OnyxTheme.TextDimBrush));
        box.Children.Add(head);
        var v = Ui.Text(value, TextStyle.H2, 650, OnyxTheme.AccentBrightBrush, -0.02, numeric: true);
        v.HorizontalAlignment = HorizontalAlignment.Right;
        box.Children.Add(v);
        return box;
    }

    public static FitGrid Grid(double min, params UIElement[] children)
    {
        var grid = FitGrid.AutoFit(min, 18.4);
        foreach (var c in children) grid.Children.Add(c);
        grid.Margin = new Thickness(0, 0, 0, 18.4);
        return grid;
    }

    /// <summary>A red-bordered alert, for something genuinely wrong.</summary>
    public static Border Alert(string title, string body, string? detail = null)
    {
        var stack = new StackPanel();
        stack.Children.Add(Ui.Text(title, TextStyle.H2, 600, OnyxTheme.DangerBrush, wrap: true));
        var b = Ui.Paragraph(body, OnyxTheme.TextBrush);
        b.Margin = new Thickness(0, 6, 0, 0);
        stack.Children.Add(b);
        if (detail is not null)
        {
            var d = Ui.Paragraph(detail, OnyxTheme.TextDimBrush);
            d.Margin = new Thickness(0, 9, 0, 0);
            stack.Children.Add(d);
        }
        var alert = new Border
        {
            Padding = new Thickness(21, 18, 21, 18),
            CornerRadius = new CornerRadius(OnyxMetrics.Radius),
            BorderBrush = OnyxTheme.DangerBrush,
            BorderThickness = new Thickness(1),
            Background = OnyxTheme.DangerDimBrush,
            Margin = new Thickness(0, 0, 0, 18.4),
            Child = stack,
        };
        Ui.Rise(alert);
        return alert;
    }

    /// <summary>
    /// The explanatory note: a bold lead sentence, then the rest, in a quiet
    /// box. <c>`code`</c> runs are set in the mono face.
    /// </summary>
    public static Border Note(string lead, string body, bool warn = false)
    {
        var text = Ui.Paragraph(body, OnyxTheme.TextDimBrush);
        text.Inlines.Insert(0, new Run { Text = lead + " ", FontWeight = OnyxFonts.Weight(600), Foreground = warn ? OnyxTheme.DangerBrush : OnyxTheme.TextBrush });
        return new Border
        {
            Padding = new Thickness(20, 16, 20, 16),
            CornerRadius = new CornerRadius(OnyxMetrics.Radius),
            BorderBrush = warn ? OnyxTheme.DangerBrush : OnyxTheme.BorderBrush,
            BorderThickness = new Thickness(1),
            Background = warn ? OnyxTheme.DangerDimBrush : OnyxTheme.SurfaceInsetBrush,
            Margin = new Thickness(0, 0, 0, 18.4),
            Child = text,
        };
    }

    /// <summary>The centred "nothing here" message, with an optional action.</summary>
    public static StackPanel Empty(string title, string body, UIElement? action = null)
    {
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Padding = new Thickness(16, 64, 16, 64), MaxWidth = 620 };
        var h = Ui.Text(title, TextStyle.H1, 600, spacing: -0.02);
        h.HorizontalAlignment = HorizontalAlignment.Center;
        stack.Children.Add(h);
        var p = Ui.Paragraph(body, OnyxTheme.TextDimBrush);
        p.TextAlignment = TextAlignment.Center;
        p.Margin = new Thickness(0, 13, 0, 22);
        stack.Children.Add(p);
        if (action is FrameworkElement a)
        {
            a.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(a);
        }
        return stack;
    }

    /// <summary>"■ Down  ■ Up", centred under a chart: Onyx's chart key.</summary>
    public static ChartLegend Legend() => new([new LegendItem("Down", Directions.Down), new LegendItem("Up", Directions.Up)]);

    /// <summary>A mono cell: the dates in the runs table.</summary>
    public static TextBlock MonoCell(string text, Brush? brush = null) => Ui.Mono(text, brush ?? OnyxTheme.TextBrush);

    /// <summary>A badge glyph for a result card, in the card's tone.</summary>
    public static FontIcon Icon(string glyph, Brush? brush = null) => new()
    {
        Glyph = glyph,
        FontSize = 18,
        Foreground = brush ?? OnyxTheme.TextFaintBrush,
        VerticalAlignment = VerticalAlignment.Top,
    };
}
