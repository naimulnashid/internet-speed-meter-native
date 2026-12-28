using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using SpeedMeter.App.Theme;

namespace SpeedMeter.App.Controls;

/// <summary>
/// A column: its header, an optional info tip, a width, which side it aligns
/// to (text left, figures right, by default the first column only is left),
/// and for a sortable column the click and whether it is the sorted one.
/// <paramref name="Focus"/> gives its header the keyboard once drawn: a sort
/// redraws the table, and would otherwise drop the focus that pressed it.
/// </summary>
public sealed record Column(string Header, (string Label, string Text)? Tip = null, double? Width = null, bool? Left = null,
    Action? OnSort = null, string? SortMark = null, bool Focus = false)
{
    public bool IsLeft(int index) => Left ?? index == 0;
}

/// <summary>
/// A data table in the dashboard's style: small uppercase headers, figures
/// right-aligned in tabular digits, rows ruled faintly and lit on hover, and a
/// footer row ruled a shade brighter. Only when its columns cannot fit the panel
/// does it scroll sideways, rather than squeeze.
/// </summary>
public sealed class DataTable
{
    /// <summary>
    /// Beside a cell: with room, and in a table too narrow for that. The gaps
    /// give way before a column has to, or the table scrolls sideways.
    /// </summary>
    private const double Gutter = 10, TightGutter = 3, Roomy = 1160;

    private double _gutter = Gutter;

    /// <summary>Vertical padding of a body cell.</summary>
    public double RowPadding { get; init; } = 13;
    private readonly Grid _grid = new();
    private readonly List<Column> _columns;
    private int _row;

    public DataTable(IReadOnlyList<Column> columns)
    {
        _columns = columns.ToList();
        for (var i = 0; i < _columns.Count; i++)
        {
            _grid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = _columns[i].Width is { } w ? new GridLength(w) : i == 0 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto,
            });
        }
        AddHeader();
    }

    private void AddHeader()
    {
        _grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (var i = 0; i < _columns.Count; i++)
        {
            var column = _columns[i];
            var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = column.IsLeft(i) ? HorizontalAlignment.Left : HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var caps = Ui.Caps(column.Header, column.SortMark is not null ? OnyxTheme.AccentBrightBrush : null);
            caps.IsTextSelectionEnabled = false;
            head.Children.Add(caps);
            if (column.SortMark is { } mark) head.Children.Add(Ui.Text(mark, TextStyle.Label, 600, OnyxTheme.AccentBrightBrush, selectable: false));
            var headContent = head;
            if (column.OnSort is { } sort)
            {
                // A button, so the sort is reachable by keyboard as well as mouse.
                var button = new Button
                {
                    Content = head,
                    Padding = new Thickness(0),
                    MinWidth = 0,
                    MinHeight = 0,
                    Background = OnyxTheme.TransparentBrush,
                    BorderThickness = new Thickness(0),
                    HorizontalAlignment = head.HorizontalAlignment,
                };
                button.Resources["ButtonBackgroundPointerOver"] = OnyxTheme.TransparentBrush;
                button.Resources["ButtonBackgroundPressed"] = OnyxTheme.TransparentBrush;
                button.PointerEntered += (_, _) => caps.Foreground = OnyxTheme.TextBrush;
                button.PointerExited += (_, _) => caps.Foreground = column.SortMark is not null ? OnyxTheme.AccentBrightBrush : OnyxTheme.TextFaintBrush;
                OnyxCursor.Hand(button);
                button.Click += (_, _) => sort();
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, $"Sort by {column.Header}");
                if (column.Focus) button.Loaded += (_, _) => button.Focus(FocusState.Programmatic);
                headContent = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = head.HorizontalAlignment, VerticalAlignment = VerticalAlignment.Center };
                headContent.Children.Add(button);
            }
            // Beside the sort button, not in it: pressing the tip is not a sort.
            if (column.Tip is { } tip) headContent.Children.Add(Ui.InfoTip(tip.Label, tip.Text));
            var cell = new Border
            {
                Padding = new Thickness(_gutter, 11, _gutter, 11),
                BorderBrush = OnyxTheme.BorderBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Child = headContent,
            };
            Grid.SetColumn(cell, i);
            Grid.SetRow(cell, 0);
            _grid.Children.Add(cell);
        }
        _row = 1;
    }

    /// <summary>A plain text cell.</summary>
    public static TextBlock Cell(string text, Brush? brush = null, int weight = 400, bool numeric = true) =>
        Ui.Text(text, TextStyle.Body, weight, brush ?? OnyxTheme.TextBrush, numeric: numeric);

    public void AddRow(IReadOnlyList<UIElement?> cells, bool separatorAbove = false)
    {
        _grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var row = _row++;

        // The hover wash spans the row, behind its cells.
        var wash = new Border
        {
            Background = OnyxTheme.TransparentBrush,
            BorderBrush = OnyxTheme.BorderBrush,
            BorderThickness = new Thickness(0, separatorAbove ? 1 : 0, 0, 1),
        };
        if (separatorAbove) wash.BorderBrush = OnyxTheme.BorderStrongBrush;
        Grid.SetRow(wash, row);
        Grid.SetColumnSpan(wash, _columns.Count);
        _grid.Children.Add(wash);
        void Lit(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e) => wash.Background = OnyxTheme.HoverFillBrush;
        void Unlit(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e) => wash.Background = OnyxTheme.TransparentBrush;
        wash.PointerEntered += Lit;
        wash.PointerExited += Unlit;

        for (var i = 0; i < cells.Count && i < _columns.Count; i++)
        {
            if (cells[i] is not FrameworkElement content) continue;
            // A cell tagged "stretch" (a share bar) fills its column instead.
            if (content.Tag as string != "stretch")
                content.HorizontalAlignment = _columns[i].IsLeft(i) ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            content.VerticalAlignment = VerticalAlignment.Center;
            content.Margin = new Thickness(_gutter, RowPadding, _gutter, RowPadding);
            // Cells stay hit-testable (a swatch carries a tooltip), so they
            // light the row too.
            content.PointerEntered += Lit;
            content.PointerExited += Unlit;
            Grid.SetColumn(content, i);
            Grid.SetRow(content, row);
            _grid.Children.Add(content);
        }
    }

    public int RowCount => _row - 1;

    /// <summary>The table in its sideways scroller.</summary>
    public ScrollViewer Build()
    {
        var scroller = new ScrollViewer
        {
            Content = _grid,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollMode = ScrollMode.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollMode = ScrollMode.Disabled,
        };
        scroller.SizeChanged += (_, e) => Space(e.NewSize.Width >= Roomy ? Gutter : TightGutter);
        return scroller;
    }

    private void Space(double gutter)
    {
        if (gutter == _gutter) return;
        _gutter = gutter;
        foreach (var cell in _grid.Children.OfType<FrameworkElement>())
        {
            // The wash behind a row spans it, and has no gutter.
            if (Grid.GetColumnSpan(cell) > 1) continue;
            if (Grid.GetRow(cell) == 0 && cell is Border head) head.Padding = new Thickness(gutter, 11, gutter, 11);
            else cell.Margin = new Thickness(gutter, RowPadding, gutter, RowPadding);
        }
    }
}
