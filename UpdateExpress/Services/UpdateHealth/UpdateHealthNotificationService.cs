namespace UpdateExpress.Services.UpdateHealth;

internal sealed class HealthNotice
{
    public string Key { get; init; } = "";
    public string Title { get; init; } = "";
    public string Text { get; init; } = "";
}

/// <summary>
/// Builds a notice only when the advisory identity or its local result changed.
/// Snoozed keys are skipped. Unchanged advisories are not repeated.
/// </summary>
internal static class UpdateHealthNotificationService
{
    internal static IReadOnlyList<HealthNotice> Plan(
        UpdateHealthReport report,
        IReadOnlySet<string> alreadySent,
        IReadOnlyDictionary<string, DateTimeOffset> snoozedUntil,
        DateTimeOffset now)
    {
        var notices = new List<HealthNotice>();
        if (report.Freshness != AdvisoryFreshness.Fresh)
        {
            string key = "freshness:" + report.Freshness;
            if (!alreadySent.Contains(key) && !Snoozed(key, snoozedUntil, now))
            {
                notices.Add(new HealthNotice
                {
                    Key = key,
                    Title = "Update Health Protection",
                    Text = report.Freshness == AdvisoryFreshness.Stale
                        ? "Cached Microsoft advisory data is outdated."
                        : "Microsoft advisory data is unavailable. This does not mean there are no known issues."
                });
            }
            return notices;
        }

        foreach (var assessment in report.Assessments)
        {
            if (assessment.Applicability is LocalApplicability.NotAffected or LocalApplicability.UnableToDetermine)
                continue;
            string key = assessment.Advisory.Id + "|" + (assessment.Advisory.ModifiedAt?.UtcTicks.ToString() ?? "0")
                         + "|" + assessment.Advisory.Status + "|" + assessment.Applicability;
            if (alreadySent.Contains(key) || Snoozed(assessment.Advisory.Id, snoozedUntil, now)) continue;
            if (assessment.Applicability == LocalApplicability.ResolutionInstalled) continue;
            notices.Add(new HealthNotice
            {
                Key = key,
                Title = assessment.Risk == LocalRisk.Severe ? "Update Health Protection — action needed" : "Update Health Protection",
                Text = NoticeText(assessment)
            });
        }
        return notices;
    }

    private static bool Snoozed(string key, IReadOnlyDictionary<string, DateTimeOffset> until, DateTimeOffset now) =>
        until.TryGetValue(key, out var at) && at > now;

    private static string NoticeText(AdvisoryAssessment assessment)
    {
        string kb = assessment.Advisory.AffectedKbs.FirstOrDefault() ?? "";
        string resolving = string.IsNullOrWhiteSpace(assessment.Advisory.ResolvingKb)
            ? ""
            : " Resolving KB: " + assessment.Advisory.ResolvingKb + ".";
        return "KB " + kb + " — " + assessment.Advisory.Title + ". " + assessment.ApplicabilityReason + resolving;
    }
}
