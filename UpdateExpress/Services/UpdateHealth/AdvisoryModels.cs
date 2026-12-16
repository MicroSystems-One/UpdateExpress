namespace UpdateExpress.Services.UpdateHealth;

/// <summary>Official Microsoft issue states. Unknown is only used when a payload cannot be mapped.</summary>
internal enum MicrosoftIssueStatus
{
    Reported,
    Investigating,
    Confirmed,
    Mitigated,
    MitigatedExternal,
    Resolved,
    ResolvedExternal,
    Unknown
}

/// <summary>Local conclusion. A matching KB alone never produces ConfirmedApplicable.</summary>
internal enum LocalApplicability
{
    NotAffected,
    PotentiallyAffected,
    ConfirmedApplicable,
    MitigationAvailable,
    ResolutionAvailable,
    ResolutionInstalled,
    UnableToDetermine,
    AdvisoryDataUnavailable
}

internal enum AdvisoryFreshness
{
    Fresh,
    Stale,
    Unavailable
}

/// <summary>Local risk inferred from documented issue categories. This is not a Microsoft severity rating.</summary>
internal enum LocalRisk
{
    Informational,
    Moderate,
    High,
    Severe
}

internal enum InformationOrigin
{
    MicrosoftProvided,
    LocallyInferred,
    AdministratorSupplied
}

internal enum RemediationKind
{
    None,
    InstallResolvingUpdate,
    InstallOutOfBandUpdate,
    KnownIssueRollback,
    UninstallUpdate,
    OpenDocumentation,
    RestartWindows,
    QuickMachineRecovery
}

internal enum RemovalSupport
{
    Unknown,
    Supported,
    NotSupported
}

/// <summary>
/// Normalized advisory. Microsoft fields stay empty when the source did not provide them.
/// This type never synthesizes a replacement KB.
/// </summary>
internal sealed class UpdateAdvisory
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
    public string SourceUrl { get; init; } = "";
    public string SourceName { get; init; } = "";
    public DateTimeOffset? PublishedAt { get; init; }
    public DateTimeOffset? ModifiedAt { get; init; }
    public IReadOnlyList<string> AffectedKbs { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> AffectedVersions { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> AffectedBuilds { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> HardwareConditions { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> SoftwareConditions { get; init; } = Array.Empty<string>();
    public MicrosoftIssueStatus Status { get; init; } = MicrosoftIssueStatus.Unknown;
    /// <summary>Microsoft's own severity text, when the payload contains one.</summary>
    public string MicrosoftSeverity { get; init; } = "";
    public string Mitigation { get; init; } = "";
    public string ResolvingKb { get; init; } = "";
    public RemediationKind DocumentedRemediation { get; init; } = RemediationKind.None;
    public RemovalSupport Removal { get; init; } = RemovalSupport.Unknown;
    public bool RestartRequired { get; init; }
    public InformationOrigin Origin { get; init; } = InformationOrigin.MicrosoftProvided;
    public bool ExperimentalSource { get; init; }
    public bool ContainsUntrustedCommands { get; init; }
}

internal sealed class InstalledPackage
{
    public string Kb { get; init; } = "";
    public string UpdateId { get; init; } = "";
    public string Revision { get; init; } = "";
    public DateTimeOffset? InstalledAt { get; init; }
    public string Status { get; init; } = "";
    /// <summary>True only when servicing metadata shows the package is still installed, not merely present in history.</summary>
    public bool Active { get; init; }
    public bool Superseded { get; init; }
    public bool Removable { get; init; }
}

internal sealed class LocalUpdateInventory
{
    public string Edition { get; init; } = "";
    public string ProductName { get; init; } = "";
    public string DisplayVersion { get; init; } = "";
    public string Build { get; init; } = "";
    public string Ubr { get; init; } = "";
    public string Architecture { get; init; } = "";
    public bool PendingRestart { get; init; }
    public bool InventoryComplete { get; init; } = true;
    public IReadOnlyList<InstalledPackage> Packages { get; init; } = Array.Empty<InstalledPackage>();
    public IReadOnlyList<string> AvailableKbs { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> HardwareTokens { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> SupersededKbs { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> ActiveKbs => Packages.Where(p => p.Active && !p.Superseded).Select(p => p.Kb).Where(kb => kb.Length > 0).ToList();
    public IReadOnlyList<string> HistoricalKbs => Packages.Where(p => !p.Active || p.Superseded).Select(p => p.Kb).Where(kb => kb.Length > 0).ToList();
}

internal sealed class AdvisoryAssessment
{
    public UpdateAdvisory Advisory { get; init; } = new();
    public LocalApplicability Applicability { get; init; }
    public string ApplicabilityReason { get; init; } = "";
    public LocalRisk Risk { get; init; }
    public string RiskCategory { get; init; } = "";
    public bool RiskIsLocalInference { get; init; } = true;
    public bool ResolutionInstalled { get; init; }
    public bool AffectedPackageActive { get; init; }
    public bool AffectedPackageAvailable { get; init; }
    public DateTimeOffset VerifiedAt { get; init; }
    public string RecommendedAction { get; init; } = "";
}

internal sealed class AdvisorySourceState
{
    public bool AnySourceReachable { get; init; }
    /// <summary>True only when a provider returned an actual issue collection, including an empty one.</summary>
    public bool IssueListRetrieved { get; init; }
    public DateTimeOffset? RetrievedAt { get; init; }
    public string Detail { get; init; } = "";
    public IReadOnlyList<string> Sources { get; init; } = Array.Empty<string>();
}

internal sealed class UpdateHealthReport
{
    public AdvisoryFreshness Freshness { get; init; } = AdvisoryFreshness.Unavailable;
    public AdvisorySourceState Source { get; init; } = new();
    public IReadOnlyList<AdvisoryAssessment> Assessments { get; init; } = Array.Empty<AdvisoryAssessment>();
    public int MonitoredUpdates { get; init; }
    public int ApplicableIssues { get; init; }
    public int PotentialIssues { get; init; }
    public int ResolutionsAvailable { get; init; }
    public DateTimeOffset? LastSuccessfulCheck { get; init; }
    public string HeaderStatus { get; init; } = "Ikke tilgjengelig";

    public static UpdateHealthReport Unavailable(string detail) => new()
    {
        Freshness = AdvisoryFreshness.Unavailable,
        Source = new AdvisorySourceState { Detail = detail },
        HeaderStatus = "Ikke tilgjengelig"
    };
}

internal sealed class UpdateHealthPolicy
{
    public TimeSpan RefreshInterval { get; init; } = TimeSpan.FromMinutes(60);
    /// <summary>Severe confirmed issues are held from unattended install only until this elapses. Security updates are not blocked forever.</summary>
    public TimeSpan SevereHold { get; init; } = TimeSpan.FromDays(7);
}

internal sealed class AdvisoryFetchResult
{
    public string SourceName { get; init; } = "";
    public bool Reachable { get; init; }
    public bool IssueListRetrieved { get; init; }
    public bool Experimental { get; init; }
    public string Detail { get; init; } = "";
    public IReadOnlyList<UpdateAdvisory> Advisories { get; init; } = Array.Empty<UpdateAdvisory>();
}
