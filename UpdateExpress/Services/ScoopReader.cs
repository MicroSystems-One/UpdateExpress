using System.Text.RegularExpressions;

namespace UpdateExpress.Services;

public sealed record ScoopScanResult(List<AppUpdate> Updates, string Raw, string Message);

public static class ScoopReader
{
    private static readonly TimeSpan ScanTimeout = TimeSpan.FromSeconds(90);
    private static readonly Regex StatusLine = new(
        @"'(?<name>[^']+)'\s*\((?<installed>[^)]+?)\s*->\s*(?<available>[^)]+)\)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static async Task<ScoopScanResult> ScanAsync(CancellationToken cancellationToken = default)
    {
        if (!PackageManagerToolProbe.IsScoopAvailable())
            return new([], "", "Scoop is not installed; skipping.");

        try
        {
            var (code, output) = await ExternalPackageProcess.RunAsync(
                "scoop",
                new[] { "status" },
                ScanTimeout,
                cancellationToken).ConfigureAwait(false);
            var updates = UpdateCompatibility.KeepApplicableApps(
                ParseStatus(output),
                UpdateCompatibility.Current(),
                logRejections: true).Updates;
            string message = code == 0
                ? $"Scoop found {updates.Count} available updates."
                : $"Scoop exited with code {code}; results may be incomplete.";
            return new(updates, output, message);
        }
        catch (Exception ex) when (ex is TimeoutException or InvalidOperationException)
        {
            return new([], "", ex.Message);
        }
    }

    public static async Task<(int ExitCode, string Output)> UpgradeAsync(
        string packageId,
        CancellationToken cancellationToken)
    {
        ValidatePackageId(packageId);
        if (!PackageManagerToolProbe.IsScoopAvailable())
            throw new InvalidOperationException("Scoop is not installed.");

        return await ExternalPackageProcess.RunAsync(
            "scoop",
            new[] { "update", packageId },
            TimeSpan.FromMinutes(20),
            cancellationToken).ConfigureAwait(false);
    }

    internal static List<AppUpdate> ParseStatus(string output)
    {
        var result = new List<AppUpdate>();
        foreach (var line in output.Replace("\r", "").Split('\n'))
        {
            var match = StatusLine.Match(line.Trim());
            if (!match.Success) continue;
            string name = match.Groups["name"].Value.Trim();
            string installed = match.Groups["installed"].Value.Trim();
            string available = match.Groups["available"].Value.Trim();
            if (name.Length == 0 || installed.Length == 0 || available.Length == 0) continue;
            if (string.Equals(installed, available, StringComparison.OrdinalIgnoreCase)) continue;
            result.Add(new AppUpdate(name, name, installed, available, source: "", packageManager: ApplicationPackageManagers.Scoop));
        }
        return result;
    }

    private static void ValidatePackageId(string packageId)
    {
        if (string.IsNullOrWhiteSpace(packageId))
            throw new ArgumentException("Package id is required.", nameof(packageId));
        if (packageId.IndexOfAny(new[] { ';', '&', ' ', '\t', '\r', '\n', '/', '\\' }) >= 0)
            throw new ArgumentException("Invalid Scoop package id.", nameof(packageId));
    }
}