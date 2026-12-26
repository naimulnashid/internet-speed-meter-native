using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;
using SpeedMeter.App.State;
using SpeedMeter.Core;
using SpeedMeter.Core.Recording;
using SpeedMeter.Core.Sampling;
using SpeedMeter.Core.View;
using Timer = System.Windows.Forms.Timer;

namespace SpeedMeter.App.Meter;

/// <summary>
/// The meter: the once-a-second sampling loop, the recorder, the tray icon,
/// the taskbar text, the details flyout and the menu. It runs on its OWN
/// thread with a WinForms message loop, apart from the dashboard window.
/// </summary>
/// <remarks>
/// <para>This process never loads WinUI: it is the part of the app that runs
/// all day, and it runs no differently from the C# meter it replaces - the
/// same windows, the same measured fixes, the same file format. The dashboard
/// is a process of its own, reached through <see cref="MeterLink"/>.</para>
/// <para>Everything here is touched on the meter's thread only; the command
/// pipe reaches it through <see cref="Post"/>.</para>
/// </remarks>
internal sealed class MeterHost : ApplicationContext
{
    private const int HistoryLength = 60;
    private const int SampleIntervalMs = 1000;
    private const int HeartbeatIntervalMs = 150;

    private readonly MeterSettings _settings;
    private readonly SynchronizationContext _context;
    private readonly MeterLink.Publisher _link = new();
    private readonly NetMonitor _monitor = new();
    private readonly IconRenderer _renderer = new();
    private readonly NotifyIcon _tray;
    private readonly Timer _timer;
    private readonly Timer _heartbeat;
    private readonly FlyoutForm _flyout;
    private readonly ContextMenuStrip _menu;
    private readonly TaskbarWidget _widget;
    private readonly List<double> _historyDown = [];
    private readonly List<double> _historyUp = [];

    private Recorder _recorder;
    private MeterPalette _palette;
    private int _iconSize;
    private double _totalDown;
    private double _totalUp;
    private DateTime _sessionStart = DateTime.Now;
    private Reading _last = Reading.Idle;
    private Icon? _liveIcon;
    private Icon? _logoIcon;
    private bool _exiting;
    private int _minutesWritten;
    private int _settingsVersion;

    public MeterHost(UiSettings ui)
    {
        _context = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        _settings = MeterSettings.Load();
        _palette = MeterPalette.For(_settings.Theme);
        _iconSize = Native.TrayIconSize();
        _recorder = StartRecorder();

        _flyout = new FlyoutForm();
        _flyout.SetPalette(_palette);
        _flyout.OpenDashboard += () => Program.OpenDashboard(null);
        _flyout.OpenSpeedTest += () => Program.OpenDashboard("test");

        _widget = new TaskbarWidget();
        _widget.SetPalette(_palette);
        _widget.SetUnits(_settings.Units);
        _widget.SetSide(_settings.Side);
        _widget.LeftClicked += (_, _) => ToggleFlyout();
        _widget.RightClicked += (_, _) => ShowMenu();
        _widget.DoubleClicked += (_, _) => OpenFromDoubleClick();
        // Windows closes a program's windows when the session ends, and so does an
        // installer that needs the program gone. A closed window cannot come back,
        // so the meter ends with it: left running, it threw on every heartbeat.
        _widget.FormClosed += (_, _) => End();
        _flyout.FormClosed += (_, _) => End();
        // The handle exists from the start: the tray's right-click asks for the
        // foreground through it (see OnTrayMouseDown).
        _ = _widget.Handle;

        _menu = new ContextMenuStrip();
        _menu.Opening += OnMenuOpening;
        // No ContextMenuStrip on the icon: the menu is opened by hand, across the
        // press and the release. See OnTrayMouseDown.
        _tray = new NotifyIcon { Visible = true, Text = "Internet Speed Meter" };
        _tray.MouseDown += OnTrayMouseDown;
        _tray.MouseUp += OnTrayMouseUp;
        _tray.MouseDoubleClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) OpenFromDoubleClick();
        };

        _timer = new Timer { Interval = SampleIntervalMs };
        _timer.Tick += (_, _) => Tick();

        // The widget follows the taskbar from a compositor-paced watcher thread;
        // this is the slow heartbeat behind that, catching anything that changes
        // the placement without moving the taskbar.
        _heartbeat = new Timer { Interval = HeartbeatIntervalMs };
        _heartbeat.Tick += (_, _) =>
        {
            if (_settings.TaskbarText) _widget.Sync();
        };

        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        // A clean exit is the only chance the partial minute has; a logoff is one.
        SystemEvents.SessionEnded += OnSessionEnded;

        // Prime the counters so the first visible reading is a real one-second window.
        _monitor.Sample(_settings.Adapter);
        Redraw();
        _timer.Start();
        _heartbeat.Start();
    }

    /* ---------------------------------------------------- Cross-thread */

    /// <summary>Why recording stopped, when it has.</summary>
    public string? RecordingProblem => _recorder.Enabled || !_settings.Record ? null : _recorder.FaultMessage ?? "Recording is off.";

    /// <summary>Runs <paramref name="action"/> on the meter thread.</summary>
    public void Post(Action action) => _context.Post(_ => action(), null);

    /// <summary>A line from the dashboard (see <see cref="MeterLink"/>). Meter thread.</summary>
    public void Command(string[] command)
    {
        switch (command[0])
        {
            case "reload":
                // The dashboard changed settings.ini: take it as it now is.
                var folders = (_settings.LogFolder, _settings.RawFolder, _settings.Record, _settings.ActiveThresholdBps, _settings.RawRetentionDays);
                _settings.CopyFrom(MeterSettings.Load());
                Apply(folders, save: false);
                break;
            case "notify" when command.Length >= 3:
                Notify(command[1], command[2], command.Length > 3 && command[3] == "warn");
                break;
            case "exit":
                Program.Exit();
                break;
        }
    }

    /// <summary>A Windows notification (a tray balloon, which Windows shows as a toast). Any thread.</summary>
    public void Notify(string title, string text, bool warning = false) => Post(() =>
    {
        if (_exiting) return;
        _tray.ShowBalloonTip(8000, title, text, warning ? ToolTipIcon.Warning : ToolTipIcon.Info);
    });

    /* ------------------------------------------------------------- Loop */

    private Recorder StartRecorder()
    {
        var recorder = new Recorder(_settings);
        recorder.Faulted += what => _context.Post(_ => OnRecorderFault(what), null);
        recorder.MinuteWritten += () => _minutesWritten++;
        if (_settings.Record && !recorder.Enabled && recorder.FaultMessage is { } message)
            _context.Post(_ => OnRecorderFault(message), null);
        return recorder;
    }

    private void OnRecorderFault(string what)
    {
        if (UiSettings.Load().NotifyRecording) Notify("Speed history is not being recorded", Format.Ellipsize(what, 200) + "\nDetails are in error.log beside settings.ini.", warning: true);
        Redraw();
    }

    private void Tick()
    {
        var reading = _monitor.Sample(_settings.Adapter);
        _last = reading;
        _recorder.Add(reading);
        _totalDown += reading.DownBytes;
        _totalUp += reading.UpBytes;
        Push(_historyDown, reading.DownBytesPerSecond);
        Push(_historyUp, reading.UpBytesPerSecond);
        Redraw();
        Publish();
    }

    /// <summary>The live state, for the dashboard to read (see <see cref="MeterLink"/>).</summary>
    private void Publish() => _link.Write(new LiveState(
        _last.DownBytesPerSecond, _last.UpBytesPerSecond, _last.Connected, _last.SourceName, _minutesWritten, _settingsVersion, RecordingProblem));

    private static void Push(List<double> history, double value)
    {
        history.Add(value);
        while (history.Count > HistoryLength) history.RemoveAt(0);
    }

    private void Redraw()
    {
        // A theme change already posted can arrive after the windows are gone.
        if (_exiting) return;
        // The taskbar text is the primary readout when it can be placed. If the
        // taskbar is vertical or out of room, the tray icon takes the numbers so
        // the meter is never silently blank.
        var placement = WidgetPlacement.Unavailable;
        if (_settings.TaskbarText)
        {
            _widget.SetPalette(_palette);
            _widget.SetUnits(_settings.Units);
            _widget.SetSide(_settings.Side);
            _widget.SetFollowing(true);
            placement = _widget.Update(_last.DownBytesPerSecond, _last.UpBytesPerSecond);
        }
        else
        {
            _widget.SetFollowing(false);
        }

        // An auto-hidden taskbar hides the tray too, so that is no reason to
        // duplicate the numbers there; only a taskbar that can never host them is.
        if (!_settings.TrayNumbers && placement != WidgetPlacement.Unavailable)
        {
            ShowLogoIcon();
            UpdateTooltip();
            return;
        }

        var (downValue, downUnit) = Format.SpeedShort(_last.DownBytesPerSecond, _settings.Units);
        var (upValue, upUnit) = Format.SpeedShort(_last.UpBytesPerSecond, _settings.Units);
        var downText = _settings.ShowUnitOnIcon ? downValue + downUnit : downValue;
        var upText = _settings.ShowUnitOnIcon ? upValue + upUnit : upValue;

        var icon = _settings.Layout switch
        {
            IconLayout.DownloadOnly => _renderer.RenderSingle(downText, _palette.Download, _iconSize),
            IconLayout.UploadOnly => _renderer.RenderSingle(upText, _palette.Upload, _iconSize),
            _ => _settings.UploadOnTop
                ? _renderer.Render(upText, downText, _palette.Upload, _palette.Download, _iconSize)
                : _renderer.Render(downText, upText, _palette.Download, _palette.Upload, _iconSize),
        };
        if (icon is not null)
        {
            _tray.Icon = icon;
            _liveIcon?.Dispose();
            _liveIcon = icon;
        }
        UpdateTooltip();
    }

    /// <summary>The app's mark, while the numbers live on the taskbar instead.</summary>
    private void ShowLogoIcon()
    {
        if (_logoIcon is null)
        {
            try
            {
                _logoIcon = new Icon(Path.Combine(AppContext.BaseDirectory, "Assets", "app.ico"), _iconSize, _iconSize);
            }
            catch (Exception ex) when (ex is IOException or ArgumentException)
            {
                _logoIcon = SystemIcons.Application;
            }
        }
        if (ReferenceEquals(_tray.Icon, _logoIcon)) return;
        _tray.Icon = _logoIcon;
        _liveIcon?.Dispose();
        _liveIcon = null;
        // The next numbers icon must be drawn even if its content has not changed.
        _renderer.Invalidate();
    }

    private void UpdateTooltip()
    {
        // The shell caps a tray tooltip at 127 characters.
        var tip = $"↓ {Format.SpeedLong(_last.DownBytesPerSecond, _settings.Units)}   ↑ {Format.SpeedLong(_last.UpBytesPerSecond, _settings.Units)}\n{Format.Ellipsize(_last.SourceName, 40)}";
        if (RecordingProblem is not null) tip += "\nNot recording";
        _tray.Text = tip.Length > 127 ? tip[..127] : tip;
        if (_flyout.Visible) PushFlyoutData();
    }

    private void PushFlyoutData() => _flyout.UpdateData(
        _last.SourceName, _last.DownBytesPerSecond, _last.UpBytesPerSecond, _totalDown, _totalUp, _sessionStart,
        _settings.Units, [.. _historyDown], [.. _historyUp], RecordingProblem is null ? null : "Not recording: " + RecordingProblem);

    /* ------------------------------------------------------------ Input */

    /// <summary>
    /// Takes the foreground on the PRESS as well - the same fault, from the same
    /// cause, as the taskbar readout had (see <see cref="TaskbarWidget"/>'s
    /// OnMouseDown) - and the release opens the menu through <see cref="ShowMenu"/>.
    /// NotifyIcon would show its own menu in the one order that costs a click.
    /// </summary>
    private void OnTrayMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right) Native.SetForegroundWindow(_widget.Handle);
    }

    private void OnTrayMouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right) ShowMenu();
        else if (e.Button == MouseButtons.Left) ToggleFlyout();
    }

    /// <summary>
    /// Opens the menu as the foreground application's: the foreground is asked
    /// for again on the release, and the menu opens one trip round the loop later.
    /// </summary>
    /// <remarks>
    /// A dropdown's one cue that a click went to another program is its own
    /// program losing the foreground. Opened while the meter is in the background,
    /// it either closes at once, when an activation still in flight lands on it,
    /// or stays open through any number of clicks on the taskbar, which take
    /// nothing from the meter. The press alone cannot secure the foreground for
    /// the tray icon: Explorer takes it for itself on every press of a tray icon,
    /// after the meter's own request (measured: every first right-click from
    /// another program opened the menu for under 10 ms). So it is asked for again
    /// here, and the menu is posted behind the activation rather than opened
    /// ahead of it.
    /// </remarks>
    private void ShowMenu()
    {
        var at = Cursor.Position;
        Native.SetForegroundWindow(_widget.Handle);
        _context.Post(_ =>
        {
            if (!_exiting) _menu.Show(at);
        }, null);
    }

    private void ToggleFlyout()
    {
        if (_flyout.Visible)
        {
            _flyout.Hide();
            return;
        }
        // The click reaching the tray may be the one that just dismissed the panel.
        if ((DateTime.UtcNow - _flyout.HiddenAt).TotalMilliseconds < 300) return;
        PushFlyoutData();
        _flyout.ShowNear(Cursor.Position);
    }

    private void OpenFromDoubleClick()
    {
        _flyout.Hide();
        Program.OpenDashboard(null);
    }

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle) ApplyTheme();
    }

    private void ApplyTheme()
    {
        _palette = MeterPalette.For(_settings.Theme);
        _flyout.SetPalette(_palette);
        _renderer.Invalidate();
        Redraw();
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        var size = Native.TrayIconSize();
        if (size == _iconSize) return;
        _iconSize = size;
        _logoIcon = null;
        Redraw();
    }

    private void OnSessionEnded(object? sender, SessionEndedEventArgs e) => Post(() => _recorder.Flush());

    /* ------------------------------------------------------------- Menu */

    /// <summary>Rebuilt on every open, so a hot-plugged adapter shows up.</summary>
    private void OnMenuOpening(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        // Items.Clear() detaches but does not dispose.
        var previous = _menu.Items.Cast<ToolStripItem>().ToList();
        _menu.Items.Clear();
        foreach (var item in previous) item.Dispose();

        // The order and the shared wording are Onyx's (TrayMenu.Build); only the
        // items in the middle are this app's own.
        var spec = new TrayMenuSpec(
            "Internet Speed Meter",
            () => Program.OpenDashboard(null),
            Program.Exit,
            () => StartupRegistration.IsEnabled,
            () =>
            {
                if (!StartupRegistration.Set(!StartupRegistration.IsEnabled))
                    MessageBox.Show("Could not update the Windows startup entry. The registry key may be managed by your organisation.",
                        "Internet Speed Meter", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            })
        {
            MainAction = ("Run a speed test", () => Program.OpenDashboard("test")),
            AppItems =
            [
                TrayItem.Do("Details", ToggleFlyout),
                BuildDisplayMenu(),
                BuildAdapterMenu(),
                BuildUnitsMenu(),
                BuildIconMenu(),
                TrayItem.Do("Reset session counters", () =>
                {
                    _totalDown = 0;
                    _totalUp = 0;
                    _sessionStart = DateTime.Now;
                    _historyDown.Clear();
                    _historyUp.Clear();
                    Redraw();
                }),
            ],
        };
        foreach (var item in TrayMenu.Build(spec)) _menu.Items.Add(ToStrip(item));
        MenuStyle.Apply(_menu);

        // WinForms opens an EMPTY menu with Cancel already set, and the menu is
        // empty until its first opening builds it: without this, the first
        // right-click after the meter starts opened nothing.
        e.Cancel = false;
    }

    /// <summary>One row of the standard menu as a WinForms item. A row with nothing to run is shown disabled.</summary>
    private static ToolStripItem ToStrip(TrayItem item)
    {
        switch (item.Kind)
        {
            case TrayItemKind.Separator:
                return new ToolStripSeparator();
            case TrayItemKind.Submenu:
                var sub = new ToolStripMenuItem(item.Text);
                foreach (var child in item.Items) sub.DropDownItems.Add(ToStrip(child));
                return sub;
            default:
                var row = new ToolStripMenuItem(item.Text, null, (_, _) => item.Run?.Invoke())
                {
                    Enabled = item.Run is not null,
                    Checked = item.Checked?.Invoke() ?? false,
                };
                return row;
        }
    }

    private TrayItem Check(string label, bool on, Action<MeterSettings> change) =>
        TrayItem.Check(label, () => Change(change), () => on);

    private TrayItem BuildDisplayMenu() => TrayItem.Sub("Show speeds on",
    [
        Check("Taskbar text  (clock size)", _settings.TaskbarText, s => s.TaskbarText = !s.TaskbarText),
        Check("Tray icon numbers", _settings.TrayNumbers, s => s.TrayNumbers = !s.TrayNumbers),
        TrayItem.Line,
        TrayItem.Sub("Taskbar text position",
        [
            Check("Left end", _settings.Side == TaskbarSide.Left, s => s.Side = TaskbarSide.Left),
            Check("Right, beside the clock", _settings.Side == TaskbarSide.Right, s => s.Side = TaskbarSide.Right),
        ]),
    ]);

    private TrayItem BuildAdapterMenu()
    {
        var items = new List<TrayItem>
        {
            AdapterItem("Automatic (busiest adapter)", MeterSettings.AdapterAuto),
            AdapterItem("All adapters (combined)", MeterSettings.AdapterAll),
            TrayItem.Line,
        };
        var adapters = NetMonitor.ListAdapters();
        if (adapters.Count == 0) items.Add(new TrayItem(TrayItemKind.Action, "No connected adapters"));
        items.AddRange(adapters.Select(a => AdapterItem(a.Label, a.Id)));
        return TrayItem.Sub("Adapter", items);
    }

    private TrayItem AdapterItem(string label, string id) => TrayItem.Check(label, () =>
    {
        _historyDown.Clear();
        _historyUp.Clear();
        Change(s => s.Adapter = id);
    }, () => _settings.Adapter == id);

    private TrayItem BuildUnitsMenu() => TrayItem.Sub("Units",
    [
        Check("Bytes  (KB/s, MB/s)", _settings.Units == UnitMode.Bytes, s => s.Units = UnitMode.Bytes),
        Check("Bits  (Kbps, Mbps)", _settings.Units == UnitMode.Bits, s => s.Units = UnitMode.Bits),
    ]);

    private TrayItem BuildIconMenu() => TrayItem.Sub("Icon",
    [
        TrayItem.Sub("Layout",
        [
            Check("Download and upload", _settings.Layout == IconLayout.Both, s => s.Layout = IconLayout.Both),
            Check("Download only  (bigger text)", _settings.Layout == IconLayout.DownloadOnly, s => s.Layout = IconLayout.DownloadOnly),
            Check("Upload only  (bigger text)", _settings.Layout == IconLayout.UploadOnly, s => s.Layout = IconLayout.UploadOnly),
        ]),
        TrayItem.Line,
        Check("Show unit letters", _settings.ShowUnitOnIcon, s => s.ShowUnitOnIcon = !s.ShowUnitOnIcon),
        Check("Upload on top", _settings.UploadOnTop, s => s.UploadOnTop = !s.UploadOnTop),
        TrayItem.Line,
        TrayItem.Sub("Text colour",
        [
            Check("Match taskbar", _settings.Theme == TextTheme.Auto, s => s.Theme = TextTheme.Auto),
            Check("Light text (dark taskbar)", _settings.Theme == TextTheme.Dark, s => s.Theme = TextTheme.Dark),
            Check("Dark text (light taskbar)", _settings.Theme == TextTheme.Light, s => s.Theme = TextTheme.Light),
        ]),
    ]);

    /// <summary>A change made on this thread: applied at once.</summary>
    private void Change(Action<MeterSettings> change)
    {
        var folders = (_settings.LogFolder, _settings.RawFolder, _settings.Record, _settings.ActiveThresholdBps, _settings.RawRetentionDays);
        change(_settings);
        Apply(folders);
    }

    private void Apply((string, string, bool, long, int) before, bool save = true)
    {
        if (save) _settings.Save();
        // Anything the recorder was built from restarts it, flushing the minute in hand first.
        if (before != (_settings.LogFolder, _settings.RawFolder, _settings.Record, _settings.ActiveThresholdBps, _settings.RawRetentionDays))
        {
            _recorder.Dispose();
            _recorder = StartRecorder();
        }
        ApplyTheme();
        _settingsVersion++;
        Publish();
    }

    /* ------------------------------------------------------------- Exit */

    /// <summary>Stops sampling and writes the minute in hand. Meter thread only.</summary>
    public void Shutdown()
    {
        if (_exiting) return;
        _exiting = true;
        _timer.Stop();
        _heartbeat.Stop();
        _widget.SetFollowing(false);
        // After the timer, so nothing arrives mid-flush, and before anything that
        // can throw: a clean exit is the partial minute's only chance.
        _recorder.Dispose();
        _tray.Visible = false;
    }

    /// <summary>Shuts down and leaves the message loop, which ends the process.</summary>
    private void End()
    {
        Shutdown();
        ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Shutdown();
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            SystemEvents.SessionEnded -= OnSessionEnded;
            _timer.Dispose();
            _heartbeat.Dispose();
            _tray.Dispose();
            _menu.Dispose();
            _flyout.Dispose();
            _widget.Dispose();
            _liveIcon?.Dispose();
            if (_logoIcon is not null && !ReferenceEquals(_logoIcon, SystemIcons.Application)) _logoIcon.Dispose();
            _renderer.Dispose();
            _link.Dispose();
        }
        base.Dispose(disposing);
    }
}
