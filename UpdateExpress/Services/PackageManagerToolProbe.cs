using System.IO;

namespace UpdateExpress.Services;

/// <summary>Detects whether a CLI package manager is installed (skipped quietly when missing).</summary>
internal static class PackageManagerToolProbe
{
    /// <summary>Test override: map tool file name → available. When set, real PATH checks are skipped.</summary>
    internal static IReadOnlyDictionary<string, bool>? AvailabilityOverride { get; set; }

    internal static bool IsChocolateyAvailable() => ResolveCommand("choco") is not null;
    internal static bool IsScoopAvailable() => ResolveCommand("scoop") is not null;
    internal static bool IsNpmAvailable() => ResolveCommand("npm") is not null;

    /// <summary>Full path to the executable shim (npm.cmd, choco.exe, scoop.cmd, …). Not used for WinGet.</summary>
    internal static string? ResolveCommand(string commandBaseName)
    {
        if (AvailabilityOverride is { } map &&
            map.TryGetValue(commandBaseName, out bool forced))
            return forced ? commandBaseName : null;

        if (!OperatingSystem.IsWindows())
            return null;

        return FindWindowsCommand(commandBaseName);
    }

    private static string? FindWindowsCommand(string commandBaseName)
    {
        string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
        string[] pathExt = (Environment.GetEnvironmentVariable("PATHEXT") ?? ".EXE;.CMD;.BAT")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        static IEnumerable<string> suffixesFor(string name, string[] pathExt)
        {
            foreach (string ext in pathExt)
            {
                if (ext.StartsWith('.'))
                    yield return name + ext;
            }
            yield return name + ".CMD";
            yield return name + ".EXE";
            yield return name + ".BAT";
            if (string.Equals(name, "scoop", StringComparison.OrdinalIgnoreCase))
                yield return name + ".PS1";
        }

        foreach (string dir in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                if (!Directory.Exists(dir)) continue;
                foreach (string suffix in suffixesFor(commandBaseName, pathExt).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    string candidate = Path.Combine(dir, suffix);
                    if (File.Exists(candidate))
                        return candidate;
                }
                string bare = Path.Combine(dir, commandBaseName);
                if (File.Exists(bare))
                    return bare;
            }
            catch
            {
                // PATH entries can be invalid on some machines.
            }
        }

        return null;
    }
}