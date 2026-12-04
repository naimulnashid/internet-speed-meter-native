using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace SpeedMeter.App.Theme;

/// <summary>
/// Download and upload: the accent and <c>series-2</c>, the pair Onyx gives a
/// two-series meter, and the same two the meter draws on the taskbar and in
/// the tray, so the window speaks the taskbar's colour language.
/// </summary>
/// <remarks>
/// Upload is a series colour, not a tint of download: the two are read
/// against each other on every card and in every chart, and a tint would make
/// the second one the quieter. Onyx's theme has no series brush, so the one
/// shared upload brush is kept here and retinted with the theme.
/// </remarks>
public static class Directions
{
    public static readonly SolidColorBrush UpBrush = new();

    static Directions()
    {
        Paint();
        OnyxTheme.Changed += Paint;
    }

    public static SolidColorBrush DownBrush => OnyxTheme.AccentBrush;

    public static Color Down => OnyxTheme.AccentColor;

    public static Color Up => OnyxTheme.Series(1);

    private static void Paint() => UpBrush.Color = Up;
}
