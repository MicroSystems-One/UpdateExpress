using System.IO;

namespace UpdateExpress.Services.SystemCleaner;

/// <summary>
/// Deletes only files a completed scan listed, and only for selected categories.
/// An empty selection deletes nothing. Locked or inaccessible files are skipped.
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
            return new SystemCleanerCleanResult
            {
                Deleted = 0,
                Skipped = 0,
                DeletedBytes = 0,
                SkippedPaths = Array.Empty<string>()
            };
        }

        var ops = fileOps ?? new SystemCleanerDiskOps();
        int deleted = 0;
        int skipped = 0;
        long deletedBytes = 0;
        var skippedPaths = new List<string>();

        foreach (var file in planned)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!SystemCleanerAllowList.IsAllowed(file.Path, file.Category, roots))
            {
                skipped++;
                skippedPaths.Add(file.Path);
                continue;
            }

            try
            {
                if (!ops.Exists(file.Path))
                {
                    skipped++;
                    skippedPaths.Add(file.Path);
                    continue;
                }
                ops.Delete(file.Path);
                deleted++;
                deletedBytes += file.Size;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                skipped++;
                skippedPaths.Add(file.Path);
            }
        }

        return new SystemCleanerCleanResult
        {
            Deleted = deleted,
            Skipped = skipped,
            DeletedBytes = deletedBytes,
            SkippedPaths = skippedPaths
        };
    }
}
