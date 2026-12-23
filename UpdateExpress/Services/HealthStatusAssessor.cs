using System.Net.NetworkInformation;
using System.Net.Sockets;
using UpdateExpress.Models;
using UpdateExpress.Services.Health;

namespace UpdateExpress.Services;

/// <summary>Traffic-light level for one Helsesjekk status check.</summary>
internal enum HealthStatusLevel
{
    Good,
    Warning,
    Critical,
    Unknown
}

/// <summary>One scored check on the Helsesjekk status report.</summary>
internal sealed record HealthStatusItem(
    string Id,
    string TitleKey,
    HealthStatusLevel Level,
    string StatusKey,
    string DetailKey,
    string? RecommendationKey,
    object[]? DetailArgs = null,
    object[]? RecommendationArgs = null)
{
    internal bool IsCritical => Level == HealthStatusLevel.Critical;

    internal int? ScorePoints => Level switch
    {
        HealthStatusLevel.Good => 100,
        HealthStatusLevel.Warning => 50,
        HealthStatusLevel.Critical => 0,
        _ => null
    };
}

/// <summary>Device identity shown at the top of the page and PDF.</summary>
internal sealed record HealthStatusIdentity(
    string DeviceName,
    string LocalIp,
    string? WanIp,
    string MachineTag = "");

/// <summary>Full Helsesjekk status snapshot used by the UI and PDF.</summary>
internal sealed record HealthStatusReport(
    HealthStatusIdentity Identity,
    IReadOnlyList<HealthStatusItem> Items,
    int OverallScore,
    DateTime GeneratedAt,
    IReadOnlyList<HealthStatusItem> CriticalItems,
    PcInfoSnapshot? PcInfo = null,
    InternetSpeedAssessment? InternetTest = null,
    IReadOnlyList<HealthRecommendation>? Improvements = null,
    HealthAssessmentSnapshot? Assessment = null)
{
    internal bool IncludesInternetTest => InternetTest is not null;

    internal IReadOnlyList<HealthReportPage> Pages =>
        HealthReportPages.Order(IncludesInternetTest);

    internal int? SystemHealthScore => Assessment?.Score.SystemHealthScore ?? (OverallScore > 0 || Assessment is null ? OverallScore : null);

    internal static HealthStatusReport Empty(HealthStatusIdentity identity) =>
        new(identity, Array.Empty<HealthStatusItem>(), 0, DateTime.Now, Array.Empty<HealthStatusItem>());
}

/// <summary>
/// Inputs the assessor needs from live readers and the main window's update inventory.
/// Kept as a DTO so unit tests can score without PowerShell or WUA.
/// </summary>
internal sealed record HealthStatusInputs(
    string DeviceName,
    string LocalIp,
    string? WanIp,
    DefenderState? Defender,
    IReadOnlyDictionary<string, bool?> FirewallProfiles,
    IReadOnlyList<UpdateEntry> PendingUpdates,
    int ApplicationUpdateCount,
    IReadOnlyList<DriveHealthInfo> Drives,
    bool? InternetOk,
    string? InternetDetail,
    WindowsSupportReader.Result OsSupport,
    Windows11Eligibility.Decision? Windows11,
    /// <summary>True after a finished Windows Update search this session (including empty).</summary>
    bool WindowsInventoryKnown,
    /// <summary>True after a finished WinGet/application scan (including empty).</summary>
    bool ApplicationInventoryKnown,
    PcInfoSnapshot? PcInfo = null,
    NetworkInternetResult? InternetTestResult = null,
    int? InternetEmployeeCount = null,
    bool IncludeInternetTest = false,
    string MachineTag = "");

/// <summary>
/// Builds the Helsesjekk status report from existing Defender, firewall, disk, network,
/// Windows 11 eligibility, and update-inventory services.
/// </summary>
internal static class HealthStatusAssessor
{
    internal const string IdDefender = "defender";
    internal const string IdFirewall = "firewall";
    internal const string IdWindowsUpdates = "windows-updates";
    internal const string IdSoftwareUpdates = "software-updates";
    internal const string IdDriverUpdates = "driver-updates";
    internal const string IdDisk = "disk";
    internal const string IdInternet = "internet";
    internal const string IdWindows11 = "windows11";

    /// <summary>
    /// System Health Score 2.0 from the shared assessment engine.
    /// Unknown checks are not treated as approved. Internet performance is excluded.
    /// When nothing relevant has been completed, the score is 0 and Assessment.Score is null.
    /// </summary>
    internal static int Score(IEnumerable<HealthStatusItem> items)
    {
        var checks = items.Select(item => new HealthCheckResult
        {
            Id = item.Id,
            Category = CategoryFor(item.Id),
            DisplayNameKey = item.TitleKey,
            Status = item.Level switch
            {
                HealthStatusLevel.Good => HealthCheckStatus.Healthy,
                HealthStatusLevel.Warning => HealthCheckStatus.Warning,
                HealthStatusLevel.Critical => HealthCheckStatus.Critical,
                _ => HealthCheckStatus.NotAvailable
            },
            ScoreWeight = item.Id is IdInternet || item.Id == InternetTestAssessor.IdInternetPerformance ? 0 : 10
        });
        return HealthScoreCalculator.Calculate(checks).SystemHealthScore ?? 0;
    }

    internal static HealthStatusReport Build(HealthStatusInputs input) =>
        Build(new HealthAssessmentInputs { Legacy = input });

    internal static HealthStatusReport Build(HealthAssessmentInputs assessmentInputs)
    {
        var input = assessmentInputs.Legacy;
        var snapshot = HealthAssessmentService.Assess(assessmentInputs);
        var items = snapshot.Checks
            .Where(c => c.Category != HealthCheckCategory.Internet || c.Id == IdInternet)
            .Select(ToItem)
            .ToList();

        InternetSpeedAssessment? internetTest = snapshot.Internet?.Assessment;
        if (internetTest is not null)
        {
            int connectivityIndex = items.FindIndex(i => i.Id == IdInternet);
            var performance = InternetTestAssessor.ToHealthItem(internetTest);
            if (connectivityIndex >= 0)
                items[connectivityIndex] = performance;
            else
                items.Add(performance);
        }

        var critical = items.Where(i => i.IsCritical).ToList();
        int overall = snapshot.Score.SystemHealthScore ?? 0;
        var improvements = snapshot.Recommendations
            .Select(r => new HealthRecommendation(r.Key, r.Args))
            .ToList();
        return new HealthStatusReport(
            new HealthStatusIdentity(Show(input.DeviceName), Show(input.LocalIp), BlankToNull(input.WanIp), MachineTag.Display(input.MachineTag)),
            items,
            overall,
            snapshot.GeneratedAt,
            critical,
            input.PcInfo,
            internetTest,
            improvements,
            snapshot);
    }

    internal static HealthStatusItem ToItem(HealthCheckResult check) =>
        new(
            check.Id,
            check.DisplayNameKey,
            HealthStatusPresentation.ToLegacyLevel(check.Status),
            HealthStatusPresentation.StatusKey(check.Status),
            check.DescriptionKey,
            check.RecommendationKey,
            check.DescriptionArgs,
            check.RecommendationArgs);

    private static HealthCheckCategory CategoryFor(string id) => id switch
    {
        IdDefender or "sec-antivirus" or IdFirewall or "sec-lifecycle" => HealthCheckCategory.Security,
        IdWindowsUpdates or "upd-reboot" or IdWindows11 => HealthCheckCategory.WindowsUpdates,
        IdSoftwareUpdates => HealthCheckCategory.ApplicationUpdates,
        IdDriverUpdates => HealthCheckCategory.DriversFirmware,
        IdDisk or "hw-disk-space" or "hw-battery" => HealthCheckCategory.Hardware,
        _ => HealthCheckCategory.Security
    };

    /// <summary>
    /// Footer recommendations for any scored check under 100, plus internet guidance
    /// when a shared-bandwidth test was included.
    /// </summary>
    internal static IReadOnlyList<HealthRecommendation> BuildImprovements(
        IEnumerable<HealthStatusItem> items,
        InternetSpeedAssessment? internetTest,
        int overallScore)
    {
        if (overallScore >= 100)
            return Array.Empty<HealthRecommendation>();

        var list = new List<HealthRecommendation>();
        foreach (var item in items)
        {
            if (item.ScorePoints is not int points || points >= 100)
                continue;
            if (string.IsNullOrWhiteSpace(item.RecommendationKey))
                continue;
            list.Add(new HealthRecommendation(item.RecommendationKey, item.RecommendationArgs));
        }

        if (internetTest is not null)
        {
            foreach (var rec in internetTest.Recommendations)
            {
                if (list.Any(existing => existing.Key == rec.Key)) continue;
                list.Add(rec);
            }
        }

        if (list.Count == 0 && overallScore < 100)
        {
            list.Add(new HealthRecommendation(
                "Review each check below 100/100 and follow its recommendation."));
        }

        return list;
    }

    internal static HealthStatusItem AssessDefender(DefenderState? state)
    {
        const string title = "Windows Defender";
        if (state is null || state.ReadFailed || state.Level == "unknown")
        {
            return new(IdDefender, title, HealthStatusLevel.Unknown, "Unknown",
                "Defender status could not be verified.",
                "Open Security Overview and refresh Microsoft Defender.");
        }

        if (state.Level == "red")
        {
            bool outdated = (state.Label ?? "").Contains("Critical", StringComparison.OrdinalIgnoreCase)
                || (state.Label ?? "").Contains("7+", StringComparison.OrdinalIgnoreCase);
            if (outdated || (state.SignatureLastUpdated is DateTime updated
                && DateTime.Now - updated >= TimeSpan.FromDays(2)))
            {
                return new(IdDefender, title, HealthStatusLevel.Critical, "Antivirus not updated",
                    state.Details,
                    "Update Microsoft Defender security intelligence immediately.");
            }

            return new(IdDefender, title, HealthStatusLevel.Critical, "Protection disabled",
                state.Details,
                "Turn on Microsoft Defender real-time protection.");
        }

        if (state.Level == "orange")
        {
            // Signature age 2–6 days: treat as critical on the status report (antivirus not current).
            return new(IdDefender, title, HealthStatusLevel.Critical, "Antivirus not updated",
                state.Details,
                "Update Microsoft Defender security intelligence immediately.");
        }

        return new(IdDefender, title, HealthStatusLevel.Good, "Updated",
            state.Details, null);
    }

    internal static HealthStatusItem AssessFirewall(IReadOnlyDictionary<string, bool?> profiles)
    {
        const string title = "Firewall";
        if (profiles.Count == 0)
        {
            return new(IdFirewall, title, HealthStatusLevel.Unknown, "Unknown",
                "Firewall profiles could not be read.",
                "Open Security Overview and refresh the firewall check.");
        }

        var off = profiles.Where(p => p.Value == false).Select(p => p.Key).ToList();
        if (off.Count > 0)
        {
            string names = string.Join(", ", off);
            return new(IdFirewall, title, HealthStatusLevel.Critical, "Firewall off",
                "Firewall profile(s) disabled: {0}",
                "Turn on Windows Firewall for every network profile.",
                DetailArgs: new object[] { names });
        }

        if (profiles.Values.Any(v => v is null))
        {
            return new(IdFirewall, title, HealthStatusLevel.Warning, "Partially verified",
                "Some firewall profiles could not be confirmed as on.",
                "Review Windows Firewall in Security Overview.");
        }

        return new(IdFirewall, title, HealthStatusLevel.Good, "On",
            "Domain, private, and public firewall profiles are enabled.", null);
    }

    internal static HealthStatusItem AssessWindowsUpdates(IReadOnlyList<UpdateEntry> pending, bool inventoryKnown)
    {
        const string title = "Windows updates";
        if (!inventoryKnown)
        {
            return new(IdWindowsUpdates, title, HealthStatusLevel.Unknown, "Not checked",
                "Run Check for updates to refresh the Windows update inventory.",
                "Search for Windows updates on the Updates page.");
        }

        var windows = pending.Where(IsWindowsSoftwareUpdate).ToList();
        int critical = windows.Count(IsCriticalPriority);
        int total = windows.Count;
        if (critical > 0)
        {
            return new(IdWindowsUpdates, title, HealthStatusLevel.Critical, "Critical updates missing",
                "{0} Windows update(s) available, including {1} critical.",
                "Install critical Windows updates now.",
                DetailArgs: new object[] { total, critical });
        }

        if (total > 0)
        {
            return new(IdWindowsUpdates, title, HealthStatusLevel.Warning, "Updates available",
                "{0} Windows update(s) available.",
                "Install available Windows updates.",
                DetailArgs: new object[] { total });
        }

        return new(IdWindowsUpdates, title, HealthStatusLevel.Good, "Up to date",
            "No pending Windows updates in the current inventory.", null);
    }

    internal static HealthStatusItem AssessSoftwareUpdates(int appCount, bool inventoryKnown)
    {
        const string title = "Software updates";
        if (!inventoryKnown)
        {
            return new(IdSoftwareUpdates, title, HealthStatusLevel.Unknown, "Not checked",
                "Run Check for updates / Check WinGet to refresh application updates.",
                "Search for application updates on the Updates page.");
        }

        if (appCount > 0)
        {
            return new(IdSoftwareUpdates, title, HealthStatusLevel.Warning, "Updates available",
                "{0} application update(s) available.",
                "Install available application updates.",
                DetailArgs: new object[] { appCount });
        }

        return new(IdSoftwareUpdates, title, HealthStatusLevel.Good, "Up to date",
            "No pending application updates in the current inventory.", null);
    }

    internal static HealthStatusItem AssessDriverUpdates(IReadOnlyList<UpdateEntry> pending, bool inventoryKnown)
    {
        const string title = "Driver and firmware updates";
        if (!inventoryKnown)
        {
            return new(IdDriverUpdates, title, HealthStatusLevel.Unknown, "Not checked",
                "Run Check for updates to refresh driver and firmware inventory.",
                "Search for driver and firmware updates on the Updates page.");
        }

        var drivers = pending.Where(e => e.Category == "Driver / firmware").ToList();
        int critical = drivers.Count(IsCriticalPriority);
        int total = drivers.Count;
        if (critical > 0)
        {
            return new(IdDriverUpdates, title, HealthStatusLevel.Critical, "Critical updates missing",
                "{0} driver/firmware update(s) available, including {1} critical.",
                "Install critical driver and firmware updates now.",
                DetailArgs: new object[] { total, critical });
        }

        if (total > 0)
        {
            return new(IdDriverUpdates, title, HealthStatusLevel.Warning, "Updates available",
                "{0} driver/firmware update(s) available.",
                "Review and install driver and firmware updates.",
                DetailArgs: new object[] { total });
        }

        return new(IdDriverUpdates, title, HealthStatusLevel.Good, "Up to date",
            "No pending driver or firmware updates in the current inventory.", null);
    }

    internal static HealthStatusItem AssessDisks(IReadOnlyList<DriveHealthInfo> drives)
    {
        const string title = "Hard disk(s)";
        if (drives.Count == 0)
        {
            return new(IdDisk, title, HealthStatusLevel.Unknown, "Unknown",
                "No disk health data was returned.",
                "Open Harddrive status and refresh the scan.");
        }

        if (drives.Any(d => d.Level == DriveHealthLevel.Bad || d.PredictFailure == true))
        {
            var bad = drives.First(d => d.Level == DriveHealthLevel.Bad || d.PredictFailure == true);
            return new(IdDisk, title, HealthStatusLevel.Critical, "Disk problem",
                "Disk \"{0}\" reports a health problem.",
                "Back up important files and replace or repair the failing disk.",
                DetailArgs: new object[] { bad.DisplayName });
        }

        if (drives.Any(d => d.Level == DriveHealthLevel.Caution))
        {
            var caution = drives.First(d => d.Level == DriveHealthLevel.Caution);
            return new(IdDisk, title, HealthStatusLevel.Warning, "Caution",
                "Disk \"{0}\" reports a caution status.",
                "Monitor the disk and back up important files.",
                DetailArgs: new object[] { caution.DisplayName });
        }

        // Any Unknown (including mixed Good+Unknown) is not "Good" — unverified disks stay unverified.
        if (drives.Any(d => d.Level == DriveHealthLevel.Unknown))
        {
            return new(IdDisk, title, HealthStatusLevel.Unknown, "Partially verified",
                "Disk health could not be confirmed for every drive.",
                "Open Harddrive status for details.");
        }

        return new(IdDisk, title, HealthStatusLevel.Good, "Good",
            "{0} disk(s) report a healthy status.",
            null,
            DetailArgs: new object[] { drives.Count });
    }

    internal static HealthStatusItem AssessInternet(bool? ok, string? detail)
    {
        const string title = "Internet";
        if (ok is null)
        {
            return new(IdInternet, title, HealthStatusLevel.Unknown, "Unknown",
                detail ?? "Internet connectivity was not checked.",
                "Open Internet test and run a connectivity check.");
        }

        if (!ok.Value)
        {
            return new(IdInternet, title, HealthStatusLevel.Critical, "Offline or unreachable",
                detail ?? "This PC could not reach the internet.",
                "Check the network cable, Wi-Fi, and firewall rules.");
        }

        return new(IdInternet, title, HealthStatusLevel.Good, "Connected",
            detail ?? "Internet connectivity looks OK.", null);
    }

    /// <summary>
    /// Windows 11 readiness is reported when the PC is still on Windows 10.
    /// Hardware readiness (ready vs not compatible) wins over a bare “support ended” label when
    /// eligibility was evaluated — expired Windows 10 still needs the upgrade/refresh advice.
    /// </summary>
    /// <param name="osBuild">Optional build override for tests; defaults to this PC's build.</param>
    internal static HealthStatusItem? AssessWindows11(
        WindowsSupportReader.Result osSupport,
        Windows11Eligibility.Decision? decision,
        int? osBuild = null)
    {
        const string title = "Windows 11 readiness";
        int build = osBuild ?? Environment.OSVersion.Version.Build;
        bool alreadyWin11 = build >= Windows11Eligibility.FirstWindows11Build;
        if (alreadyWin11)
            return null;

        bool supportEnded = osSupport.Status == "expired";

        if (decision is null)
        {
            if (supportEnded)
            {
                return new(IdWindows11, title, HealthStatusLevel.Critical, "Windows support ended",
                    osSupport.Details,
                    "Upgrade to a supported Windows release.");
            }

            return new(IdWindows11, title, HealthStatusLevel.Unknown, "Not checked",
                "Windows 11 hardware readiness was not evaluated yet.",
                "Wait for the readiness check, or open Windows 11 Assistant when shown.");
        }

        if (decision.Eligible)
        {
            string detail = supportEnded
                ? "This PC runs Windows 10 (support ended) and meets the Windows 11 requirements."
                : "This PC runs Windows 10 and meets the Windows 11 requirements.";
            return new(IdWindows11, title, HealthStatusLevel.Critical, "Ready for Windows 11",
                detail,
                "Upgrade to Windows 11 using Microsoft's Windows 11 Installation Assistant.");
        }

        bool hardFail = decision.Requirements.Any(r =>
            r.Result == Windows11Eligibility.Check.NotMet
            && !r.Name.Equals("Windows 10", StringComparison.OrdinalIgnoreCase));

        if (hardFail)
        {
            string detail = supportEnded
                ? osSupport.Details + " " + decision.Summary
                : decision.Summary;
            return new(IdWindows11, title, HealthStatusLevel.Critical, "Not Windows 11 compatible",
                detail,
                "This PC does not meet Windows 11 hardware requirements. Plan a hardware refresh.");
        }

        // Still on Windows 10 but eligibility unknown / Windows 10 check alone failed.
        if (decision.Requirements.Any(r => r.Result == Windows11Eligibility.Check.Unknown))
        {
            if (supportEnded)
            {
                return new(IdWindows11, title, HealthStatusLevel.Critical, "Windows support ended",
                    osSupport.Details + " " + decision.Summary,
                    "Upgrade to a supported Windows release. Verify Windows 11 readiness with Microsoft's PC Health Check or Installation Assistant.");
            }

            return new(IdWindows11, title, HealthStatusLevel.Warning, "Compatibility unknown",
                decision.Summary,
                "Verify Windows 11 readiness with Microsoft's PC Health Check or Installation Assistant.");
        }

        if (supportEnded)
        {
            return new(IdWindows11, title, HealthStatusLevel.Critical, "Windows support ended",
                osSupport.Details + " " + decision.Summary,
                "Upgrade to a supported Windows release.");
        }

        return new(IdWindows11, title, HealthStatusLevel.Warning, "Not ready for Windows 11",
            decision.Summary,
            "Review Windows 11 requirements before upgrading.");
    }

    internal static async Task<(bool? Ok, string Detail)> ProbeInternetAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (!NetworkInterface.GetIsNetworkAvailable())
                return (false, "No network is available.");

            using var client = new TcpClient();
            var connect = client.ConnectAsync("www.microsoft.com", 443);
            var completed = await Task.WhenAny(connect, Task.Delay(TimeSpan.FromSeconds(5), cancellationToken))
                .ConfigureAwait(false);
            if (completed != connect)
                return (false, "Timed out reaching www.microsoft.com:443.");
            await connect.ConfigureAwait(false);
            return (true, "Reached www.microsoft.com over TCP 443.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return (false, "Internet check failed: " + ex.Message);
        }
    }

    private static bool IsWindowsSoftwareUpdate(UpdateEntry e) =>
        e.Category != "Driver / firmware"
        && (!string.IsNullOrEmpty(e.UpdateId) || e.Source == FeatureUpdateOfferReader.Source);

    private static bool IsCriticalPriority(UpdateEntry e) =>
        string.Equals(e.Priority, "Critical", StringComparison.OrdinalIgnoreCase)
        || string.Equals(PriorityGrade.ForUpdate(e).Display, "Critical", StringComparison.OrdinalIgnoreCase);

    private static string Show(string? value) =>
        string.IsNullOrWhiteSpace(value) || value == "—" ? "—" : value.Trim();

    private static string? BlankToNull(string? value) =>
        string.IsNullOrWhiteSpace(value) || value == "—" ? null : value.Trim();
}
