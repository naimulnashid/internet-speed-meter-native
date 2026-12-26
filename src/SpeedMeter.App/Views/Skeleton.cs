using SpeedMeter.App.Charting;
using SpeedMeter.App.Controls;
using SpeedMeter.App.Theme;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;

namespace SpeedMeter.App.Views;

/// <summary>
/// Loading skeletons (rulebook: components, "Skeleton"): a page built by its
/// OWN build code from stand-in data, then turned into shapes, so nothing
/// moves when the real data lands, because every height came from the real
/// layout. A skeleton cannot drift from a page it is.
/// </summary>
/// <remarks>
/// What the conversion does: text keeps its layout but is painted as a bar
/// behind each line; a chart becomes a plain block of its own height;
/// swatches, cells and bars go neutral; images never show; nothing is
/// interactive; and the whole page pulses gently. Cards keep their surface;
/// one with a ground of its own (a tint) says so with <see cref="Card"/>.
/// </remarks>
public static class Skeleton
{
    /// <summary>Marks a skeleton's root, so controls inside can tell (see <see cref="Contains"/>).</summary>
    private const string Marker = "onyx-skeleton";

    private static readonly DependencyProperty IsCardProperty =
        DependencyProperty.RegisterAttached("IsCard", typeof(bool), typeof(Skeleton), new PropertyMetadata(false));

    /// <summary>
    /// Says a border is a card although its ground is not the surface brush (a
    /// tinted card): its skeleton is a plain card, not one block of bar.
    /// </summary>
    public static T Card<T>(T card) where T : FrameworkElement
    {
        card.SetValue(IsCardProperty, true);
        return card;
    }

    /// <summary>Turns a built page into its skeleton, in place.</summary>
    public static T Apply<T>(T root) where T : FrameworkElement
    {
        root.Tag = Marker;
        root.IsHitTestVisible = false;
        Walk(root, PageBar);
        Pulse(root);
        return root;
    }

    /// <summary>
    /// Whether an element sits inside a skeleton. A logo that would load, or
    /// a count-up that would animate, asks this first.
    /// </summary>
    public static bool Contains(DependencyObject element)
    {
        for (var e = element; e is not null; e = VisualTreeHelper.GetParent(e))
            if (e is FrameworkElement { Tag: Marker }) return true;
        return false;
    }

    /// <summary>The bar is the border shade: the quietest that still shows on a card in both themes.</summary>
    internal static Brush Bar => OnyxTheme.BorderBrush;

    /// <summary>
    /// The bar straight on the page (a section title, a filter row), one shade
    /// stronger: on the light canvas the border shade is about 1.01:1, unseen.
    /// </summary>
    private static Brush PageBar => OnyxTheme.BorderStrongBrush;

    private static bool IsGround(Brush? brush) =>
        brush is null || ReferenceEquals(brush, OnyxTheme.SurfaceBrush) || ReferenceEquals(brush, OnyxTheme.CanvasBrush)
        || ReferenceEquals(brush, OnyxTheme.TransparentBrush) || brush is SolidColorBrush { Color.A: 0 };

    /// <summary>A line that is part of the layout, not a colour with a meaning (a red badge's edge).</summary>
    private static bool IsEdge(Brush? brush) =>
        brush is null || ReferenceEquals(brush, OnyxTheme.BorderBrush) || ReferenceEquals(brush, OnyxTheme.BorderStrongBrush)
        || ReferenceEquals(brush, OnyxTheme.TransparentBrush);

    private static void Walk(object? node, Brush bar)
    {
        switch (node)
        {
            case ChartSurface chart:
                // A chart is a block of its own height: its shapes are data.
                chart.Background = Bar;
                chart.CornerRadius = new CornerRadius(OnyxMetrics.RadiusSm);
                foreach (var child in chart.Children) child.Visibility = Visibility.Collapsed;
                return;
            case TextBlock text:
                TextBar(text, bar);
                return;
            case RichTextBlock rich:
                rich.Foreground = OnyxTheme.TransparentBrush;
                return;
            case Shape shape:
                if (shape.Fill is not null) shape.Fill = bar;
                if (shape.Stroke is not null) shape.Stroke = bar;
                return;
            case FontIcon icon:
                // An icon is a mark of its own colour (a download arrow in the accent): neutral.
                icon.Foreground = bar;
                return;
            case Image image:
                image.Opacity = 0;
                return;
            case ProgressRing ring:
                ring.Visibility = Visibility.Collapsed;
                return;
            case Border border:
                if ((bool)border.GetValue(IsCardProperty)) border.Background = OnyxTheme.SurfaceBrush;
                // A filled box inside a card (a swatch, a share bar, a badge) goes neutral.
                else if (!IsGround(border.Background)) border.Background = bar;
                if (!IsEdge(border.BorderBrush)) border.BorderBrush = bar;
                Walk(border.Child, ReferenceEquals(border.Background, OnyxTheme.SurfaceBrush) ? Bar : bar);
                return;
            case Panel panel:
                if (!IsGround(panel.Background)) panel.Background = bar;
                foreach (var child in panel.Children) Walk(child, bar);
                return;
            case OnyxPicker picker:
                // A range menu in a card head ("Last 30 days"): a field of its own size, no text, no chevron.
                picker.Background = picker.BorderBrush = bar;
                if (picker.Content is UIElement face) face.Opacity = 0;
                picker.IsTabStop = false;
                return;
            case Button button:
                // A chip is a pill of its own size: no label, no edge, no accent,
                // and not a stop for Tab (hit testing is off, the keyboard is not).
                // Enabled, so the template paints these two and not its disabled
                // colours. The control's own resources are left alone: writing a
                // key into them here threw 0x800F0902 (2026-11-16).
                button.IsEnabled = true;
                button.Background = button.BorderBrush = bar;
                button.Opacity = 1;
                button.IsTabStop = false;
                // A button whose content is a plain string draws it in its Foreground.
                button.Foreground = OnyxTheme.TransparentBrush;
                if (button.Content is TextBlock label) label.Foreground = OnyxTheme.TransparentBrush;
                // A button built from an icon and a label (Sync now) is walked like any panel.
                else Walk(button.Content, bar);
                return;
            case TextBox field:
                field.Background = field.BorderBrush = bar;
                field.Foreground = OnyxTheme.TransparentBrush;
                // Emptied, not repainted: an app may set its colour in the control's resources.
                field.PlaceholderText = "";
                field.IsTabStop = false;
                return;
            case ContentControl control:
                Walk(control.Content, bar);
                return;
            case UserControl control:
                Walk(control.Content, bar);
                return;
            case Viewbox box:
                Walk(box.Child, bar);
                return;
        }
    }

    /// <summary>Text laid out as itself, shown as a bar behind every line.</summary>
    private static void TextBar(TextBlock text, Brush bar)
    {
        text.Foreground = OnyxTheme.TransparentBrush;
        text.IsTextSelectionEnabled = false;
        void Highlight()
        {
            text.TextHighlighters.Clear();
            var length = text.Text?.Length ?? 0;
            if (length == 0) return;
            var highlighter = new TextHighlighter { Background = bar, Foreground = OnyxTheme.TransparentBrush };
            highlighter.Ranges.Add(new TextRange { StartIndex = 0, Length = length });
            text.TextHighlighters.Add(highlighter);
        }
        Highlight();
        // A count-up writes its final figure after this runs.
        text.Loaded += (_, _) => Highlight();
    }

    private static void Pulse(FrameworkElement root)
    {
        if (!OnyxMotion.Enabled) return;
        var fade = new DoubleAnimation
        {
            From = 1, To = 0.55, Duration = new Duration(TimeSpan.FromMilliseconds(900)),
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };
        Storyboard.SetTarget(fade, root);
        Storyboard.SetTargetProperty(fade, "Opacity");
        var story = new Storyboard { RepeatBehavior = RepeatBehavior.Forever, AutoReverse = true };
        story.Children.Add(fade);
        root.Loaded += (_, _) => story.Begin();
        root.Unloaded += (_, _) => story.Stop();
    }
}
