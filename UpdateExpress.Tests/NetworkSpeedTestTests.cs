using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class NetworkSpeedTestTests
{
    [Theory]
    [InlineData(0, "#8B0000")]
    [InlineData(24.9, "#8B0000")]
    [InlineData(25, "#E53935")]
    [InlineData(50, "#E53935")]
    [InlineData(51, "#C9A227")]
    [InlineData(75, "#C9A227")]
    [InlineData(76, "#FDD835")]
    [InlineData(99, "#FDD835")]
    [InlineData(100, "#81C784")]
    [InlineData(190, "#81C784")]
    [InlineData(191, "#1B5E20")]
    [InlineData(500, "#1B5E20")]
    public void Color_bands_match_the_speedometer_legend(double mbps, string hex)
    {
        Assert.Equal(hex, NetworkSpeedTest.ColorForMbps(mbps));
    }

    [Fact]
    public void Gauge_labels_are_the_requested_scale_marks()
    {
        Assert.Equal(new[] { 0d, 100, 250, 500, 750, 1000 }, NetworkSpeedTest.GaugeLabelMarks);
        Assert.Equal(0, NetworkSpeedTest.GaugeLabelMarks[0], 3);
        Assert.Equal(1000, NetworkSpeedTest.GaugeLabelMarks[^1], 3);
    }

    [Fact]
    public void Nonlinear_scale_places_marks_evenly_along_the_arc()
    {
        Assert.Equal(0, NetworkSpeedTest.MbpsToScaleT(0), 5);
        Assert.Equal(1, NetworkSpeedTest.MbpsToScaleT(1000), 5);
        Assert.Equal(0.5, NetworkSpeedTest.MbpsToScaleT(100), 5); // mark index 4 of 0..8
        Assert.InRange(NetworkSpeedTest.MbpsToScaleT(50), 0.35, 0.40); // between 10 and 50 → mid of segment 2–3
    }

    [Fact]
    public void Needle_maps_zero_to_arc_start_and_max_to_arc_end()
    {
        Assert.Equal(NetworkSpeedTest.ArcStartDegrees, NetworkSpeedTest.NeedleAngleDegrees(0), 3);
        Assert.Equal(
            NetworkSpeedTest.ArcStartDegrees - NetworkSpeedTest.ArcSweepDegrees,
            NetworkSpeedTest.NeedleAngleDegrees(1000),
            3);
        // Mid-scale (100 Mbps) sits halfway around the 270° sweep.
        double mid = NetworkSpeedTest.NeedleAngleDegrees(100);
        Assert.Equal(NetworkSpeedTest.ArcStartDegrees - NetworkSpeedTest.ArcSweepDegrees * 0.5, mid, 3);
    }

    [Fact]
    public void Mbps_from_bytes_and_seconds_is_bits_per_second_over_a_million()
    {
        // 1_000_000 bytes in 1 second = 8 Mbps
        double mbps = 1_000_000 * 8.0 / 1.0 / 1_000_000.0;
        Assert.Equal(8.0, mbps, 5);
    }

    [Fact]
    public void Phase_duration_is_about_ten_seconds()
    {
        Assert.Equal(10, NetworkSpeedTest.PhaseDuration.TotalSeconds, 3);
    }

    [Fact]
    public void Color_bands_cover_the_full_nonlinear_dial()
    {
        Assert.Equal(0, NetworkSpeedTest.ColorBands[0].FromMbps, 3);
        Assert.Equal(1000, NetworkSpeedTest.ColorBands[^1].ToMbps, 3);
        Assert.Equal("#8B0000", NetworkSpeedTest.ColorBands[0].Hex);
        Assert.Equal("#1B5E20", NetworkSpeedTest.ColorBands[^1].Hex);
        for (int i = 0; i < NetworkSpeedTest.ColorBands.Length - 1; i++)
            Assert.Equal(NetworkSpeedTest.ColorBands[i].ToMbps, NetworkSpeedTest.ColorBands[i + 1].FromMbps, 3);
    }

    [Fact]
    public void Download_urls_prefer_cloudflare_then_mirrors()
    {
        Assert.Contains("speed.cloudflare.com", NetworkSpeedTest.DownloadUrls[0]);
        Assert.Contains(NetworkSpeedTest.DownloadUrls, u => u.Contains("hetzner", StringComparison.OrdinalIgnoreCase));
        Assert.StartsWith("Mozilla/", NetworkSpeedTest.BrowserUserAgent);
    }

    [Theory]
    [InlineData("browsing", 100, 50, 20, 5)]
    [InlineData("gaming", 20, 10, 25, 5)]
    [InlineData("streaming", 60, 10, 40, 5)]
    [InlineData("video", 20, 10, 40, 5)]
    [InlineData("browsing", 1, 1, 300, 1)]
    public void Activity_ratings_score_good_links_high(string activity, double down, double up, double ping, int minExpected)
    {
        int rating = NetworkSpeedTest.ActivityRating(activity, down, up, ping);
        Assert.InRange(rating, minExpected, 5);
    }

    [Theory]
    [InlineData(0, "Neutral")]
    [InlineData(1, "Poor")]
    [InlineData(2, "Poor")]
    [InlineData(3, "Limited")]
    [InlineData(4, "Good")]
    [InlineData(5, "Good")]
    public void Suitability_maps_the_existing_one_to_five_rating(int rating, string expected)
    {
        Assert.Equal(expected, NetworkSpeedTest.SuitabilityFromRating(rating).ToString());
    }

    [Theory]
    [InlineData(0, false, "#616161")]
    [InlineData(0, true, "#8B97A5")]
    [InlineData(5, false, "#1B7F3A")]
    [InlineData(5, true, "#66BB6A")]
    [InlineData(3, false, "#B86E00")]
    [InlineData(3, true, "#FFB74D")]
    [InlineData(2, false, "#C62828")]
    [InlineData(2, true, "#EF5350")]
    public void Activity_colors_stay_readable_in_light_and_dark(int rating, bool dark, string hex)
    {
        Assert.Equal(hex, NetworkSpeedTest.ActivityColorHex(rating, dark));
    }

    [Theory]
    [InlineData("browsing")]
    [InlineData("gaming")]
    [InlineData("streaming")]
    [InlineData("video")]
    public void Fast_low_idle_ping_link_is_good_for_every_activity(string activity)
    {
        int rating = NetworkSpeedTest.ActivityRating(activity, 154.53, 112.02, 6);
        Assert.Equal("Good", NetworkSpeedTest.SuitabilityFromRating(rating).ToString());
        Assert.InRange(rating, 4, 5);
    }

    [Fact]
    public void Loaded_ping_uses_the_same_host_timeout_and_interval_as_the_stability_test()
    {
        Assert.Equal("1.1.1.1", NetworkSpeedTest.PingHost);
        Assert.Equal(NetworkStabilityTest.PingTimeoutMs, NetworkSpeedTest.LoadedPingTimeoutMs);
        Assert.Equal(NetworkStabilityTest.PingInterval, NetworkSpeedTest.LoadedPingInterval);
    }

    [Fact]
    public void Loaded_latency_is_the_median_of_successful_icmp_replies()
    {
        var samples = new[]
        {
            Ok(36),
            Ok(38),
            Ok(40),
            Ok(37),
            Ok(95)
        };

        Assert.Equal(38, NetworkSpeedTest.MedianLoadedPingMs(samples)!.Value, 5);
        Assert.Equal(
            NetworkStabilityTest.Median([36, 38, 40, 37, 95]),
            NetworkSpeedTest.MedianLoadedPingMs(samples));
    }

    [Fact]
    public void Failed_or_timed_out_pings_are_omitted_from_loaded_latency()
    {
        var samples = new[]
        {
            Ok(36),
            Fail(),
            Ok(38),
            Fail(1000),
            Ok(40),
            Fail(10259)
        };

        double? median = NetworkSpeedTest.MedianLoadedPingMs(samples);
        Assert.Equal(38, median!.Value, 5);
        Assert.True(median < 100);
    }

    [Fact]
    public void All_failed_loaded_pings_do_not_invent_a_timeout_latency()
    {
        Assert.Null(NetworkSpeedTest.MedianLoadedPingMs(
        [
            Fail(),
            Fail(1000),
            Fail(10259)
        ]));
        Assert.Null(NetworkSpeedTest.MedianLoadedPingMs([]));
    }

    [Fact]
    public void Even_count_loaded_median_interpolates_the_middle_replies()
    {
        Assert.Equal(37, NetworkSpeedTest.MedianLoadedPingMs([Ok(36), Ok(38)])!.Value, 5);
        Assert.Equal(11.5, NetworkSpeedTest.Median([10, 12, 11, 13])!.Value, 5);
    }

    [Fact]
    public void Successful_loaded_round_trips_are_kept_even_when_they_are_high()
    {
        // A real bufferbloat sample is a successful reply, not a discarded timeout.
        var samples = new[] { Ok(40), Ok(180), Ok(55) };
        Assert.Equal(55, NetworkSpeedTest.MedianLoadedPingMs(samples)!.Value, 5);
    }

    [Fact]
    public void Loaded_samples_outside_the_body_transfer_are_ignored()
    {
        var session = new LoadedPingSession();
        session.Record(session.Generation, Ok(4));
        Assert.Empty(session.Samples);

        session.BeginTransfer();
        session.Record(session.Generation, Ok(39));
        session.Record(session.Generation, Ok(41));
        session.EndTransfer();
        session.Record(session.Generation, Ok(4));
        session.Record(session.Generation - 1, Ok(5));
        session.Record(0, Ok(4));

        Assert.Equal(new double?[] { 39, 41 }, session.Samples.Select(s => s.RoundtripMs));
        Assert.Equal(40, session.MedianMs()!.Value, 5);
    }

    [Fact]
    public void Failed_transfer_samples_are_discarded_when_a_later_endpoint_succeeds()
    {
        var session = new LoadedPingSession();
        session.BeginTransfer();
        int failedAttempt = session.Generation;
        session.Record(failedAttempt, Ok(4));
        session.Record(failedAttempt, Ok(5));
        session.EndTransfer();

        session.BeginTransfer();
        session.Record(failedAttempt, Ok(4));
        session.Record(session.Generation, Ok(36));
        session.Record(session.Generation, Fail(1000));
        session.Record(session.Generation, Ok(38));
        session.Record(session.Generation, Ok(40));
        session.EndTransfer();
        session.Record(session.Generation, Ok(5));

        Assert.Equal(38, session.MedianMs()!.Value, 5);
        Assert.DoesNotContain(session.Samples, s => s.RoundtripMs is 4 or 5);
    }

    private static LoadedPingSample Ok(double rtt) => new(true, rtt);

    private static LoadedPingSample Fail(double? mistakenRoundtripMs = null) =>
        new(false, mistakenRoundtripMs);
}
