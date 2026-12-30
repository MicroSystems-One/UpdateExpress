using System.Diagnostics;
using System.IO;

namespace UpdateExpress.Services;

/// <summary>Detects whether a CLI package manager is installed (skipped quietly when missing).</summary>
internal static class PackageManagerToolProbe
{
    /// <summary>Test override: map tool file name → available. When set, real PATH checks are skipped.</summary>
    internal static IReadOnlyDictionary<string, bool>? AvailabilityOverride { get; set; }

    internal static bool IsChocolateyAvailable() => IsOnPath("choco");
    internal static bool IsScoopAvailable() => IsOnPath("scoop");
    internal static bool IsNpmAvailable() => IsOnPath("npm");
    internal static bool IsWinGetAvailable() => IsOnPath("winget");

    internal static bool IsOnPath(string commandFileName)
    {
        if (AvailabilityOverride is { } map &&
            map.TryGetValue(commandFileName, out bool forced))
            return forced;

        if (OperatingSystem.IsWindows())
        {
            string? path = FindOnPathWindows(commandFileName);
            return !string.IsNullOrWhiteSpace(path);
        }

        return false;
    }

    private static string? FindOnPathWindows(string commandFileName)
    {
        string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        string[] extensions = (Environment.GetEnvironmentVariable("PATHEXT") ?? ".EXE;.CMD;.BAT")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (string dir in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                if (!Directory.Exists(dir)) continue;
                foreach (string ext in extensions)
                {
                    string candidate = Path.Combine(dir, commandFileName + ext);
                    if (File.Exists(candidate)) return candidate;
                }
                string bare = Path.Combine(dir, commandFileName);
                if (File.Exists(bare)) return bare;
            }
            catch
            {
                // PATH entries can be invalid on some machines.
            }
        }
        return null;
    }
}