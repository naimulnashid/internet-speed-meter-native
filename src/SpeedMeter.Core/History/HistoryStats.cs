using SpeedMeter.Core.Recording;

namespace SpeedMeter.Core.History;

/// <summary>A fastest second, and the minute it happened in. <see cref="AtUtc"/> is null when nothing was recorded.</summary>
public readonly record struct Peak(double BytesPerSecond, DateTime? AtUtc)
{
    public static readonly Peak None = new(0, null);
}

/// <summary>The fastest second the meter saw during a speed test, or, when <paramref name="AtMost"/>, a figure it cannot have been above.</summary>
public readonly record struct MeterPeak(double BytesPerSecond, bool AtMost);

/// <summary>
/// One local day of the history: its fastest second each way, what moved, and
/// how many seconds the meter was running for.
/// </summary>
public sealed record DayStats(DateTime Day, Peak Down, Peak Up, ulong DownBytes, ulong UpBytes, int Seconds);

/// <summary>Everything a month file says, summarised. Small enough to keep for every month.</summary>
public sealed record MonthSummary(DateTime Month, IReadOnlyList<DayStats> Days, int Records);

/// <summary>The best rolling average over a window of consecutive seconds.</summary>
public sealed record Sustained(int WindowSeconds, double BytesPerSecond, DateTime? StartUtc);

/// <summary>
/// The day-shaped views over the minute log, and the statistics that need the
/// raw seconds.
/// </summary>
/// <remarks>
/// <para>Everything buckets by LOCAL time, from the stored UTC stamp at read
/// time. Bucketing off UTC would shift every early-morning hour onto the
/// previous day at UTC+6.</para>
/// <para>Past months never change, so a month's summary is kept and the file
/// read again only when its size or time changes - in practice, the current
/// month. The tray process holds a few dozen numbers per month, not the
/// minutes themselves.</para>
/// </remarks>
public static class HistoryStats
{
    private static readonly Dictionary<string, (long Length, DateTime Written, MonthSummary Summary)> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Lock CacheLock = new();

    public static MonthSummary Summarise(string path, DateTime month)
    {
        FileInfo info;
        try
        {
            info = new FileInfo(path);
            if (!info.Exists) return new MonthSummary(month, [], 0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new MonthSummary(month, [], 0);
        }

        lock (CacheLock)
        {
            if (Cache.TryGetValue(path, out var hit) && hit.Length == info.Length && hit.Written == info.LastWriteTimeUtc) return hit.Summary;
        }

        // Not kept when it could not be read: a past month never changes, so an
        // empty answer would stand until the app is restarted.
        if (LogReader.ReadMonth(path) is not { } records) return new MonthSummary(month, [], 0);
        var summary = new MonthSummary(month, ByDay(records), records.Length);
        lock (CacheLock) Cache[path] = (info.Length, info.LastWriteTimeUtc, summary);
        return summary;
    }

    /// <summary>Minute records grouped into local days, oldest first.</summary>
    /// <remarks>
    /// A minute with a gap in it gives its traffic but not its peak: a stall can
    /// leave several seconds' bytes against one, and the minute does not say
    /// which second that was. It costs little, as a day's fastest second is
    /// hardly ever beside a gap.
    /// </remarks>
    public static List<DayStats> ByDay(IEnumerable<MinuteRecord> records)
    {
        var days = new SortedDictionary<DateTime, (Peak Down, Peak Up, ulong DownBytes, ulong UpBytes, int Seconds)>();
        foreach (var r in records)
        {
            var key = r.Local.Date;
            days.TryGetValue(key, out var d);
            if ((r.Flags & LogFormat.FlagGap) == 0)
            {
                if (r.MaxDownBps > d.Down.BytesPerSecond) d.Down = new Peak(r.MaxDownBps, r.Utc);
                if (r.MaxUpBps > d.Up.BytesPerSecond) d.Up = new Peak(r.MaxUpBps, r.Utc);
            }
            d.DownBytes += r.DownBytes;
            d.UpBytes += r.UpBytes;
            d.Seconds += r.Samples;
            days[key] = d;
        }
        return days.Select(p => new DayStats(p.Key, p.Value.Down, p.Value.Up, p.Value.DownBytes, p.Value.UpBytes, p.Value.Seconds)).ToList();
    }

    /// <summary>Every recorded day, oldest first, from the month summaries.</summary>
    public static List<DayStats> AllDays(string folder)
    {
        var days = new List<DayStats>();
        foreach (var (path, month) in LogReader.MonthFiles(folder)) days.AddRange(Summarise(path, month).Days);
        // A clock step can put one local date into two month files; merge, never double-list.
        return days.GroupBy(d => d.Day).Select(Merge).OrderBy(d => d.Day).ToList();
    }

    private static DayStats Merge(IGrouping<DateTime, DayStats> group)
    {
        if (group.Count() == 1) return group.First();
        var down = group.Select(d => d.Down).MaxBy(p => p.BytesPerSecond);
        var up = group.Select(d => d.Up).MaxBy(p => p.BytesPerSecond);
        return new DayStats(group.Key, down, up,
            (ulong)group.Sum(d => (decimal)d.DownBytes), (ulong)group.Sum(d => (decimal)d.UpBytes), group.Sum(d => d.Seconds));
    }

    /// <summary>The fastest second each way over the given days.</summary>
    public static (Peak Down, Peak Up) Peaks(IEnumerable<DayStats> days)
    {
        var down = Peak.None;
        var up = Peak.None;
        foreach (var d in days)
        {
            if (d.Down.BytesPerSecond > down.BytesPerSecond) down = d.Down;
            if (d.Up.BytesPerSecond > up.BytesPerSecond) up = d.Up;
        }
        return (down, up);
    }

    /// <summary>Best sustained download windows: 10 s, 1 min and 5 min.</summary>
    public static readonly int[] SustainedWindows = [10, 60, 300];

    /// <summary>
    /// Best rolling averages over consecutive seconds, in ONE streaming pass.
    /// </summary>
    /// <remarks>
    /// Needs the raw log, so it covers only the retained days. A window resets
    /// at every discontinuity - a break in the second-by-second sequence, or a
    /// flagged sleep gap - because averaging across one would divide real bytes
    /// by a span that was never metered. Returns null when there were no raw
    /// samples at all.
    /// <para>Only the newest file is still being written, so the pass is kept as
    /// it stood before that one and taken up from there: an open page asks again
    /// every minute, and a fortnight of finished days says the same each time. Any
    /// change to those files, or to the window, starts it over.</para>
    /// </remarks>
    public static List<Sustained>? SustainedDown(string rawFolder, DateTime fromDay, DateTime toDay)
    {
        if (string.IsNullOrEmpty(rawFolder)) return null;
        var from = fromDay.Date;
        var until = toDay.Date.AddDays(1);
        var files = LogReader.DayFiles(rawFolder).Where(f => LogReader.InWindow(f.Day, from, until)).Select(f => f.Path).ToList();
        if (files.Count == 0) return null;

        var finished = files[..^1];
        // Taken before the files are read, so a change during the read is noticed next time.
        var key = $"{from:O}|{until:O}|" + string.Join('|', finished.Select(Stamp));
        SustainedPass? pass;
        lock (CacheLock) pass = _finishedDays is { } kept && kept.Key == key ? kept.Pass.Copy() : null;
        if (pass is null)
        {
            pass = new SustainedPass();
            var complete = true;
            foreach (var path in finished) complete &= pass.Read(path, from, until);
            // A file that could not be read this time may well be readable the next.
            if (complete)
                lock (CacheLock) _finishedDays = (key, pass.Copy());
        }
        pass.Read(files[^1], from, until);
        return pass.Result();
    }

    private static (string Key, SustainedPass Pass)? _finishedDays;

    private static string Stamp(string path)
    {
        var info = new FileInfo(path);
        return info.Exists ? $"{path}:{info.Length}:{info.LastWriteTimeUtc.Ticks}" : path;
    }

    /// <summary>The rolling averages part of the way through the raw log, day file by day file.</summary>
    private sealed class SustainedPass
    {
        private Rolling[] _rolling = SustainedWindows.Select(w => new Rolling(w)).ToArray();
        private long _previous;
        private int _seen;

        public SustainedPass Copy() => new() { _rolling = _rolling.Select(r => r.Copy()).ToArray(), _previous = _previous, _seen = _seen };

        /// <summary>Takes in one day file. False when it could not be read.</summary>
        public bool Read(string path, DateTime from, DateTime until)
        {
            var visited = LogReader.VisitDay(path, from, until, (seconds, down, _, elapsedMs, _, flags) => Push(seconds, down, elapsedMs, flags));
            _seen += visited ?? 0;
            return visited is not null;
        }

        private void Push(long seconds, uint down, ushort elapsedMs, byte flags)
        {
            var broken = _previous != 0 && seconds - _previous > 1;
            _previous = seconds;
            if ((flags & LogFormat.FlagGap) != 0 || broken)
            {
                foreach (var r in _rolling) r.Reset();
                if ((flags & LogFormat.FlagGap) != 0) return;
            }
            // Rate, not the byte delta: a window is nominally but not exactly a second.
            var span = elapsedMs > 0 ? elapsedMs / 1000.0 : 1;
            foreach (var r in _rolling) r.Push(down / span, seconds);
        }

        public List<Sustained>? Result() => _seen == 0
            ? null
            : _rolling.Select(r => new Sustained(r.Window, r.Best, r.BestStart is { } s ? DateTime.UnixEpoch.AddSeconds(s) : null)).ToList();
    }

    /// <summary>A fixed-length rolling mean. Ring buffers, so every window advances in the one pass.</summary>
    private sealed class Rolling(int window)
    {
        private double[] _values = new double[window];
        private long[] _times = new long[window];
        private double _sum;
        private int _filled;
        private int _head;

        public int Window { get; } = window;
        public double Best { get; private set; }
        public long? BestStart { get; private set; }

        public Rolling Copy()
        {
            var copy = (Rolling)MemberwiseClone();
            copy._values = [.. _values];
            copy._times = [.. _times];
            return copy;
        }

        public void Reset()
        {
            _sum = 0;
            _filled = 0;
            _head = 0;
        }

        public void Push(double value, long time)
        {
            if (_filled == Window) _sum -= _values[_head];
            else _filled++;
            _values[_head] = value;
            _times[_head] = time;
            _sum += value;
            _head = (_head + 1) % Window;
            if (_filled != Window) return;
            var average = _sum / Window;
            if (average <= Best) return;
            Best = average;
            // The head now points at the oldest entry: where this window began.
            BestStart = _times[_head];
        }
    }

    // What a run does around its two legs: the latency probes before them, and the
    // last pings waited for after. Nothing much moves then, and it is part of the run.
    private const int AroundLegsSeconds = 5;

    /// <summary>
    /// What the meter saw of each run (its end, and how long its two legs took):
    /// the fastest second logged while it ran, from the one-second samples. Those
    /// are kept for a fortnight; for a run older than that it is the fastest
    /// second of the minutes the run touched, marked
    /// <see cref="MeterPeak.AtMost"/>, as other traffic in them may have been faster.
    /// </summary>
    public static List<MeterPeak?> MeterPeaks(string minuteFolder, string rawFolder, IReadOnlyList<(DateTime EndUtc, double Seconds)> runs)
    {
        var minutes = LogReader.MinutesAt(minuteFolder, runs.SelectMany(r =>
        {
            var (first, last) = MinutesOf(r.EndUtc, r.Seconds);
            return Enumerable.Range(0, (int)(last - first + 1)).Select(i => first + i);
        }));

        var windows = runs.Select(r =>
        {
            var end = (long)Math.Floor((r.EndUtc - DateTime.UnixEpoch).TotalSeconds);
            return (From: end - (long)Math.Ceiling(r.Seconds) - AroundLegsSeconds, To: end + 1);
        }).ToList();
        var seen = new (int Samples, double Peak)[runs.Count];
        foreach (var (path, day) in LogReader.DayFiles(rawFolder))
        {
            var (from, until) = (day, day.AddDays(1));
            var today = Enumerable.Range(0, runs.Count).Where(i => Local(windows[i].From) < until && Local(windows[i].To) >= from).ToList();
            if (today.Count == 0) continue;
            LogReader.VisitDay(path, from, until, (seconds, down, _, elapsedMs, _, flags) =>
            {
                if ((flags & LogFormat.FlagGap) != 0) return;
                foreach (var i in today)
                {
                    if (seconds < windows[i].From || seconds > windows[i].To) continue;
                    seen[i].Samples++;
                    seen[i].Peak = Math.Max(seen[i].Peak, down / (elapsedMs > 0 ? elapsedMs / 1000.0 : 1));
                }
            });
        }

        return runs.Select((r, i) =>
        {
            if (MeterPeakFor(minutes, r.EndUtc, r.Seconds) is not { } atMost) return (MeterPeak?)null;
            // A few samples of a run are not the run: the minutes answer for it then.
            return seen[i].Samples >= r.Seconds * 0.9 && seen[i].Peak > 0 ? new MeterPeak(seen[i].Peak, false) : new MeterPeak(atMost, true);
        }).ToList();

        static DateTime Local(long unixSeconds) => DateTime.UnixEpoch.AddSeconds(unixSeconds).ToLocalTime();
    }

    /// <summary>
    /// The fastest second the meter recorded at the adapter in the minutes of a speed test
    /// that ended at <paramref name="endUtc"/> and ran for <paramref name="seconds"/>.
    /// </summary>
    /// <remarks>
    /// Null unless EVERY minute the run touched has been written. The recorder
    /// flushes once a minute, so the minute a test just ran in does not exist
    /// yet, and a window that clipped the tail of the previous minute would
    /// report that minute's unrelated traffic as what the meter saw - it once
    /// read 656 Kbps against a measured 234 Mbps.
    /// </remarks>
    public static double? MeterPeakFor(IReadOnlyDictionary<long, MinuteRecord> minutes, DateTime endUtc, double seconds)
    {
        var (first, last) = MinutesOf(endUtc, seconds);
        double peak = 0;
        for (var m = first; m <= last; m++)
        {
            if (!minutes.TryGetValue(m, out var r)) return null;
            peak = Math.Max(peak, r.MaxDownBps);
        }
        return peak > 0 ? peak : null;
    }

    /// <summary>The UTC minutes a run spanned.</summary>
    public static (long First, long Last) MinutesOf(DateTime endUtc, double seconds)
    {
        var end = (long)Math.Floor((endUtc - DateTime.UnixEpoch).TotalSeconds);
        var start = end - (long)Math.Ceiling(Math.Max(1, seconds));
        return (start / 60, end / 60);
    }
}
