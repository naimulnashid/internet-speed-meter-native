using SpeedMeter.Core.History;
using SpeedMeter.Core.Recording;
using SpeedMeter.Core.Sampling;

namespace SpeedMeter.Core.Tests;

/// <summary>An export is whole or it is an error, and what the meter saw of a run is that run's own seconds.</summary>
public class ExportTests
{
    private static readonly DateTime Start = new(2026, 10, 2, 9, 0, 0, DateTimeKind.Utc);

    private static MeterSettings Recorded(TempFolder temp, Func<int, long> down, int seconds = 180)
    {
        var settings = new MeterSettings { LogFolder = temp.Sub("history"), RawFolder = temp.Sub("raw"), RawRetentionDays = 0 };
        foreach (var from in new[] { Start, Start.AddMonths(1) })
        {
            using var recorder = new Recorder(settings);
            for (var s = 0; s < seconds; s++)
                recorder.Add(new Reading { DownBytes = down(s), DownBytesPerSecond = down(s), ElapsedSeconds = 1, Connected = true, SourceId = "{A}", SourceName = "Wi-Fi" }, from.AddSeconds(s));
        }
        return settings;
    }

    [Theory]
    [InlineData(LogExport.Source.Minutes, "history", "2026-10.bin", 6)]
    [InlineData(LogExport.Source.Raw, "raw", "2026-10-02.bin", 360)]
    public void A_file_that_cannot_be_read_stops_it_and_leaves_the_old_csv(LogExport.Source source, string folder, string file, int rows)
    {
        using var temp = new TempFolder();
        var settings = Recorded(temp, _ => 1000);
        var csv = Path.Combine(temp.Path, "out.csv");
        File.WriteAllText(csv, "the last export");
        using (File.Open(Path.Combine(temp.Path, folder, file), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var error = Assert.Throws<IOException>(() => LogExport.WriteFile(settings, source, DateTime.UnixEpoch, Start.AddYears(1), csv));
            Assert.Contains(file, error.Message);
        }
        Assert.Equal("the last export", File.ReadAllText(csv));
        Assert.False(File.Exists(csv + ".partial"));

        Assert.Equal(rows, LogExport.WriteFile(settings, source, DateTime.UnixEpoch, Start.AddYears(1), csv));
        Assert.Equal(rows + 1, File.ReadAllLines(csv).Length);
    }

    [Fact]
    public void A_record_a_power_cut_left_blank_is_not_a_day_in_1970()
    {
        using var temp = new TempFolder();
        var settings = Recorded(temp, _ => 1000);
        var before = HistoryStats.AllDays(settings.LogFolder);
        var csv = Path.Combine(temp.Path, "out.csv");
        var rows = LogExport.WriteFile(settings, LogExport.Source.Raw, DateTime.UnixEpoch.AddDays(-2), Start.AddYears(1), csv);
        LogFormat.AppendRecords(Path.Combine(settings.LogFolder, "2026-10.bin"), new byte[LogFormat.MinuteRecordBytes], LogFormat.MinuteRecordBytes);
        LogFormat.AppendRecords(Path.Combine(settings.RawFolder, "2026-10-02.bin"), new byte[LogFormat.RawRecordBytes], LogFormat.RawRecordBytes);
        Assert.Equal(before, HistoryStats.AllDays(settings.LogFolder));
        Assert.Equal(rows, LogExport.WriteFile(settings, LogExport.Source.Raw, DateTime.UnixEpoch.AddDays(-2), Start.AddYears(1), csv));
    }

    [Fact]
    public void A_month_that_could_not_be_read_is_read_again()
    {
        using var temp = new TempFolder();
        var settings = Recorded(temp, _ => 1000);
        using (File.Open(Path.Combine(settings.LogFolder, "2026-10.bin"), FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Single(HistoryStats.AllDays(settings.LogFolder));
        Assert.Equal(2, HistoryStats.AllDays(settings.LogFolder).Count);
    }

    /// <summary>A run at 09:01:30 to 09:01:50, with other traffic faster than it in the same minute.</summary>
    [Fact]
    public void Traffic_outside_a_run_is_not_what_the_meter_saw_of_it()
    {
        using var temp = new TempFolder();
        var settings = Recorded(temp, s => s is 65 or 118 ? 9_000_000 : s is >= 90 and <= 110 ? 5_000 : 100);
        List<(DateTime, double)> run = [(Start.AddSeconds(110), 20)];
        Assert.Equal(new MeterPeak(5_000, false), Assert.Single(HistoryStats.MeterPeaks(settings.LogFolder, settings.RawFolder, run)));

        // Its samples pruned: the minute's figure, and said to be one.
        foreach (var file in Directory.GetFiles(settings.RawFolder)) File.Delete(file);
        Assert.Equal(new MeterPeak(9_000_000, true), Assert.Single(HistoryStats.MeterPeaks(settings.LogFolder, settings.RawFolder, run)));
        // No raw folder set at all is the same case.
        Assert.Equal(new MeterPeak(9_000_000, true), Assert.Single(HistoryStats.MeterPeaks(settings.LogFolder, "", run)));
        // A minute not written yet is no answer.
        Assert.Null(Assert.Single(HistoryStats.MeterPeaks(settings.LogFolder, settings.RawFolder, [(Start.AddSeconds(185), 20)])));
    }
}
