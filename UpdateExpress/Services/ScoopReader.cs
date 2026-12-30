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
            var powerShell = await TryScanViaPowerShellAsync(command, cancellationToken).ConfigureAwait(false);
            string rawLog = powerShell.Combined;
            List<AppUpdate> updates = ParseTabSeparated(powerShell.StandardOutput);
            bool inventoryEstablished = powerShell.ExitCode == 0;

            if (!inventoryEstablished || (updates.Count == 0 && string.IsNullOrWhiteSpace(powerShell.StandardOutput)))
            {
                var fallback = await ExternalPackageProcess.RunAsync(
                    command,
                    new[] { "status" },
                    ScanTimeout,
                    cancellationToken).ConfigureAwait(false);
                rawLog += Environment.NewLine + fallback.Combined;
                if (fallback.ExitCode == 0)
                    inventoryEstablished = true;
                if (updates.Count == 0)
                    updates = ParseStatus(fallback.Combined);
            }

            updates = UpdateCompatibility.KeepApplicableApps(
                updates,
                UpdateCompatibility.Current(),
                logRejections: true).Updates;

            string message = inventoryEstablished
                ? $"Scoop found {updates.Count} available updates."
                : "Scoop status did not return parseable inventory.";
            return new(updates, rawLog, message, ScanFailed: !inventoryEstablished);
        }
        catch (Exception ex) when (IsBenignProcessFailure(ex))
        {
            return new([], "", ex.Message, ScanFailed: true);
        }
    }

    internal static async Task<ExternalProcessResult> TryScanViaPowerShellAsync(
        string scoopExecutable,
        CancellationToken cancellationToken)
    {
        string script = BuildScoopStatusPowerShellScript(scoopExecutable);
        return await ExternalPackageProcess.RunAsync(
            "powershell.exe",
            new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", script },
            ScanTimeout,
            cancellationToken).ConfigureAwait(false);
    }

    internal static string BuildScoopStatusPowerShellScript(string scoopExecutable)
    {
        string quoted = scoopExecutable.Replace("'", "''");
        return
            "$ErrorActionPreference = 'SilentlyContinue'; " +
            "$rows = & '" + quoted + "' status; " +
            "if ($null -eq $rows) { exit 0 }; " +
            "foreach ($r in @($rows)) { " +
            "if ($null -eq $r) { continue }; " +
            "$latest = $r.'Latest Version'; " +
            "if ([string]::IsNullOrWhiteSpace($latest)) { continue }; " +
            "$name = [string]$r.Name; " +
            "$installed = [string]$r.'Installed Version'; " +
            "if ($name) { Write-Output (\"$name`t$installed`t$latest\") } }";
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
        var tab = ParseTabSeparated(output);
        if (tab.Count > 0) return tab;
        var table = ParseStatusTable(output);
        if (table.Count > 0) return table;
        return ParseLegacyStatus(output);
    }

    internal static List<AppUpdate> ParseTabSeparated(string output)
    {
        var result = new List<AppUpdate>();
        foreach (var line in output.Replace("\r", "").Split('\n'))
        {
            string trimmed = line.Trim();
            if (trimmed.Length == 0) continue;
            string[] parts = trimmed.Split('\t');
            if (parts.Length < 3)
                parts = trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3) continue;
            TryAddUpdate(result, parts[0], parts[1], parts[2]);
        }
        return result;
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
            TryAddUpdate(result, parts[0], parts[1], parts[2]);
        }
        return result;
    }

    internal static List<AppUpdate> ParseLegacyStatus(string output)
    {
        var legacy = new List<AppUpdate>();
        foreach (var line in output.Replace("\r", "").Split('\n'))
        {
            var match = LegacyStatusLine.Match(line.Trim());
            if (!match.Success) continue;
            TryAddUpdate(
                legacy,
                match.Groups["name"].Value.Trim(),
                match.Groups["installed"].Value.Trim(),
                match.Groups["available"].Value.Trim());
        }
        return legacy;
    }

    internal static bool LooksLikeVersion(string token)
    {
        if (string.IsNullOrWhiteSpace(token)) return false;
        string v = token.Trim();
        if (!v.Any(char.IsDigit)) return false;
        foreach (char c in v)
        {
            if (char.IsDigit(c) || c is '.' or '-' or '_' or '+')
                continue;
            if (char.IsLetter(c))
                continue;
            return false;
        }
        return true;
    }

    private static bool IsTableHeaderLine(string line) =>
        line.Contains("Installed", StringComparison.OrdinalIgnoreCase) &&
        line.Contains("Latest", StringComparison.OrdinalIgnoreCase);

    private static bool TryAddUpdate(List<AppUpdate> result, string name, string installed, string available)
    {
        if (name.Length == 0 || installed.Length == 0) return false;
        if (!LooksLikeVersion(installed) || !LooksLikeVersion(available)) return false;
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