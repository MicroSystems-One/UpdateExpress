using System.Text.Json;

namespace UpdateExpress.Services.UpdateHealth;

/// <summary>
/// Optional reader for the Microsoft Graph Windows Updates known-issue API.
/// That API is beta and is not a supported production contract. The desktop app stores no client secret.
/// A token is used only when an administrator has placed one in the local settings file.
/// </summary>
internal sealed class MicrosoftGraphAdvisoryProvider
{
    internal const string TokenFileName = "uhp-graph-token.txt";

    internal static AdvisoryFetchResult NotConfigured() => new()
    {
        SourceName = "Microsoft Graph Windows Updates (beta)",
        Reachable = false,
        IssueListRetrieved = false,
        Experimental = true,
        Detail = "Graph beta is optional and is not configured. No client secret is stored in Update Express."
    };

    internal static IReadOnlyList<UpdateAdvisory> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        JsonElement list = root;
        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("value", out var value))
            list = value;
        if (list.ValueKind != JsonValueKind.Array) return Array.Empty<UpdateAdvisory>();
        var advisories = new List<UpdateAdvisory>();
        foreach (var item in list.EnumerateArray())
            advisories.Add(AdvisoryContentGuard.Sanitize(Map(item)));
        return advisories;
    }

    internal static MicrosoftIssueStatus MapStatus(string? status) => (status ?? "").Trim().ToLowerInvariant() switch
    {
        "reported" => MicrosoftIssueStatus.Reported,
        "investigating" => MicrosoftIssueStatus.Investigating,
        "confirmed" => MicrosoftIssueStatus.Confirmed,
        "mitigated" => MicrosoftIssueStatus.Mitigated,
        "mitigatedexternal" => MicrosoftIssueStatus.MitigatedExternal,
        "resolved" => MicrosoftIssueStatus.Resolved,
        "resolvedexternal" => MicrosoftIssueStatus.ResolvedExternal,
        _ => MicrosoftIssueStatus.Unknown
    };

    private static UpdateAdvisory Map(JsonElement item)
    {
        var kbs = new List<string>();
        CollectKbs(item, "originatingKnowledgeBaseArticle", kbs);
        string resolving = FirstKb(item, "resolvingKnowledgeBaseArticle");
        string description = Text(item, "description");
        string mitigation = Text(item, "mitigation");
        return new UpdateAdvisory
        {
            Id = Text(item, "id"),
            Title = Text(item, "title"),
            Description = description,
            SourceUrl = Text(item, "webViewUrl"),
            SourceName = "Microsoft Graph Windows Updates (beta)",
            PublishedAt = When(item, "startDateTime"),
            ModifiedAt = When(item, "lastUpdatedDateTime"),
            AffectedKbs = kbs.Select(UpdateAdvisoryMatcher.NormalizeKb).Where(kb => kb.Length > 0).Distinct().ToList(),
            Status = MapStatus(Text(item, "status")),
            MicrosoftSeverity = Text(item, "severity"),
            Mitigation = mitigation,
            ResolvingKb = UpdateAdvisoryMatcher.NormalizeKb(resolving),
            DocumentedRemediation = RemediationKind.OpenDocumentation,
            Origin = InformationOrigin.MicrosoftProvided,
            ExperimentalSource = true
        };
    }

    private static void CollectKbs(JsonElement item, string property, List<string> kbs)
    {
        if (!item.TryGetProperty(property, out var node)) return;
        if (node.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in node.EnumerateArray())
            {
                string kb = Text(child, "articleId");
                if (kb.Length == 0) kb = Text(child, "id");
                if (kb.Length == 0) kb = Text(child, "knowledgeBaseNumber");
                if (kb.Length > 0) kbs.Add(kb);
            }
        }
        else if (node.ValueKind == JsonValueKind.String)
        {
            kbs.Add(node.GetString() ?? "");
        }
    }

    private static string FirstKb(JsonElement item, string property)
    {
        var kbs = new List<string>();
        CollectKbs(item, property, kbs);
        return kbs.FirstOrDefault() ?? "";
    }

    private static string Text(JsonElement item, string property) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(property, out var node) && node.ValueKind == JsonValueKind.String
            ? node.GetString() ?? ""
            : "";

    private static DateTimeOffset? When(JsonElement item, string property)
    {
        string text = Text(item, property);
        return DateTimeOffset.TryParse(text, out var at) ? at : null;
    }
}
