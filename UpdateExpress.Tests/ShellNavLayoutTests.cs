using System.IO;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class ShellNavLayoutTests
{
    [Fact]
    public void Left_menu_groups_existing_pages_and_keeps_every_function()
    {
        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        string shell = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.Shell.cs"));

        int home = xaml.IndexOf("x:Name=\"NavHomeGroupButton\"", StringComparison.Ordinal);
        int yourComputer = xaml.IndexOf("x:Name=\"NavYourComputerButton\"", StringComparison.Ordinal);
        int thisPc = xaml.IndexOf("x:Name=\"NavThisPcButton\"", StringComparison.Ordinal);
        int health = xaml.IndexOf("x:Name=\"NavHealthButton\"", StringComparison.Ordinal);
        int updatesGroup = xaml.IndexOf("x:Name=\"NavUpdatesGroupButton\"", StringComparison.Ordinal);
        int updates = xaml.IndexOf("x:Name=\"NavUpdatesButton\"", StringComparison.Ordinal);
        int complete = xaml.IndexOf("x:Name=\"NavCompleteButton\"", StringComparison.Ordinal);
        int protection = xaml.IndexOf("x:Name=\"NavProtectionGroupButton\"", StringComparison.Ordinal);
        int security = xaml.IndexOf("x:Name=\"NavSecurityButton\"", StringComparison.Ordinal);
        int storage = xaml.IndexOf("x:Name=\"NavStorageGroupButton\"", StringComparison.Ordinal);
        int drives = xaml.IndexOf("x:Name=\"NavDriveHealthButton\"", StringComparison.Ordinal);
        int cleaner = xaml.IndexOf("x:Name=\"NavSystemCleanerButton\"", StringComparison.Ordinal);
        int tools = xaml.IndexOf("x:Name=\"NavToolsGroupButton\"", StringComparison.Ordinal);
        int maintenance = xaml.IndexOf("x:Name=\"NavMaintenanceButton\"", StringComparison.Ordinal);
        int internet = xaml.IndexOf("x:Name=\"NavInternetTestButton\"", StringComparison.Ordinal);
        int fixIt = xaml.IndexOf("x:Name=\"NavFixItButton\"", StringComparison.Ordinal);
        int debloat = xaml.IndexOf("x:Name=\"NavDebloatButton\"", StringComparison.Ordinal);
        int settings = xaml.IndexOf("x:Name=\"NavSettingsButton\"", StringComparison.Ordinal);
        int overview = xaml.IndexOf("x:Name=\"NavOverviewButton\"", StringComparison.Ordinal);

        Assert.True(home >= 0 && yourComputer > home && thisPc > yourComputer && health > thisPc);
        Assert.True(updatesGroup > health && updates > updatesGroup && complete > updates);
        Assert.True(protection > complete && security > protection);
        Assert.True(storage > security && drives > storage && cleaner > drives);
        Assert.True(tools > cleaner && maintenance > tools && internet > maintenance && fixIt > internet);
        Assert.True(debloat > fixIt);
        Assert.DoesNotContain("x:Name=\"NavProxyButton\"", xaml);
        Assert.DoesNotContain("NavProxyLabel", xaml);
        int storageChildren = xaml.IndexOf("x:Name=\"NavStorageGroupChildren\"", StringComparison.Ordinal);
        int toolsGroup = xaml.IndexOf("x:Name=\"NavToolsGroupButton\"", StringComparison.Ordinal);
        Assert.True(storageChildren >= 0 && toolsGroup > storageChildren);
        string storageMenu = xaml.Substring(storageChildren, toolsGroup - storageChildren);
        Assert.Contains("x:Name=\"NavDriveHealthButton\"", storageMenu);
        Assert.Contains("x:Name=\"NavSystemCleanerButton\"", storageMenu);
        Assert.Contains("AutomationProperties.Name=\"System cleaner\"", storageMenu);
        Assert.Contains("Text=\"&#xE75C;\"", storageMenu);
        int homeChildren = xaml.IndexOf("x:Name=\"NavHomeGroupChildren\"", StringComparison.Ordinal);
        int updatesHeader = xaml.IndexOf("x:Name=\"NavUpdatesGroupButton\"", StringComparison.Ordinal);
        Assert.True(homeChildren >= 0 && updatesHeader > homeChildren);
        string homeMenu = xaml.Substring(homeChildren, updatesHeader - homeChildren);
        Assert.Contains("x:Name=\"NavYourComputerButton\"", homeMenu);
        Assert.Contains("x:Name=\"NavThisPcButton\"", homeMenu);
        Assert.DoesNotContain("x:Name=\"NavDebloatButton\"", homeMenu);
        Assert.DoesNotContain("x:Name=\"NavDebloatButton\"", storageMenu);
        // Settings and overview are docked at the bottom, so they are declared
        // before the scrolling menu. Visible order is the groups, then Debloat,
        // then Settings and overview at the bottom.
        int bottomDock = xaml.IndexOf("<StackPanel DockPanel.Dock=\"Bottom\" Margin=\"0,12,0,0\">", StringComparison.Ordinal);
        int menuScroll = xaml.IndexOf("x:Name=\"NavMenuScroll\"", StringComparison.Ordinal);
        Assert.True(debloat > fixIt);
        Assert.True(bottomDock >= 0 && settings > bottomDock && overview > settings && menuScroll > overview);
        Assert.True(home > menuScroll);

        Assert.Contains("Click=\"NavDebloat_Click\"", xaml);
        Assert.Contains("ShowShellPage(\"debloat\")", shell);
        Assert.Contains("new DebloatView(this)", shell);
        Assert.Contains("Click=\"NavSystemCleaner_Click\"", xaml);
        Assert.Contains("ShowShellPage(\"cleaner\")", shell);
        Assert.Contains("new SystemCleanerView(this)", shell);
        Assert.Contains("x:Name=\"NavDebloatButton\"", xaml);
        Assert.Contains("#005FB8", xaml);
        Assert.DoesNotContain("Kudu", xaml);
        Assert.DoesNotContain("Privacy Shield", xaml);
        Assert.DoesNotContain("Threat Monitor", xaml);

        Assert.Equal("Hjem", UiStrings.Norwegian["Home"]);
        Assert.Equal("Din datamaskin", UiStrings.Norwegian["Your computer"]);
        Assert.Equal("Your computer", AppLanguage.ForLanguage("Your computer", "en"));
        Assert.Equal("Beskyttelse", UiStrings.Norwegian["Protection"]);
        Assert.Equal("Lagring", UiStrings.Norwegian["Storage"]);
        Assert.Equal("Debloat", UiStrings.Norwegian["Debloat"]);
        Assert.Equal("Systemrens", UiStrings.Norwegian["System cleaner"]);
        Assert.Equal("Søk etter og fjern søppelfiler", UiStrings.Norwegian["Scan and clean junk files"]);
        Assert.Equal("Søk", UiStrings.Norwegian["Scan"]);
        Assert.Equal("Fjern valgte", UiStrings.Norwegian["Remove selected"]);
    }

    [Fact]
    public void Nav_groups_start_closed_and_only_one_group_opens_at_a_time()
    {
        string root = RepoRoot();
        string shell = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.Shell.cs"));
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));

        Assert.Contains("private bool _homeGroupExpanded;", shell);
        Assert.Contains("private bool _updatesGroupExpanded;", shell);
        Assert.Contains("private bool _protectionGroupExpanded;", shell);
        Assert.Contains("private bool _storageGroupExpanded;", shell);
        Assert.Contains("private bool _toolsGroupExpanded;", shell);
        Assert.DoesNotContain("_homeGroupExpanded = true;", ReadNavGroupDefaults(shell));
        Assert.DoesNotContain("_updatesGroupExpanded = true;", ReadNavGroupDefaults(shell));
        Assert.DoesNotContain("_protectionGroupExpanded = true;", ReadNavGroupDefaults(shell));
        Assert.DoesNotContain("_storageGroupExpanded = true;", ReadNavGroupDefaults(shell));
        Assert.DoesNotContain("_toolsGroupExpanded = true;", ReadNavGroupDefaults(shell));

        Assert.Contains("CloseNavGroups();", shell);
        Assert.Contains("bool opening = !expanded;", shell);
        Assert.Contains("expanded = opening;", shell);
        Assert.Contains("_navGroupOpenedByUser = true;", shell);
        Assert.Contains("if (!_navGroupOpenedByUser) return;", shell);
        Assert.Contains("if (page is \"debloat\" or \"settings\" or \"overview\" or \"proxy\") return;", shell);
        Assert.Contains("if (page is \"yourcomputer\" or \"thispc\" or \"health\") _homeGroupExpanded = true;", shell);
        Assert.Contains("else if (page is \"drives\" or \"cleaner\") _storageGroupExpanded = true;", shell);
        Assert.Contains("else if (page is \"maintenance\" or \"internet\" or \"fixit\") _toolsGroupExpanded = true;", shell);
        Assert.Contains("NavYourComputerButton, NavThisPcButton", shell);
        Assert.Contains("NavDriveHealthButton, NavSystemCleanerButton", shell);
        Assert.DoesNotContain("NavProxyButton", shell);
        Assert.DoesNotContain("NavProxyLabel", shell);

        Assert.Contains("x:Name=\"NavDebloatButton\"", xaml);
        Assert.Contains("x:Name=\"NavSettingsButton\"", xaml);
        Assert.Contains("x:Name=\"NavOverviewButton\"", xaml);
        Assert.Contains("Text=\"&#xE70D;\"", xaml);
    }

    [Fact]
    public void Nav_group_chevrons_share_one_right_aligned_line()
    {
        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        string shell = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.Shell.cs"));

        foreach (string name in new[]
        {
            "NavHomeGroupButton",
            "NavUpdatesGroupButton",
            "NavProtectionGroupButton",
            "NavStorageGroupButton",
            "NavToolsGroupButton"
        })
        {
            int start = xaml.IndexOf("x:Name=\"" + name + "\"", StringComparison.Ordinal);
            Assert.True(start >= 0, name);
            string button = xaml.Substring(start, Math.Min(420, xaml.Length - start));
            Assert.Contains("HorizontalContentAlignment=\"Stretch\"", button);
            Assert.Contains("DockPanel.Dock=\"Right\"", button);
        }

        Assert.Contains("HorizontalAlignment.Stretch", shell);
        Assert.Contains("groupHeader", shell);
        Assert.DoesNotContain("NavDebloatButton\" Style=\"{StaticResource ShellNavButton}\" Padding=\"18,0,18,0\" HorizontalContentAlignment=\"Stretch\"", xaml);
        Assert.DoesNotContain("NavSettingsButton\" Style=\"{StaticResource ShellNavButton}\" Padding=\"18,0,18,0\" HorizontalContentAlignment=\"Stretch\"", xaml);
        Assert.DoesNotContain("NavOverviewButton\" Style=\"{StaticResource ShellNavButton}\" Padding=\"18,0,18,0\" HorizontalContentAlignment=\"Stretch\"", xaml);
    }

    private static string ReadNavGroupDefaults(string shell)
    {
        int start = shell.IndexOf("private bool _homeGroupExpanded", StringComparison.Ordinal);
        int end = shell.IndexOf("private bool _navGroupOpenedByUser", StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start);
        return shell.Substring(start, end - start);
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
