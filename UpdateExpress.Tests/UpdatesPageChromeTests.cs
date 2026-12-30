using System.IO;
using UpdateExpress;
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
        Assert.Contains("x:Name=\"HeaderProtectionStatus\" Orientation=\"Horizontal\"", xaml);
        Assert.Contains("x:Name=\"NavStatusDefenderRow\"", xaml);
        Assert.Contains("x:Name=\"NavStatusFirewallRow\"", xaml);
        Assert.DoesNotContain("HeaderProtectionStatus\" Grid.Row=\"1\"", xaml);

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
        Assert.Contains("private bool _navCollapsed = true;", shell);
        Assert.Contains("x:Name=\"NavColumn\" Width=\"64\"", xaml);
        Assert.Contains("x:Name=\"NavPane\" Grid.Column=\"0\" Padding=\"4,12,4,16\"", xaml);
        Assert.Contains("x:Name=\"NavUpdatesLabel\" Text=\"Updates\" FontSize=\"16\" VerticalAlignment=\"Center\" Visibility=\"Collapsed\"", xaml);
        Assert.Contains("x:Name=\"NavToolsHeading\" Text=\"Tools\" FontSize=\"16\" VerticalAlignment=\"Center\" Visibility=\"Collapsed\"", xaml);
        Assert.Contains("Margin=\"56,20,0,0\"", xaml);
        Assert.Contains("ToolTip=\"Open menu\"", xaml);
        Assert.Contains("NavToggle_Click", xaml);
        Assert.Contains("_navCollapsed = !_navCollapsed;", shell);
        Assert.Contains("Collapse update and maintenance status", shell);
        Assert.Contains("Expand update and maintenance status", shell);
        Assert.Contains("resultsVisible", code);
        Assert.DoesNotContain("resultsVisible && ResultsExpander.IsExpanded", code);

        string panel = File.ReadAllText(Path.Combine(root, "UpdateExpress", "ResultsStatusPanel.xaml.cs"));
        string panelXaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "ResultsStatusPanel.xaml"));
        Assert.Contains("ExplainsProblem", panel);
        Assert.Contains("Key.Enter", panel);
        Assert.Contains("Key.Space", panel);
        Assert.Contains("GotKeyboardFocus", panel);
        Assert.Contains("MouseLeftButtonUp", panel);
        Assert.Contains("TargetType=\"ToolTip\"", panelXaml);
        Assert.Contains("#FFFFFF", panelXaml);
        Assert.Contains("#242424", panelXaml);
        Assert.Contains("UpdateExplanationTip", panel);
        Assert.Contains("#2C2C2C", panel);
        Assert.Contains("#F3F3F3", panel);
        Assert.Contains("PreviewMouseDown", panel);
        Assert.Contains("new Popup", panel);
        Assert.DoesNotContain("tip.IsOpen", panel);
        Assert.DoesNotContain("tip.StaysOpen", panel);
        Assert.DoesNotContain("CloseExplanation(host);\n        host.ToolTip", panel);
    }

    [Fact]
    public void Left_menu_starts_collapsed_as_an_icon_rail()
    {
        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        string shell = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.Shell.cs"));
        string schedule = File.ReadAllText(Path.Combine(root, "UpdateExpress", "Services", "ReminderSchedule.cs"));

        Assert.Contains("private bool _navCollapsed = true;", shell);
        Assert.DoesNotContain("private bool _navCollapsed;", shell);
        Assert.Contains("x:Name=\"NavColumn\" Width=\"64\"", xaml);
        Assert.DoesNotContain("x:Name=\"NavColumn\" Width=\"320\"", xaml);
        Assert.Contains("x:Name=\"NavPane\" Grid.Column=\"0\" Padding=\"4,12,4,16\"", xaml);
        Assert.Contains("Margin=\"56,20,0,0\"", xaml);
        Assert.DoesNotContain("Margin=\"312,20,0,0\"", xaml);
        Assert.Contains("ToolTip=\"Open menu\"", xaml);
        Assert.Contains("AutomationProperties.Name=\"Open menu\"", xaml);
        Assert.Contains("x:Name=\"NavToggleCloseGlyph\"", xaml);
        Assert.Contains("Data=\"M7,2 L3,8 L7,14\" Visibility=\"Collapsed\"", xaml);
        Assert.Contains("x:Name=\"NavToggleOpenGlyph\"", xaml);
        Assert.DoesNotContain("Data=\"M3,2 L7,8 L3,14\" Visibility=\"Collapsed\"", xaml);

        Assert.Contains("NavColumn.Width = new GridLength(_navCollapsed ? 64 : 320);", shell);
        Assert.Contains("_navCollapsed = !_navCollapsed;", shell);
        Assert.Contains("NavToggle_Click", xaml);
        Assert.Contains("button.HorizontalContentAlignment = _navCollapsed", shell);
        Assert.Contains("button.ToolTip = _navCollapsed && !string.IsNullOrWhiteSpace(name) ? name : null;", shell);

        Assert.Contains("x:Name=\"NavHomeGroupButton\"", xaml);
        Assert.Contains("x:Name=\"NavYourComputerButton\"", xaml);
        Assert.Contains("x:Name=\"NavThisPcButton\"", xaml);
        Assert.Contains("x:Name=\"NavSystemCleanerButton\"", xaml);
        Assert.Contains("x:Name=\"NavYourComputerLabel\" Text=\"Your computer\" FontSize=\"16\" VerticalAlignment=\"Center\" Visibility=\"Collapsed\"", xaml);
        Assert.Contains("x:Name=\"NavSystemCleanerLabel\" Text=\"System cleaner\" FontSize=\"16\" VerticalAlignment=\"Center\" TextWrapping=\"Wrap\" MaxWidth=\"210\" Visibility=\"Collapsed\"", xaml);
        Assert.Contains("NavYourComputerButton\" Style=\"{StaticResource ShellNavButton}\" Padding=\"0\" HorizontalContentAlignment=\"Center\"", xaml);
        Assert.Contains("NavSystemCleanerButton\" Style=\"{StaticResource ShellNavButton}\" Padding=\"0\" HorizontalContentAlignment=\"Center\"", xaml);
        Assert.DoesNotContain("x:Name=\"NavProxyButton\"", xaml);
        Assert.Contains("x:Name=\"NavDebloatButton\"", xaml);
        Assert.Contains("x:Name=\"NavSettingsButton\"", xaml);
        Assert.Contains("x:Name=\"NavOverviewButton\"", xaml);
        Assert.Contains("private bool _homeGroupExpanded;", shell);
        Assert.Contains("NavYourComputerLabel", shell);
        Assert.Contains("NavSystemCleanerLabel", shell);
        Assert.DoesNotContain("_navCollapsed", schedule);
    }

    [Fact]
    public void Window_header_shows_the_running_version_and_the_updates_subtitle_does_not()
    {
        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        string code = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml.cs"));

        Assert.Contains("Title=\"Windows Update Express\"", xaml);
        Assert.DoesNotContain("v0.7.2.", xaml);
        Assert.Contains("Title = ProductVersion.WindowTitle;", code);
        Assert.Contains(
            "AppSubtitle.Text = UpdateExpress.Services.AppLanguage.ForLanguage(\"Windows Update Management · Background Monitoring\", _schedule.Language);",
            code);
        Assert.DoesNotContain("+ \" v\" + ProductVersion.Display", code);
        Assert.Equal("Windows Update Express v" + ProductVersion.Display, ProductVersion.WindowTitle);
        Assert.StartsWith("Windows Update Express v", ProductVersion.WindowTitle);
        Assert.EndsWith(ProductVersion.Display, ProductVersion.WindowTitle);
    }

    [Fact]
    public void Filter_tabs_keep_size_and_history_actions_stay_off_the_tab_row()
    {
        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        string code = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml.cs"));

        int style = xaml.IndexOf("x:Key=\"ResultTabButton\"", StringComparison.Ordinal);
        Assert.True(style >= 0);
        string tabStyle = xaml.Substring(style, 900);
        Assert.Contains("FontWeight\" Value=\"Normal\"", tabStyle);
        Assert.Contains("Padding\" Value=\"10,0\"", tabStyle);
        Assert.Contains("#005FB8", tabStyle);
        Assert.Contains("Foreground\" Value=\"White\"", tabStyle);

        int tabs = xaml.IndexOf("x:Name=\"ResultsFilterTabs\"", StringComparison.Ordinal);
        int actions = xaml.IndexOf("x:Name=\"ResultsFilterActions\"", StringComparison.Ordinal);
        int history = xaml.IndexOf("x:Name=\"HistoryTab\"", StringComparison.Ordinal);
        int health = xaml.IndexOf("x:Name=\"UpdateHealthTab\"", StringComparison.Ordinal);
        int install = xaml.IndexOf("x:Name=\"InstallButton\"", StringComparison.Ordinal);
        int pdf = xaml.IndexOf("x:Name=\"HistoryPdfButton\"", StringComparison.Ordinal);
        int reset = xaml.IndexOf("x:Name=\"HistoryResetButton\"", StringComparison.Ordinal);
        int uninstall = xaml.IndexOf("x:Name=\"HistoryUninstallButton\"", StringComparison.Ordinal);
        Assert.True(tabs >= 0 && actions > tabs);
        Assert.True(install >= 0 && install < tabs);
        Assert.InRange(history, tabs, actions);
        Assert.InRange(health, tabs, actions);
        Assert.True(uninstall > actions);
        Assert.True(pdf > uninstall);
        int gear = xaml.IndexOf("x:Name=\"ToolsGearButton\"", StringComparison.Ordinal);
        int summary = xaml.IndexOf("x:Name=\"HealthSummary\"", StringComparison.Ordinal);
        Assert.True(gear >= 0 && summary > gear);
        Assert.InRange(reset, gear, summary);
        Assert.DoesNotContain("x:Name=\"HistoryResetButton\" Content=\"Clear / reset history\"", xaml);
        Assert.Contains("HistoryUninstall_Click", xaml);
        Assert.Contains("_showingHistory = tab == \"history\";", code);
        Assert.Contains("RefreshHistoryUninstallButton();", code);
        Assert.Contains("HistoryUninstallButton.Visibility = _showingHistory ? Visibility.Visible : Visibility.Collapsed", code);
        Assert.Contains("StabilizeFilterTabSizes", code);
    }

    [Fact]
    public void Driver_filters_and_history_reset_live_in_the_gear_menu()
    {
        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        string code = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml.cs"));

        int gear = xaml.IndexOf("x:Name=\"ToolsGearButton\"", StringComparison.Ordinal);
        int summary = xaml.IndexOf("x:Name=\"HealthSummary\"", StringComparison.Ordinal);
        int allDrivers = xaml.IndexOf("x:Name=\"ShowAllDrivers\"", StringComparison.Ordinal);
        int oemDrivers = xaml.IndexOf("x:Name=\"ShowOemDrivers\"", StringComparison.Ordinal);
        int reset = xaml.IndexOf("x:Name=\"HistoryResetButton\"", StringComparison.Ordinal);
        int pme = xaml.IndexOf("Header=\"N-Able PME\" Click=\"PmeControl_Click\"", StringComparison.Ordinal);
        int activity = xaml.IndexOf("Header=\"Activity Log\" Click=\"ActivityLog_Click\"", StringComparison.Ordinal);
        int export = xaml.IndexOf("Header=\"Export Log\" Click=\"ActivityExport_Click\"", StringComparison.Ordinal);

        Assert.True(gear >= 0 && summary > gear);
        Assert.InRange(allDrivers, gear, summary);
        Assert.InRange(oemDrivers, gear, summary);
        Assert.InRange(reset, gear, summary);
        Assert.InRange(pme, gear, summary);
        Assert.InRange(activity, gear, summary);
        Assert.InRange(export, gear, summary);
        Assert.DoesNotContain("CheckBox x:Name=\"ShowAllDrivers\"", xaml);
        Assert.DoesNotContain("CheckBox x:Name=\"ShowOemDrivers\"", xaml);
        Assert.DoesNotContain("Button x:Name=\"HistoryResetButton\"", xaml);
        Assert.Contains("Header=\"All WUA drivers\"", xaml);
        Assert.Contains("Header=\"OEM drivers\"", xaml);
        Assert.Contains("Header=\"Clear / reset history\"", xaml);
        Assert.Contains("IsCheckable=\"True\" IsChecked=\"True\"", xaml);
        Assert.Contains("DriverMode_Changed", xaml);
        Assert.Contains("HistoryReset_Click", xaml);
        Assert.Contains("Header=\"N-Able PME\"", xaml);
        Assert.Contains("Header=\"Activity Log\"", xaml);
        Assert.Contains("Header=\"Export Log\"", xaml);
        Assert.Equal("Alle WUA-drivere", UiStrings.Norwegian["All WUA drivers"]);
        Assert.Equal("OEM-drivere", UiStrings.Norwegian["OEM drivers"]);
        Assert.Equal("Tøm / nullstill historikk", UiStrings.Norwegian["Clear / reset history"]);
        Assert.Contains("HistoryResetButton.Visibility = tab == \"history\" ? Visibility.Visible : Visibility.Collapsed", code);
        Assert.Contains("Clear history so only successful updates stay visible?", code);
        Assert.Contains("bool allDrivers = ShowAllDrivers.IsChecked == true;", code);
        Assert.Contains("bool oemDrivers = ShowOemDrivers.IsChecked == true;", code);
        Assert.Contains("ApplyToolsGearMenuLanguage();", code);
        Assert.Contains("private void ApplyToolsGearMenuLanguage()", code);
        int applyLanguage = code.IndexOf("private void ApplyLanguage()", StringComparison.Ordinal);
        int gearLanguage = code.IndexOf("private void ApplyToolsGearMenuLanguage()", StringComparison.Ordinal);
        int gearClick = code.IndexOf("private void ToolsGear_Click(", StringComparison.Ordinal);
        Assert.True(applyLanguage >= 0 && gearClick > applyLanguage && gearLanguage > gearClick);
        Assert.Contains("ApplyToolsGearMenuLanguage();", code.Substring(applyLanguage, gearClick - applyLanguage));
        Assert.Contains("ApplyToolsGearMenuLanguage();", code.Substring(gearClick, gearLanguage - gearClick));
        Assert.Equal("Aktivitetslogg", UiStrings.Norwegian["Activity Log"]);
        Assert.Equal("Eksporter logg", UiStrings.Norwegian["Export Log"]);
    }

    [Fact]
    public void Disclaimer_moves_from_main_footer_to_overview_and_nav_opens_the_same_page()
    {
        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        string shell = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.Shell.cs"));
        string code = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml.cs"));
        string overviewWindow = File.ReadAllText(Path.Combine(root, "UpdateExpress", "ProductOverviewWindow.cs"));
        string overview = File.ReadAllText(Path.Combine(root, "UpdateExpress", "ProductOverviewView.cs"));
        const string disclaimer =
            "Update Express: Defender signatures may auto-update when enabled.";

        Assert.DoesNotContain("FooterSafetyText", xaml);
        Assert.DoesNotContain(disclaimer, xaml);
        Assert.Contains("x:Name=\"BrandSiteLink\"", xaml);
        Assert.Contains("x:Name=\"NavOverviewButton\"", xaml);
        Assert.Contains("x:Name=\"ProductOverviewInfo\"", xaml);
        Assert.Contains("NavOverview_Click", shell);
        Assert.Contains("ShowShellPage(\"overview\")", shell);
        Assert.Contains("ShowProductOverview()", code);
        Assert.Contains("ProductOverviewInfo_Click", xaml);
        Assert.Contains(disclaimer, overview);
        Assert.Contains("Width = 1040", overviewWindow);
        Assert.Contains("FitOverviewToWorkArea", overviewWindow);
        Assert.Contains("DockPanel.SetDock(close, System.Windows.Controls.Dock.Bottom)", overviewWindow);
        Assert.DoesNotContain("OpenToContent", overviewWindow);
        Assert.Equal("Update Express - oversikt", UiStrings.Norwegian["Update Express - overview"]);
        Assert.Contains("Defender-signaturer kan auto-oppdateres", UiStrings.Norwegian[
            "Update Express: Defender signatures may auto-update when enabled. Critical and general Windows updates download automatically and require confirmation before install. Optional auto-reboot after critical updates / general Windows update is off by default (confirm or outside active hours). Drivers and WinGet applications use the same ask-before-install path when enabled; firmware stays manual."]);
    }

    [Fact]
    public void Overview_lists_shown_abbreviations_in_the_selected_language()
    {
        string root = RepoRoot();
        string overview = File.ReadAllText(Path.Combine(root, "UpdateExpress", "ProductOverviewView.cs"));
        string overviewWindow = File.ReadAllText(Path.Combine(root, "UpdateExpress", "ProductOverviewWindow.cs"));

        Assert.Contains("Abbreviations", overview);
        Assert.Contains("AbbreviationLines", overview);
        Assert.Contains("AbbreviationColumns", overview);
        Assert.Contains("FitOverviewToWorkArea", overviewWindow);
        Assert.Contains("DockPanel.SetDock(close, System.Windows.Controls.Dock.Bottom)", overviewWindow);
        Assert.Equal("Forkortelser", UiStrings.Norwegian["Abbreviations"]);
        Assert.Equal("Korte forklaringer på forkortelser som vises i Update Express.",
            UiStrings.Norwegian["Short meanings of abbreviations shown in Update Express."]);

        string[] required =
        {
            "WUA", "OEM", "Proxy", "WinGet", "HCP", "UHP", "KB", "TCP", "WAN", "MSI", "MSIX"
        };
        foreach (string abbreviation in required)
            Assert.Contains(ProductOverviewView.AbbreviationLines, line => line.StartsWith(abbreviation + " —", StringComparison.Ordinal));

        Assert.DoesNotContain(ProductOverviewView.AbbreviationLines, line => line.StartsWith("ISP", StringComparison.Ordinal));

        foreach (string key in ProductOverviewView.AbbreviationLines)
        {
            Assert.True(UiStrings.Norwegian.ContainsKey(key), key);
            Assert.False(string.IsNullOrWhiteSpace(UiStrings.Norwegian[key]), key);
            Assert.NotEqual(key, UiStrings.Norwegian[key]);
            Assert.StartsWith(key.Split(' ')[0], UiStrings.Norwegian[key], StringComparison.Ordinal);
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
