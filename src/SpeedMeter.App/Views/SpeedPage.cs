using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using SpeedMeter.App.Charting;
using SpeedMeter.App.Controls;
using SpeedMeter.App.Theme;
using SpeedMeter.Core;
using SpeedMeter.Core.History;
using SpeedMeter.Core.View;

namespace SpeedMeter.App.Views;

/// <summary>Everything the Speed page shows, read in one go off the UI thread.</summary>
public sealed record SpeedData(
    UnitMode Units,
    Peak TodayDown,
    Peak TodayUp,
    Peak BestDown,
    Peak BestUp,
    IReadOnlyList<Sustained>? Sustained,
    IReadOnlyList<(DateTime Day, DayStats? Stats)> Days,
    int RangeDays,
    IReadOnlyList<(DateTime Day, DayStats? Stats)> AllDays,
    DateTime? FirstDay,
    int DaysRecorded,
    bool RawRecording,
    string LogFolder,
    string? Problem);

/// <summary>
/// Speed: what the connection has actually done, from the meter's own record.
/// </summary>
/// <remarks>
/// <para>The fastest seconds are records, so they are taken over ALL history;
/// and so are the peaks drawn as lines; only the daily peak chart follows the range, and its
/// dropdown sits on that chart because nothing else on the page changes with it.</para>
/// <para>The sustained averages need individual seconds, which exist only for
/// as long as the raw log is kept: they cover the retained days only, and say
/// so when there are none.</para>
/// </remarks>
public sealed class SpeedPage(PageContext ctx) : IPage
{
    private SpeedData? _data;

    public void Placeholder() => _data = Views.Placeholder.Speed(ctx.State.Units, ctx.State.Ui.RangeDays);

    public void Load()
    {
        var settings = ctx.State.Meter;
        var range = Ranges.Parse(ctx.State.Ui.RangeDays);
        var all = HistoryStats.AllDays(settings.LogFolder);
        var today = DateTime.Now.Date;
        var todayStats = all.LastOrDefault(d => d.Day == today);
        var (bestDown, bestUp) = HistoryStats.Peaks(all);

        var first = all.Count > 0 ? all[0].Day : (DateTime?)null;
        var byDay = all.ToDictionary(d => d.Day);
        var allDays = new List<(DateTime Day, DayStats? Stats)>();
        if (first is not null)
            for (var d = first.Value; d <= today; d = d.AddDays(1)) allDays.Add((d, byDay.GetValueOrDefault(d)));
        var days = allDays.Where(d => d.Day >= Ranges.From(range, today)).ToList();

        var sustained = HistoryStats.SustainedDown(settings.RawFolder, today.AddYears(-100), today);
        _data = new SpeedData(settings.Units, todayStats?.Down ?? Peak.None, todayStats?.Up ?? Peak.None, bestDown, bestUp,
            sustained, days, range, allDays, first, all.Count, settings.RawFolder.Length > 0, settings.LogFolder, ctx.State.RecordingProblem);
    }

    public UIElement Build()
    {
        var data = _data!;
        var page = new StackPanel();

        if (data.FirstDay is null)
        {
            if (data.Problem is { } p) page.Children.Add(Parts.Alert("Speed history is not being recorded", p, "Details are in `error.log` beside settings.ini."));
            page.Children.Add(Parts.Empty("Nothing recorded yet",
                $"Give the meter a minute to write its first rollup. The history is kept in `{data.LogFolder}`."));
            return page;
        }

        if (data.Problem is { } problem) page.Children.Add(Parts.Alert("Speed history is not being recorded", problem, "Details are in `error.log` beside settings.ini. Nothing is lost from before it stopped."));

        static string When(Peak peak) => peak.AtUtc is { } at ? Format.Stamp(at) : "never observed";
        static UIElement Down() => Parts.Icon("\uE896", Directions.DownBrush);
        static UIElement Up() => Parts.Icon("\uE898", Directions.UpBrush);
        // Each peak goes to the chart it is the top of. The panels are built
        // first, so the cards above them have somewhere to go.
        var daily = DailyPanel(data);
        var every = data.AllDays.Count(d => d.Stats is not null) > 1 ? AllDaysPanel(data) : null;
        (string, Action)? ToDaily(string card) => ($"{card}: show the daily peak chart", () => ctx.ScrollTo(daily));
        (string, Action)? ToEvery(string card) => every is null ? null : ($"{card}: show the daily peak of all days", () => ctx.ScrollTo(every));
        page.Children.Add(Parts.Grid(215,
            Parts.FigureCard("Today's peak down", Parts.RateValue(data.TodayDown.BytesPerSecond, data.Units, Directions.DownBrush), [When(data.TodayDown)], 0, Down(), link: ToDaily("Today's peak down")),
            Parts.FigureCard("Today's peak up", Parts.RateValue(data.TodayUp.BytesPerSecond, data.Units, Directions.UpBrush), [When(data.TodayUp)], 60, Up(), link: ToDaily("Today's peak up")),
            Parts.FigureCard("All-time peak down", Parts.RateValue(data.BestDown.BytesPerSecond, data.Units, Directions.DownBrush), [When(data.BestDown)], 120, Down(), link: ToEvery("All-time peak down")),
            Parts.FigureCard("All-time peak up", Parts.RateValue(data.BestUp.BytesPerSecond, data.Units, Directions.UpBrush), [When(data.BestUp)], 180, Up(), link: ToEvery("All-time peak up"))));

        // The second row ends with how much history the figures stand on.
        var sustained = data.Sustained ?? [];
        var record = Parts.FigureCard("On record",
            Parts.Figure(Format.Count(data.DaysRecorded), data.DaysRecorded == 1 ? "day" : "days"),
            [$"since {Format.Day(data.FirstDay.Value)}"], sustained.Count * 60, Parts.Icon("\uE787"));
        page.Children.Add(Parts.Grid(215, [.. sustained.Select((s, i) => Parts.FigureCard(
            $"Best sustained {(s.WindowSeconds < 60 ? $"{s.WindowSeconds} s" : $"{s.WindowSeconds / 60} min")}",
            Parts.RateValue(s.BytesPerSecond, data.Units, Directions.DownBrush),
            [s.StartUtc is { } at ? Format.Stamp(at) : "no unbroken window that long"], i * 60, Parts.Icon("\uE916", Directions.DownBrush))), record]));

        if (data.Sustained is null)
        {
            page.Children.Add(Parts.Note("No second-by-second data.", data.RawRecording
                ? "The best sustained averages are computed from the raw log, which is kept for the retention period only."
                : "The best sustained averages need the raw log, and raw recording is switched off (`rawfolder` is empty in settings.ini)."));
        }

        page.Children.Add(daily);
        if (every is not null) page.Children.Add(every);
        return page;
    }

    private Border DailyPanel(SpeedData data)
    {
        var range = new OnyxPicker("Days shown", [.. Ranges.Offered.Select(Ranges.Label)], Array.IndexOf(Ranges.Offered, data.RangeDays), i =>
        {
            ctx.State.Ui.RangeDays = Ranges.Offered[i];
            ctx.State.Ui.Save();
            ctx.Redraw();
        });

        var body = new StackPanel();
        if (data.Days.All(d => d.Stats is null))
        {
            body.Children.Add(Ui.Text("Nothing recorded in this window. The chart below has every day.", TextStyle.Small, 400, OnyxTheme.TextDimBrush, wrap: true));
        }
        else
        {
            body.Children.Add(new DailyPeakChart(data.Days, data.Units, animate: !Motion.Quiet));
            body.Children.Add(Parts.Legend());
        }
        return Ui.Panel("Daily peak", null, range, body);
    }

    private static Border AllDaysPanel(SpeedData data)
    {
        var body = new StackPanel();
        body.Children.Add(new DailyPeakLineChart(data.AllDays, data.Units, animate: !Motion.Quiet));
        body.Children.Add(Parts.Legend());
        var peak = data.BestDown.AtUtc is { } at ? Parts.Callout("Fastest day", Format.DayShort(at.ToLocalTime()), "↓ " + Format.Rate(data.BestDown.BytesPerSecond, data.Units)) : null;
        return Ui.Panel("Daily peak, all days", $"Since {Format.Day(data.AllDays[0].Day)}", peak, body);
    }
}
