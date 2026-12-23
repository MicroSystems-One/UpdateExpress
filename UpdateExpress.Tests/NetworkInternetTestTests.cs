using System.Diagnostics;
using System.IO;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class NetworkInternetTestTests
{
    [Fact]
    public void Internet_test_is_guaranteed_to_last_at_least_thirty_seconds()
    {
        Assert.Equal(10, NetworkSpeedTest.PhaseDuration.TotalSeconds, 3);
        Assert.Equal(12, NetworkInternetTest.TransferDuration.TotalSeconds, 3);
        Assert.True(NetworkInternetTest.GuaranteedDuration >= NetworkInternetTest.MinimumDuration);
        Assert.Equal(30, NetworkInternetTest.MinimumDuration.TotalSeconds, 3);
        Assert.Equal(TimeSpan.FromSeconds(8), NetworkInternetTest.RemainingMinimum(TimeSpan.FromSeconds(22)));
        Assert.Equal(TimeSpan.Zero, NetworkInternetTest.RemainingMinimum(TimeSpan.FromSeconds(30)));
        Assert.Equal(
            NetworkInternetTest.IdleSampleCount + 2 * (int)Math.Round(NetworkInternetTest.TransferDuration.TotalMilliseconds / NetworkStabilityTest.PingInterval.TotalMilliseconds),
            NetworkInternetTest.ExpectedSampleCount());
    }

    [Fact]
    public async Task Download_continues_after_early_eof_until_the_duration()
    {
        var payload = new byte[8 * 1024];
        int reopens = 0;
        var sw = Stopwatch.StartNew();
        long total = await NetworkSpeedTest.ReadDownloadBodyAsync(
            new MemoryStream(payload),
            _ =>
            {
                reopens++;
                return Task.FromResult<Stream>(new MemoryStream(payload));
            },
            TimeSpan.FromSeconds(1),
            onLiveMbps: null,
            CancellationToken.None);
        sw.Stop();

        Assert.True(sw.Elapsed >= TimeSpan.FromSeconds(1), $"download ended after {sw.Elapsed.TotalSeconds:0.###} s");
        Assert.True(reopens >= 1, "early EOF must request another download body");
        Assert.True(total > payload.Length);
    }

    [Fact]
    public async Task Download_without_reopen_still_stops_on_early_eof()
    {
        var sw = Stopwatch.StartNew();
        long total = await NetworkSpeedTest.ReadDownloadBodyAsync(
            new MemoryStream(new byte[1024]),
            reopen: null,
            TimeSpan.FromSeconds(2),
            onLiveMbps: null,
            CancellationToken.None);
        sw.Stop();

        Assert.Equal(1024, total);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void Combined_result_uses_one_sample_list_for_speed_and_stability()
    {
        var samples = CombinedSamples(
            idle: [4, 6, 5],
            download: [Ok(36), Fail(), Ok(38), Ok(40)],
            upload: [Ok(32), Ok(34), Fail(1000), Ok(35)]);

        var result = NetworkInternetTest.Compose(samples, downloadMbps: 109.38, uploadMbps: 127.91, 1000, 2000);

        Assert.True(result.Succeeded);
        Assert.Equal(5, result.Speed.IdlePingMs!.Value, 5);
        Assert.Equal(38, result.Speed.DownloadLatencyMs!.Value, 5);
        Assert.Equal(34, result.Speed.UploadLatencyMs!.Value, 5);
        Assert.Equal(109.38, result.Speed.DownloadMbps!.Value, 5);
        Assert.Equal(127.91, result.Speed.UploadMbps!.Value, 5);

        var metrics = result.Stability.Metrics!;
        Assert.Equal(5, metrics.IdleMedianMs!.Value, 5);
        Assert.Equal(38, metrics.DownloadLoadMedianMs!.Value, 5);
        Assert.Equal(34, metrics.UploadLoadMedianMs!.Value, 5);
        Assert.Equal(result.Speed.DownloadLatencyMs, metrics.DownloadLoadMedianMs);
        Assert.Equal(result.Speed.UploadLatencyMs, metrics.UploadLoadMedianMs);
        Assert.True(metrics.Score > 0);
        Assert.True(metrics.SampleCount >= 10);
        Assert.InRange(metrics.OverallScore, 0, 100);
        Assert.InRange(metrics.GamesScore, 0, 100);
        Assert.InRange(metrics.VideoCallsScore, 0, 100);
        Assert.InRange(metrics.StreamingScore, 0, 100);
        Assert.InRange(metrics.WorkFromHomeScore, 0, 100);
    }

    [Fact]
    public void Failed_loaded_pings_stay_out_of_speed_latency_and_count_as_stability_loss()
    {
        var samples = CombinedSamples(
            idle: [10, 12, 11],
            download: [Ok(40), Fail(), Fail(10259), Ok(42)],
            upload: [Ok(30), Ok(31)]);

        var result = NetworkInternetTest.Compose(samples, 80, 40);

        Assert.Equal(41, result.Speed.DownloadLatencyMs!.Value, 5);
        Assert.True(result.Speed.DownloadLatencyMs < 100);
        Assert.Equal(2, result.Stability.Metrics!.LostCount);
        Assert.True(result.Stability.Metrics.LossPercent > 0);
    }

    [Fact]
    public void All_failed_loaded_pings_do_not_invent_a_timeout_latency()
    {
        var samples = CombinedSamples(
            idle: [8, 9],
            download: [Fail(), Fail(1000)],
            upload: [Fail(10259)]);

        var result = NetworkInternetTest.Compose(samples, 50, 20);

        Assert.Null(result.Speed.DownloadLatencyMs);
        Assert.Null(result.Speed.UploadLatencyMs);
        Assert.Null(result.Stability.Metrics!.DownloadLoadMedianMs);
        Assert.Null(result.Stability.Metrics.UploadLoadMedianMs);
    }

    [Fact]
    public void Replace_phase_keeps_only_the_latest_body_transfer_samples()
    {
        var samples = new List<NetworkStabilitySample>
        {
            OkIdle(4),
            new(NetworkStabilityPhase.DownloadLoad, true, 4),
            new(NetworkStabilityPhase.DownloadLoad, true, 5)
        };

        NetworkInternetTest.ReplacePhase(
            samples,
            NetworkStabilityPhase.DownloadLoad,
            [new LoadedPingSample(true, 39), new LoadedPingSample(true, 41)]);

        Assert.Equal(new double?[] { 4, 39, 41 }, samples.Select(s => s.RoundtripMs));
        var result = NetworkInternetTest.Compose(samples, 90, 70);
        Assert.Equal(40, result.Speed.DownloadLatencyMs!.Value, 5);
        Assert.DoesNotContain(samples, s => s.Phase == NetworkStabilityPhase.DownloadLoad && s.RoundtripMs is 4 or 5);
    }

    [Fact]
    public void Combined_session_still_uses_the_body_transfer_ping_window()
    {
        var session = new LoadedPingSession();
        session.Record(session.Generation, new LoadedPingSample(true, 4));
        session.BeginTransfer();
        session.Record(session.Generation, new LoadedPingSample(true, 39));
        session.Record(session.Generation, new LoadedPingSample(true, 41));
        session.EndTransfer();
        session.Record(session.Generation, new LoadedPingSample(true, 4));

        var samples = new List<NetworkStabilitySample> { OkIdle(5), OkIdle(5) };
        NetworkInternetTest.ReplacePhase(samples, NetworkStabilityPhase.DownloadLoad, session.Samples);
        var result = NetworkInternetTest.Compose(samples, 100, 80);

        Assert.Equal(40, result.Speed.DownloadLatencyMs!.Value, 5);
        Assert.Equal(40, result.Stability.Metrics!.DownloadLoadMedianMs!.Value, 5);
        Assert.DoesNotContain(session.Samples, s => s.RoundtripMs is 4);
    }

    [Fact]
    public void Idle_baseline_with_no_replies_keeps_throughput_and_marks_ping_unavailable()
    {
        var samples = new List<NetworkStabilitySample>
        {
            new(NetworkStabilityPhase.IdlePing, false, null),
            new(NetworkStabilityPhase.IdlePing, false, null),
            new(NetworkStabilityPhase.DownloadLoad, false, null),
            new(NetworkStabilityPhase.UploadLoad, false, null)
        };

        var result = NetworkInternetTest.Compose(samples, 90, 70, 1000, 2000);

        Assert.True(result.Succeeded);
        Assert.True(result.Speed.Succeeded);
        Assert.False(result.Stability.Succeeded);
        Assert.Null(result.Stability.Metrics);
        Assert.Null(result.Speed.IdlePingMs);
        Assert.Null(result.Speed.DownloadLatencyMs);
        Assert.Null(result.Speed.UploadLatencyMs);
        Assert.Equal(90, result.Speed.DownloadMbps!.Value, 5);
        Assert.Equal(70, result.Speed.UploadMbps!.Value, 5);
        Assert.Equal("No ping replies during response time without load.", result.Stability.Error);
        Assert.Equal("Ingen ping-svar under responstid uten belastning.", UiStrings.Norwegian["No ping replies during response time without load."]);
        Assert.Equal("No ping replies during response time without load.", AppLanguage.ForLanguage("No ping replies during response time without load.", "en"));
        Assert.Equal("Ingen ping-svar under responstid uten belastning.", AppLanguage.ForLanguage("No ping replies during response time without load.", "no"));
        Assert.DoesNotContain("hvilelinjen", UiStrings.Norwegian["No ping replies during response time without load."]);
        Assert.True(string.IsNullOrWhiteSpace(result.Error));
    }

    [Fact]
    public void Missing_throughput_still_fails_when_idle_ping_also_has_no_replies()
    {
        var samples = new List<NetworkStabilitySample>
        {
            new(NetworkStabilityPhase.IdlePing, false, null)
        };

        var result = NetworkInternetTest.Compose(samples, null, null);
        Assert.False(result.Succeeded);
        Assert.False(result.Speed.Succeeded);
        Assert.Equal("Measurement failed.", result.Error);
    }

    [Fact]
    public async Task Concurrent_sample_writes_and_metric_snapshots_stay_consistent()
    {
        var samples = new NetworkInternetSamples();
        samples.Add(new NetworkStabilitySample(NetworkStabilityPhase.IdlePing, true, 8));
        samples.Add(new NetworkStabilitySample(NetworkStabilityPhase.IdlePing, true, 9));

        const int rounds = 400;
        var writer = Task.Run(() =>
        {
            for (int i = 0; i < rounds; i++)
            {
                samples.ReplacePhase(
                    NetworkStabilityPhase.DownloadLoad,
                    [
                        new LoadedPingSample(true, 30 + (i % 5)),
                        new LoadedPingSample(false, null),
                        new LoadedPingSample(true, 34 + (i % 3))
                    ]);
                samples.ReplacePhase(
                    NetworkStabilityPhase.UploadLoad,
                    [
                        new LoadedPingSample(true, 28 + (i % 4)),
                        new LoadedPingSample(true, 31 + (i % 2))
                    ]);
            }
        });
        var reader = Task.Run(() =>
        {
            for (int i = 0; i < rounds; i++)
            {
                var snapshot = samples.Snapshot();
                var result = NetworkInternetTest.Compose(snapshot, 80, 40);
                Assert.True(result.Speed.Succeeded);
                if (result.Stability.Metrics is { } metrics)
                    Assert.True(metrics.SampleCount >= 2);
            }
        });

        await Task.WhenAll(writer, reader);

        var final = NetworkInternetTest.Compose(samples.Snapshot(), 80, 40);
        Assert.True(final.Succeeded);
        Assert.Equal(8.5, final.Speed.IdlePingMs!.Value, 5);
        Assert.NotNull(final.Speed.DownloadLatencyMs);
        Assert.NotNull(final.Speed.UploadLatencyMs);
        Assert.DoesNotContain(samples.Snapshot(), s => s.Phase == NetworkStabilityPhase.DownloadLoad && s.RoundtripMs is null && s.Success);
    }

    [Fact]
    public void Norwegian_strings_exist_for_the_combined_internet_test()
    {
        Assert.Equal("Siste 5 målinger", UiStrings.Norwegian["Last 5 measurements"]);
        Assert.Equal("Last 5 measurements", AppLanguage.ForLanguage("Last 5 measurements", "en"));
        Assert.Equal("Nedlasting (~12 s)…", UiStrings.Norwegian["Download (~12 s)…"]);
        Assert.Equal("Opplasting (~12 s)…", UiStrings.Norwegian["Upload (~12 s)…"]);
        Assert.Equal("Internett-test", UiStrings.Norwegian["Internet test"]);
        Assert.Equal("Internet test", AppLanguage.ForLanguage("Internet test", "en"));
        Assert.Equal("Internett-test", AppLanguage.ForLanguage("Internet test", "no"));
        Assert.Equal("Response time during download (under load)", AppLanguage.ForLanguage("Response time during download (under load)", "en"));
        Assert.Equal("Response time during upload (under load)", AppLanguage.ForLanguage("Response time during upload (under load)", "en"));
        Assert.Equal("Responstid ved nedlasting (under belastning)", AppLanguage.ForLanguage("Response time during download (under load)", "no"));
        Assert.Equal("Responstid ved opplasting (under belastning)", AppLanguage.ForLanguage("Response time during upload (under load)", "no"));
        Assert.Equal("Responstid ved nedlasting (under belastning)", UiStrings.Norwegian["Response time during download (under load)"]);
        Assert.Equal("Responstid ved opplasting (under belastning)", UiStrings.Norwegian["Response time during upload (under load)"]);
        Assert.Equal(
            "Måler nedlastings- og opplastingshastighet, responstid uten belastning, responstid ved nedlasting og opplasting og tilkoblingsstabilitet i én kjøring.",
            UiStrings.Norwegian["Measures download and upload speed, response time without load, response time during download and upload, and connection stability in one run."]);
        Assert.Equal(
            "Measures download and upload speed, response time without load, response time during download and upload, and connection stability in one run.",
            AppLanguage.ForLanguage("Measures download and upload speed, response time without load, response time during download and upload, and connection stability in one run.", "en"));
        string[] keys =
        [
            "Internet test",
            "Measures download and upload speed, response time without load, response time during download and upload, and connection stability in one run.",
            "Press Start to run the internet test.",
            "Response time during download (under load)",
            "Response time during upload (under load)",
            "Done. Down {0} MB · Up {1} MB. {2} samples, score {3}.",
            "Done. Down {0} MB · Up {1} MB. Ping and stability unavailable.",
            "Ping and stability unavailable.",
            "Unavailable",
            "Download",
            "Upload",
            "Response time (without load)",
            "Without load",
            "Response time under load",
            "Packet loss",
            "Variation in response time (Jitter)",
            "Connection interruptions",
            "Delay spikes (highest response time)",
            "Scores by activity",
            "WAN IP",
            "Internet provider"
        ];
        foreach (string key in keys)
        {
            Assert.True(UiStrings.Norwegian.ContainsKey(key), key);
            Assert.False(string.IsNullOrWhiteSpace(UiStrings.Norwegian[key]));
        }
    }

    private static List<NetworkStabilitySample> CombinedSamples(
        double[] idle,
        LoadedPingSample[] download,
        LoadedPingSample[] upload)
    {
        var samples = new List<NetworkStabilitySample>();
        foreach (double rtt in idle)
            samples.Add(OkIdle(rtt));
        foreach (var sample in download)
            samples.Add(new NetworkStabilitySample(NetworkStabilityPhase.DownloadLoad, sample.Success, sample.RoundtripMs));
        foreach (var sample in upload)
            samples.Add(new NetworkStabilitySample(NetworkStabilityPhase.UploadLoad, sample.Success, sample.RoundtripMs));
        return samples;
    }

    private static NetworkStabilitySample OkIdle(double rtt) =>
        new(NetworkStabilityPhase.IdlePing, true, rtt);

    private static LoadedPingSample Ok(double rtt) => new(true, rtt);

    private static LoadedPingSample Fail(double? mistakenRoundtripMs = null) =>
        new(false, mistakenRoundtripMs);
}
