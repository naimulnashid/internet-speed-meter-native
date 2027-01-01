using Microsoft.UI.Dispatching;
using SpeedMeter.App.Charting;
using SpeedMeter.Core.SpeedTest;
using SpeedMeter.Core.View;

namespace SpeedMeter.App.State;

/// <summary>
/// The speed test, held by the app rather than the page: navigating away and
/// back keeps a run's live state, and closing the window does not stop a run -
/// it finishes, saves, and says so in a notification.
/// </summary>
/// <remarks>Everything here is read and raised on the window's thread.</remarks>
public sealed class SpeedTestSession
{
    private readonly DispatcherQueue _ui;
    private readonly AppState _state;
    private SpeedTestRunner? _runner;
    private CancellationTokenSource? _cancel;

    internal SpeedTestSession(DispatcherQueue ui, AppState state)
    {
        _ui = ui;
        _state = state;
        Profile = Core.SpeedTest.Profile.All.FirstOrDefault(p => p.Id == state.Ui.TestProfile) ?? Core.SpeedTest.Profile.All[0];
        Parallel = state.Ui.TestParallel;
        Server = TestServer.Of(state.Ui.TestServer);
        // Development only: screenshots must never show this machine's real address.
        if (Environment.GetEnvironmentVariable("SPEEDMETER_DEBUG_FAKE_META") == "1")
            Meta = new ConnectionMeta
            {
                ClientIp = "203.0.113.24",
                Asn = 64500,
                AsOrganization = "Example Broadband",
                City = "Springfield",
                Region = "Example Region",
                Country = "XX",
                HttpProtocol = "HTTP/1.1",
                Colo = new Colo { Iata = "EXA", City = "Example City", Region = "Example Region" },
            };
    }

    public Profile Profile { get; private set; }

    public bool Parallel { get; private set; }

    /// <summary>The server the next test uses.</summary>
    public TestServer Server { get; private set; }

    /// <summary>The server of the run on screen: the choice can move on while its result still shows.</summary>
    public TestServer RunServer { get; private set; } = TestServer.Nearest;

    public TestPhase Phase { get; private set; } = TestPhase.Idle;

    public bool Busy => Phase is TestPhase.Latency or TestPhase.Download or TestPhase.Upload or TestPhase.Saving;

    /// <summary>The dial: the live rate, and how much of the leg's budget has moved.</summary>
    public double LiveBps { get; private set; }

    public long Transferred { get; private set; }

    public long Target { get; private set; }

    public List<SpeedPoint> DownSeries { get; } = [];

    public List<SpeedPoint> UpSeries { get; } = [];

    /// <summary>The finished run, shown until the next one starts.</summary>
    public SpeedTestResult? Result { get; private set; }

    public string? Error { get; private set; }

    /// <summary>The run ended because the server wanted a browser: the page then suggests another server.</summary>
    public bool BrowserCheck { get; private set; }

    /// <summary>Both ends of the path, fetched as the first test starts: nothing is sent before one does.</summary>
    public ConnectionMeta? Meta { get; private set; }

    /// <summary>Phase changes and finished runs: the page rebuilds its result cards.</summary>
    public event Action? Changed;

    /// <summary>Live samples, ten a second: the page updates the dial and charts in place.</summary>
    public event Action? Progress;

    public void SetProfile(Profile profile)
    {
        if (Busy) return;
        Profile = profile;
        _state.Ui.TestProfile = profile.Id;
        _state.Ui.Save();
        Changed?.Invoke();
    }

    public void SetParallel(bool parallel)
    {
        if (Busy) return;
        Parallel = parallel;
        _state.Ui.TestParallel = parallel;
        _state.Ui.Save();
        Changed?.Invoke();
    }

    public void SetServer(TestServer server)
    {
        if (Busy) return;
        Server = server;
        _state.Ui.TestServer = server.Id;
        _state.Ui.Save();
        Changed?.Invoke();
    }

    public void Stop()
    {
        _cancel?.Cancel();
    }

    public async void Start()
    {
        if (Busy) return;
        _runner ??= new SpeedTestRunner();
        _cancel = new CancellationTokenSource();
        var cancel = _cancel.Token;
        Error = null;
        BrowserCheck = false;
        Result = null;
        RunServer = Server;
        DownSeries.Clear();
        UpSeries.Clear();
        LiveBps = 0;
        Transferred = Target = 0;
        Enter(TestPhase.Latency);

        var logFolder = _state.Meter.LogFolder;
        var profile = Profile;
        // Development only: a tiny budget, to exercise a whole run without spending a real one.
        if (Environment.GetEnvironmentVariable("SPEEDMETER_DEBUG_TEST_MB") is { Length: > 0 } mb && int.TryParse(mb, out var budget))
            profile = profile with { DownBytes = budget * 1024L * 1024, UpBytes = budget * 1024L * 1024 / 4 };
        try
        {
            if (Meta is null && await _runner.MetaAsync(cancel) is { } meta)
            {
                Meta = meta;
                Changed?.Invoke();
            }
            var result = await Task.Run(() => _runner.RunAsync(profile, Parallel, RunServer, Meta, OnProgress, cancel), cancel);
            Result = result;
            LiveBps = 0;
            Enter(TestPhase.Saving);
            await Task.Run(() => SpeedTestStore.Append(logFolder, result), CancellationToken.None);
            // Before the phase says it is over: with the window closed, that ends the process.
            if (!_state.WindowVisible && _state.Ui.NotifySpeedTests)
                _state.Notify("Speed test finished",
                    $"↓ {Format.Rate(result.DownBps, _state.Units)}   ↑ {Format.Rate(result.UpBps, _state.Units)}   {result.LatencyMs:0} ms");
            Enter(TestPhase.Done);
            _state.RaiseHistoryChanged();
        }
        catch (OperationCanceledException)
        {
            LiveBps = 0;
            Enter(TestPhase.Idle);
        }
        catch (Exception ex) when (ex is SpeedTestException or IOException or UnauthorizedAccessException or InvalidOperationException or HttpRequestException)
        {
            // A run that measured but could not save says which, so it does not read as a failed test.
            Error = Phase == TestPhase.Saving ? "The test ran, but the result could not be saved: " + ex.Message : ex.Message;
            BrowserCheck = ex is SpeedTestException { BrowserCheck: true };
            LiveBps = 0;
            if (!_state.WindowVisible && _state.Ui.NotifySpeedTests) _state.Notify("Speed test could not finish", Error, warning: true);
            Enter(TestPhase.Error);
        }
        finally
        {
            _cancel?.Dispose();
            _cancel = null;
        }
    }

    private void Enter(TestPhase phase)
    {
        Phase = phase;
        Changed?.Invoke();
    }

    /// <summary>From the runner's threads: copied across to the window's.</summary>
    private void OnProgress(TestProgress p) => _ui.TryEnqueue(() =>
    {
        if (!Busy) return;
        if (p.Phase != Phase)
        {
            Phase = p.Phase;
            LiveBps = 0;
            Changed?.Invoke();
        }
        LiveBps = p.BytesPerSecond;
        Transferred = p.Transferred;
        Target = p.Target;
        if (p.ChartPoint) (p.Phase == TestPhase.Upload ? UpSeries : DownSeries).Add(new SpeedPoint(p.ElapsedSeconds, p.BytesPerSecond));
        Progress?.Invoke();
    });
}
