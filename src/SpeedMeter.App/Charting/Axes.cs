using Microsoft.UI.Xaml.Controls;
using SpeedMeter.App.Theme;
using SpeedMeter.Core;
using SpeedMeter.Core.View;

namespace SpeedMeter.App.Charting;

/// <summary>The rate axis the speed charts share, on Onyx's chart kit.</summary>
public static class Axes
{
    /// <summary>
    /// Horizontal grid lines and their labels for a RATE axis. The nice ticks
    /// are taken in the unit shown - bits or bytes - so a bits axis reads
    /// 0 / 50 / 100 / 150 Mbps rather than the bit value of round bytes.
    /// Returns the rate (bytes/s) mapped to the top of the plot.
    /// </summary>
    public static double RateGrid(Canvas canvas, double maxBytesPerSecond, UnitMode units, double plotLeft, double plotRight, double plotTop, double plotBottom, int tickCount = 5)
    {
        var top = RateTop(maxBytesPerSecond, units, tickCount);
        var factor = units == UnitMode.Bits ? 8.0 : 1.0;
        foreach (var tick in ChartScale.NiceTicks(maxBytesPerSecond * factor, tickCount).Select(t => t / factor))
        {
            var y = plotBottom - (top > 0 ? tick / top : 0) * (plotBottom - plotTop);
            canvas.Children.Add(ChartKit.HLine(plotLeft, plotRight, y, OnyxTheme.ChartGridBrush));
            ChartKit.Label(canvas, Format.RateTick(tick, units), plotLeft - 10, y, 1);
        }
        return top;
    }

    /// <summary>The rate at the top of a rate axis, without drawing it: for hover arithmetic.</summary>
    public static double RateTop(double maxBytesPerSecond, UnitMode units, int tickCount = 5)
    {
        var factor = units == UnitMode.Bits ? 8.0 : 1.0;
        return ChartScale.NiceTicks(maxBytesPerSecond * factor, tickCount)[^1] / factor;
    }
}
