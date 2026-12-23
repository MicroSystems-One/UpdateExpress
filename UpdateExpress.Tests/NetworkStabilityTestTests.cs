using System.IO;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class NetworkStabilityTestTests
{
    [Fact]
    public void Stability_test_reuses_the_speed_test_ping_host_and_load_duration()
    {
        Assert.Equal(NetworkSpeedTest.PingHost, NetworkStabilityTest.PingHost);
        Assert.Equal(NetworkSpeedTest.PhaseDuration, NetworkStabilityTest.LoadDuration);
    }

    [Fact]
    public void Median_jitter_percentiles_and_loss_come_from_the_samples()
    {
        var samples = new List<NetworkStabilitySample>
        {
            Ok(NetworkStabilityPhase.IdlePing, 10),
            Ok(NetworkStabilityPhase.IdlePing, 12),
            Ok(NetworkStabilityPhase.IdlePing, 11),
            Fail(NetworkStabilityPhase.IdlePing),
            Ok(NetworkStabilityPhase.IdlePing, 13)
        };

        var metrics = NetworkStabilityTest.ComputeMetrics(samples);
        Assert.Equal(5, metrics.SampleCount);
        Assert.Equal(4, metrics.SuccessCount);
        Assert.Equal(1, metrics.LostCount);
        Assert.Equal(20, metrics.LossPercent, 5);
        Assert.Equal(11.5, metrics.MedianLatencyMs!.Value, 5);
        Assert.Equal(10, metrics.MinLatencyMs!.Value, 5);
        Assert.Equal(13, metrics.MaxLatencyMs!.Value, 5);
        Assert.Equal(11.5, metrics.AverageLatencyMs!.Value, 5);
        Assert.Equal(5.0 / 3.0, metrics.JitterMs!.Value, 3);
        Assert.Equal(11.5, metrics.IdleMedianMs!.Value, 5);
    }

    [Fact]
    public void Disconnects_count_runs_of_two_or_more_lost_replies()
    {
        var samples = new[]
        {
            Ok(NetworkStabilityPhase.IdlePing, 10),
            Fail(NetworkStabilityPhase.IdlePing),
            Ok(NetworkStabilityPhase.IdlePing, 11),
            Fail(NetworkStabilityPhase.IdlePing),
            Fail(NetworkStabilityPhase.IdlePing),
            Fail(NetworkStabilityPhase.IdlePing),
            Ok(NetworkStabilityPhase.IdlePing, 12),
            Fail(NetworkStabilityPhase.IdlePing),
            Fail(NetworkStabilityPhase.IdlePing)
        };
        Assert.Equal(2, NetworkStabilityTest.CountDisconnects(samples));
        Assert.Equal(1, NetworkStabilityTest.CountDisconnects(
        [
            Fail(NetworkStabilityPhase.IdlePing),
            Fail(NetworkStabilityPhase.IdlePing)
        ]));
        Assert.Equal(0, NetworkStabilityTest.CountDisconnects(
        [
            Fail(NetworkStabilityPhase.IdlePing),
            Ok(NetworkStabilityPhase.IdlePing, 9)
        ]));
    }

    [Fact]
    public void Spikes_are_successful_replies_well_above_the_idle_baseline()
    {
        var samples = new List<NetworkStabilitySample>();
        for (int i = 0; i < 8; i++)
            samples.Add(Ok(NetworkStabilityPhase.IdlePing, 12));
        samples.Add(Ok(NetworkStabilityPhase.DownloadLoad, 80));
        samples.Add(Ok(NetworkStabilityPhase.DownloadLoad, 14));
        samples.Add(Ok(NetworkStabilityPhase.UploadLoad, 90));

        var metrics = NetworkStabilityTest.ComputeMetrics(samples);
        Assert.Equal(2, metrics.SpikeCount);
        Assert.Equal(12, metrics.IdleMedianMs!.Value, 5);
        Assert.Equal(47, metrics.DownloadLoadMedianMs!.Value, 5);
        Assert.Equal(90, metrics.UploadLoadMedianMs!.Value, 5);
    }

    [Fact]
    public void A_stable_low_latency_link_scores_high()
    {
        var metrics = NetworkStabilityTest.ComputeMetrics(StableSamples(idle: 12, down: 16, up: 14));
        Assert.InRange(metrics.Score, 90, 100);
        Assert.Equal("Excellent", metrics.StatusKey);
        Assert.Equal("Your connection is rock solid", NetworkStabilityTest.StatusSentenceKey(metrics.Score));
        Assert.InRange(metrics.GamesScore, 80, 100);
        Assert.InRange(metrics.VideoCallsScore, 80, 100);
        Assert.InRange(metrics.StreamingScore, 85, 100);
        Assert.InRange(metrics.WorkFromHomeScore, 80, 100);
    }

    [Fact]
    public void Packet_loss_disconnects_and_bufferbloat_lower_the_stability_score()
    {
        var stable = NetworkStabilityTest.ComputeMetrics(StableSamples(12, 16, 14));
        var lossy = StableSamples(12, 16, 14);
        for (int i = 0; i < 8; i++)
            lossy[i] = Fail(lossy[i].Phase);
        var lossMetrics = NetworkStabilityTest.ComputeMetrics(lossy);

        var bloated = NetworkStabilityTest.ComputeMetrics(StableSamples(12, 140, 90));
        var dropped = StableSamples(12, 16, 14);
        dropped[4] = Fail(NetworkStabilityPhase.IdlePing);
        dropped[5] = Fail(NetworkStabilityPhase.IdlePing);
        dropped[6] = Fail(NetworkStabilityPhase.IdlePing);
        var dropMetrics = NetworkStabilityTest.ComputeMetrics(dropped);

        Assert.True(lossMetrics.Score < stable.Score);
        Assert.True(bloated.Score < stable.Score);
        Assert.True(dropMetrics.Score < stable.Score);
        Assert.True(lossMetrics.Score < 80);
        Assert.Equal(NetworkStabilityTest.StatusFromScore(lossMetrics.Score), lossMetrics.StatusKey);
    }

    [Theory]
    [InlineData(100, "Excellent")]
    [InlineData(90, "Excellent")]
    [InlineData(89, "Good")]
    [InlineData(75, "Good")]
    [InlineData(74, "Fair")]
    [InlineData(55, "Fair")]
    [InlineData(54, "Poor")]
    [InlineData(35, "Poor")]
    [InlineData(34, "Unstable")]
    [InlineData(0, "Unstable")]
    public void Status_comes_from_the_zero_to_one_hundred_score(int score, string expected)
    {
        Assert.Equal(expected, NetworkStabilityTest.StatusFromScore(score));
    }

    [Fact]
    public void Games_are_stricter_about_jitter_and_spikes_than_streaming()
    {
        var samples = StableSamples(18, 22, 20);
        samples.Add(Ok(NetworkStabilityPhase.IdlePing, 70));
        samples.Add(Ok(NetworkStabilityPhase.IdlePing, 18));
        samples.Add(Ok(NetworkStabilityPhase.DownloadLoad, 75));
        var metrics = NetworkStabilityTest.ComputeMetrics(samples);

        Assert.True(metrics.GamesScore < metrics.StreamingScore);
        Assert.InRange(metrics.OverallScore, 0, 100);
        Assert.Equal(metrics.Score, metrics.OverallScore);
    }

    [Fact]
    public void Activity_scores_stay_inside_zero_to_one_hundred()
    {
        var bad = new List<NetworkStabilitySample>();
        for (int i = 0; i < 20; i++)
            bad.Add(i % 2 == 0 ? Fail(NetworkStabilityPhase.IdlePing) : Ok(NetworkStabilityPhase.IdlePing, 220));
        var metrics = NetworkStabilityTest.ComputeMetrics(bad);
        Assert.InRange(metrics.Score, 0, 100);
        Assert.InRange(metrics.GamesScore, 0, 100);
        Assert.InRange(metrics.VideoCallsScore, 0, 100);
        Assert.InRange(metrics.StreamingScore, 0, 100);
        Assert.InRange(metrics.WorkFromHomeScore, 0, 100);
        Assert.True(metrics.GamesScore <= metrics.StreamingScore);
    }

    [Fact]
    public void Empty_or_all_lost_samples_do_not_invent_a_score()
    {
        var empty = NetworkStabilityTest.ComputeMetrics([]);
        Assert.Equal(0, empty.Score);
        Assert.Null(empty.MedianLatencyMs);
        Assert.Equal("Unstable", empty.StatusKey);

        var lost = NetworkStabilityTest.ComputeMetrics(
        [
            Fail(NetworkStabilityPhase.IdlePing),
            Fail(NetworkStabilityPhase.IdlePing)
        ]);
        Assert.Equal(0, lost.Score);
        Assert.Equal(100, lost.LossPercent, 5);
        Assert.Equal(1, lost.DisconnectCount);
    }

    [Fact]
    public void Dominant_factor_names_the_largest_measured_penalty()
    {
        var metrics = NetworkStabilityTest.ComputeMetrics(StableSamples(12, 16, 14));
        Assert.Equal("all measured factors", NetworkStabilityTest.DominantFactorKey("overall", metrics));

        var jittery = StableSamples(12, 16, 14);
        for (int i = 0; i < jittery.Count; i += 2)
            jittery[i] = Ok(jittery[i].Phase, 48);
        var jitterMetrics = NetworkStabilityTest.ComputeMetrics(jittery);
        Assert.Equal("variation in response time (jitter)", NetworkStabilityTest.DominantFactorKey("games", jitterMetrics));
    }

    [Fact]
    public void Norwegian_strings_exist_for_the_stability_test_ui()
    {
        string[] keys =
        [
            "Internet test",
            "Internet stability test",
            "Measures response time, variation in response time (Jitter), packet loss, connection interruptions, and response time under download and upload load.",
            "Press Start to measure internet stability.",
            "Testing the internet connection",
            "Watch each measurement settle as the test runs",
            "Without load",
            "Response time (without load)",
            "Response time\n(without load)",
            "No ping replies during response time without load.",
            "Variation in response time\n(Jitter)",
            "Connection interruptions",
            "Delay spikes\n(highest response time)",
            "Delay spikes (highest response time)",
            "Response time\n(reference before load)",
            "Response time (reference before load)",
            "Response time during download\n(under load)",
            "Response time during upload\n(under load)",
            "Response time",
            "Variation in response time (Jitter)",
            "Packet loss",
            "When the connection is under load",
            "Stability report",
            "Test again",
            "Overall",
            "Online games",
            "Video calls",
            "Streaming",
            "Work from home",
            "Excellent",
            "Good",
            "Fair",
            "Poor",
            "Unstable",
            "ms"
        ];
        foreach (string key in keys)
        {
            Assert.True(UiStrings.Norwegian.ContainsKey(key), key);
            Assert.False(string.IsNullOrWhiteSpace(UiStrings.Norwegian[key]));
        }
        Assert.Equal("Internett-test", UiStrings.Norwegian["Internet test"]);
        Assert.Equal("Internett-stabilitetstest", UiStrings.Norwegian["Internet stability test"]);
        Assert.Equal("Tester internettilkoblingen", UiStrings.Norwegian["Testing the internet connection"]);
        Assert.Equal("Uten belastning", UiStrings.Norwegian["Without load"]);
        Assert.Equal("Responstid", UiStrings.Norwegian["Response time"]);
        Assert.Equal("Variasjon i responstid (Jitter)", UiStrings.Norwegian["Variation in response time (Jitter)"]);
        Assert.Equal("Variasjon i responstid\n(Jitter)", UiStrings.Norwegian["Variation in response time\n(Jitter)"]);
        Assert.Equal("Tilkoblingsbrudd", UiStrings.Norwegian["Connection interruptions"]);
        Assert.Equal("Forsinkelsestopper\n(høyeste responstid)", UiStrings.Norwegian["Delay spikes\n(highest response time)"]);
        Assert.Equal("Forsinkelsestopper (høyeste responstid)", UiStrings.Norwegian["Delay spikes (highest response time)"]);
        Assert.Equal("Når tilkoblingen er under belastning", UiStrings.Norwegian["When the connection is under load"]);
        Assert.Equal("Responstid", UiStrings.Norwegian["Response time"]);
        Assert.Equal("Responstid\n(uten belastning)", UiStrings.Norwegian["Response time\n(without load)"]);
        Assert.Equal("Responstid\n(referanse før belastning)", UiStrings.Norwegian["Response time\n(reference before load)"]);
        Assert.Equal("Response time\n(without load)", AppLanguage.ForLanguage("Response time\n(without load)", "en"));
        Assert.Equal("Response time\n(reference before load)", AppLanguage.ForLanguage("Response time\n(reference before load)", "en"));
        Assert.Equal("Responstid\n(uten belastning)", AppLanguage.ForLanguage("Response time\n(without load)", "no"));
        Assert.Equal("Responstid\n(referanse før belastning)", AppLanguage.ForLanguage("Response time\n(reference before load)", "no"));
        Assert.Equal("Responstid ved nedlasting\n(under belastning)", UiStrings.Norwegian["Response time during download\n(under load)"]);
        Assert.Equal("Responstid ved opplasting\n(under belastning)", UiStrings.Norwegian["Response time during upload\n(under load)"]);
        Assert.Equal("Responstid (uten belastning)", UiStrings.Norwegian["Response time (without load)"]);
        Assert.Equal("Pakketap", UiStrings.Norwegian["Packet loss"]);
        Assert.Equal("Ingen ping-svar under responstid uten belastning.", UiStrings.Norwegian["No ping replies during response time without load."]);
        Assert.Equal("Ingen ping-svar under responstid uten belastning.", UiStrings.Norwegian["No ping replies during the idle line."]);
        Assert.DoesNotContain("hvilelinjen", UiStrings.Norwegian["No ping replies during response time without load."]);
        Assert.DoesNotContain("hvilelinjen", UiStrings.Norwegian["No ping replies during the idle line."]);
        Assert.Equal("WAN-IP", UiStrings.Norwegian["WAN IP"]);
        Assert.Equal("Internettleverandør", UiStrings.Norwegian["Internet provider"]);
        Assert.Equal("Utilgjengelig", UiStrings.Norwegian["Unavailable"]);
    }

    [Fact]
    public void Hard_disk_status_label_replaces_the_old_health_wording()
    {
        Assert.False(UiStrings.Norwegian.ContainsKey("Harddrive health"));
        Assert.Equal("Harddisk status", UiStrings.Norwegian["Harddrive status"]);
        Assert.Equal("Harddisk status", AppLanguage.ForLanguage("Harddrive status", "no"));
        Assert.Equal("Harddrive status", AppLanguage.ForLanguage("Harddrive status", "en"));
        Assert.False(UiStrings.Norwegian.ContainsKey("Hard disk status"));
    }

    [Theory]
    [InlineData("ip=203.0.113.10\nts=1", "203.0.113.10")]
    [InlineData("203.0.113.44\n", "203.0.113.44")]
    [InlineData("2001:db8::1", "2001:db8::1")]
    [InlineData("ip=192.168.1.10", null)]
    [InlineData("not-an-ip", null)]
    [InlineData("", null)]
    public void Wan_ip_parser_accepts_public_addresses_only(string body, string? expected)
    {
        Assert.Equal(expected, WanIpLookup.Parse(body));
    }

    [Fact]
    public void Wan_ip_line_uses_localized_label_and_unavailable_state()
    {
        Assert.Contains("WAN IP: 203.0.113.10", WanIpLookup.FormatLine("203.0.113.10", norwegian: false));
        Assert.Contains("WAN-IP: 203.0.113.10", WanIpLookup.FormatLine("203.0.113.10", norwegian: true));
        Assert.Contains("WAN IP: Unavailable", WanIpLookup.FormatLine(null, norwegian: false));
        Assert.Contains("WAN-IP: Utilgjengelig", WanIpLookup.FormatLine(null, norwegian: true));
        Assert.Contains("Internet provider: Unavailable", WanIpLookup.FormatLine("203.0.113.10", norwegian: false));
        Assert.Contains("Internettleverandør: Utilgjengelig", WanIpLookup.FormatLine("203.0.113.10", norwegian: true));
    }

    [Theory]
    [InlineData("{\"ip\":\"203.0.113.10\",\"org\":\"AS64500 Example Telecom\"}", "Example Telecom")]
    [InlineData("isp=Example Fiber", "Example Fiber")]
    [InlineData("ip=203.0.113.10\nloc=NO", null)]
    [InlineData("{\"org\":\"\"}", null)]
    [InlineData("AS14618 Amazon.com, Inc.", "Amazon.com, Inc.")]
    public void Provider_parser_reads_org_or_isp_and_strips_the_asn(string body, string? expected)
    {
        Assert.Equal(expected, WanIpLookup.ParseProvider(body));
    }

    [Fact]
    public void Wan_identity_line_shows_provider_when_the_lookup_found_one()
    {
        var identity = new WanIdentity("203.0.113.10", "Example Telecom");
        Assert.Equal(
            "WAN IP: 203.0.113.10" + Environment.NewLine + "Internet provider: Example Telecom",
            WanIpLookup.FormatLine(identity, norwegian: false));
        Assert.Equal(
            "WAN-IP: 203.0.113.10" + Environment.NewLine + "Internettleverandør: Example Telecom",
            WanIpLookup.FormatLine(identity, norwegian: true));
        Assert.Contains("Internet provider: Unavailable", WanIpLookup.FormatLine(new WanIdentity("203.0.113.10", null), norwegian: false));
    }

    [Fact]
    public void Idle_baseline_labels_use_response_time_wording()
    {
        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "NetworkInternetView.xaml"));
        string code = File.ReadAllText(Path.Combine(root, "UpdateExpress", "NetworkInternetView.xaml.cs"));
        Assert.Contains("x:Name=\"LiveIdleLabel\" Text=\"Response time&#10;(reference before load)\"", xaml);
        Assert.Contains("x:Name=\"ResultIdleLabel\" Text=\"Response time (reference before load)\"", xaml);
        Assert.Contains("LiveIdleLabel.Text = T(\"Response time\\n(reference before load)\")", code);
        Assert.Contains("ResultIdleLabel.Text = T(\"Response time (reference before load)\")", code);
        Assert.Contains("x:Name=\"LiveLatencyLabel\" Text=\"Response time&#10;(without load)\"", xaml);
        Assert.Contains("x:Name=\"LiveJitterLabel\" Text=\"Variation in response time&#10;(Jitter)\"", xaml);
        Assert.Contains("x:Name=\"LiveDisconnectLabel\" Text=\"Connection interruptions\"", xaml);
        Assert.Contains("x:Name=\"LiveSpikeLabel\" Text=\"Delay spikes&#10;(highest response time)\"", xaml);
        Assert.Contains("x:Name=\"LiveDownLabel\" Text=\"Response time during download&#10;(under load)\"", xaml);
        Assert.Contains("x:Name=\"LiveUpLabel\" Text=\"Response time during upload&#10;(under load)\"", xaml);
        Assert.DoesNotContain("Idle line", xaml);
        Assert.DoesNotContain("Hvilelinje", xaml);
        Assert.DoesNotContain("Frakoblede forbindelser", xaml);
        Assert.DoesNotContain("Høyeste responstid (Toppverdi)", xaml);
        Assert.DoesNotContain("Disconnected connections", xaml);
        Assert.DoesNotContain("Highest response time (Peak value)", xaml);
        Assert.DoesNotContain("T(\"Idle line", code);
        Assert.DoesNotContain("Hvilelinje", File.ReadAllText(Path.Combine(root, "UpdateExpress", "Services", "Health", "HealthScreenPresentation.cs")));
        Assert.DoesNotContain("Hvilelinje", File.ReadAllText(Path.Combine(root, "UpdateExpress", "Services", "HealthStatusPdfReport.cs")));
        Assert.DoesNotContain("Idle line", File.ReadAllText(Path.Combine(root, "UpdateExpress", "Services", "Health", "HealthScreenPresentation.cs")));
        Assert.DoesNotContain("Idle line", File.ReadAllText(Path.Combine(root, "UpdateExpress", "Services", "HealthStatusPdfReport.cs")));
        Assert.DoesNotContain("Hvilelinje", File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.HealthStatus.cs")));
        Assert.Contains("No ping replies during response time without load.", code);
        Assert.DoesNotContain("hvilelinjen", File.ReadAllText(Path.Combine(root, "UpdateExpress", "Services", "UiStrings.cs")));
        Assert.DoesNotContain("No ping replies during the idle line.", File.ReadAllText(Path.Combine(root, "UpdateExpress", "Services", "NetworkStabilityTest.cs")));
        Assert.DoesNotContain("No ping replies during the idle line.", File.ReadAllText(Path.Combine(root, "UpdateExpress", "Services", "NetworkInternetTest.cs")));
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "UpdateExpress", "MainWindow.xaml")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("UpdateExpress repo root");
    }

    private static List<NetworkStabilitySample> StableSamples(double idle, double down, double up)
    {
        var samples = new List<NetworkStabilitySample>();
        for (int i = 0; i < 12; i++)
            samples.Add(Ok(NetworkStabilityPhase.IdlePing, idle + (i % 3) * 0.4));
        for (int i = 0; i < 10; i++)
            samples.Add(Ok(NetworkStabilityPhase.DownloadLoad, down + (i % 3) * 0.3));
        for (int i = 0; i < 10; i++)
            samples.Add(Ok(NetworkStabilityPhase.UploadLoad, up + (i % 3) * 0.3));
        return samples;
    }

    private static NetworkStabilitySample Ok(NetworkStabilityPhase phase, double rtt) =>
        new(phase, true, rtt);

    private static NetworkStabilitySample Fail(NetworkStabilityPhase phase) =>
        new(phase, false, null);
}
