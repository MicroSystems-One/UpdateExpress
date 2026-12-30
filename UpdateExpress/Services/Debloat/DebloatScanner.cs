using System.Text.Json;
using System.Text.RegularExpressions;
using UpdateExpress.Services.Security;

namespace UpdateExpress.Services.Debloat;

internal static class DebloatScanner
{
    private static readonly Regex SafePackageFullName = new("^[A-Za-z0-9._-]+$", RegexOptions.CultureInvariant | RegexOptions.Compiled);

    internal const string ScanScript =
        "Get-AppxPackage | Select-Object Name, Publisher, PackageFullName, PackageFamilyName, IsFramework, NonRemovable, SignatureKind | ConvertTo-Json -Compress -Depth 3";

    internal static async Task<(IReadOnlyList<DebloatInstalledApp> Apps, string Error)> ScanAsync(CancellationToken cancellationToken)
    {
        var answer = await SecurityPowerShell.RunAsync(SecurityPowerShell.Utf8Output + ScanScript, cancellationToken).ConfigureAwait(false);
        if (!answer.Ran)
            return (Array.Empty<DebloatInstalledApp>(), answer.Error);
        if (string.IsNullOrWhiteSpace(answer.Output))
            return (Array.Empty<DebloatInstalledApp>(), string.IsNullOrWhiteSpace(answer.Error) ? "No Store apps were returned." : answer.Error);
        try
        {
            return (ParsePackages(answer.Output), "");
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return (Array.Empty<DebloatInstalledApp>(), ex.Message);
        }
    }

    internal static IReadOnlyList<DebloatInstalledApp> ParsePackages(string json)
    {
        using var document = JsonDocument.Parse(json);
        var apps = new List<DebloatInstalledApp>();
        if (document.RootElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var element in document.RootElement.EnumerateArray())
                apps.Add(ReadApp(element));
        }
        else if (document.RootElement.ValueKind == JsonValueKind.Object)
        {
            apps.Add(ReadApp(document.RootElement));
        }
        return apps;
    }

    internal static async Task<DebloatRemovalResult> RemoveAsync(DebloatInstalledApp app, CancellationToken cancellationToken)
    {
        if (!DebloatPolicy.IsOffered(app) || !SafePackageFullName.IsMatch(app.PackageFullName))
        {
            return new DebloatRemovalResult
            {
                PackageFullName = app.PackageFullName,
                Name = app.Name,
                Succeeded = false,
                Detail = "Protected package was not removed."
            };
        }

        string script = "Remove-AppxPackage -Package '" + app.PackageFullName + "'";
        var answer = await SecurityPowerShell.RunAsync(SecurityPowerShell.Utf8Output + script, cancellationToken).ConfigureAwait(false);
        bool ok = answer.Ran && answer.ExitCode == 0 && string.IsNullOrWhiteSpace(answer.Error);
        string detail = ok
            ? "Removed."
            : FirstNonEmpty(answer.Error, answer.Output, "Removal did not complete.");
        return new DebloatRemovalResult
        {
            PackageFullName = app.PackageFullName,
            Name = app.Name,
            Succeeded = ok,
            Detail = detail
        };
    }

    private static DebloatInstalledApp ReadApp(JsonElement element)
    {
        return new DebloatInstalledApp
        {
            Name = ReadString(element, "Name"),
            Publisher = ReadString(element, "Publisher"),
            PackageFullName = ReadString(element, "PackageFullName"),
            PackageFamilyName = ReadString(element, "PackageFamilyName"),
            IsFramework = ReadBool(element, "IsFramework"),
            NonRemovable = ReadBool(element, "NonRemovable"),
            SignatureKind = ReadSignature(element)
        };
    }

    private static string ReadString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    private static bool ReadBool(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value)) return false;
        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String => bool.TryParse(value.GetString(), out bool parsed) && parsed,
            JsonValueKind.Number => value.TryGetInt32(out int number) && number != 0,
            _ => false
        };
    }

    private static string ReadSignature(JsonElement element)
    {
        if (!element.TryGetProperty("SignatureKind", out var value)) return "";
        if (value.ValueKind == JsonValueKind.String) return value.GetString() ?? "";
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number))
        {
            return number switch
            {
                0 => "None",
                1 => "Developer",
                2 => "Enterprise",
                3 => "Store",
                4 => "System",
                _ => number.ToString()
            };
        }
        return "";
    }

    private static string FirstNonEmpty(params string[] values)
    {
        foreach (string value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
                return value.Trim();
        }
        return "";
    }
}

internal sealed class DebloatAppxRemover : IDebloatRemover
{
    public Task<DebloatRemovalResult> RemoveAsync(DebloatInstalledApp app, CancellationToken cancellationToken) =>
        DebloatScanner.RemoveAsync(app, cancellationToken);
}
