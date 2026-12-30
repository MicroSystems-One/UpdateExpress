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
        int thisPc = xaml.IndexOf("x:Name=\"NavThisPcButton\"", StringComparison.Ordinal);
        int health = xaml.IndexOf("x:Name=\"NavHealthButton\"", StringComparison.Ordinal);
        int updatesGroup = xaml.IndexOf("x:Name=\"NavUpdatesGroupButton\"", StringComparison.Ordinal);
        int updates = xaml.IndexOf("x:Name=\"NavUpdatesButton\"", StringComparison.Ordinal);
        int complete = xaml.IndexOf("x:Name=\"NavCompleteButton\"", StringComparison.Ordinal);
        int protection = xaml.IndexOf("x:Name=\"NavProtectionGroupButton\"", StringComparison.Ordinal);
        int security = xaml.IndexOf("x:Name=\"NavSecurityButton\"", StringComparison.Ordinal);
        int storage = xaml.IndexOf("x:Name=\"NavStorageGroupButton\"", StringComparison.Ordinal);
        int drives = xaml.IndexOf("x:Name=\"NavDriveHealthButton\"", StringComparison.Ordinal);
        int tools = xaml.IndexOf("x:Name=\"NavToolsGroupButton\"", StringComparison.Ordinal);
        int maintenance = xaml.IndexOf("x:Name=\"NavMaintenanceButton\"", StringComparison.Ordinal);
        int internet = xaml.IndexOf("x:Name=\"NavInternetTestButton\"", StringComparison.Ordinal);
        int fixIt = xaml.IndexOf("x:Name=\"NavFixItButton\"", StringComparison.Ordinal);
        int proxy = xaml.IndexOf("x:Name=\"NavProxyButton\"", StringComparison.Ordinal);
        int debloat = xaml.IndexOf("x:Name=\"NavDebloatButton\"", StringComparison.Ordinal);
        int settings = xaml.IndexOf("x:Name=\"NavSettingsButton\"", StringComparison.Ordinal);
        int overview = xaml.IndexOf("x:Name=\"NavOverviewButton\"", StringComparison.Ordinal);

        Assert.True(home >= 0 && thisPc > home && health > thisPc);
        Assert.True(updatesGroup > health && updates > updatesGroup && complete > updates);
        Assert.True(protection > complete && security > protection);
        Assert.True(storage > security && drives > storage);
        Assert.True(tools > drives && maintenance > tools && internet > maintenance && fixIt > internet && proxy > fixIt);
        // Settings and overview are docked at the bottom, so they are declared
        // before the scrolling menu. Visible order is the groups, then Debloat,
        // then Settings and overview at the bottom.
        int bottomDock = xaml.IndexOf("<StackPanel DockPanel.Dock=\"Bottom\" Margin=\"0,12,0,0\">", StringComparison.Ordinal);
        int menuScroll = xaml.IndexOf("x:Name=\"NavMenuScroll\"", StringComparison.Ordinal);
        Assert.True(debloat > proxy);
        Assert.True(bottomDock >= 0 && settings > bottomDock && overview > settings && menuScroll > overview);
        Assert.True(home > menuScroll);

        Assert.Contains("Click=\"NavDebloat_Click\"", xaml);
        Assert.Contains("ShowShellPage(\"debloat\")", shell);
        Assert.Contains("new DebloatView(this)", shell);
        Assert.Contains("#005FB8", xaml);
        Assert.DoesNotContain("Kudu", xaml);
        Assert.DoesNotContain("Privacy Shield", xaml);
        Assert.DoesNotContain("Threat Monitor", xaml);

        Assert.Equal("Hjem", UiStrings.Norwegian["Home"]);
        Assert.Equal("Beskyttelse", UiStrings.Norwegian["Protection"]);
        Assert.Equal("Lagring", UiStrings.Norwegian["Storage"]);
        Assert.Equal("Debloat", UiStrings.Norwegian["Debloat"]);
        Assert.Equal("Søk", UiStrings.Norwegian["Scan"]);
        Assert.Equal("Fjern valgte", UiStrings.Norwegian["Remove selected"]);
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
