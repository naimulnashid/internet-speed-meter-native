using SpeedMeter.Core.History;
using SpeedMeter.Core.Recording;

namespace SpeedMeter.Core.Tests;

/// <summary>
/// The best sustained averages keep their place at the newest day file. Every
/// answer given from there must equal one worked out from the start, which a copy
/// of the same files in a folder never read before always is.
/// </summary>
public class SustainedCacheTests
{
    private static readonly DateTime Midnight = new(2026, 10, 3, 0, 0, 0, DateTimeKind.Local);

    private static void Write(string folder, DateTime local, int count, Func<int, uint> down)
    {
        var bytes = new byte[count * LogFormat.RawRecordBytes];
        var start = (long)(local.ToUniversalTime() - DateTime.UnixEpoch).TotalSeconds;
        for (var i = 0; i < count; i++)
        {
            var at = i * LogFormat.RawRecordBytes;
            LogFormat.WriteU32(bytes, at, (uint)(start + i));
            LogFormat.WriteU32(bytes, at + 4, down(i));
            LogFormat.WriteU16(bytes, at + 12, 1003);
        }
        using var stream = new FileStream(Path.Combine(folder, LogFormat.RawFileName(local)), FileMode.Append);
        stream.Write(bytes);
    }

    private static List<Sustained>? Read(string folder) => HistoryStats.SustainedDown(folder, Midnight.AddYears(-1), Midnight);

    private static void AssertSameAsFresh(TempFolder temp, string folder)
    {
        var fresh = temp.Sub(Guid.NewGuid().ToString("N"));
        foreach (var file in Directory.GetFiles(folder)) File.Copy(file, Path.Combine(fresh, Path.GetFileName(file)));
        var kept = Read(folder);
        Assert.NotNull(kept);
        Assert.Equal(Read(fresh), kept);
    }

    [Fact]
    public void A_window_across_midnight_survives_new_samples_and_changed_days()
    {
        using var temp = new TempFolder();
        var raw = temp.Sub("raw");
        Write(raw, Midnight.AddDays(-1).AddHours(9), 900, i => (uint)(1000 + i * 7 % 311));
        // Fast from two minutes before midnight, and still fast after it.
        Write(raw, Midnight.AddSeconds(-120), 120, i => (uint)(900_000 + i));
        Write(raw, Midnight, 60, i => (uint)(950_000 + i));
        AssertSameAsFresh(temp, raw);

        // A minute lands in today's file: the best five minutes now spans midnight.
        Write(raw, Midnight.AddSeconds(60), 180, i => (uint)(990_000 + i));
        AssertSameAsFresh(temp, raw);
        Assert.Equal(Midnight.AddSeconds(-60).ToUniversalTime(), Read(raw)![2].StartUtc);

        // A finished day that changes, and one that is pruned, are both noticed.
        Write(raw, Midnight.AddDays(-1).AddHours(12), 600, _ => 5_000_000);
        AssertSameAsFresh(temp, raw);
        Assert.Equal(5_000_000 / 1.003, Read(raw)![0].BytesPerSecond, 3);
        File.Delete(Path.Combine(raw, LogFormat.RawFileName(Midnight.AddDays(-1))));
        AssertSameAsFresh(temp, raw);
    }
}
