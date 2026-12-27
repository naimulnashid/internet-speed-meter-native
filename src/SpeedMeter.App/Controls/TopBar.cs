using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.Foundation;
using SpeedMeter.App.Theme;
using Windows.UI;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace SpeedMeter.App.Controls;

/*
 * The frame round every page of a Windows app (rulebook: components, "Window
 * frame"): the title bar, the top bar with its buttons, and the footer.
 *
 *   OnyxFrame.TitleBar       the app's mark and name, in the bar's own fill
 *   OnyxFrame.PaintCaption   the minimise, maximise and close buttons to match
 *   OnyxFrame.Footer         two lines of small print under a rule that shows in both themes
 *   OnyxTopBar               tabs left; status, action, theme and settings right; wraps by content
 *   OnyxTopBar.Tab, IconButton, ThemeButton
 *   OnyxSyncButton           "Sync now" or "Refresh": the accent, the arrows, and what it is doing
 *
 * It is one file because it was five: each app wrote its own, and they drifted
 * into round and square buttons, a dot or an icon on Sync, grey and white title
 * bars, and a footer line nobody could see. An app gives this its words and its
 * actions, never a colour, a size or a radius.
 */

/// <summary>The parts of the window that are not the page or the top bar.</summary>
public static class OnyxFrame
{
    /// <summary>The height of the title bar's row.</summary>
    public const double TitleBarHeight = 36;

    /// <summary>The drag area: the app's icon at 16 and its name. Give it to <c>SetTitleBar</c>.</summary>
    public static Grid TitleBar(string name, FrameworkElement icon)
    {
        // The bar's fill, never the canvas: on the light page a title bar of the page's grey has no edge.
        var bar = new Grid { Background = OnyxTheme.TopbarBrush, Padding = new Thickness(16, 0, 150, 0) };
        var title = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        title.Children.Add(icon);
        title.Children.Add(OnyxText.Of(name, TextStyle.Caption, OnyxTheme.TextFaintBrush, 500, selectable: false));
        bar.Children.Add(title);
        return bar;
    }

    /// <summary>The caption buttons' colours. Call when the window opens and on every theme change: Windows keeps what it was given.</summary>
    public static void PaintCaption(AppWindow window)
    {
        var bar = window.TitleBar;
        // Solid: Windows draws a caption button's hover without transparency.
        var hover = OnyxTheme.HoverFillBrush.Color;
        var ground = OnyxTheme.TopbarBrush.Color;
        ground = OnyxTheme.Mix(OnyxTheme.CanvasBrush.Color, Color.FromArgb(255, ground.R, ground.G, ground.B), ground.A / 255.0);
        bar.ButtonBackgroundColor = Colors.Transparent;
        bar.ButtonInactiveBackgroundColor = Colors.Transparent;
        bar.ButtonForegroundColor = OnyxTheme.TextDimBrush.Color;
        bar.ButtonInactiveForegroundColor = OnyxTheme.TextFaintBrush.Color;
        bar.ButtonHoverBackgroundColor = OnyxTheme.Mix(ground, Color.FromArgb(255, hover.R, hover.G, hover.B), hover.A / 255.0);
        bar.ButtonHoverForegroundColor = OnyxTheme.TextBrush.Color;
        bar.ButtonPressedBackgroundColor = OnyxTheme.BorderStrongBrush.Color;
        bar.ButtonPressedForegroundColor = OnyxTheme.TextBrush.Color;
    }

    /// <summary>The page's footer: what the app does with the network on the left, the copyright on the right.</summary>
    public static Border Footer(string left, string right) =>
        Footer(OnyxText.Of(left, TextStyle.Caption, OnyxTheme.TextFaintBrush), right);

    /// <summary>The same with the app's own text block on the left, for words that change (a phone's inbox was set up).</summary>
    public static Border Footer(TextBlock left, string right)
    {
        var grid = new Grid { ColumnSpacing = 24 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(left);
        var end = OnyxText.Of(right, TextStyle.Caption, OnyxTheme.TextFaintBrush);
        Grid.SetColumn(end, 1);
        grid.Children.Add(end);
        return new Border
        {
            Margin = new Thickness(0, 54, 0, 0),
            Padding = new Thickness(0, 22, 0, 0),
            // border-strong: straight on the light canvas, border is 1.01:1, unseen.
            BorderBrush = OnyxTheme.BorderStrongBrush,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Child = grid,
        };
    }
}

/// <summary>
/// The top bar. Left: tabs, or a heading and tabs. Right, in this order: a
/// status (live figures, "Last refreshed"), the primary action, a thin
/// divider, the theme button, Settings.
/// </summary>
/// <remarks>
/// It wraps by what it holds, not by a width (rulebook: ui, "Navigation" 7):
/// first the status goes to a row of its own, then the buttons do. Measured in
/// a panel rather than on SizeChanged, so the zoom and a button whose words
/// change are both counted, and nothing is ever cut off at the edge.
/// </remarks>
public sealed class OnyxTopBar : UserControl
{
    /// <summary>Every button in the bar is this tall, and an icon button this wide.</summary>
    public const double ControlSize = 40;

    /// <param name="left">The tabs (see <see cref="Tab"/>), in a horizontal panel.</param>
    /// <param name="settings">An <see cref="IconButton"/> with the settings menu as its flyout.</param>
    /// <param name="setTheme">Stores and applies "dark" or "light".</param>
    /// <param name="action">The primary action, usually an <see cref="OnyxSyncButton"/>. Optional.</param>
    /// <param name="status">Text or live figures. One that can give way should trim: it is never offered more than the bar's width. Optional.</param>
    public OnyxTopBar(FrameworkElement left, Button settings, Action<string> setTheme, FrameworkElement? action = null, FrameworkElement? status = null)
    {
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Row.Gap };
        tools.Children.Add(ThemeButton(setTheme));
        tools.Children.Add(settings);
        IsTabStop = false;
        Content = new Border
        {
            Padding = new Thickness(0, 10, 0, 10),
            MinHeight = OnyxMetrics.TopbarMinH,
            Background = OnyxTheme.TopbarBrush,
            BorderBrush = OnyxTheme.BorderBrush,
            BorderThickness = new Thickness(0, 1, 0, 1),
            Child = new Row(left, status, action, new Border { Width = 1, Height = 22, Background = OnyxTheme.BorderStrongBrush }, tools),
        };
    }

    /// <summary>A page's tab. Mark the current one with <see cref="Mark"/>.</summary>
    public static Button Tab(string label, Action open)
    {
        var tab = new Button
        {
            Content = OnyxText.Of(label, TextStyle.Small, OnyxTheme.TextDimBrush, 500, selectable: false),
            Padding = new Thickness(14.4, 7.2, 14.4, 7.2),
            CornerRadius = new CornerRadius(OnyxMetrics.RadiusSm),
            BorderThickness = new Thickness(0),
            Background = OnyxTheme.TransparentBrush,
        };
        tab.Resources["ButtonBackgroundPointerOver"] = OnyxTheme.HoverFillBrush;
        tab.Resources["ButtonBackgroundPressed"] = OnyxTheme.HoverFillBrush;
        tab.Click += (_, _) => open();
        return OnyxCursor.Hand(tab);
    }

    /// <summary>Shows a tab as the page that is open, or not.</summary>
    public static void Mark(Button tab, bool current)
    {
        tab.Background = current ? OnyxTheme.AccentDimBrush : OnyxTheme.TransparentBrush;
        if (tab.Content is TextBlock text) text.Foreground = current ? OnyxTheme.AccentBrightBrush : OnyxTheme.TextDimBrush;
    }

    /// <summary>A square button with a border: Settings, the theme (owner, 2026-12-27). Never round.</summary>
    /// <param name="glyph">A Segoe Fluent Icons glyph.</param>
    /// <param name="name">What it does: the tooltip and the automation name.</param>
    public static Button IconButton(string glyph, string name)
    {
        var button = new Button
        {
            Content = new FontIcon { Glyph = glyph, FontSize = 16, Foreground = OnyxTheme.TextBrush },
            Width = ControlSize,
            Height = ControlSize,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(OnyxMetrics.RadiusSm),
            BorderThickness = new Thickness(1),
            Background = OnyxTheme.TransparentBrush,
            BorderBrush = OnyxTheme.BorderStrongBrush,
        };
        button.Resources["ButtonBackgroundPointerOver"] = OnyxTheme.HoverFillBrush;
        button.Resources["ButtonBackgroundPressed"] = OnyxTheme.HoverFillBrush;
        button.Resources["ButtonBorderBrushPointerOver"] = OnyxTheme.AccentBrush;
        button.Resources["ButtonBorderBrushPressed"] = OnyxTheme.AccentBrush;
        Label(button, name);
        return OnyxCursor.Hand(button);
    }

    /// <summary>
    /// Dark or light in one click, no menu (rulebook: ui, "Navigation" 4). The
    /// icon is the theme a click switches TO: a sun on dark, a moon on light.
    /// From "Use Windows setting" a click picks the opposite of what is shown.
    /// </summary>
    public static Button ThemeButton(Action<string> setTheme)
    {
        var button = IconButton("\uE706", "Switch to light theme");
        void Show()
        {
            ((FontIcon)button.Content).Glyph = OnyxTheme.IsLight ? "\uE708" : "\uE706";
            Label(button, OnyxTheme.IsLight ? "Switch to dark theme" : "Switch to light theme");
        }
        Show();
        button.Loaded += (_, _) => { OnyxTheme.Changed -= Show; OnyxTheme.Changed += Show; Show(); };
        button.Unloaded += (_, _) => OnyxTheme.Changed -= Show;
        button.Click += (_, _) => setTheme(OnyxTheme.IsLight ? "dark" : "light");
        return button;
    }

    private static void Label(Button button, string name)
    {
        AutomationProperties.SetName(button, name);
        ToolTipService.SetToolTip(button, name);
    }

    /// <summary>Lays the bar's groups out on one, two or three rows.</summary>
    private sealed class Row : Panel
    {
        public const double Gap = 10;
        private const double SideGap = 24, StatusGap = 16, RowGap = 8;

        private enum Fit { One, StatusBelow, ButtonsBelow }

        private readonly FrameworkElement _left, _divider, _tools;
        private readonly FrameworkElement? _status, _action;
        private Fit _fit;
        private double _gutter = OnyxMetrics.GutterPage;

        public Row(FrameworkElement left, FrameworkElement? status, FrameworkElement? action, FrameworkElement divider, FrameworkElement tools)
        {
            (_left, _status, _action, _divider, _tools) = (left, status, action, divider, tools);
            foreach (var part in new[] { left, status, action, divider, tools })
                if (part is not null) Children.Add(part);
        }

        private bool Divided => _action is not null || (_status is not null && _fit == Fit.One);

        private double ButtonsWidth => _tools.DesiredSize.Width
            + (_action is null ? 0 : _action.DesiredSize.Width + Gap)
            + (Divided ? _divider.DesiredSize.Width + Gap + 8 : 0);

        protected override Size MeasureOverride(Size available)
        {
            var endless = new Size(double.PositiveInfinity, double.PositiveInfinity);
            foreach (var child in Children) child.Measure(endless);
            // The page gutter gives way before a tab does: a sidebar and 200% zoom leave less than the tabs need.
            _gutter = _left.DesiredSize.Width > available.Width - 2 * OnyxMetrics.GutterPage ? OnyxMetrics.Space4 : OnyxMetrics.GutterPage;
            var width = Math.Max(0, available.Width - 2 * _gutter);
            var status = _status?.DesiredSize.Width ?? 0;
            _fit = Fit.One;
            var one = _left.DesiredSize.Width + SideGap + ButtonsWidth + (_status is null ? 0 : status + StatusGap);
            if (one > width)
            {
                _fit = Fit.StatusBelow;
                if (_status is null || _left.DesiredSize.Width + SideGap + ButtonsWidth > width) _fit = Fit.ButtonsBelow;
            }
            if (double.IsInfinity(width)) return new Size(one + 2 * _gutter, Tall(_left, _status, _action, _tools));
            _status?.Measure(new Size(width, double.PositiveInfinity));
            return new Size(available.Width, _fit switch
            {
                Fit.One => Tall(_left, _status, _action, _tools),
                Fit.StatusBelow => Tall(_left, _action, _tools) + RowGap + Tall(_status),
                _ => Tall(_left) + RowGap + Tall(_action, _tools) + (_status is null ? 0 : RowGap + Tall(_status)),
            });
        }

        protected override Size ArrangeOverride(Size final)
        {
            var top = _fit switch { Fit.One => final.Height, Fit.StatusBelow => Tall(_left, _action, _tools), _ => Tall(_left) };
            Put(_left, _gutter, 0, top);
            var y = _fit == Fit.ButtonsBelow ? top + RowGap : 0;
            var high = _fit == Fit.ButtonsBelow ? Tall(_action, _tools) : top;
            var x = final.Width - _gutter - _tools.DesiredSize.Width;
            Put(_tools, x, y, high);
            if (Divided)
            {
                x -= Gap + 4 + _divider.DesiredSize.Width;
                Put(_divider, x, y, high);
                x -= 4;
            }
            else _divider.Arrange(new Rect(0, 0, 0, 0));
            if (_action is not null)
            {
                x -= Gap + _action.DesiredSize.Width;
                Put(_action, x, y, high);
            }
            if (_status is not null)
            {
                if (_fit == Fit.One) Put(_status, x - StatusGap - _status.DesiredSize.Width, 0, top);
                else Put(_status, Math.Max(_gutter, final.Width - _gutter - _status.DesiredSize.Width), y + high + RowGap, Tall(_status));
            }
            return final;
        }

        private static double Tall(params FrameworkElement?[] parts) => parts.Max(p => p?.DesiredSize.Height ?? 0);

        private static void Put(FrameworkElement part, double x, double y, double height) =>
            part.Arrange(new Rect(x, y + (height - part.DesiredSize.Height) / 2, part.DesiredSize.Width, part.DesiredSize.Height));
    }
}

/// <summary>
/// The app's one action on demand: "Sync now" or "Refresh". Always the accent
/// and always the sync arrows, which turn while it works (owner, 2026-12-27).
/// </summary>
public sealed class OnyxSyncButton : Button
{
    private readonly TextBlock _text = OnyxText.Of("", TextStyle.Small, OnyxTheme.AccentBrightBrush, 570, selectable: false);
    private readonly RotateTransform _turn = new() { CenterX = 12, CenterY = 12 };
    private readonly Path _arrows;
    private readonly string _idle;
    private Storyboard? _spin;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _back;

    /// <param name="idle">"Sync now" or "Refresh".</param>
    /// <param name="name">What a press does, for the automation name.</param>
    /// <param name="press">Called on a press; never while <see cref="Busy"/>.</param>
    public OnyxSyncButton(string idle, string name, Action press)
    {
        _idle = idle;
        _text.Text = idle;
        _arrows = new Path
        {
            Width = 24,
            Height = 24,
            Data = Arrows(),
            Stroke = OnyxTheme.AccentBrightBrush,
            StrokeThickness = 2.25,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            RenderTransform = _turn,
        };
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9 };
        content.Children.Add(new Viewbox { Width = 15, Height = 15, VerticalAlignment = VerticalAlignment.Center, Child = _arrows });
        content.Children.Add(_text);

        Content = content;
        Height = OnyxTopBar.ControlSize;
        Padding = new Thickness(15, 0, 15, 0);
        CornerRadius = new CornerRadius(OnyxMetrics.RadiusSm);
        BorderThickness = new Thickness(1);
        Background = OnyxTheme.AccentDimBrush;
        BorderBrush = OnyxTheme.AccentGlowBrush;
        foreach (var state in new[] { "PointerOver", "Pressed" })
        {
            // The fill stays: lightening it would drop the words' contrast.
            Resources[$"ButtonBackground{state}"] = OnyxTheme.AccentDimBrush;
            Resources[$"ButtonBorderBrush{state}"] = OnyxTheme.AccentBrush;
        }
        // Off only while it works, and it says so: not WinUI's grey.
        Resources["ButtonBackgroundDisabled"] = OnyxTheme.AccentDimBrush;
        Resources["ButtonBorderBrushDisabled"] = OnyxTheme.AccentGlowBrush;
        AutomationProperties.SetName(this, name);
        OnyxCursor.Hand(this);
        Click += (_, _) => press();
    }

    /// <summary>It is working: the arrows turn, and a press does nothing. Call again to change the words.</summary>
    public void Busy(string words)
    {
        _back?.Stop();
        IsEnabled = false;
        Ink(OnyxTheme.AccentBrightBrush);
        _text.Text = words;
        if (_spin is not null || !OnyxMotion.Enabled) return;
        var turn = new DoubleAnimation { From = 0, To = 360, Duration = new Duration(TimeSpan.FromMilliseconds(900)), RepeatBehavior = RepeatBehavior.Forever };
        Storyboard.SetTarget(turn, _turn);
        Storyboard.SetTargetProperty(turn, "Angle");
        _spin = new Storyboard();
        _spin.Children.Add(turn);
        _spin.Begin();
    }

    /// <summary>It has finished: how it went for four seconds, red only for a failure, then its own words again.</summary>
    public void Done(string words, bool ok)
    {
        Idle();
        _text.Text = words;
        if (!ok) Ink(OnyxTheme.DangerBrush);
        if (_back is null)
        {
            _back = DispatcherQueue.CreateTimer();
            _back.Interval = TimeSpan.FromSeconds(4);
            _back.IsRepeating = false;
            _back.Tick += (_, _) => { if (IsEnabled) Idle(); };
        }
        _back.Start();
    }

    /// <summary>At rest, ready to be pressed.</summary>
    public void Idle()
    {
        _back?.Stop();
        _spin?.Stop();
        _spin = null;
        _turn.Angle = 0;
        IsEnabled = true;
        Ink(OnyxTheme.AccentBrightBrush);
        _text.Text = _idle;
    }

    private void Ink(Brush brush)
    {
        _text.Foreground = brush;
        _arrows.Stroke = brush;
    }

    /// <summary>Lucide's refresh arrows in their 24-unit square, the mark the web's Sync button has.</summary>
    private static PathGeometry Arrows()
    {
        static PathFigure Open(double x, double y) => new() { StartPoint = new Point(x, y), IsClosed = false, IsFilled = false };
        static LineSegment To(double x, double y) => new() { Point = new Point(x, y) };
        static ArcSegment Arc(double x, double y, SweepDirection sweep) => new() { Point = new Point(x, y), Size = new Size(9, 9), SweepDirection = sweep };

        var right = Open(23, 4);
        right.Segments.Add(To(23, 10));
        right.Segments.Add(To(17, 10));
        var left = Open(1, 20);
        left.Segments.Add(To(1, 14));
        left.Segments.Add(To(7, 14));
        var top = Open(3.51, 9);
        top.Segments.Add(Arc(18.36, 5.64, SweepDirection.Clockwise));
        top.Segments.Add(To(23, 10));
        var bottom = Open(1, 14);
        bottom.Segments.Add(To(5.64, 18.36));
        bottom.Segments.Add(Arc(20.49, 15, SweepDirection.Counterclockwise));
        return new PathGeometry { Figures = { right, left, top, bottom } };
    }
}
