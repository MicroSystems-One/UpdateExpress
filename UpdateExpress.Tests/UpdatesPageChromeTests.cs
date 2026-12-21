using System.IO;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class UpdatesPageChromeTests
{
    [Fact]
    public void Status_panel_toggle_names_are_localized()
    {
        Assert.Equal("Utvid oppdaterings- og vedlikeholdsstatus", UiStrings.Norwegian["Expand update and maintenance status"]);
        Assert.Equal("Skjul oppdaterings- og vedlikeholdsstatus", UiStrings.Norwegian["Collapse update and maintenance status"]);
        Assert.Equal("Åpne menyen", UiStrings.Norwegian["Open menu"]);
        Assert.Equal("Lukk menyen", UiStrings.Norwegian["Collapse menu"]);
    }

    [Fact]
    public void Production_updates_page_uses_header_card_status_chevron_and_nav_tab()
    {
        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        string shell = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.Shell.cs"));
        string code = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml.cs"));

        Assert.Contains("x:Name=\"UpdatesHeaderCard\"", xaml);
        Assert.Contains("Style=\"{StaticResource Card}\"", xaml);
        Assert.Contains("x:Name=\"HeaderGrid\"", xaml);
        Assert.Contains("x:Name=\"ShellPageTitle\"", xaml);
        Assert.Contains("x:Name=\"ScanButton\"", xaml);
        Assert.Contains("x:Name=\"UpdateStatusPanel\"", xaml);

        Assert.Contains("x:Name=\"ToolsGearButton\"", xaml);
        Assert.Contains("x:Name=\"ResultsExpander\"", xaml);
        Assert.Contains("<local:ResultsStatusPanel x:Name=\"ResultsStatusPanel\"", xaml);
        Assert.DoesNotContain("ResultsStatusPanel\" Grid.Row=\"1\"", xaml);
        Assert.Contains("x:Name=\"UpdatesGrid\"", xaml);
        Assert.Contains("x:Name=\"AllTab\"", xaml);

        Assert.Contains("x:Key=\"NavDividerTab\"", xaml);
        Assert.Contains("#005FB8", xaml);
        Assert.Contains("x:Name=\"NavToggleButton\"", xaml);
        Assert.DoesNotContain("Text=\"&#xE700;\"", xaml);
        Assert.DoesNotContain("NavToggleGlyph", xaml);

        Assert.Contains("PlaceNavDividerTab", shell);
        Assert.Contains("Collapse update and maintenance status", shell);
        Assert.Contains("Expand update and maintenance status", shell);
        Assert.Contains("resultsVisible", code);
        Assert.DoesNotContain("resultsVisible && ResultsExpander.IsExpanded", code);
    }

    [Fact]
    public void Disclaimer_moves_from_main_footer_to_overview_and_nav_opens_the_same_window()
    {
        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        string shell = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.Shell.cs"));
        string code = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml.cs"));
        string overview = File.ReadAllText(Path.Combine(root, "UpdateExpress", "ProductOverviewWindow.cs"));
        const string disclaimer =
            "Update Express: Defender signatures may auto-update when enabled.";

        Assert.DoesNotContain("FooterSafetyText", xaml);
        Assert.DoesNotContain(disclaimer, xaml);
        Assert.Contains("x:Name=\"BrandSiteLink\"", xaml);
        Assert.Contains("x:Name=\"NavOverviewButton\"", xaml);
        Assert.Contains("x:Name=\"ProductOverviewInfo\"", xaml);
        Assert.Contains("NavOverview_Click", shell);
        Assert.Contains("ShowProductOverview()", code);
        Assert.Contains("ProductOverviewInfo_Click", xaml);
        Assert.Contains(disclaimer, overview);
        Assert.Contains("Width = 1040", overview);
        Assert.Equal("Update Express - oversikt", UiStrings.Norwegian["Update Express - overview"]);
        Assert.Contains("Defender-signaturer kan auto-oppdateres", UiStrings.Norwegian[
            "Update Express: Defender signatures may auto-update when enabled. Critical and general Windows updates download automatically and require confirmation before install. Optional auto-reboot after critical updates / general Windows update is off by default (confirm or outside active hours). Drivers and WinGet applications use the same ask-before-install path when enabled; firmware stays manual."]);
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
