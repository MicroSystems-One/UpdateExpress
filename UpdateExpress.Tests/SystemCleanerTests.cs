using System.IO;
using UpdateExpress.Services;
using UpdateExpress.Services.SystemCleaner;
using Xunit;

namespace UpdateExpress.Tests;

public sealed class SystemCleanerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ue-cleaner-tests-" + Guid.NewGuid().ToString("N"));
    private readonly SystemCleanerRoots _roots;

    public SystemCleanerTests()
    {
        Directory.CreateDirectory(_root);
        string profile = Path.Combine(_root, "profile");
        string local = Path.Combine(profile, "AppData", "Local");
        string roaming = Path.Combine(profile, "AppData", "Roaming");
        string windows = Path.Combine(_root, "Windows");
        string recycle = Path.Combine(_root, "RecycleBin");
        Directory.CreateDirectory(profile);
        Directory.CreateDirectory(local);
        Directory.CreateDirectory(roaming);
        Directory.CreateDirectory(windows);
        Directory.CreateDirectory(recycle);

        _roots = new SystemCleanerRoots
        {
            UserProfile = profile,
            LocalAppData = local,
            RoamingAppData = roaming,
            Temp = Path.Combine(_root, "Temp"),
            Windows = windows,
            Documents = Path.Combine(profile, "Documents"),
            Desktop = Path.Combine(profile, "Desktop"),
            Downloads = Path.Combine(profile, "Downloads"),
            RecycleBins = [recycle]
        };

        Directory.CreateDirectory(_roots.Temp);
        Directory.CreateDirectory(_roots.Documents);
        Directory.CreateDirectory(_roots.Desktop);
        Directory.CreateDirectory(_roots.Downloads);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public void Allow_list_rejects_documents_desktop_downloads_and_the_profile_root()
    {
        Assert.True(SystemCleanerAllowList.IsProtectedUserLocation(_roots.UserProfile, _roots));
        Assert.True(SystemCleanerAllowList.IsProtectedUserLocation(Path.Combine(_roots.Documents, "notes.txt"), _roots));
        Assert.True(SystemCleanerAllowList.IsProtectedUserLocation(Path.Combine(_roots.Desktop, "todo.txt"), _roots));
        Assert.True(SystemCleanerAllowList.IsProtectedUserLocation(Path.Combine(_roots.Downloads, "setup.exe"), _roots));

        Assert.False(SystemCleanerAllowList.IsAllowed(_roots.UserProfile, SystemCleanerCategory.System, _roots));
        Assert.False(SystemCleanerAllowList.IsAllowed(Path.Combine(_roots.Documents, "notes.txt"), SystemCleanerCategory.System, _roots));
        Assert.False(SystemCleanerAllowList.IsAllowed(Path.Combine(_roots.Desktop, "todo.txt"), SystemCleanerCategory.Applications, _roots));
        Assert.False(SystemCleanerAllowList.IsAllowed(Path.Combine(_roots.Downloads, "setup.exe"), SystemCleanerCategory.RecycleBin, _roots));
        Assert.False(SystemCleanerAllowList.IsAllowed(Path.Combine(_root, "elsewhere", "file.bin"), SystemCleanerCategory.System, _roots));

        string tempFile = Path.Combine(_roots.Temp, "scratch.tmp");
        Assert.True(SystemCleanerAllowList.IsAllowed(tempFile, SystemCleanerCategory.System, _roots));
    }

    [Fact]
    public void Browser_cleanup_does_not_target_history_or_passwords()
    {
        string userData = Path.Combine(_roots.LocalAppData, "Google", "Chrome", "User Data");
        string profile = Path.Combine(userData, "Default");
        string cacheFile = Path.Combine(profile, "Cache", "data_0");
        string history = Path.Combine(profile, "History");
        string login = Path.Combine(profile, "Login Data");
        string bookmarks = Path.Combine(profile, "Bookmarks");
        Write(cacheFile, "cache-bytes");
        Write(history, "history");
        Write(login, "passwords");
        Write(bookmarks, "bookmarks");

        Assert.True(SystemCleanerAllowList.IsAllowed(cacheFile, SystemCleanerCategory.Browsers, _roots));
        Assert.False(SystemCleanerAllowList.IsAllowed(history, SystemCleanerCategory.Browsers, _roots));
        Assert.False(SystemCleanerAllowList.IsAllowed(login, SystemCleanerCategory.Browsers, _roots));
        Assert.False(SystemCleanerAllowList.IsAllowed(bookmarks, SystemCleanerCategory.Browsers, _roots));
        Assert.True(SystemCleanerAllowList.HasDeniedName(history));
        Assert.True(SystemCleanerAllowList.HasDeniedName(login));

        var scan = SystemCleanerScanner.Scan(_roots);
        Assert.Contains(scan.Files, file => PathsEqual(file.Path, cacheFile));
        Assert.DoesNotContain(scan.Files, file => PathsEqual(file.Path, history));
        Assert.DoesNotContain(scan.Files, file => PathsEqual(file.Path, login));
        Assert.DoesNotContain(scan.Files, file => PathsEqual(file.Path, bookmarks));

        var result = SystemCleanerCleaner.Execute(
            scan,
            [SystemCleanerCategory.Browsers],
            _roots);
        Assert.Equal(1, result.Deleted);
        Assert.False(File.Exists(cacheFile));
        Assert.True(File.Exists(history));
        Assert.True(File.Exists(login));
        Assert.True(File.Exists(bookmarks));
    }

    [Fact]
    public void Category_totals_match_scanned_files()
    {
        Write(Path.Combine(_roots.Temp, "a.tmp"), "12345");
        Write(Path.Combine(_roots.Windows, "Logs", "setup.log"), "log-data");
        Write(Path.Combine(_roots.LocalAppData, "Google", "Chrome", "User Data", "Default", "Cache", "x"), "cache");
        Write(Path.Combine(_roots.LocalAppData, "npm-cache", "pkg.tgz"), "npm");
        Write(Path.Combine(_roots.RoamingAppData, "Cursor", "Cache", "ai.bin"), "ai");
        Write(Path.Combine(_roots.LocalAppData, "D3DSCache", "shader.bin"), "gpu");
        Write(Path.Combine(_roots.RecycleBins[0], "$R123.txt"), "bin");
        Write(Path.Combine(_roots.Documents, "keep.txt"), "keep-me");

        var scan = SystemCleanerScanner.Scan(_roots);
        Assert.True(scan.Completed);
        Assert.Equal(7, scan.TotalFiles);

        Assert.Equal(2, Total(scan, SystemCleanerCategory.System).FileCount);
        Assert.Equal(1, Total(scan, SystemCleanerCategory.Browsers).FileCount);
        Assert.Equal(1, Total(scan, SystemCleanerCategory.Applications).FileCount);
        Assert.Equal(1, Total(scan, SystemCleanerCategory.AiTools).FileCount);
        Assert.Equal(1, Total(scan, SystemCleanerCategory.Gaming).FileCount);
        Assert.Equal(1, Total(scan, SystemCleanerCategory.RecycleBin).FileCount);

        Assert.Equal(scan.Files.Where(file => file.Category == SystemCleanerCategory.System).Sum(file => file.Size),
            Total(scan, SystemCleanerCategory.System).SizeBytes);
        Assert.Equal(scan.Files.Sum(file => file.Size), scan.TotalBytes);
        Assert.True(File.Exists(Path.Combine(_roots.Documents, "keep.txt")));
        Assert.True(File.Exists(Path.Combine(_roots.Temp, "a.tmp")));
    }

    [Fact]
    public void Empty_selection_deletes_nothing()
    {
        string tempFile = Path.Combine(_roots.Temp, "keep.tmp");
        Write(tempFile, "stay");
        var scan = SystemCleanerScanner.Scan(_roots);
        Assert.Contains(scan.Files, file => PathsEqual(file.Path, tempFile));

        var empty = SystemCleanerCleaner.FilesToDelete(scan, Array.Empty<SystemCleanerCategory>(), _roots);
        Assert.Empty(empty);

        var none = SystemCleanerCleaner.Execute(scan, Array.Empty<SystemCleanerCategory>(), _roots);
        Assert.Equal(0, none.Deleted);
        Assert.True(File.Exists(tempFile));

        var missing = SystemCleanerCleaner.Execute(scan, null, _roots);
        Assert.Equal(0, missing.Deleted);
        Assert.True(File.Exists(tempFile));

        var noScan = SystemCleanerCleaner.Execute(null, [SystemCleanerCategory.System], _roots);
        Assert.Equal(0, noScan.Deleted);
        Assert.True(File.Exists(tempFile));
    }

    [Fact]
    public void Cleaning_deletes_only_scanned_files_in_selected_categories()
    {
        string tempFile = Path.Combine(_roots.Temp, "old.tmp");
        string recycleFile = Path.Combine(_roots.RecycleBins[0], "$Rgone.txt");
        Write(tempFile, "temp");
        Write(recycleFile, "bin");
        var scan = SystemCleanerScanner.Scan(_roots);

        string later = Path.Combine(_roots.Temp, "new-after-scan.tmp");
        Write(later, "later");

        var recycleOnly = SystemCleanerCleaner.Execute(scan, [SystemCleanerCategory.RecycleBin], _roots);
        Assert.Equal(1, recycleOnly.Deleted);
        Assert.True(File.Exists(tempFile));
        Assert.False(File.Exists(recycleFile));
        Assert.True(File.Exists(later));

        var system = SystemCleanerCleaner.Execute(scan, [SystemCleanerCategory.System], _roots);
        Assert.Equal(1, system.Deleted);
        Assert.False(File.Exists(tempFile));
        Assert.True(File.Exists(later));
    }

    [Fact]
    public void Locked_or_inaccessible_files_are_skipped_without_failing_the_clean()
    {
        string keep = Path.Combine(_roots.Temp, "ok.tmp");
        string locked = Path.Combine(_roots.Temp, "locked.tmp");
        Write(keep, "ok");
        Write(locked, "locked");
        var scan = SystemCleanerScanner.Scan(_roots);
        var ops = new ThrowingOps(locked);

        var result = SystemCleanerCleaner.Execute(scan, [SystemCleanerCategory.System], _roots, ops);
        Assert.Equal(1, result.Deleted);
        Assert.Equal(1, result.Skipped);
        Assert.Contains(result.SkippedPaths, path => PathsEqual(path, locked));
        Assert.False(File.Exists(keep));
        Assert.True(File.Exists(locked));
    }

    [Fact]
    public void Locked_recycle_payload_keeps_its_metadata()
    {
        string bin = _roots.RecycleBins[0];
        string metadata = Path.Combine(bin, "$Iabc123.txt");
        string payload = Path.Combine(bin, "$Rabc123.txt");
        Write(metadata, "meta");
        Write(payload, "payload");
        var scan = SystemCleanerScanner.Scan(_roots);
        var ops = new ThrowingOps(payload);

        var result = SystemCleanerCleaner.Execute(scan, [SystemCleanerCategory.RecycleBin], _roots, ops);
        Assert.True(File.Exists(metadata));
        Assert.True(File.Exists(payload));
        Assert.Contains(result.SkippedPaths, path => PathsEqual(path, metadata));
        Assert.Contains(result.SkippedPaths, path => PathsEqual(path, payload));
        Assert.DoesNotContain(result.DeletedPaths, path => PathsEqual(path, metadata));
    }

    [Fact]
    public void Fully_removed_recycle_pair_deletes_payload_and_metadata()
    {
        string bin = _roots.RecycleBins[0];
        string metadata = Path.Combine(bin, "$Idef456.txt");
        string payload = Path.Combine(bin, "$Rdef456.txt");
        Write(metadata, "meta");
        Write(payload, "payload");
        var scan = SystemCleanerScanner.Scan(_roots);

        var result = SystemCleanerCleaner.Execute(scan, [SystemCleanerCategory.RecycleBin], _roots);
        Assert.Equal(2, result.Deleted);
        Assert.False(File.Exists(metadata));
        Assert.False(File.Exists(payload));
        Assert.Contains(result.DeletedPaths, path => PathsEqual(path, metadata));
        Assert.Contains(result.DeletedPaths, path => PathsEqual(path, payload));
    }

    [Fact]
    public void Recycle_metadata_without_a_payload_can_be_removed()
    {
        string bin = _roots.RecycleBins[0];
        string metadata = Path.Combine(bin, "$Iorphan01.txt");
        Write(metadata, "meta");
        var scan = SystemCleanerScanner.Scan(_roots);
        Assert.Contains(scan.Files, file => PathsEqual(file.Path, metadata));

        var result = SystemCleanerCleaner.Execute(scan, [SystemCleanerCategory.RecycleBin], _roots);
        Assert.Equal(1, result.Deleted);
        Assert.False(File.Exists(metadata));
    }

    [Fact]
    public void Recycle_directory_with_a_locked_file_keeps_metadata()
    {
        string bin = _roots.RecycleBins[0];
        string metadata = Path.Combine(bin, "$Idir001");
        string payloadDir = Path.Combine(bin, "$Rdir001");
        string kept = Path.Combine(payloadDir, "History");
        string gone = Path.Combine(payloadDir, "note.txt");
        Write(metadata, "meta");
        Write(kept, "history-copy");
        Write(gone, "note");
        var scan = SystemCleanerScanner.Scan(_roots);
        Assert.Contains(scan.Files, file => PathsEqual(file.Path, kept));
        var ops = new ThrowingOps(kept);

        var result = SystemCleanerCleaner.Execute(scan, [SystemCleanerCategory.RecycleBin], _roots, ops);
        Assert.True(File.Exists(metadata));
        Assert.True(File.Exists(kept));
        Assert.False(File.Exists(gone));
        Assert.Contains(result.SkippedPaths, path => PathsEqual(path, metadata));
    }

    [Fact]
    public void Successful_clean_does_not_keep_offering_deleted_files()
    {
        string deleted = Path.Combine(_roots.Temp, "gone.tmp");
        string skipped = Path.Combine(_roots.Temp, "locked.tmp");
        Write(deleted, "gone");
        Write(skipped, "locked");
        var scan = SystemCleanerScanner.Scan(_roots);
        var ops = new ThrowingOps(skipped);

        var result = SystemCleanerCleaner.Execute(scan, [SystemCleanerCategory.System], _roots, ops);
        var remaining = SystemCleanerCleaner.RemainingAfterClean(scan, result);

        Assert.DoesNotContain(remaining.Files, file => PathsEqual(file.Path, deleted));
        Assert.Contains(remaining.Files, file => PathsEqual(file.Path, skipped));
        Assert.Equal(1, remaining.Categories.Single(item => item.Category == SystemCleanerCategory.System).FileCount);
        Assert.Equal(scan.Files.Single(file => PathsEqual(file.Path, skipped)).Size,
            remaining.Categories.Single(item => item.Category == SystemCleanerCategory.System).SizeBytes);
        Assert.DoesNotContain(
            SystemCleanerCleaner.FilesToDelete(remaining, [SystemCleanerCategory.System], _roots),
            file => PathsEqual(file.Path, deleted));

        string view = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "SystemCleanerView.xaml.cs"));
        Assert.Contains("RemainingAfterClean(scan, result)", view);
        Assert.Contains("row.FileCount = total.FileCount", view);
        Assert.Contains("row.SizeBytes = total.SizeBytes", view);
    }

    [Fact]
    public void Firefox_profile_reparse_points_are_not_scanned_or_cleaned()
    {
        string profiles = Path.Combine(_roots.LocalAppData, "Mozilla", "Firefox", "Profiles");
        string realProfile = Path.Combine(profiles, "abcd.default");
        string realCache = Path.Combine(realProfile, "cache2", "entries", "ok");
        Write(realCache, "real-cache");

        string protectedCache = Path.Combine(_roots.Documents, "cache2", "secret.bin");
        Write(protectedCache, "keep-docs");

        string linkedProfile = Path.Combine(profiles, "linked.default");
        CreateDirectoryLink(linkedProfile, _roots.Documents);

        var scan = SystemCleanerScanner.Scan(_roots);
        Assert.Contains(scan.Files, file => PathsEqual(file.Path, realCache));
        Assert.DoesNotContain(scan.Files, file => PathsEqual(file.Path, protectedCache));
        Assert.DoesNotContain(scan.Files, file => file.Path.Contains("linked.default", StringComparison.OrdinalIgnoreCase));

        var result = SystemCleanerCleaner.Execute(scan, [SystemCleanerCategory.Browsers], _roots);
        Assert.Equal(1, result.Deleted);
        Assert.False(File.Exists(realCache));
        Assert.True(File.Exists(protectedCache));
    }

    [Fact]
    public void Scan_does_not_delete_files_and_the_page_does_not_clean_on_open()
    {
        string tempFile = Path.Combine(_roots.Temp, "scan-only.tmp");
        Write(tempFile, "still-here");
        SystemCleanerScanner.Scan(_roots);
        Assert.True(File.Exists(tempFile));

        string root = RepoRoot();
        string view = File.ReadAllText(Path.Combine(root, "UpdateExpress", "SystemCleanerView.xaml.cs"));
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "SystemCleanerView.xaml"));
        string shell = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.Shell.cs"));

        Assert.Contains("Scan_Click", view);
        Assert.Contains("Clean_Click", view);
        Assert.Contains("Delete the junk files in the selected categories?", view);
        Assert.Contains("No categories are selected. Nothing was deleted.", view);
        Assert.Contains("IsEnabled=\"False\"", xaml);
        Assert.Contains("01  Scan for clutter", xaml);
        Assert.Contains("02  Compare categories", xaml);
        Assert.Contains("03  Review and clean", xaml);
        Assert.DoesNotContain("ReminderSchedule.Save", view);
        Assert.DoesNotContain("proxy-profile", view);
        Assert.DoesNotContain("Scan(", ExtractConstructor(view));
        Assert.Contains("new SystemCleanerView(this)", shell);
        Assert.DoesNotContain("SystemCleanerCleaner.Execute", shell);
        Assert.Equal("Systemrens", UiStrings.Norwegian["System cleaner"]);
    }

    private static SystemCleanerCategoryTotal Total(SystemCleanerScanResult scan, SystemCleanerCategory category) =>
        scan.Categories.Single(item => item.Category == category);

    private static void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private static void CreateDirectoryLink(string link, string target)
    {
        try
        {
            Directory.CreateSymbolicLink(link, target);
            return;
        }
        catch (Exception) when (OperatingSystem.IsWindows())
        {
        }

        if (!OperatingSystem.IsWindows())
            throw new InvalidOperationException("Could not create a directory symlink.");

        var start = new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + target + "\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false
        };
        using var process = System.Diagnostics.Process.Start(start)
            ?? throw new InvalidOperationException("Could not start mklink.");
        process.WaitForExit();
        if (process.ExitCode != 0 || !Directory.Exists(link))
            throw new InvalidOperationException("Could not create a Firefox profile junction.");
    }

    private static bool PathsEqual(string left, string right) =>
        string.Equals(Path.GetFullPath(left), Path.GetFullPath(right),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private static string ExtractConstructor(string view)
    {
        int start = view.IndexOf("public SystemCleanerView(MainWindow owner)", StringComparison.Ordinal);
        Assert.True(start >= 0);
        int end = view.IndexOf("internal void ApplyLanguage", start, StringComparison.Ordinal);
        Assert.True(end > start);
        return view.Substring(start, end - start);
    }

    private static string RepoRoot()
    {
        foreach (string start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "UpdateExpress", "MainWindow.xaml")))
                    return dir.FullName;
                dir = dir.Parent;
            }
        }
        throw new DirectoryNotFoundException("UpdateExpress repo root");
    }

    private sealed class ThrowingOps : ISystemCleanerFileOps
    {
        private readonly string _locked;
        private readonly SystemCleanerDiskOps _disk = new();

        public ThrowingOps(string locked) => _locked = Path.GetFullPath(locked);

        public bool Exists(string path) => _disk.Exists(path);

        public void Delete(string path)
        {
            if (PathsEqual(path, _locked))
                throw new IOException("The process cannot access the file because it is being used by another process.");
            _disk.Delete(path);
        }

        public bool DirectoryExists(string path) => _disk.DirectoryExists(path);

        public bool DirectoryHasFiles(string path) => _disk.DirectoryHasFiles(path);

        public void DeleteEmptyDirectory(string path) => _disk.DeleteEmptyDirectory(path);
    }
}
