using UpdateExpress.Models;

namespace UpdateExpress.Services.UpdateHealth;

/// <summary>
/// Read-only health evaluation and the temporary unattended hold.
/// Network access stays in the providers. This type decides what the PC should show and whether an unattended install may proceed.
/// </summary>
internal static class UpdateHealthProtectionService
{
    internal static UpdateHealthReport Evaluate(
        LocalUpdateInventory inventory,
        IReadOnlyList<UpdateAdvisory> advisories,
        AdvisorySourceState source,
        DateTimeOffset now,
        TimeSpan refreshInterval)
    {
        var freshness = JudgeFreshness(source, now, refreshInterval);
        if (!source.IssueListRetrieved || freshness == AdvisoryFreshness.Unavailable)
        {
            return new UpdateHealthReport
            {
                Freshness = freshness == AdvisoryFreshness.Fresh ? AdvisoryFreshness.Unavailable : freshness,
                Source = source,
                MonitoredUpdates = inventory.ActiveKbs.Count + inventory.AvailableKbs.Count,
                LastSuccessfulCheck = source.IssueListRetrieved ? source.RetrievedAt : null,
                HeaderStatus = "Ikke tilgjengelig"
            };
        }

        var assessments = advisories.Select(advisory => UpdateAdvisoryMatcher.Match(advisory, inventory, now)).ToList();
        int applicable = assessments.Count(item => item.Applicability is LocalApplicability.ConfirmedApplicable or LocalApplicability.MitigationAvailable or LocalApplicability.ResolutionAvailable);
        int potential = assessments.Count(item => item.Applicability == LocalApplicability.PotentiallyAffected);
        int resolutions = assessments.Count(item => item.Applicability == LocalApplicability.ResolutionAvailable);
        bool action = assessments.Any(item =>
            item.Applicability == LocalApplicability.ConfirmedApplicable && item.Risk == LocalRisk.Severe && !item.ResolutionInstalled);
        string header = action
            ? "Tiltak nødvendig"
            : applicable + potential > 0
                ? (applicable + potential) + " varsel"
                : "OK";
        if (freshness == AdvisoryFreshness.Stale)
            header = "Ikke tilgjengelig";

        return new UpdateHealthReport
        {
            Freshness = freshness,
            Source = source,
            Assessments = assessments,
            MonitoredUpdates = inventory.ActiveKbs.Count + inventory.AvailableKbs.Count,
            ApplicableIssues = applicable,
            PotentialIssues = potential,
            ResolutionsAvailable = resolutions,
            LastSuccessfulCheck = source.RetrievedAt,
            HeaderStatus = header
        };
    }

    internal static AdvisoryFreshness JudgeFreshness(AdvisorySourceState source, DateTimeOffset now, TimeSpan refreshInterval)
    {
        if (!source.IssueListRetrieved || source.RetrievedAt is null)
            return source.AnySourceReachable && !source.IssueListRetrieved
                ? AdvisoryFreshness.Unavailable
                : AdvisoryFreshness.Unavailable;
        var age = now - source.RetrievedAt.Value;
        if (age > refreshInterval + refreshInterval) return AdvisoryFreshness.Stale;
        if (age > refreshInterval) return AdvisoryFreshness.Stale;
        return AdvisoryFreshness.Fresh;
    }

    internal static bool AllowsUnattended(
        UpdateEntry entry,
        UpdateHealthReport report,
        UpdateHealthPolicy policy,
        DateTimeOffset now,
        IReadOnlyDictionary<string, DateTimeOffset> firstSeen,
        IReadOnlySet<string> administratorApproved)
    {
        if (report.Freshness != AdvisoryFreshness.Fresh || !report.Source.IssueListRetrieved)
            return true;
        string kb = UpdateAdvisoryMatcher.NormalizeKb(entry.KB);
        foreach (var assessment in report.Assessments)
        {
            if (!KbMatches(assessment, kb, entry.Title)) continue;
            if (administratorApproved.Contains(assessment.Advisory.Id)) return true;
            if (assessment.Applicability != LocalApplicability.ConfirmedApplicable) continue;
            if (assessment.Risk != LocalRisk.Severe) continue;
            if (assessment.ResolutionInstalled) continue;
            var seen = firstSeen.TryGetValue(assessment.Advisory.Id, out var at) ? at : now;
            if (now - seen >= policy.SevereHold) return true;
            return false;
        }
        return true;
    }

    internal static void ApplyVerification(IEnumerable<UpdateEntry> entries, UpdateHealthReport report, bool norwegian)
    {
        foreach (var entry in entries)
            ApplyOne(entry, report, norwegian);
    }

    internal static string HonestUnavailableSentence(bool norwegian) => norwegian
        ? "Microsofts problemliste er ikke tilgjengelig. Dette betyr ikke at det ikke finnes kjente problemer."
        : "Microsoft's issue list is unavailable. This does not mean there are no known issues.";

    /// <summary>Left-menu UHP text. The report keeps HeaderStatus; only this sidebar label says Unknown.</summary>
    internal static string SidebarHeaderStatus(string headerStatus, bool norwegian)
    {
        if (headerStatus is "Ikke tilgjengelig" or "Unavailable" or "Ukjent" or "Unknown")
            return norwegian ? "Ukjent" : "Unknown";
        if (!norwegian && headerStatus == "Tiltak nødvendig")
            return "Action needed";
        if (!norwegian && headerStatus.EndsWith(" varsel", StringComparison.Ordinal))
            return headerStatus.Replace(" varsel", " notice(s)");
        return headerStatus;
    }

    private static void ApplyOne(UpdateEntry entry, UpdateHealthReport report, bool norwegian)
    {
        bool windows = !string.Equals(entry.Category, "Application", StringComparison.OrdinalIgnoreCase)
                       && !string.Equals(entry.Source, "WinGet", StringComparison.OrdinalIgnoreCase);
        if (!windows)
        {
            entry.VerificationTooltip = CombineTooltip(entry, report, null, norwegian);
            return;
        }

        if (report.Freshness != AdvisoryFreshness.Fresh || !report.Source.IssueListRetrieved)
        {
            entry.ShowVerification = true;
            entry.VerificationLabel = norwegian ? "Ikke kontrollert" : "Not checked";
            entry.VerificationColorHex = "#8A8A8A";
            entry.VerificationTooltip = CombineTooltip(entry, report, null, norwegian);
            return;
        }

        var match = report.Assessments.FirstOrDefault(item => KbMatches(item, UpdateAdvisoryMatcher.NormalizeKb(entry.KB), entry.Title)
            && item.Applicability is not LocalApplicability.NotAffected);
        if (match is null)
        {
            if (entry.ShowVerification)
            {
                entry.VerificationLabel = norwegian ? "Verifisert" : "Verified";
                entry.VerificationColorHex = "#107C41";
            }
            entry.VerificationTooltip = CombineTooltip(entry, report, null, norwegian);
            return;
        }

        entry.ShowVerification = true;
        switch (match.Applicability)
        {
            case LocalApplicability.ResolutionAvailable:
                entry.VerificationLabel = norwegian ? "Feilretting" : "Fix available";
                entry.VerificationColorHex = "#CA5010";
                break;
            case LocalApplicability.MitigationAvailable:
                entry.VerificationLabel = norwegian ? "Tiltak nødvendig" : "Action needed";
                entry.VerificationColorHex = "#CA5010";
                break;
            case LocalApplicability.ConfirmedApplicable when match.Risk == LocalRisk.Severe:
                entry.VerificationLabel = norwegian ? "Kjent problem" : "Known issue";
                entry.VerificationColorHex = "#C42B1C";
                break;
            case LocalApplicability.ConfirmedApplicable:
            case LocalApplicability.PotentiallyAffected:
                entry.VerificationLabel = norwegian ? "Kjent problem" : "Known issue";
                entry.VerificationColorHex = "#CA5010";
                break;
            case LocalApplicability.ResolutionInstalled:
                entry.VerificationLabel = norwegian ? "Verifisert" : "Verified";
                entry.VerificationColorHex = "#107C41";
                break;
            default:
                entry.VerificationLabel = norwegian ? "Ikke kontrollert" : "Not checked";
                entry.VerificationColorHex = "#8A8A8A";
                break;
        }
        entry.VerificationTooltip = CombineTooltip(entry, report, match, norwegian);
    }

    private static bool KbMatches(AdvisoryAssessment assessment, string kb, string? title)
    {
        if (kb.Length > 0 && assessment.Advisory.AffectedKbs.Any(item => UpdateAdvisoryMatcher.NormalizeKb(item) == kb))
            return true;
        return kb.Length > 0 && (title ?? "").Contains(kb, StringComparison.OrdinalIgnoreCase);
    }

    private static string CombineTooltip(UpdateEntry entry, UpdateHealthReport report, AdvisoryAssessment? match, bool norwegian)
    {
        var checks = entry.VerificationChecks ?? new List<string>();
        bool hardware = checks.Any(check => check is "hardwareId" or "machineType" or "biosFamily" or "manufacturer" or "product");
        bool software = checks.Any(check => check is "windows" or "architecture" or "version");
        string hardwareLine = hardware
            ? (norwegian ? "Kontrollert" : "Checked")
            : (norwegian ? "Ikke relevant for denne raden" : "Not applicable to this row");
        string softwareLine = software
            ? (norwegian ? "Kontrollert" : "Checked")
            : (norwegian ? "Ikke kontrollert" : "Not checked");
        string issueLine = report.Freshness != AdvisoryFreshness.Fresh || !report.Source.IssueListRetrieved
            ? HonestUnavailableSentence(norwegian)
            : match is null
                ? (norwegian
                    ? "Ingen samsvarende sak i den hentede listen. Et grønt skjold betyr ikke at oppdateringen er garantert feilfri."
                    : "No matching item in the retrieved list. A green shield does not mean the update is guaranteed to be defect-free.")
                : (norwegian ? "Lokal vurdering: " : "Local result: ") + match.Applicability + " — " + match.ApplicabilityReason;
        string freshness = report.Freshness switch
        {
            AdvisoryFreshness.Fresh => norwegian ? "Fersk" : "Fresh",
            AdvisoryFreshness.Stale => norwegian ? "Utdatert" : "Outdated",
            _ => norwegian ? "Ikke tilgjengelig" : "Unavailable"
        };
        string when = entry.VerifiedAt is DateTimeOffset at
            ? at.ToLocalTime().ToString("dd.MM.yyyy HH:mm")
            : report.LastSuccessfulCheck?.ToLocalTime().ToString("dd.MM.yyyy HH:mm") ?? "—";
        return string.Join(Environment.NewLine, new[]
        {
            (norwegian ? "Maskinvarekompatibilitet: " : "Hardware compatibility: ") + hardwareLine,
            (norwegian ? "Programvareanvendelse: " : "Software applicability: ") + softwareLine,
            (norwegian ? "Microsoft kjent problem: " : "Microsoft known issue: ") + issueLine,
            norwegian ? "Pakkesignatur: Ikke kontrollert" : "Package signature: Not checked",
            (norwegian ? "Tidspunkt: " : "Verified at: ") + when,
            (norwegian ? "Rådgivning: " : "Advisory data: ") + freshness
        });
    }
}
