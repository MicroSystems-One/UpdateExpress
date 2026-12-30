using System.IO;

namespace UpdateExpress.Services.SystemCleaner;

/// <summary>Read-only scan of allow-listed junk locations. Scanning never deletes files.</summary>
internal static class SystemCleanerScanner
{
    internal static SystemCleanerScanResult Scan(SystemCleanerRoots roots, CancellationToken cancellationToken = default)
    {
        var files = new List<SystemCleanerFile>();
        var seen = new HashSet<string>(
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        int skipped = 0;

        foreach (SystemCleanerCategory category in Enum.GetValues<SystemCleanerCategory>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (category == SystemCleanerCategory.Browsers)
            {
                skipped += ScanBrowsers(roots, files, seen, cancellationToken);
                continue;
            }

            foreach (string root in SystemCleanerAllowList.RootsFor(category, roots))
            {
                if (category == SystemCleanerCategory.Applications
                    && string.Equals(Path.GetFileName(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)),
                        "JetBrains", StringComparison.OrdinalIgnoreCase))
                {
                    skipped += ScanJetBrainsCaches(root, roots, files, seen, cancellationToken);
                    continue;
                }
                skipped += ScanRoot(
                    root,
                    category,
                    roots,
                    files,
                    seen,
                    cancellationToken,
                    skipDeniedNames: category != SystemCleanerCategory.RecycleBin);
            }
        }

        return new SystemCleanerScanResult
        {
            Files = files,
            Categories = TotalsFrom(files),
            SkippedInaccessible = skipped,
            Completed = true
        };
    }

    internal static IReadOnlyList<SystemCleanerCategoryTotal> TotalsFrom(IEnumerable<SystemCleanerFile> files)
    {
        var totals = new Dictionary<SystemCleanerCategory, (int Count, long Size)>();
        foreach (SystemCleanerCategory category in Enum.GetValues<SystemCleanerCategory>())
            totals[category] = (0, 0);

        foreach (var file in files)
        {
            var current = totals[file.Category];
            totals[file.Category] = (current.Count + 1, current.Size + file.Size);
        }

        return Enum.GetValues<SystemCleanerCategory>()
            .Select(category => new SystemCleanerCategoryTotal
            {
                Category = category,
                FileCount = totals[category].Count,
                SizeBytes = totals[category].Size
            })
            .ToList();
    }

    private static int ScanBrowsers(
        SystemCleanerRoots roots,
        List<SystemCleanerFile> files,
        HashSet<string> seen,
        CancellationToken cancellationToken)
    {
        int skipped = 0;
        foreach (string root in SystemCleanerAllowList.RootsFor(SystemCleanerCategory.Browsers, roots))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Directory.Exists(root)) continue;
            if (IsReparsePoint(root)) continue;

            string folderName = Path.GetFileName(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.Equals(folderName, "Profiles", StringComparison.OrdinalIgnoreCase)
                || roots.ExtraFirefoxProfiles.Any(extra => SamePath(extra, root)))
            {
                skipped += ScanFirefoxProfiles(root, roots, files, seen, cancellationToken);
                continue;
            }

            skipped += ScanChromiumUserData(root, roots, files, seen, cancellationToken);
        }
        return skipped;
    }

    private static int ScanFirefoxProfiles(
        string profilesRoot,
        SystemCleanerRoots roots,
        List<SystemCleanerFile> files,
        HashSet<string> seen,
        CancellationToken cancellationToken)
    {
        int skipped = 0;
        IEnumerable<string> profiles;
        try { profiles = Directory.EnumerateDirectories(profilesRoot); }
        catch (Exception) { return 1; }

        foreach (string profile in profiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (IsReparsePoint(profile)) continue;
            foreach (string cacheName in new[] { "cache2", "startupCache", "OfflineCache", "jumpListCache" })
            {
                skipped += ScanRoot(
                    Path.Combine(profile, cacheName),
                    SystemCleanerCategory.Browsers,
                    roots,
                    files,
                    seen,
                    cancellationToken);
            }
        }
        return skipped;
    }

    private static int ScanChromiumUserData(
        string userData,
        SystemCleanerRoots roots,
        List<SystemCleanerFile> files,
        HashSet<string> seen,
        CancellationToken cancellationToken)
    {
        int skipped = 0;
        IEnumerable<string> children;
        try { children = Directory.EnumerateDirectories(userData); }
        catch (Exception) { return 1; }

        foreach (string child in children)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (IsReparsePoint(child)) continue;
            string name = Path.GetFileName(child);
            if (IsCacheFolderName(name))
            {
                skipped += ScanRoot(child, SystemCleanerCategory.Browsers, roots, files, seen, cancellationToken);
                continue;
            }

            if (!LooksLikeChromiumProfile(name)) continue;
            foreach (string cacheName in SystemCleanerAllowList.BrowserCacheFolderNames)
            {
                skipped += ScanRoot(
                    Path.Combine(child, cacheName),
                    SystemCleanerCategory.Browsers,
                    roots,
                    files,
                    seen,
                    cancellationToken);
            }
        }
        return skipped;
    }

    private static int ScanJetBrainsCaches(
        string jetBrainsRoot,
        SystemCleanerRoots roots,
        List<SystemCleanerFile> files,
        HashSet<string> seen,
        CancellationToken cancellationToken)
    {
        if (!Directory.Exists(jetBrainsRoot) || IsReparsePoint(jetBrainsRoot))
            return 0;

        int skipped = 0;
        IEnumerable<string> products;
        try { products = Directory.EnumerateDirectories(jetBrainsRoot); }
        catch (Exception) { return 1; }

        foreach (string product in products)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (IsReparsePoint(product)) continue;
            foreach (string cacheName in new[] { "caches", "cache", "compiler", "log", "tmp" })
            {
                skipped += ScanRoot(
                    Path.Combine(product, cacheName),
                    SystemCleanerCategory.Applications,
                    roots,
                    files,
                    seen,
                    cancellationToken);
            }
        }
        return skipped;
    }

    private static int ScanRoot(
        string root,
        SystemCleanerCategory category,
        SystemCleanerRoots roots,
        List<SystemCleanerFile> files,
        HashSet<string> seen,
        CancellationToken cancellationToken,
        bool skipDeniedNames = true)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
            return 0;
        if (IsReparsePoint(root))
            return 0;
        if (SystemCleanerAllowList.IsProtectedUserLocation(root, roots))
            return 0;

        int skipped = 0;
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string directory = pending.Pop();
            if (IsReparsePoint(directory)) continue;
            if (skipDeniedNames && SystemCleanerAllowList.HasDeniedName(directory) && !SamePath(directory, root))
                continue;

            IEnumerable<string> subdirs;
            try { subdirs = Directory.EnumerateDirectories(directory); }
            catch (Exception)
            {
                skipped++;
                continue;
            }

            foreach (string subdir in subdirs)
            {
                if (IsReparsePoint(subdir)) continue;
                if (skipDeniedNames && SystemCleanerAllowList.HasDeniedName(subdir)) continue;
                pending.Push(subdir);
            }

            IEnumerable<string> entries;
            try { entries = Directory.EnumerateFiles(directory); }
            catch (Exception)
            {
                skipped++;
                continue;
            }

            foreach (string file in entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!SystemCleanerAllowList.IsAllowed(file, category, roots))
                    continue;
                string full;
                try { full = SystemCleanerAllowList.Normalize(file); }
                catch (Exception)
                {
                    skipped++;
                    continue;
                }
                if (!seen.Add(full)) continue;

                long size;
                try { size = new FileInfo(full).Length; }
                catch (Exception)
                {
                    skipped++;
                    seen.Remove(full);
                    continue;
                }

                files.Add(new SystemCleanerFile
                {
                    Path = full,
                    Size = size,
                    Category = category
                });
            }
        }
        return skipped;
    }

    private static bool LooksLikeChromiumProfile(string name) =>
        string.Equals(name, "Default", StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, "Guest Profile", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase);

    private static bool IsCacheFolderName(string name)
    {
        foreach (string cache in SystemCleanerAllowList.BrowserCacheFolderNames)
        {
            if (string.Equals(name, cache, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static bool IsReparsePoint(string path)
    {
        try
        {
            var attributes = File.GetAttributes(path);
            return attributes.HasFlag(FileAttributes.ReparsePoint);
        }
        catch (Exception)
        {
            return true;
        }
    }

    private static bool SamePath(string left, string right)
    {
        try
        {
            return string.Equals(
                SystemCleanerAllowList.Normalize(left),
                SystemCleanerAllowList.Normalize(right),
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        }
        catch (Exception)
        {
            return false;
        }
    }
}
