using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace SpeedMeter.App.Controls;

/// <summary>
/// Holds a table and lets its least needed columns step aside while the rest do
/// not fit, so a date is never cut and nothing scrolls sideways (rulebook:
/// components, "Table"). They come back when there is room.
/// </summary>
/// <remarks>
/// <para>It measures the columns rather than comparing the width with a number:
/// what fits depends on the figures, the zoom and which columns there are.</para>
/// <para>A panel round the table, not a SizeChanged on it: a grid wider than its
/// place reports the width it wants, never the width it was given.</para>
/// </remarks>
public sealed class OnyxTableFit : Panel
{
    /// <summary>The most the star column is given room for. A date fits whole; a longer name is trimmed before a column goes.</summary>
    private const double StarNeeds = 260;

    private readonly Grid _table;
    private readonly int _star;
    private readonly IReadOnlyList<int> _order;
    private readonly GridLength[] _widths;
    private readonly double[] _needs;
    private readonly HashSet<int> _hidden = [];

    /// <param name="table">A cell is a child in one column; a child that spans several (a row's wash, a band) is left alone.</param>
    /// <param name="star">The column that takes the spare width.</param>
    /// <param name="order">The columns that may go, the first to go first.</param>
    public OnyxTableFit(Grid table, int star, IReadOnlyList<int> order)
    {
        (_table, _star, _order) = (table, star, order);
        _widths = [.. table.ColumnDefinitions.Select(c => c.Width)];
        _needs = new double[_widths.Length];
        Children.Add(table);
    }

    /// <summary>
    /// Measures every column afresh: call it when all of them changed width at
    /// once (their gaps did), since a hidden one's old width no longer holds.
    /// </summary>
    public void Refit()
    {
        foreach (var i in _hidden) _table.ColumnDefinitions[i].Width = _widths[i];
        foreach (var (cell, i) in Cells())
            if (_hidden.Contains(i)) cell.Visibility = Visibility.Visible;
        _hidden.Clear();
        InvalidateMeasure();
    }

    private IEnumerable<(FrameworkElement Cell, int Column)> Cells() => _table.Children.OfType<FrameworkElement>()
        .Where(c => Grid.GetColumnSpan(c) == 1).Select(c => (c, Grid.GetColumn(c)));

    private void Fit(double width)
    {
        // A hidden column keeps the width it was last seen to need.
        for (var i = 0; i < _needs.Length; i++)
            if (!_hidden.Contains(i)) _needs[i] = _widths[i].IsAbsolute ? _widths[i].Value : 0;
        foreach (var (cell, i) in Cells())
        {
            if (_widths[i].IsAbsolute || cell.Visibility == Visibility.Collapsed) continue;
            cell.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            _needs[i] = Math.Max(_needs[i], i == _star ? Math.Min(StarNeeds, cell.DesiredSize.Width) : cell.DesiredSize.Width);
        }

        var over = _needs.Sum() - width;
        var hide = new HashSet<int>();
        foreach (var i in _order)
        {
            // Half a pixel of rounding is not a column too many.
            if (over <= 0.5) break;
            hide.Add(i);
            over -= _needs[i];
        }

        foreach (var i in _order)
            if (hide.Contains(i) != _hidden.Contains(i)) _table.ColumnDefinitions[i].Width = hide.Contains(i) ? new GridLength(0) : _widths[i];
        // Every cell, each time: a list adds rows while a column is away.
        foreach (var (cell, i) in Cells())
        {
            if (!hide.Contains(i) && !_hidden.Contains(i)) continue;
            var shown = hide.Contains(i) ? Visibility.Collapsed : Visibility.Visible;
            if (cell.Visibility != shown) cell.Visibility = shown;
        }
        _hidden.Clear();
        _hidden.UnionWith(hide);
    }

    protected override Size MeasureOverride(Size available)
    {
        if (_order.Count > 0 && double.IsFinite(available.Width)) Fit(available.Width);
        _table.Measure(available);
        return _table.DesiredSize;
    }

    protected override Size ArrangeOverride(Size final)
    {
        _table.Arrange(new Rect(0, 0, final.Width, final.Height));
        return final;
    }
}
