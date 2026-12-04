namespace SpeedMeter.Core.View;

/// <summary>The daily peak chart's range: a day count, with "All" as a century.</summary>
public static class Ranges
{
    /// <summary>
    /// "All" as a day count rather than a sentinel, so every caller keeps
    /// subtracting days and there is no special case to forget.
    /// </summary>
    public const int AllDays = 36500;

    /// <summary>
    /// Offered in the chart's dropdown. No "Today": the page already shows
    /// today's fastest seconds, and a one-day chart is a single pair of bars.
    /// </summary>
    public static readonly int[] Offered = [7, 30, 90, AllDays];

    /// <summary>
    /// A month, not all history: a week is too short to show a change in what
    /// the connection can do, and a step down reads as a few quiet days until
    /// there are weeks on either side of it.
    /// </summary>
    public const int Default = 30;

    public static string Label(int days) => days == AllDays ? "All days" : $"{days} days";

    public static int Parse(int days) => Offered.Contains(days) ? days : Default;

    /// <summary>The first local date the range covers, ending today.</summary>
    public static DateTime From(int days, DateTime today) => today.Date.AddDays(-(days - 1));
}
