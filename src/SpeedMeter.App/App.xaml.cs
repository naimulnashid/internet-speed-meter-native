using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using SpeedMeter.App.State;
using SpeedMeter.Core;

namespace SpeedMeter.App;

/// <summary>
/// The dashboard process: one window, opened by the meter and gone when it
/// closes (see <see cref="Program"/>). Nothing here runs while the window is
/// closed, unless a speed test is still going.
/// </summary>
public partial class App : Application
{
    private readonly string? _page;
    private readonly SingleInstance _instance;
    private DispatcherQueue? _ui;
    private MainWindow? _window;

    public App(string? page, SingleInstance instance)
    {
        _page = page;
        _instance = instance;
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            Program.Crash("dashboard", e.Exception);
            e.Handled = true;
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _ui = DispatcherQueue.GetForCurrentThread();
        var state = new AppState(_ui, Program.Ui);
        _window = new MainWindow(state);
        _window.Open(_page);
        _instance.Serve(Show);
    }

    /// <summary>
    /// Brings the window forward, on <paramref name="page"/> unless it is empty.
    /// Done only when the window has: a window closing first ends the process
    /// instead, and the launch that asked opens its own.
    /// </summary>
    private Task Show(string page)
    {
        var shown = new TaskCompletionSource();
        _ui!.TryEnqueue(() =>
        {
            try
            {
                _window!.Open(page is "" ? null : page);
                shown.SetResult();
            }
            catch (Exception ex)
            {
                shown.SetException(ex);
            }
        });
        return shown.Task;
    }
}
