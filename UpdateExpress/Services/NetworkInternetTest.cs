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
    public bool Succeeded =>
        Speed.Succeeded
        && Stability.Succeeded
        && string.IsNullOrWhiteSpace(Error);
}

/// <summary>
/// One session: idle ICMP baseline, timed download, then timed upload.
/// Speed Mbps, idle ping, and loaded ping come from that same run as jitter,
/// loss, disconnects, spikes, and latency under load.
/// </summary>
internal static class NetworkInternetTest
{
    internal static int IdleSampleCount => NetworkStabilityTest.IdleSampleCount;

    internal static async Task<NetworkInternetResult> RunAsync(
        IProgress<NetworkInternetProgress>? progress,
        CancellationToken cancellationToken)
    {
        var samples = new List<NetworkStabilitySample>(160);
        double? idlePing = null;
        double? downLat = null;
        double? upLat = null;
        double? downMbps = null;
        double? upMbps = null;
        long downBytes = 0;
        long upBytes = 0;

        try
        {
            Report(progress, NetworkInternetPhase.IdlePing, null, idlePing, downLat, upLat, samples);
            await CollectIdleAsync(samples, idle =>
            {
                idlePing = idle;
                Report(progress, NetworkInternetPhase.IdlePing, null, idlePing, downLat, upLat, samples);
            }, cancellationToken).ConfigureAwait(false);

            idlePing = AverageSuccessfulMs(samples, NetworkStabilityPhase.IdlePing);
            if (SuccessCount(samples, NetworkStabilityPhase.IdlePing) == 0)
            {
                return Fail(
                    samples, idlePing, downLat, upLat, downMbps, upMbps, downBytes, upBytes,
                    "No ping replies during the idle baseline.");
            }

            Report(progress, NetworkInternetPhase.Download, 0, idlePing, downLat, upLat, samples);
            double liveDown = 0;
            var downLoaded = await NetworkSpeedTest.MeasureLoadedAsync(
                (ct, session) => NetworkSpeedTest.MeasureTimedDownloadAsync(
                    NetworkSpeedTest.PhaseDuration,
                    mbps =>
                    {
                        liveDown = mbps;
                        Report(progress, NetworkInternetPhase.Download, liveDown, idlePing, downLat, upLat, samples);
                    },
                    _ => { },
                    ct,
                    session),
                cancellationToken,
                loaded =>
                {
                    ReplacePhase(samples, NetworkStabilityPhase.DownloadLoad, loaded);
                    downLat = NetworkSpeedTest.MedianLoadedPingMs(loaded);
                    Report(progress, NetworkInternetPhase.Download, liveDown, idlePing, downLat, upLat, samples);
                }).ConfigureAwait(false);

            downMbps = downLoaded.Load.Mbps;
            downBytes = downLoaded.Load.Bytes;
            ReplacePhase(samples, NetworkStabilityPhase.DownloadLoad, downLoaded.Samples);
            downLat = downLoaded.LatencyMs;
            Report(progress, NetworkInternetPhase.Download, downMbps, idlePing, downLat, upLat, samples);

            Report(progress, NetworkInternetPhase.Upload, 0, idlePing, downLat, upLat, samples);
            double liveUp = 0;
            var upLoaded = await NetworkSpeedTest.MeasureLoadedAsync(
                (ct, session) => NetworkSpeedTest.MeasureTimedUploadAsync(
                    NetworkSpeedTest.PhaseDuration,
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
                    ReplacePhase(samples, NetworkStabilityPhase.UploadLoad, loaded);
                    upLat = NetworkSpeedTest.MedianLoadedPingMs(loaded);
                    Report(progress, NetworkInternetPhase.Upload, liveUp, idlePing, downLat, upLat, samples);
                }).ConfigureAwait(false);

            upMbps = upLoaded.Load.Mbps;
            upBytes = upLoaded.Load.Bytes;
            ReplacePhase(samples, NetworkStabilityPhase.UploadLoad, upLoaded.Samples);
            upLat = upLoaded.LatencyMs;
            Report(progress, NetworkInternetPhase.Upload, upMbps, idlePing, downLat, upLat, samples);

            var result = Compose(
                samples,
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
                samples.Count,
                NetworkStabilityTest.ExpectedSampleCount(),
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
    /// use those same samples.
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
        string? stabilityError = error;
        if (stabilityError is null && (metrics is null || metrics.SuccessCount <= 0))
            stabilityError = "No ping replies during the idle baseline.";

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
            Metrics = metrics,
            Error = stabilityError
        };

        string? combinedError = error;
        if (combinedError is null && !speed.Succeeded)
            combinedError = speed.Error ?? "Measurement failed.";
        if (combinedError is null && !stability.Succeeded)
            combinedError = stability.Error ?? "Measurement failed.";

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
        List<NetworkStabilitySample> samples,
        double? idlePing,
        double? downLat,
        double? upLat,
        double? downMbps,
        double? upMbps,
        long downBytes,
        long upBytes,
        string error)
    {
        var composed = Compose(samples, downMbps, upMbps, downBytes, upBytes, error);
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
        List<NetworkStabilitySample> samples)
    {
        progress?.Report(new(
            phase,
            liveMbps,
            idlePing,
            downLat,
            upLat,
            samples.Count,
            NetworkStabilityTest.ExpectedSampleCount(),
            samples.Count == 0 ? null : NetworkStabilityTest.ComputeMetrics(samples)));
    }

    private static int SuccessCount(IReadOnlyList<NetworkStabilitySample> samples, NetworkStabilityPhase phase)
    {
        int count = 0;
        foreach (var sample in samples)
        {
            if (sample.Phase == phase && sample.Success) count++;
        }
        return count;
    }

    private static async Task CollectIdleAsync(
        List<NetworkStabilitySample> samples,
        Action<double?> onIdlePing,
        CancellationToken cancellationToken)
    {
        using var ping = new Ping();
        for (int i = 0; i < IdleSampleCount; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            samples.Add(await PingSampleAsync(ping, NetworkStabilityPhase.IdlePing, cancellationToken).ConfigureAwait(false));
            onIdlePing(AverageSuccessfulMs(samples, NetworkStabilityPhase.IdlePing));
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
