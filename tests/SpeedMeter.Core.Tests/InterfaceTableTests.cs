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
