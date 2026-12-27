using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace SpeedMeter.Core.Recording;

/// <summary>
/// The binary history format: written by <see cref="Recorder"/>, read by
/// <see cref="History.LogReader"/>. It is the C# meter's format byte for byte,
/// which is what lets this app carry on that meter's history:
/// </summary>
/// <remarks>
/// <code>
/// raw     raw/YYYY-MM-DD.bin   16 bytes   u32 unixSeconds, u32 down, u32 up, u16 elapsedMs, u8 adapter, u8 flags
/// minute  history/YYYY-MM.bin  40 bytes   u32 unixMinute, u64 down, u64 up, u32 maxDownBps, u32 maxUpBps,
///                                         u16 samples, u16 activeSamples, u8 adapter, u8 flags, 6 reserved
/// </code>
/// <para>Little-endian, stated rather than inherited from whatever runs the
/// writer. Records are fixed-width and append-only: readers seek, they do not
/// parse, and the CSV export and every query depend on that.</para>
/// <para>File names are LOCAL dates; the stamps inside are UTC.</para>
/// </remarks>
public static class LogFormat
{
    public const int RawRecordBytes = 16;
    public const int MinuteRecordBytes = 40;

    public const int FlagConnected = 1;
    public const int FlagGap = 2;
    public const int FlagAdapterChanged = 4;

    /// <summary>
    /// Minute records only: the meter started partway through this minute, so
    /// it holds fewer than 60 samples for a reason that says nothing about how
    /// well it is sampling. Without it a restart inside one minute is
    /// indistinguishable from dropped ticks.
    /// </summary>
    public const int FlagMeterStarted = 8;

    /// <summary>Adapter index 0 is reserved for "nothing was being metered".</summary>
    public const byte AdapterNone = 0;

    public const string AdapterTableName = "adapters.tsv";

    /// <summary>Speed-test results, one JSON object per line, beside the minute files.</summary>
    public const string SpeedTestsName = "speedtests.jsonl";

    public static string MinuteFileName(DateTime local) => local.ToString("yyyy-MM", CultureInfo.InvariantCulture) + ".bin";

    public static string RawFileName(DateTime local) => local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".bin";

    public static void WriteU16(Span<byte> b, int at, ushort v) => BinaryPrimitives.WriteUInt16LittleEndian(b[at..], v);
    public static void WriteU32(Span<byte> b, int at, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(b[at..], v);
    public static void WriteU64(Span<byte> b, int at, ulong v) => BinaryPrimitives.WriteUInt64LittleEndian(b[at..], v);
    public static ushort ReadU16(ReadOnlySpan<byte> b, int at) => BinaryPrimitives.ReadUInt16LittleEndian(b[at..]);
    public static uint ReadU32(ReadOnlySpan<byte> b, int at) => BinaryPrimitives.ReadUInt32LittleEndian(b[at..]);
    public static ulong ReadU64(ReadOnlySpan<byte> b, int at) => BinaryPrimitives.ReadUInt64LittleEndian(b[at..]);

    /// <summary>
    /// Reads a whole file while its writer may still be appending to it. A
    /// record half-written at the moment of the read is cut off by the caller
    /// (only whole records are read), never mis-parsed.
    /// </summary>
    public static byte[]? ReadShared(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var buffer = new byte[stream.Length];
            var read = 0;
            while (read < buffer.Length)
            {
                var n = stream.Read(buffer, read, buffer.Length - read);
                if (n == 0) break;
                read += n;
            }
            return read == buffer.Length ? buffer : buffer[..read];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Appends whole records, first mending a file whose last one was cut short
    /// (a crash or a full disk mid-write, a sync that stopped). Readers count
    /// fixed widths from the start of the file, so appending after a stump would
    /// make every later record in it read as nonsense.
    /// </summary>
    /// <remarks>
    /// The stump is moved to a file of the same name ending in <c>.torn</c>, not
    /// thrown away. A write that fails here is taken back for the same reason.
    /// </remarks>
    public static void AppendRecords(string path, ReadOnlySpan<byte> bytes, int recordBytes)
    {
        // Shared for reading only: nobody else can be writing the end this looks at.
        using var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read | FileShare.Delete);
        var torn = (int)(stream.Length % recordBytes);
        var end = stream.Length - torn;
        if (torn > 0)
        {
            var stump = new byte[torn];
            stream.Position = end;
            stream.ReadExactly(stump);
            using (var kept = new FileStream(path + ".torn", FileMode.Append, FileAccess.Write, FileShare.Read)) kept.Write(stump);
            stream.SetLength(end);
        }
        stream.Position = end;
        try
        {
            stream.Write(bytes);
            stream.Flush();
        }
        catch (IOException)
        {
            try
            {
                stream.SetLength(end);
            }
            catch (IOException)
            {
                // The next append mends it.
            }
            throw;
        }
    }

    /// <summary>
    /// Appends text to a file of lines, starting a new line first when the last
    /// one was cut short, so what is added is never glued to a fragment.
    /// </summary>
    public static void AppendLines(string path, string text)
    {
        using var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
        if (stream.Length > 0)
        {
            stream.Position = stream.Length - 1;
            if (stream.ReadByte() != '\n') text = "\n" + text;
        }
        stream.Position = stream.Length;
        // UTF-8 without a BOM, stated rather than defaulted: adapter names carry
        // whatever the user renamed them to.
        stream.Write(new UTF8Encoding(false).GetBytes(text));
    }
}

/// <summary>One row of adapters.tsv: the byte stored in every record, and what it stands for.</summary>
public sealed record AdapterRow(byte Index, string Id, string Name)
{
    public string Label => string.IsNullOrEmpty(Name) ? Id : Name;
}

/// <summary>
/// adapters.tsv, beside the minute files. It lives with the minutes rather than
/// the raw files: both record kinds reference it, and the raw folder's prune
/// must never be able to orphan the names of a history that goes back years.
/// </summary>
public static class AdapterTable
{
    /// <summary>Parses the table. Throws on I/O failure; what to do about that differs by caller.</summary>
    public static List<AdapterRow> Read(string folder)
    {
        var rows = new List<AdapterRow>();
        var path = Path.Combine(folder, LogFormat.AdapterTableName);
        if (!File.Exists(path)) return rows;
        foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var parts = line.Split('\t');
            if (parts.Length < 2) continue;
            if (!byte.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var index) || index == LogFormat.AdapterNone) continue;
            rows.Add(new AdapterRow(index, parts[1], parts.Length > 2 ? parts[2] : ""));
        }
        return rows;
    }

    public static Dictionary<byte, string> Labels(IEnumerable<AdapterRow> rows) => rows.GroupBy(r => r.Index).ToDictionary(g => g.Key, g => g.Last().Label);

    /// <summary>Index to a display name, or an empty map when the table cannot be read.</summary>
    public static Dictionary<byte, string> Names(string folder)
    {
        try
        {
            return Labels(Read(folder));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Without the table every number still reads; only labels degrade.
            return [];
        }
    }

    public static void Append(string folder, byte index, string id, string name)
    {
        var path = Path.Combine(folder, LogFormat.AdapterTableName);
        var fresh = !File.Exists(path);
        var row = $"{index.ToString(CultureInfo.InvariantCulture)}\t{id}\t{name.Replace('\t', ' ')}" + Environment.NewLine;
        LogFormat.AppendLines(path, fresh ? "# index\tid\tname — referenced by adapterIx in the .bin records" + Environment.NewLine + row : row);
    }

    /// <summary>
    /// The first index no row can have used, or <see cref="LogFormat.AdapterNone"/>
    /// when there is none left. Indices are handed out in order, one per row, so a
    /// damaged row still counts: its index is in the history even when it no
    /// longer reads.
    /// </summary>
    public static byte NextIndex(string folder)
    {
        var path = Path.Combine(folder, LogFormat.AdapterTableName);
        var lines = File.Exists(path) ? File.ReadAllLines(path, Encoding.UTF8).Count(l => l.Length > 0 && l[0] != '#') : 0;
        var next = Math.Max(lines, Read(folder).Select(r => (int)r.Index).DefaultIfEmpty(0).Max()) + 1;
        return next > byte.MaxValue ? LogFormat.AdapterNone : (byte)next;
    }
}
