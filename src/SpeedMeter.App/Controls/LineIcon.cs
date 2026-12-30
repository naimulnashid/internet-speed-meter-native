using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace SpeedMeter.App.Controls;

/// <summary>
/// Lucide's line icons, the one set Onyx uses (rulebook: ui, "Icons, logos and
/// pictures"), as Windows path data: the small mark beside a score card's
/// label, and on a button. Each constant has its name on lucide.dev.
/// </summary>
/// <remarks>
/// The same meaning takes the same icon in every app: <see cref="Infinity"/>
/// is all of the history, <see cref="ChartColumn"/> an average per day,
/// <see cref="Clock"/> today or a time, <see cref="Database"/> what is stored.
/// An app that ships these ships Lucide's licence (ISC, and MIT for the ones
/// from Feather): Lucide-LICENSE.txt beside this file, in its Assets.
/// </remarks>
public static class LineIcon
{
    /// <summary>One icon in its 24-unit square, scaled to <paramref name="size"/>.</summary>
    /// <param name="data">One of the constants below.</param>
    public static Viewbox Of(string data, Brush brush, double size = 16, double stroke = 2)
    {
        var box = new Canvas { Width = 24, Height = 24 };
        // Path data has no parser of its own in code; XAML's is the one there is.
        var path = (Path)XamlReader.Load($"<Path xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" Data=\"{data}\"/>");
        path.Stroke = brush;
        path.StrokeThickness = stroke;
        path.StrokeStartLineCap = path.StrokeEndLineCap = PenLineCap.Round;
        path.StrokeLineJoin = PenLineJoin.Round;
        box.Children.Add(path);
        var icon = new Viewbox { Width = size, Height = size, Child = box, VerticalAlignment = VerticalAlignment.Center };
        // Always beside words that say the same.
        AutomationProperties.SetAccessibilityView(icon, AccessibilityView.Raw);
        return icon;
    }

    public const string Activity =
        "M22 12 h-2.48 a2 2 0 0 0 -1.93 1.46 l-2.35 8.36 a0.25 0.25 0 0 1 -0.48 0 L9.24 2.18 a0.25 0.25 0 0 0 -0.48 0 l-2.35 8.36 A2 2 0 0 1 4.49 12 H2";

    public const string ArrowDownToLine =
        "M12 17 V3 M6 11 l6 6 l6 -6 M19 21 H5";

    public const string ArrowDownUp =
        "M3 16 l4 4 l4 -4 M7 20 V4 M21 8 l-4 -4 l-4 4 M17 4 v16";

    public const string ArrowUpFromLine =
        "M18 9 l-6 -6 l-6 6 M12 3 v14 M5 21 h14";

    public const string AudioWaveform =
        "M2 13 a2 2 0 0 0 2 -2 V7 a2 2 0 0 1 4 0 v13 a2 2 0 0 0 4 0 V4 a2 2 0 0 1 4 0 v13 a2 2 0 0 0 4 0 v-4 a2 2 0 0 1 2 -2";

    public const string CalendarClock =
        "M16 2 v3 M17 15.5 v1.7 l1 0.625 M21 8.936 V5 a2 2 0 0 0 -2 -2 H5 a2 2 0 0 0 -2 2 v14 a2 2 0 0 0 2 2 h3.935 M3 9 h9.873 M8 2 v3 M12 17 a5 5 0 1 0 10 0 a5 5 0 1 0 -10 0 Z";

    public const string CalendarDays =
        "M8 2 v3 M16 2 v3 M5 3 h14 a2 2 0 0 1 2 2 v14 a2 2 0 0 1 -2 2 h-14 a2 2 0 0 1 -2 -2 v-14 a2 2 0 0 1 2 -2 Z M3 9 h18 M8 13 h0.01 M12 13 h0.01 M16 13 h0.01 M8 17 h0.01 M12 17 h0.01 M16 17 h0.01";

    public const string CalendarRange =
        "M5 3 h14 a2 2 0 0 1 2 2 v14 a2 2 0 0 1 -2 2 h-14 a2 2 0 0 1 -2 -2 v-14 a2 2 0 0 1 2 -2 Z M16 2 v3 M3 9 h18 M8 2 v3 M17 13 h-6 M13 17 H7 M7 13 h0.01 M17 17 h0.01";

    public const string ChartColumn =
        "M3 3 v16 a2 2 0 0 0 2 2 h16 M18 17 V9 M13 17 V5 M8 17 v-3";

    public const string ChartLine =
        "M3 3 v16 a2 2 0 0 0 2 2 h16 M19 9 l-5 5 l-4 -4 l-3 3";

    public const string Clock =
        "M2 12 a10 10 0 1 0 20 0 a10 10 0 1 0 -20 0 Z M12 6 v6 l4 2";

    public const string CloudUpload =
        "M12 13 v8 M5 16.75 A7 7 0 1 1 15.71 9 h1.79 a4.5 4.5 0 0 1 1.5 8.742 M9 16 l3 -3 l3 3";

    public const string Cpu =
        "M12 20 v2 M12 2 v2 M17 20 v2 M17 2 v2 M2 12 h2 M2 17 h2 M2 7 h2 M20 12 h2 M20 17 h2 M20 7 h2 M7 20 v2 M7 2 v2 M6 4 h12 a2 2 0 0 1 2 2 v12 a2 2 0 0 1 -2 2 h-12 a2 2 0 0 1 -2 -2 v-12 a2 2 0 0 1 2 -2 Z M9 8 h6 a1 1 0 0 1 1 1 v6 a1 1 0 0 1 -1 1 h-6 a1 1 0 0 1 -1 -1 v-6 a1 1 0 0 1 1 -1 Z";

    public const string Database =
        "M3 5 a9 3 0 1 0 18 0 a9 3 0 1 0 -18 0 Z M3 5 v14 a9 3 0 0 0 18 0 V5 M3 12 a9 3 0 0 0 18 0";

    public const string DatabaseBackup =
        "M3 5 a9 3 0 1 0 18 0 a9 3 0 1 0 -18 0 Z M3 12 a9 3 0 0 0 5 2.69 M21 9.3 V5 M3 5 v14 a9 3 0 0 0 6.47 2.88 M12 12 v4 h4 M13 20 a5 5 0 0 0 9 -3 a4.5 4.5 0 0 0 -4.5 -4.5 c-1.33 0 -2.54 0.54 -3.41 1.41 L12 16";

    public const string Download =
        "M12 15 V3 M21 15 v4 a2 2 0 0 1 -2 2 H5 a2 2 0 0 1 -2 -2 v-4 M7 10 l5 5 l5 -5";

    public const string Flame =
        "M12 3 q1 4 4 6.5 t3 5.5 a1 1 0 0 1 -14 0 a5 5 0 0 1 1 -3 a1 1 0 0 0 5 0 c0 -2 -1.5 -3 -1.5 -5 q0 -2 2.5 -4";

    public const string Gauge =
        "M12 14 l4 -4 M3.34 19 a10 10 0 1 1 17.32 0";

    public const string HeartPulse =
        "M2 9.5 a5.5 5.5 0 0 1 9.591 -3.676 a0.56 0.56 0 0 0 0.818 0 A5.49 5.49 0 0 1 22 9.5 c0 2.29 -1.5 4 -3 5.5 l-5.492 5.313 a2 2 0 0 1 -3 0.019 L5 15 c-1.5 -1.5 -3 -3.2 -3 -5.5 M3.22 13 H9.5 l0.5 -1 l2 4.5 l2 -7 l1.5 3.5 h5.27";

    public const string History =
        "M3 12 a9 9 0 1 0 9 -9 a9.75 9.75 0 0 0 -6.74 2.74 L3 8 M3 3 v5 h5 M12 7 v5 l4 2";

    public const string Hourglass =
        "M5 22 h14 M5 2 h14 M17 22 v-4.172 a2 2 0 0 0 -0.586 -1.414 L12 12 l-4.414 4.414 A2 2 0 0 0 7 17.828 V22 M7 2 v4.172 a2 2 0 0 0 0.586 1.414 L12 12 l4.414 -4.414 A2 2 0 0 0 17 6.172 V2";

    public const string Infinity =
        "M6 16 c5 0 7 -8 12 -8 a4 4 0 0 1 0 8 c-5 0 -7 -8 -12 -8 a4 4 0 1 0 0 8";

    public const string Layers =
        "M12.83 2.18 a2 2 0 0 0 -1.66 0 L2.6 6.08 a1 1 0 0 0 0 1.83 l8.58 3.91 a2 2 0 0 0 1.66 0 l8.58 -3.9 a1 1 0 0 0 0 -1.83 Z M2 12 a1 1 0 0 0 0.58 0.91 l8.6 3.91 a2 2 0 0 0 1.65 0 l8.58 -3.9 A1 1 0 0 0 22 12 M2 17 a1 1 0 0 0 0.58 0.91 l8.6 3.91 a2 2 0 0 0 1.65 0 l8.58 -3.9 A1 1 0 0 0 22 17";

    public const string LockOpen =
        "M5 11 h14 a2 2 0 0 1 2 2 v7 a2 2 0 0 1 -2 2 h-14 a2 2 0 0 1 -2 -2 v-7 a2 2 0 0 1 2 -2 Z M7 11 V7 a5 5 0 0 1 9.9 -1";

    public const string MemoryStick =
        "M12 12 v-2 M12 18 v-2 M16 12 v-2 M16 18 v-2 M2 11 h1.5 M20 18 v-2 M20.5 11 H22 M4 18 v-2 M8 12 v-2 M8 18 v-2 M4 6 h16 a2 2 0 0 1 2 2 v6 a2 2 0 0 1 -2 2 h-16 a2 2 0 0 1 -2 -2 v-6 a2 2 0 0 1 2 -2 Z";

    public const string MessageSquare =
        "M22 17 a2 2 0 0 1 -2 2 H6.828 a2 2 0 0 0 -1.414 0.586 l-2.202 2.202 A0.71 0.71 0 0 1 2 21.286 V5 a2 2 0 0 1 2 -2 h16 a2 2 0 0 1 2 2 Z";

    public const string Mountain =
        "M8 3 l4 8 l5 -5 l5 15 H2 L8 3 Z";

    public const string MousePointerClick =
        "M14 4.1 L12 6 M5.1 8 l-2.9 -0.8 M6 12 l-1.9 2 M7.2 2.2 L8 5.1 M9.037 9.69 a0.498 0.498 0 0 1 0.653 -0.653 l11 4.5 a0.5 0.5 0 0 1 -0.074 0.949 l-4.349 1.041 a1 1 0 0 0 -0.74 0.739 l-1.04 4.35 a0.5 0.5 0 0 1 -0.95 0.074 Z";

    public const string PackageX =
        "M12 22 V12 M16.5 14.5 l5 5 M16.5 19.5 l5 -5 M21 10.5 V8 a2 2 0 0 0 -1 -1.73 l-7 -4 a2 2 0 0 0 -2 0 l-7 4 A2 2 0 0 0 3 8 v8 a2 2 0 0 0 1 1.729 l7 4 a2 2 0 0 0 2 0.001 l0.13 -0.074 M3.29 7 L12 12 l8.71 -5 M7.5 4.27 l8.997 5.148";

    public const string Pencil =
        "M21.174 6.812 a1 1 0 0 0 -3.986 -3.987 L3.842 16.174 a2 2 0 0 0 -0.5 0.83 l-1.321 4.352 a0.5 0.5 0 0 0 0.623 0.622 l4.353 -1.32 a2 2 0 0 0 0.83 -0.497 Z M15 5 l4 4";

    public const string Save =
        "M15.2 3 a2 2 0 0 1 1.4 0.6 l3.8 3.8 a2 2 0 0 1 0.6 1.4 V19 a2 2 0 0 1 -2 2 H5 a2 2 0 0 1 -2 -2 V5 a2 2 0 0 1 2 -2 Z M17 21 v-7 a1 1 0 0 0 -1 -1 H8 a1 1 0 0 0 -1 1 v7 M7 3 v4 a1 1 0 0 0 1 1 h7";

    public const string ScrollText =
        "M15 12 h-5 M15 8 h-5 M19 17 V5 a2 2 0 0 0 -2 -2 H4 M8 21 h12 a2 2 0 0 0 2 -2 v-1 a1 1 0 0 0 -1 -1 H11 a1 1 0 0 0 -1 1 v1 a2 2 0 1 1 -4 0 V5 a2 2 0 1 0 -4 0 v2 a1 1 0 0 0 1 1 h3";

    public const string SquareTerminal =
        "M7 11 l2 -2 l-2 -2 M11 13 h4 M5 3 h14 a2 2 0 0 1 2 2 v14 a2 2 0 0 1 -2 2 h-14 a2 2 0 0 1 -2 -2 v-14 a2 2 0 0 1 2 -2 Z";

    public const string Thermometer =
        "M14 4 v10.54 a4 4 0 1 1 -4 0 V4 a2 2 0 0 1 4 0";

    public const string Timer =
        "M10 2 L14 2 M12 14 L15 11 M4 14 a8 8 0 1 0 16 0 a8 8 0 1 0 -16 0 Z";

    public const string TrendingUp =
        "M16 7 h6 v6 M22 7 l-8.5 8.5 l-5 -5 L2 17";

    public const string TriangleAlert =
        "M21.73 18 l-8 -14 a2 2 0 0 0 -3.48 0 l-8 14 A2 2 0 0 0 4 21 h16 a2 2 0 0 0 1.73 -3 M12 9 v4 M12 17 h0.01";

    public const string Trophy =
        "M10 14.66 V17 a1 1 0 0 1 -1 1 a2 2 0 0 0 -2 2 v2 M14 14.66 V17 a1 1 0 0 0 1 1 a2 2 0 0 1 2 2 v2 M17.916 10 H19.5 A2.5 2.5 0 0 0 22 7.5 V5 a1 1 0 0 0 -1 -1 h-3 M4 22 h16 M6 9 a6 6 0 0 0 12 0 V3 a1 1 0 0 0 -1 -1 H7 a1 1 0 0 0 -1 1 Z M6.084 10 H4.5 A2.5 2.5 0 0 1 2 7.5 V5 a1 1 0 0 1 1 -1 h3";

    public const string Upload =
        "M12 3 v12 M17 8 l-5 -5 l-5 5 M21 15 v4 a2 2 0 0 1 -2 2 H5 a2 2 0 0 1 -2 -2 v-4";

    public const string ZapOff =
        "M10.768 5.111 L13.44 2.44 a1.5 1.5 0 0 1 2.474 1.561 l-1.633 4.625 M18.889 13.232 l0.672 -0.672 A1.5 1.5 0 0 0 18.5 10 h-2.844 M2 2 l20 20 M7.94 7.94 l-3.5 3.499 A1.5 1.5 0 0 0 5.5 14 h4.002 a0.5 0.5 0 0 1 0.471 0.666 L8.086 20 a1.5 1.5 0 0 0 2.475 1.56 l5.5 -5.5";
}
