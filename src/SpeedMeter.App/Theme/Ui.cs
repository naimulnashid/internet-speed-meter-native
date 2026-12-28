using System.Numerics;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.UI;

namespace SpeedMeter.App.Theme;

/// <summary>
/// Element builders for the design system. The pages are assembled in code from
/// these, so every card, label and panel head comes out of one definition -
/// the same role the original's shared CSS classes played.
/// </summary>
public static class Ui
{
    /* ---------------------------------------------------------------- Text */

    /// <summary>
    /// Text in one of Onyx's type styles (<see cref="OnyxText"/>), and in no
    /// other size. <paramref name="spacing"/> tightens a heading or a figure,
    /// in em. Text is selectable, as it was in the browser; labels on
    /// controls are not (see <see cref="NoSelect"/>): dragging there should
    /// press the control, not start a selection.
    /// </summary>
    public static TextBlock Text(
        string text,
        TextStyle style = TextStyle.Small,
        int weight = 400,
        Brush? brush = null,
        double spacing = 0,
        bool numeric = false,
        bool wrap = false,
        bool selectable = true)
    {
        var block = OnyxText.Of(text, style, brush, weight, numeric, selectable, wrap);
        if (spacing != 0) block.CharacterSpacing = (int)Math.Round(spacing * 1000);
        block.IsTextScaleFactorEnabled = true;
        return block;
    }

    /// <summary>The uppercase label style: score-card labels, table heads, callouts.</summary>
    public static TextBlock Caps(string text, Brush? brush = null) =>
        Text(text, TextStyle.Label, 600, brush ?? OnyxTheme.TextFaintBrush);

    public static TextBlock Mono(string text, Brush? brush = null) =>
        Text(text, TextStyle.Mono, 400, brush ?? OnyxTheme.TextDimBrush);

    /// <summary>A paragraph that wraps, with inline <c>code</c> runs marked by backticks.</summary>
    public static TextBlock Paragraph(string text, Brush? brush = null)
    {
        var size = OnyxText.Size(TextStyle.Small);
        var block = Text("", TextStyle.Small, 400, brush ?? OnyxTheme.TextFaintBrush, wrap: true);
        block.Text = null;
        var parts = text.Split('`');
        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length == 0) continue;
            var run = new Run { Text = parts[i] };
            if (i % 2 == 1)
            {
                run.FontFamily = OnyxFonts.Mono;
                run.FontSize = OnyxText.Size(TextStyle.Mono);
            }
            block.Inlines.Add(run);
        }
        block.LineHeight = size * 1.55;
        return block;
    }

    /* --------------------------------------------------------------- Cards */

    public static Border Card(UIElement child, Thickness padding, bool hover = false)
    {
        var card = new Border
        {
            Background = OnyxTheme.SurfaceBrush,
            BorderBrush = OnyxTheme.BorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(OnyxMetrics.Radius),
            Padding = padding,
            Child = child,
        };
        if (OnyxTheme.IsLight) Elevate(card, RestZ);
        if (hover) HoverLift(card);
        return card;
    }

    /// <summary>
    /// What shadows fall on: a plain surface behind the scrolling page. In WinUI 3
    /// a <see cref="ThemeShadow"/> outside a popup draws only onto elements
    /// registered as its receivers - with none, nothing shows - and a receiver
    /// may not be an ancestor of the caster. Set once by the window.
    /// </summary>
    public static UIElement? ShadowReceiver { get; set; }

    /// <summary>A shadow that falls on <see cref="ShadowReceiver"/>.</summary>
    public static ThemeShadow Shadow()
    {
        var shadow = new ThemeShadow();
        if (ShadowReceiver is not null) shadow.Receivers.Add(ShadowReceiver);
        return shadow;
    }

    /// <summary>A card's height above the page on the light theme, at rest and hovered.</summary>
    private const float RestZ = 12, HoverZ = 32;

    /// <summary>
    /// Elevation, the light theme's separation and its hover: a soft shadow
    /// that grows as the element rises. On black a shadow is invisible, so the
    /// dark theme keeps its border-and-lift instead.
    /// </summary>
    public static void Elevate(UIElement element, float z)
    {
        element.Shadow ??= Shadow();
        var t = element.Translation;
        element.Translation = new Vector3(t.X, t.Y, z);
    }

    /// <summary>
    /// The card hover: the border brightens and the card lifts 2px, both eased.
    /// Translation rather than a margin change, so nothing around it reflows.
    /// </summary>
    public static void HoverLift(Border card, double lift = 2)
    {
        // The same TranslateTransform the entry animation uses: WinUI refuses a
        // RenderTransform on an element that also has a TranslationTransition.
        card.PointerEntered += (_, _) =>
        {
            card.BorderBrush = OnyxTheme.BorderStrongBrush;
            if (OnyxTheme.IsLight) Elevate(card, HoverZ);
            Slide(card, -lift, 200);
        };
        card.PointerExited += (_, _) =>
        {
            card.BorderBrush = OnyxTheme.BorderBrush;
            if (OnyxTheme.IsLight) Elevate(card, RestZ);
            Slide(card, 0, 200);
        };
    }

    private static TranslateTransform Transform(UIElement element)
    {
        if (element.RenderTransform is TranslateTransform existing) return existing;
        var transform = new TranslateTransform();
        element.RenderTransform = transform;
        return transform;
    }

    private static void Slide(UIElement element, double to, int ms)
    {
        if (!Motion.Enabled)
        {
            Transform(element).Y = to;
            return;
        }
        var story = new Storyboard();
        var anim = new DoubleAnimation
        {
            To = to,
            Duration = new Duration(TimeSpan.FromMilliseconds(ms)),
            EasingFunction = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5 },
        };
        Storyboard.SetTarget(anim, Transform(element));
        Storyboard.SetTargetProperty(anim, "Y");
        story.Children.Add(anim);
        story.Begin();
    }

    /// <summary>
    /// A card with a title, an optional subtitle and an optional aside on the
    /// right (the web dashboard's CardTitle), then the body.
    /// </summary>
    public static Border Panel(string title, string? subtitle, UIElement? aside, UIElement body, bool rise = true)
    {
        var head = new Grid { ColumnSpacing = 19, Margin = new Thickness(0, 0, 0, 18.4) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titles = new StackPanel();
        var titleBlock = Text(title, TextStyle.H2, 600, spacing: -0.02);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetHeadingLevel(titleBlock, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
        titles.Children.Add(titleBlock);
        if (subtitle is not null)
        {
            var sub = Paragraph(subtitle, OnyxTheme.TextDimBrush);
            sub.Margin = new Thickness(0, 5, 0, 0);
            titles.Children.Add(sub);
        }
        head.Children.Add(titles);
        if (aside is FrameworkElement r)
        {
            Grid.SetColumn(r, 1);
            r.VerticalAlignment = VerticalAlignment.Top;
            head.Children.Add(r);
        }

        var stack = new StackPanel();
        stack.Children.Add(head);
        stack.Children.Add(body);
        var card = Card(stack, new Thickness(25.6));
        card.Margin = new Thickness(0, 0, 0, 18.4);
        if (rise) Rise(card);
        return card;
    }

    /* --------------------------------------------------------------- Small */

    public static Border Swatch(Color color, double size = 11, double radius = 3) => new()
    {
        Width = size,
        Height = size,
        CornerRadius = new CornerRadius(radius),
        Background = new SolidColorBrush(color),
        VerticalAlignment = VerticalAlignment.Center,
    };

    public enum BadgeKind { Plain, Ok, Caution, Bad, Accent }

    /// <summary>The small rounded label: a run's status, an app's kind ("store", "service").</summary>
    public static Border Badge(string text, BadgeKind kind = BadgeKind.Plain, Thickness? padding = null)
    {
        var (fg, bg, border) = kind switch
        {
            BadgeKind.Ok => (OnyxTheme.SuccessBrush, OnyxTheme.SuccessDimBrush, OnyxTheme.TransparentBrush),
            BadgeKind.Caution => (OnyxTheme.WarningBrush, OnyxTheme.WarningDimBrush, OnyxTheme.TransparentBrush),
            BadgeKind.Bad => (OnyxTheme.DangerBrush, OnyxTheme.DangerDimBrush, OnyxTheme.TransparentBrush),
            BadgeKind.Accent => (OnyxTheme.AccentBrightBrush, OnyxTheme.AccentDimBrush, OnyxTheme.TransparentBrush),
            _ => (OnyxTheme.TextDimBrush, OnyxTheme.TransparentBrush, OnyxTheme.BorderStrongBrush),
        };
        // A badge is a pill, and a pill's label is the small style, as a chip's.
        var label = Text(text, TextStyle.Small, 600, fg, selectable: false);
        return new Border
        {
            Padding = padding ?? new Thickness(9.6, 2, 9.6, 2.5),
            // Half the height: WinUI does not clamp an oversized radius as CSS does.
            CornerRadius = new CornerRadius(OnyxText.Size(TextStyle.Small)),
            BorderBrush = border,
            BorderThickness = new Thickness(1),
            Background = bg,
            VerticalAlignment = VerticalAlignment.Center,
            Child = label,
        };
    }

    /// <summary>
    /// A range chip. The active one is SOLID: accent-fill with white text
    /// (4.62:1) and a glow - never the plain accent with white (3.87:1).
    /// </summary>
    public static Button Chip(string text, bool active)
    {
        var label = Text(text, TextStyle.Small, 500, active ? OnyxTheme.OnAccentBrush : OnyxTheme.TextDimBrush, selectable: false);
        var chip = new Button
        {
            Content = label,
            Padding = new Thickness(13.6, 5.4, 13.6, 6.4),
            MinWidth = 0,
            BorderThickness = new Thickness(1),
            Background = active ? OnyxTheme.AccentFillBrush : OnyxTheme.TransparentBrush,
            BorderBrush = active ? OnyxTheme.AccentFillBrush : OnyxTheme.BorderStrongBrush,
        };
        // A pill: half the height. WinUI does not clamp an oversized radius as
        // CSS does, so the pill token (999) drew an ellipse; the height follows
        // the text size and the zoom, so it is read, not fixed.
        chip.SizeChanged += (_, e) => chip.CornerRadius = new CornerRadius(e.NewSize.Height / 2);
        chip.Resources["ButtonBackgroundPointerOver"] = active ? OnyxTheme.AccentFillBrush : OnyxTheme.TransparentBrush;
        chip.Resources["ButtonBackgroundPressed"] = active ? OnyxTheme.AccentFillBrush : OnyxTheme.TransparentBrush;
        chip.Resources["ButtonBorderBrushPointerOver"] = active ? OnyxTheme.AccentFillBrush : OnyxTheme.TextFaintBrush;
        chip.Resources["ButtonBorderBrushPressed"] = active ? OnyxTheme.AccentFillBrush : OnyxTheme.TextFaintBrush;
        // The label's colour is set here, so WinUI's disabled fill (a speed test
        // locks the chips) would leave white text on pale grey. Keep the look.
        chip.Resources["ButtonBackgroundDisabled"] = active ? OnyxTheme.AccentFillBrush : OnyxTheme.TransparentBrush;
        chip.Resources["ButtonBorderBrushDisabled"] = active ? OnyxTheme.AccentFillBrush : OnyxTheme.BorderStrongBrush;
        chip.PointerEntered += (_, _) => { if (!active) label.Foreground = OnyxTheme.TextBrush; };
        chip.PointerExited += (_, _) => { if (!active) label.Foreground = OnyxTheme.TextDimBrush; };
        chip.TranslationTransition = new Vector3Transition { Duration = TimeSpan.FromMilliseconds(180) };
        chip.PointerEntered += (_, _) => chip.Translation = new Vector3(0, -1, OnyxTheme.IsLight ? 6 : 0);
        if (OnyxTheme.IsLight) chip.Shadow = Shadow();
        chip.PointerExited += (_, _) => chip.Translation = Vector3.Zero;
        OnyxCursor.Hand(chip);
        return chip;
    }

    /// <summary>A thin share bar: the track, and a fill in the given colour.</summary>
    public static Grid ShareBar(double fraction, Brush fill, double height = 6, int delayMs = 0)
    {
        var grid = new Grid { Height = height, VerticalAlignment = VerticalAlignment.Center };
        grid.Children.Add(new Border { Background = OnyxTheme.SurfaceInsetBrush, CornerRadius = new CornerRadius(height / 2) });
        var bar = new Border
        {
            Background = fill,
            CornerRadius = new CornerRadius(height / 2),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        grid.Children.Add(bar);
        grid.SizeChanged += (_, e) => bar.Width = Math.Max(0, Math.Min(1, fraction)) * e.NewSize.Width;
        GrowX(bar, 700, delayMs);
        return grid;
    }

    /// <summary>Grows an element in from its left edge (the web's `grow` keyframes).</summary>
    public static void GrowX(FrameworkElement element, int ms, int delayMs = 0)
    {
        if (!Motion.Enabled) return;
        var scale = new ScaleTransform { ScaleX = 0 };
        element.RenderTransform = scale;
        var story = new Storyboard();
        var anim = new DoubleAnimation
        {
            From = 0,
            To = 1,
            BeginTime = TimeSpan.FromMilliseconds(delayMs),
            Duration = new Duration(TimeSpan.FromMilliseconds(ms)),
            EasingFunction = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5 },
        };
        Storyboard.SetTarget(anim, scale);
        Storyboard.SetTargetProperty(anim, "ScaleX");
        story.Children.Add(anim);
        story.Begin();
    }

    /// <summary>
    /// The "i" that explains a figure: a real, focusable button whose tooltip
    /// carries the text, and whose accessible name and description say it too.
    /// </summary>
    public static Button InfoTip(string label, string text)
    {
        var glyph = Text("i", TextStyle.Caption, 700, OnyxTheme.TextFaintBrush, selectable: false);
        glyph.HorizontalAlignment = HorizontalAlignment.Center;
        glyph.VerticalAlignment = VerticalAlignment.Center;
        var button = new Button
        {
            Width = 19,
            Height = 19,
            MinWidth = 0,
            MinHeight = 0,
            Padding = new Thickness(0),
            Background = OnyxTheme.TransparentBrush,
            BorderBrush = OnyxTheme.BorderStrongBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9.5),
            Content = glyph,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 0, 0),
        };
        button.Resources["ButtonBackgroundPointerOver"] = OnyxTheme.TransparentBrush;
        button.Resources["ButtonBackgroundPressed"] = OnyxTheme.TransparentBrush;
        button.Resources["ButtonBorderBrushPointerOver"] = OnyxTheme.AccentBrush;
        button.Resources["ButtonBorderBrushPressed"] = OnyxTheme.AccentBrush;
        button.PointerEntered += (_, _) => glyph.Foreground = OnyxTheme.AccentBrush;
        button.PointerExited += (_, _) => glyph.Foreground = OnyxTheme.TextFaintBrush;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, label);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetFullDescription(button, text);
        ToolTipService.SetToolTip(button, TipContent(text));
        ToolTipService.SetPlacement(button, PlacementMode.Bottom);
        OnyxCursor.Hand(button);
        return button;
    }

    /// <summary>A tooltip body in the explainer style: 290px wide, muted text.</summary>
    public static ToolTip TipContent(string text)
    {
        var block = Text(text, TextStyle.Small, 400, OnyxTheme.TextDimBrush, wrap: true);
        block.LineHeight = 22;
        return new ToolTip
        {
            Content = block,
            MaxWidth = 320,
            Background = OnyxTheme.PopoverBrush,
            BorderBrush = OnyxTheme.BorderStrongBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(OnyxMetrics.RadiusSm),
            Padding = new Thickness(13, 11, 13, 11),
        };
    }

    /// <summary>A text-only tooltip for things like a clipped label.</summary>
    public static void SetTip(FrameworkElement element, string text) =>
        ToolTipService.SetToolTip(element, TipContent(text));

    /// <summary>Turns text selection off throughout a control's content.</summary>
    public static T NoSelect<T>(T content) where T : class
    {
        switch (content)
        {
            case TextBlock block:
                block.IsTextSelectionEnabled = false;
                break;
            case Panel panel:
                foreach (var child in panel.Children) NoSelect(child);
                break;
            case Border border when border.Child is not null:
                NoSelect(border.Child);
                break;
            case ContentControl control when control.Content is not null:
                NoSelect(control.Content);
                break;
        }
        return content;
    }

    /* ------------------------------------------------------------ Buttons */

    /// <summary>
    /// Gives every item of a menu, submenus included, hover and press fills
    /// that follow the app's theme (see <see cref="OnyxTheme.HoverFillBrush"/>).
    /// Call once the items are added, on every <see cref="MenuFlyout"/>.
    /// </summary>
    public static MenuFlyout Menu(MenuFlyout flyout)
    {
        static void Style(IList<MenuFlyoutItemBase> items)
        {
            foreach (var item in items)
            {
                // Toggle and radio items read the Toggle keys; a submenu its own.
                foreach (var kind in new[] { "MenuFlyoutItem", "ToggleMenuFlyoutItem", "MenuFlyoutSubItem" })
                {
                    item.Resources[$"{kind}BackgroundPointerOver"] = OnyxTheme.HoverFillBrush;
                    item.Resources[$"{kind}BackgroundPressed"] = OnyxTheme.HoverFillBrush;
                }
                item.Resources["MenuFlyoutSubItemBackgroundSubMenuOpened"] = OnyxTheme.HoverFillBrush;
                if (item is MenuFlyoutSubItem sub) Style(sub.Items);
            }
        }
        Style(flyout.Items);
        return flyout;
    }

    /// <summary>
    /// The hover fill laid over a ground, as one solid colour: for a control
    /// with a fill of its own, and for the caption buttons, whose hover
    /// colour Windows draws without transparency.
    /// </summary>
    public static Color HoverOn(Color ground)
    {
        var hover = OnyxTheme.HoverFillBrush.Color;
        return OnyxTheme.Mix(ground, Color.FromArgb(255, hover.R, hover.G, hover.B), hover.A / 255.0);
    }

    /// <summary>The outlined button. <paramref name="primary"/> is the accent one (Refresh).</summary>
    public static Button Button(object content, bool primary = false, Thickness? padding = null)
    {
        var button = new Button
        {
            Content = NoSelect(content),
            FontFamily = OnyxFonts.Sans,
            FontSize = OnyxText.Size(TextStyle.Small),
            FontWeight = OnyxFonts.Weight(570),
            Padding = padding ?? new Thickness(19, 10, 19, 10),
            CornerRadius = new CornerRadius(OnyxMetrics.RadiusSm),
            BorderThickness = new Thickness(1),
            Background = primary ? OnyxTheme.AccentDimBrush : OnyxTheme.SurfaceBrush,
            BorderBrush = primary ? OnyxTheme.AccentFillBrush : OnyxTheme.BorderStrongBrush,
            Foreground = primary ? OnyxTheme.AccentBrightBrush : OnyxTheme.TextBrush,
        };
        // Solid, over the button's own surface: a see-through fill would show a tinted card behind it.
        var hover = primary ? OnyxTheme.AccentDimBrush : new SolidColorBrush(HoverOn(OnyxTheme.SurfaceBrush.Color));
        button.Resources["ButtonBackgroundPointerOver"] = hover;
        button.Resources["ButtonBackgroundPressed"] = hover;
        button.Resources["ButtonBorderBrushPointerOver"] = OnyxTheme.AccentBrush;
        button.Resources["ButtonBorderBrushPressed"] = OnyxTheme.AccentBrush;
        button.Resources["ButtonForegroundPointerOver"] = primary ? OnyxTheme.AccentBrightBrush : OnyxTheme.TextBrush;
        button.Resources["ButtonForegroundPressed"] = primary ? OnyxTheme.AccentBrightBrush : OnyxTheme.TextBrush;
        button.Resources["ButtonBackgroundDisabled"] = primary ? OnyxTheme.AccentDimBrush : OnyxTheme.SurfaceBrush;
        button.Resources["ButtonBorderBrushDisabled"] = primary ? OnyxTheme.AccentFillBrush : OnyxTheme.BorderStrongBrush;
        button.Resources["ButtonForegroundDisabled"] = primary ? OnyxTheme.AccentBrightBrush : OnyxTheme.TextDimBrush;
        button.TranslationTransition = new Vector3Transition { Duration = TimeSpan.FromMilliseconds(180) };
        button.PointerEntered += (_, _) => { if (button.IsEnabled) button.Translation = new Vector3(0, -1, OnyxTheme.IsLight ? 6 : 0); };
        if (OnyxTheme.IsLight) button.Shadow = Shadow();
        button.PointerExited += (_, _) => button.Translation = Vector3.Zero;
        OnyxCursor.Hand(button);
        return button;
    }

    /// <summary>A text link in the accent colour, like "← All projects".</summary>
    public static HyperlinkButton Link(string text, Action onClick, Brush? brush = null)
    {
        var link = new HyperlinkButton
        {
            Content = Text(text, TextStyle.Small, 400, brush ?? OnyxTheme.TextDimBrush, selectable: false),
            Padding = new Thickness(0),
            Margin = new Thickness(0),
            Background = OnyxTheme.TransparentBrush,
        };
        link.Resources["HyperlinkButtonBackgroundPointerOver"] = OnyxTheme.TransparentBrush;
        link.Resources["HyperlinkButtonBackgroundPressed"] = OnyxTheme.TransparentBrush;
        OnyxCursor.Hand(link);
        link.Click += (_, _) => onClick();
        return link;
    }

    /// <summary>
    /// Makes an element a link: a tap anywhere on it, or Enter / Space with
    /// focus, runs <paramref name="open"/>. The tap is taken with
    /// handledEventsToo, because selectable text inside marks it handled.
    /// </summary>
    public static void Clickable(FrameworkElement element, string name, Action open)
    {
        element.AddHandler(UIElement.TappedEvent, new Microsoft.UI.Xaml.Input.TappedEventHandler((_, e) =>
        {
            // A button inside (an info tip) does its own thing, not the link's.
            for (var d = e.OriginalSource as DependencyObject; d is not null && d != element; d = VisualTreeHelper.GetParent(d))
                if (d is ButtonBase) return;
            open();
        }), handledEventsToo: true);
        OnyxCursor.Hand(element);
        element.IsTabStop = true;
        element.UseSystemFocusVisuals = true;
        element.FocusVisualMargin = new Thickness(-3);
        element.KeyDown += (_, e) =>
        {
            if (e.Key is Windows.System.VirtualKey.Enter or Windows.System.VirtualKey.Space) open();
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(element, name);
    }

    /* ------------------------------------------------------------- Motion */

    /// <summary>
    /// The "rise" entry: fade in from 14px below, staggered by <paramref name="delayMs"/>.
    /// Skipped when the system asks for reduced motion.
    /// </summary>
    public static void Rise(UIElement element, int delayMs = 0)
    {
        if (!Motion.Enabled) return;
        var transform = Transform(element);
        transform.Y = 14;
        element.Opacity = 0;
        var ease = new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5 };
        var story = new Storyboard();
        var begin = TimeSpan.FromMilliseconds(delayMs);
        var duration = new Duration(TimeSpan.FromMilliseconds(450));

        var fade = new DoubleAnimation { From = 0, To = 1, Duration = duration, BeginTime = begin, EasingFunction = ease };
        Storyboard.SetTarget(fade, element);
        Storyboard.SetTargetProperty(fade, "Opacity");
        story.Children.Add(fade);

        var slide = new DoubleAnimation { From = 14, To = 0, Duration = duration, BeginTime = begin, EasingFunction = ease };
        Storyboard.SetTarget(slide, transform);
        Storyboard.SetTargetProperty(slide, "Y");
        story.Children.Add(slide);
        story.Begin();
    }
}

/// <summary>Whether to animate: the system's setting, and not during a quiet refresh.</summary>
public static class Motion
{
    /// <summary>
    /// Set while a page is rebuilt for a quiet refresh (a minute landing in the
    /// history): the same page again must not replay its entrance.
    /// </summary>
    public static bool Quiet { get; set; }

    public static bool Enabled => !Quiet && OnyxMotion.Enabled;
}
