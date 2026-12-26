using System.Globalization;

namespace SpeedMeter.Core.View;

/// <summary>One day of a daily series. <c>Value</c> is null for a day nothing was recorded.</summary>
public sealed record DayPoint(string Date, double? Value);

/// <summary>One named thing and what it did on the days it did anything.</summary>
public sealed record StackThing(string Id, string Name, IReadOnlyList<(string Date, double Value)> Points, string? Color = null);

/// <summary>A band of a stacked timeline. <c>Key</c> is s0, s1, ... or "others".</summary>
public sealed record StackSeries(string Key, string Id, string Name, string? Color, double Total, bool Remainder, int Count);

/// <summary>One day of a stacked timeline. An unrecorded day holds zeros so the bands stay continuous.</summary>
public sealed record StackDay(string Date, bool Recorded, double Total, IReadOnlyDictionary<string, double> Values);

/// <summary>One weekday's column: <c>Weekday</c> is 0 = Sunday ... 6 = Saturday; <c>Days</c> the recorded days it rests on.</summary>
public sealed record WeekdayColumn(int Weekday, string Label, string Name, int Days, double Total, double? Average);

/// <summary>One day's value in each of its 24 local hours; <c>Hours</c> is null for a day nothing was recorded.</summary>
public sealed record HourDay(string Date, IReadOnlyList<double>? Hours);

/// <summary>A block of the day: <c>From</c> is its first hour; <c>Label</c> "08" (its first hour, as the hour chart's axis), <c>Title</c> "08:00 to 12:00".</summary>
public sealed record TimeBlock(int From, string Label, string Title, double Total, double? Average);

/// <summary>Six blocks of the average recorded day. Draw the chart only when <c>Enough</c>.</summary>
public sealed record TimeOfDaySummary(IReadOnlyList<TimeBlock> Blocks, int RecordedDays, bool Enough, TimeBlock? Busiest, TimeBlock? Quietest);

/// <summary>One month's column: <c>Month</c> "2026-11", <c>Label</c> "Nov", <c>Title</c> "November 2026"; <c>Days</c> the recorded days.</summary>
public sealed record MonthColumn(string Month, string Label, string Title, int Days, double Total, double? Average);

/// <summary>The last twelve months. Draw the chart only when <c>Enough</c>.</summary>
public sealed record MonthSummary(IReadOnlyList<MonthColumn> Columns, bool Enough, MonthColumn? Busiest, MonthColumn? Quietest);

/// <summary>Seven columns, the first day of the week first. Draw the chart only when <c>Enough</c>.</summary>
public sealed record WeekdaySummary(IReadOnlyList<WeekdayColumn> Columns, int RecordedDays, bool Enough, WeekdayColumn? Busiest, WeekdayColumn? Quietest);

/// <summary>
/// Arithmetic for the charts (rulebook: components, "Charts"). The same rules
/// as reference/web/chartRules.ts, held to the same cases, so a day is marked,
/// ranked and folded identically on every platform.
/// </summary>
public static class Charts
{
    /// <summary>Eight named bands, then "Others".</summary>
    public const int StackTop = 8;
    public const string OthersId = "__others__";

    /// <summary>The height of one bar's row in a ranking chart.</summary>
    public const double BarRow = 44;

    private static DateOnly ParseDay(string iso) => DateOnly.ParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>
    /// Every calendar day from the first point to the last, a missing day as
    /// null, not zero: a quiet day and a day nothing was recorded are different
    /// answers, and the tooltip must be able to say which.
    /// </summary>
    public static List<DayPoint> FillDays(IEnumerable<(string Date, double Value)> points)
    {
        var byDate = new Dictionary<string, double>();
        foreach (var (date, value) in points) byDate[date] = value;
        if (byDate.Count == 0) return [];
        var sorted = byDate.Keys.Order(StringComparer.Ordinal).ToList();
        var filled = new List<DayPoint>();
        for (var d = ParseDay(sorted[0]); d <= ParseDay(sorted[^1]); d = d.AddDays(1))
        {
            var date = Iso(d);
            filled.Add(new DayPoint(date, byDate.TryGetValue(date, out var v) ? v : null));
        }
        return filled;
    }

    /// <summary>The highest point, for the card's callout. Null when nothing is above zero.</summary>
    public static DayPoint? PeakOf(IEnumerable<DayPoint> points)
    {
        DayPoint? best = null;
        foreach (var p in points)
            if (p.Value is > 0 && (best is null || p.Value > best.Value)) best = p;
        return best;
    }

    /// <summary>The mean of the RECORDED points: an unrecorded day is no evidence of a quiet one.</summary>
    public static double? MeanOfRecorded(IEnumerable<DayPoint> points)
    {
        var recorded = points.Where(p => p.Value is not null).Select(p => p.Value!.Value).ToList();
        return recorded.Count == 0 ? null : recorded.Average();
    }

    /// <summary>
    /// The value above which a point is "above trend": <paramref name="factor"/>
    /// times the mean of the recorded points. Null with fewer than three
    /// recorded points or a mean of zero. The factor is the product's, measured
    /// so that about one day in twenty-five is marked.
    /// </summary>
    public static double? AboveTrendThreshold(IEnumerable<DayPoint> points, double factor)
    {
        var recorded = points.Where(p => p.Value is not null).ToList();
        if (recorded.Count < 3) return null;
        var mean = MeanOfRecorded(recorded)!.Value;
        return mean > 0 ? mean * factor : null;
    }

    public static bool IsAboveTrend(double? value, double? threshold) =>
        value is not null && threshold is not null && value > threshold;

    /// <summary>A ranking chart grows with its bars, and is never too short for its axis.</summary>
    public static double RankChartHeight(int bars, double row = BarRow, double min = 220) => Math.Max(min, bars * row + 40);

    /// <summary>Largest first. Equal values keep their incoming order.</summary>
    public static List<T> Rank<T>(IEnumerable<T> items, Func<T, double> value) =>
        [.. items.Select((item, index) => (item, index)).OrderByDescending(e => value(e.item)).ThenBy(e => e.index).Select(e => e.item)];

    /// <summary>A share of a total as a percentage, 0 when there is no total.</summary>
    public static double ShareOf(double value, double total) => total > 0 ? value / total * 100 : 0;

    /// <summary>"12%", "3.4%", "&lt;0.1%": one decimal only under 10%, where it carries information.</summary>
    public static string FormatShare(double percent)
    {
        if (percent <= 0) return "0%";
        if (percent < 0.1) return "<0.1%";
        // Half away from zero, as JavaScript's Math.round does for these values.
        return percent < 10
            ? (Math.Round(percent * 10, MidpointRounding.AwayFromZero) / 10).ToString("0.#", CultureInfo.InvariantCulture) + "%"
            : Math.Round(percent, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture) + "%";
    }

    /// <summary>
    /// The bands of a stacked timeline. Largest total first, which is the
    /// bottom of the stack; the top <paramref name="top"/> things keep their
    /// names and the rest fold into "Others" (at exactly top + 1, all are
    /// shown, as on the donut); a thing with nothing in the range is not a
    /// band; and every calendar day from the first to the last is present.
    /// </summary>
    public static (List<StackSeries> Series, List<StackDay> Days) StackDays(
        IEnumerable<StackThing> things, int top = StackTop, string othersName = "Others")
    {
        var ranked = Rank(
            things.Select(t => (Thing: t, Value: t.Points.Sum(p => p.Value))).Where(t => t.Value > 0),
            t => t.Value);
        if (ranked.Count == 0) return ([], []);

        var collapse = ranked.Count > top + 1;
        var shown = collapse ? ranked.Take(top).ToList() : ranked;
        var rest = collapse ? ranked.Skip(top).ToList() : [];

        var series = shown.Select((r, i) => new StackSeries($"s{i}", r.Thing.Id, r.Thing.Name, r.Thing.Color, r.Value, false, 1)).ToList();
        if (rest.Count > 0)
            series.Add(new StackSeries("others", OthersId, othersName, null, rest.Sum(r => r.Value), true, rest.Count));

        var byDate = new SortedDictionary<string, Dictionary<string, double>>(StringComparer.Ordinal);
        void Add(string key, IReadOnlyList<(string Date, double Value)> points)
        {
            foreach (var (date, value) in points)
            {
                if (!byDate.TryGetValue(date, out var row)) byDate[date] = row = [];
                row[key] = row.GetValueOrDefault(key) + value;
            }
        }
        for (var i = 0; i < shown.Count; i++) Add($"s{i}", shown[i].Thing.Points);
        foreach (var r in rest) Add("others", r.Thing.Points);

        var days = new List<StackDay>();
        for (var d = ParseDay(byDate.Keys.First()); d <= ParseDay(byDate.Keys.Last()); d = d.AddDays(1))
        {
            var date = Iso(d);
            var recorded = byDate.TryGetValue(date, out var row);
            var values = series.ToDictionary(s => s.Key, s => row?.GetValueOrDefault(s.Key) ?? 0);
            days.Add(new StackDay(date, recorded, values.Values.Sum(), values));
        }
        return (series, days);
    }

    /// <summary>
    /// How many recorded days each weekday needs before the chart is drawn:
    /// one, so the last seven days can be compared (owner, 2026-12-06; it was
    /// two, which left a 7-day range blank).
    /// </summary>
    public const int WeekdayMinDays = 1;

    /// <summary>
    /// The weekday chart's height and widest bar: it takes a full row, and seven
    /// uncapped bars come out wide and squat (owner, 2026-12-05).
    /// </summary>
    public const double WeekdayHeight = 320, WeekdayBarMax = 56;

    private static readonly string[] WeekdayNames = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];

    /// <summary>
    /// The average day for each weekday, the first day of the week first
    /// (<paramref name="weekStart"/>: 0 = Sunday ... 6 = Saturday, the house
    /// default). An average, not a total: a range holds five of some weekdays
    /// and four of others. The divisor is the RECORDED days of that weekday: a
    /// recorded quiet day counts, an unrecorded one (null) does not.
    /// </summary>
    public static WeekdaySummary WeekdayAverages(IEnumerable<DayPoint> points, int weekStart = 6)
    {
        var totals = new double[7];
        var counts = new int[7];
        var recorded = 0;
        foreach (var p in points)
        {
            if (p.Value is not { } value) continue;
            var day = (int)ParseDay(p.Date).DayOfWeek;
            totals[day] += value;
            counts[day]++;
            recorded++;
        }
        var columns = Enumerable.Range(0, 7).Select(i =>
        {
            var weekday = (weekStart + i) % 7;
            var name = WeekdayNames[weekday];
            var days = counts[weekday];
            return new WeekdayColumn(weekday, name[..3], name, days, totals[weekday], days > 0 ? totals[weekday] / days : null);
        }).ToList();
        WeekdayColumn? busiest = null, quietest = null;
        foreach (var c in columns)
        {
            if (c.Average is not { } avg) continue;
            if (avg > 0 && (busiest is null || avg > busiest.Average)) busiest = c;
            if (quietest is null || avg < quietest.Average) quietest = c;
        }
        return new WeekdaySummary(columns, recorded, columns.All(c => c.Days >= WeekdayMinDays), busiest, quietest);
    }

    /// <summary>Hours per block of the time-of-day chart: six blocks, to fit half a row beside the weekday chart.</summary>
    public const int TimeBlockHours = 4;

    /// <summary>How many recorded days the time-of-day chart needs: with fewer, one odd day decides it.</summary>
    public const int TimeOfDayMinDays = 7;

    /// <summary>
    /// The average day split into blocks of <see cref="TimeBlockHours"/>. Every
    /// block is divided by the RECORDED days (Hours not null), a quiet day
    /// counting, so the six averages add up to the average day.
    /// </summary>
    public static TimeOfDaySummary TimeOfDayAverages(IEnumerable<HourDay> days)
    {
        var count = 24 / TimeBlockHours;
        var totals = new double[count];
        var recorded = 0;
        foreach (var d in days)
        {
            if (d.Hours is not { } hours) continue;
            recorded++;
            for (var h = 0; h < Math.Min(24, hours.Count); h++) totals[h / TimeBlockHours] += hours[h];
        }
        static string Hh(int h) => (h % 24).ToString("00", CultureInfo.InvariantCulture);
        var blocks = Enumerable.Range(0, count).Select(i =>
        {
            var from = i * TimeBlockHours;
            var to = from + TimeBlockHours;
            return new TimeBlock(from, Hh(from), $"{Hh(from)}:00 to {Hh(to)}:00",
                totals[i], recorded > 0 ? totals[i] / recorded : null);
        }).ToList();
        TimeBlock? busiest = null, quietest = null;
        foreach (var b in blocks)
        {
            if (b.Average is not { } avg) continue;
            if (avg > 0 && (busiest is null || avg > busiest.Average)) busiest = b;
            if (quietest is null || avg < quietest.Average) quietest = b;
        }
        return new TimeOfDaySummary(blocks, recorded, recorded >= TimeOfDayMinDays, busiest, quietest);
    }

    /// <summary>How many months the month chart shows: a year, so a season repeats once.</summary>
    public const int MonthsShown = 12;

    /// <summary>How many months need a recorded day before the month chart is drawn.</summary>
    public const int MonthMin = 2;

    private static readonly string[] MonthNamesLong =
        ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];

    /// <summary>
    /// The average recorded day of each of the last <paramref name="months"/>
    /// calendar months, ending with the month of the last point. An average,
    /// never a total: the current month is partial. A month with no recorded
    /// day has no average; a recorded quiet day counts.
    /// </summary>
    public static MonthSummary MonthAverages(IEnumerable<DayPoint> points, int months = MonthsShown)
    {
        var totals = new Dictionary<string, (double Total, int Days)>(StringComparer.Ordinal);
        var last = "";
        foreach (var p in points)
        {
            var month = p.Date[..7];
            if (string.CompareOrdinal(month, last) > 0) last = month;
            if (p.Value is not { } v) continue;
            var m = totals.GetValueOrDefault(month);
            totals[month] = (m.Total + v, m.Days + 1);
        }
        if (last.Length == 0) return new MonthSummary([], false, null, null);
        var end = new DateOnly(int.Parse(last[..4], CultureInfo.InvariantCulture), int.Parse(last[5..], CultureInfo.InvariantCulture), 1);
        var columns = Enumerable.Range(0, months).Select(i =>
        {
            var d = end.AddMonths(i - months + 1);
            var key = d.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            var m = totals.GetValueOrDefault(key);
            var name = MonthNamesLong[d.Month - 1];
            return new MonthColumn(key, name[..3], $"{name} {d.Year}", m.Days, m.Total, m.Days > 0 ? m.Total / m.Days : null);
        }).ToList();
        MonthColumn? busiest = null, quietest = null;
        foreach (var c in columns)
        {
            if (c.Average is not { } avg) continue;
            if (avg > 0 && (busiest is null || avg > busiest.Average)) busiest = c;
            if (quietest is null || avg < quietest.Average) quietest = c;
        }
        return new MonthSummary(columns, columns.Count(c => c.Days > 0) >= MonthMin, busiest, quietest);
    }

    /// <summary>"9 Mondays", "1 Monday": what a column's average rests on.</summary>
    public static string WeekdayCount(WeekdayColumn column) => $"{column.Days} {column.Name}{(column.Days == 1 ? "" : "s")}";
}

/// <summary>
/// Axis arithmetic shared by every drawn chart: where the ticks fall and
/// which labels fit.
/// </summary>
public static class ChartScale
{
    /// <summary>
    /// "Nice" ticks from zero to at least <paramref name="max"/>: Recharts'
    /// algorithm (getNiceTickValues), so a drawn axis lands on the same round
    /// numbers as the web's.
    /// </summary>
    public static double[] NiceTicks(double max, int tickCount = 5)
    {
        if (!(max > 0) || !double.IsFinite(max)) return [.. Enumerable.Range(0, tickCount).Select(i => (double)i)];
        for (var correction = 0; correction < 20; correction++)
        {
            var step = FormatStep(max / (tickCount - 1), correction);
            var middle = max / 2;
            middle -= Mod(middle, step);
            var below = (int)Math.Ceiling(middle / step - 1e-9);
            var up = (int)Math.Ceiling((max - middle) / step - 1e-9);
            var count = below + up + 1;
            if (count > tickCount) continue;
            if (count < tickCount) up += tickCount - count;
            var min = middle - below * step;
            return [.. Enumerable.Range(0, tickCount).Select(i => Math.Round((min + i * step) / step) * step)];
        }
        return [0, max / 4, max / 2, max * 3 / 4, max];
    }

    private static double Mod(double a, double b) => a - Math.Floor(a / b) * b;

    private static double FormatStep(double rough, int correction)
    {
        if (rough <= 0) return 1;
        var digits = (int)Math.Floor(Math.Log10(Math.Abs(rough))) + 1;
        var digitValue = Math.Pow(10, digits);
        var ratio = rough / digitValue;
        var scale = digits != 1 ? 0.05 : 0.1;
        var amended = (Math.Ceiling(ratio / scale - 1e-12) + correction) * scale;
        return amended * digitValue;
    }

    /// <summary>
    /// A label's centre, nudged inward so it stays inside the chart. An edge
    /// label is moved, not dropped: the last day is the one worth naming.
    /// </summary>
    public static double ClampCentre(double centre, double width, double left, double right) =>
        Math.Clamp(centre, left + width / 2, Math.Max(left + width / 2, right - width / 2));

    /// <summary>
    /// Which category labels to draw so none overlap, keeping the LAST one:
    /// walk from the end and keep a label only when it clears the previous
    /// kept one by <paramref name="gap"/>.
    /// </summary>
    public static HashSet<int> ThinLabels(IReadOnlyList<double> centres, IReadOnlyList<double> widths, double gap, double left, double right)
    {
        var keep = new HashSet<int>();
        var boundary = double.PositiveInfinity;
        for (var i = centres.Count - 1; i >= 0; i--)
        {
            var centre = ClampCentre(centres[i], widths[i], left, right);
            var start = centre - widths[i] / 2;
            var end = centre + widths[i] / 2;
            if (end + gap > boundary) continue;
            keep.Add(i);
            boundary = start;
        }
        return keep;
    }

    /// <summary>
    /// How many labels to step over on an axis that shows every one (hours,
    /// weekdays): 1 while they all clear each other by <paramref name="gap"/>,
    /// else the smallest even step that does. Even, from the first label, so
    /// 00 02 04 still reads as a clock, where ThinLabels would leave odd hours.
    /// </summary>
    public static int LabelStep(IReadOnlyList<double> centres, IReadOnlyList<double> widths, double gap)
    {
        foreach (var step in (int[])[1, 2, 3, 4, 6, 8, 12])
        {
            var clear = true;
            for (var i = step; i < centres.Count && clear; i += step)
                clear = centres[i] - centres[i - step] >= (widths[i] + widths[i - step]) / 2 + gap;
            if (clear) return step;
        }
        return Math.Max(1, centres.Count);
    }
}
