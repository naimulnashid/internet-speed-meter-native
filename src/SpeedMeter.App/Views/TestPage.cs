using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using SpeedMeter.App.Charting;
using SpeedMeter.App.Controls;
using SpeedMeter.App.State;
using SpeedMeter.App.Theme;
using SpeedMeter.Core;
using SpeedMeter.Core.History;
using SpeedMeter.Core.SpeedTest;
using SpeedMeter.Core.View;

namespace SpeedMeter.App.Views;

/// <summary>One saved run, and the fastest second the meter saw at the adapter during it.</summary>
public sealed record RunRow(SpeedTestResult Run, MeterPeak? MeterSaw);

public sealed record TestData(UnitMode Units, IReadOnlyList<RunRow> Runs, int Total, int Page, int Pages);

/// <summary>
/// Test: an active speed test, beside every run kept so far.
/// </summary>
/// <remarks>
/// <para>This is the one page that spends data, so it says what a run will
/// cost before it costs it. The run itself lives in the app
/// (<see cref="SpeedTestSession"/>), not here, so leaving the page - or
/// closing the window - does not stop it.</para>
/// <para>Each saved run is put beside what the meter independently recorded
/// at the adapter at the same moment: agreement is a check on both, and that
/// comparison is why this page belongs to the meter rather than being a worse
/// copy of a speed-test website.</para>
/// </remarks>
public sealed class TestPage(PageContext ctx) : IPage
{
    private const int PageSize = 25;
    private TestData? _data;
    private int _page = 1;
    private RunColumn _sort = RunColumn.When;
    private bool _ascending;
    private bool _sorted;

    // The parts a run updates in place, ten times a second.
    private Gauge? _gauge;
    private Border? _progressFill;
    private Grid? _progressTrack;
    private TextBlock? _progressText;
    private SpeedChart? _downChart;
    private SpeedChart? _upChart;

    private SpeedTestSession Session => ctx.State.Test;

    public void Placeholder() => _data = Views.Placeholder.Test(ctx.State.Units);

    public void Load()
    {
        var settings = ctx.State.Meter;
        var all = SpeedTestStore.ReadAll(settings.LogFolder);
        var pages = Pages.Count(all.Count, PageSize);
        _page = Math.Clamp(_page, 1, pages);

        // What the meter saw is read from the history, so for the page shown
        // only - unless it is what the runs are sorted by.
        var bySaw = _sort == RunColumn.MeterSaw;
        IEnumerable<(SpeedTestResult Run, MeterPeak? Saw)> runs = bySaw ? WithMeter(all, settings) : all.Select(r => (r, (MeterPeak?)null));
        var slice = RunOrder.Sort(runs, _sort, _ascending).Skip((_page - 1) * PageSize).Take(PageSize).ToList();
        if (!bySaw) slice = WithMeter([.. slice.Select(r => r.Run)], settings);
        _data = new TestData(settings.Units, [.. slice.Select(r => new RunRow(r.Run, r.Saw))], all.Count, _page, pages);
    }

    /// <summary>Each run with what the meter saw during it. One taken on another device measured THAT device; the meter has nothing to say about it.</summary>
    private static List<(SpeedTestResult Run, MeterPeak? Saw)> WithMeter(IReadOnlyList<SpeedTestResult> runs, MeterSettings settings)
    {
        var local = runs.Where(r => r.Device is null).ToList();
        var saw = HistoryStats.MeterPeaks(settings.LogFolder, settings.RawFolder, local.Select(r => (r.At.ToUniversalTime(), r.DownSeconds + r.UpSeconds)).ToList());
        var next = 0;
        return [.. runs.Select(r => (r, r.Device is null ? saw[next++] : null))];
    }

    public UIElement Build()
    {
        var data = _data!;
        var session = Session;
        var page = new StackPanel();
        // The instrument and the two legs it measures side by side, the
        // latency row under them: a whole result without scrolling.
        var shown = session.Phase == TestPhase.Done ? session.Result : null;
        var run = RunCard(session, data.Units);
        run.Margin = new Thickness(0);
        page.Children.Add(Parts.Grid(360, run, LegCards(session, shown, data.Units)));

        page.Children.Add(Parts.Grid(260, LatencyCards(shown)));

        foreach (var note in Notes(session)) page.Children.Add(note);

        if (session.Meta is { } meta) page.Children.Add(ConnectionPanel(meta, session.Phase == TestPhase.Idle ? session.Server : session.RunServer));
        if (data.Runs.Count > 0) page.Children.Add(RunsPanel(data));

        session.Progress += OnProgress;
        page.Unloaded += (_, _) => session.Progress -= OnProgress;
        OnProgress();
        return page;
    }

    /* ---------------------------------------------------------- Controls */

    /// <summary>What a run may spend, the dial, and the button that starts it: one card.</summary>
    private Border RunCard(SpeedTestSession session, UnitMode units)
    {
        var (title, sub) = session.Phase switch
        {
            TestPhase.Latency => ("Warming up", "Timing small requests and counting lost pings."),
            TestPhase.Download => ("Downloading", $"Pulling from {session.RunServer.Host}."),
            TestPhase.Upload => ("Uploading", $"Pushing to {session.RunServer.Host}."),
            TestPhase.Saving => ("Saving", "Writing the result beside the history."),
            TestPhase.Done => ("Done", "The result is saved below with the other runs."),
            _ => ("Ready", " "),
        };

        var body = new StackPanel();
        // One row of choices, in the order the runs table lists them.
        var choices = new WrapPanel { HorizontalSpacing = 26, VerticalSpacing = 14, HorizontalAlignment = HorizontalAlignment.Left };
        choices.Children.Add(Choice(session, "Server", [.. TestServer.All.Select(s => s.Label)], Array.IndexOf(TestServer.All, session.Server), i => session.SetServer(TestServer.All[i]),
            session.Server.IsNearest
                ? "Cloudflare, from whichever of its datacentres is nearest: how fast the line is. Another server shows what it gets to somewhere far away."
                : $"{session.Server.Place}, run by {session.Server.RunBy}. A distant server is usually slower than the nearest, so compare its runs with each other."));
        choices.Children.Add(Choice(session, "Test size", [.. Profile.All.Select(p => $"{p.Label} · {Format.Bytes(p.TotalBytes)}")], Array.IndexOf(Profile.All, session.Profile), i => session.SetProfile(Profile.All[i])));
        choices.Children.Add(Choice(session, "Connections", [$"Parallel ×{session.Profile.Streams}", "Single"], session.Parallel ? 0 : 1, i => session.SetParallel(i == 0),
            session.Parallel
                ? "Several transfers at once: how fast the line is"
                : "One transfer, as a single download gets: often well below the line, limited by window size and round trip"));
        body.Children.Add(choices);

        _gauge = new Gauge(units) { Margin = new Thickness(0, 34, 0, 0) };
        body.Children.Add(_gauge);

        // Hidden rather than removed at rest: its space stays reserved, so
        // starting a run does not make the card taller.
        var meter = new StackPanel { Opacity = session.Busy && session.Phase != TestPhase.Saving ? 1 : 0 };
        _progressTrack = new Grid { Height = 6, Margin = new Thickness(0, 18, 0, 0) };
        _progressTrack.Children.Add(new Border { Background = OnyxTheme.SurfaceInsetBrush, CornerRadius = new CornerRadius(3), BorderBrush = OnyxTheme.BorderBrush, BorderThickness = new Thickness(1) });
        _progressFill = new Border { CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = 0, Background = session.Phase == TestPhase.Upload ? Directions.UpBrush : Directions.DownBrush };
        _progressTrack.Children.Add(_progressFill);
        _progressTrack.SizeChanged += (_, _) => OnProgress();
        meter.Children.Add(_progressTrack);
        _progressText = Ui.Text(" ", TextStyle.Small, 400, OnyxTheme.TextFaintBrush, numeric: true);
        _progressText.Margin = new Thickness(0, 8, 0, 0);
        meter.Children.Add(_progressText);
        body.Children.Add(meter);

        // The control sits under the instrument it drives, and doubles as Stop.
        var go = Ui.Button(session.Busy ? "Stop" : "Start test", primary: !session.Busy);
        go.HorizontalAlignment = HorizontalAlignment.Center;
        go.Margin = new Thickness(0, 18, 0, 0);
        go.IsEnabled = session.Phase != TestPhase.Saving;
        go.Click += (_, _) =>
        {
            if (session.Busy) session.Stop();
            else session.Start();
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(go, session.Busy ? "Stop the speed test" : "Start a speed test");
        body.Children.Add(go);
        return Ui.Panel(title, sub, null, body, rise: false);
    }

    /// <summary>A labelled drop-down: one thing to settle before a run, and not during it.</summary>
    private static StackPanel Choice(SpeedTestSession session, string label, IReadOnlyList<string> options, int index, Action<int> changed, string? tip = null)
    {
        var picker = new OnyxPicker(label, options, index, changed) { IsEnabled = !session.Busy, HorizontalAlignment = HorizontalAlignment.Left };
        picker.Resources["ButtonBackgroundDisabled"] = OnyxTheme.SurfaceBrush;
        picker.Resources["ButtonBorderBrushDisabled"] = OnyxTheme.BorderBrush;
        picker.Resources["ButtonForegroundDisabled"] = OnyxTheme.TextFaintBrush;
        if (tip is not null) Ui.SetTip(picker, tip);
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(Parts.StatLabel(label));
        stack.Children.Add(picker);
        return stack;
    }

    /// <summary>Download over upload, each with the shape of its leg, beside the dial.</summary>
    private Grid LegCards(SpeedTestSession session, SpeedTestResult? shown, UnitMode units)
    {
        _downChart = new SpeedChart(false, units, 168);
        _upChart = new SpeedChart(true, units, 168);
        _downChart.Set([.. session.DownSeries], shown?.DownBps);
        _upChart.Set([.. session.UpSeries], shown?.UpBps);
        UIElement[] cards =
        [
            Parts.FigureCard(LineIcon.Download, "Download", LegValue(shown is null ? Parts.Figure("-", null, Directions.DownBrush) : Parts.RateValue(shown.DownBps, units, Directions.DownBrush),
                shown is null ? null : $"peak second {Format.Rate(shown.PeakDownBps, units)}",
                shown is null ? null : $"{Format.Bytes(shown.DownBytes)} over {shown.DownSeconds:0.0}s"), [], 0, _downChart),
            Parts.FigureCard(LineIcon.Upload, "Upload", LegValue(shown is null ? Parts.Figure("-", null, Directions.UpBrush) : Parts.RateValue(shown.UpBps, units, Directions.UpBrush),
                shown is null ? null : $"peak second {(shown.PeakUpBps is { } pu ? Format.Rate(pu, units) : "-")}",
                shown is null ? null : $"{Format.Bytes(shown.UpBytes)} over {shown.UpSeconds:0.0}s"), [], 60, _upChart),
        ];
        // Two equal rows: stretched to the dial card's height, each takes half.
        var stack = new Grid { RowSpacing = 18.4 };
        for (var i = 0; i < cards.Length; i++)
        {
            stack.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow((FrameworkElement)cards[i], i);
            stack.Children.Add(cards[i]);
        }
        return stack;
    }

    /// <summary>
    /// A leg's figure with its detail lines across from it rather than under
    /// it, so the chart below gets the height.
    /// </summary>
    private static Grid LegValue(UIElement figure, string? peak, string? moved)
    {
        var row = new Grid { ColumnSpacing = 16 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(figure);
        // A blank line keeps its place, so the row does not shift when the figures land.
        var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 4) };
        var first = Ui.Text(peak ?? " ", TextStyle.Small, 400, OnyxTheme.TextDimBrush, numeric: true);
        var second = Ui.Text(moved ?? " ", TextStyle.Small, 400, OnyxTheme.TextFaintBrush, numeric: true);
        second.Margin = new Thickness(0, 3, 0, 0);
        foreach (var line in new[] { first, second })
        {
            line.HorizontalAlignment = HorizontalAlignment.Right;
            line.TextAlignment = TextAlignment.Right;
            lines.Children.Add(line);
        }
        Grid.SetColumn(lines, 1);
        row.Children.Add(lines);
        return row;
    }

    /// <summary>The dial, the progress bar and the live charts: in place, never a rebuild.</summary>
    private void OnProgress()
    {
        var s = Session;
        _gauge?.Set(s.Busy ? s.LiveBps : 0, s.Phase == TestPhase.Upload);
        if (_progressFill is not null && _progressTrack is not null)
        {
            var f = s.Target > 0 ? Math.Min(1, s.Transferred / (double)s.Target) : 0;
            _progressFill.Width = Math.Max(0, _progressTrack.ActualWidth * f);
        }
        if (_progressText is not null)
            _progressText.Text = s.Busy && s.Target > 0 ? $"{Format.Bytes(s.Transferred)} of {Format.Bytes(s.Target)} transferred" : " ";
        if (s.Busy)
        {
            if (s.Phase == TestPhase.Download) _downChart?.Set([.. s.DownSeries], null);
            if (s.Phase == TestPhase.Upload) _upChart?.Set([.. s.UpSeries], null);
        }
    }

    /* ------------------------------------------------------------ Notes */

    private static IEnumerable<UIElement> Notes(SpeedTestSession session)
    {
        if (session.Phase == TestPhase.Error)
            yield return Parts.Note("The test could not finish.",
                session.BrowserCheck
                    ? $"{session.Error} The connection itself is working. Choose another server, or try this one again later."
                    : $"{session.Error} This needs a working internet connection and access to `{session.RunServer.Host}`; a VPN, a proxy or a firewall can also refuse it.{(session.RunServer.IsNearest ? "" : " The server itself may be down: try another.")}", warn: true);
        if (session.Phase != TestPhase.Done || session.Result is not { } r) yield break;
        if (r.Bufferbloat is { } bloat && bloat >= 60)
            yield return Parts.Note($"Latency rose {bloat:0} ms while the link was busy.",
                "That is bufferbloat: something between here and the server - usually the router, sometimes the ISP - queues packets instead of dropping them when it runs out of capacity. It is why a call breaks up when someone starts a download, and it is invisible to a latency test on an idle connection.");
        if (r.TooShort)
            yield return Parts.Note("That run was too short to be reliable.",
                $"The download lasted {r.DownSeconds:0.0}s, not long enough to reach a steady state, so the figure reflects burst and buffering as much as throughput. Try a larger test size for a number worth quoting.");
    }

    /* ---------------------------------------------------------- Results */

    private static UIElement[] LatencyCards(SpeedTestResult? r)
    {
        static string Ms(double v, int digits = 0) => v.ToString("F" + digits, CultureInfo.InvariantCulture) + " ms";
        static string Rise(double v) => $"{(v > 0 ? "+" : "")}{v:0} ms";
        static string Pct(LossCount c) => c.Fraction is not { } f ? "-" : f == 0 ? "0%" : (f * 100).ToString(f * 100 < 10 ? "0.0" : "0", CultureInfo.InvariantCulture) + "%";
        static string Line(string label, LossCount c) => $"{label} {Pct(c)} ({c.Lost} of {c.Sent})";

        var loss = r?.Loss;
        return
        [
            Parts.FigureCard(LineIcon.Timer, "Latency", r is null ? Parts.Figure("-", null) : Parts.Figure(r.LatencyMs.ToString("0", CultureInfo.InvariantCulture), "ms"),
                [r is null ? null : "idle",
                 r?.LoadedLatencyMs is { } d ? $"download {Ms(d)} ({Rise(d - r.LatencyMs)})" : r is null ? null : "download not measured",
                 r?.LoadedUpLatencyMs is { } u ? $"upload {Ms(u)} ({Rise(u - r.LatencyMs)})" : r is null ? null : "upload not measured"], 120),
            Parts.FigureCard(LineIcon.AudioWaveform, "Jitter", r is null ? Parts.Figure("-", null) : Parts.Figure(r.JitterMs.ToString("0.0", CultureInfo.InvariantCulture), "ms"),
                [r is null ? null : "idle",
                 r?.LoadedJitterMs is { } dj ? $"download {Ms(dj, 1)}" : r is null ? null : "download not measured",
                 r?.LoadedUpJitterMs is { } uj ? $"upload {Ms(uj, 1)}" : r is null ? null : "upload not measured"], 180),
            Parts.FigureCard(LineIcon.PackageX, "Packet loss", Parts.Figure(loss is not null ? Pct(loss.Total) : r is not null ? "n/a" : "-", null),
                [loss is not null ? Line("idle", loss.Idle) : r is not null ? "pings got no answer at all" : null,
                 loss is not null ? Line("download", loss.Down) : null,
                 loss is not null ? Line("upload", loss.Up) : null], 240),
        ];
    }

    private static Border ConnectionPanel(ConnectionMeta meta, TestServer server)
    {
        static StackPanel Column(string label, string value, string foot, bool mono = false)
        {
            var stack = new StackPanel();
            stack.Children.Add(Parts.StatLabel(label));
            var v = mono ? Ui.Mono(value, OnyxTheme.TextBrush) : Ui.Text(value, TextStyle.Body, 500, OnyxTheme.TextBrush, wrap: true);
            v.Margin = new Thickness(0, 6, 0, 0);
            stack.Children.Add(v);
            var f = Ui.Text(foot, TextStyle.Small, 400, OnyxTheme.TextFaintBrush, wrap: true);
            f.Margin = new Thickness(0, 4, 0, 0);
            stack.Children.Add(f);
            return stack;
        }
        var body = new StackPanel();
        var grid = Parts.Grid(240,
            Column("Your network", meta.AsOrganization ?? "unknown", $"AS{meta.Asn} · {meta.ClientPlace}"),
            Column("Public address", meta.ClientIp ?? "unknown", "as seen from outside your router", mono: true),
            !server.IsNearest ? Column("Test server", server.Place, $"run by {server.RunBy} · over HTTP/1.1")
            : Column("Serving datacentre", $"{meta.Colo?.City} ({meta.Colo?.Iata})", $"{meta.Colo?.Region} · over {meta.HttpProtocol}"));
        grid.Margin = new Thickness(0);
        body.Children.Add(grid);
        return Ui.Panel("Connection", null, null, body, rise: false);
    }

    private Border RunsPanel(TestData data)
    {
        Column Sortable(string header, RunColumn by, (string Label, string Text)? tip = null, bool? left = null, int hide = 0) =>
            new(header, tip, Left: left, OnSort: () =>
            {
                _ascending = _sort == by ? !_ascending : RunOrder.StartsAscending(by);
                _sort = by;
                _page = 1;
                _sorted = true;
                ctx.Redraw();
            }, SortMark: _sort == by ? (_ascending ? "↑" : "↓") : null, Focus: _sorted && _sort == by, Hide: hide);

        var table = new DataTable([
            Sortable("When", RunColumn.When), Sortable("Server", RunColumn.Server, left: true), Sortable("Size", RunColumn.Size, left: true, hide: 5), Sortable("Download", RunColumn.Download), Sortable("Upload", RunColumn.Upload),
            Sortable("Latency", RunColumn.Latency, ("Latency", "Idle / during download / during upload, each in its fixed place; a dash for a figure the run does not have.")),
            Sortable("Loss", RunColumn.Loss, hide: 4), Sortable("Took", RunColumn.RanFor, hide: 2),
            Sortable("Meter saw", RunColumn.MeterSaw, ("Meter saw", "The fastest second the meter logged at the adapter during the run: a completely separate measurement. A dash until every minute the run touched has been written (the meter writes once a minute), or when the meter was not running. One-second samples are not kept for ever: for a run older than them, ≤ marks the fastest second of the minutes it ran in, which other traffic may have set."), hide: 3),
            Sortable("Data", RunColumn.DataSpent, hide: 1),
        ]) { RowPadding = 11 };
        _sorted = false;

        foreach (var (r, seen) in data.Runs)
        {
            var size = r.Profile + (r.Connections is { } c ? $" · ×{c}" : "") + (r.Device is { } d ? $" · {(d == "phone" ? "phone" : "other device")}" : "");
            var latency = r.LoadedLatencyMs is null && r.LoadedUpLatencyMs is null
                ? $"{r.LatencyMs:0} ms"
                : $"{r.LatencyMs:0} / {Dash(r.LoadedLatencyMs)} / {Dash(r.LoadedUpLatencyMs)} ms";
            var loss = r.Loss is { } l ? Percent(l.Total) : "-";
            var ran = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Background = OnyxTheme.TransparentBrush };
            if (r.TooShort)
            {
                ran.Children.Add(new FontIcon { Glyph = "\uE7BA", FontSize = 13, Foreground = OnyxTheme.DangerBrush, VerticalAlignment = VerticalAlignment.Center });
                Ui.SetTip(ran, "Too short to be reliable");
            }
            ran.Children.Add(DataTable.Cell($"{r.DownSeconds:0.0}s", r.TooShort ? OnyxTheme.DangerBrush : OnyxTheme.TextDimBrush));
            var lossCell = DataTable.Cell(loss, OnyxTheme.TextDimBrush);
            if (r.Loss is { } ll) Ui.SetTip(lossCell, $"idle {Percent(ll.Idle)} · download {Percent(ll.Down)} · upload {Percent(ll.Up)} · {ll.Total.Lost} of {ll.Total.Sent} pings lost");
            var seenCell = DataTable.Cell(r.Device is not null || seen is null ? "-" : (seen.Value.AtMost ? "≤ " : "") + Format.Rate(seen.Value.BytesPerSecond, data.Units), OnyxTheme.TextDimBrush);
            if (r.Device is not null) Ui.SetTip(seenCell, "Run on another device; the meter only sees this PC");
            table.AddRow([
                Parts.MonoCell(Format.StampIso(r.At.ToUniversalTime())),
                DataTable.Cell(r.ServerName, OnyxTheme.TextDimBrush, numeric: false),
                DataTable.Cell(size, OnyxTheme.TextDimBrush, numeric: false),
                DataTable.Cell(Format.Rate(r.DownBps, data.Units), Directions.DownBrush, 600),
                DataTable.Cell(Format.Rate(r.UpBps, data.Units), Directions.UpBrush, 600),
                DataTable.Cell(latency, OnyxTheme.TextDimBrush),
                lossCell,
                ran,
                seenCell,
                DataTable.Cell(Format.Bytes(r.TotalBytes), OnyxTheme.TextDimBrush),
            ]);
        }

        var body = new StackPanel();
        body.Children.Add(table.Build());
        if (data.Pages > 1)
        {
            // Onyx's pager: newest first, the ends read Newest and Oldest; in any other order, First and Last.
            var pager = new Pager(data.Page, data.Total, "runs", _sort == RunColumn.When && !_ascending ? PageOrder.Time : PageOrder.Rank, PageSize);
            pager.PageChanged += to =>
            {
                _page = to;
                ctx.Redraw();
            };
            body.Children.Add(pager);
        }
        return Ui.Panel("Previous runs", null, null, body, rise: false);
    }

    private static string Dash(double? ms) => ms is { } v ? v.ToString("0", CultureInfo.InvariantCulture) : "-";

    private static string Percent(LossCount c) => c.Fraction is { } f ? (f * 100).ToString("0.0", CultureInfo.InvariantCulture) + "%" : "-";
}
