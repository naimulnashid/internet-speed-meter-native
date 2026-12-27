using SpeedMeter.Core.Demo;

namespace SpeedMeter.Core.Tests;

public class DemoDataTests
{
    [Fact]
    public void A_folder_it_did_not_make_is_refused_untouched()
    {
        using var temp = new TempFolder();
        var file = Path.Combine(temp.Sub("history"), "2026-10.bin");
        File.WriteAllText(file, "a real history");
        Assert.Throws<ArgumentException>(() => DemoData.Create(temp.Path, days: 2, rawDays: 1));
        Assert.Equal("a real history", File.ReadAllText(file));
        Assert.Equal([temp.Path + Path.DirectorySeparatorChar + "history"], Directory.EnumerateFileSystemEntries(temp.Path));
    }

    [Fact]
    public void An_empty_folder_is_filled_and_a_demo_made_again()
    {
        using var temp = new TempFolder();
        DemoData.Create(temp.Path, days: 2, rawDays: 1);
        var stale = Path.Combine(temp.Path, "history", "stale.bin");
        File.WriteAllText(stale, "");
        DemoData.Create(temp.Path, days: 2, rawDays: 1);
        Assert.False(File.Exists(stale));
        Assert.True(File.Exists(Path.Combine(temp.Path, "settings.ini")));
    }
}
