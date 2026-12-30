using System.IO;
using Xunit;

namespace UpdateExpress.Tests;

public class RoundedWindowChromeTests
{
    [Fact]
    public void Setup_and_main_windows_use_a_large_card_corner_radius()
    {
        Assert.Equal(24, ShellChrome.WindowCornerRadius);
        Assert.Equal(24, RoundedWindowChrome.CornerRadiusValue);
        Assert.True(RoundedWindowChrome.CornerRadiusValue > 8);

        string root = RepoRoot();
        string chrome = File.ReadAllText(Path.Combine(root, "UpdateExpress", "RoundedWindowChrome.cs"));
        string wizard = File.ReadAllText(Path.Combine(root, "UpdateExpress", "SetupWizardWindow.cs"));
        string main = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml.cs"));
        string theme = File.ReadAllText(Path.Combine(root, "UpdateExpress", "AppTheme.cs"));
        string shell = File.ReadAllText(Path.Combine(root, "UpdateExpress", "ShellChrome.cs"));

        Assert.Contains("WindowStyle = WindowStyle.None", chrome);
        Assert.Contains("AllowsTransparency = true", chrome);
        Assert.Contains("CornerRadiusValue = 24", chrome);
        Assert.Contains("CaptionHeight = TitleBarHeight", chrome);
        Assert.Contains("ResizeBorderThickness", chrome);
        Assert.Contains("UseAeroCaptionButtons = false", chrome);
        Assert.Contains("SetIsHitTestVisibleInChrome", chrome);
        Assert.Contains("WindowState.Minimized", chrome);
        Assert.Contains("ToggleMaximize", chrome);
        Assert.Contains("window.Close", chrome);
        Assert.Contains("nameof(Window.Title)", chrome);
        Assert.Contains("\"Minimize\"", chrome);
        Assert.Contains("\"Maximize\"", chrome);
        Assert.Contains("\"Close\"", chrome);
        Assert.DoesNotContain("#F7630C", chrome);
        Assert.DoesNotContain("globe", chrome);

        Assert.Contains("RoundedWindowChrome.Apply(this)", wizard);
        Assert.Contains("ShellChrome.ApplyWindow(this)", wizard);
        Assert.Contains("RoundedWindowChrome.Apply(this)", main);
        Assert.Contains("ConstrainMaximizedToWorkArea", chrome);
        Assert.Contains("WM_GETMINMAXINFO", chrome);
        Assert.Contains("rcWork", chrome);
        Assert.Contains("MonitorFromWindow", chrome);
        Assert.Contains("RoundedWindowChrome.IsApplied(window) ? Brushes.Transparent : ShellChrome.Canvas", theme);
        Assert.Contains("WindowCornerRadius = RoundedWindowChrome.CornerRadiusValue", shell);
        Assert.Equal("Minimer", UpdateExpress.Services.UiStrings.Norwegian["Minimize"]);
        Assert.Equal("Maksimer", UpdateExpress.Services.UiStrings.Norwegian["Maximize"]);
        Assert.Equal("Gjenopprett", UpdateExpress.Services.UiStrings.Norwegian["Restore"]);
        Assert.Equal("Lukk", UpdateExpress.Services.UiStrings.Norwegian["Close"]);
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
}
