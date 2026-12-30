using System.Text.RegularExpressions;

namespace UpdateExpress.Services;

public sealed record ScoopScanResult(List<AppUpdate> Updates, string Raw, string Message, bool ScanFailed);

public static class ScoopReader
{
    private static readonly TimeSpan ScanTimeout = TimeSpan.FromSeconds(90);
    private static readonly Regex LegacyStatusLine = new(
        @"'(?<name>[^']+)'\s*\((?<installed>[^)]+?)\s*->\s*(?<available>[^)]+)\)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static async Task<ScoopScanResult> ScanAsync(CancellationToken cancellationToken = default)
    {
        string? command = PackageManagerToolProbe.ResolveCommand("scoop");
        if (command is null)
            return new([], "", "Scoop is not installed; skipping.", ScanFailed: false);

        try
        {
            var run = await ExternalPackageProcess.RunAsync(
                command,
                new[] { "status" },
                ScanTimeout,
                cancellationToken).ConfigureAwait(false);
            var updates = UpdateCompatibility.KeepApplicableApps(
                ParseStatus(run.Combined),
                UpdateCompatibility.Current(),
                logRejections: true).Updates;
            bool acceptable = run.ExitCode == 0 || updates.Count > 0;
            string message = acceptable
                ? $"Scoop found {updates.Count} available updates."
                : $"Scoop exited with code {run.ExitCode}; results may be incomplete.";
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
        string? command = PackageManagerToolProbe.ResolveCommand("scoop")
            ?? throw new InvalidOperationException("Scoop is not installed.");

        var run = await ExternalPackageProcess.RunAsync(
            command,
            new[] { "update", packageId },
            TimeSpan.FromMinutes(20),
            cancellationToken).ConfigureAwait(false);
        return (run.ExitCode, run.Combined);
    }

    internal static List<AppUpdate> ParseStatus(string output)
    {
        var table = ParseStatusTable(output);
        if (table.Count > 0)
            return table;

        var legacy = new List<AppUpdate>();
        foreach (var line in output.Replace("\r", "").Split('\n'))
        {
            var match = LegacyStatusLine.Match(line.Trim());
            if (!match.Success) continue;
            string name = match.Groups["name"].Value.Trim();
            string installed = match.Groups["installed"].Value.Trim();
            string available = match.Groups["available"].Value.Trim();
            if (!TryAddUpdate(legacy, name, installed, available)) continue;
        }
        return legacy;
    }

    internal static List<AppUpdate> ParseStatusTable(string output)
    {
        var result = new List<AppUpdate>();
        foreach (var line in output.Replace("\r", "").Split('\n'))
        {
            string trimmed = line.Trim();
            if (trimmed.Length == 0) continue;
            if (trimmed.StartsWith("--", StringComparison.Ordinal) ||
                trimmed.All(c => c == '-' || c == '─' || c == ' '))
                continue;
            if (IsTableHeaderLine(trimmed)) continue;
            if (trimmed.StartsWith("WARN", StringComparison.OrdinalIgnoreCase)) continue;

            string[] parts = trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3) continue;
            string name = parts[0];
            string installed = parts[1];
            string latest = parts[2];
            if (!TryAddUpdate(result, name, installed, latest)) continue;
        }
        return result;
    }

    private static bool IsTableHeaderLine(string line) =>
        line.Contains("Installed", StringComparison.OrdinalIgnoreCase) &&
        line.Contains("Latest", StringComparison.OrdinalIgnoreCase);

    private static bool TryAddUpdate(List<AppUpdate> result, string name, string installed, string available)
    {
        if (name.Length == 0 || installed.Length == 0) return false;
        if (IsMissingVersion(available)) return false;
        if (string.Equals(installed, available, StringComparison.OrdinalIgnoreCase)) return false;
        result.Add(new AppUpdate(name, name, installed, available, source: "", packageManager: ApplicationPackageManagers.Scoop));
        return true;
    }

    private static bool IsMissingVersion(string version)
    {
        if (string.IsNullOrWhiteSpace(version)) return true;
        string v = version.Trim();
        return v is "-" or "—" ||
               v.Equals("n/a", StringComparison.OrdinalIgnoreCase) ||
               v.Equals("NA", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsBenignProcessFailure(Exception ex) =>
        ex is TimeoutException or InvalidOperationException or System.ComponentModel.Win32Exception;

    private static void ValidatePackageId(string packageId)
    {
        if (string.IsNullOrWhiteSpace(packageId))
            throw new ArgumentException("Package id is required.", nameof(packageId));
        if (packageId.IndexOfAny(new[] { ';', '&', ' ', '\t', '\r', '\n', '/', '\\' }) >= 0)
            throw new ArgumentException("Invalid Scoop package id.", nameof(packageId));
    }
}