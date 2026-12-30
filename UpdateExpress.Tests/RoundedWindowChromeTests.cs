using System.IO;
using Xunit;

namespace UpdateExpress.Tests;

public class RoundedWindowChromeTests
{
    [Fact]
    public void Setup_uses_16px_corners_and_main_window_uses_square_title_bar_status()
    {
        Assert.Equal(16, ShellChrome.WindowCornerRadius);
        Assert.Equal(16, RoundedWindowChrome.CornerRadiusValue);
        Assert.True(RoundedWindowChrome.CornerRadiusValue > 8);

        string root = RepoRoot();
        string chrome = File.ReadAllText(Path.Combine(root, "UpdateExpress", "RoundedWindowChrome.cs"));
        string wizard = File.ReadAllText(Path.Combine(root, "UpdateExpress", "SetupWizardWindow.cs"));
        string main = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml.cs"));
        string launcher = File.ReadAllText(Path.Combine(root, "UpdateExpress", "LauncherWindow.cs"));
        string options = File.ReadAllText(Path.Combine(root, "UpdateExpress", "InstallationOptionsWindow.cs"));
        string dialog = File.ReadAllText(Path.Combine(root, "UpdateExpress", "AppDialog.cs"));
        string autoClose = File.ReadAllText(Path.Combine(root, "UpdateExpress", "AutoCloseInfoDialog.cs"));
        string theme = File.ReadAllText(Path.Combine(root, "UpdateExpress", "AppTheme.cs"));
        string shell = File.ReadAllText(Path.Combine(root, "UpdateExpress", "ShellChrome.cs"));
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));

        Assert.Contains("WindowStyle = WindowStyle.None", chrome);
        Assert.Contains("AllowsTransparency = cornerRadius > 0", chrome);
        Assert.Contains("CornerRadiusValue = 16", chrome);
        Assert.Contains("CaptionHeight = TitleBarHeight", chrome);
        Assert.Contains("ResizeBorderThickness", chrome);
        Assert.Contains("UseAeroCaptionButtons = false", chrome);
        Assert.Contains("SetIsHitTestVisibleInChrome", chrome);
        Assert.Contains("WindowState.Minimized", chrome);
        Assert.Contains("ToggleMaximize", chrome);
        Assert.Contains("window.Close", chrome);
        Assert.Contains("window.DragMove", chrome);
        Assert.Contains("nameof(Window.Title)", chrome);
        Assert.Contains("TitleBarCenterProperty", chrome);
        Assert.Contains("\"Minimize\"", chrome);
        Assert.Contains("\"Maximize\"", chrome);
        Assert.Contains("\"Close\"", chrome);
        Assert.DoesNotContain("#F7630C", chrome);
        Assert.DoesNotContain("globe", chrome);

        Assert.Contains("RoundedWindowChrome.Apply(this)", wizard);
        Assert.Contains("ShellChrome.ApplyWindow(this)", wizard);
        Assert.Contains("RoundedWindowChrome.Apply(this)", launcher);
        Assert.Contains("RoundedWindowChrome.Apply(this, cornerRadius: 0, titleBarCenter: HeaderProtectionStatus)", main);
        Assert.DoesNotContain("RoundedWindowChrome.Apply(this);", main);
        Assert.Contains("if (!_hosted)", options);
        Assert.Contains("RoundedWindowChrome.Apply(this)", options);
        Assert.Contains("RoundedWindowChrome.SetBody(host, root)", options);
        Assert.Contains("RoundedWindowChrome.SetBody(this, _homeRoot)", launcher);
        Assert.Contains("RoundedWindowChrome.IsApplied(owner)", dialog);
        Assert.Contains("RoundedWindowChrome.Apply(this)", dialog);
        Assert.Contains("RoundedWindowChrome.IsApplied(owner)", autoClose);
        Assert.Contains("RoundedWindowChrome.Apply(this)", autoClose);
        Assert.Contains("ConstrainMaximizedToWorkArea", chrome);
        Assert.Contains("WM_GETMINMAXINFO", chrome);
        Assert.Contains("rcWork", chrome);
        Assert.Contains("MonitorFromWindow", chrome);
        Assert.Contains("PrepareMaximize", chrome);
        Assert.Contains("window.SizeToContent = SizeToContent.Manual", chrome);
        Assert.Contains("RestoreSizeToContent", chrome);
        Assert.Contains("window.SizeToContent = saved", chrome);
        Assert.Contains("KeepInsideWorkArea", shell);
        Assert.Contains("window.Top + height > area.Bottom", shell);
        Assert.Contains("ShellChrome.FitToWorkArea(host)", options);
        Assert.Contains("RoundedWindowChrome.UsesTransparency(window) ? Brushes.Transparent : ShellChrome.Canvas", theme);
        Assert.Contains("WindowCornerRadius = RoundedWindowChrome.CornerRadiusValue", shell);
        Assert.Contains("x:Name=\"HeaderProtectionStatus\" Orientation=\"Horizontal\"", xaml);
        Assert.Contains("x:Name=\"HeaderProtectionStatus\"", xaml);
        Assert.Contains("Visibility=\"Collapsed\"", xaml.Substring(xaml.IndexOf("x:Name=\"HeaderProtectionStatus\"", StringComparison.Ordinal), 220));
        Assert.Contains("centerFrame.Visibility = Visibility.Visible", chrome);
        Assert.DoesNotContain("HeaderProtectionStatus\" Grid.Row=\"1\"", xaml);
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
