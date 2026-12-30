using System.Text.Json;
using System.Text.Json.Serialization;
using SpeedMeter.Core;
using SpeedMeter.Core.View;

namespace SpeedMeter.App.State;

/// <summary>
/// The app's own preferences, in the local folder: cheap to lose, so they do
/// not belong with the history. A file that cannot be read means the defaults
/// for now, and is never saved over with them. The
/// meter's settings (units, the taskbar text, the folders) stay in settings.ini.
/// </summary>
/// <remarks>Read from both the meter thread and the window's; writes are serialised.</remarks>
public sealed class UiSettings
{
    private static readonly Lock SaveLock = new();

    /// <summary>"dark", "light" or "system". Dark by default, as the dashboard always was.</summary>
    public string Theme { get; set; } = "dark";

    /// <summary>Page zoom, 0.5 to 2: Ctrl+Plus / Ctrl+Minus / Ctrl+0, as in a browser.</summary>
    public double Zoom { get; set; } = 1;

    /// <summary>The daily peak chart's range, in days.</summary>
    public int RangeDays { get; set; } = Ranges.Default;

    /// <summary>The speed test's size and connection choice, remembered between runs.</summary>
    public string TestProfile { get; set; } = "thorough";

    public bool TestParallel { get; set; } = true;

    /// <summary>The server a test runs against, by its id.</summary>
    public string TestServer { get; set; } = "nearest";

    /// <summary>A notification when recording stops: the one failure that silently costs history.</summary>
    public bool NotifyRecording { get; set; } = true;

    /// <summary>A notification when a speed test finishes or fails while the window is closed.</summary>
    public bool NotifySpeedTests { get; set; } = true;

    /// <summary>Whether the "still running in the tray" note has been shown once.</summary>
    public bool TrayNoteShown { get; set; }

    private static string FilePath => Path.Combine(AppPaths.LocalDir, "app-settings.json");

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>These are defaults standing in for a file that could not be read: saving them would lose what it holds.</summary>
    [JsonIgnore]
    public bool StandIn { get; private init; }

    /// <param name="known">What to go on with when the file cannot be read; null for the defaults.</param>
    public static UiSettings Load(UiSettings? known = null)
    {
        try
        {
            return SettingsFile.Read(FilePath) is { } text ? JsonSerializer.Deserialize<UiSettings>(text) ?? new UiSettings() : new UiSettings();
        }
        catch (IOException)
        {
            return known ?? new UiSettings { StandIn = true };
        }
        catch (JsonException)
        {
            // Damaged: nothing in it to keep.
            return new UiSettings();
        }
    }

    public void Save()
    {
        if (StandIn) return;
        lock (SaveLock)
        {
            try
            {
                SettingsFile.Write(FilePath, JsonSerializer.Serialize(this, Options));
            }
            catch (IOException)
            {
                // A preference that did not stick is not worth an error.
            }
        }
    }
}
