using System.IO;
using System.Text.RegularExpressions;

namespace UpdateExpress.Services;

/// <summary>
/// Which Windows installation image can repair this PC, and how to point DISM at install.esd.
/// </summary>
internal static class RepairImageAdvice
{
    internal const string DismWaitNote = "This might get stuck sometimes. Just wait for it to finish.";

    internal readonly record struct WimImage(int Index, string Name);

    internal static string Recommend(string? installedName)
    {
        string name = string.IsNullOrWhiteSpace(installedName) ? "this PC's Windows version" : installedName.Trim();
        return $"This PC is {name}. Use installation media for {name} — the same Windows version as this PC. " +
               "A newer or older image cannot repair this component store. Choose that media's sources\\install.esd.";
    }

    internal static string RecommendForThisPc() => Recommend(WindowsSupportReader.Read().Name);

    /// <summary>
    /// Accepts install.esd, install.wim, or a folder that contains sources\install.esd.
    /// </summary>
    internal static string? ResolveInstallImage(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        string full = path.Trim().Trim('"');
        if (File.Exists(full))
            return IsImageFile(full) ? Path.GetFullPath(full) : null;
        if (!Directory.Exists(full)) return null;
        foreach (var candidate in new[]
        {
            Path.Combine(full, "sources", "install.esd"),
            Path.Combine(full, "sources", "install.wim"),
            Path.Combine(full, "install.esd"),
            Path.Combine(full, "install.wim")
        })
        {
            if (File.Exists(candidate)) return Path.GetFullPath(candidate);
        }
        return null;
    }

    internal static IReadOnlyList<WimImage> ParseWimInfo(string? text)
    {
        var images = new List<WimImage>();
        int? index = null;
        string? name = null;
        foreach (var raw in (text ?? "").Replace("\r\n", "\n").Split('\n'))
        {
            string line = raw.Trim();
            if (line.StartsWith("Index", StringComparison.OrdinalIgnoreCase) && line.Contains(':'))
            {
                Commit();
                index = int.TryParse(AfterColon(line), out int parsed) ? parsed : null;
                name = null;
            }
            else if (StartsWithLabel(line, "Name"))
                name = AfterColon(line);
        }
        Commit();
        return images;

        void Commit()
        {
            if (index is int found && !string.IsNullOrWhiteSpace(name))
                images.Add(new WimImage(found, name.Trim()));
        }
    }

    internal static bool InstalledIsServerCore()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            string kind = key?.GetValue("InstallationType")?.ToString() ?? "";
            return kind.Contains("Core", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    internal static int ChooseIndex(IReadOnlyList<WimImage> images, string? installedName, bool preferDesktopExperience = true)
    {
        if (images == null || images.Count == 0) return 1;
        if (images.Count == 1) return images[0].Index;

        string target = installedName?.Trim() ?? "";
        bool core = !preferDesktopExperience || target.Contains("Core", StringComparison.OrdinalIgnoreCase);
        int bestScore = int.MinValue;
        int bestIndex = images[0].Index;
        foreach (var image in images)
        {
            int score = 0;
            if (target.Length > 0 && image.Name.Contains(target, StringComparison.OrdinalIgnoreCase))
                score += 100;
            foreach (var token in Tokens(target))
            {
                if (image.Name.Contains(token, StringComparison.OrdinalIgnoreCase))
                    score += 10;
            }
            bool desktop = image.Name.Contains("Desktop Experience", StringComparison.OrdinalIgnoreCase);
            if (!core && desktop) score += 5;
            if (core && desktop) score -= 20;
            if (score > bestScore)
            {
                bestScore = score;
                bestIndex = image.Index;
            }
        }
        return bestIndex;
    }

    /// <summary>
    /// Offline RestoreHealth. ESD and WIM need an image index; LimitAccess keeps DISM off Windows Update.
    /// </summary>
    internal static string RestoreHealthArguments(string imagePath, int index)
    {
        string kind = imagePath.EndsWith(".wim", StringComparison.OrdinalIgnoreCase) ? "WIM" : "ESD";
        int chosen = index < 1 ? 1 : index;
        return $"/Online /Cleanup-Image /RestoreHealth /Source:{kind}:\"{imagePath}\":{chosen} /LimitAccess";
    }

    internal static string OnlineRestoreHealthArguments() => "/Online /Cleanup-Image /RestoreHealth";

    internal static bool DismSucceeded(int exitCode) => exitCode == 0 || exitCode == 3010;

    private static bool IsImageFile(string path)
    {
        string ext = Path.GetExtension(path);
        return ext.Equals(".esd", StringComparison.OrdinalIgnoreCase)
            || ext.Equals(".wim", StringComparison.OrdinalIgnoreCase);
    }

    private static bool StartsWithLabel(string line, string label) =>
        Regex.IsMatch(line, "^" + Regex.Escape(label) + @"\s*:", RegexOptions.IgnoreCase);

    private static string AfterColon(string line)
    {
        int colon = line.IndexOf(':');
        return colon < 0 ? "" : line[(colon + 1)..].Trim();
    }

    private static IEnumerable<string> Tokens(string name)
    {
        foreach (var token in name.Split([' ', ',', '(', ')'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (token.Equals("Windows", StringComparison.OrdinalIgnoreCase)) continue;
            if (token.Length < 2) continue;
            yield return token;
        }
    }
}
