using System.IO;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class LeftMenuSpacingTests
{
    [Fact]
    public void Left_menu_starts_at_home_and_keeps_status_off_the_sidebar()
    {
        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        string shell = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.Shell.cs"));

        int menuStart = xaml.IndexOf("x:Name=\"NavMenuScroll\"", StringComparison.Ordinal);
        int menuEnd = xaml.IndexOf("</ScrollViewer>", menuStart, StringComparison.Ordinal);
        Assert.True(menuStart >= 0 && menuEnd > menuStart);
        string menu = xaml.Substring(menuStart, menuEnd - menuStart);
        int home = menu.IndexOf("x:Name=\"NavHomeGroupButton\"", StringComparison.Ordinal);
        int updates = xaml.IndexOf("x:Name=\"NavUpdatesButton\"", StringComparison.Ordinal);
        int yourComputer = xaml.IndexOf("x:Name=\"NavYourComputerButton\"", StringComparison.Ordinal);
        int thisPcNav = xaml.IndexOf("x:Name=\"NavThisPcButton\"", StringComparison.Ordinal);
        int healthNav = xaml.IndexOf("x:Name=\"NavHealthButton\"", StringComparison.Ordinal);
        int complete = xaml.IndexOf("x:Name=\"NavCompleteButton\"", StringComparison.Ordinal);
        int maintenance = xaml.IndexOf("x:Name=\"NavMaintenanceButton\"", StringComparison.Ordinal);
        int drives = xaml.IndexOf("x:Name=\"NavDriveHealthButton\"", StringComparison.Ordinal);
        int cleaner = xaml.IndexOf("x:Name=\"NavSystemCleanerButton\"", StringComparison.Ordinal);
        int debloat = xaml.IndexOf("x:Name=\"NavDebloatButton\"", StringComparison.Ordinal);
        int defender = xaml.IndexOf("x:Name=\"NavStatusDefenderName\"", StringComparison.Ordinal);
        int firewall = xaml.IndexOf("x:Name=\"NavStatusFirewallName\"", StringComparison.Ordinal);
        Assert.True(home >= 0);
        Assert.True(yourComputer > home && thisPcNav > yourComputer && healthNav > thisPcNav);
        Assert.True(healthNav > 0 && updates > healthNav && complete > updates && maintenance > complete);
        Assert.True(drives > 0 && cleaner > drives && debloat > cleaner);
        Assert.DoesNotContain("x:Name=\"NavProxyButton\"", xaml);
        Assert.True(defender > maintenance && firewall > defender);
        Assert.DoesNotContain("NavStatusPanel", menu);
        Assert.DoesNotContain("InternetStatusText", menu);
        Assert.DoesNotContain("ProxyStatusText", menu);
        Assert.DoesNotContain("NavStatusDefenderRow", menu);
        Assert.DoesNotContain("NavStatusFirewallRow", menu);
        Assert.DoesNotContain("ApplyNavStatusCollapsed", shell);
        Assert.Contains("x:Name=\"NavMenuScroll\"", xaml);
    }

    [Fact]
    public void Header_status_icons_keep_the_open_menu_icon_columns()
    {
        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        string shell = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.Shell.cs"));
        string panel = File.ReadAllText(Path.Combine(root, "UpdateExpress", "ConnectivityStatusPanel.cs"));

        Assert.Contains("button.Padding = _navCollapsed ? new Thickness(0) : new Thickness(18, 0, 18, 0);", shell);
        Assert.Contains("icon.Margin = collapsed || button.Content is TextBlock ? new Thickness(0) : new Thickness(0, 0, 12, 0);", shell);
        Assert.Contains("<Setter Property=\"Margin\" Value=\"8,0,8,0\"/>", xaml);
        Assert.Contains("icon.Width = 20;", shell);

        Assert.Contains("x:Name=\"NavStatusDefenderIcon\" Width=\"20\" Height=\"20\" Margin=\"0,0,12,0\"", xaml);
        Assert.Contains("x:Name=\"FirewallStatusIconHost\" Width=\"20\" Height=\"20\" Margin=\"0,0,12,0\"", xaml);
        Assert.DoesNotContain("NavStatusDefenderIcon.Margin = open ? new Thickness(0, 0, 12, 0) : new Thickness(0);", shell);
        Assert.DoesNotContain("FirewallStatusIconHost.Margin = open ? new Thickness(0, 0, 12, 0) : new Thickness(0);", shell);
        Assert.DoesNotContain("NavStatusDefenderIcon.Width = open ? 20 : 22;", shell);
        Assert.DoesNotContain("FirewallStatusIconHost.Width = open ? 20 : 22;", shell);

        Assert.Contains("Width = 20", panel);
        Assert.Contains("Height = 16", panel);
        Assert.Contains("Margin = new Thickness(0, 0, 12, 0)", panel);
        Assert.Contains("Width = 9", panel);
        Assert.Contains("Height = 9", panel);
        Assert.Contains("Name = \"InternetLamp\"", panel);
        Assert.Contains("Name = \"UpdateServerLamp\"", panel);
        Assert.Contains("Name = \"WuaLamp\"", panel);
        Assert.Contains("Name = \"NavStatusProxyRow\"", panel);
        Assert.DoesNotContain("x:Name=\"InternetLamp\"", xaml);
        Assert.DoesNotContain("x:Name=\"NavStatusProxyRow\"", xaml);
    }

    [Fact]
    public void Status_lines_and_menu_items_stay_in_both_languages()
    {
        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        string panel = File.ReadAllText(Path.Combine(root, "UpdateExpress", "ConnectivityStatusPanel.cs"));
        int menuStart = xaml.IndexOf("x:Name=\"NavMenuScroll\"", StringComparison.Ordinal);
        int menuEnd = xaml.IndexOf("</ScrollViewer>", menuStart, StringComparison.Ordinal);
        string menu = xaml.Substring(menuStart, menuEnd - menuStart);

        Assert.Contains("x:Name=\"NavUpdatesButton\"", xaml);
        Assert.Contains("x:Name=\"NavHealthButton\"", xaml);
        Assert.Contains("x:Name=\"NavCompleteButton\"", xaml);
        Assert.Contains("x:Name=\"NavMaintenanceButton\"", xaml);
        Assert.Contains("x:Name=\"NavYourComputerButton\"", xaml);
        Assert.Contains("x:Name=\"NavThisPcButton\"", xaml);
        Assert.Contains("x:Name=\"NavSecurityButton\"", xaml);
        Assert.Contains("x:Name=\"NavInternetTestButton\"", xaml);
        Assert.Contains("x:Name=\"NavDriveHealthButton\"", xaml);
        Assert.Contains("x:Name=\"NavSystemCleanerButton\"", xaml);
        Assert.Contains("x:Name=\"NavFixItButton\"", xaml);
        Assert.DoesNotContain("x:Name=\"NavProxyButton\"", xaml);
        Assert.Contains("x:Name=\"NavSettingsButton\"", xaml);
        Assert.Contains("x:Name=\"NavOverviewButton\"", xaml);
        Assert.Contains("x:Name=\"NavDebloatButton\"", xaml);
        Assert.Contains("x:Name=\"NavHomeGroupButton\"", xaml);

        Assert.DoesNotContain("Microsoft Defender", menu);
        Assert.DoesNotContain("Firewall status", menu);
        Assert.Contains("x:Name=\"NavStatusDefenderName\" Text=\"Microsoft Defender\"", xaml);
        Assert.Contains("x:Name=\"NavStatusFirewallName\" Text=\"Firewall status\"", xaml);
        Assert.DoesNotContain("InternetStatusText", menu);
        Assert.Contains("Name = \"InternetStatusText\"", panel);
        Assert.Contains("Line(\"TCP: checking …\")", panel);
        Assert.Contains("Name = \"WuaStatusText\"", panel);
        Assert.Contains("Name = \"ProxyStatusText\"", panel);
        Assert.Contains("Name = \"HcpStatusText\"", panel);
        Assert.Contains("Name = \"UhpStatusText\"", panel);
        Assert.Contains("LineHeight = 16", panel);
        Assert.Contains("Name = \"NavStatusConnectivityRow\"", panel);
        Assert.Contains("Name = \"NavStatusProxyRow\"", panel);

        Assert.Equal("Din datamaskin", UiStrings.Norwegian["Your computer"]);
        Assert.Equal("Denne PCen", UiStrings.Norwegian["This PC"]);
        Assert.Equal("Vedlikehold", UiStrings.Norwegian["Maintenance"]);
        Assert.Equal("Microsoft Defender", UiStrings.Norwegian["Microsoft Defender"]);
        Assert.Equal("Firewall status", UiStrings.Norwegian["Firewall status"]);
        Assert.Equal("Internett: ", UiStrings.Norwegian["Internet: "]);
        Assert.Equal("Tilkoblet", UiStrings.Norwegian["Connected"]);
        Assert.Equal("TCP: ", UiStrings.Norwegian["TCP: "]);
        Assert.Equal("HCP: Ukjent", UiStrings.Norwegian["HCP: Unknown"]);
        Assert.Equal("Ukjent", UpdateExpress.Services.UpdateHealth.UpdateHealthProtectionService.SidebarHeaderStatus("Ikke tilgjengelig", norwegian: true));
        Assert.Equal("Unknown", UpdateExpress.Services.UpdateHealth.UpdateHealthProtectionService.SidebarHeaderStatus("Ikke tilgjengelig", norwegian: false));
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
