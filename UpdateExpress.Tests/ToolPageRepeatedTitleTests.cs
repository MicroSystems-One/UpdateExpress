using System.IO;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class ToolPageRepeatedTitleTests
{
    [Fact]
    public void Tool_page_headers_drop_repeated_subtitles_and_the_shared_windows_update_line()
    {
        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        string shell = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.Shell.cs"));

        Assert.Contains("x:Name=\"ShellPageTitle\"", xaml);
        Assert.Contains("x:Name=\"ProductOverviewInfo\"", xaml);
        Assert.Contains("x:Name=\"ShellPageSubtitle\"", xaml);
        Assert.Contains("x:Name=\"AppSubtitle\"", xaml);

        Assert.Contains("bool repeatsTitle = string.Equals(subtitle, title, StringComparison.Ordinal);", shell);
        Assert.Contains("ShellPageSubtitle.Visibility = repeatsTitle ? Visibility.Collapsed : Visibility.Visible;", shell);
        Assert.Contains("AppSubtitle.Visibility = updatesPage || IsToolPage(_shellPage) || _shellPage == \"health\"", shell);
        Assert.DoesNotContain("x:Name=\"HealthStatusHeading\"", xaml);

        Assert.Contains("\"yourcomputer\" => \"Live CPU, memory, and free space while this page is open\"", shell);
        Assert.Contains("\"thispc\" => \"PC information\"", shell);
        Assert.Contains("\"overview\" => \"About Update Express vs Windows Update\"", shell);
        Assert.Contains("\"security\" => \"Security Overview\"", shell);
        Assert.Contains("\"internet\" => \"Internet test\"", shell);
        Assert.Contains("\"drives\" => \"Harddrive status\"", shell);
        Assert.Contains("\"cleaner\" => \"System cleaner\"", shell);
        Assert.Contains("\"cleaner\" => \"Scan and clean junk files\"", shell);
        Assert.Contains("\"fixit\" => \"Fix update issues\"", shell);
        Assert.Contains("\"proxy\" => \"Proxy settings\"", shell);
        Assert.Contains("\"settings\" => \"Settings\"", shell);

        Assert.Equal("Din datamaskin", UiStrings.Norwegian["Your computer"]);
        Assert.Equal("Denne PCen", UiStrings.Norwegian["This PC"]);
        Assert.Equal("Live CPU, minne og ledig plass mens siden er åpen",
            UiStrings.Norwegian["Live CPU, memory, and free space while this page is open"]);
        Assert.Equal("PC-informasjon", UiStrings.Norwegian["PC information"]);
        Assert.Equal("Sikkerhetsoversikt", UiStrings.Norwegian["Security Overview"]);
        Assert.Equal("Internett-test", UiStrings.Norwegian["Internet test"]);
        Assert.Equal("Harddisk status", UiStrings.Norwegian["Harddrive status"]);
        Assert.Equal("Systemrens", UiStrings.Norwegian["System cleaner"]);
        Assert.Equal("Søk etter og fjern søppelfiler", UiStrings.Norwegian["Scan and clean junk files"]);
        Assert.Equal("Fiks oppdateringsproblemer", UiStrings.Norwegian["Fix update issues"]);
        Assert.Equal("Proxy-innstillinger", UiStrings.Norwegian["Proxy settings"]);
        Assert.Equal("Innstillinger", UiStrings.Norwegian["Settings"]);
        Assert.Equal("Update Express - oversikt", UiStrings.Norwegian["Update Express - overview"]);
        Assert.Equal("Om Update Express vs Windows Update", UiStrings.Norwegian["About Update Express vs Windows Update"]);
        Assert.Equal("Windows Update-administrasjon · Bakgrunnsovervåking",
            UiStrings.Norwegian["Windows Update Management · Background Monitoring"]);
    }

    [Fact]
    public void Hosted_tool_cards_drop_the_heading_already_shown_in_the_page_header()
    {
        string root = RepoRoot();
        string shell = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.Shell.cs"));
        string pcInfo = File.ReadAllText(Path.Combine(root, "UpdateExpress", "PcInfoView.cs"));
        string pcWindow = File.ReadAllText(Path.Combine(root, "UpdateExpress", "PcInfoWindow.cs"));
        string security = File.ReadAllText(Path.Combine(root, "UpdateExpress", "SecurityOverviewView.xaml.cs"));
        string securityWindow = File.ReadAllText(Path.Combine(root, "UpdateExpress", "SecurityOverviewWindow.cs"));
        string internet = File.ReadAllText(Path.Combine(root, "UpdateExpress", "NetworkInternetView.xaml.cs"));
        string drives = File.ReadAllText(Path.Combine(root, "UpdateExpress", "DriveHealthView.xaml.cs"));
        string fixIt = File.ReadAllText(Path.Combine(root, "UpdateExpress", "FixItView.xaml.cs"));
        string overview = File.ReadAllText(Path.Combine(root, "UpdateExpress", "ProductOverviewView.cs"));
        string overviewWindow = File.ReadAllText(Path.Combine(root, "UpdateExpress", "ProductOverviewWindow.cs"));

        Assert.Contains("hostedInShell: true", shell);
        Assert.Contains("if (!hostedInShell)", pcInfo);
        Assert.Contains("PC information", pcInfo);
        Assert.DoesNotContain("hostedInShell: true", pcWindow);

        Assert.Contains("if (hostedInShell)", security);
        Assert.Contains("TitleText.Visibility = Visibility.Collapsed;", security);
        Assert.Contains("HonestyText.Text = T(Strings.HonestyLine);", security);
        Assert.DoesNotContain("hostedInShell: true", securityWindow);

        Assert.Contains("TitleText.Visibility = Visibility.Collapsed;", internet);
        Assert.Contains("Measures download and upload speed", internet);
        Assert.Contains("Start test", File.ReadAllText(Path.Combine(root, "UpdateExpress", "NetworkInternetView.xaml")));
        Assert.Contains("x:Name=\"InternetTitleActionHost\"", File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml")));
        Assert.Contains("PlaceStartButtonOnTitleLine", internet);
        Assert.Contains("PlaceInternetStartButton", shell);

        Assert.Contains("TitleText.Visibility = Visibility.Collapsed;", drives);
        Assert.Contains("Windows health summary for local disks", drives);
        Assert.Contains("Refresh_Click", File.ReadAllText(Path.Combine(root, "UpdateExpress", "DriveHealthView.xaml")));

        Assert.Contains("TitleText.Visibility = Visibility.Collapsed;", fixIt);
        Assert.Contains("Repair and diagnose stuck Windows Update problems", fixIt);
        Assert.Contains("ProblemPc_Click", File.ReadAllText(Path.Combine(root, "UpdateExpress", "FixItView.xaml")));

        Assert.Contains("if (!hostedInShell)", overview);
        Assert.Contains("Update Express – overview", overview);
        Assert.Contains("Intended use", overview);
        Assert.DoesNotContain("hostedInShell: true", overviewWindow);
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
