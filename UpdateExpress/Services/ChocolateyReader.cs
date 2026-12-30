namespace UpdateExpress.Services;

public sealed record ChocolateyScanResult(List<AppUpdate> Updates, string Raw, string Message, bool ScanFailed);

public static class ChocolateyReader
{
    private static readonly TimeSpan ScanTimeout = TimeSpan.FromSeconds(120);

    public static async Task<ChocolateyScanResult> ScanAsync(CancellationToken cancellationToken = default)
    {
        string? command = PackageManagerToolProbe.ResolveCommand("choco");
        if (command is null)
            return new([], "", "Chocolatey is not installed; skipping.", ScanFailed: false);

        try
        {
            var run = await ExternalPackageProcess.RunAsync(
                command,
                new[] { "outdated", "-r" },
                ScanTimeout,
                cancellationToken).ConfigureAwait(false);
            var updates = UpdateCompatibility.KeepApplicableApps(
                ParseOutdated(run.Combined),
                UpdateCompatibility.Current(),
                logRejections: true).Updates;
            bool acceptable = IsAcceptableOutdatedExit(run.ExitCode, updates.Count);
            string message = acceptable
                ? $"Chocolatey found {updates.Count} available updates."
                : $"Chocolatey exited with code {run.ExitCode}; results may be incomplete.";
            return new(updates, run.Combined, message, ScanFailed: !acceptable);
        }
        catch (Exception ex) when (IsBenignProcessFailure(ex))
        {
            return new([], "", ex.Message, ScanFailed: true);
        }
    }

    public static async Task<(int ExitCode, string Output)> UpgradeAsync(
        string packageId,
        CancellationToken cancellationToken)
    {
        ValidatePackageId(packageId);
        string? command = PackageManagerToolProbe.ResolveCommand("choco")
            ?? throw new InvalidOperationException("Chocolatey is not installed.");

        var run = await ExternalPackageProcess.RunAsync(
            command,
            new[] { "upgrade", packageId, "-y", "--no-progress" },
            TimeSpan.FromMinutes(20),
            cancellationToken).ConfigureAwait(false);
        return (run.ExitCode, run.Combined);
    }

    internal static bool IsAcceptableOutdatedExit(int exitCode, int updateCount) =>
        exitCode == 0 || (exitCode == 2 && updateCount > 0);

    internal static List<AppUpdate> ParseOutdated(string output)
    {
        var result = new List<AppUpdate>();
        foreach (var line in output.Replace("\r", "").Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var parts = line.Trim().Split('|');
            if (parts.Length < 3) continue;
            string id = parts[0].Trim();
            string installed = parts[1].Trim();
            string available = parts[2].Trim();
            if (parts.Length >= 4 && parts[3].Trim().Equals("true", StringComparison.OrdinalIgnoreCase))
                continue;
            if (id.Length == 0 || installed.Length == 0 || available.Length == 0) continue;
            if (string.Equals(installed, available, StringComparison.OrdinalIgnoreCase)) continue;
            result.Add(new AppUpdate(id, id, installed, available, source: "", packageManager: ApplicationPackageManagers.Chocolatey));
        }
        return result;
    }

    private static bool IsBenignProcessFailure(Exception ex) =>
        ex is TimeoutException or InvalidOperationException or System.ComponentModel.Win32Exception;

    private static void ValidatePackageId(string packageId)
    {
        if (string.IsNullOrWhiteSpace(packageId))
            throw new ArgumentException("Package id is required.", nameof(packageId));
        if (packageId.IndexOfAny(new[] { '|', ';', '&', ' ', '\t', '\r', '\n' }) >= 0)
            throw new ArgumentException("Invalid Chocolatey package id.", nameof(packageId));
    }
}