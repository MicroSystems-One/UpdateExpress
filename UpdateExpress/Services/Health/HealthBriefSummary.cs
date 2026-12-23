using UpdateExpress.Services;

namespace UpdateExpress.Services.Health;

/// <summary>
/// Short closing summary for the person using the PC. Reads the same snapshot
/// already shown on the health page. Does not recalculate scores or add measurements.
/// </summary>
internal static class HealthBriefSummary
{
    internal sealed class Text
    {
        public string Heading { get; init; } = "";
        public string Body { get; init; } = "";
    }

    internal static Text Build(HealthAssessmentSnapshot snapshot, string language)
    {
        bool norwegian = language == "no";
        string T(string key) => AppLanguage.ForLanguage(key, language);
        string Tf(string key, object[] args) => AppLanguage.FormatLanguage(key, language, args);

        var sentences = new List<string>
        {
            Tf("Overall status is {0}.", new object[] { T(HealthStatusPresentation.OverallKey(snapshot.Score.OverallStatus)) })
        };

        if (snapshot.Score.OverallStatus is HealthOverallStatus.CheckIncomplete or HealthOverallStatus.NotCalculated)
            sentences.Add(T("The health check is not finished, so this PC is not confirmed as healthy."));

        var problems = ProblemNames(snapshot, T);
        sentences.Add(problems.Count == 0
            ? T("No main problems were found in the completed checks.")
            : Tf("Main problems: {0}.", new object[] { JoinListed(problems, norwegian, language) }));

        var uncheckedNames = snapshot.Checks
            .Where(c => c.IsApplicable && c.Status == HealthCheckStatus.NotChecked)
            .Select(c => T(DisplayName(c)))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (uncheckedNames.Count > 0)
            sentences.Add(Tf("Not checked: {0}.", new object[] { JoinListed(uncheckedNames, norwegian, language) }));

        string next = NextStep(snapshot, problems.Count > 0, T, Tf);
        if (next.Length > 0)
            sentences.Add(Tf("What you can do next: {0}", new object[] { next }));

        return new Text
        {
            Heading = T("Summary/status:"),
            Body = string.Join(" ", sentences)
        };
    }

    private static List<string> ProblemNames(HealthAssessmentSnapshot snapshot, Func<string, string> T)
    {
        var problems = snapshot.Checks
            .Where(c => c.Status is HealthCheckStatus.Critical or HealthCheckStatus.Warning)
            .OrderBy(c => c.Status == HealthCheckStatus.Critical ? 0 : 1)
            .Select(c => T(DisplayName(c)) + " (" + T(HealthStatusPresentation.StatusKey(c.Status)) + ")")
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (snapshot.Internet is { Assessment: { } internet }
            && internet.Level is HealthStatusLevel.Warning or HealthStatusLevel.Critical)
        {
            problems.Add(T("Internet test") + " (" + T(internet.StatusKey) + ")");
        }

        return problems;
    }

    private static string NextStep(
        HealthAssessmentSnapshot snapshot,
        bool hasProblems,
        Func<string, string> T,
        Func<string, object[], string> Tf)
    {
        var problemOrder = snapshot.Checks
            .Where(c => c.Status is HealthCheckStatus.Critical or HealthCheckStatus.Warning)
            .OrderBy(c => c.Status == HealthCheckStatus.Critical ? 0 : 1)
            .Select((c, index) => (c.Id, index))
            .GroupBy(item => item.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First().index, StringComparer.OrdinalIgnoreCase);
        if (snapshot.Internet is { Assessment: { Level: HealthStatusLevel.Warning or HealthStatusLevel.Critical } })
            problemOrder[InternetTestAssessor.IdInternetPerformance] = problemOrder.Count;

        int ProblemRank(HealthRecommendationItem rec)
        {
            if (!hasProblems) return 0;
            int best = int.MaxValue;
            foreach (string id in rec.CheckIds)
            {
                if (problemOrder.TryGetValue(id, out int index) && index < best)
                    best = index;
            }
            return best;
        }

        var recs = snapshot.Recommendations
            .Where(r => r.Kind != HealthRecommendationKind.Information
                || snapshot.Recommendations.All(other => other.Kind == HealthRecommendationKind.Information))
            .OrderBy(ProblemRank)
            .ThenBy(r => Rank(r.Kind))
            .Select(r => r.Args is { Length: > 0 } ? Tf(r.Key, r.Args) : T(r.Key))
            .Where(text => !string.IsNullOrWhiteSpace(text))
            .Distinct(StringComparer.Ordinal)
            .Take(2)
            .ToList();

        if (recs.Count == 0 && snapshot.Recommendations.Count > 0)
        {
            var fallback = snapshot.Recommendations[0];
            recs.Add(fallback.Args is { Length: > 0 } ? Tf(fallback.Key, fallback.Args) : T(fallback.Key));
        }

        return string.Join(" ", recs);
    }

    private static string JoinListed(IReadOnlyList<string> items, bool norwegian, string language)
    {
        const int shown = 4;
        var visible = items.Take(shown).ToList();
        int remaining = items.Count - visible.Count;
        if (remaining <= 0)
            return JoinNames(visible, norwegian);
        string listed = string.Join(", ", visible);
        return AppLanguage.FormatLanguage("{0}, and {1} more", language, listed, remaining);
    }

    private static int Rank(HealthRecommendationKind kind) => kind switch
    {
        HealthRecommendationKind.CriticalAction => 0,
        HealthRecommendationKind.RecommendedAction => 1,
        HealthRecommendationKind.Preventive => 2,
        _ => 3
    };

    private static string JoinNames(IReadOnlyList<string> names, bool norwegian)
    {
        if (names.Count == 0) return "";
        if (names.Count == 1) return names[0];
        string and = norwegian ? " og " : " and ";
        if (names.Count == 2) return names[0] + and + names[1];
        return string.Join(", ", names.Take(names.Count - 1)) + and + names[^1];
    }

    private static string DisplayName(HealthCheckResult check) =>
        check.DisplayNameKey == "Windows Defender" ? "Antivirus" : check.DisplayNameKey;
}
