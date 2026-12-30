using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace UpdateExpress.Tests;

public class XamlSizingTests
{
    private static readonly Regex InvalidMinSize = new(
        @"\bMin(?:Height|Width)=""Auto""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    [Fact]
    public void No_xaml_uses_MinHeight_or_MinWidth_Auto()
    {
        string projectDir = Path.Combine(RepoRoot(), "UpdateExpress");
        foreach (string path in Directory.EnumerateFiles(projectDir, "*.xaml", SearchOption.AllDirectories))
        {
            string text = File.ReadAllText(path);
            Match match = InvalidMinSize.Match(text);
            Assert.False(match.Success, $"{Path.GetRelativePath(RepoRoot(), path)}: {match.Value} is invalid in WPF (use Height/Width Auto or omit MinHeight/MinWidth).");
        }
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "UpdateExpress", "MainWindow.xaml")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("UpdateExpress repo root");
    }
}