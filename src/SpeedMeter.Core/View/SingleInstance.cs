using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace SpeedMeter.Core.View;

/// <summary>
/// One running copy per name: the first to claim it holds it, and a later one
/// hands its request over to that copy and goes.
/// </summary>
/// <remarks>
/// <para>The claim is a mutex held for the life of the process, which Windows
/// itself releases however the process ends. The Windows App SDK's AppInstance
/// does the same job but can go on naming a process that has already gone, and
/// handing over to that one waits for ever: in Internet Speed Meter up to a
/// third of relaunches right after a close stayed behind, hidden, with no
/// window (measured 2026-12-27).</para>
/// <para>A request counts as handed over only once the running copy says it has
/// ACTED on it. One that is on its way out never says so; its pipe breaks or its
/// mutex comes free, and the newcomer takes its place instead of being lost
/// with it.</para>
/// <para>Compiling it needs AllowUnsafeBlocks in the project (LibraryImport).</para>
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed partial class SingleInstance
{
    /// <summary>How long a newcomer waits for a copy that holds the name but does not answer.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

    private const string Done = "done";
    private const int RetryMs = 50;
    private const int ConnectMs = 200;
    private const int AnyProcess = -1;

    private readonly string _name;
    private readonly Action<string> _log;

    private SingleInstance(string name, Mutex mutex, Action<string> log)
    {
        _name = name;
        _log = log;
        // Never disposed, released or collected: held until the process ends, so
        // nobody can take the name while this copy is still finishing.
        GCHandle.Alloc(mutex);
    }

    /// <summary>
    /// Claims <paramref name="name"/> for the calling thread, which must live as
    /// long as the process does. Null when the request went to the copy already
    /// running, or when that copy never answered (told to <paramref name="log"/>):
    /// the caller must then exit, never carry on as a second copy.
    /// </summary>
    public static SingleInstance? Claim(string name, string request, Action<string> log, TimeSpan? patience = null)
    {
        var limit = patience ?? Patience;
        var waited = Stopwatch.StartNew();
        var mutex = new Mutex(false, @"Local\" + name);
        do
        {
            if (TryTake(mutex)) return new SingleInstance(name, mutex, log);
            if (HandOver(name, request, limit - waited.Elapsed))
            {
                mutex.Dispose();
                return null;
            }
        }
        while (waited.Elapsed < limit);
        mutex.Dispose();
        log($"single instance: the running copy of {name} did not answer in {limit.TotalSeconds:0} s");
        return null;
    }

    /// <summary>Not the bare name: an app may well serve a pipe of its own under that (the tray links do).</summary>
    private static string PipeOf(string name) => name + ".Handover";

    private static bool TryTake(Mutex mutex)
    {
        try
        {
            return mutex.WaitOne(RetryMs);
        }
        catch (AbandonedMutexException)
        {
            // The last copy ended holding it, as every copy does: ours now.
            return true;
        }
    }

    /// <summary>True once the running copy has acted on the request.</summary>
    private static bool HandOver(string name, string request, TimeSpan limit)
    {
        if (limit <= TimeSpan.Zero) return false;
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeOf(name), PipeDirection.InOut, PipeOptions.Asynchronous);
            pipe.Connect(ConnectMs);
            // This process was started by the user and may bring a window
            // forward; the running copy may not, unless it is told it can. Any
            // process, because a tray answers by starting the window's own.
            AllowSetForegroundWindow(AnyProcess);
            using var stop = new CancellationTokenSource(limit);
            pipe.Write(Encoding.UTF8.GetBytes(request + "\n"));
            using var reader = new StreamReader(pipe, Encoding.UTF8);
            return reader.ReadLineAsync(stop.Token).AsTask().GetAwaiter().GetResult() == Done;
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>
    /// Starts taking requests from later copies, carried out by
    /// <paramref name="act"/> on the thread <paramref name="post"/> posts to: the
    /// window's, or the tray's. Call it once there is something to act on.
    /// </summary>
    /// <remarks>
    /// A window passes <paramref name="postLast"/> too, which posts behind
    /// everything already waiting on that thread (a DispatcherQueue's Low
    /// priority). A busy window can come to the request before a close that was
    /// asked for first; answered from there, it is gone before it can say "done",
    /// and the newcomer opens a window instead of trusting one about to go.
    /// </remarks>
    public void Serve(Action<Action> post, Action<string> act, Action<Action>? postLast = null) => Serve(request =>
    {
        var done = new TaskCompletionSource();
        post(() =>
        {
            try
            {
                act(request);
                (postLast ?? (answer => answer()))(done.SetResult);
            }
            catch (Exception ex)
            {
                done.SetException(ex);
            }
        });
        return done.Task;
    });

    /// <summary>
    /// Starts taking requests from later copies. <paramref name="act"/> runs on a
    /// worker thread, and its task must complete only when the request has been
    /// carried out: that is what lets the newcomer go.
    /// </summary>
    public void Serve(Func<string, Task> act) => new Thread(() =>
    {
        while (true)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(PipeOf(_name), PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                pipe.WaitForConnection();
                using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
                if (reader.ReadLine() is not { } request) continue;
                act(request).GetAwaiter().GetResult();
                pipe.Write(Encoding.UTF8.GetBytes(Done + "\n"));
                pipe.WaitForPipeDrain();
            }
            catch (IOException)
            {
                // A newcomer that hung up, or the last pipe not quite gone yet.
                Thread.Sleep(RetryMs);
            }
            catch (Exception ex)
            {
                // The request failed: no answer, so the newcomer tries again.
                _log($"single instance: {ex}");
                Thread.Sleep(RetryMs);
            }
        }
    })
    { IsBackground = true, Name = "single-instance" }.Start();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AllowSetForegroundWindow(int processId);
}
