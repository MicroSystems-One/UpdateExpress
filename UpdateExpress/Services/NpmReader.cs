using System.Text.Json;

namespace UpdateExpress.Services;

public sealed record NpmScanResult(List<AppUpdate> Updates, string Raw, string Message, bool ScanFailed);

public static class NpmReader
{
    private static readonly TimeSpan ScanTimeout = TimeSpan.FromSeconds(120);

    public static async Task<NpmScanResult> ScanAsync(CancellationToken cancellationToken = default)
    {
        string? command = PackageManagerToolProbe.ResolveCommand("npm");
        if (command is null)
            return new([], "", "npm is not installed; skipping.", ScanFailed: false);

        try
        {
            var run = await ExternalPackageProcess.RunAsync(
                command,
                new[] { "outdated", "-g", "--json" },
                ScanTimeout,
                cancellationToken).ConfigureAwait(false);
            var updates = UpdateCompatibility.KeepApplicableApps(
                ParseOutdatedJson(run.StandardOutput, run.Combined),
                UpdateCompatibility.Current(),
                logRejections: true).Updates;
            bool acceptable = run.ExitCode is 0 or 1 || updates.Count > 0;
            string message = run.ExitCode is 0 or 1
                ? $"npm found {updates.Count} available global updates."
                : $"npm exited with code {run.ExitCode}; results may be incomplete.";
            return new(updates, run.Combined, message, ScanFailed: !acceptable && updates.Count == 0);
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
        string? command = PackageManagerToolProbe.ResolveCommand("npm")
            ?? throw new InvalidOperationException("npm is not installed.");

        var run = await ExternalPackageProcess.RunAsync(
            command,
            new[] { "update", "-g", packageId },
            TimeSpan.FromMinutes(20),
            cancellationToken).ConfigureAwait(false);
        return (run.ExitCode, run.Combined);
    }

    internal static List<AppUpdate> ParseOutdatedJson(string stdout, string? combinedForFallback = null)
    {
        string json = ExtractJsonObject(string.IsNullOrWhiteSpace(stdout) ? combinedForFallback ?? "" : stdout);
        if (json.Length == 0 && !string.IsNullOrWhiteSpace(combinedForFallback))
            json = ExtractJsonObject(combinedForFallback);

        var result = new List<AppUpdate>();
        if (json.Length == 0) return result;

        try
        {
            using var doc = JsonDocument.Parse(json);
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

    internal static string ExtractJsonObject(string text)
    {
        int start = text.IndexOf('{');
        if (start < 0) return "";
        int depth = 0;
        for (int i = start; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '{') depth++;
            else if (c == '}')
            {
                depth--;
                if (depth == 0)
                    return text[start..(i + 1)];
            }
        }
        return "";
    }

    private static string ReadVersionProperty(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value)) return "";
        return value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
    }

    private static bool IsBenignProcessFailure(Exception ex) =>
        ex is TimeoutException or InvalidOperationException or System.ComponentModel.Win32Exception;

    private static void ValidatePackageId(string packageId)
    {
        if (string.IsNullOrWhiteSpace(packageId))
            throw new ArgumentException("Package id is required.", nameof(packageId));
        if (packageId.IndexOfAny(new[] { ' ', '\t', '\r', '\n', ';', '&' }) >= 0)
            throw new ArgumentException("Invalid npm package id.", nameof(packageId));
    }
}