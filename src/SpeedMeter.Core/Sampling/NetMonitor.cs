using System.Diagnostics;
using System.Net.NetworkInformation;
using SpeedMeter.Core.View;

namespace SpeedMeter.Core.Sampling;

public sealed record AdapterInfo(string Id, string Name, string Description)
{
    public string Label => string.IsNullOrEmpty(Description) || Description == Name
        ? Name
        : Name + "  —  " + Format.Ellipsize(Description, 34);
}

/// <summary>One polling result: rates plus the raw byte deltas for the sampled window.</summary>
public sealed class Reading
{
    public double DownBytesPerSecond { get; init; }
    public double UpBytesPerSecond { get; init; }
    public long DownBytes { get; init; }
    public long UpBytes { get; init; }
    public string SourceName { get; init; } = "No active adapter";
    public bool Connected { get; init; }

    /// <summary>
    /// How long the window actually was. Nominally one second, but a late tick
    /// or a resume from sleep stretches it, and the recorder needs to know: the
    /// rate stays honest because it is divided by this, while the byte delta
    /// covers the whole stretched window and must not be filed against a
    /// single second.
    /// </summary>
    public double ElapsedSeconds { get; init; } = 1.0;

    /// <summary>
    /// Stable identity of whatever was metered: an adapter id,
    /// <see cref="MeterSettings.AdapterAll"/> for the summed mode, or null when
    /// nothing was. <see cref="SourceName"/> is a label and changes when an
    /// adapter is renamed; this does not, so history keys on it.
    /// </summary>
    public string? SourceId { get; init; }

    public static readonly Reading Idle = new();
}

/// <summary>
/// Polls per-interface byte counters from the IP Helper API (see
/// <see cref="InterfaceTable"/>). Deltas are divided by the measured elapsed
/// time rather than the nominal interval, so a late tick (or a machine waking
/// from sleep) cannot inflate the reported speed.
/// </summary>
/// <remarks>
/// A window runs from BEFORE one read of the counters to AFTER the next, so it
/// is never shorter than the traffic it holds. Timed from one side only, a PC
/// that stalled between the clock and the counters had several seconds' bytes
/// divided by one: the likely cause of a 1.08 Gbps "second" in the middle of a
/// steady 188 Mbps. The read takes about 0.4 ms, so a normal window is
/// overstated by a twentieth of a percent.
/// </remarks>
public sealed class NetMonitor
{
    private sealed class Counter
    {
        public long Received;
        public long Sent;
        public double Activity;
    }

    private readonly Dictionary<string, Counter> _counters = new(StringComparer.Ordinal);
    private readonly Func<double> _clock;
    private readonly Func<List<InterfaceRow>> _read;
    private double _lastReadBegan;
    private bool _primed;
    private string? _autoPick;

    /// <summary>Each interface's place in .NET's list, which settles a tie between idle adapters.</summary>
    private Dictionary<string, int> _order = new(StringComparer.Ordinal);

    public NetMonitor()
    {
        var clock = Stopwatch.StartNew();
        _clock = () => clock.Elapsed.TotalSeconds;
        _read = InterfaceTable.Read;
    }

    /// <summary>For the tests: a clock and counters that can stall where a real PC does.</summary>
    internal NetMonitor(Func<double> clock, Func<List<InterfaceRow>> read)
    {
        _clock = clock;
        _read = read;
    }

    /// <summary>Physical, connected interfaces worth metering.</summary>
    public static List<AdapterInfo> ListAdapters()
    {
        try
        {
            return Candidates(NetworkInterface.GetAllNetworkInterfaces()).Select(n => new AdapterInfo(n.Id, n.Name, n.Description)).ToList();
        }
        catch (NetworkInformationException)
        {
            // A transient IP Helper failure: nothing to offer this time.
            return [];
        }
    }

    /// <summary>
    /// The interfaces worth metering: up, not loopback or a tunnel, not a WAN
    /// Miniport, and not a filter layer of another interface.
    /// </summary>
    /// <remarks>
    /// .NET (unlike the .NET Framework the C# meter ran on) lists every NDIS
    /// filter bound to an adapter as an interface of its own -
    /// "Wi-Fi-QoS Packet Scheduler-0000", "Wi-Fi-WFP Native MAC Layer
    /// LightWeight Filter-0000" - each mirroring the adapter's own counters.
    /// Left in, "auto" flipped between Wi-Fi and its filters and "all" counted
    /// every byte several times over (found on the first day of 0.1.0).
    /// </remarks>
    private static List<NetworkInterface> Candidates(NetworkInterface[] all)
    {
        var names = all.Select(n => n.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return all.Where(nic => IsCandidate(nic.NetworkInterfaceType, nic.OperationalStatus, nic.Name, nic.Description ?? "", names)).ToList();
    }

    private static bool IsCandidate(NetworkInterfaceType type, OperationalStatus status, string name, string description, IReadOnlySet<string> names)
    {
        if (type is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) return false;
        if (status != OperationalStatus.Up) return false;
        if (description.Contains("Pseudo-Interface", StringComparison.OrdinalIgnoreCase)
            || description.Contains("Loopback", StringComparison.OrdinalIgnoreCase)
            || description.StartsWith("WAN Miniport", StringComparison.OrdinalIgnoreCase)) return false;
        return !IsFilterLayer(name, names);
    }

    /// <summary>The same interfaces as <see cref="Candidates"/>, in the same order, with their counters.</summary>
    /// <remarks>
    /// While every adapter is idle, "auto" takes the FIRST, and .NET lists them
    /// in Windows' order of preference where the one-call table does not. So the
    /// slow list is still asked for its order, only when an adapter comes or goes.
    /// </remarks>
    private List<InterfaceRow> CandidateRows()
    {
        var all = _read();
        var names = all.Select(r => r.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var rows = all.Where(r => IsCandidate(r.Type, r.Status, r.Name, r.Description, names)).ToList();
        if (rows.Count != _counters.Count || rows.Any(r => !_counters.ContainsKey(r.Id)))
        {
            var order = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces()) order.TryAdd(nic.Id, order.Count);
            _order = order;
        }
        return rows.OrderBy(r => _order.GetValueOrDefault(r.Id, int.MaxValue)).ToList();
    }

    /// <summary>
    /// "&lt;adapter&gt;-&lt;filter&gt;-0000", where &lt;adapter&gt; is another interface's
    /// name: a filter driver's view of that adapter, not an adapter.
    /// </summary>
    internal static bool IsFilterLayer(string name, IReadOnlySet<string> names)
    {
        if (name.Length < 7 || name[^5] != '-' || !name[^4..].All(char.IsAsciiDigit)) return false;
        var body = name[..^5];
        for (var dash = body.IndexOf('-'); dash > 0; dash = body.IndexOf('-', dash + 1))
            if (names.Contains(body[..dash])) return true;
        return false;
    }

    /// <summary>
    /// Samples every candidate adapter and returns the traffic for the selection
    /// in <paramref name="adapterMode"/>: "auto", "all", or an adapter id.
    /// </summary>
    public Reading Sample(string adapterMode)
    {
        var began = _clock();
        List<InterfaceRow> nics;
        try
        {
            nics = CandidateRows();
        }
        catch (NetworkInformationException)
        {
            // The counters were not taken, so the next window still starts at the last ones.
            return Reading.Idle;
        }
        var elapsed = Math.Max(0.05, _clock() - _lastReadBegan);
        _lastReadBegan = began;

        var deltas = new Dictionary<string, (long Down, long Up)>(StringComparer.Ordinal);
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        string? bestId = null;
        var bestActivity = -1.0;

        foreach (var nic in nics)
        {
            var (received, sent) = (nic.Received, nic.Sent);
            var isNew = !_counters.TryGetValue(nic.Id, out var counter);
            if (counter is null)
            {
                counter = new Counter();
                _counters[nic.Id] = counter;
            }

            // A counter going backwards means the adapter or its driver reset;
            // skip that window instead of reporting a nonsense spike.
            var usable = _primed && !isNew;
            var down = usable && received >= counter.Received ? received - counter.Received : 0;
            var up = usable && sent >= counter.Sent ? sent - counter.Sent : 0;
            counter.Received = received;
            counter.Sent = sent;

            // Smoothed activity drives "auto": the busiest adapter wins, which keeps
            // idle VPN and virtual adapters from stealing the display.
            counter.Activity = counter.Activity * 0.7 + (down + up) * 0.3;
            if (counter.Activity > bestActivity)
            {
                bestActivity = counter.Activity;
                bestId = nic.Id;
            }

            deltas[nic.Id] = (down, up);
            names[nic.Id] = nic.Name;
        }

        foreach (var gone in _counters.Keys.Where(k => !deltas.ContainsKey(k)).ToList()) _counters.Remove(gone);
        _primed = true;

        long selectedDown = 0, selectedUp = 0;
        string? selectedName = null, selectedId = null;

        if (adapterMode == MeterSettings.AdapterAll)
        {
            foreach (var (d, u) in deltas.Values)
            {
                selectedDown += d;
                selectedUp += u;
            }
            if (deltas.Count > 0)
            {
                selectedName = $"All adapters ({deltas.Count})";
                selectedId = MeterSettings.AdapterAll;
            }
        }
        else
        {
            string? wanted;
            if (adapterMode == MeterSettings.AdapterAuto)
            {
                // Hold the previous pick while every adapter is idle, so the label stops flickering.
                if (bestActivity > 0 && bestId is not null) _autoPick = bestId;
                else if (_autoPick is null || !deltas.ContainsKey(_autoPick)) _autoPick = bestId;
                wanted = _autoPick;
            }
            else
            {
                wanted = adapterMode;
            }

            if (wanted is not null && deltas.TryGetValue(wanted, out var delta))
            {
                (selectedDown, selectedUp) = delta;
                selectedName = names[wanted];
                selectedId = wanted;
            }
        }

        return new Reading
        {
            DownBytes = selectedDown,
            UpBytes = selectedUp,
            DownBytesPerSecond = selectedDown / elapsed,
            UpBytesPerSecond = selectedUp / elapsed,
            ElapsedSeconds = elapsed,
            Connected = selectedName is not null,
            SourceName = selectedName ?? "No active adapter",
            SourceId = selectedId,
        };
    }
}
