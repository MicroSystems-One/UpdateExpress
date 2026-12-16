namespace UpdateExpress.Services.UpdateHealth;

/// <summary>
/// Decides whether a published advisory applies to this PC.
/// A KB number match is not enough. Version, build, hardware and the active servicing state are required where the advisory documents them.
/// </summary>
internal static class UpdateAdvisoryMatcher
{
    internal static AdvisoryAssessment Match(UpdateAdvisory advisory, LocalUpdateInventory inventory, DateTimeOffset verifiedAt)
    {
        advisory = AdvisoryContentGuard.Sanitize(advisory);
        var (risk, category) = UpdateRiskEvaluator.Evaluate(advisory);
        bool resolutionInstalled = KbListed(advisory.ResolvingKb, inventory.ActiveKbs);
        bool kbActive = advisory.AffectedKbs.Any(kb => KbListed(kb, inventory.ActiveKbs));
        bool kbAvailable = advisory.AffectedKbs.Any(kb => KbListed(kb, inventory.AvailableKbs));
        bool kbHistorical = advisory.AffectedKbs.Any(kb =>
            KbListed(kb, inventory.HistoricalKbs) || KbListed(kb, inventory.SupersededKbs));

        if (!inventory.InventoryComplete)
            return Build(advisory, LocalApplicability.UnableToDetermine, "Local servicing inventory is incomplete.", risk, category, resolutionInstalled, kbActive, kbAvailable, verifiedAt);

        if (kbHistorical && !kbActive && !kbAvailable)
            return Build(advisory, LocalApplicability.NotAffected, "The KB is only in history or has been superseded. It is not an active package.", risk, category, resolutionInstalled, false, false, verifiedAt);

        bool versionSpecified = advisory.AffectedVersions.Count > 0 || advisory.AffectedBuilds.Count > 0;
        bool versionMatch = VersionMatches(advisory, inventory);
        if (versionSpecified && !versionMatch)
            return Build(advisory, LocalApplicability.NotAffected, "The documented Windows version or build does not match this PC.", risk, category, resolutionInstalled, kbActive, kbAvailable, verifiedAt);

        bool hardwareSpecified = advisory.HardwareConditions.Count > 0;
        if (hardwareSpecified && !HardwareMatches(advisory, inventory))
            return Build(advisory, LocalApplicability.NotAffected, "The documented hardware is not present on this PC.", risk, category, resolutionInstalled, kbActive, kbAvailable, verifiedAt);

        bool softwareSpecified = advisory.SoftwareConditions.Count > 0;
        if (softwareSpecified && !advisory.SoftwareConditions.Any(condition =>
                inventory.ProductName.Contains(condition, StringComparison.OrdinalIgnoreCase) ||
                inventory.Edition.Contains(condition, StringComparison.OrdinalIgnoreCase)))
            return Build(advisory, LocalApplicability.NotAffected, "The documented software condition is not present.", risk, category, resolutionInstalled, kbActive, kbAvailable, verifiedAt);

        if (resolutionInstalled && (kbActive || kbAvailable || advisory.AffectedKbs.Count == 0))
            return Build(advisory, LocalApplicability.ResolutionInstalled, "The resolving update is installed and active.", risk, category, true, kbActive, kbAvailable, verifiedAt);

        bool kbSpecified = advisory.AffectedKbs.Count > 0;
        bool kbSeen = kbActive || kbAvailable;
        if (kbSpecified && !kbSeen)
            return Build(advisory, LocalApplicability.NotAffected, "The affected KB is neither active nor offered on this PC.", risk, category, resolutionInstalled, false, false, verifiedAt);

        // KB alone, or a version-only advisory, stays potential until version and KB both match.
        if (kbSeen && versionSpecified && versionMatch)
        {
            if (!string.IsNullOrWhiteSpace(advisory.ResolvingKb) && !resolutionInstalled)
                return Build(advisory, LocalApplicability.ResolutionAvailable, "A resolving KB is documented and is not active yet.", risk, category, false, kbActive, kbAvailable, verifiedAt);
            if (advisory.Status is MicrosoftIssueStatus.Mitigated or MicrosoftIssueStatus.MitigatedExternal)
                return Build(advisory, LocalApplicability.MitigationAvailable, "Microsoft documents a mitigation for this matching issue.", risk, category, false, kbActive, kbAvailable, verifiedAt);
            if (advisory.Status is MicrosoftIssueStatus.Resolved or MicrosoftIssueStatus.ResolvedExternal)
                return Build(advisory, string.IsNullOrWhiteSpace(advisory.ResolvingKb) ? LocalApplicability.MitigationAvailable : LocalApplicability.ResolutionAvailable,
                    "Microsoft marked the issue resolved, and the local resolution is not verified yet.", risk, category, false, kbActive, kbAvailable, verifiedAt);
            return Build(advisory, LocalApplicability.ConfirmedApplicable, "The KB and the documented Windows version both match this PC.", risk, category, false, kbActive, kbAvailable, verifiedAt);
        }

        if (kbSeen || (versionMatch && versionSpecified && !kbSpecified))
            return Build(advisory, LocalApplicability.PotentiallyAffected, "A KB or version overlaps, but the documented conditions are not complete enough to confirm this PC is affected.", risk, category, resolutionInstalled, kbActive, kbAvailable, verifiedAt);

        return Build(advisory, LocalApplicability.NotAffected, "No documented condition matches this PC.", risk, category, resolutionInstalled, kbActive, kbAvailable, verifiedAt);
    }

    internal static string NormalizeKb(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var match = System.Text.RegularExpressions.Regex.Match(value, @"(\d{5,8})");
        return match.Success ? match.Groups[1].Value : "";
    }

    private static bool KbListed(string kb, IReadOnlyList<string> list)
    {
        string normalized = NormalizeKb(kb);
        return normalized.Length > 0 && list.Any(item => NormalizeKb(item) == normalized || item.Equals(normalized, StringComparison.OrdinalIgnoreCase));
    }

    private static bool VersionMatches(UpdateAdvisory advisory, LocalUpdateInventory inventory)
    {
        if (advisory.AffectedVersions.Count == 0 && advisory.AffectedBuilds.Count == 0) return false;
        string product = inventory.ProductName ?? "";
        string display = inventory.DisplayVersion ?? "";
        string build = inventory.Build ?? "";
        string ubr = string.IsNullOrWhiteSpace(inventory.Ubr) ? build : build + "." + inventory.Ubr;
        bool versionOk = advisory.AffectedVersions.Count == 0 || advisory.AffectedVersions.Any(version =>
            product.Contains(version, StringComparison.OrdinalIgnoreCase) ||
            display.Equals(version, StringComparison.OrdinalIgnoreCase) ||
            (version.Contains("Windows 11", StringComparison.OrdinalIgnoreCase) && product.Contains("Windows 11", StringComparison.OrdinalIgnoreCase)) ||
            (version.Contains("Windows 10", StringComparison.OrdinalIgnoreCase) && product.Contains("Windows 10", StringComparison.OrdinalIgnoreCase) && !product.Contains("Windows 11", StringComparison.OrdinalIgnoreCase)));
        bool buildOk = advisory.AffectedBuilds.Count == 0 || advisory.AffectedBuilds.Any(item =>
            item.Equals(build, StringComparison.OrdinalIgnoreCase) ||
            item.Equals(ubr, StringComparison.OrdinalIgnoreCase) ||
            item.StartsWith(build + ".", StringComparison.OrdinalIgnoreCase));
        if (advisory.AffectedVersions.Count > 0 && !versionOk) return false;
        if (advisory.AffectedBuilds.Count > 0 && !buildOk) return false;
        return true;
    }

    private static bool HardwareMatches(UpdateAdvisory advisory, LocalUpdateInventory inventory) =>
        advisory.HardwareConditions.Any(condition => inventory.HardwareTokens.Any(token =>
            token.Contains(condition, StringComparison.OrdinalIgnoreCase)));

    private static AdvisoryAssessment Build(
        UpdateAdvisory advisory,
        LocalApplicability applicability,
        string reason,
        LocalRisk risk,
        string category,
        bool resolutionInstalled,
        bool active,
        bool available,
        DateTimeOffset verifiedAt)
    {
        return new AdvisoryAssessment
        {
            Advisory = advisory,
            Applicability = applicability,
            ApplicabilityReason = reason,
            Risk = risk,
            RiskCategory = category,
            RiskIsLocalInference = true,
            ResolutionInstalled = resolutionInstalled,
            AffectedPackageActive = active,
            AffectedPackageAvailable = available,
            VerifiedAt = verifiedAt,
            RecommendedAction = Recommend(advisory, applicability, resolutionInstalled)
        };
    }

    private static string Recommend(UpdateAdvisory advisory, LocalApplicability applicability, bool resolutionInstalled)
    {
        if (advisory.ContainsUntrustedCommands) return "Open the Microsoft article. Commands in the advisory text are not run.";
        if (applicability is LocalApplicability.NotAffected or LocalApplicability.UnableToDetermine or LocalApplicability.AdvisoryDataUnavailable)
            return "";
        if (resolutionInstalled) return "Resolution is installed.";
        if (!string.IsNullOrWhiteSpace(advisory.ResolvingKb))
            return "Install resolving update KB" + UpdateAdvisoryMatcher.NormalizeKb(advisory.ResolvingKb) + " when Windows Update offers it.";
        if (advisory.DocumentedRemediation == RemediationKind.KnownIssueRollback)
            return "Open the documented Known Issue Rollback instructions.";
        if (advisory.DocumentedRemediation == RemediationKind.UninstallUpdate && advisory.Removal == RemovalSupport.Supported)
            return "Microsoft documents removal. Installing a resolving update is preferred when one exists.";
        if (!string.IsNullOrWhiteSpace(advisory.Mitigation))
            return "Open the documented mitigation.";
        return "Open the Microsoft article.";
    }
}
