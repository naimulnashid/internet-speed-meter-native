using System.Drawing;
using Microsoft.Win32;
using SpeedMeter.App.Theme;
using SpeedMeter.Core;

namespace SpeedMeter.App.Meter;

/// <summary>
/// Colours for the taskbar text, the tray icon and the flyout. They follow the
/// TASKBAR's theme, not the app's: Windows themes the taskbar separately
/// (SystemUsesLightTheme), and the numbers have to read on it.
/// </summary>
internal sealed class MeterPalette
{
    public bool Dark { get; private init; }
    public Color Download { get; private init; }
    public Color Upload { get; private init; }
    public Color CardBack { get; private init; }
    public Color CardBorder { get; private init; }
    public Color Text { get; private init; }
    public Color TextDim { get; private init; }
    public Color GraphGrid { get; private init; }
    public Color Link { get; private init; }
    public Color HoverBack { get; private init; }
    public Color Danger { get; private init; }
    public Color Popover { get; private init; }

    public static MeterPalette For(TextTheme mode)
    {
        // A light TASKBAR wants dark text.
        var dark = mode switch
        {
            TextTheme.Light => false,
            TextTheme.Dark => true,
            _ => !SystemUsesLightTaskbar(),
        };

        // Onyx's WinForms palette: download is the accent, upload series-2 (the
        // pair Onyx gives a two-series meter); the card is a popover with a strong edge.
        var p = OnyxPalette.For(dark, OnyxAccent.Green);
        return new MeterPalette
        {
            Dark = dark,
            Download = p.Accent,
            Upload = p.Series2,
            CardBack = p.Popover,
            CardBorder = p.BorderStrong,
            Text = p.Text,
            TextDim = p.TextDim,
            GraphGrid = p.ChartGrid,
            Link = p.AccentBright,
            HoverBack = p.SurfaceHover,
            Danger = p.Danger,
            Popover = p.Popover,
        };
    }

    /// <summary>
    /// Windows exposes taskbar theming separately from app theming; the tray
    /// follows SystemUsesLightTheme. A missing value means the classic dark taskbar.
    /// </summary>
    public static bool SystemUsesLightTaskbar()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("SystemUsesLightTheme") is int value && value != 0;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }
}
