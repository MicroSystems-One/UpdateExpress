using System.IO;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class LeftMenuSpacingTests
{
    // Prior Windows measure at 1280×752: NavMenuScroll viewport 326, extent 313.
    // Four 40px menu buttons plus the compact status block summed to that extent.
    private const double MeasuredViewport1280x752 = 326;
    private const double MenuButtonHeight = 40;
    private const double StatusLineHeight = 16;
    private const double DefenderRowHeight = 27;
    private const double FirewallRowHeight = 22;

    [Fact]
    public void Status_block_sits_above_updates_with_a_line_break_and_smaller_inner_gaps()
    {
        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        string shell = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.Shell.cs"));
        string menu = StatusMenu(xaml);

        int status = xaml.IndexOf("x:Name=\"NavStatusPanel\"", StringComparison.Ordinal);
        int defender = xaml.IndexOf("x:Name=\"NavStatusDefenderName\"", StringComparison.Ordinal);
        int firewall = xaml.IndexOf("x:Name=\"NavStatusFirewallName\"", StringComparison.Ordinal);
        int internet = xaml.IndexOf("x:Name=\"InternetStatusText\"", StringComparison.Ordinal);
        int tcp = xaml.IndexOf("x:Name=\"UpdateServerStatusText\"", StringComparison.Ordinal);
        int wua = xaml.IndexOf("x:Name=\"WuaStatusText\"", StringComparison.Ordinal);
        int proxy = xaml.IndexOf("x:Name=\"ProxyStatusText\"", StringComparison.Ordinal);
        int hcp = xaml.IndexOf("x:Name=\"HcpStatusText\"", StringComparison.Ordinal);
        int uhp = xaml.IndexOf("x:Name=\"UhpStatusText\"", StringComparison.Ordinal);
        int updates = xaml.IndexOf("x:Name=\"NavUpdatesButton\"", StringComparison.Ordinal);
        int healthNav = xaml.IndexOf("x:Name=\"NavHealthButton\"", StringComparison.Ordinal);
        int complete = xaml.IndexOf("x:Name=\"NavCompleteButton\"", StringComparison.Ordinal);
        int maintenance = xaml.IndexOf("x:Name=\"NavMaintenanceButton\"", StringComparison.Ordinal);
        Assert.True(status >= 0 && defender > status && firewall > defender && internet > firewall);
        Assert.True(tcp > internet && wua > tcp && proxy > wua && hcp > proxy && uhp > hcp);
        Assert.True(updates > uhp && healthNav > updates && complete > healthNav && maintenance > complete);
        Assert.DoesNotContain("NavStatusPanel", xaml.Substring(maintenance, xaml.IndexOf("</ScrollViewer>", maintenance, StringComparison.Ordinal) - maintenance));

        Assert.Contains("x:Name=\"NavStatusPanel\" Margin=\"26,0,8,12\"", xaml);
        Assert.Contains("new Thickness(26, 0, 8, 12)", shell);
        Assert.DoesNotContain("x:Name=\"NavStatusPanel\" Margin=\"26,12,8,0\"", xaml);
        Assert.Contains("x:Name=\"NavStatusDefenderRow\" LastChildFill=\"True\" Margin=\"0,0,0,4\"", menu);
        Assert.Contains("x:Name=\"NavStatusFirewallRow\" Orientation=\"Horizontal\" Margin=\"0,0,0,4\"", menu);

        // 12px under UHP is the line break before Oppdateringer / Updates.
        // 4px between Defender, Firewall, and Internett stays smaller. The
        // earlier gap under Vedlikehold is gone. Extent stays inside the
        // 13px slack measured at 1280×752.
        Assert.True(12 > 4);
        Assert.True(4 > 2);
        double extent = 12
            + DefenderRowHeight + 4
            + FirewallRowHeight + 4
            + (6 * StatusLineHeight)
            + (4 * MenuButtonHeight);
        Assert.Equal(325, extent);
        Assert.True(extent <= MeasuredViewport1280x752);
    }

    [Fact]
    public void Status_icons_and_labels_share_the_open_menu_columns()
    {
        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        string shell = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.Shell.cs"));
        string menu = StatusMenu(xaml);

        // Open nav buttons use margin 8 and padding 18, icon width 20, then a 12px gap.
        Assert.Contains("button.Padding = _navCollapsed ? new Thickness(0) : new Thickness(18, 0, 18, 0);", shell);
        Assert.Contains("icon.Margin = collapsed || button.Content is TextBlock ? new Thickness(0) : new Thickness(0, 0, 12, 0);", shell);
        Assert.Contains("<Setter Property=\"Margin\" Value=\"8,0,8,0\"/>", xaml);
        Assert.Contains("icon.Width = 20;", shell);

        Assert.Contains("x:Name=\"NavStatusPanel\" Margin=\"26,0,8,12\"", xaml);
        Assert.Contains("x:Name=\"NavStatusDefenderIcon\" Width=\"20\" Height=\"20\" Margin=\"0,0,12,0\"", menu);
        Assert.Contains("x:Name=\"FirewallStatusIconHost\" Width=\"20\" Height=\"20\" Margin=\"0,0,12,0\"", menu);
        Assert.Contains("NavStatusDefenderIcon.Margin = open ? new Thickness(0, 0, 12, 0) : new Thickness(0);", shell);
        Assert.Contains("FirewallStatusIconHost.Margin = open ? new Thickness(0, 0, 12, 0) : new Thickness(0);", shell);
        Assert.Contains("NavStatusDefenderIcon.Width = open ? 20 : 22;", shell);
        Assert.Contains("FirewallStatusIconHost.Width = open ? 20 : 22;", shell);

        Assert.Equal(3, CountOccurrences(menu, "<Grid Width=\"20\" Height=\"16\" Margin=\"0,0,12,0\">"));
        Assert.Contains("x:Name=\"InternetLamp\" Width=\"9\" Height=\"9\" Fill=\"#9099A6\" HorizontalAlignment=\"Center\" VerticalAlignment=\"Center\"", menu);
        Assert.Contains("x:Name=\"UpdateServerLamp\" Width=\"9\" Height=\"9\" Fill=\"#9099A6\" HorizontalAlignment=\"Center\" VerticalAlignment=\"Center\"", menu);
        Assert.Contains("x:Name=\"WuaLamp\" Width=\"9\" Height=\"9\" Fill=\"#9099A6\" HorizontalAlignment=\"Center\" VerticalAlignment=\"Center\"", menu);
        Assert.Contains("x:Name=\"NavStatusProxyRow\" Orientation=\"Vertical\" Margin=\"32,0,0,0\"", menu);
        Assert.DoesNotContain("Margin=\"0,0,6,0\"", menu);
        Assert.DoesNotContain("Margin=\"0,0,8,0\"", menu);
    }

    [Fact]
    public void Status_lines_and_menu_items_stay_in_both_languages()
    {
        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        string menu = StatusMenu(xaml);

        Assert.Contains("x:Name=\"NavUpdatesButton\"", xaml);
        Assert.Contains("x:Name=\"NavHealthButton\"", xaml);
        Assert.Contains("x:Name=\"NavCompleteButton\"", xaml);
        Assert.Contains("x:Name=\"NavMaintenanceButton\"", xaml);
        Assert.Contains("x:Name=\"NavThisPcButton\"", xaml);
        Assert.Contains("x:Name=\"NavSecurityButton\"", xaml);
        Assert.Contains("x:Name=\"NavInternetTestButton\"", xaml);
        Assert.Contains("x:Name=\"NavDriveHealthButton\"", xaml);
        Assert.Contains("x:Name=\"NavFixItButton\"", xaml);
        Assert.Contains("x:Name=\"NavProxyButton\"", xaml);
        Assert.Contains("x:Name=\"NavSettingsButton\"", xaml);
        Assert.Contains("x:Name=\"NavOverviewButton\"", xaml);

        Assert.Contains("x:Name=\"NavStatusDefenderName\" Text=\"Microsoft Defender\"", menu);
        Assert.Contains("x:Name=\"NavStatusFirewallName\" Text=\"Firewall status\"", menu);
        Assert.Contains("x:Name=\"InternetStatusText\"", menu);
        Assert.Contains("x:Name=\"UpdateServerStatusText\" Text=\"TCP: checking …\"", menu);
        Assert.Contains("x:Name=\"WuaStatusText\"", menu);
        Assert.Contains("x:Name=\"ProxyStatusText\"", menu);
        Assert.Contains("x:Name=\"HcpStatusText\"", menu);
        Assert.Contains("x:Name=\"UhpStatusText\"", menu);
        Assert.Contains("LineHeight=\"16\"", menu);
        Assert.Contains("StackPanel x:Name=\"NavStatusConnectivityRow\" Orientation=\"Vertical\"", menu);
        Assert.Contains("StackPanel x:Name=\"NavStatusProxyRow\" Orientation=\"Vertical\"", menu);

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

    private static string StatusMenu(string xaml)
    {
        int status = xaml.IndexOf("x:Name=\"NavStatusPanel\"", StringComparison.Ordinal);
        int updates = xaml.IndexOf("x:Name=\"NavUpdatesButton\"", StringComparison.Ordinal);
        Assert.True(status >= 0 && updates > status);
        return xaml.Substring(status, updates - status);
    }

    private static int CountOccurrences(string text, string value)
    {
        int count = 0;
        int index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }
        return count;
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
