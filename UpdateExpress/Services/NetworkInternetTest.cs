using System.Net.NetworkInformation;

namespace UpdateExpress.Services;

internal enum NetworkInternetPhase
{
    Idle,
    IdlePing,
    Download,
    Upload,
    Done,
    Failed
}

/// <summary>Live update from the combined speed and stability session.</summary>
internal readonly record struct NetworkInternetProgress(
    NetworkInternetPhase Phase,
    double? LiveMbps,
    double? IdlePingMs,
    double? DownloadLatencyMs,
    double? UploadLatencyMs,
    int CompletedSamples,
    int ExpectedSamples,
    NetworkStabilityMetrics? Metrics);

/// <summary>
/// Speed and stability measured together. Loaded download and upload ping are the
/// median of the same body-transfer ICMP samples that feed the stability load medians.
/// </summary>
internal sealed class NetworkInternetResult
{
    public NetworkSpeedResult Speed { get; init; } = new();
    public NetworkStabilityResult Stability { get; init; } = new();
    public string? Error { get; init; }
    /// <summary>
    /// Throughput is the combined success condition. Missing ICMP leaves ping and
    /// stability unavailable without hiding a finished download and upload.
    /// </summary>
    public bool Succeeded =>
        Speed.Succeeded
        && string.IsNullOrWhiteSpace(Error);
}

/// <summary>
/// Thread-safe sample list. Live Mbps callbacks and the loaded-ping loop both
/// touch this store from thread-pool threads.
/// </summary>
internal sealed class NetworkInternetSamples
{
    private readonly object _gate = new();
    private readonly List<NetworkStabilitySample> _samples = new(160);

    internal int Count
    {
        get { lock (_gate) return _samples.Count; }
    }

    internal void Add(NetworkStabilitySample sample)
    {
        lock (_gate)
            _samples.Add(sample);
    }

    internal void ReplacePhase(NetworkStabilityPhase phase, IReadOnlyList<LoadedPingSample> loaded)
    {
        lock (_gate)
            NetworkInternetTest.ReplacePhase(_samples, phase, loaded);
    }

    internal NetworkStabilitySample[] Snapshot()
    {
        lock (_gate)
            return _samples.ToArray();
    }
}

/// <summary>
/// One session: idle ICMP baseline, timed download, then timed upload.
/// Speed Mbps, idle ping, and loaded ping come from that same run as jitter,
/// loss, disconnects, spikes, and latency under load.
/// </summary>
internal static class NetworkInternetTest
{
    internal static int IdleSampleCount => NetworkStabilityTest.IdleSampleCount;

    /// <summary>
    /// Timed download and upload for the combined internet test. The shared speed-test
    /// phase stays at 10 seconds. Download keeps requesting the finite payload until
    /// this window ends, so an early EOF on a fast line does not shorten the phase.
    /// </summary>
    internal static readonly TimeSpan TransferDuration = TimeSpan.FromSeconds(12);

    internal static readonly TimeSpan MinimumDuration = TimeSpan.FromSeconds(30);

    /// <summary>Idle delays only. Ping round-trips add more time on a real line.</summary>
    internal static TimeSpan IdleDelayFloor =>
        TimeSpan.FromMilliseconds((IdleSampleCount - 1) * NetworkStabilityTest.PingInterval.TotalMilliseconds);

    /// <summary>
    /// Configured floor when every transfer lasts <see cref="TransferDuration"/>.
    /// <see cref="RunAsync"/> also waits until <see cref="MinimumDuration"/> if a
    /// successful run would otherwise finish sooner.
    /// </summary>
    internal static TimeSpan GuaranteedDuration => IdleDelayFloor + TransferDuration + TransferDuration;

    internal static TimeSpan RemainingMinimum(TimeSpan elapsed) =>
        elapsed >= MinimumDuration ? TimeSpan.Zero : MinimumDuration - elapsed;

    internal static async Task HoldUntilMinimumAsync(TimeSpan elapsed, CancellationToken cancellationToken)
    {
        TimeSpan remaining = RemainingMinimum(elapsed);
        if (remaining > TimeSpan.Zero)
            await Task.Delay(remaining, cancellationToken).ConfigureAwait(false);
    }

    internal static int ExpectedSampleCount()
    {
        int loadSamples = Math.Max(1, (int)Math.Round(TransferDuration.TotalMilliseconds / NetworkStabilityTest.PingInterval.TotalMilliseconds));
        return IdleSampleCount + (loadSamples * 2);
    }

    internal static async Task<NetworkInternetResult> RunAsync(
        IProgress<NetworkInternetProgress>? progress,
        CancellationToken cancellationToken)
    {
        var samples = new NetworkInternetSamples();
        double? idlePing = null;
        double? downLat = null;
        double? upLat = null;
        double? downMbps = null;
        double? upMbps = null;
        long downBytes = 0;
        long upBytes = 0;
        var runClock = System.Diagnostics.Stopwatch.StartNew();

        try
        {
            Report(progress, NetworkInternetPhase.IdlePing, null, idlePing, downLat, upLat, samples);
            try
            {
                await CollectIdleAsync(samples, idle =>
                {
                    idlePing = idle;
                    Report(progress, NetworkInternetPhase.IdlePing, null, idlePing, downLat, upLat, samples);
                }, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // HTTPS can still work when ICMP cannot start. Keep going.
                idlePing = null;
            }

            idlePing = AverageSuccessfulMs(samples.Snapshot(), NetworkStabilityPhase.IdlePing);

            Report(progress, NetworkInternetPhase.Download, 0, idlePing, downLat, upLat, samples);
            double liveDown = 0;
            var downLoaded = await NetworkSpeedTest.MeasureLoadedAsync(
                (ct, session) => NetworkSpeedTest.MeasureTimedDownloadAsync(
                    TransferDuration,
                    mbps =>
                    {
                        liveDown = mbps;
                        Report(progress, NetworkInternetPhase.Download, liveDown, idlePing, downLat, upLat, samples);
                    },
                    _ => { },
                    ct,
                    session,
                    continueUntilDuration: true),
                cancellationToken,
                loaded =>
                {
                    samples.ReplacePhase(NetworkStabilityPhase.DownloadLoad, loaded);
                    downLat = NetworkSpeedTest.MedianLoadedPingMs(loaded);
                    Report(progress, NetworkInternetPhase.Download, liveDown, idlePing, downLat, upLat, samples);
                }).ConfigureAwait(false);

            downMbps = downLoaded.Load.Mbps;
            downBytes = downLoaded.Load.Bytes;
            samples.ReplacePhase(NetworkStabilityPhase.DownloadLoad, downLoaded.Samples);
            downLat = downLoaded.LatencyMs;
            Report(progress, NetworkInternetPhase.Download, downMbps, idlePing, downLat, upLat, samples);

            Report(progress, NetworkInternetPhase.Upload, 0, idlePing, downLat, upLat, samples);
            double liveUp = 0;
            var upLoaded = await NetworkSpeedTest.MeasureLoadedAsync(
                (ct, session) => NetworkSpeedTest.MeasureTimedUploadAsync(
                    TransferDuration,
                    mbps =>
                    {
                        liveUp = mbps;
                        Report(progress, NetworkInternetPhase.Upload, liveUp, idlePing, downLat, upLat, samples);
                    },
                    _ => { },
                    ct,
                    session),
                cancellationToken,
                loaded =>
                {
                    samples.ReplacePhase(NetworkStabilityPhase.UploadLoad, loaded);
                    upLat = NetworkSpeedTest.MedianLoadedPingMs(loaded);
                    Report(progress, NetworkInternetPhase.Upload, liveUp, idlePing, downLat, upLat, samples);
                }).ConfigureAwait(false);

            upMbps = upLoaded.Load.Mbps;
            upBytes = upLoaded.Load.Bytes;
            samples.ReplacePhase(NetworkStabilityPhase.UploadLoad, upLoaded.Samples);
            upLat = upLoaded.LatencyMs;
            Report(progress, NetworkInternetPhase.Upload, upMbps, idlePing, downLat, upLat, samples);

            await HoldUntilMinimumAsync(runClock.Elapsed, cancellationToken).ConfigureAwait(false);

            var snapshot = samples.Snapshot();
            var result = Compose(
                snapshot,
                downMbps,
                upMbps,
                downBytes,
                upBytes);
            progress?.Report(new(
                NetworkInternetPhase.Done,
                upMbps,
                result.Speed.IdlePingMs,
                result.Speed.DownloadLatencyMs,
                result.Speed.UploadLatencyMs,
                snapshot.Length,
                ExpectedSampleCount(),
                result.Stability.Metrics));
            return result;
        }
        catch (OperationCanceledException)
        {
            return Fail(
                samples, idlePing, downLat, upLat, downMbps, upMbps, downBytes, upBytes,
                "Cancelled");
        }
        catch (Exception ex)
        {
            return Fail(
                samples, idlePing, downLat, upLat, downMbps, upMbps, downBytes, upBytes,
                ex.Message);
        }
    }

    /// <summary>
    /// Builds the combined result from one sample list. Speed loaded ping is the
    /// median of successful download and upload body samples. Stability metrics
    /// use those same samples. No successful ICMP leaves ping and stability
    /// unavailable; throughput can still succeed.
    /// </summary>
    internal static NetworkInternetResult Compose(
        IReadOnlyList<NetworkStabilitySample> samples,
        double? downloadMbps,
        double? uploadMbps,
        long bytesDownloaded = 0,
        long bytesUploaded = 0,
        string? error = null)
    {
        double? idlePing = AverageSuccessfulMs(samples, NetworkStabilityPhase.IdlePing);
        double? downLat = NetworkSpeedTest.MedianLoadedPingMs(LoadedSamples(samples, NetworkStabilityPhase.DownloadLoad));
        double? upLat = NetworkSpeedTest.MedianLoadedPingMs(LoadedSamples(samples, NetworkStabilityPhase.UploadLoad));
        var metrics = samples.Count == 0 ? null : NetworkStabilityTest.ComputeMetrics(samples);
        bool pingAvailable = metrics is { SuccessCount: > 0 };
        string? stabilityError = error;
        if (stabilityError is null && !pingAvailable)
            stabilityError = "No ping replies during response time without load.";

        var speed = new NetworkSpeedResult
        {
            IdlePingMs = idlePing,
            DownloadLatencyMs = downLat,
            UploadLatencyMs = upLat,
            DownloadMbps = downloadMbps,
            UploadMbps = uploadMbps,
            BytesDownloaded = bytesDownloaded,
            BytesUploaded = bytesUploaded,
            Error = error
        };
        var stability = new NetworkStabilityResult
        {
            Metrics = pingAvailable ? metrics : null,
            Error = stabilityError
        };

        string? combinedError = error;
        if (combinedError is null && !speed.Succeeded)
            combinedError = speed.Error ?? "Measurement failed.";

        return new NetworkInternetResult
        {
            Speed = speed,
            Stability = stability,
            Error = combinedError
        };
    }

    /// <summary>Average of successful idle ICMP replies, matching the speed-test idle ping.</summary>
    internal static double? AverageSuccessfulMs(
        IReadOnlyList<NetworkStabilitySample> samples,
        NetworkStabilityPhase phase)
    {
        double sum = 0;
        int count = 0;
        foreach (var sample in samples)
        {
            if (sample.Phase != phase || !sample.Success || sample.RoundtripMs is not double rtt)
                continue;
            sum += rtt;
            count++;
        }
        return count == 0 ? null : sum / count;
    }

    internal static IReadOnlyList<LoadedPingSample> LoadedSamples(
        IReadOnlyList<NetworkStabilitySample> samples,
        NetworkStabilityPhase phase)
    {
        var list = new List<LoadedPingSample>();
        foreach (var sample in samples)
        {
            if (sample.Phase != phase) continue;
            list.Add(new LoadedPingSample(sample.Success, sample.RoundtripMs));
        }
        return list;
    }

    internal static void ReplacePhase(
        List<NetworkStabilitySample> samples,
        NetworkStabilityPhase phase,
        IReadOnlyList<LoadedPingSample> loaded)
    {
        samples.RemoveAll(sample => sample.Phase == phase);
        foreach (var sample in loaded)
            samples.Add(new NetworkStabilitySample(phase, sample.Success, sample.RoundtripMs));
    }

    private static NetworkInternetResult Fail(
        NetworkInternetSamples samples,
        double? idlePing,
        double? downLat,
        double? upLat,
        double? downMbps,
        double? upMbps,
        long downBytes,
        long upBytes,
        string error)
    {
        var composed = Compose(samples.Snapshot(), downMbps, upMbps, downBytes, upBytes, error);
        return new NetworkInternetResult
        {
            Speed = new NetworkSpeedResult
            {
                IdlePingMs = idlePing ?? composed.Speed.IdlePingMs,
                DownloadLatencyMs = downLat ?? composed.Speed.DownloadLatencyMs,
                UploadLatencyMs = upLat ?? composed.Speed.UploadLatencyMs,
                DownloadMbps = downMbps,
                UploadMbps = upMbps,
                BytesDownloaded = downBytes,
                BytesUploaded = upBytes,
                Error = error
            },
            Stability = composed.Stability,
            Error = error
        };
    }

    private static void Report(
        IProgress<NetworkInternetProgress>? progress,
        NetworkInternetPhase phase,
        double? liveMbps,
        double? idlePing,
        double? downLat,
        double? upLat,
        NetworkInternetSamples samples)
    {
        var snapshot = samples.Snapshot();
        progress?.Report(new(
            phase,
            liveMbps,
            idlePing,
            downLat,
            upLat,
            snapshot.Length,
            ExpectedSampleCount(),
            snapshot.Length == 0 ? null : NetworkStabilityTest.ComputeMetrics(snapshot)));
    }

    private static async Task CollectIdleAsync(
        NetworkInternetSamples samples,
        Action<double?> onIdlePing,
        CancellationToken cancellationToken)
    {
        using var ping = new Ping();
        for (int i = 0; i < IdleSampleCount; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            samples.Add(await PingSampleAsync(ping, NetworkStabilityPhase.IdlePing, cancellationToken).ConfigureAwait(false));
            onIdlePing(AverageSuccessfulMs(samples.Snapshot(), NetworkStabilityPhase.IdlePing));
            if (i < IdleSampleCount - 1)
                await Task.Delay(NetworkStabilityTest.PingInterval, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<NetworkStabilitySample> PingSampleAsync(
        Ping ping,
        NetworkStabilityPhase phase,
        CancellationToken cancellationToken)
    {
        try
        {
            var sample = await NetworkSpeedTest.SendPingAsync(ping, NetworkStabilityTest.PingTimeoutMs, cancellationToken)
                .ConfigureAwait(false);
            return sample.Success
                ? new NetworkStabilitySample(phase, true, sample.RoundtripMs)
                : new NetworkStabilitySample(phase, false, null);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return new NetworkStabilitySample(phase, false, null);
        }
    }
}
