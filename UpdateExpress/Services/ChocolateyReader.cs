namespace UpdateExpress.Services;

public sealed record ChocolateyScanResult(List<AppUpdate> Updates, string Raw, string Message);

public static class ChocolateyReader
{
    private static readonly TimeSpan ScanTimeout = TimeSpan.FromSeconds(120);

    public static async Task<ChocolateyScanResult> ScanAsync(CancellationToken cancellationToken = default)
    {
        if (!PackageManagerToolProbe.IsChocolateyAvailable())
            return new([], "", "Chocolatey is not installed; skipping.");

        try
        {
            var (code, output) = await ExternalPackageProcess.RunAsync(
                "choco",
                new[] { "outdated", "-r" },
                ScanTimeout,
                cancellationToken).ConfigureAwait(false);
            var updates = UpdateCompatibility.KeepApplicableApps(
                ParseOutdated(output),
                UpdateCompatibility.Current(),
                logRejections: true).Updates;
            string message = code == 0
                ? $"Chocolatey found {updates.Count} available updates."
                : $"Chocolatey exited with code {code}; results may be incomplete.";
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
        if (!PackageManagerToolProbe.IsChocolateyAvailable())
            throw new InvalidOperationException("Chocolatey is not installed.");

        return await ExternalPackageProcess.RunAsync(
            "choco",
            new[] { "upgrade", packageId, "-y", "--no-progress" },
            TimeSpan.FromMinutes(20),
            cancellationToken).ConfigureAwait(false);
    }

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

    private static void ValidatePackageId(string packageId)
    {
        if (string.IsNullOrWhiteSpace(packageId))
            throw new ArgumentException("Package id is required.", nameof(packageId));
        if (packageId.IndexOfAny(new[] { '|', ';', '&', ' ', '\t', '\r', '\n' }) >= 0)
            throw new ArgumentException("Invalid Chocolatey package id.", nameof(packageId));
    }
}