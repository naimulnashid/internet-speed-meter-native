using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using SpeedMeter.App.Theme;

namespace SpeedMeter.App.Controls;

/// <summary>
/// The drop-down for one of a few choices: a chart's range (the web's
/// <c>RangeMenu</c>) or a list's sort. The list opens under the button and
/// nothing on the page moves (owner, 2026-12-26).
/// </summary>
/// <remarks>
/// Not a <see cref="ComboBox"/>: WinUI's opens its list over the button, and
/// takes the shown label out of the button to do it, so one as wide as its
/// label shrinks to its chevron and pushes what is beside it. This button is
/// always as wide as its widest choice.
/// </remarks>
public sealed class OnyxPicker : Button
{
    private readonly TextBlock[] _labels;
    private readonly Action<int> _changed;

    /// <summary>The chosen option's place in the list.</summary>
    public int Index { get; private set; }

    /// <param name="name">Automation name, the same after a redraw, so <see cref="OnyxRedrawable"/> can hand the keyboard back.</param>
    /// <param name="options">The choices, in order.</param>
    /// <param name="index">The one chosen now.</param>
    /// <param name="changed">Called with the new place when a different option is chosen.</param>
    public OnyxPicker(string name, IReadOnlyList<string> options, int index, Action<int> changed)
    {
        _changed = changed;
        Index = Math.Clamp(index, 0, options.Count - 1);

        // Every label in one cell, all but the chosen one unseen: the widest sets the width.
        var stack = new Grid();
        _labels = new TextBlock[options.Count];
        for (var i = 0; i < options.Count; i++)
        {
            _labels[i] = new TextBlock { Text = options[i], TextWrapping = TextWrapping.NoWrap, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetAccessibilityView(_labels[i], AccessibilityView.Raw);
            stack.Children.Add(_labels[i]);
        }
        var chevron = new FontIcon { Glyph = "\uE70D", FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetAccessibilityView(chevron, AccessibilityView.Raw);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        row.Children.Add(stack);
        row.Children.Add(chevron);

        Content = row;
        FontFamily = OnyxFonts.Sans;
        FontSize = OnyxText.Size(TextStyle.Small);
        FontWeight = OnyxFonts.Weight(550);
        Foreground = OnyxTheme.TextDimBrush;
        Background = OnyxTheme.SurfaceBrush;
        BorderBrush = OnyxTheme.BorderStrongBrush;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(OnyxMetrics.RadiusSm);
        Padding = new Thickness(12, 4, 12, 4);
        MinWidth = 0;
        MinHeight = 32;
        VerticalAlignment = VerticalAlignment.Center;
        foreach (var state in new[] { "PointerOver", "Pressed" })
        {
            Resources[$"ButtonBackground{state}"] = OnyxTheme.SurfaceBrush;
            Resources[$"ButtonBorderBrush{state}"] = OnyxTheme.AccentBrush;
            Resources[$"ButtonForeground{state}"] = OnyxTheme.TextBrush;
        }
        AutomationProperties.SetName(this, name);
        OnyxCursor.Hand(this);
        Show();
        Click += (_, _) => Open();
    }

    /// <summary>Chooses an option from code (a Clear button), as a press on it would.</summary>
    public void Choose(int index)
    {
        if (index == Index) return;
        Index = index;
        Show();
        _changed(index);
    }

    private void Show()
    {
        for (var i = 0; i < _labels.Length; i++) _labels[i].Opacity = i == Index ? 1 : 0;
        AutomationProperties.SetHelpText(this, _labels[Index].Text);
    }

    private void Open()
    {
        var menu = new MenuFlyout { Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
        // Onyx's popover, not WinUI's grey, on top of WinUI's own style.
        var frame = new Style(typeof(MenuFlyoutPresenter));
        if (Application.Current.Resources.TryGetValue("DefaultMenuFlyoutPresenterStyle", out var stock)) frame.BasedOn = stock as Style;
        frame.Setters.Add(new Setter(BackgroundProperty, OnyxTheme.PopoverBrush));
        frame.Setters.Add(new Setter(BorderBrushProperty, OnyxTheme.BorderStrongBrush));
        menu.MenuFlyoutPresenterStyle = frame;
        // Radio groups are matched by name across the whole window, so each menu needs its own.
        var group = Guid.NewGuid().ToString();
        var chosen = Index;
        for (var i = 0; i < _labels.Length; i++)
        {
            var at = i;
            var item = new RadioMenuFlyoutItem
            {
                Text = _labels[i].Text,
                GroupName = group,
                IsChecked = i == Index,
                FontFamily = OnyxFonts.Sans,
                FontSize = OnyxText.Size(TextStyle.Small),
                // Never narrower than the button it hangs from; the menu's own edges are the other 10.
                MinWidth = Math.Max(0, ActualWidth - 10),
            };
            // WinUI's own hover is too faint. A radio item reads the submenu's keys.
            item.Resources["MenuFlyoutSubItemBackgroundPointerOver"] = OnyxTheme.HoverFillBrush;
            item.Resources["MenuFlyoutSubItemBackgroundPressed"] = OnyxTheme.HoverFillBrush;
            item.Click += (_, _) => chosen = at;
            menu.Items.Add(item);
        }
        // Once the menu has gone and the keyboard is back on this button: the choice may redraw the card it is in.
        menu.Closed += (_, _) => Choose(chosen);
        menu.ShowAt(this);
    }
}
