using System.IO;
using UpdateExpress;
using Xunit;

namespace UpdateExpress.Tests;

public sealed class LauncherWindowTitleTests
{
    [Fact]
    public void Launcher_window_title_includes_Windows_and_keeps_the_rest_of_the_caption()
    {
        string root = RepoRoot();
        string launcher = File.ReadAllText(Path.Combine(root, "UpdateExpress", "LauncherWindow.cs"));
        string mainXaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));

        Assert.Contains("Title = \"Windows Update Express – MicroSystems\";", launcher);
        Assert.DoesNotContain("Title = \"Update Express – MicroSystems\";", launcher);
        Assert.Contains("Text = \"Update Express\",", launcher);
        Assert.Contains("AppLanguage.Tf(\"Version {0}\", ProductVersion.Display)", launcher);
        Assert.Contains("Title=\"Windows Update Express\"", mainXaml);
        Assert.Equal("Windows Update Express v" + ProductVersion.Display, ProductVersion.WindowTitle);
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
