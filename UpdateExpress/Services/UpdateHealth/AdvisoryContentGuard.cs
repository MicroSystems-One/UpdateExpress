using System.Text.RegularExpressions;

namespace UpdateExpress.Services.UpdateHealth;

/// <summary>
/// Detects executable instructions inside advisory text. The text is never run.
/// A match forces remediation to stay on the documented article.
/// </summary>
internal static class AdvisoryContentGuard
{
    private static readonly Regex Command = new(
        @"\b(powershell|pwsh|cmd\.exe|cmd\s+/|wscript|cscript|msiexec|bash|schtasks|reg\s+add|reg\s+delete|Invoke-Expression|EncodedCommand|-enc\b)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    internal static bool ContainsExecutableCommand(string? text) =>
        !string.IsNullOrWhiteSpace(text) && Command.IsMatch(text);

    internal static UpdateAdvisory Sanitize(UpdateAdvisory advisory)
    {
        bool commands = ContainsExecutableCommand(advisory.Mitigation)
                        || ContainsExecutableCommand(advisory.Description)
                        || ContainsExecutableCommand(advisory.Title);
        if (!commands || advisory.ContainsUntrustedCommands) return advisory;
        return new UpdateAdvisory
        {
            Id = advisory.Id,
            Title = advisory.Title,
            Description = advisory.Description,
            SourceUrl = advisory.SourceUrl,
            SourceName = advisory.SourceName,
            PublishedAt = advisory.PublishedAt,
            ModifiedAt = advisory.ModifiedAt,
            AffectedKbs = advisory.AffectedKbs,
            AffectedVersions = advisory.AffectedVersions,
            AffectedBuilds = advisory.AffectedBuilds,
            HardwareConditions = advisory.HardwareConditions,
            SoftwareConditions = advisory.SoftwareConditions,
            Status = advisory.Status,
            MicrosoftSeverity = advisory.MicrosoftSeverity,
            Mitigation = advisory.Mitigation,
            ResolvingKb = advisory.ResolvingKb,
            DocumentedRemediation = RemediationKind.OpenDocumentation,
            Removal = RemovalSupport.Unknown,
            RestartRequired = advisory.RestartRequired,
            Origin = advisory.Origin,
            ExperimentalSource = advisory.ExperimentalSource,
            ContainsUntrustedCommands = true
        };
    }
}
