using System.Net.NetworkInformation;
using SpeedMeter.Core.Sampling;

namespace SpeedMeter.Core.Tests;

public class InterfaceTableTests
{
    /// <summary>The one-call table is read by offset, so it is held to what .NET says of the same machine.</summary>
    [Fact]
    public void Matches_what_dotnet_reports()
    {
        var rows = InterfaceTable.Read().ToDictionary(r => r.Id, StringComparer.Ordinal);
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            // The software loopback can be listed under another id; it is never metered.
            if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            Assert.True(rows.TryGetValue(nic.Id, out var row), "missing " + nic.NetworkInterfaceType);
            Assert.Equal(nic.Name, row.Name);
            Assert.Equal(nic.Description, row.Description);
            Assert.Equal(nic.NetworkInterfaceType, row.Type);
            Assert.Equal(nic.OperationalStatus, row.Status);
            if (row.Status != OperationalStatus.Up) continue;
            // Read a moment later, so the live counters can only have grown.
            var stats = nic.GetIPStatistics();
            Assert.InRange(stats.BytesReceived - row.Received, 0, 500_000_000);
            Assert.InRange(stats.BytesSent - row.Sent, 0, 500_000_000);
        }
    }
}

/// <summary>A reading's window is never shorter than the traffic in it, wherever the PC stalls.</summary>
public class StallTests
{
    private const long PerSecond = 1_000_000;
    private double _now;
    private double _stallBeforeCounters, _stallAfterCounters;
    private bool _fail;

    private NetMonitor Monitor() => new(() => _now, () =>
    {
        _now += _stallBeforeCounters;
        if (_fail) throw new NetworkInformationException();
        var bytes = (long)(_now * PerSecond);
        _now += _stallAfterCounters;
        (_stallBeforeCounters, _stallAfterCounters) = (0, 0);
        return [new InterfaceRow("{A}", "Wi-Fi", "Wireless", NetworkInterfaceType.Wireless80211, OperationalStatus.Up, bytes, 0)];
    });

    private double Fastest(NetMonitor monitor, int seconds)
    {
        double fastest = 0;
        for (var i = 0; i < seconds; i++)
        {
            _now += 1;
            fastest = Math.Max(fastest, monitor.Sample(MeterSettings.AdapterAuto).DownBytesPerSecond);
        }
        return fastest;
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(5, 0)]
    [InlineData(0, 5)]
    public void A_steady_line_never_reads_faster_than_it_is(double before, double after)
    {
        var monitor = Monitor();
        Fastest(monitor, 3);
        (_stallBeforeCounters, _stallAfterCounters) = (before, after);
        Assert.Equal(PerSecond, Fastest(monitor, 5), 0.01);
    }

    [Fact]
    public void Nor_after_a_reading_that_failed()
    {
        var monitor = Monitor();
        Fastest(monitor, 3);
        _fail = true;
        Assert.Equal(0, Fastest(monitor, 2));
        _fail = false;
        Assert.Equal(PerSecond, Fastest(monitor, 3), 0.01);
    }
}
