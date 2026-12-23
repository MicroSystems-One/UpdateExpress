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

/// <summary>One ICMP sample taken while download or upload is in flight.</summary>
internal readonly record struct LoadedPingSample(bool Success, double? RoundtripMs);

/// <summary>
/// Collects loaded ICMP samples only while a body transfer is active.
/// Starting a new transfer discards samples from a previous failed attempt.
/// </summary>
internal sealed class LoadedPingSession
{
    private readonly object _sync = new();
    private readonly List<LoadedPingSample> _samples = new();
    private TaskCompletionSource _pulse = NewPulse();
    private int _generation;
    private bool _active;

    public bool IsActive
    {
        get { lock (_sync) return _active; }
    }

    public int Generation
    {
        get { lock (_sync) return _generation; }
    }

    public IReadOnlyList<LoadedPingSample> Samples
    {
        get { lock (_sync) return _samples.ToArray(); }
    }

    public void BeginTransfer()
    {
        lock (_sync)
        {
            _samples.Clear();
            _generation++;
            _active = true;
            Pulse_NoLock();
        }
    }

    public void EndTransfer()
    {
        lock (_sync)
        {
            if (!_active) return;
            _active = false;
            Pulse_NoLock();
        }
    }

    /// <summary>
    /// Keep a sample only while this transfer generation is active.
    /// Samples from idle waits, a finished body, or a previous failed attempt are ignored.
    /// </summary>
    public void Record(int generation, LoadedPingSample sample)
    {
        lock (_sync)
        {
            if (!_active || generation <= 0 || generation != _generation) return;
            _samples.Add(sample);
        }
    }

    public Task WaitForChangeAsync(CancellationToken cancellationToken)
    {
        lock (_sync)
            return _pulse.Task.WaitAsync(cancellationToken);
    }

    public double? MedianMs()
    {
        lock (_sync)
            return NetworkSpeedTest.MedianLoadedPingMs(_samples);
    }

    private void Pulse_NoLock()
    {
        var previous = _pulse;
        _pulse = NewPulse();
        previous.TrySetResult();
    }

    private static TaskCompletionSource NewPulse() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);
}

/// <summary>Final measured result of a Cloudflare-backed speed test.</summary>
internal sealed class NetworkSpeedResult
{
    public double? IdlePingMs { get; init; }
    /// <summary>Median successful ICMP round trip to <see cref="NetworkSpeedTest.PingHost"/> during download.</summary>
    public double? DownloadLatencyMs { get; init; }
    /// <summary>Median successful ICMP round trip to <see cref="NetworkSpeedTest.PingHost"/> during upload.</summary>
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
/// Real ICMP ping + timed download (~10s) + timed upload (~10s).
/// Idle ping is ICMP to <see cref="PingHost"/>. Download and upload latency are
/// the median of successful ICMP replies to that host while the transfer runs.
/// Prefers Cloudflare speed endpoints with browser-like headers; falls back to public mirrors.
/// Nonlinear gauge scale 0–1000 Mbps with legacy color-band semantics.
/// </summary>
internal static class NetworkSpeedTest
{
    internal const string PingHost = "1.1.1.1";
    internal const string LatencyUrl = "https://www.cloudflare.com/cdn-cgi/trace";

    /// <summary>Same timeout and interval the stability test uses under load.</summary>
    internal const int LoadedPingTimeoutMs = 1000;
    internal static readonly TimeSpan LoadedPingInterval = TimeSpan.FromMilliseconds(200);

    /// <summary>Cloudflare rejects non-browser UAs with 403 on large __down payloads.</summary>
    internal const string BrowserUserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    /// <summary>Tried in order until a timed download succeeds.</summary>
    internal static readonly string[] DownloadUrls =
    [
        "https://speed.cloudflare.com/__down?bytes=250000000",
        "https://speed.cloudflare.com/__down?bytes=100000000&measId=0",
        "https://ash-speed.hetzner.com/100MB.bin",
        "https://proof.ovh.net/files/100Mb.dat"
    ];

    /// <summary>Tried in order until a timed upload succeeds.</summary>
    internal static readonly string[] UploadUrls =
    [
        "https://speed.cloudflare.com/__up"
    ];

    internal static readonly TimeSpan PhaseDuration = TimeSpan.FromSeconds(10);

    /// <summary>Nonlinear dial marks (Mbps), evenly spaced along the arc.</summary>
    internal static readonly double[] ScaleMarks = [0, 5, 10, 50, 100, 250, 500, 750, 1000];

    /// <summary>Visible gauge labels. Needle mapping still uses <see cref="ScaleMarks"/>.</summary>
    internal static readonly double[] GaugeLabelMarks = [0, 100, 250, 500, 750, 1000];

    /// <summary>Full-arc color bands (Mbps range → hex). Edges use the same thresholds as ColorForMbps.</summary>
    internal static readonly (double FromMbps, double ToMbps, string Hex)[] ColorBands =
    [
        (0, 25, "#8B0000"),
        (25, 50, "#E53935"),
        (50, 75, "#C9A227"),
        (75, 100, "#FDD835"),
        (100, 190, "#81C784"),
        (190, 1000, "#1B5E20")
    ];

    /// <summary>Arc start (7 o'clock) → end (5 o'clock), degrees with 0° = east, 90° = north.</summary>
    internal const double ArcStartDegrees = 225;
    internal const double ArcSweepDegrees = 270;

    /// <summary>Legacy band colors for needle / readout accents.</summary>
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

    /// <summary>Neutral before a result; otherwise good, limited, or poor from the 1–5 rating.</summary>
    internal static ActivitySuitability SuitabilityFromRating(int rating) =>
        rating <= 0 ? ActivitySuitability.Neutral
        : rating >= 4 ? ActivitySuitability.Good
        : rating >= 3 ? ActivitySuitability.Limited
        : ActivitySuitability.Poor;

    /// <summary>
    /// Icon and filled-dot color for an activity. Light and dark palettes keep
    /// green / amber / red readable on the speed-test canvas.
    /// </summary>
    internal static string ActivityColorHex(ActivitySuitability suitability, bool dark) => suitability switch
    {
        ActivitySuitability.Good => dark ? "#66BB6A" : "#107C41",
        ActivitySuitability.Limited => dark ? "#FFB74D" : "#CA5010",
        ActivitySuitability.Poor => dark ? "#EF5350" : "#C42B1C",
        _ => dark ? "#8B97A5" : "#616161"
    };

    internal static string ActivityColorHex(int rating, bool dark) =>
        ActivityColorHex(SuitabilityFromRating(rating), dark);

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
            var downLoaded = await MeasureLoadedAsync(
                (ct, session) => MeasureTimedDownloadAsync(
                    PhaseDuration,
                    mbps =>
                    {
                        liveDown = mbps;
                        progress?.Report(new(NetworkSpeedPhase.Download, liveDown, idlePing, downLat, null));
                    },
                    _ => { },
                    ct,
                    session),
                cancellationToken).ConfigureAwait(false);
            var down = downLoaded.Load;
            downMbps = down.Mbps;
            downBytes = down.Bytes;
            downLat = downLoaded.LatencyMs;
            progress?.Report(new(NetworkSpeedPhase.Download, downMbps, idlePing, downLat, null));

            // Keep the gauge live into upload — report a starting tick, then stream live Mbps.
            progress?.Report(new(NetworkSpeedPhase.Upload, 0, idlePing, downLat, null));
            double liveUp = 0;
            var upLoaded = await MeasureLoadedAsync(
                (ct, session) => MeasureTimedUploadAsync(
                    PhaseDuration,
                    mbps =>
                    {
                        liveUp = mbps;
                        progress?.Report(new(NetworkSpeedPhase.Upload, liveUp, idlePing, downLat, upLat));
                    },
                    _ => { },
                    ct,
                    session),
                cancellationToken).ConfigureAwait(false);
            var up = upLoaded.Load;
            upMbps = up.Mbps;
            upBytes = up.Bytes;
            upLat = upLoaded.LatencyMs;
            progress?.Report(new(NetworkSpeedPhase.Upload, upMbps, idlePing, downLat, upLat));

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

    /// <summary>One ICMP sample to <see cref="PingHost"/>. Shared with the stability test.</summary>
    internal static async Task<(bool Success, long RoundtripMs)> SendPingAsync(
        Ping ping,
        int timeoutMs,
        CancellationToken cancellationToken)
    {
        var reply = await ping.SendPingAsync(PingHost, timeoutMs).WaitAsync(cancellationToken).ConfigureAwait(false);
        return (reply.Status == IPStatus.Success, reply.RoundtripTime);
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
                var sample = await SendPingAsync(ping, 3000, cancellationToken).ConfigureAwait(false);
                if (sample.Success)
                    samples.Add(sample.RoundtripMs);
                await Task.Delay(60, cancellationToken).ConfigureAwait(false);
            }
            return samples.Count == 0 ? null : samples.Average();
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Median of successful ICMP round trips. Failed or timed-out samples are omitted,
    /// so a timeout cannot appear as a huge latency number.
    /// </summary>
    internal static double? MedianLoadedPingMs(IReadOnlyList<LoadedPingSample> samples)
    {
        var rtts = new List<double>();
        foreach (var sample in samples)
        {
            if (!sample.Success || sample.RoundtripMs is not double rtt) continue;
            rtts.Add(rtt);
        }
        return Median(rtts);
    }

    /// <summary>Same median interpolation the stability test uses.</summary>
    internal static double? Median(IReadOnlyList<double> values)
    {
        if (values.Count == 0) return null;
        var sorted = values.OrderBy(v => v).ToArray();
        if (sorted.Length == 1) return sorted[0];
        double rank = 0.5 * (sorted.Length - 1);
        int low = (int)Math.Floor(rank);
        int high = (int)Math.Ceiling(rank);
        if (low == high) return sorted[low];
        double weight = rank - low;
        return sorted[low] + ((sorted[high] - sorted[low]) * weight);
    }

    /// <summary>
    /// Runs a timed download or upload and pings <see cref="PingHost"/> only while the
    /// successful body transfer is active. Connection wait, endpoint fallback, and the
    /// wait for upload response headers are excluded. Failed pings stay out of the median.
    /// Shared with the combined internet test so speed and stability use the same samples.
    /// </summary>
    internal static async Task<(
        (double Mbps, long Bytes, double? LatencyMs) Load,
        double? LatencyMs,
        IReadOnlyList<LoadedPingSample> Samples)> MeasureLoadedAsync(
        Func<CancellationToken, LoadedPingSession, Task<(double Mbps, long Bytes, double? LatencyMs)>> startLoad,
        CancellationToken cancellationToken,
        Action<IReadOnlyList<LoadedPingSample>>? onSamples = null)
    {
        using var loadCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var session = new LoadedPingSession();
        var loadTask = startLoad(loadCts.Token, session);
        using var ping = new Ping();
        try
        {
            while (!loadTask.IsCompleted)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!session.IsActive)
                {
                    var change = session.WaitForChangeAsync(cancellationToken);
                    var idleWait = await Task.WhenAny(loadTask, change).ConfigureAwait(false);
                    if (idleWait == loadTask) break;
                    await change.ConfigureAwait(false);
                    continue;
                }

                int generation = session.Generation;
                var sample = await SampleLoadedPingAsync(ping, cancellationToken).ConfigureAwait(false);
                session.Record(generation, sample);
                onSamples?.Invoke(session.Samples);

                if (loadTask.IsCompleted)
                    break;
                if (!session.IsActive)
                    continue;

                var delay = Task.Delay(LoadedPingInterval, cancellationToken);
                var transferEnded = session.WaitForChangeAsync(cancellationToken);
                var finished = await Task.WhenAny(loadTask, delay, transferEnded).ConfigureAwait(false);
                if (finished == loadTask) break;
                if (finished == transferEnded)
                {
                    await transferEnded.ConfigureAwait(false);
                    continue;
                }
                await delay.ConfigureAwait(false);
            }

            var load = await loadTask.ConfigureAwait(false);
            return (load, session.MedianMs(), session.Samples);
        }
        catch
        {
            loadCts.Cancel();
            try { await loadTask.ConfigureAwait(false); } catch { /* load error is rethrown below if the ping loop succeeded */ }
            throw;
        }
    }

    private static async Task<LoadedPingSample> SampleLoadedPingAsync(
        Ping ping,
        CancellationToken cancellationToken)
    {
        try
        {
            var sample = await SendPingAsync(ping, LoadedPingTimeoutMs, cancellationToken).ConfigureAwait(false);
            return sample.Success
                ? new LoadedPingSample(true, sample.RoundtripMs)
                : new LoadedPingSample(false, null);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return new LoadedPingSample(false, null);
        }
    }

    internal static async Task<(double Mbps, long Bytes, double? LatencyMs)> MeasureTimedDownloadAsync(
        TimeSpan duration,
        Action<double> onLiveMbps,
        Action<double> onLatency,
        CancellationToken cancellationToken,
        LoadedPingSession? loadedPing = null,
        bool continueUntilDuration = false)
    {
        Exception? last = null;
        foreach (string url in DownloadUrls)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                return await DownloadOnceAsync(url, duration, onLiveMbps, onLatency, cancellationToken, loadedPing, continueUntilDuration)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                last = ex;
            }
        }

        throw last ?? new InvalidOperationException("Download failed.");
    }

    private static async Task<(double Mbps, long Bytes, double? LatencyMs)> DownloadOnceAsync(
        string url,
        TimeSpan duration,
        Action<double> onLiveMbps,
        Action<double> onLatency,
        CancellationToken cancellationToken,
        LoadedPingSession? loadedPing,
        bool continueUntilDuration)
    {
        using var client = CreateClient(TimeSpan.FromSeconds(45));
        var first = await OpenDownloadAsync(client, url, cancellationToken).ConfigureAwait(false);
        onLatency(first.LatencyMs);
        var extra = new List<OpenedDownload>();

        loadedPing?.BeginTransfer();
        try
        {
            var bodyClock = Stopwatch.StartNew();
            long total = await ReadDownloadBodyAsync(
                first.Stream,
                continueUntilDuration
                    ? async ct =>
                    {
                        var opened = await OpenDownloadAsync(client, url, ct).ConfigureAwait(false);
                        extra.Add(opened);
                        return opened.Stream;
                    }
                    : null,
                duration,
                onLiveMbps,
                cancellationToken).ConfigureAwait(false);
            bodyClock.Stop();
            if (total <= 0)
                throw new InvalidOperationException("Download returned no data.");
            double elapsed = Math.Max(bodyClock.Elapsed.TotalSeconds, 0.05);
            return (total * 8.0 / elapsed / 1_000_000.0, total, first.LatencyMs);
        }
        finally
        {
            loadedPing?.EndTransfer();
            await DisposeOpenedAsync(first).ConfigureAwait(false);
            foreach (var opened in extra)
                await DisposeOpenedAsync(opened).ConfigureAwait(false);
        }
    }

    private readonly record struct OpenedDownload(HttpResponseMessage Response, Stream Stream, double LatencyMs);

    private static async Task DisposeOpenedAsync(OpenedDownload opened)
    {
        await opened.Stream.DisposeAsync().ConfigureAwait(false);
        opened.Response.Dispose();
    }

    private static async Task<OpenedDownload> OpenDownloadAsync(HttpClient client, string url, CancellationToken cancellationToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        ApplyCloudflareHints(request, url);
        var swHeaders = Stopwatch.StartNew();
        var response = await client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);
        request.Dispose();
        swHeaders.Stop();
        if ((int)response.StatusCode == 403)
        {
            response.Dispose();
            throw new HttpRequestException($"Response status code does not indicate success: 403 (Forbidden).");
        }
        try
        {
            response.EnsureSuccessStatusCode();
        }
        catch
        {
            response.Dispose();
            throw;
        }
        var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        return new OpenedDownload(response, stream, swHeaders.Elapsed.TotalMilliseconds);
    }

    /// <summary>
    /// Reads download bodies until <paramref name="duration"/> elapses. When
    /// <paramref name="reopen"/> is set, an early EOF starts another body instead of
    /// ending the timed window. A null reopen keeps the previous stop-on-EOF behavior.
    /// The caller owns and disposes every stream.
    /// </summary>
    internal static async Task<long> ReadDownloadBodyAsync(
        Stream firstStream,
        Func<CancellationToken, Task<Stream>>? reopen,
        TimeSpan duration,
        Action<double>? onLiveMbps,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[128 * 1024];
        long total = 0;
        var sw = Stopwatch.StartNew();
        long lastReport = 0;
        Stream stream = firstStream;
        while (sw.Elapsed < duration)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken).ConfigureAwait(false);
            if (read <= 0)
            {
                if (reopen is null || sw.Elapsed >= duration)
                    break;
                stream = await reopen(cancellationToken).ConfigureAwait(false);
                continue;
            }
            total += read;
            if (onLiveMbps is not null && sw.ElapsedTicks - lastReport > Stopwatch.Frequency / 5)
            {
                lastReport = sw.ElapsedTicks;
                double seconds = Math.Max(sw.Elapsed.TotalSeconds, 0.05);
                onLiveMbps(total * 8.0 / seconds / 1_000_000.0);
            }
        }
        return total;
    }

    internal static async Task<(double Mbps, long Bytes, double? LatencyMs)> MeasureTimedUploadAsync(
        TimeSpan duration,
        Action<double> onLiveMbps,
        Action<double> onLatency,
        CancellationToken cancellationToken,
        LoadedPingSession? loadedPing = null)
    {
        Exception? last = null;
        var chunk = new byte[256 * 1024];
        Random.Shared.NextBytes(chunk);

        foreach (string url in UploadUrls)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                return await UploadOnceAsync(url, chunk, duration, onLiveMbps, onLatency, cancellationToken, loadedPing)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                last = ex;
            }
        }

        throw last ?? new InvalidOperationException("Upload failed.");
    }

    private static async Task<(double Mbps, long Bytes, double? LatencyMs)> UploadOnceAsync(
        string url,
        byte[] chunk,
        TimeSpan duration,
        Action<double> onLiveMbps,
        Action<double> onLatency,
        CancellationToken cancellationToken,
        LoadedPingSession? loadedPing)
    {
        using var client = CreateClient(TimeSpan.FromSeconds(45));
        var content = new TimedUploadContent(chunk, duration, onLiveMbps, cancellationToken, loadedPing);
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
        ApplyCloudflareHints(request, url);

        var swHeaders = Stopwatch.StartNew();
        using var response = await client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);
        swHeaders.Stop();
        if ((int)response.StatusCode == 403)
            throw new HttpRequestException($"Response status code does not indicate success: 403 (Forbidden).");
        // Cloudflare __up and httpbin accept the body; treat 2xx/3xx/4xx-except-403 as transport OK once bytes moved.
        if (!response.IsSuccessStatusCode && (int)response.StatusCode >= 500)
            response.EnsureSuccessStatusCode();
        onLatency(swHeaders.Elapsed.TotalMilliseconds);

        await content.Completion.ConfigureAwait(false);
        if (content.BytesSent <= 0)
            throw new InvalidOperationException("Upload sent no data.");
        double elapsed = Math.Max(content.ElapsedSeconds, 0.05);
        return (content.BytesSent * 8.0 / elapsed / 1_000_000.0, content.BytesSent, swHeaders.Elapsed.TotalMilliseconds);
    }

    private static HttpClient CreateClient(TimeSpan timeout)
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = true,
            AutomaticDecompression = System.Net.DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2)
        };
        var client = new HttpClient(handler) { Timeout = timeout };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", BrowserUserAgent);
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "*/*");
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "en-US,en;q=0.9");
        client.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue { NoCache = true, NoStore = true };
        return client;
    }

    private static void ApplyCloudflareHints(HttpRequestMessage request, string url)
    {
        if (!url.Contains("cloudflare.com", StringComparison.OrdinalIgnoreCase))
            return;
        request.Headers.TryAddWithoutValidation("Origin", "https://speed.cloudflare.com");
        request.Headers.TryAddWithoutValidation("Referer", "https://speed.cloudflare.com/");
    }

    /// <summary>Streams random chunks for a fixed duration so upload Mbps is a true timed measurement.</summary>
    private sealed class TimedUploadContent : HttpContent
    {
        private readonly byte[] _chunk;
        private readonly TimeSpan _duration;
        private readonly Action<double> _onLiveMbps;
        private readonly CancellationToken _external;
        private readonly LoadedPingSession? _loadedPing;
        private readonly TaskCompletionSource _done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private long _bytes;
        private double _elapsed = 0.05;

        public TimedUploadContent(
            byte[] chunk,
            TimeSpan duration,
            Action<double> onLiveMbps,
            CancellationToken external,
            LoadedPingSession? loadedPing)
        {
            _chunk = chunk;
            _duration = duration;
            _onLiveMbps = onLiveMbps;
            _external = external;
            _loadedPing = loadedPing;
            Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        }

        public long BytesSent => Interlocked.Read(ref _bytes);
        public double ElapsedSeconds => _elapsed;
        public Task Completion => _done.Task;

        protected override async Task SerializeToStreamAsync(Stream stream, System.Net.TransportContext? context)
        {
            var sw = Stopwatch.StartNew();
            long lastReport = 0;
            _loadedPing?.BeginTransfer();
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
                _loadedPing?.EndTransfer();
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

/// <summary>Color grade for a speed-test activity icon and its dots.</summary>
internal enum ActivitySuitability
{
    Neutral = 0,
    Poor = 1,
    Limited = 2,
    Good = 3
}
