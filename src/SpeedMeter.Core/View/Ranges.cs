namespace SpeedMeter.Core.View;

/// <summary>The daily peak chart's range: a week or a month. All of history is the trend chart's.</summary>
public static class Ranges
{
    /// <summary>
    /// Offered in the chart's dropdown. No "Today": the page already shows
    /// today's fastest seconds, and a one-day chart is a single pair of bars.
    /// </summary>
    public static readonly int[] Offered = [7, 30];

    /// <summary>
    /// A month: a week is too short to show a change in what
    /// the connection can do, and a step down reads as a few quiet days until
    /// there are weeks on either side of it.
    /// </summary>
    public const int Default = 30;

    public static string Label(int days) => $"{days} days";

    public static int Parse(int days) => Offered.Contains(days) ? days : Default;

    /// <summary>The first local date the range covers, ending today.</summary>
    public static DateTime From(int days, DateTime today) => today.Date.AddDays(-(days - 1));
}
