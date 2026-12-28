using SpeedMeter.Core.History;
using SpeedMeter.Core.SpeedTest;

namespace SpeedMeter.Core.View;

/// <summary>The columns of the runs table, each of which it can be sorted by.</summary>
public enum RunColumn { When, Server, Size, Download, Upload, Latency, Loss, RanFor, MeterSaw, DataSpent }

/// <summary>
/// How the runs table is sorted. The order is taken over EVERY run before the
/// pager cuts a page from it: sorting one page would call the fastest of
/// twenty-five the fastest there is.
/// </summary>
public static class RunOrder
{
    /// <summary>A new column starts A to Z for a name, and largest (or newest) first for a figure.</summary>
    public static bool StartsAscending(RunColumn column) => column is RunColumn.Size or RunColumn.Server;

    /// <summary>
    /// The runs in the order asked for. One without the figure comes last
    /// either way up, and runs that tie are newest first.
    /// </summary>
    public static List<(SpeedTestResult Run, MeterPeak? Saw)> Sort(IEnumerable<(SpeedTestResult Run, MeterPeak? Saw)> runs, RunColumn column, bool ascending)
    {
        IComparable? Key((SpeedTestResult Run, MeterPeak? Saw) row) => column switch
        {
            RunColumn.Server => row.Run.ServerName,
            RunColumn.Size => row.Run.Profile,
            RunColumn.Download => row.Run.DownBps,
            RunColumn.Upload => row.Run.UpBps,
            RunColumn.Latency => row.Run.LatencyMs,
            RunColumn.Loss => row.Run.Loss?.Total.Fraction,
            RunColumn.RanFor => row.Run.DownSeconds,
            RunColumn.MeterSaw => row.Saw?.BytesPerSecond,
            RunColumn.DataSpent => row.Run.TotalBytes,
            _ => row.Run.At,
        };

        var keyed = runs.Select(row => (Row: row, Key: Key(row))).ToList();
        var present = keyed.Where(k => k.Key is not null);
        var ordered = ascending ? present.OrderBy(k => k.Key) : present.OrderByDescending(k => k.Key);
        return [.. ordered.ThenByDescending(k => k.Row.Run.At).Select(k => k.Row),
            .. keyed.Where(k => k.Key is null).Select(k => k.Row).OrderByDescending(r => r.Run.At)];
    }
}
