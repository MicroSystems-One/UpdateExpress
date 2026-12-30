namespace UpdateExpress.Services;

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
    /// <summary>False when WinGet inventory failed and no other source established application inventory.</summary>
    bool ApplicationInventoryEstablished);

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
        bool chocoInventory = SourceInventoryEstablished(choco.Message, choco.ScanFailed);
        Append(choco.Updates, choco.Raw, choco.Message, choco.ScanFailed, "Chocolatey", collected, raws, notes);

        reportCheckpoint?.Invoke(ApplicationScanCheckpoint.Scoop);
        var scoop = await ScoopReader.ScanAsync(cancellationToken).ConfigureAwait(false);
        bool scoopInventory = SourceInventoryEstablished(scoop.Message, scoop.ScanFailed);
        Append(scoop.Updates, scoop.Raw, scoop.Message, scoop.ScanFailed, "Scoop", collected, raws, notes);

        reportCheckpoint?.Invoke(ApplicationScanCheckpoint.Npm);
        var npm = await NpmReader.ScanAsync(cancellationToken).ConfigureAwait(false);
        bool npmInventory = SourceInventoryEstablished(npm.Message, npm.ScanFailed);
        Append(npm.Updates, npm.Raw, npm.Message, npm.ScanFailed, "npm", collected, raws, notes);

        bool extraInventory = chocoInventory || scoopInventory || npmInventory;
        return BuildResult(collected, raws, notes, wingetInventoryEstablished, extraInventory);
    }

    internal static bool EvaluateApplicationInventoryEstablished(
        bool wingetInventoryEstablished,
        bool extraSourceInventoryEstablished,
        int mergedUpdateCount) =>
        wingetInventoryEstablished || extraSourceInventoryEstablished || mergedUpdateCount > 0;

  internal static bool ShouldWriteAvailableCache(ApplicationScanResult scan) =>
        scan.ApplicationInventoryEstablished;

    internal static bool ShouldTreatAsFailedInventory(ApplicationScanResult scan) =>
        !scan.ApplicationInventoryEstablished;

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
        bool extraSourceInventoryEstablished)
    {
        var merged = ApplicationUpdateMerger.MergeWithoutDuplicates(collected);
        bool inventoryEstablished = EvaluateApplicationInventoryEstablished(
            wingetInventoryEstablished,
            extraSourceInventoryEstablished,
            merged.Count);
        string summary = $"Applications: {merged.Count} upgrade(s) after merging WinGet, Chocolatey, Scoop, and npm.";
        return new(merged, string.Join(Environment.NewLine + Environment.NewLine, raws), summary, notes, inventoryEstablished);
    }

    private static bool SourceInventoryEstablished(string message, bool scanFailed) =>
        !message.Contains("not installed", StringComparison.OrdinalIgnoreCase) && !scanFailed;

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
        else if (scanFailed && updates.Count == 0)
            notes.Add(message);
    }

    private static bool WingetScanLooksFailed(string message, int updateCount) =>
        updateCount == 0 && (
            message.Contains("exited with code", StringComparison.OrdinalIgnoreCase)
            || message.Contains("timed out", StringComparison.OrdinalIgnoreCase));
}