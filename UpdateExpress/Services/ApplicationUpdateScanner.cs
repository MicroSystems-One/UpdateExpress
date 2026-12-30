using System.Text;

namespace UpdateExpress.Services;

internal sealed record ApplicationScanVisibleNotice(string TitleEnglish, string? DetailEnglish);

public enum ApplicationScanCheckpoint
{
    WinGet,
    Chocolatey,
    Scoop,
    Npm
}

public sealed record ApplicationScanResult(
    List<AppUpdate> Updates,
    string CombinedRaw,
    string SummaryMessage,
    IReadOnlyList<string> SkippedOrFailed,
    /// <summary>True when WinGet inventory succeeded or at least one application update was found.</summary>
    bool ApplicationInventoryEstablished,
    /// <summary>False when WinGet timed out, threw, or exited with a failure while reporting no upgrades.</summary>
    bool WingetInventoryEstablished,
    /// <summary>False when an installed Chocolatey, Scoop, or npm scan failed.</summary>
    bool ExtraSourcesEstablished = true);

/// <summary>Runs WinGet, Chocolatey, Scoop, and npm upgrade scans; missing tools are skipped.</summary>
public static class ApplicationUpdateScanner
{
    public static async Task<ApplicationScanResult> ScanAllAsync(
        Action<ApplicationScanCheckpoint>? reportCheckpoint = null,
        CancellationToken cancellationToken = default)
    {
        var collected = new List<AppUpdate>();
        var raws = new List<string>();
        var notes = new List<string>();
        bool wingetInventoryEstablished = false;

        reportCheckpoint?.Invoke(ApplicationScanCheckpoint.WinGet);
        try
        {
            var winget = await WingetReader.ScanAsync().ConfigureAwait(false);
            collected.AddRange(winget.Updates);
            if (!string.IsNullOrWhiteSpace(winget.Raw))
                raws.Add("=== WinGet ===" + Environment.NewLine + winget.Raw);
            wingetInventoryEstablished = !WingetScanLooksFailed(winget.Message, winget.Updates.Count);
            if (!wingetInventoryEstablished)
                notes.Add(winget.Message);
        }
        catch (Exception ex)
        {
            wingetInventoryEstablished = false;
            notes.Add("WinGet: " + ex.Message);
        }

        reportCheckpoint?.Invoke(ApplicationScanCheckpoint.Chocolatey);
        var choco = await ChocolateyReader.ScanAsync(cancellationToken).ConfigureAwait(false);
        Append(choco.Updates, choco.Raw, choco.Message, choco.ScanFailed, "Chocolatey", collected, raws, notes);

        reportCheckpoint?.Invoke(ApplicationScanCheckpoint.Scoop);
        var scoop = await ScoopReader.ScanAsync(cancellationToken).ConfigureAwait(false);
        Append(scoop.Updates, scoop.Raw, scoop.Message, scoop.ScanFailed, "Scoop", collected, raws, notes);

        reportCheckpoint?.Invoke(ApplicationScanCheckpoint.Npm);
        var npm = await NpmReader.ScanAsync(cancellationToken).ConfigureAwait(false);
        Append(npm.Updates, npm.Raw, npm.Message, npm.ScanFailed, "npm", collected, raws, notes);

        bool extraSourcesEstablished = !choco.ScanFailed && !scoop.ScanFailed && !npm.ScanFailed;
        return BuildResult(collected, raws, notes, wingetInventoryEstablished, extraSourcesEstablished);
    }

    /// <summary>WinGet must succeed, or at least one merged update must exist (extra sources).</summary>
    internal static bool EvaluateApplicationInventoryEstablished(
        bool wingetInventoryEstablished,
        int mergedUpdateCount) =>
        wingetInventoryEstablished || mergedUpdateCount > 0;

    internal static bool ShouldPersistApplicationScan(ApplicationScanResult scan) =>
        scan.ApplicationInventoryEstablished &&
        (scan.ExtraSourcesEstablished || scan.Updates.Count > 0);

    internal static bool ShouldTreatAsFailedInventory(ApplicationScanResult scan) =>
        !scan.ApplicationInventoryEstablished;

    internal static bool ShouldWriteAvailableCache(ApplicationScanResult scan) =>
        ShouldPersistApplicationScan(scan);

    /// <summary>
    /// When WinGet inventory failed, do not clear prompts or finish unattended clearing
    /// with “no updates” unless at least one actionable application update exists.
    /// </summary>
    internal static bool ShouldDeferAutomationEmptyOutcome(ApplicationScanResult scan, int actionableUpdateCount) =>
        actionableUpdateCount == 0 &&
        (!scan.WingetInventoryEstablished || !scan.ExtraSourcesEstablished);

    internal static bool CanReportNoApplicationUpgradesPending(ApplicationScanResult scan, int actionableMatchCount) =>
        scan.WingetInventoryEstablished &&
        scan.ExtraSourcesEstablished &&
        scan.ApplicationInventoryEstablished &&
        actionableMatchCount == 0;

    /// <summary>Partial scans after a source failure must not shrink or clear the applications prompt.</summary>
    internal static bool ShouldReconcileApplicationsPrompt(ApplicationScanResult scan) =>
        scan.WingetInventoryEstablished && scan.ExtraSourcesEstablished;

    internal static bool RequiresVisibleApplicationScanCaveat(ApplicationScanResult scan, bool resultsPersisted) =>
        !scan.WingetInventoryEstablished || !scan.ExtraSourcesEstablished || !resultsPersisted;

    internal static ApplicationScanVisibleNotice? ResolveVisibleApplicationScanNotice(
        ApplicationScanResult scan,
        bool resultsPersisted)
    {
        if (!RequiresVisibleApplicationScanCaveat(scan, resultsPersisted))
            return null;

        if (!resultsPersisted)
        {
            return new ApplicationScanVisibleNotice(
                "Application scan incomplete — previous application results kept.",
                PrimaryWingetFailureNote(scan) ?? PrimaryExtraSourceFailureNote(scan));
        }

        if (!scan.WingetInventoryEstablished)
        {
            string? detail = scan.Updates.Count > 0
                ? "WinGet scan failed; other sources may still list updates."
                : PrimaryWingetFailureNote(scan);
            return new ApplicationScanVisibleNotice("WinGet scan failed.", detail);
        }

        return new ApplicationScanVisibleNotice(
            "Application scan incomplete.",
            PrimaryExtraSourceFailureNote(scan));
    }

    internal static string FormatVisibleApplicationScanNoticeEnglish(ApplicationScanVisibleNotice notice)
    {
        var text = new StringBuilder(notice.TitleEnglish);
        if (!string.IsNullOrWhiteSpace(notice.DetailEnglish))
        {
            text.Append(' ');
            text.Append(notice.DetailEnglish);
        }
        return text.ToString();
    }

    /// <summary>
    /// After install verification: never mark completed when WinGet inventory was incomplete,
    /// even if the app is absent from a partial Chocolatey/Scoop/npm upgrade list.
    /// </summary>
    internal static string ResolveInstallVerificationState(
        bool wingetInventoryEstablished,
        bool remainsInUpgradeList,
        bool isVerifyingState,
        string completedLabel,
        string notVerifiedLabel,
        bool extraSourcesEstablished = true)
    {
        if (!wingetInventoryEstablished || !extraSourcesEstablished)
            return notVerifiedLabel;
        if (remainsInUpgradeList)
            return notVerifiedLabel;
        return isVerifyingState ? completedLabel : notVerifiedLabel;
    }

    internal static string? PrimaryWingetFailureNote(ApplicationScanResult scan)
    {
        if (scan.WingetInventoryEstablished) return null;
        foreach (string note in scan.SkippedOrFailed)
        {
            if (note.Contains("WinGet", StringComparison.OrdinalIgnoreCase) ||
                note.Contains("winget", StringComparison.OrdinalIgnoreCase))
                return note;
        }
        return scan.SkippedOrFailed.FirstOrDefault();
    }

    internal static string? PrimaryExtraSourceFailureNote(ApplicationScanResult scan)
    {
        foreach (string note in scan.SkippedOrFailed)
        {
            if (note.Contains("not installed", StringComparison.OrdinalIgnoreCase))
                continue;
            if (note.Contains("WinGet", StringComparison.OrdinalIgnoreCase) ||
                note.Contains("winget", StringComparison.OrdinalIgnoreCase))
                continue;
            return note;
        }
        return scan.SkippedOrFailed.FirstOrDefault(note =>
            !note.Contains("not installed", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Final merge after WinGet succeeded and an extra source added no rows.</summary>
    internal static List<AppUpdate> MergeCollected(
        IEnumerable<AppUpdate> wingetRows,
        IEnumerable<AppUpdate> extraRows) =>
        ApplicationUpdateMerger.MergeWithoutDuplicates(wingetRows.Concat(extraRows));

    private static ApplicationScanResult BuildResult(
        List<AppUpdate> collected,
        List<string> raws,
        List<string> notes,
        bool wingetInventoryEstablished,
        bool extraSourcesEstablished)
    {
        var merged = ApplicationUpdateMerger.MergeWithoutDuplicates(collected);
        bool inventoryEstablished = EvaluateApplicationInventoryEstablished(
            wingetInventoryEstablished,
            merged.Count);
        string summary = $"Applications: {merged.Count} upgrade(s) after merging WinGet, Chocolatey, Scoop, and npm.";
        return new(
            merged,
            string.Join(Environment.NewLine + Environment.NewLine, raws),
            summary,
            notes,
            inventoryEstablished,
            wingetInventoryEstablished,
            extraSourcesEstablished);
    }

    private static void Append(
        List<AppUpdate> updates,
        string raw,
        string message,
        bool scanFailed,
        string label,
        List<AppUpdate> collected,
        List<string> raws,
        List<string> notes)
    {
        collected.AddRange(updates);
        if (!string.IsNullOrWhiteSpace(raw))
            raws.Add("=== " + label + " ===" + Environment.NewLine + raw);
        if (message.Contains("not installed", StringComparison.OrdinalIgnoreCase))
            notes.Add(message);
        else if (scanFailed)
            notes.Add(message);
    }

    private static bool WingetScanLooksFailed(string message, int updateCount) =>
        updateCount == 0 && (
            message.Contains("exited with code", StringComparison.OrdinalIgnoreCase)
            || message.Contains("timed out", StringComparison.OrdinalIgnoreCase));
}