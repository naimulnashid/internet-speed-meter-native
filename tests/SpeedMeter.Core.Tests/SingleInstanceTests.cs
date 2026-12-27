using System.Collections.Concurrent;
using Xunit;

namespace SpeedMeter.Core.Tests;

/// <summary>
/// Each copy is a thread here: a mutex belongs to its thread, and one that ends
/// leaves it abandoned exactly as an ended process does.
/// </summary>
public class SingleInstanceTests
{
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(20);

    private readonly string _name = "SpeedMeterTests." + Guid.NewGuid().ToString("N");

    /// <summary>A copy that holds the name until told to end.</summary>
    private sealed class Copy : IDisposable
    {
        private readonly ManualResetEventSlim _end = new();
        private readonly ManualResetEventSlim _up = new();
        private readonly Thread _thread;

        public bool Holds { get; private set; }

        public Copy(string name, Func<string, Task>? act)
        {
            _thread = new Thread(() =>
            {
                var instance = SingleInstance.Claim(name, "");
                Holds = instance is not null;
                if (act is not null) instance?.Serve(act);
                _up.Set();
                _end.Wait();
            }) { IsBackground = true };
            _thread.Start();
            Assert.True(_up.Wait(Long));
        }

        public void Dispose()
        {
            _end.Set();
            _thread.Join();
        }
    }

    [Fact]
    public void ALaterCopyHandsItsRequestOver()
    {
        var seen = new ConcurrentQueue<string>();
        using var first = new Copy(_name, request => { seen.Enqueue(request); return Task.CompletedTask; });
        Assert.True(first.Holds);
        for (var i = 0; i < 5; i++) Assert.Null(SingleInstance.Claim(_name, "page" + i));
        Assert.Null(SingleInstance.Claim(_name, ""));
        Assert.Equal(["page0", "page1", "page2", "page3", "page4", ""], seen);
    }

    [Fact]
    public void ACopyThatHasGoneIsReplaced()
    {
        new Copy(_name, act: null).Dispose();
        Assert.NotNull(SingleInstance.Claim(_name, "test"));
    }

    [Fact]
    public async Task ACopyThatEndsBeforeActingIsReplacedNotTrusted()
    {
        // Still holding the name, but it will never get to the request.
        var leaving = new Copy(_name, act: null);
        var newcomer = Task.Run(() => SingleInstance.Claim(_name, "test"), TestContext.Current.CancellationToken);
        await Task.Delay(500, TestContext.Current.CancellationToken);
        Assert.False(newcomer.IsCompleted);
        leaving.Dispose();
        Assert.NotNull(await newcomer.WaitAsync(Long, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ACopyThatNeverAnswersIsNotWaitedForForEver()
    {
        using var stuck = new Copy(_name, _ => new TaskCompletionSource().Task);
        Assert.Null(SingleInstance.Claim(_name, "test", TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void ARequestThatFailsIsTriedAgain()
    {
        var tries = 0;
        using var first = new Copy(_name, _ => Interlocked.Increment(ref tries) == 1 ? throw new InvalidOperationException("once") : Task.CompletedTask);
        Assert.Null(SingleInstance.Claim(_name, "test"));
        Assert.Equal(2, tries);
    }
}
