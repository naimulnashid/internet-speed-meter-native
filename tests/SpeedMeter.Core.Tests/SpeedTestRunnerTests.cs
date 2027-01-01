using System.Net;
using SpeedMeter.Core.SpeedTest;

namespace SpeedMeter.Core.Tests;

/// <summary>What a test leaves behind when it ends early. Nothing here touches the network but pings to this machine.</summary>
public class SpeedTestRunnerTests
{
    /// <summary>Answers the first requests, then does what it is told.</summary>
    private sealed class Server(int good, Func<HttpResponseMessage> then) : HttpMessageHandler
    {
        private int _seen;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            await Task.Delay(5, cancel);
            return Interlocked.Increment(ref _seen) <= good ? new HttpResponseMessage(HttpStatusCode.OK) : then();
        }
    }

    private static async Task<(LossPinger Pinger, Exception? Error)> Run(int good, Func<HttpResponseMessage> then, CancellationToken cancel)
    {
        var pinger = LossPinger.Start(IPAddress.Loopback);
        // Ready a little after the probes start, as a name lookup is.
        using var runner = new SpeedTestRunner(new Server(0, then), new Server(good, then), async (_, _) =>
        {
            await Task.Delay(30, CancellationToken.None);
            return pinger;
        });
        var error = await Record.ExceptionAsync(() => runner.RunAsync(Profile.All[0], true, TestServer.Nearest, null, _ => { }, cancel));
        return (pinger, error);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    [InlineData(11)]
    public async Task A_probe_that_fails_stops_the_pings(int good)
    {
        var (pinger, error) = await Run(good, () => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable), TestContext.Current.CancellationToken);
        Assert.IsType<SpeedTestException>(error);
        Assert.False(pinger.Running);
    }

    [Theory]
    [InlineData("challenge", true)]
    [InlineData(null, false)]
    public async Task A_browser_check_is_told_apart_from_any_other_refusal(string? mitigated, bool check)
    {
        var (_, error) = await Run(0, () =>
        {
            var refused = new HttpResponseMessage(HttpStatusCode.Forbidden);
            if (mitigated is not null) refused.Headers.Add("cf-mitigated", mitigated);
            return refused;
        }, TestContext.Current.CancellationToken);
        var said = Assert.IsType<SpeedTestException>(error);
        Assert.Equal(check, said.BrowserCheck);
        Assert.Equal(!check, said.Message.Contains("403"));
    }

    /// <summary>Takes in what is sent and answers with a few bytes, slowly enough for a probe to finish alongside.</summary>
    private sealed class Transfers : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            if (request.Content is { } sent) await sent.CopyToAsync(Stream.Null, cancel);
            await Task.Delay(300, cancel);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[1000]) };
        }
    }

    [Theory]
    [InlineData(12, false, false)] // not one probe answered under load
    [InlineData(13, true, false)] // one: a latency, but no step between two to call jitter
    [InlineData(14, true, true)]
    public async Task What_was_not_measured_under_load_is_left_out(int good, bool latency, bool jitter)
    {
        using var runner = new SpeedTestRunner(new Transfers(), new Server(good, () => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)), (_, _) => Task.FromResult<LossPinger?>(null));
        var small = Profile.All[0] with { DownBytes = 1000, UpBytes = 1000 };
        var result = await runner.RunAsync(small, false, TestServer.Nearest, null, _ => { }, TestContext.Current.CancellationToken);
        Assert.True(result.LatencyMs > 0);
        Assert.Equal(latency, result.LoadedLatencyMs is not null);
        Assert.Equal(jitter, result.LoadedJitterMs is not null);
        Assert.Null(result.LoadedUpLatencyMs);
        Assert.Null(result.LoadedUpJitterMs);
    }

    /// <summary>Remembers what was asked of it, and answers a download with more than was asked for.</summary>
    private sealed class Recorder : HttpMessageHandler
    {
        public readonly List<(HttpMethod Method, Uri Url, Uri? Referrer, long Sent)> Seen = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            if (request.Content is { } sent) await sent.CopyToAsync(Stream.Null, cancel);
            lock (Seen) Seen.Add((request.Method, request.RequestUri!, request.Headers.Referrer, request.Content?.Headers.ContentLength ?? 0));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[2 * 1024 * 1024]) };
        }
    }

    [Theory]
    [InlineData("nearest", 1)]
    [InlineData("tokyo", 12)]
    public async Task A_run_talks_to_the_chosen_server_and_spends_what_it_said(string id, int uploads)
    {
        var server = TestServer.Of(id);
        var (transfers, probes) = (new Recorder(), new Recorder());
        string? pinged = null;
        using var runner = new SpeedTestRunner(transfers, probes, (host, _) =>
        {
            pinged = host;
            return Task.FromResult<LossPinger?>(null);
        });
        // A download that is no whole number of megabytes, and an upload of many pieces.
        var profile = Profile.All[0] with { DownBytes = 1_500_000, UpBytes = 45 * 1024 * 1024 };
        var result = await runner.RunAsync(profile, false, server, null, _ => { }, TestContext.Current.CancellationToken);

        Assert.Equal(server.Host, pinged);
        Assert.Equal(server.Host, result.Server);
        Assert.All(transfers.Seen.Concat(probes.Seen), r => Assert.Equal((server.Host, server.Page), (r.Url.Host, r.Referrer)));
        Assert.Equal(1_500_000, result.DownBytes);
        Assert.Equal(45 * 1024 * 1024, result.UpBytes);
        var posts = transfers.Seen.Where(r => r.Method == HttpMethod.Post).ToList();
        Assert.Equal(uploads, posts.Count);
        Assert.Equal(45 * 1024 * 1024, posts.Sum(p => p.Sent));
        Assert.All(posts, p => Assert.InRange(p.Sent, 1, server.UploadPiece));
    }

    [Fact]
    public void A_run_names_where_it_went()
    {
        static string Name(string server, string? place) => new SpeedTestResult
        {
            At = DateTime.UtcNow, Profile = "standard", Server = server, ServerPlace = place, DownBps = 1, UpBps = 1, PeakDownBps = 1,
            LatencyMs = 1, JitterMs = 1, DownBytes = 1, UpBytes = 1, DownSeconds = 1, UpSeconds = 1,
        }.ServerName;
        Assert.Equal("Example City", Name("speed.cloudflare.com", "Example City (EXA)"));
        Assert.Equal("Cloudflare", Name("speed.cloudflare.com", null));
        Assert.Equal("Cloudflare", Name("speed.cloudflare.com", " (?)"));
        Assert.Equal("Tokyo", Name("librespeed.a573.net", "Tokyo, Japan"));
        Assert.Equal("gone.example", Name("gone.example", null));
        Assert.Equal(TestServer.Nearest, TestServer.Of("a server this version does not have"));
    }

    [Fact]
    public async Task Stopping_while_warming_up_stops_the_pings()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var (pinger, error) = await Run(3, () =>
        {
            stop.Cancel();
            return new HttpResponseMessage(HttpStatusCode.OK);
        }, stop.Token);
        Assert.IsAssignableFrom<OperationCanceledException>(error);
        Assert.False(pinger.Running);
    }
}
