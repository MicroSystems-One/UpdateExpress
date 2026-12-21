using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class InternetTestAssessorTests
{
    [Fact]
    public void Same_bandwidth_scores_lower_with_more_employees()
    {
        var result = Succeeded(downloadMbps: 50, uploadMbps: 50, idlePingMs: 20);

        var forOne = InternetTestAssessor.Assess(result, employeeCount: 1);
        var forTen = InternetTestAssessor.Assess(result, employeeCount: 10);

        Assert.True(forOne.Score > forTen.Score,
            $"Expected 1-user score {forOne.Score} > 10-user score {forTen.Score}");
        Assert.Equal(1, forOne.EmployeeCount);
        Assert.Equal(10, forTen.EmployeeCount);
        Assert.InRange(forOne.Score, 0, 100);
        Assert.InRange(forTen.Score, 0, 100);
    }

    [Fact]
    public void Fifty_fifty_is_acceptable_for_few_users_but_not_ten()
    {
        var result = Succeeded(downloadMbps: 50, uploadMbps: 50, idlePingMs: 15,
            downLoadMs: 25, upLoadMs: 25);

        var smallOffice = InternetTestAssessor.Assess(result, 3);
        var busyOffice = InternetTestAssessor.Assess(result, 10);

        Assert.True(smallOffice.Score >= 50, $"3-user score was {smallOffice.Score}");
        Assert.True(busyOffice.Score < smallOffice.Score);
        Assert.Contains(busyOffice.Recommendations, r =>
            r.Key.Contains("Upgrade the shared internet plan", StringComparison.Ordinal)
            || r.Key.Contains("Per-user download", StringComparison.Ordinal)
            || r.Key.Contains("aim for", StringComparison.Ordinal));
    }

    [Fact]
    public void Recommendations_scale_targets_by_employee_count()
    {
        Assert.Equal(100, InternetTestAssessor.RecommendedDownloadMbps("Browsing", 10));
        Assert.Equal(250, InternetTestAssessor.RecommendedDownloadMbps("Streaming", 10));
        Assert.Equal(50, InternetTestAssessor.RecommendedUploadMbps("Video calls", 10));
        Assert.Equal(10, InternetTestAssessor.RecommendedDownloadMbps("Browsing", 1));
    }

    [Fact]
    public void Perfect_link_for_one_user_can_reach_100()
    {
        var result = Succeeded(
            downloadMbps: 500,
            uploadMbps: 200,
            idlePingMs: 8,
            downLoadMs: 12,
            upLoadMs: 12,
            jitterMs: 1,
            lossPercent: 0);

        var assessment = InternetTestAssessor.Assess(result, 1);
        Assert.True(assessment.Score >= 90, $"Score was {assessment.Score}");
        Assert.Equal(HealthStatusLevel.Good, assessment.Level);
    }

    [Fact]
    public void Failed_test_is_critical_with_zero_score()
    {
        var assessment = InternetTestAssessor.Assess(
            new NetworkInternetResult { Error = "Cancelled" },
            2);
        Assert.Equal(0, assessment.Score);
        Assert.Equal(HealthStatusLevel.Critical, assessment.Level);
        Assert.NotEmpty(assessment.Recommendations);
    }

    [Fact]
    public void ToHealthItem_uses_performance_id()
    {
        var assessment = InternetTestAssessor.Assess(Succeeded(80, 40, 20), 2);
        var item = InternetTestAssessor.ToHealthItem(assessment);
        Assert.Equal(InternetTestAssessor.IdInternetPerformance, item.Id);
        Assert.Equal(assessment.Level, item.Level);
        Assert.Equal(assessment.StatusKey, item.StatusKey);
        Assert.NotNull(item.ScorePoints);
    }

    [Fact]
    public void ClampEmployees_bounds_input()
    {
        Assert.Equal(1, InternetTestAssessor.ClampEmployees(0));
        Assert.Equal(1, InternetTestAssessor.ClampEmployees(-3));
        Assert.Equal(500, InternetTestAssessor.ClampEmployees(9999));
        Assert.Equal(7, InternetTestAssessor.ClampEmployees(7));
    }

    private static NetworkInternetResult Succeeded(
        double downloadMbps,
        double uploadMbps,
        double idlePingMs,
        double? downLoadMs = null,
        double? upLoadMs = null,
        double? jitterMs = 2,
        double lossPercent = 0)
    {
        double down = downLoadMs ?? idlePingMs + 5;
        double up = upLoadMs ?? idlePingMs + 4;
        var samples = new List<NetworkStabilitySample>
        {
            new(NetworkStabilityPhase.IdlePing, true, idlePingMs),
            new(NetworkStabilityPhase.IdlePing, true, idlePingMs + 1),
            new(NetworkStabilityPhase.IdlePing, true, idlePingMs - 1),
            new(NetworkStabilityPhase.DownloadLoad, true, down),
            new(NetworkStabilityPhase.DownloadLoad, true, down + 1),
            new(NetworkStabilityPhase.UploadLoad, true, up),
            new(NetworkStabilityPhase.UploadLoad, true, up + 1)
        };
        var composed = NetworkInternetTest.Compose(samples, downloadMbps, uploadMbps, 1_000_000, 500_000);
        // Compose recomputes metrics; keep Mbps and force jitter/loss via metrics when present.
        if (composed.Stability.Metrics is { } m && (jitterMs is not null || lossPercent > 0))
        {
            return new NetworkInternetResult
            {
                Speed = composed.Speed,
                Stability = new NetworkStabilityResult
                {
                    Metrics = new NetworkStabilityMetrics
                    {
                        MedianLatencyMs = m.MedianLatencyMs,
                        AverageLatencyMs = m.AverageLatencyMs,
                        MinLatencyMs = m.MinLatencyMs,
                        MaxLatencyMs = m.MaxLatencyMs,
                        P95LatencyMs = m.P95LatencyMs,
                        P99LatencyMs = m.P99LatencyMs,
                        JitterMs = jitterMs ?? m.JitterMs,
                        LossPercent = lossPercent,
                        LostCount = m.LostCount,
                        SampleCount = m.SampleCount,
                        SuccessCount = m.SuccessCount,
                        DisconnectCount = m.DisconnectCount,
                        SpikeCount = m.SpikeCount,
                        IdleMedianMs = m.IdleMedianMs,
                        DownloadLoadMedianMs = m.DownloadLoadMedianMs,
                        UploadLoadMedianMs = m.UploadLoadMedianMs,
                        Score = m.Score,
                        StatusKey = m.StatusKey,
                        OverallScore = m.OverallScore,
                        GamesScore = m.GamesScore,
                        VideoCallsScore = m.VideoCallsScore,
                        StreamingScore = m.StreamingScore,
                        WorkFromHomeScore = m.WorkFromHomeScore
                    }
                }
            };
        }

        return composed;
    }
}
