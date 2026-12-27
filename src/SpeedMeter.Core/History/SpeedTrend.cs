namespace SpeedMeter.Core.History;

/// <summary>One point of the trend: a day or a week, and its fastest seconds. No stats: the meter never ran in it.</summary>
public sealed record TrendPoint(DateTime From, DateTime To, DayStats? Stats);

/// <summary>
/// The whole history as one line each way: a point a day while the days can
/// be told apart, and a point a week once there are more of them than that.
/// </summary>
public static class SpeedTrend
{
    /// <summary>About six months. Beyond it a day is a few pixels, and the line reads as noise.</summary>
    public const int DailyUpTo = 180;

    public static bool IsWeekly(DateTime first, DateTime today) => (today.Date - first.Date).Days + 1 > DailyUpTo;

    /// <summary>
    /// Every day or week from the first recorded day to today, oldest first.
    /// A week starts on Saturday and is given its fastest day, not an average,
    /// so a point is always a second that happened.
    /// </summary>
    public static List<TrendPoint> Points(IReadOnlyList<DayStats> days, DateTime today)
    {
        var points = new List<TrendPoint>();
        if (days.Count == 0) return points;
        var first = days[0].Day.Date;
        today = today.Date;
        var weekly = IsWeekly(first, today);
        var start = weekly ? first.AddDays(-(((int)first.DayOfWeek + 1) % 7)) : first;
        var step = weekly ? 7 : 1;
        var next = 0;
        for (var from = start; from <= today; from = from.AddDays(step))
        {
            var to = from.AddDays(step - 1);
            var inside = new List<DayStats>();
            while (next < days.Count && days[next].Day <= to) inside.Add(days[next++]);
            points.Add(new TrendPoint(from < first ? first : from, to > today ? today : to, inside.Count == 0 ? null : HistoryStats.Merge(from, inside)));
        }
        return points;
    }
}
