using UpdateExpress.Models;
using UpdateExpress.Services;
using UpdateExpress.Services.UpdateHealth;
using Xunit;

namespace UpdateExpress.Tests;

public class UpdateHealthProtectionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 18, 0, 0, TimeSpan.Zero);

    private static LocalUpdateInventory Pc(params InstalledPackage[] packages) => new()
    {
        ProductName = "Windows 11 Pro",
        Edition = "Professional",
        DisplayVersion = "24H2",
        Build = "26100",
        Ubr = "1000",
        Architecture = "X64",
        InventoryComplete = true,
        Packages = packages,
        AvailableKbs = new[] { "5040000" },
        HardwareTokens = new[] { "Intel UHD Graphics", "Realtek RTL8922AE" }
    };

    private static UpdateAdvisory Issue(
        string id,
        string kb,
        MicrosoftIssueStatus status,
        string title,
        string version = "Windows 11",
        string build = "26100",
        string resolving = "",
        string hardware = "",
        string mitigation = "",
        RemediationKind remediation = RemediationKind.None,
        RemovalSupport removal = RemovalSupport.Unknown) => new()
    {
        Id = id,
        Title = title,
        Description = title,
        SourceUrl = "https://learn.microsoft.com/en-us/windows/release-health/",
        SourceName = "Test",
        ModifiedAt = Now,
        AffectedKbs = string.IsNullOrEmpty(kb) ? Array.Empty<string>() : new[] { kb },
        AffectedVersions = string.IsNullOrEmpty(version) ? Array.Empty<string>() : new[] { version },
        AffectedBuilds = string.IsNullOrEmpty(build) ? Array.Empty<string>() : new[] { build },
        HardwareConditions = string.IsNullOrEmpty(hardware) ? Array.Empty<string>() : new[] { hardware },
        Status = status,
        Origin = InformationOrigin.MicrosoftProvided,
        ResolvingKb = resolving,
        Mitigation = mitigation,
        DocumentedRemediation = remediation,
        Removal = removal
    };

    private static UpdateHealthReport Report(LocalUpdateInventory inventory, params UpdateAdvisory[] advisories) =>
        UpdateHealthProtectionService.Evaluate(inventory, advisories, new AdvisorySourceState
        {
            AnySourceReachable = true,
            IssueListRetrieved = true,
            RetrievedAt = Now
        }, Now, TimeSpan.FromMinutes(60));

    [Fact]
    public void NoDocumentedIssue_StaysVerified_WithoutClaimingTheUpdateIsDefectFree()
    {
        var report = Report(Pc());
        Assert.Equal("OK", report.HeaderStatus);
        Assert.Equal(0, report.ApplicableIssues);
        var entry = new UpdateEntry
        {
            Title = "Cumulative Update",
            KB = "KB5039999",
            Category = "Programvare / sikkerhet",
            Source = "WUA / Software",
            ShowVerification = true,
            VerificationChecks = new List<string> { "windows", "architecture" }
        };
        UpdateHealthProtectionService.ApplyVerification(new[] { entry }, report, norwegian: true);
        Assert.Equal("Verifisert", entry.VerificationLabel);
        Assert.Equal("#107C41", entry.VerificationColorHex);
        Assert.Contains("garantert feilfri", entry.VerificationTooltip);
        Assert.Contains("Pakkesignatur: Ikke kontrollert", entry.VerificationTooltip);
    }

    [Fact]
    public void ConfirmedSevereIssue_BlocksUnattendedInstallTemporarily()
    {
        var advisory = Issue("adv-1", "5034123", MicrosoftIssueStatus.Confirmed, "Devices fail to start with a blue screen");
        var inventory = Pc(new InstalledPackage { Kb = "5034123", Active = true });
        var report = Report(inventory, advisory);
        var entry = new UpdateEntry { KB = "KB5034123", Title = advisory.Title, Category = "Programvare / sikkerhet", Source = "WUA / Software" };
        var policy = new UpdateHealthPolicy();
        var seen = new Dictionary<string, DateTimeOffset> { ["adv-1"] = Now };
        Assert.False(UpdateHealthProtectionService.AllowsUnattended(entry, report, policy, Now, seen, new HashSet<string>()));
        Assert.True(UpdateHealthProtectionService.AllowsUnattended(entry, report, policy, Now.AddDays(8), seen, new HashSet<string>()));
        Assert.True(UpdateHealthProtectionService.AllowsUnattended(entry, report, policy, Now, seen, new HashSet<string> { "adv-1" }));
        UpdateHealthProtectionService.ApplyVerification(new[] { entry }, report, norwegian: true);
        Assert.Equal("Kjent problem", entry.VerificationLabel);
        Assert.Equal("#C42B1C", entry.VerificationColorHex);
    }

    [Fact]
    public void IssueForAnotherWindowsVersion_IsNotAffected()
    {
        var advisory = Issue("adv-10", "5034123", MicrosoftIssueStatus.Confirmed, "Printing fails", version: "Windows 10", build: "19045");
        var assessment = UpdateAdvisoryMatcher.Match(advisory, Pc(new InstalledPackage { Kb = "5034123", Active = true }), Now);
        Assert.Equal(LocalApplicability.NotAffected, assessment.Applicability);
    }

    [Fact]
    public void IssueForHardwareThatIsAbsent_IsNotAffected()
    {
        var advisory = Issue("adv-hw", "5034123", MicrosoftIssueStatus.Confirmed, "Storage timeout", hardware: "Surface Dock");
        var assessment = UpdateAdvisoryMatcher.Match(advisory, Pc(new InstalledPackage { Kb = "5034123", Active = true }), Now);
        Assert.Equal(LocalApplicability.NotAffected, assessment.Applicability);
        Assert.Contains("hardware", assessment.ApplicabilityReason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AdvisoryPublishedAfterInstall_IsDetectedAndNotifiedOnce()
    {
        var installed = Pc(new InstalledPackage { Kb = "5034123", Active = true });
        var advisory = Issue("adv-new", "5034123", MicrosoftIssueStatus.Confirmed, "Remote Desktop disconnects");
        var report = Report(installed, advisory);
        Assert.Equal(LocalApplicability.ConfirmedApplicable, report.Assessments[0].Applicability);
        var first = UpdateHealthNotificationService.Plan(report, new HashSet<string>(), new Dictionary<string, DateTimeOffset>(), Now);
        Assert.Single(first);
        var second = UpdateHealthNotificationService.Plan(report, first.Select(item => item.Key).ToHashSet(), new Dictionary<string, DateTimeOffset>(), Now);
        Assert.Empty(second);
    }

    [Fact]
    public void ResolvingCumulativeUpdate_IsRecommendedUntilItIsInstalled()
    {
        var offered = new LocalUpdateInventory
        {
            ProductName = "Windows 11 Pro",
            DisplayVersion = "24H2",
            Build = "26100",
            InventoryComplete = true,
            Packages = new[] { new InstalledPackage { Kb = "5034123", Active = true } },
            AvailableKbs = new[] { "5041000" },
            HardwareTokens = Array.Empty<string>()
        };
        var waiting = UpdateAdvisoryMatcher.Match(
            Issue("adv-fix", "5034123", MicrosoftIssueStatus.Confirmed, "Printing fails", resolving: "5041000"), offered, Now);
        Assert.Equal(LocalApplicability.ResolutionAvailable, waiting.Applicability);
        Assert.Contains("5041000", waiting.RecommendedAction);

        var done = UpdateAdvisoryMatcher.Match(
            Issue("adv-fix", "5034123", MicrosoftIssueStatus.Resolved, "Printing fails", resolving: "5041000"),
            Pc(new InstalledPackage { Kb = "5034123", Active = true }, new InstalledPackage { Kb = "5041000", Active = true }), Now);
        Assert.Equal(LocalApplicability.ResolutionInstalled, done.Applicability);
    }

    [Fact]
    public void KnownIssueRollback_OpensDocumentation_AndRunsNoCommand()
    {
        var advisory = Issue("adv-kir", "5034123", MicrosoftIssueStatus.Mitigated, "Authentication fails",
            mitigation: "See the documented Known Issue Rollback policy.", remediation: RemediationKind.KnownIssueRollback);
        var assessment = UpdateAdvisoryMatcher.Match(advisory, Pc(new InstalledPackage { Kb = "5034123", Active = true }), Now);
        var plan = UpdateRemediationService.Plan(assessment, package: null, signatureWasChecked: false);
        Assert.Equal(RemediationOutcome.OpenArticle, plan.Outcome);
        Assert.False(plan.CommandsExecuted);
        Assert.True(UpdateRemediationService.IsMicrosoftDocumentationUrl(plan.Url));
    }

    [Fact]
    public void PermanentPackage_CannotBeUninstalled()
    {
        var advisory = Issue("adv-perm", "5034123", MicrosoftIssueStatus.Confirmed, "Startup failure",
            remediation: RemediationKind.UninstallUpdate, removal: RemovalSupport.Supported);
        var result = UpdateUninstallSafetyValidator.Evaluate(advisory, Pc(new InstalledPackage { Kb = "5034123", Active = true, Removable = false }), administratorConfirmed: true, unattended: false);
        Assert.Contains("cannot be removed", result.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.False(result.Allowed);
    }

    [Fact]
    public void UnavailableAdvisoryService_DoesNotClaimThereAreNoIssues()
    {
        var report = UpdateHealthProtectionService.Evaluate(Pc(), Array.Empty<UpdateAdvisory>(), new AdvisorySourceState
        {
            AnySourceReachable = false,
            IssueListRetrieved = false
        }, Now, TimeSpan.FromMinutes(60));
        Assert.Equal(AdvisoryFreshness.Unavailable, report.Freshness);
        Assert.Equal("Ikke tilgjengelig", report.HeaderStatus);
        Assert.Equal("Ukjent", UpdateHealthProtectionService.SidebarHeaderStatus(report.HeaderStatus, norwegian: true));
        Assert.Equal("Unknown", UpdateHealthProtectionService.SidebarHeaderStatus(report.HeaderStatus, norwegian: false));
        var entry = new UpdateEntry { KB = "KB1", Category = "Programvare / sikkerhet", Source = "WUA / Software", ShowVerification = true };
        UpdateHealthProtectionService.ApplyVerification(new[] { entry }, report, norwegian: false);
        Assert.Equal("Not checked", entry.VerificationLabel);
        Assert.Contains("does not mean there are no known issues", entry.VerificationTooltip);
    }

    [Fact]
    public void SidebarUhpStatus_Unavailable_SaysUnknown_InBothLanguages()
    {
        Assert.Equal("Ukjent", UpdateHealthProtectionService.SidebarHeaderStatus("Ikke tilgjengelig", norwegian: true));
        Assert.Equal("Unknown", UpdateHealthProtectionService.SidebarHeaderStatus("Ikke tilgjengelig", norwegian: false));
        Assert.Equal("Ukjent", UpdateHealthProtectionService.SidebarHeaderStatus("Unavailable", norwegian: true));
        Assert.Equal("Unknown", UpdateHealthProtectionService.SidebarHeaderStatus("Unavailable", norwegian: false));
        Assert.Equal("OK", UpdateHealthProtectionService.SidebarHeaderStatus("OK", norwegian: true));
        Assert.Equal("OK", UpdateHealthProtectionService.SidebarHeaderStatus("OK", norwegian: false));
        Assert.Equal("Tiltak nødvendig", UpdateHealthProtectionService.SidebarHeaderStatus("Tiltak nødvendig", norwegian: true));
        Assert.Equal("Action needed", UpdateHealthProtectionService.SidebarHeaderStatus("Tiltak nødvendig", norwegian: false));
        Assert.Equal("2 varsel", UpdateHealthProtectionService.SidebarHeaderStatus("2 varsel", norwegian: true));
        Assert.Equal("2 notice(s)", UpdateHealthProtectionService.SidebarHeaderStatus("2 varsel", norwegian: false));
    }

    [Fact]
    public void StaleIssueList_SidebarSaysUnknown_AndDoesNotClaimNoProblems()
    {
        var report = UpdateHealthProtectionService.Evaluate(Pc(), Array.Empty<UpdateAdvisory>(), new AdvisorySourceState
        {
            AnySourceReachable = true,
            IssueListRetrieved = true,
            RetrievedAt = Now.AddHours(-3)
        }, Now, TimeSpan.FromMinutes(60));
        Assert.Equal(AdvisoryFreshness.Stale, report.Freshness);
        Assert.Equal("Ikke tilgjengelig", report.HeaderStatus);
        Assert.Equal("Ukjent", UpdateHealthProtectionService.SidebarHeaderStatus(report.HeaderStatus, norwegian: true));
        Assert.Equal("Unknown", UpdateHealthProtectionService.SidebarHeaderStatus(report.HeaderStatus, norwegian: false));
        var entry = new UpdateEntry { KB = "KB1", Category = "Programvare / sikkerhet", Source = "WUA / Software", ShowVerification = true };
        UpdateHealthProtectionService.ApplyVerification(new[] { entry }, report, norwegian: false);
        Assert.Equal("Not checked", entry.VerificationLabel);
        Assert.Contains("does not mean there are no known issues", entry.VerificationTooltip);
    }

    [Fact]
    public void HardwareConditionedIssue_IsNotAffected_WhenThisPcHardwareTokensAreMissing()
    {
        var advisory = Issue("adv-hw-empty", "5034123", MicrosoftIssueStatus.Confirmed, "Graphics timeout", hardware: "Intel UHD Graphics");
        var inventory = new LocalUpdateInventory
        {
            ProductName = "Windows 11 Pro",
            Edition = "Professional",
            DisplayVersion = "24H2",
            Build = "26100",
            Ubr = "1000",
            Architecture = "X64",
            InventoryComplete = true,
            Packages = new[] { new InstalledPackage { Kb = "5034123", Active = true } },
            AvailableKbs = new[] { "5040000" },
            HardwareTokens = Array.Empty<string>()
        };
        var assessment = UpdateAdvisoryMatcher.Match(advisory, inventory, Now);
        Assert.Equal(LocalApplicability.NotAffected, assessment.Applicability);
        Assert.Contains("hardware", assessment.ApplicabilityReason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void OutdatedCache_IsStale()
    {
        var freshness = UpdateHealthProtectionService.JudgeFreshness(new AdvisorySourceState
        {
            IssueListRetrieved = true,
            RetrievedAt = Now.AddDays(-3)
        }, Now, TimeSpan.FromMinutes(60));
        Assert.Equal(AdvisoryFreshness.Stale, freshness);
    }

    [Fact]
    public void HistoricalKb_IsNotTreatedAsActive()
    {
        var inventory = Pc(new InstalledPackage { Kb = "5034123", Active = false, Superseded = true });
        var assessment = UpdateAdvisoryMatcher.Match(
            Issue("adv-old", "5034123", MicrosoftIssueStatus.Confirmed, "Printing fails"), inventory, Now);
        Assert.Equal(LocalApplicability.NotAffected, assessment.Applicability);
    }

    [Fact]
    public void StatusChange_ProducesANewNotice()
    {
        var inventory = Pc(new InstalledPackage { Kb = "5034123", Active = true });
        var confirmed = Report(inventory, Issue("adv-1", "5034123", MicrosoftIssueStatus.Confirmed, "Printing fails"));
        var sent = UpdateHealthNotificationService.Plan(confirmed, new HashSet<string>(), new Dictionary<string, DateTimeOffset>(), Now);
        var resolved = Report(inventory, Issue("adv-1", "5034123", MicrosoftIssueStatus.Resolved, "Printing fails", resolving: "5041000"));
        var again = UpdateHealthNotificationService.Plan(resolved, sent.Select(item => item.Key).ToHashSet(), new Dictionary<string, DateTimeOffset>(), Now);
        Assert.NotEmpty(again);
        Assert.Equal(LocalApplicability.ResolutionAvailable, resolved.Assessments[0].Applicability);
    }

    [Fact]
    public void UninstallWithoutAdministratorConfirmation_IsRefused()
    {
        var advisory = Issue("adv-u", "5034123", MicrosoftIssueStatus.Confirmed, "Startup failure and blue screen",
            remediation: RemediationKind.UninstallUpdate, removal: RemovalSupport.Supported);
        var inventory = Pc(new InstalledPackage { Kb = "5034123", Active = true, Removable = true });
        var result = UpdateUninstallSafetyValidator.Evaluate(advisory, inventory, administratorConfirmed: false, unattended: false);
        Assert.False(result.Allowed);
        Assert.False(UpdateUninstallSafetyValidator.Evaluate(advisory, inventory, administratorConfirmed: true, unattended: true).Allowed);
    }

    [Fact]
    public void RemediationWithoutSignatureVerification_IsNotInstalled()
    {
        var assessment = UpdateAdvisoryMatcher.Match(
            Issue("adv-sig", "5034123", MicrosoftIssueStatus.Confirmed, "Printing fails", resolving: "5041000"),
            Pc(new InstalledPackage { Kb = "5034123", Active = true }), Now);
        var plan = UpdateRemediationService.Plan(assessment, new RemediationPackage
        {
            Kb = "5041000",
            OfferedByWindowsUpdate = true,
            SignatureVerified = false
        }, signatureWasChecked: false);
        Assert.Equal(RemediationOutcome.Blocked, plan.Outcome);
        Assert.False(plan.PackageInstalled);
        Assert.False(plan.CommandsExecuted);
    }

    [Fact]
    public void HardwareCompatibilityProtection_StillRejectsTheOtherLenovoBios()
    {
        var decision = UpdateCompatibility.Evaluate(new UpdateEntry
        {
            Title = "Lenovo Flash BIOS Update M65KT18A",
            Category = "Driver / firmware",
            DriverClassification = "Firmware",
            Source = "OEM / Lenovo",
            ExternalUrl = "https://example.test/bios.exe",
            CatalogMachineType = "13GN"
        }, new CompatibilityContext
        {
            MachineType = "13GN",
            BiosFamily = "M66KT",
            OperatingSystem = "Windows 11",
            Architecture = "X64"
        });
        Assert.False(decision.Visible);
        Assert.False(decision.InstallPermitted);
    }

    [Fact]
    public void WindowsSecurityUpdate_RemainsVisibleWhenAdvisoryDataIsAbsent()
    {
        var security = new UpdateEntry
        {
            Title = "2026-12 Cumulative Update for Windows 11 for x64-based Systems (KB9999999)",
            Category = "Programvare / sikkerhet",
            Source = "WUA / Software",
            UpdateId = "security-uhp",
            IsSecurityUpdate = true,
            SafeDefault = true
        };
        var result = UpdateCompatibility.KeepApplicable(new[] { security }, new CompatibilityContext
        {
            OperatingSystem = "Windows 11",
            Architecture = "X64"
        }, logRejections: false);
        Assert.Single(result.Updates);
    }

    [Fact]
    public void UntrustedCommandsInAdvisoryText_AreNeverExecuted()
    {
        var advisory = Issue("adv-cmd", "5034123", MicrosoftIssueStatus.Confirmed, "Printing fails",
            mitigation: "Run powershell -enc SQBFAFgA");
        var assessment = UpdateAdvisoryMatcher.Match(advisory, Pc(new InstalledPackage { Kb = "5034123", Active = true }), Now);
        var plan = UpdateRemediationService.Plan(assessment, package: null, signatureWasChecked: false);
        Assert.True(assessment.Advisory.ContainsUntrustedCommands);
        Assert.Equal(RemediationOutcome.RejectedUntrustedContent, plan.Outcome);
        Assert.False(plan.CommandsExecuted);
    }

    [Fact]
    public async Task ReleaseHealthProbe_DoesNotInventAdvisories()
    {
        var provider = new MicrosoftReleaseHealthProvider((_, _) => Task.FromResult(200));
        var result = await provider.FetchAsync(CancellationToken.None);
        Assert.True(result.Reachable);
        Assert.False(result.IssueListRetrieved);
        Assert.Empty(result.Advisories);
    }

    [Fact]
    public void GraphBetaPayload_MapsOfficialStatus_AndDropsCommands()
    {
        const string json = """
        {"value":[{"id":"ki-1","title":"Printing fails","description":"Run powershell -enc AA==","status":"confirmed","webViewUrl":"https://learn.microsoft.com/en-us/windows/release-health/","originatingKnowledgeBaseArticle":[{"id":"KB5034123"}],"resolvingKnowledgeBaseArticle":[{"knowledgeBaseNumber":"5041000"}]}]}
        """;
        var parsed = MicrosoftGraphAdvisoryProvider.Parse(json);
        Assert.Equal(MicrosoftIssueStatus.Confirmed, parsed[0].Status);
        Assert.Contains("5034123", parsed[0].AffectedKbs);
        Assert.Equal("5041000", parsed[0].ResolvingKb);
        Assert.True(parsed[0].ContainsUntrustedCommands);
        Assert.True(parsed[0].ExperimentalSource);
        Assert.Contains("not configured", MicrosoftGraphAdvisoryProvider.NotConfigured().Detail, StringComparison.OrdinalIgnoreCase);
    }
}
