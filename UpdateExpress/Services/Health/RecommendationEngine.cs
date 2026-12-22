namespace UpdateExpress.Services.Health;

/// <summary>
/// Builds recommendations from actual check results. Nothing is executed automatically.
/// Internet guidance never uses 100/100 as an absolute target.
/// </summary>
internal static class RecommendationEngine
{
    internal const string NoSignificantKey =
        "No significant problems were found in the completed checks. Keep Windows, antivirus, and backups current.";

    internal static IReadOnlyList<HealthRecommendationItem> Build(
        IReadOnlyList<HealthCheckResult> checks,
        HealthScoreResult score,
        InternetSpeedAssessment? internet)
    {
        var items = new List<HealthRecommendationItem>();

        foreach (var check in checks)
        {
            if (check.Status is HealthCheckStatus.Healthy or HealthCheckStatus.NotApplicable or HealthCheckStatus.Information)
                continue;
            if (string.IsNullOrWhiteSpace(check.RecommendationKey))
                continue;

            var kind = check.Status switch
            {
                HealthCheckStatus.Critical => HealthRecommendationKind.CriticalAction,
                HealthCheckStatus.Warning => HealthRecommendationKind.RecommendedAction,
                HealthCheckStatus.NotChecked => HealthRecommendationKind.RecommendedAction,
                HealthCheckStatus.NotAvailable => HealthRecommendationKind.Information,
                _ => HealthRecommendationKind.Information
            };

            Add(items, new HealthRecommendationItem(kind, check.RecommendationKey!, check.RecommendationArgs, new[] { check.Id }));
        }

        if (internet is not null)
        {
            foreach (var rec in internet.Recommendations)
            {
                if (IsForbiddenGapText(rec.Key)) continue;
                Add(items, new HealthRecommendationItem(
                    internet.Level == HealthStatusLevel.Critical
                        ? HealthRecommendationKind.CriticalAction
                        : HealthRecommendationKind.RecommendedAction,
                    rec.Key,
                    rec.Args,
                    new[] { InternetTestAssessor.IdInternetPerformance }));
            }
        }

        if (score.OverallStatus == HealthOverallStatus.CheckIncomplete)
        {
            Add(items, new HealthRecommendationItem(
                HealthRecommendationKind.RecommendedAction,
                "The health check is not complete. Missing or unavailable checks are not a confirmation of a healthy state.",
                null,
                checks.Where(c => c.IsApplicable && !c.IsCompleted).Select(c => c.Id).ToArray()));
        }

        if (items.Count == 0)
        {
            items.Add(new HealthRecommendationItem(
                HealthRecommendationKind.Information,
                NoSignificantKey,
                null,
                checks.Where(c => c.Status == HealthCheckStatus.Healthy).Select(c => c.Id).Take(8).ToArray()));
        }

        return items
            .OrderBy(i => Rank(i.Kind))
            .ThenBy(i => i.Key, StringComparer.Ordinal)
            .ToList();
    }

    internal static bool IsForbiddenGapText(string key) =>
        key.Contains("100/100", StringComparison.OrdinalIgnoreCase)
        || key.Contains("reach 100", StringComparison.OrdinalIgnoreCase);

    private static void Add(List<HealthRecommendationItem> items, HealthRecommendationItem candidate)
    {
        if (IsForbiddenGapText(candidate.Key)) return;
        if (items.Any(existing => existing.Key == candidate.Key && SameArgs(existing.Args, candidate.Args)))
            return;
        items.Add(candidate);
    }

    private static bool SameArgs(object[]? left, object[]? right)
    {
        if (left is null && right is null) return true;
        if (left is null || right is null || left.Length != right.Length) return false;
        for (int i = 0; i < left.Length; i++)
        {
            if (!Equals(left[i], right[i])) return false;
        }
        return true;
    }

    private static int Rank(HealthRecommendationKind kind) => kind switch
    {
        HealthRecommendationKind.CriticalAction => 0,
        HealthRecommendationKind.RecommendedAction => 1,
        HealthRecommendationKind.Preventive => 2,
        _ => 3
    };
}
