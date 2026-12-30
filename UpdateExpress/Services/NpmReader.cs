using System.Text.Json;

namespace UpdateExpress.Services;

public sealed record NpmScanResult(List<AppUpdate> Updates, string Raw, string Message);

public static class NpmReader
{
    private static readonly TimeSpan ScanTimeout = TimeSpan.FromSeconds(120);

    public static async Task<NpmScanResult> ScanAsync(CancellationToken cancellationToken = default)
    {
        if (!PackageManagerToolProbe.IsNpmAvailable())
            return new([], "", "npm is not installed; skipping.");

        try
        {
            var (code, output) = await ExternalPackageProcess.RunAsync(
                "npm",
                new[] { "outdated", "-g", "--json" },
                ScanTimeout,
                cancellationToken).ConfigureAwait(false);
            var updates = UpdateCompatibility.KeepApplicableApps(
                ParseOutdatedJson(output),
                UpdateCompatibility.Current(),
                logRejections: true).Updates;
            string message = code is 0 or 1
                ? $"npm found {updates.Count} available global updates."
                : $"npm exited with code {code}; results may be incomplete.";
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
        if (!PackageManagerToolProbe.IsNpmAvailable())
            throw new InvalidOperationException("npm is not installed.");

        return await ExternalPackageProcess.RunAsync(
            "npm",
            new[] { "update", "-g", packageId },
            TimeSpan.FromMinutes(20),
            cancellationToken).ConfigureAwait(false);
    }

    internal static List<AppUpdate> ParseOutdatedJson(string output)
    {
        var result = new List<AppUpdate>();
        string trimmed = output.Trim();
        if (trimmed.Length == 0) return result;

        try
        {
            using var doc = JsonDocument.Parse(trimmed);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return result;
            foreach (var property in doc.RootElement.EnumerateObject())
            {
                string id = property.Name;
                if (property.Value.ValueKind != JsonValueKind.Object) continue;
                string installed = ReadVersionProperty(property.Value, "current");
                string available = ReadVersionProperty(property.Value, "latest");
                if (string.IsNullOrWhiteSpace(available))
                    available = ReadVersionProperty(property.Value, "wanted");
                if (id.Length == 0 || installed.Length == 0 || available.Length == 0) continue;
                if (string.Equals(installed, available, StringComparison.OrdinalIgnoreCase)) continue;
                result.Add(new AppUpdate(id, id, installed, available, source: "", packageManager: ApplicationPackageManagers.Npm));
            }
        }
        catch (JsonException)
        {
            return result;
        }

        return result;
    }

    private static string ReadVersionProperty(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value)) return "";
        return value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
    }

    private static void ValidatePackageId(string packageId)
    {
        if (string.IsNullOrWhiteSpace(packageId))
            throw new ArgumentException("Package id is required.", nameof(packageId));
        if (packageId.IndexOfAny(new[] { ' ', '\t', '\r', '\n', ';', '&' }) >= 0)
            throw new ArgumentException("Invalid npm package id.", nameof(packageId));
    }
}