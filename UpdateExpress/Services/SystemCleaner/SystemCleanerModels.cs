using System.IO;

namespace UpdateExpress.Services.SystemCleaner;

internal enum SystemCleanerCategory
{
    System,
    Browsers,
    Applications,
    AiTools,
    Gaming,
    RecycleBin
}

/// <summary>Resolved junk roots. Tests supply a temp layout; the app uses the current user.</summary>
internal sealed class SystemCleanerRoots
{
    public required string UserProfile { get; init; }
    public required string LocalAppData { get; init; }
    public required string RoamingAppData { get; init; }
    public required string Temp { get; init; }
    public required string Windows { get; init; }
    public required string Documents { get; init; }
    public required string Desktop { get; init; }
    public required string Downloads { get; init; }
    public IReadOnlyList<string> RecycleBins { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> ExtraSystemRoots { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> ExtraBrowserUserData { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> ExtraFirefoxProfiles { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> ExtraApplicationCaches { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> ExtraAiCaches { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> ExtraGamingCaches { get; init; } = Array.Empty<string>();

    internal static SystemCleanerRoots FromEnvironment()
    {
        string profile = FirstNonEmpty(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetEnvironmentVariable("USERPROFILE") ?? "",
            Environment.GetEnvironmentVariable("HOME") ?? "");
        string local = FirstNonEmpty(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Path.Combine(profile, "AppData", "Local"));
        string roaming = FirstNonEmpty(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Path.Combine(profile, "AppData", "Roaming"));
        string windows = FirstNonEmpty(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Path.Combine(Path.GetPathRoot(profile) ?? "C:\\", "Windows"));
        string temp = FirstNonEmpty(Path.GetTempPath(), Path.Combine(local, "Temp"));

        return new SystemCleanerRoots
        {
            UserProfile = profile,
            LocalAppData = local,
            RoamingAppData = roaming,
            Temp = temp.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            Windows = windows,
            Documents = FirstNonEmpty(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Path.Combine(profile, "Documents")),
            Desktop = FirstNonEmpty(
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Path.Combine(profile, "Desktop")),
            Downloads = Path.Combine(profile, "Downloads"),
            RecycleBins = DiscoverRecycleBins(),
            ExtraGamingCaches = DiscoverSteamCaches()
        };
    }

    private static string FirstNonEmpty(params string[] values)
    {
        foreach (string value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
                return value;
        }
        return "";
    }

    private static IReadOnlyList<string> DiscoverRecycleBins()
    {
        var bins = new List<string>();
        string? sid = null;
        if (OperatingSystem.IsWindows())
        {
            try
            {
                sid = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value;
            }
            catch (Exception)
            {
                sid = null;
            }
        }

        foreach (var drive in SafeDrives())
        {
            string recycle = Path.Combine(drive, "$Recycle.Bin");
            if (!string.IsNullOrWhiteSpace(sid))
                bins.Add(Path.Combine(recycle, sid));
            else if (Directory.Exists(recycle))
                bins.Add(recycle);
        }
        return bins;
    }

    private static IReadOnlyList<string> DiscoverSteamCaches()
    {
        var caches = new List<string>();
        foreach (string programFiles in new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)
        })
        {
            if (string.IsNullOrWhiteSpace(programFiles)) continue;
            string steam = Path.Combine(programFiles, "Steam");
            caches.Add(Path.Combine(steam, "steamapps", "shadercache"));
            caches.Add(Path.Combine(steam, "appcache", "httpcache"));
        }
        return caches;
    }

    private static IEnumerable<string> SafeDrives()
    {
        DriveInfo[] drives;
        try { drives = DriveInfo.GetDrives(); }
        catch (Exception) { yield break; }
        foreach (var drive in drives)
        {
            bool ready;
            try { ready = drive.IsReady && drive.DriveType is DriveType.Fixed or DriveType.Removable; }
            catch (Exception) { ready = false; }
            if (ready)
                yield return drive.RootDirectory.FullName;
        }
    }
}

internal sealed class SystemCleanerFile
{
    public required string Path { get; init; }
    public required long Size { get; init; }
    public required SystemCleanerCategory Category { get; init; }
}

internal sealed class SystemCleanerCategoryTotal
{
    public required SystemCleanerCategory Category { get; init; }
    public required int FileCount { get; init; }
    public required long SizeBytes { get; init; }
}

internal sealed class SystemCleanerScanResult
{
    public required IReadOnlyList<SystemCleanerFile> Files { get; init; }
    public required IReadOnlyList<SystemCleanerCategoryTotal> Categories { get; init; }
    public int SkippedInaccessible { get; init; }
    public bool Completed { get; init; }

    public int TotalFiles => Files.Count;
    public long TotalBytes => Files.Sum(file => file.Size);
}

internal sealed class SystemCleanerCleanResult
{
    public required int Deleted { get; init; }
    public required int Skipped { get; init; }
    public required long DeletedBytes { get; init; }
    public required IReadOnlyList<string> SkippedPaths { get; init; }
    public IReadOnlyList<string> DeletedPaths { get; init; } = Array.Empty<string>();
}

internal interface ISystemCleanerFileOps
{
    bool Exists(string path);
    void Delete(string path);
    bool DirectoryExists(string path);
    bool DirectoryHasFiles(string path);
    void DeleteEmptyDirectory(string path);
}

internal sealed class SystemCleanerDiskOps : ISystemCleanerFileOps
{
    public bool Exists(string path) => File.Exists(path);

    public void Delete(string path) => File.Delete(path);

    public bool DirectoryExists(string path) => Directory.Exists(path);

    public bool DirectoryHasFiles(string path) =>
        Directory.Exists(path) && Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Any();

    public void DeleteEmptyDirectory(string path)
    {
        if (!Directory.Exists(path)) return;
        foreach (string child in Directory.EnumerateDirectories(path))
            DeleteEmptyDirectory(child);
        if (!Directory.EnumerateFileSystemEntries(path).Any())
            Directory.Delete(path);
    }
}
