using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Net.Http;

namespace UpdateExpress.Services;

/// <summary>Result of a real ICMP + HTTP latency + download throughput measurement.</summary>
internal sealed class NetworkSpeedResult
{
    public double? PingMs { get; init; }
    public double? LatencyMs { get; init; }
    public double? DownloadMbps { get; init; }
    public long BytesDownloaded { get; init; }
    public string? Error { get; init; }
    public bool Succeeded => DownloadMbps is > 0 && string.IsNullOrWhiteSpace(Error);
}

/// <summary>
/// Measures ping (ICMP), HTTP latency, and download Mbps against public Cloudflare endpoints.
/// Progress reports a live Mbps estimate while the download runs.
/// </summary>
internal static class NetworkSpeedTest
{
    internal const string PingHost = "1.1.1.1";
    internal const string LatencyUrl = "https://www.cloudflare.com/cdn-cgi/trace";
    /// <summary>25 MiB payload from Cloudflare's speed endpoint.</summary>
    internal const string DownloadUrl = "https://speed.cloudflare.com/__down?bytes=26214400";
    internal const int DownloadBytes = 26_214_400;

    /// <summary>Mbps → speedometer band color (matches the on-screen legend).</summary>
    internal static string ColorForMbps(double mbps)
    {
        if (mbps < 25) return "#8B0000";      // dark red
        if (mbps < 51) return "#E53935";      // red (26–50)
        if (mbps < 76) return "#C9A227";      // dark yellow (51–75)
        if (mbps < 100) return "#FDD835";     // yellow (76–99)
        if (mbps <= 190) return "#81C784";    // light green (100–190)
        return "#1B5E20";                     // dark green (>190)
    }

    /// <summary>Map Mbps to needle angle on a 0–250 dial spanning 180° (π left → 0 right).</summary>
    internal static double NeedleAngleDegrees(double mbps, double dialMaxMbps = 250)
    {
        double t = Math.Clamp(mbps / dialMaxMbps, 0, 1);
        return 180.0 - (t * 180.0);
    }

    internal static async Task<NetworkSpeedResult> RunAsync(
        IProgress<(string Stage, double? LiveMbps)>? progress,
        CancellationToken cancellationToken)
    {
        progress?.Report(("Ping…", null));
        double? pingMs = await MeasurePingAsync(cancellationToken).ConfigureAwait(false);

        progress?.Report(("Latency…", null));
        double? latencyMs = await MeasureHttpLatencyAsync(cancellationToken).ConfigureAwait(false);

        progress?.Report(("Download…", 0));
        try
        {
            var (mbps, bytes) = await MeasureDownloadMbpsAsync(progress, cancellationToken).ConfigureAwait(false);
            return new NetworkSpeedResult
            {
                PingMs = pingMs,
                LatencyMs = latencyMs,
                DownloadMbps = mbps,
                BytesDownloaded = bytes
            };
        }
        catch (OperationCanceledException)
        {
            return new NetworkSpeedResult
            {
                PingMs = pingMs,
                LatencyMs = latencyMs,
                Error = "Cancelled"
            };
        }
        catch (Exception ex)
        {
            return new NetworkSpeedResult
            {
                PingMs = pingMs,
                LatencyMs = latencyMs,
                Error = ex.Message
            };
        }
    }

    private static async Task<double?> MeasurePingAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var ping = new Ping();
            var samples = new List<long>(4);
            for (int i = 0; i < 4; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var reply = await ping.SendPingAsync(PingHost, 3000).WaitAsync(cancellationToken).ConfigureAwait(false);
                if (reply.Status == IPStatus.Success)
                    samples.Add(reply.RoundtripTime);
                await Task.Delay(80, cancellationToken).ConfigureAwait(false);
            }
            if (samples.Count == 0) return null;
            return samples.Average();
        }
        catch
        {
            return null;
        }
    }

    private static async Task<double?> MeasureHttpLatencyAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var client = CreateClient(TimeSpan.FromSeconds(12));
            var samples = new List<double>(3);
            for (int i = 0; i < 3; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var sw = Stopwatch.StartNew();
                using var response = await client.GetAsync(
                    LatencyUrl,
                    HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken).ConfigureAwait(false);
                sw.Stop();
                _ = response.EnsureSuccessStatusCode();
                samples.Add(sw.Elapsed.TotalMilliseconds);
                await Task.Delay(40, cancellationToken).ConfigureAwait(false);
            }
            return samples.Average();
        }
        catch
        {
            return null;
        }
    }

    private static async Task<(double Mbps, long Bytes)> MeasureDownloadMbpsAsync(
        IProgress<(string Stage, double? LiveMbps)>? progress,
        CancellationToken cancellationToken)
    {
        using var client = CreateClient(TimeSpan.FromMinutes(3));
        using var response = await client.GetAsync(
            DownloadUrl,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var buffer = new byte[64 * 1024];
        long total = 0;
        var sw = Stopwatch.StartNew();
        long lastReportTicks = 0;
        while (true)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken).ConfigureAwait(false);
            if (read <= 0) break;
            total += read;
            if (sw.ElapsedTicks - lastReportTicks > Stopwatch.Frequency / 4) // ~4 Hz
            {
                lastReportTicks = sw.ElapsedTicks;
                double seconds = Math.Max(sw.Elapsed.TotalSeconds, 0.001);
                double live = total * 8.0 / seconds / 1_000_000.0;
                progress?.Report(("Download…", live));
            }
        }
        sw.Stop();
        double elapsed = Math.Max(sw.Elapsed.TotalSeconds, 0.001);
        double mbps = total * 8.0 / elapsed / 1_000_000.0;
        return (mbps, total);
    }

    private static HttpClient CreateClient(TimeSpan timeout)
    {
        var client = new HttpClient { Timeout = timeout };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("UpdateExpress/" + ProductVersion.Display);
        client.DefaultRequestHeaders.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue { NoCache = true, NoStore = true };
        return client;
    }
}
