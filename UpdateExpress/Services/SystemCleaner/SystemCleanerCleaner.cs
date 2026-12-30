using System.IO;

namespace UpdateExpress.Services.SystemCleaner;

/// <summary>
/// Deletes only files a completed scan listed, and only for selected categories.
/// An empty selection deletes nothing. Locked or inaccessible files are skipped.
/// Recycle Bin items are handled as $I/$R pairs so metadata stays when the payload remains.
/// </summary>
internal static class SystemCleanerCleaner
{
    internal static IReadOnlyList<SystemCleanerFile> FilesToDelete(
        SystemCleanerScanResult? scan,
        IReadOnlyCollection<SystemCleanerCategory>? selected,
        SystemCleanerRoots roots)
    {
        if (scan is null || !scan.Completed)
            return Array.Empty<SystemCleanerFile>();
        if (selected is null || selected.Count == 0)
            return Array.Empty<SystemCleanerFile>();

        var wanted = new HashSet<SystemCleanerCategory>(selected);
        var planned = new List<SystemCleanerFile>();
        foreach (var file in scan.Files)
        {
            if (!wanted.Contains(file.Category)) continue;
            if (!SystemCleanerAllowList.IsAllowed(file.Path, file.Category, roots)) continue;
            planned.Add(file);
        }
        return planned;
    }

    internal static SystemCleanerCleanResult Execute(
        SystemCleanerScanResult? scan,
        IReadOnlyCollection<SystemCleanerCategory>? selected,
        SystemCleanerRoots roots,
        ISystemCleanerFileOps? fileOps = null,
        CancellationToken cancellationToken = default)
    {
        var planned = FilesToDelete(scan, selected, roots);
        if (planned.Count == 0)
        {
            return EmptyResult();
        }

        var ops = fileOps ?? new SystemCleanerDiskOps();
        int deleted = 0;
        int skipped = 0;
        long deletedBytes = 0;
        var skippedPaths = new List<string>();
        var deletedPaths = new List<string>();

        var recycle = new List<SystemCleanerFile>();
        foreach (var file in planned)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (file.Category == SystemCleanerCategory.RecycleBin)
            {
                recycle.Add(file);
                continue;
            }

            DeleteOne(file, roots, ops, ref deleted, ref skipped, ref deletedBytes, skippedPaths, deletedPaths);
        }

        CleanRecycleBin(recycle, roots, ops, cancellationToken, ref deleted, ref skipped, ref deletedBytes, skippedPaths, deletedPaths);

        return new SystemCleanerCleanResult
        {
            Deleted = deleted,
            Skipped = skipped,
            DeletedBytes = deletedBytes,
            SkippedPaths = skippedPaths,
            DeletedPaths = deletedPaths
        };
    }

    internal static SystemCleanerScanResult RemainingAfterClean(
        SystemCleanerScanResult scan,
        SystemCleanerCleanResult result)
    {
        var deleted = new HashSet<string>(
            result.DeletedPaths,
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        var remaining = scan.Files.Where(file => !deleted.Contains(file.Path)).ToList();
        return new SystemCleanerScanResult
        {
            Files = remaining,
            Categories = SystemCleanerScanner.TotalsFrom(remaining),
            SkippedInaccessible = scan.SkippedInaccessible,
            Completed = scan.Completed
        };
    }

    private static void CleanRecycleBin(
        IReadOnlyList<SystemCleanerFile> recycle,
        SystemCleanerRoots roots,
        ISystemCleanerFileOps ops,
        CancellationToken cancellationToken,
        ref int deleted,
        ref int skipped,
        ref long deletedBytes,
        List<string> skippedPaths,
        List<string> deletedPaths)
    {
        var groups = new Dictionary<string, RecycleGroup>(
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        var standalone = new List<SystemCleanerFile>();

        foreach (var file in recycle)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!TryGetRecycleItem(file.Path, roots, out string binRoot, out string itemKey, out bool metadata))
            {
                standalone.Add(file);
                continue;
            }

            string groupKey = binRoot + "\n" + itemKey;
            if (!groups.TryGetValue(groupKey, out var group))
            {
                group = new RecycleGroup { BinRoot = binRoot, ItemKey = itemKey };
                groups[groupKey] = group;
            }
            if (metadata) group.Metadata.Add(file);
            else group.Payload.Add(file);
        }

        foreach (var file in standalone)
            DeleteOne(file, roots, ops, ref deleted, ref skipped, ref deletedBytes, skippedPaths, deletedPaths);

        foreach (var group in groups.Values)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bool payloadRemoved = RemovePayload(group, roots, ops, ref deleted, ref skipped, ref deletedBytes, skippedPaths, deletedPaths);
            foreach (var metadata in group.Metadata)
            {
                if (payloadRemoved)
                {
                    DeleteOne(metadata, roots, ops, ref deleted, ref skipped, ref deletedBytes, skippedPaths, deletedPaths);
                }
                else
                {
                    skipped++;
                    skippedPaths.Add(metadata.Path);
                }
            }
        }
    }

    private static bool RemovePayload(
        RecycleGroup group,
        SystemCleanerRoots roots,
        ISystemCleanerFileOps ops,
        ref int deleted,
        ref int skipped,
        ref long deletedBytes,
        List<string> skippedPaths,
        List<string> deletedPaths)
    {
        string payloadPath = Path.Combine(group.BinRoot, "$R" + group.ItemKey);
        bool payloadPresent;
        try
        {
            payloadPresent = ops.Exists(payloadPath) || ops.DirectoryExists(payloadPath);
        }
        catch (Exception)
        {
            payloadPresent = true;
        }

        if (!payloadPresent && group.Payload.Count == 0)
            return true;

        foreach (var file in group.Payload)
            DeleteOne(file, roots, ops, ref deleted, ref skipped, ref deletedBytes, skippedPaths, deletedPaths);

        bool complete = true;
        try
        {
            if (ops.Exists(payloadPath))
                complete = false;
            if (ops.DirectoryExists(payloadPath))
            {
                if (ops.DirectoryHasFiles(payloadPath))
                    complete = false;
                else
                    ops.DeleteEmptyDirectory(payloadPath);
                if (ops.DirectoryExists(payloadPath))
                    complete = false;
            }
        }
        catch (Exception)
        {
            complete = false;
        }

        return complete;
    }

    private static void DeleteOne(
        SystemCleanerFile file,
        SystemCleanerRoots roots,
        ISystemCleanerFileOps ops,
        ref int deleted,
        ref int skipped,
        ref long deletedBytes,
        List<string> skippedPaths,
        List<string> deletedPaths)
    {
        if (!SystemCleanerAllowList.IsAllowed(file.Path, file.Category, roots))
        {
            skipped++;
            skippedPaths.Add(file.Path);
            return;
        }

        try
        {
            if (!ops.Exists(file.Path))
            {
                skipped++;
                skippedPaths.Add(file.Path);
                return;
            }
            ops.Delete(file.Path);
            deleted++;
            deletedBytes += file.Size;
            deletedPaths.Add(file.Path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            skipped++;
            skippedPaths.Add(file.Path);
        }
    }

    internal static bool TryGetRecycleItem(
        string path,
        SystemCleanerRoots roots,
        out string binRoot,
        out string itemKey,
        out bool metadata)
    {
        binRoot = "";
        itemKey = "";
        metadata = false;
        string full;
        try { full = SystemCleanerAllowList.Normalize(path); }
        catch (Exception) { return false; }

        foreach (string root in roots.RecycleBins)
        {
            if (string.IsNullOrWhiteSpace(root)) continue;
            string normalizedRoot;
            try { normalizedRoot = SystemCleanerAllowList.Normalize(root); }
            catch (Exception) { continue; }
            if (!SystemCleanerAllowList.IsUnder(full, normalizedRoot)) continue;
            if (PathsEqual(full, normalizedRoot)) continue;

            string relative = full.Substring(normalizedRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Length)
                .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string first = relative.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault() ?? "";
            if (first.StartsWith("$I", StringComparison.OrdinalIgnoreCase) && first.Length > 2)
            {
                binRoot = normalizedRoot;
                itemKey = first[2..];
                metadata = true;
                return true;
            }
            if (first.StartsWith("$R", StringComparison.OrdinalIgnoreCase) && first.Length > 2)
            {
                binRoot = normalizedRoot;
                itemKey = first[2..];
                metadata = false;
                return true;
            }
        }
        return false;
    }

    private static SystemCleanerCleanResult EmptyResult() =>
        new()
        {
            Deleted = 0,
            Skipped = 0,
            DeletedBytes = 0,
            SkippedPaths = Array.Empty<string>(),
            DeletedPaths = Array.Empty<string>()
        };

    private static bool PathsEqual(string left, string right) =>
        string.Equals(
            left.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            right.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private sealed class RecycleGroup
    {
        public required string BinRoot { get; init; }
        public required string ItemKey { get; init; }
        public List<SystemCleanerFile> Metadata { get; } = new();
        public List<SystemCleanerFile> Payload { get; } = new();
    }
}
