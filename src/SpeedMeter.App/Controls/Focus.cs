using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace SpeedMeter.App.Controls;

/// <summary>
/// Keeps the keyboard where it was while what it is on is built again
/// (rulebook: ui, "Keyboard"). A page, a card or a pager that replaces its
/// content takes the focused control away with it, and WinUI then drops the
/// focus on the window's first button.
/// </summary>
/// <remarks>
/// <para>The control is found again by its automation id, else its automation
/// name, else the words on it, so give an id to one whose name changes with
/// what it shows ("Page 3" becoming "Page 3, current"). Where several match,
/// the same one in order. When it is gone or can no longer be pressed (Next, on
/// the last page) its nearest neighbour that is still there takes the focus.</para>
/// <para>Nothing scrolls: a refresh must not pull the page back to a control
/// scrolled out of sight. Focus outside <c>host</c>, or in a menu, is left alone.</para>
/// </remarks>
public static class OnyxFocus
{
    /// <summary>Runs <paramref name="swap"/>, which replaces what is in <paramref name="host"/>, and gives the focus back.</summary>
    public static void Keep(FrameworkElement host, Action swap)
    {
        if (host.XamlRoot is not { } root || FocusManager.GetFocusedElement(root) is not DependencyObject focused || !Within(focused, host))
        {
            swap();
            return;
        }

        var before = Stops(host);
        // The focused thing itself, or the control it is a part of.
        var at = -1;
        for (var x = focused; at < 0 && x is not null && x != host; x = VisualTreeHelper.GetParent(x)) at = before.FindIndex(c => c == x);
        var keys = before.ConvertAll(Key);
        var old = at < 0 ? null : before[at];
        // Back the same way it came, so a click leaves no keyboard ring.
        var how = focused is Control { FocusState: not FocusState.Unfocused } had ? had.FocusState : FocusState.Programmatic;
        var (text, start, length) = old is TextBox box ? (box.Text, box.SelectionStart, box.SelectionLength) : ("", 0, 0);

        swap();
        if (old is null) return;
        host.UpdateLayout();
        if (Match(Stops(host), keys, at) is not { } found) return;

        static void Stay(UIElement sender, BringIntoViewRequestedEventArgs e) => e.Handled = true;
        host.BringIntoViewRequested += Stay;
        if (!found.Focus(how)) found.Loaded += Late;
        if (found is TextBox field && field.Text == text) field.Select(start, length);
        host.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => host.BringIntoViewRequested -= Stay);

        void Late(object sender, RoutedEventArgs e)
        {
            found.Loaded -= Late;
            found.Focus(how);
        }
    }

    /// <summary>The control that was <paramref name="at"/>, else the nearest to it that is still there.</summary>
    private static Control? Match(List<Control> now, List<string> keys, int at)
    {
        var nowKeys = now.ConvertAll(Key);
        Control? At(int i)
        {
            if (i < 0 || i >= keys.Count || keys[i].Length == 0) return null;
            var nth = keys.Take(i).Count(k => k == keys[i]);
            Control? hit = null;
            for (var n = 0; n < now.Count && nth >= 0; n++)
                if (nowKeys[n] == keys[i])
                {
                    hit = now[n];
                    nth--;
                }
            return hit;
        }
        for (var step = 0; step < keys.Count; step++)
            // A field is no stand-in for a button: it would take the next keys as text.
            foreach (var i in new[] { at - step, at + step })
                if (At(i) is { } hit && (step == 0 || hit is not TextBox)) return hit;
        return null;
    }

    private static string Key(Control c)
    {
        if (AutomationProperties.GetAutomationId(c) is { Length: > 0 } id) return id;
        if (AutomationProperties.GetName(c) is { Length: > 0 } name) return name;
        return c is TextBox { PlaceholderText: { Length: > 0 } hint } ? hint : Words(c) ?? "";
    }

    private static string? Words(DependencyObject d)
    {
        if (d is TextBlock { Text: { Length: > 0 } text }) return text;
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            if (Words(VisualTreeHelper.GetChild(d, i)) is { } hit) return hit;
        return null;
    }

    /// <summary>Everything the Tab key stops at, in order.</summary>
    private static List<Control> Stops(DependencyObject host)
    {
        var stops = new List<Control>();
        void Walk(DependencyObject d)
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            {
                var child = VisualTreeHelper.GetChild(d, i);
                if (child is UIElement { Visibility: Visibility.Collapsed }) continue;
                if (child is Control { IsTabStop: true, IsEnabled: true } c) stops.Add(c);
                Walk(child);
            }
        }
        Walk(host);
        return stops;
    }

    private static bool Within(DependencyObject d, DependencyObject host)
    {
        for (var x = VisualTreeHelper.GetParent(d); x is not null; x = VisualTreeHelper.GetParent(x))
            if (x == host) return true;
        return false;
    }
}
