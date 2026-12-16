namespace UpdateExpress.Services.UpdateHealth;

internal enum RemediationOutcome
{
    NothingToDo,
    OpenArticle,
    SelectResolvingUpdate,
    Blocked,
    RejectedUntrustedContent
}

internal sealed class RemediationPlan
{
    public RemediationOutcome Outcome { get; init; }
    public string Kb { get; init; } = "";
    public string Url { get; init; } = "";
    public string Reason { get; init; } = "";
    public bool PackageInstalled { get; init; }
    public bool CommandsExecuted { get; init; }
}

internal sealed class RemediationPackage
{
    public string Kb { get; init; } = "";
    public bool SignatureVerified { get; init; }
    public bool OfferedByWindowsUpdate { get; init; }
}

/// <summary>
/// Chooses a reviewed remediation. It does not run commands found in advisory text.
/// A resolving package is selected only when Windows Update already offers it and its signature check is explicit.
/// </summary>
internal static class UpdateRemediationService
{
    internal static RemediationPlan Plan(AdvisoryAssessment assessment, RemediationPackage? package, bool signatureWasChecked)
    {
        var advisory = assessment.Advisory;
        if (advisory.ContainsUntrustedCommands || AdvisoryContentGuard.ContainsExecutableCommand(advisory.Mitigation))
        {
            return new RemediationPlan
            {
                Outcome = RemediationOutcome.RejectedUntrustedContent,
                Url = SafeArticle(advisory.SourceUrl),
                Reason = "Advisory text contains executable commands. They were not run.",
                CommandsExecuted = false
            };
        }

        if (assessment.Applicability == LocalApplicability.ResolutionInstalled)
            return new RemediationPlan { Outcome = RemediationOutcome.NothingToDo, Reason = "The resolving update is already installed." };

        if (!string.IsNullOrWhiteSpace(advisory.ResolvingKb))
        {
            string kb = UpdateAdvisoryMatcher.NormalizeKb(advisory.ResolvingKb);
            if (package is null || !package.OfferedByWindowsUpdate || !package.SignatureVerified || !signatureWasChecked)
            {
                return new RemediationPlan
                {
                    Outcome = RemediationOutcome.Blocked,
                    Kb = kb,
                    Reason = "The resolving package was not installed because its signature was not verified by a reviewed handler.",
                    PackageInstalled = false,
                    CommandsExecuted = false
                };
            }
            if (!package.Kb.Equals(kb, StringComparison.OrdinalIgnoreCase) && UpdateAdvisoryMatcher.NormalizeKb(package.Kb) != kb)
                return new RemediationPlan { Outcome = RemediationOutcome.Blocked, Reason = "The offered package is not the documented resolving KB." };
            return new RemediationPlan
            {
                Outcome = RemediationOutcome.SelectResolvingUpdate,
                Kb = kb,
                Reason = "Windows Update offers the resolving package and the signature check passed.",
                CommandsExecuted = false
            };
        }

        if (advisory.DocumentedRemediation is RemediationKind.KnownIssueRollback or RemediationKind.OpenDocumentation or RemediationKind.QuickMachineRecovery)
        {
            return new RemediationPlan
            {
                Outcome = RemediationOutcome.OpenArticle,
                Url = SafeArticle(advisory.SourceUrl),
                Reason = "Open the documented Microsoft article. No policy or command is applied automatically.",
                CommandsExecuted = false
            };
        }

        return new RemediationPlan
        {
            Outcome = RemediationOutcome.OpenArticle,
            Url = SafeArticle(advisory.SourceUrl),
            Reason = "No reviewed automatic remediation is available.",
            CommandsExecuted = false
        };
    }

    internal static bool IsMicrosoftDocumentationUrl(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (!uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase)) return false;
        string host = uri.Host;
        return host.Equals("learn.microsoft.com", StringComparison.OrdinalIgnoreCase)
               || host.Equals("support.microsoft.com", StringComparison.OrdinalIgnoreCase)
               || host.Equals("aka.ms", StringComparison.OrdinalIgnoreCase)
               || host.Equals("msrc.microsoft.com", StringComparison.OrdinalIgnoreCase)
               || host.Equals("www.catalog.update.microsoft.com", StringComparison.OrdinalIgnoreCase)
               || host.EndsWith(".microsoft.com", StringComparison.OrdinalIgnoreCase);
    }

    private static string SafeArticle(string? url) => IsMicrosoftDocumentationUrl(url) ? url! : "";
}
