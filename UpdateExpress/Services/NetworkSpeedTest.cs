using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.NetworkInformation;

namespace UpdateExpress.Services;

internal enum NetworkSpeedPhase
{
    Idle,
    IdlePing,
    Download,
    Upload,
    Done,
    Failed
}

/// <summary>Progress while a timed download/upload runs.</summary>
internal readonly record struct NetworkSpeedProgress(
    NetworkSpeedPhase Phase,
    double? LiveMbps,
    double? IdlePingMs,
    double? DownloadLatencyMs,
    double? UploadLatencyMs);

/// <summary>Final measured result of a Cloudflare-backed speed test.</summary>
internal sealed class NetworkSpeedResult
{
    public double? IdlePingMs { get; init; }
    public double? DownloadLatencyMs { get; init; }
    public double? UploadLatencyMs { get; init; }
    public double? DownloadMbps { get; init; }
    public double? UploadMbps { get; init; }
    public long BytesDownloaded { get; init; }
    public long BytesUploaded { get; init; }
    public string? Error { get; init; }
    public bool Succeeded =>
        DownloadMbps is > 0 && UploadMbps is > 0 && string.IsNullOrWhiteSpace(Error);
}

/// <summary>
/// Real ICMP ping + timed Cloudflare download (~10s) + timed Cloudflare upload (~10s).
/// Nonlinear gauge scale matches common speedtest dials (0–1000 Mbps).
/// </summary>
internal static class NetworkSpeedTest
{
    internal const string PingHost = "1.1.1.1";
    internal const string LatencyUrl = "https://www.cloudflare.com/cdn-cgi/trace";
    /// <summary>Large enough that a typical link does not finish before the timed window.</summary>
    internal const string DownloadUrl = "https://speed.cloudflare.com/__down?bytes=200000000";
    internal const string UploadUrl = "https://speed.cloudflare.com/__up";
    internal static readonly TimeSpan PhaseDuration = TimeSpan.FromSeconds(10);

    /// <summary>Nonlinear dial marks (Mbps), evenly spaced along the arc.</summary>
    internal static readonly double[] ScaleMarks = [0, 5, 10, 50, 100, 250, 500, 750, 1000];

    /// <summary>Arc start (7 o'clock) → end (5 o'clock), degrees with 0° = east, 90° = north.</summary>
    internal const double ArcStartDegrees = 225;
    internal const double ArcSweepDegrees = 270;

    /// <summary>Legacy band colors kept for accents / activity heuristics.</summary>
    internal static string ColorForMbps(double mbps)
    {
        if (mbps < 25) return "#8B0000";
        if (mbps < 51) return "#E53935";
        if (mbps < 76) return "#C9A227";
        if (mbps < 100) return "#FDD835";
        if (mbps <= 190) return "#81C784";
        return "#1B5E20";
    }

    /// <summary>0..1 position on the nonlinear dial.</summary>
    internal static double MbpsToScaleT(double mbps)
    {
        if (mbps <= 0) return 0;
        if (mbps >= ScaleMarks[^1]) return 1;
        for (int i = 0; i < ScaleMarks.Length - 1; i++)
        {
            double a = ScaleMarks[i];
            double b = ScaleMarks[i + 1];
            if (mbps <= b)
            {
                double local = (mbps - a) / (b - a);
                return (i + local) / (ScaleMarks.Length - 1);
            }
        }
        return 1;
    }

    /// <summary>Needle / fill angle for Mbps on the 270° arc.</summary>
    internal static double NeedleAngleDegrees(double mbps)
    {
        double t = Math.Clamp(MbpsToScaleT(mbps), 0, 1);
        return ArcStartDegrees - (t * ArcSweepDegrees);
    }

    /// <summary>1–5 activity suitability from measured speeds and idle ping.</summary>
    internal static int ActivityRating(string activity, double? downloadMbps, double? uploadMbps, double? idlePingMs)
    {
        double down = downloadMbps ?? 0;
        double up = uploadMbps ?? 0;
        double ping = idlePingMs ?? 999;
        return activity switch
        {
            "browsing" => Score(down >= 25 && ping <= 80 ? 5 : down >= 10 && ping <= 120 ? 4 : down >= 5 && ping <= 180 ? 3 : down >= 2 ? 2 : 1),
            "gaming" => Score(ping <= 30 && down >= 10 ? 5 : ping <= 50 && down >= 5 ? 4 : ping <= 80 && down >= 3 ? 3 : ping <= 120 ? 2 : 1),
            "streaming" => Score(down >= 50 ? 5 : down >= 25 ? 4 : down >= 10 ? 3 : down >= 5 ? 2 : 1),
            "video" => Score(down >= 10 && up >= 5 && ping <= 80 ? 5 : down >= 5 && up >= 3 && ping <= 120 ? 4 : down >= 3 && up >= 1.5 && ping <= 180 ? 3 : down >= 1.5 && up >= 1 ? 2 : 1),
            _ => 1
        };

        static int Score(int value) => Math.Clamp(value, 1, 5);
    }

    internal static async Task<NetworkSpeedResult> RunAsync(
        IProgress<NetworkSpeedProgress>? progress,
        CancellationToken cancellationToken)
    {
        double? idlePing = null;
        double? downLat = null;
        double? upLat = null;
        double? downMbps = null;
        double? upMbps = null;
        long downBytes = 0;
        long upBytes = 0;

        try
        {
            progress?.Report(new(NetworkSpeedPhase.IdlePing, null, null, null, null));
            idlePing = await MeasurePingAsync(cancellationToken).ConfigureAwait(false);
            progress?.Report(new(NetworkSpeedPhase.IdlePing, null, idlePing, null, null));

            progress?.Report(new(NetworkSpeedPhase.Download, 0, idlePing, null, null));
            double liveDown = 0;
            var down = await MeasureTimedDownloadAsync(
                PhaseDuration,
                mbps =>
                {
                    liveDown = mbps;
                    progress?.Report(new(NetworkSpeedPhase.Download, liveDown, idlePing, downLat, null));
                },
                lat =>
                {
                    downLat = lat;
                    progress?.Report(new(NetworkSpeedPhase.Download, liveDown, idlePing, downLat, null));
                },
                cancellationToken).ConfigureAwait(false);
            downMbps = down.Mbps;
            downBytes = down.Bytes;
            downLat ??= down.LatencyMs;
            progress?.Report(new(NetworkSpeedPhase.Download, downMbps, idlePing, downLat, null));

            progress?.Report(new(NetworkSpeedPhase.Upload, 0, idlePing, downLat, null));
            double liveUp = 0;
            var up = await MeasureTimedUploadAsync(
                PhaseDuration,
                mbps =>
                {
                    liveUp = mbps;
                    progress?.Report(new(NetworkSpeedPhase.Upload, liveUp, idlePing, downLat, upLat));
                },
                lat =>
                {
                    upLat = lat;
                    progress?.Report(new(NetworkSpeedPhase.Upload, liveUp, idlePing, downLat, upLat));
                },
                cancellationToken).ConfigureAwait(false);
            upMbps = up.Mbps;
            upBytes = up.Bytes;
            upLat ??= up.LatencyMs;

            return new NetworkSpeedResult
            {
                IdlePingMs = idlePing,
                DownloadLatencyMs = downLat,
                UploadLatencyMs = upLat,
                DownloadMbps = downMbps,
                UploadMbps = upMbps,
                BytesDownloaded = downBytes,
                BytesUploaded = upBytes
            };
        }
        catch (OperationCanceledException)
        {
            return new NetworkSpeedResult
            {
                IdlePingMs = idlePing,
                DownloadLatencyMs = downLat,
                UploadLatencyMs = upLat,
                DownloadMbps = downMbps,
                UploadMbps = upMbps,
                BytesDownloaded = downBytes,
                BytesUploaded = upBytes,
                Error = "Cancelled"
            };
        }
        catch (Exception ex)
        {
            return new NetworkSpeedResult
            {
                IdlePingMs = idlePing,
                DownloadLatencyMs = downLat,
                UploadLatencyMs = upLat,
                DownloadMbps = downMbps,
                UploadMbps = upMbps,
                BytesDownloaded = downBytes,
                BytesUploaded = upBytes,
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
                await Task.Delay(60, cancellationToken).ConfigureAwait(false);
            }
            return samples.Count == 0 ? null : samples.Average();
        }
        catch
        {
            return null;
        }
    }

    private static async Task<(double Mbps, long Bytes, double? LatencyMs)> MeasureTimedDownloadAsync(
        TimeSpan duration,
        Action<double> onLiveMbps,
        Action<double> onLatency,
        CancellationToken cancellationToken)
    {
        using var client = CreateClient(TimeSpan.FromSeconds(45));
        var swHeaders = Stopwatch.StartNew();
        using var response = await client.GetAsync(
            DownloadUrl,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);
        swHeaders.Stop();
        response.EnsureSuccessStatusCode();
        onLatency(swHeaders.Elapsed.TotalMilliseconds);

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var buffer = new byte[128 * 1024];
        long total = 0;
        var sw = Stopwatch.StartNew();
        long lastReport = 0;
        while (sw.Elapsed < duration)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken).ConfigureAwait(false);
            if (read <= 0) break;
            total += read;
            if (sw.ElapsedTicks - lastReport > Stopwatch.Frequency / 5)
            {
                lastReport = sw.ElapsedTicks;
                double seconds = Math.Max(sw.Elapsed.TotalSeconds, 0.05);
                onLiveMbps(total * 8.0 / seconds / 1_000_000.0);
            }
        }
        sw.Stop();
        double elapsed = Math.Max(sw.Elapsed.TotalSeconds, 0.05);
        return (total * 8.0 / elapsed / 1_000_000.0, total, swHeaders.Elapsed.TotalMilliseconds);
    }

    private static async Task<(double Mbps, long Bytes, double? LatencyMs)> MeasureTimedUploadAsync(
        TimeSpan duration,
        Action<double> onLiveMbps,
        Action<double> onLatency,
        CancellationToken cancellationToken)
    {
        using var client = CreateClient(TimeSpan.FromSeconds(45));
        // Pre-generate a reusable chunk; Cloudflare __up accepts arbitrary POST bodies.
        var chunk = new byte[256 * 1024];
        Random.Shared.NextBytes(chunk);

        var content = new TimedUploadContent(chunk, duration, onLiveMbps, cancellationToken);
        var swHeaders = Stopwatch.StartNew();
        using var request = new HttpRequestMessage(HttpMethod.Post, UploadUrl) { Content = content };
        using var response = await client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);
        swHeaders.Stop();
        // Cloudflare may return 200 even mid-stream; treat transport success as enough.
        if (!response.IsSuccessStatusCode && (int)response.StatusCode is not (>= 200 and < 500))
            response.EnsureSuccessStatusCode();
        onLatency(swHeaders.Elapsed.TotalMilliseconds);

        // Ensure the content finished producing (or was cancelled by duration).
        await content.Completion.ConfigureAwait(false);
        double elapsed = Math.Max(content.ElapsedSeconds, 0.05);
        return (content.BytesSent * 8.0 / elapsed / 1_000_000.0, content.BytesSent, swHeaders.Elapsed.TotalMilliseconds);
    }

    private static HttpClient CreateClient(TimeSpan timeout)
    {
        var client = new HttpClient { Timeout = timeout };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("UpdateExpress/" + ProductVersion.Display);
        client.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue { NoCache = true, NoStore = true };
        return client;
    }

    /// <summary>Streams random chunks for a fixed duration so upload Mbps is a true timed measurement.</summary>
    private sealed class TimedUploadContent : HttpContent
    {
        private readonly byte[] _chunk;
        private readonly TimeSpan _duration;
        private readonly Action<double> _onLiveMbps;
        private readonly CancellationToken _external;
        private readonly TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private long _bytes;
        private double _elapsed = 0.05;

        public TimedUploadContent(byte[] chunk, TimeSpan duration, Action<double> onLiveMbps, CancellationToken external)
        {
            _chunk = chunk;
            _duration = duration;
            _onLiveMbps = onLiveMbps;
            _external = external;
            Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        }

        public long BytesSent => Interlocked.Read(ref _bytes);
        public double ElapsedSeconds => _elapsed;
        public Task Completion => _done.Task;

        protected override async Task SerializeToStreamAsync(Stream stream, System.Net.TransportContext? context)
        {
            var sw = Stopwatch.StartNew();
            long lastReport = 0;
            try
            {
                while (sw.Elapsed < _duration)
                {
                    _external.ThrowIfCancellationRequested();
                    await stream.WriteAsync(_chunk.AsMemory(0, _chunk.Length), _external).ConfigureAwait(false);
                    Interlocked.Add(ref _bytes, _chunk.Length);
                    if (sw.ElapsedTicks - lastReport > Stopwatch.Frequency / 5)
                    {
                        lastReport = sw.ElapsedTicks;
                        double seconds = Math.Max(sw.Elapsed.TotalSeconds, 0.05);
                        _onLiveMbps(Interlocked.Read(ref _bytes) * 8.0 / seconds / 1_000_000.0);
                    }
                }
                await stream.FlushAsync(_external).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!_external.IsCancellationRequested)
            {
                // Duration window ended via linked cancel — treat as success.
            }
            finally
            {
                _elapsed = Math.Max(sw.Elapsed.TotalSeconds, 0.05);
                _done.TrySetResult();
            }
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false; // chunked / unknown length
        }
    }
}
