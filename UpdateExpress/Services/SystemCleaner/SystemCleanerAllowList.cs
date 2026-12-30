using System.IO;

namespace UpdateExpress.Services.SystemCleaner;

/// <summary>
/// Known junk locations only. Documents, Desktop, Downloads, the user profile as a
/// whole, browser history, passwords, and bookmarks are never allowed.
/// </summary>
internal static class SystemCleanerAllowList
{
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    internal static readonly string[] BrowserCacheFolderNames =
    [
        "Cache",
        "Code Cache",
        "GPUCache",
        "ShaderCache",
        "GrShaderCache",
        "DawnCache",
        "DawnGraphiteCache",
        "DawnWebGPUCache",
        "GraphiteDawnCache",
        "cache2",
        "startupCache",
        "OfflineCache",
        "jumpListCache"
    ];

    internal static readonly string[] DeniedFileNames =
    [
        "History",
        "History-journal",
        "Archived History",
        "Login Data",
        "Login Data-journal",
        "Login Data For Account",
        "Cookies",
        "Cookies-journal",
        "Bookmarks",
        "Bookmarks.bak",
        "Web Data",
        "Web Data-journal",
        "Preferences",
        "Secure Preferences",
        "places.sqlite",
        "places.sqlite-wal",
        "favicons.sqlite",
        "cookies.sqlite",
        "formhistory.sqlite",
        "key4.db",
        "logins.json",
        "cert9.db",
        "cert8.db",
        "key3.db",
        "signons.sqlite"
    ];

    internal static readonly string[] DeniedFolderNames =
    [
        "History",
        "Login Data",
        "Bookmarks",
        "Sessions",
        "Session Storage",
        "Local Storage",
        "IndexedDB",
        "Sync Data"
    ];

    internal static IReadOnlyList<string> RootsFor(SystemCleanerCategory category, SystemCleanerRoots roots) =>
        category switch
        {
            SystemCleanerCategory.System => SystemRoots(roots),
            SystemCleanerCategory.Browsers => BrowserRoots(roots),
            SystemCleanerCategory.Applications => ApplicationRoots(roots),
            SystemCleanerCategory.AiTools => AiRoots(roots),
            SystemCleanerCategory.Gaming => GamingRoots(roots),
            SystemCleanerCategory.RecycleBin => roots.RecycleBins,
            _ => Array.Empty<string>()
        };

    internal static bool IsAllowed(string path, SystemCleanerCategory category, SystemCleanerRoots roots)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        string full;
        try { full = Normalize(path); }
        catch (Exception) { return false; }

        if (IsProtectedUserLocation(full, roots)) return false;
        // Recycled copies already left the live profile. Their original names can include
        // History or Login Data, and those names must still be removable from the bin.
        if (category != SystemCleanerCategory.RecycleBin && HasDeniedName(full)) return false;

        bool underRoot = false;
        foreach (string root in RootsFor(category, roots))
        {
            if (string.IsNullOrWhiteSpace(root)) continue;
            string normalizedRoot;
            try { normalizedRoot = Normalize(root); }
            catch (Exception) { continue; }
            if (IsUnder(full, normalizedRoot))
            {
                underRoot = true;
                break;
            }
        }
        if (!underRoot) return false;

        if (category == SystemCleanerCategory.Browsers)
            return IsBrowserCacheLocation(full, roots);
        return true;
    }

    internal static bool IsProtectedUserLocation(string path, SystemCleanerRoots roots)
    {
        string full;
        try { full = Normalize(path); }
        catch (Exception) { return true; }

        if (!string.IsNullOrWhiteSpace(roots.UserProfile)
            && PathsEqual(full, Normalize(roots.UserProfile)))
            return true;

        foreach (string folder in new[] { roots.Documents, roots.Desktop, roots.Downloads })
        {
            if (string.IsNullOrWhiteSpace(folder)) continue;
            try
            {
                if (IsUnder(full, Normalize(folder)))
                    return true;
            }
            catch (Exception)
            {
                return true;
            }
        }
        return false;
    }

    internal static bool HasDeniedName(string path)
    {
        foreach (string part in Split(path))
        {
            foreach (string denied in DeniedFileNames)
            {
                if (string.Equals(part, denied, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            foreach (string denied in DeniedFolderNames)
            {
                if (string.Equals(part, denied, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        return false;
    }

    internal static bool IsBrowserCacheLocation(string path, SystemCleanerRoots roots)
    {
        string full;
        try { full = Normalize(path); }
        catch (Exception) { return false; }
        if (HasDeniedName(full)) return false;

        bool underBrowser = false;
        foreach (string root in BrowserRoots(roots))
        {
            if (string.IsNullOrWhiteSpace(root)) continue;
            try
            {
                if (IsUnder(full, Normalize(root)))
                {
                    underBrowser = true;
                    break;
                }
            }
            catch (Exception)
            {
                // Ignore a root that cannot be normalized.
            }
        }
        if (!underBrowser) return false;

        foreach (string part in Split(full))
        {
            foreach (string cache in BrowserCacheFolderNames)
            {
                if (string.Equals(part, cache, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        return false;
    }

    internal static bool IsUnder(string path, string root)
    {
        if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(root))
            return false;
        string full = Normalize(path);
        string normalizedRoot = Normalize(root);
        if (PathsEqual(full, normalizedRoot)) return true;
        string prefix = normalizedRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        return full.StartsWith(prefix, PathComparison);
    }

    internal static string Normalize(string path) =>
        Path.GetFullPath(path.Trim());

    private static bool PathsEqual(string left, string right) =>
        string.Equals(
            left.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            right.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            PathComparison);

    private static IEnumerable<string> Split(string path) =>
        path.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);

    private static IReadOnlyList<string> SystemRoots(SystemCleanerRoots roots)
    {
        var list = new List<string>();
        Add(list, roots.Temp);
        Add(list, Combine(roots.LocalAppData, "Temp"));
        Add(list, Combine(roots.Windows, "Temp"));
        Add(list, Combine(roots.Windows, "Logs"));
        Add(list, Combine(roots.LocalAppData, "CrashDumps"));
        Add(list, Combine(roots.Windows, "Minidump"));
        Add(list, Combine(roots.Windows, "LiveKernelReports"));
        Add(list, Combine(roots.Windows, "SoftwareDistribution", "Download"));
        Add(list, Combine(roots.LocalAppData, "Microsoft", "Windows", "INetCache"));
        Add(list, Combine(roots.LocalAppData, "Microsoft", "Windows", "WER", "ReportArchive"));
        Add(list, Combine(roots.LocalAppData, "Microsoft", "Windows", "WER", "ReportQueue"));
        Add(list, Combine(roots.LocalAppData, "Microsoft", "Windows", "Explorer"));
        foreach (string extra in roots.ExtraSystemRoots)
            Add(list, extra);
        return list;
    }

    private static IReadOnlyList<string> BrowserRoots(SystemCleanerRoots roots)
    {
        var list = new List<string>();
        Add(list, Combine(roots.LocalAppData, "Google", "Chrome", "User Data"));
        Add(list, Combine(roots.LocalAppData, "Microsoft", "Edge", "User Data"));
        Add(list, Combine(roots.LocalAppData, "BraveSoftware", "Brave-Browser", "User Data"));
        Add(list, Combine(roots.LocalAppData, "Vivaldi", "User Data"));
        Add(list, Combine(roots.LocalAppData, "Chromium", "User Data"));
        Add(list, Combine(roots.RoamingAppData, "Opera Software", "Opera Stable"));
        Add(list, Combine(roots.LocalAppData, "Mozilla", "Firefox", "Profiles"));
        foreach (string extra in roots.ExtraBrowserUserData)
            Add(list, extra);
        foreach (string extra in roots.ExtraFirefoxProfiles)
            Add(list, extra);
        return list;
    }

    private static IReadOnlyList<string> ApplicationRoots(SystemCleanerRoots roots)
    {
        var list = new List<string>();
        Add(list, Combine(roots.LocalAppData, "npm-cache"));
        Add(list, Combine(roots.LocalAppData, "pip", "cache"));
        Add(list, Combine(roots.LocalAppData, "NuGet", "v3-cache"));
        Add(list, Combine(roots.LocalAppData, "Yarn", "Cache"));
        Add(list, Combine(roots.LocalAppData, "pnpm-cache"));
        Add(list, Combine(roots.RoamingAppData, "Code", "Cache"));
        Add(list, Combine(roots.RoamingAppData, "Code", "CachedData"));
        Add(list, Combine(roots.RoamingAppData, "Code", "Code Cache"));
        Add(list, Combine(roots.RoamingAppData, "Code", "GPUCache"));
        Add(list, Combine(roots.RoamingAppData, "Code", "CachedExtensionVSIXs"));
        Add(list, Combine(roots.LocalAppData, "JetBrains"));
        Add(list, Combine(roots.UserProfile, ".cache"));
        foreach (string extra in roots.ExtraApplicationCaches)
            Add(list, extra);
        return list;
    }

    private static IReadOnlyList<string> AiRoots(SystemCleanerRoots roots)
    {
        var list = new List<string>();
        Add(list, Combine(roots.RoamingAppData, "Cursor", "Cache"));
        Add(list, Combine(roots.RoamingAppData, "Cursor", "CachedData"));
        Add(list, Combine(roots.RoamingAppData, "Cursor", "Code Cache"));
        Add(list, Combine(roots.RoamingAppData, "Cursor", "GPUCache"));
        Add(list, Combine(roots.RoamingAppData, "Cursor", "logs"));
        Add(list, Combine(roots.RoamingAppData, "Claude", "Cache"));
        Add(list, Combine(roots.RoamingAppData, "Claude", "Code Cache"));
        Add(list, Combine(roots.RoamingAppData, "Claude", "GPUCache"));
        Add(list, Combine(roots.RoamingAppData, "Claude", "logs"));
        Add(list, Combine(roots.LocalAppData, "Claude", "Cache"));
        Add(list, Combine(roots.RoamingAppData, "ChatGPT", "Cache"));
        Add(list, Combine(roots.LocalAppData, "ChatGPT", "Cache"));
        Add(list, Combine(roots.UserProfile, ".ollama", "logs"));
        Add(list, Combine(roots.LocalAppData, "LM Studio", "Cache"));
        foreach (string extra in roots.ExtraAiCaches)
            Add(list, extra);
        return list;
    }

    private static IReadOnlyList<string> GamingRoots(SystemCleanerRoots roots)
    {
        var list = new List<string>();
        Add(list, Combine(roots.LocalAppData, "D3DSCache"));
        Add(list, Combine(roots.LocalAppData, "NVIDIA", "DXCache"));
        Add(list, Combine(roots.LocalAppData, "NVIDIA", "GLCache"));
        Add(list, Combine(roots.LocalAppData, "AMD", "DxCache"));
        Add(list, Combine(roots.LocalAppData, "AMD", "GLCache"));
        Add(list, Combine(roots.LocalAppData, "Steam", "htmlcache"));
        Add(list, Combine(roots.LocalAppData, "EpicGamesLauncher", "Saved", "webcache"));
        foreach (string extra in roots.ExtraGamingCaches)
            Add(list, extra);
        return list;
    }

    private static string Combine(string root, params string[] parts)
    {
        if (string.IsNullOrWhiteSpace(root)) return "";
        return Path.Combine(new[] { root }.Concat(parts).ToArray());
    }

    private static void Add(List<string> list, string path)
    {
        if (!string.IsNullOrWhiteSpace(path))
            list.Add(path);
    }
}
