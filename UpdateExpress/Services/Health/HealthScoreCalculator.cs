namespace UpdateExpress.Services.Health;

/// <summary>
/// Health Score 2.0. System Health Score uses completed, applicable, scored checks only.
/// Coverage is the weight of those completed checks against every relevant check.
/// Internet performance never enters the System Health Score.
/// </summary>
internal static class HealthScoreCalculator
{
    internal static HealthScoreResult Calculate(IEnumerable<HealthCheckResult> checks)
    {
        var list = checks.ToList();
        var relevant = list.Where(c => c.IsApplicable).ToList();
        var completed = relevant.Where(c => c.IsCompleted).ToList();

        double relevantWeight = relevant.Sum(c => NormalizedWeight(c, relevant));
        double completedWeight = completed.Sum(c => NormalizedWeight(c, relevant));
        double coverage = relevantWeight <= 0
            ? 0
            : Math.Round(completedWeight * 100.0 / relevantWeight, MidpointRounding.AwayFromZero);

        int? score = null;
        if (completed.Count > 0 && completedWeight > 0)
        {
            double earned = completed.Sum(c => NormalizedWeight(c, relevant) * (c.ScoreFraction ?? 0));
            score = (int)Math.Round(earned * 100.0 / completedWeight, MidpointRounding.AwayFromZero);
            score = Math.Clamp(score.Value, 0, 100);
        }

        var overrideIds = list
            .Where(c => c.ConfirmedCritical && c.Status == HealthCheckStatus.Critical)
            .Select(c => c.Id)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        bool criticalOverride = overrideIds.Count > 0;

        var classification = Classify(score);
        if (coverage < HealthScorePolicy.CoverageCompletePercent
            && classification is HealthClassification.Optimal or HealthClassification.Good)
            classification = HealthClassification.Preliminary;
        var overall = Overall(score, coverage, relevant.Count, completed.Count, classification, criticalOverride);

        return new HealthScoreResult(
            score,
            coverage,
            completed.Count,
            relevant.Count,
            classification,
            overall,
            criticalOverride,
            overrideIds,
            Summarize(list));
    }

    internal static HealthClassification Classify(int? score)
    {
        if (score is not int value) return HealthClassification.NotCalculated;
        if (value >= HealthScorePolicy.OptimalMin) return HealthClassification.Optimal;
        if (value >= HealthScorePolicy.GoodMin) return HealthClassification.Good;
        if (value >= HealthScorePolicy.FollowUpMin) return HealthClassification.FollowUp;
        if (value >= HealthScorePolicy.ActionRequiredMin) return HealthClassification.ActionRequired;
        return HealthClassification.Critical;
    }

    internal static double EffectiveWeight(HealthCheckResult check)
    {
        double category = HealthScorePolicy.CategoryWeight(check.Category);
        return category <= 0 ? 0 : category * Math.Max(0, check.ScoreWeight);
    }

    /// <summary>
    /// Category weight is split across that category's relevant checks, so Security
    /// stays 35% even when it contains more checks than Application updates.
    /// </summary>
    internal static double NormalizedWeight(HealthCheckResult check, IReadOnlyList<HealthCheckResult> relevant)
    {
        double category = HealthScorePolicy.CategoryWeight(check.Category);
        if (category <= 0 || check.ScoreWeight <= 0) return 0;
        double categoryChecks = relevant
            .Where(c => c.Category == check.Category)
            .Sum(c => Math.Max(0, c.ScoreWeight));
        if (categoryChecks <= 0) return 0;
        return category * (check.ScoreWeight / categoryChecks);
    }

    private static HealthOverallStatus Overall(
        int? score,
        double coverage,
        int relevantCount,
        int completedCount,
        HealthClassification classification,
        bool criticalOverride)
    {
        if (relevantCount == 0 || completedCount == 0 || score is null)
            return HealthOverallStatus.NotCalculated;

        if (criticalOverride)
        {
            return classification is HealthClassification.Critical
                ? HealthOverallStatus.Critical
                : HealthOverallStatus.ActionRequired;
        }

        if (coverage < HealthScorePolicy.CoverageCompletePercent)
            return HealthOverallStatus.CheckIncomplete;

        return classification switch
        {
            HealthClassification.Optimal => HealthOverallStatus.Optimal,
            HealthClassification.Good => HealthOverallStatus.Good,
            HealthClassification.FollowUp => HealthOverallStatus.FollowUp,
            HealthClassification.ActionRequired => HealthOverallStatus.ActionRequired,
            HealthClassification.Critical => HealthOverallStatus.Critical,
            _ => HealthOverallStatus.NotCalculated
        };
    }

    private static IReadOnlyList<HealthCategorySummary> Summarize(IReadOnlyList<HealthCheckResult> checks)
    {
        var categories = new[]
        {
            HealthCheckCategory.Security,
            HealthCheckCategory.WindowsUpdates,
            HealthCheckCategory.Hardware,
            HealthCheckCategory.ApplicationUpdates,
            HealthCheckCategory.DriversFirmware
        };

        var result = new List<HealthCategorySummary>();
        foreach (var category in categories)
        {
            var items = checks.Where(c => c.Category == category && c.IsApplicable).ToList();
            var done = items.Where(c => c.IsCompleted).ToList();
            int? score = null;
            double weight = done.Sum(c => c.ScoreWeight);
            bool inventoryUnchecked = items.Any(c => c.Status == HealthCheckStatus.NotChecked);
            if (done.Count > 0 && weight > 0 && !inventoryUnchecked)
            {
                double earned = done.Sum(c => c.ScoreWeight * (c.ScoreFraction ?? 0));
                score = (int)Math.Round(earned * 100.0 / weight, MidpointRounding.AwayFromZero);
            }

            result.Add(new HealthCategorySummary(
                category,
                HealthScorePolicy.CategoryWeight(category),
                score,
                items.Count(c => c.Status == HealthCheckStatus.Healthy),
                items.Count(c => c.Status == HealthCheckStatus.Warning),
                items.Count(c => c.Status == HealthCheckStatus.Critical),
                items.Count(c => !c.IsCompleted),
                items.Count));
        }

        return result;
    }
}
