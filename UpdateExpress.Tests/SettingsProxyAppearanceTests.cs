using System.IO;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class SettingsProxyAppearanceTests
{
    [Fact]
    public void Settings_and_proxy_pages_use_the_shared_shell_look()
    {
        string root = RepoRoot();
        string settings = File.ReadAllText(Path.Combine(root, "UpdateExpress", "SettingsView.cs"));
        string proxy = File.ReadAllText(Path.Combine(root, "UpdateExpress", "ProxySettingsView.cs"));
        string chrome = File.ReadAllText(Path.Combine(root, "UpdateExpress", "SettingsFormChrome.cs"));
        string shell = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.Shell.cs"));

        Assert.Contains("SettingsFormChrome.ApplyPage(this)", settings);
        Assert.Contains("SettingsFormChrome.PageCard", settings);
        Assert.Contains("SettingsFormChrome.StyleChoice", settings);
        Assert.Contains("SettingsFormChrome.StyleCombo", settings);
        Assert.Contains("SettingsFormChrome.StyleSwitch", settings);
        Assert.Contains("Open log folder", settings);
        Assert.Contains("Verbose logging (also verbose.log)", settings);
        Assert.Contains("SettingsFormChrome.StyleSecondaryButton(_proxySettings", settings);
        Assert.Contains("Name = \"SettingsProxyButton\"", settings);

        Assert.Contains("SettingsFormChrome.ApplyPage(this)", proxy);
        Assert.Contains("SettingsFormChrome.PageCard", proxy);
        Assert.Contains("SettingsFormChrome.StyleChoice", proxy);
        Assert.Contains("SettingsFormChrome.StyleInput", proxy);
        Assert.Contains("SettingsFormChrome.StylePrimaryButton", proxy);
        Assert.Contains("Test connection", proxy);
        Assert.Contains("Save configuration", proxy);
        Assert.DoesNotContain("Brushes.DimGray", proxy);

        Assert.Contains("ShellChrome.BodyFont", chrome);
        Assert.Contains("ShellChrome.Card", chrome);
        Assert.Contains("ShellChrome.Accent", chrome);
        Assert.Contains("#005FB8", chrome);
        Assert.Contains("CornerRadius=\"4\"", chrome);
        Assert.Contains("Height = 27", chrome);
        Assert.Contains("TargetName=\"Label\" Property=\"TextElement.Foreground\" Value=\"#FFFFFF\"", chrome);
        Assert.DoesNotContain("radio.Foreground = ShellChrome.TextPrimary", chrome);

        Assert.Contains("Language, appearance, clock, date format, and install logs", shell);
        Assert.Contains("Connection-test proxy and saved PAC profile", shell);
        Assert.Equal(
            "Språk, utseende, klokke, datoformat og installasjonslogg",
            UiStrings.Norwegian["Language, appearance, clock, date format, and install logs"]);
        Assert.Equal(
            "Proxy for tilkoblingstest og lagret PAC-profil",
            UiStrings.Norwegian["Connection-test proxy and saved PAC profile"]);
    }

    [Fact]
    public void Tool_pages_match_the_header_card_width()
    {
        string root = RepoRoot();
        string header = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        Assert.Contains("x:Name=\"UpdatesHeaderCard\"", header);
        Assert.Contains("Margin=\"0,0,0,8\"", header);

        string thisPc = File.ReadAllText(Path.Combine(root, "UpdateExpress", "PcInfoView.cs"));
        string overview = File.ReadAllText(Path.Combine(root, "UpdateExpress", "ProductOverviewView.cs"));
        string chrome = File.ReadAllText(Path.Combine(root, "UpdateExpress", "SettingsFormChrome.cs"));
        string security = File.ReadAllText(Path.Combine(root, "UpdateExpress", "SecurityOverviewView.xaml"));
        string internet = File.ReadAllText(Path.Combine(root, "UpdateExpress", "NetworkInternetView.xaml"));
        string drives = File.ReadAllText(Path.Combine(root, "UpdateExpress", "DriveHealthView.xaml"));
        string fixIt = File.ReadAllText(Path.Combine(root, "UpdateExpress", "FixItView.xaml"));

        Assert.Contains("Margin = new Thickness(0)", thisPc);
        Assert.DoesNotContain("Margin = new Thickness(12)", thisPc);
        Assert.Contains("Margin = new Thickness(0)", overview);
        Assert.DoesNotContain("Margin = new Thickness(12)", overview);
        Assert.Contains("Margin = new Thickness(0)", chrome);
        Assert.DoesNotContain("Margin = new Thickness(12)", chrome);
        Assert.Contains("<Grid Margin=\"0\">", security);
        Assert.DoesNotContain("<Grid Margin=\"16\">", security);
        Assert.Contains("<DockPanel Margin=\"0\">", internet);
        Assert.DoesNotContain("<DockPanel Margin=\"8\">", internet);
        Assert.Contains("<Border Margin=\"0\" Background=\"White\"", drives);
        Assert.DoesNotContain("<Border Margin=\"14\"", drives);
        Assert.Contains("<Border Margin=\"0\" Background=\"White\"", fixIt);
        Assert.DoesNotContain("<Border Margin=\"16\"", fixIt);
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
