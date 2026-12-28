namespace SpeedMeter.Core.SpeedTest;

/// <summary>
/// A server a test can run against, and how it is asked. Cloudflare's answers
/// from whichever of its sites is nearest; the others are LibreSpeed servers,
/// each in one place, for what the line gets to somewhere far away.
/// </summary>
/// <remarks>
/// A short fixed list rather than LibreSpeed's own, fetched: choosing a server
/// must send nothing, and a list that changes by itself would let a run go
/// somewhere the reader never picked. Checked with real transfers 2026-12-28.
/// </remarks>
public sealed record TestServer(string Id, string Label, string Place, string RunBy, string Host, string? Backend)
{
    private const long MB = 1024 * 1024;

    public static readonly TestServer Nearest = new("nearest", "Nearest", "the nearest Cloudflare datacentre", "Cloudflare", "speed.cloudflare.com", null);

    /// <summary>The nearest, then the far ones from the closest to the farthest.</summary>
    public static readonly TestServer[] All =
    [
        Nearest,
        new("tokyo", "Tokyo", "Tokyo, Japan", "A573", "librespeed.a573.net", "https://librespeed.a573.net/backend"),
        new("frankfurt", "Frankfurt", "Frankfurt, Germany", "Clouvider", "fra.speedtest.clouvider.net", "https://fra.speedtest.clouvider.net/backend"),
        new("london", "London", "London, England", "Clouvider", "lon.speedtest.clouvider.net", "https://lon.speedtest.clouvider.net/backend"),
        new("new-york", "New York", "New York, United States", "Clouvider", "nyc.speedtest.clouvider.net", "https://nyc.speedtest.clouvider.net/backend"),
        new("los-angeles", "Los Angeles", "Los Angeles, United States", "Clouvider", "la.speedtest.clouvider.net", "https://la.speedtest.clouvider.net/backend"),
    ];

    /// <summary>The server of that id, or the nearest: a choice this version does not have is not an error.</summary>
    public static TestServer Of(string? id) => All.FirstOrDefault(s => s.Id == id) ?? Nearest;

    public bool IsNearest => Backend is null;

    /// <summary>
    /// The page a transfer belongs to. Cloudflare refuses a large download
    /// (403) without its own, which a browser on it always sends.
    /// </summary>
    public Uri Page => new($"https://{Host}/");

    /// <summary>
    /// The most one upload request carries. A LibreSpeed server is somebody's
    /// web server with a limit on what it takes in: Clouvider's answer 413
    /// to 5 MB and accept 4 (measured 2026-12-28).
    /// </summary>
    public long UploadPiece => IsNearest ? long.MaxValue : 4 * MB;

    /// <summary>
    /// Upload connections when parallel. A far server is sent small pieces, and
    /// each waits a round trip for its answer; more at once keep the line full.
    /// </summary>
    public int UploadStreams(Profile profile) => IsNearest ? profile.UpStreams : profile.Streams;

    private static string Fresh => Random.Shared.NextDouble().ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>An empty answer, for timing a round trip.</summary>
    public string ProbeUrl => IsNearest ? $"https://{Host}/__down?bytes=0&r={Fresh}" : $"{Backend}/empty.php?r={Fresh}";

    /// <summary>At least <paramref name="bytes"/>: LibreSpeed sends whole megabytes, and the reader stops at what it asked for.</summary>
    public string DownloadUrl(long bytes) => IsNearest
        ? $"https://{Host}/__down?bytes={bytes}&r={Fresh}"
        : $"{Backend}/garbage.php?ckSize={Math.Max(1, (bytes + MB - 1) / MB)}&r={Fresh}";

    public string UploadUrl => IsNearest ? $"https://{Host}/__up?r={Fresh}" : $"{Backend}/empty.php?r={Fresh}";
}
