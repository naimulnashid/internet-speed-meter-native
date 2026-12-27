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
        using var runner = new SpeedTestRunner(new Server(0, then), new Server(good, then), async _ =>
        {
            await Task.Delay(30, CancellationToken.None);
            return pinger;
        });
        var error = await Record.ExceptionAsync(() => runner.RunAsync(Profile.All[0], true, null, _ => { }, cancel));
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
        using var runner = new SpeedTestRunner(new Transfers(), new Server(good, () => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)), _ => Task.FromResult<LossPinger?>(null));
        var small = Profile.All[0] with { DownBytes = 1000, UpBytes = 1000 };
        var result = await runner.RunAsync(small, false, null, _ => { }, TestContext.Current.CancellationToken);
        Assert.True(result.LatencyMs > 0);
        Assert.Equal(latency, result.LoadedLatencyMs is not null);
        Assert.Equal(jitter, result.LoadedJitterMs is not null);
        Assert.Null(result.LoadedUpLatencyMs);
        Assert.Null(result.LoadedUpJitterMs);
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
