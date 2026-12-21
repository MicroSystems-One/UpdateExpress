namespace UpdateExpress.Services;

/// <summary>One activity's suitability after scaling measured bandwidth by shared users.</summary>
internal sealed record InternetActivityGuidance(
    string ActivityKey,
    int Rating,
    string GuidanceKey,
    object[]? GuidanceArgs = null);

/// <summary>One recommendation string key (optionally formatted) for the report footer.</summary>
internal sealed record HealthRecommendation(
    string Key,
    object[]? Args = null);

/// <summary>
/// Internet speed/stability assessment for the Helsesjekk report page 3.
/// Shared-user count divides measured Mbps so 50/50 may score well for 1–3 people
/// but poorly for 10 on the same link.
/// </summary>
internal sealed record InternetSpeedAssessment(
    int EmployeeCount,
    double? DownloadMbps,
    double? UploadMbps,
    double? IdlePingMs,
    double? DownloadLatencyMs,
    double? UploadLatencyMs,
    double? JitterMs,
    double? LossPercent,
    int DisconnectCount,
    int SpikeCount,
    int Score,
    HealthStatusLevel Level,
    string StatusKey,
    string DetailKey,
    object[]? DetailArgs,
    IReadOnlyList<InternetActivityGuidance> Activities,
    IReadOnlyList<HealthRecommendation> Recommendations)
{
    internal double PerUserDownloadMbps =>
        DownloadMbps is double d && EmployeeCount > 0 ? d / EmployeeCount : 0;

    internal double PerUserUploadMbps =>
        UploadMbps is double u && EmployeeCount > 0 ? u / EmployeeCount : 0;
}

/// <summary>
/// Scores a finished <see cref="NetworkInternetResult"/> for N people sharing the network.
/// Recommended totals scale linearly with employee count; latency/jitter/loss do not divide.
/// </summary>
internal static class InternetTestAssessor
{
    internal const string IdInternetPerformance = "internet-performance";

    /// <summary>Per-person download targets (Mbps) used in recommendations and scoring.</summary>
    internal const double BrowsingDownPerUser = 10;
    internal const double GamingDownPerUser = 15;
    internal const double StreamingDownPerUser = 25;
    internal const double VideoDownPerUser = 10;
    internal const double VideoUpPerUser = 5;
    internal const double GamingUpPerUser = 5;
    internal const double BrowsingUpPerUser = 2;

    internal static int ClampEmployees(int employees) => Math.Clamp(employees, 1, 500);

    internal static InternetSpeedAssessment Assess(NetworkInternetResult? result, int employeeCount)
    {
        int users = ClampEmployees(employeeCount);
        if (result is null || !result.Succeeded)
        {
            string error = result?.Error
                ?? result?.Speed.Error
                ?? result?.Stability.Error
                ?? "Internet test did not complete.";
            return new(
                users,
                result?.Speed.DownloadMbps,
                result?.Speed.UploadMbps,
                result?.Speed.IdlePingMs,
                result?.Speed.DownloadLatencyMs,
                result?.Speed.UploadLatencyMs,
                result?.Stability.Metrics?.JitterMs,
                result?.Stability.Metrics?.LossPercent,
                result?.Stability.Metrics?.DisconnectCount ?? 0,
                result?.Stability.Metrics?.SpikeCount ?? 0,
                0,
                HealthStatusLevel.Critical,
                "Internet test failed",
                error,
                null,
                Array.Empty<InternetActivityGuidance>(),
                new[]
                {
                    new HealthRecommendation("Re-run the Internet test and check the cable, Wi-Fi, and firewall.")
                });
        }

        var speed = result.Speed;
        var metrics = result.Stability.Metrics;
        double down = speed.DownloadMbps ?? 0;
        double up = speed.UploadMbps ?? 0;
        double perDown = down / users;
        double perUp = up / users;
        double? ping = speed.IdlePingMs ?? metrics?.IdleMedianMs;
        double? downLoad = speed.DownloadLatencyMs ?? metrics?.DownloadLoadMedianMs;
        double? upLoad = speed.UploadLatencyMs ?? metrics?.UploadLoadMedianMs;

        // Activity ratings use per-user bandwidth so shared links are scored fairly.
        int browsing = NetworkSpeedTest.ActivityRating("browsing", perDown, perUp, ping);
        int gaming = NetworkSpeedTest.ActivityRating("gaming", perDown, perUp, ping);
        int streaming = NetworkSpeedTest.ActivityRating("streaming", perDown, perUp, ping);
        int video = NetworkSpeedTest.ActivityRating("video", perDown, perUp, ping);

        // Extra penalty when load latency balloons — more users amplify bufferbloat pain.
        double loadPenalty = LoadLatencyPenalty(ping, downLoad, upLoad, users);
        int stability = metrics?.OverallScore
            ?? metrics?.Score
            ?? (ping is null ? 50 : 80);
        stability = (int)Math.Round(Math.Clamp(stability - loadPenalty, 0, 100));

        // Convert 1–5 dots to 0–100 and blend with stability.
        double activityAvg = (RatingToScore(browsing) + RatingToScore(gaming)
            + RatingToScore(streaming) + RatingToScore(video)) / 4.0;
        int score = (int)Math.Round(Math.Clamp(activityAvg * 0.65 + stability * 0.35, 0, 100),
            MidpointRounding.AwayFromZero);

        var level = score >= 80 ? HealthStatusLevel.Good
            : score >= 50 ? HealthStatusLevel.Warning
            : HealthStatusLevel.Critical;

        string status = level switch
        {
            HealthStatusLevel.Good => "Good for shared use",
            HealthStatusLevel.Warning => "Limited for shared use",
            _ => "Insufficient for shared use"
        };

        var activities = new List<InternetActivityGuidance>
        {
            Activity("Browsing", browsing, users, BrowsingDownPerUser, BrowsingUpPerUser, 80),
            Activity("Gaming", gaming, users, GamingDownPerUser, GamingUpPerUser, 40),
            Activity("Streaming", streaming, users, StreamingDownPerUser, 3, null),
            Activity("Video calls", video, users, VideoDownPerUser, VideoUpPerUser, 80)
        };

        var recommendations = BuildRecommendations(users, down, up, perDown, perUp, ping, downLoad, upLoad, score, activities);

        return new(
            users,
            speed.DownloadMbps,
            speed.UploadMbps,
            ping,
            downLoad,
            upLoad,
            metrics?.JitterMs,
            metrics?.LossPercent,
            metrics?.DisconnectCount ?? 0,
            metrics?.SpikeCount ?? 0,
            score,
            level,
            status,
            "Measured {0:0.#}/{1:0.#} Mbps for {2} user(s) (~{3:0.#}/{4:0.#} Mbps each).",
            new object[] { down, up, users, perDown, perUp },
            activities,
            recommendations);
    }

    /// <summary>
    /// Turns an internet assessment into a scored Helsesjekk row so overall score
    /// includes shared-bandwidth quality when a test was included.
    /// </summary>
    internal static HealthStatusItem ToHealthItem(InternetSpeedAssessment assessment) =>
        new(
            IdInternetPerformance,
            "Internet performance",
            assessment.Level,
            assessment.StatusKey,
            assessment.DetailKey,
            assessment.Recommendations.Count > 0 ? assessment.Recommendations[0].Key : null,
            assessment.DetailArgs,
            assessment.Recommendations.Count > 0 ? assessment.Recommendations[0].Args : null);

    internal static int RatingToScore(int rating) => rating switch
    {
        >= 5 => 100,
        4 => 80,
        3 => 55,
        2 => 30,
        _ => 10
    };

    internal static double RecommendedDownloadMbps(string activity, int employees)
    {
        int n = ClampEmployees(employees);
        return activity switch
        {
            "Gaming" => GamingDownPerUser * n,
            "Streaming" => StreamingDownPerUser * n,
            "Video calls" => VideoDownPerUser * n,
            _ => BrowsingDownPerUser * n
        };
    }

    internal static double RecommendedUploadMbps(string activity, int employees)
    {
        int n = ClampEmployees(employees);
        return activity switch
        {
            "Gaming" => GamingUpPerUser * n,
            "Video calls" => VideoUpPerUser * n,
            "Streaming" => 3 * n,
            _ => BrowsingUpPerUser * n
        };
    }

    private static InternetActivityGuidance Activity(
        string key,
        int rating,
        int users,
        double downPerUser,
        double upPerUser,
        double? maxPingMs)
    {
        double needDown = downPerUser * users;
        double needUp = upPerUser * users;
        if (maxPingMs is double ping)
        {
            return new(
                key,
                rating,
                "For {0} user(s): aim for ≥{1:0.#} Mbps down / ≥{2:0.#} Mbps up and idle ping ≤{3:0.#} ms.",
                new object[] { users, needDown, needUp, ping });
        }

        return new(
            key,
            rating,
            "For {0} user(s): aim for ≥{1:0.#} Mbps down / ≥{2:0.#} Mbps up.",
            new object[] { users, needDown, needUp });
    }

    private static IReadOnlyList<HealthRecommendation> BuildRecommendations(
        int users,
        double down,
        double up,
        double perDown,
        double perUp,
        double? ping,
        double? downLoad,
        double? upLoad,
        int score,
        IReadOnlyList<InternetActivityGuidance> activities)
    {
        if (score >= 100)
            return Array.Empty<HealthRecommendation>();

        var list = new List<HealthRecommendation>();
        double needDown = Math.Max(
            RecommendedDownloadMbps("Browsing", users),
            Math.Max(RecommendedDownloadMbps("Streaming", users), RecommendedDownloadMbps("Video calls", users)));
        double needUp = Math.Max(
            RecommendedUploadMbps("Browsing", users),
            RecommendedUploadMbps("Video calls", users));

        if (down < needDown || up < needUp)
        {
            list.Add(new(
                "Upgrade the shared internet plan toward ≥{0:0.#} Mbps download and ≥{1:0.#} Mbps upload for {2} user(s) (browsing, streaming, and video calls).",
                new object[] { needDown, needUp, users }));
        }

        if (ping is double p && p > 80)
        {
            list.Add(new(
                "Idle ping is {0:0.#} ms. Prefer a lower-latency link (fiber/business) for gaming and video calls.",
                new object[] { p }));
        }

        double idle = ping ?? 0;
        double worstLoad = Math.Max(downLoad ?? idle, upLoad ?? idle);
        if (worstLoad > idle + 40)
        {
            list.Add(new(
                "Latency under load rises to {0:0.#} ms. Enable SQM/QoS on the router or reduce simultaneous heavy downloads while others game or take calls.",
                new object[] { worstLoad }));
        }

        if (perDown < StreamingDownPerUser)
        {
            list.Add(new(
                "Per-user download is ~{0:0.#} Mbps. HD streaming typically needs ≥{1:0.#} Mbps each; with {2} people that is ≥{3:0.#} Mbps total.",
                new object[] { perDown, StreamingDownPerUser, users, StreamingDownPerUser * users }));
        }

        if (perUp < VideoUpPerUser)
        {
            list.Add(new(
                "Per-user upload is ~{0:0.#} Mbps. Video calls need ≥{1:0.#} Mbps upload each; with {2} people that is ≥{3:0.#} Mbps total.",
                new object[] { perUp, VideoUpPerUser, users, VideoUpPerUser * users }));
        }

        foreach (var activity in activities.Where(a => a.Rating < 4))
        {
            if (list.Count >= 6) break;
            list.Add(new(activity.GuidanceKey, activity.GuidanceArgs));
        }

        if (list.Count == 0)
        {
            list.Add(new(
                "Improve remaining gaps until the internet performance score reaches 100/100."));
        }

        return list;
    }

    private static double LoadLatencyPenalty(double? idle, double? downLoad, double? upLoad, int users)
    {
        if (idle is not double basePing) return users > 3 ? 5 : 0;
        double worst = Math.Max(downLoad ?? basePing, upLoad ?? basePing);
        double bloat = Math.Max(0, worst - basePing);
        // More shared users: same bufferbloat hurts the score more.
        double scale = 1 + Math.Max(0, users - 1) * 0.08;
        return Math.Min(35, bloat * 0.15 * scale);
    }
}
