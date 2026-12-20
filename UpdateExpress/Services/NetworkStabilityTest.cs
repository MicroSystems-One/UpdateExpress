using System.Net.NetworkInformation;

namespace UpdateExpress.Services;

internal enum NetworkStabilityPhase
{
    Idle,
    IdlePing,
    DownloadLoad,
    UploadLoad,
    Done,
    Failed
}

/// <summary>One ICMP sample collected during a stability phase.</summary>
internal readonly record struct NetworkStabilitySample(
    NetworkStabilityPhase Phase,
    bool Success,
    double? RoundtripMs);

/// <summary>Computed latency statistics from real ping samples. Empty values stay null.</summary>
internal sealed class NetworkStabilityMetrics
{
    public double? MedianLatencyMs { get; init; }
    public double? AverageLatencyMs { get; init; }
    public double? MinLatencyMs { get; init; }
    public double? MaxLatencyMs { get; init; }
    public double? P95LatencyMs { get; init; }
    public double? P99LatencyMs { get; init; }
    public double? JitterMs { get; init; }
    public double LossPercent { get; init; }
    public int LostCount { get; init; }
    public int SampleCount { get; init; }
    public int SuccessCount { get; init; }
    public int DisconnectCount { get; init; }
    public int SpikeCount { get; init; }
    public double? IdleMedianMs { get; init; }
    public double? DownloadLoadMedianMs { get; init; }
    public double? UploadLoadMedianMs { get; init; }
    public int Score { get; init; }
    public string StatusKey { get; init; } = "Unstable";
    public int OverallScore { get; init; }
    public int GamesScore { get; init; }
    public int VideoCallsScore { get; init; }
    public int StreamingScore { get; init; }
    public int WorkFromHomeScore { get; init; }
}

internal readonly record struct NetworkStabilityProgress(
    NetworkStabilityPhase Phase,
    int CompletedSamples,
    int ExpectedSamples,
    NetworkStabilityMetrics? Metrics);

internal sealed class NetworkStabilityResult
{
    public NetworkStabilityMetrics? Metrics { get; init; }
    public string? Error { get; init; }
    public bool Succeeded => Metrics is { SampleCount: > 0, SuccessCount: > 0 } && string.IsNullOrWhiteSpace(Error);
}

/// <summary>
/// Idle ICMP baseline, then ICMP while the existing speed-test download and upload
/// run. Score and activity ratings come only from those measured samples.
/// </summary>
internal static class NetworkStabilityTest
{
    internal const int IdleSampleCount = 40;
    internal const int PingTimeoutMs = 1000;
    internal static readonly TimeSpan PingInterval = TimeSpan.FromMilliseconds(200);

    internal static string PingHost => NetworkSpeedTest.PingHost;

    internal static TimeSpan LoadDuration => NetworkSpeedTest.PhaseDuration;

    internal static async Task<NetworkStabilityResult> RunAsync(
        IProgress<NetworkStabilityProgress>? progress,
        CancellationToken cancellationToken)
    {
        var samples = new List<NetworkStabilitySample>(160);
        try
        {
            progress?.Report(Progress(NetworkStabilityPhase.IdlePing, samples));
            await CollectIdleAsync(samples, progress, cancellationToken).ConfigureAwait(false);

            if (SuccessRtts(samples, NetworkStabilityPhase.IdlePing).Count == 0)
            {
                return new NetworkStabilityResult
                {
                    Metrics = ComputeMetrics(samples),
                    Error = "No ping replies during the idle baseline."
                };
            }

            progress?.Report(Progress(NetworkStabilityPhase.DownloadLoad, samples));
            await CollectLoadedAsync(
                NetworkStabilityPhase.DownloadLoad,
                ct => NetworkSpeedTest.MeasureTimedDownloadAsync(LoadDuration, _ => { }, _ => { }, ct),
                samples,
                progress,
                cancellationToken).ConfigureAwait(false);

            progress?.Report(Progress(NetworkStabilityPhase.UploadLoad, samples));
            await CollectLoadedAsync(
                NetworkStabilityPhase.UploadLoad,
                ct => NetworkSpeedTest.MeasureTimedUploadAsync(LoadDuration, _ => { }, _ => { }, ct),
                samples,
                progress,
                cancellationToken).ConfigureAwait(false);

            var metrics = ComputeMetrics(samples);
            progress?.Report(new(NetworkStabilityPhase.Done, samples.Count, ExpectedSampleCount(), metrics));
            return new NetworkStabilityResult { Metrics = metrics };
        }
        catch (OperationCanceledException)
        {
            return new NetworkStabilityResult
            {
                Metrics = samples.Count == 0 ? null : ComputeMetrics(samples),
                Error = "Cancelled"
            };
        }
        catch (Exception ex)
        {
            return new NetworkStabilityResult
            {
                Metrics = samples.Count == 0 ? null : ComputeMetrics(samples),
                Error = ex.Message
            };
        }
    }

    internal static int ExpectedSampleCount()
    {
        int loadSamples = Math.Max(1, (int)Math.Round(LoadDuration.TotalMilliseconds / PingInterval.TotalMilliseconds));
        return IdleSampleCount + (loadSamples * 2);
    }

    internal static NetworkStabilityMetrics ComputeMetrics(IReadOnlyList<NetworkStabilitySample> samples)
    {
        var allRtts = SuccessRtts(samples, phase: null);
        var idleRtts = SuccessRtts(samples, NetworkStabilityPhase.IdlePing);
        var downRtts = SuccessRtts(samples, NetworkStabilityPhase.DownloadLoad);
        var upRtts = SuccessRtts(samples, NetworkStabilityPhase.UploadLoad);

        int lost = samples.Count(s => !s.Success);
        double loss = samples.Count == 0 ? 0 : lost * 100.0 / samples.Count;
        double? idleMedian = Median(idleRtts);
        double? jitter = JitterMs(allRtts);
        int spikes = CountSpikes(samples, idleMedian, jitter);
        int disconnects = CountDisconnects(samples);

        var draft = new NetworkStabilityMetrics
        {
            MedianLatencyMs = Median(allRtts),
            AverageLatencyMs = allRtts.Count == 0 ? null : allRtts.Average(),
            MinLatencyMs = allRtts.Count == 0 ? null : allRtts.Min(),
            MaxLatencyMs = allRtts.Count == 0 ? null : allRtts.Max(),
            P95LatencyMs = Percentile(allRtts, 0.95),
            P99LatencyMs = Percentile(allRtts, 0.99),
            JitterMs = jitter,
            LossPercent = loss,
            LostCount = lost,
            SampleCount = samples.Count,
            SuccessCount = allRtts.Count,
            DisconnectCount = disconnects,
            SpikeCount = spikes,
            IdleMedianMs = idleMedian,
            DownloadLoadMedianMs = Median(downRtts),
            UploadLoadMedianMs = Median(upRtts)
        };

        int score = StabilityScore(draft);
        return new NetworkStabilityMetrics
        {
            MedianLatencyMs = draft.MedianLatencyMs,
            AverageLatencyMs = draft.AverageLatencyMs,
            MinLatencyMs = draft.MinLatencyMs,
            MaxLatencyMs = draft.MaxLatencyMs,
            P95LatencyMs = draft.P95LatencyMs,
            P99LatencyMs = draft.P99LatencyMs,
            JitterMs = draft.JitterMs,
            LossPercent = draft.LossPercent,
            LostCount = draft.LostCount,
            SampleCount = draft.SampleCount,
            SuccessCount = draft.SuccessCount,
            DisconnectCount = draft.DisconnectCount,
            SpikeCount = draft.SpikeCount,
            IdleMedianMs = draft.IdleMedianMs,
            DownloadLoadMedianMs = draft.DownloadLoadMedianMs,
            UploadLoadMedianMs = draft.UploadLoadMedianMs,
            Score = score,
            StatusKey = StatusFromScore(score),
            OverallScore = ActivityScore("overall", draft.WithScore(score)),
            GamesScore = ActivityScore("games", draft.WithScore(score)),
            VideoCallsScore = ActivityScore("video", draft.WithScore(score)),
            StreamingScore = ActivityScore("streaming", draft.WithScore(score)),
            WorkFromHomeScore = ActivityScore("work", draft.WithScore(score))
        };
    }

    internal static int StabilityScore(NetworkStabilityMetrics metrics)
    {
        if (metrics.SampleCount <= 0 || metrics.SuccessCount <= 0 || metrics.MedianLatencyMs is not double median)
            return 0;

        double score = 100;
        score -= Math.Min(40, metrics.LossPercent * 4);
        if (metrics.JitterMs is double jitter)
            score -= Math.Min(20, Math.Max(0, jitter - 2) * 0.8);
        score -= Math.Min(15, metrics.SpikeCount * 3);
        score -= Math.Min(30, metrics.DisconnectCount * 10);

        double idle = metrics.IdleMedianMs ?? median;
        double downDelta = metrics.DownloadLoadMedianMs is double down ? Math.Max(0, down - idle) : 0;
        double upDelta = metrics.UploadLoadMedianMs is double up ? Math.Max(0, up - idle) : 0;
        score -= Math.Min(25, Math.Max(0, Math.Max(downDelta, upDelta) - 10) * 0.25);
        score -= Math.Min(10, Math.Max(0, median - 40) * 0.1);

        return (int)Math.Round(Math.Clamp(score, 0, 100));
    }

    /// <summary>Short status key from the 0–100 score. Keys live in <see cref="UiStrings"/>.</summary>
    internal static string StatusFromScore(int score) => score switch
    {
        >= 90 => "Excellent",
        >= 75 => "Good",
        >= 55 => "Fair",
        >= 35 => "Poor",
        _ => "Unstable"
    };

    internal static string StatusSentenceKey(int score) => score switch
    {
        >= 90 => "Your connection is rock solid",
        >= 75 => "Your connection is stable",
        >= 55 => "Your connection is mixed",
        >= 35 => "Your connection is poor",
        _ => "Your connection is unstable"
    };

    /// <summary>0–100 suitability from the measured factors that activity depends on.</summary>
    internal static int ActivityScore(string activity, NetworkStabilityMetrics metrics)
    {
        if (metrics.SampleCount <= 0 || metrics.SuccessCount <= 0)
            return 0;

        double latency = metrics.MedianLatencyMs ?? 999;
        double jitter = metrics.JitterMs ?? 0;
        double idle = metrics.IdleMedianMs ?? latency;
        double downLoad = metrics.DownloadLoadMedianMs ?? idle;
        double upLoad = metrics.UploadLoadMedianMs ?? idle;
        double loaded = Math.Max(downLoad, upLoad);
        double bloat = Math.Max(0, loaded - idle);
        double loss = metrics.LossPercent;
        int spikes = metrics.SpikeCount;
        int drops = metrics.DisconnectCount;

        double score = activity switch
        {
            "games" => 100
                - LatencyPenalty(latency, 30, 50, 80, 120, 8, 20, 35, 55)
                - JitterPenalty(jitter, 4, 10, 20, 8, 18, 32)
                - loss * 8
                - spikes * 4
                - drops * 12
                - Math.Min(30, Math.Max(0, bloat - 15) * 0.4),
            "video" => 100
                - LatencyPenalty(latency, 50, 80, 120, 180, 6, 14, 26, 42)
                - JitterPenalty(jitter, 8, 15, 30, 8, 18, 30)
                - loss * 10
                - spikes * 3
                - drops * 14
                - Math.Min(28, Math.Max(0, bloat - 20) * 0.35)
                - Math.Min(16, Math.Max(0, loaded - 80) * 0.15),
            "streaming" => 100
                - LatencyPenalty(latency, 80, 150, 250, 400, 4, 10, 18, 28)
                - JitterPenalty(jitter, 15, 30, 50, 4, 10, 18)
                - loss * 9
                - spikes * 2
                - drops * 12
                - Math.Min(24, Math.Max(0, Math.Max(0, downLoad - idle) - 30) * 0.3),
            "work" => 100
                - LatencyPenalty(latency, 50, 90, 140, 200, 5, 12, 22, 36)
                - JitterPenalty(jitter, 8, 16, 28, 6, 14, 24)
                - loss * 9
                - spikes * 3
                - drops * 14
                - Math.Min(26, Math.Max(0, bloat - 20) * 0.32),
            _ => metrics.Score
        };

        return (int)Math.Round(Math.Clamp(score, 0, 100));
    }

    /// <summary>UiStrings key for the factor that most reduces this activity score.</summary>
    internal static string DominantFactorKey(string activity, NetworkStabilityMetrics metrics)
    {
        double latency = metrics.MedianLatencyMs ?? 0;
        double jitter = metrics.JitterMs ?? 0;
        double idle = metrics.IdleMedianMs ?? latency;
        double downLoad = metrics.DownloadLoadMedianMs ?? idle;
        double upLoad = metrics.UploadLoadMedianMs ?? idle;
        double bloat = Math.Max(0, Math.Max(downLoad, upLoad) - idle);

        var parts = activity switch
        {
            "games" => new (string Key, double Penalty)[]
            {
                ("latency", LatencyPenalty(latency, 30, 50, 80, 120, 8, 20, 35, 55)),
                ("jitter", JitterPenalty(jitter, 4, 10, 20, 8, 18, 32)),
                ("packet loss", metrics.LossPercent * 8),
                ("latency spikes", metrics.SpikeCount * 4),
                ("disconnects", metrics.DisconnectCount * 12),
                ("latency under load", Math.Min(30, Math.Max(0, bloat - 15) * 0.4))
            },
            "video" => new (string Key, double Penalty)[]
            {
                ("latency", LatencyPenalty(latency, 50, 80, 120, 180, 6, 14, 26, 42)),
                ("jitter", JitterPenalty(jitter, 8, 15, 30, 8, 18, 30)),
                ("packet loss", metrics.LossPercent * 10),
                ("latency spikes", metrics.SpikeCount * 3),
                ("disconnects", metrics.DisconnectCount * 14),
                ("latency under load", Math.Min(28, Math.Max(0, bloat - 20) * 0.35))
            },
            "streaming" => new (string Key, double Penalty)[]
            {
                ("latency", LatencyPenalty(latency, 80, 150, 250, 400, 4, 10, 18, 28)),
                ("jitter", JitterPenalty(jitter, 15, 30, 50, 4, 10, 18)),
                ("packet loss", metrics.LossPercent * 9),
                ("latency spikes", metrics.SpikeCount * 2),
                ("disconnects", metrics.DisconnectCount * 12),
                ("latency under load", Math.Min(24, Math.Max(0, Math.Max(0, downLoad - idle) - 30) * 0.3))
            },
            "work" => new (string Key, double Penalty)[]
            {
                ("latency", LatencyPenalty(latency, 50, 90, 140, 200, 5, 12, 22, 36)),
                ("jitter", JitterPenalty(jitter, 8, 16, 28, 6, 14, 24)),
                ("packet loss", metrics.LossPercent * 9),
                ("latency spikes", metrics.SpikeCount * 3),
                ("disconnects", metrics.DisconnectCount * 14),
                ("latency under load", Math.Min(26, Math.Max(0, bloat - 20) * 0.32))
            },
            _ => new (string Key, double Penalty)[]
            {
                ("latency", Math.Min(10, Math.Max(0, latency - 40) * 0.1)),
                ("jitter", metrics.JitterMs is double j ? Math.Min(20, Math.Max(0, j - 2) * 0.8) : 0),
                ("packet loss", Math.Min(40, metrics.LossPercent * 4)),
                ("latency spikes", Math.Min(15, metrics.SpikeCount * 3)),
                ("disconnects", Math.Min(30, metrics.DisconnectCount * 10)),
                ("latency under load", Math.Min(25, Math.Max(0, bloat - 10) * 0.25))
            }
        };

        var worst = parts.OrderByDescending(p => p.Penalty).First();
        return worst.Penalty < 1 ? "all measured factors" : worst.Key;
    }

    internal static string ActivityReasonKey(string activity) => activity switch
    {
        "games" => "Online games score reduced primarily by {0}",
        "video" => "Video calls score reduced primarily by {0}",
        "streaming" => "Streaming score reduced primarily by {0}",
        "work" => "Work from home score reduced primarily by {0}",
        _ => "Overall stability across {0}"
    };

    internal static double? Median(IReadOnlyList<double> values) => Percentile(values, 0.5);

    internal static double? Percentile(IReadOnlyList<double> values, double percentile)
    {
        if (values.Count == 0) return null;
        var sorted = values.OrderBy(v => v).ToArray();
        if (sorted.Length == 1) return sorted[0];
        double rank = Math.Clamp(percentile, 0, 1) * (sorted.Length - 1);
        int low = (int)Math.Floor(rank);
        int high = (int)Math.Ceiling(rank);
        if (low == high) return sorted[low];
        double weight = rank - low;
        return sorted[low] + ((sorted[high] - sorted[low]) * weight);
    }

    /// <summary>Mean absolute difference between consecutive successful round trips.</summary>
    internal static double? JitterMs(IReadOnlyList<double> successiveRtts)
    {
        if (successiveRtts.Count < 2) return successiveRtts.Count == 1 ? 0 : null;
        double sum = 0;
        for (int i = 1; i < successiveRtts.Count; i++)
            sum += Math.Abs(successiveRtts[i] - successiveRtts[i - 1]);
        return sum / (successiveRtts.Count - 1);
    }

    internal static int CountDisconnects(IReadOnlyList<NetworkStabilitySample> samples)
    {
        int disconnects = 0;
        int streak = 0;
        foreach (var sample in samples)
        {
            if (!sample.Success)
            {
                streak++;
                continue;
            }
            if (streak >= 2) disconnects++;
            streak = 0;
        }
        if (streak >= 2) disconnects++;
        return disconnects;
    }

    internal static int CountSpikes(
        IReadOnlyList<NetworkStabilitySample> samples,
        double? baselineMedianMs,
        double? jitterMs)
    {
        var rtts = SuccessRtts(samples, phase: null);
        double? median = baselineMedianMs ?? Median(rtts);
        if (median is not double baseline) return 0;
        double threshold = Math.Max(baseline + Math.Max(30, (jitterMs ?? 0) * 3), baseline * 2.5);
        return rtts.Count(rtt => rtt > threshold);
    }

    internal static string ScoreColorHex(int score, bool dark) => score switch
    {
        >= 75 => dark ? "#66BB6A" : "#1B7F3A",
        >= 55 => dark ? "#FFB74D" : "#B86E00",
        _ => dark ? "#EF5350" : "#C62828"
    };

    private static NetworkStabilityMetrics WithScore(this NetworkStabilityMetrics metrics, int score) =>
        new()
        {
            MedianLatencyMs = metrics.MedianLatencyMs,
            AverageLatencyMs = metrics.AverageLatencyMs,
            MinLatencyMs = metrics.MinLatencyMs,
            MaxLatencyMs = metrics.MaxLatencyMs,
            P95LatencyMs = metrics.P95LatencyMs,
            P99LatencyMs = metrics.P99LatencyMs,
            JitterMs = metrics.JitterMs,
            LossPercent = metrics.LossPercent,
            LostCount = metrics.LostCount,
            SampleCount = metrics.SampleCount,
            SuccessCount = metrics.SuccessCount,
            DisconnectCount = metrics.DisconnectCount,
            SpikeCount = metrics.SpikeCount,
            IdleMedianMs = metrics.IdleMedianMs,
            DownloadLoadMedianMs = metrics.DownloadLoadMedianMs,
            UploadLoadMedianMs = metrics.UploadLoadMedianMs,
            Score = score,
            StatusKey = StatusFromScore(score)
        };

    private static double LatencyPenalty(
        double latency, double t1, double t2, double t3, double t4,
        double p1, double p2, double p3, double p4)
    {
        if (latency <= t1) return 0;
        if (latency <= t2) return p1;
        if (latency <= t3) return p2;
        if (latency <= t4) return p3;
        return p4;
    }

    private static double JitterPenalty(
        double jitter, double t1, double t2, double t3,
        double p1, double p2, double p3)
    {
        if (jitter <= t1) return 0;
        if (jitter <= t2) return p1;
        if (jitter <= t3) return p2;
        return p3;
    }

    private static List<double> SuccessRtts(IReadOnlyList<NetworkStabilitySample> samples, NetworkStabilityPhase? phase)
    {
        var list = new List<double>();
        foreach (var sample in samples)
        {
            if (!sample.Success || sample.RoundtripMs is not double rtt) continue;
            if (phase is NetworkStabilityPhase wanted && sample.Phase != wanted) continue;
            list.Add(rtt);
        }
        return list;
    }

    private static NetworkStabilityProgress Progress(NetworkStabilityPhase phase, List<NetworkStabilitySample> samples) =>
        new(phase, samples.Count, ExpectedSampleCount(), samples.Count == 0 ? null : ComputeMetrics(samples));

    private static async Task CollectIdleAsync(
        List<NetworkStabilitySample> samples,
        IProgress<NetworkStabilityProgress>? progress,
        CancellationToken cancellationToken)
    {
        using var ping = new Ping();
        for (int i = 0; i < IdleSampleCount; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            samples.Add(await PingSampleAsync(ping, NetworkStabilityPhase.IdlePing, cancellationToken).ConfigureAwait(false));
            progress?.Report(Progress(NetworkStabilityPhase.IdlePing, samples));
            if (i < IdleSampleCount - 1)
                await Task.Delay(PingInterval, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task CollectLoadedAsync(
        NetworkStabilityPhase phase,
        Func<CancellationToken, Task<(double Mbps, long Bytes, double? LatencyMs)>> startLoad,
        List<NetworkStabilitySample> samples,
        IProgress<NetworkStabilityProgress>? progress,
        CancellationToken cancellationToken)
    {
        using var loadCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var loadTask = startLoad(loadCts.Token);
        using var ping = new Ping();
        try
        {
            while (!loadTask.IsCompleted)
            {
                cancellationToken.ThrowIfCancellationRequested();
                samples.Add(await PingSampleAsync(ping, phase, cancellationToken).ConfigureAwait(false));
                progress?.Report(Progress(phase, samples));
                var delay = Task.Delay(PingInterval, cancellationToken);
                var finished = await Task.WhenAny(loadTask, delay).ConfigureAwait(false);
                if (finished == loadTask) break;
                await delay.ConfigureAwait(false);
            }
            await loadTask.ConfigureAwait(false);
        }
        catch
        {
            loadCts.Cancel();
            try { await loadTask.ConfigureAwait(false); } catch { /* load error is rethrown below if the ping loop succeeded */ }
            throw;
        }
    }

    private static async Task<NetworkStabilitySample> PingSampleAsync(
        Ping ping,
        NetworkStabilityPhase phase,
        CancellationToken cancellationToken)
    {
        try
        {
            var sample = await NetworkSpeedTest.SendPingAsync(ping, PingTimeoutMs, cancellationToken).ConfigureAwait(false);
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
