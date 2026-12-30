using System.Collections.Generic;
using System.IO;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class SidebarStatusTests
{
    [Fact]
    public void Firewall_icon_is_red_when_any_profile_is_off_and_green_when_all_are_on()
    {
        Assert.Equal(FirewallNavStatus.OnHex, FirewallNavStatus.ColorHex(Profiles(true, true, true)));
        Assert.Equal(FirewallNavStatus.OffHex, FirewallNavStatus.ColorHex(Profiles(false, true, true)));
        Assert.Equal(FirewallNavStatus.OffHex, FirewallNavStatus.ColorHex(Profiles(true, false, true)));
        Assert.Equal(FirewallNavStatus.OffHex, FirewallNavStatus.ColorHex(Profiles(true, true, false)));
        Assert.Equal(FirewallNavStatus.OffHex, FirewallNavStatus.ColorHex(Profiles(false, false, false)));
        Assert.Equal(FirewallNavStatus.UnknownHex, FirewallNavStatus.ColorHex(Profiles(true, true, null)));
        Assert.Equal(FirewallNavStatus.UnknownHex, FirewallNavStatus.ColorHex(new Dictionary<string, bool?>()));
    }

    [Fact]
    public void Left_menu_shows_moved_status_and_the_top_strip_does_not_repeat_it()
    {
        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        string shell = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.Shell.cs"));
        string code = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml.cs"));

        int status = xaml.IndexOf("x:Name=\"NavStatusPanel\"", StringComparison.Ordinal);
        int home = xaml.IndexOf("x:Name=\"NavHomeGroupButton\"", StringComparison.Ordinal);
        int updates = xaml.IndexOf("x:Name=\"NavUpdatesButton\"", StringComparison.Ordinal);
        int maintenance = xaml.IndexOf("x:Name=\"NavMaintenanceButton\"", StringComparison.Ordinal);
        int health = xaml.IndexOf("x:Name=\"HealthSection\"", StringComparison.Ordinal);
        Assert.True(status >= 0 && home > status && updates > home && maintenance > updates);
        Assert.Contains("x:Name=\"NavToolsHeading\"", xaml);
        Assert.True(health > maintenance);

        string menu = xaml.Substring(status, home - status);
        Assert.Contains("x:Name=\"DefenderShield\"", menu);
        Assert.Contains("x:Name=\"NavStatusDefenderName\" Text=\"Microsoft Defender\"", menu);
        Assert.Contains("x:Name=\"DefenderRefreshButton\"", menu);
        Assert.Contains("Click=\"DefenderRefresh_Click\"", menu);
        Assert.Contains("x:Name=\"FirewallStatusIcon\"", menu);
        Assert.Contains("x:Name=\"NavStatusFirewallName\" Text=\"Firewall status\"", menu);
        Assert.DoesNotContain("M3,5 H21 V8.2 H3 Z M3,10.4 H21 V13.6 H3 Z M3,15.8 H21 V19 H3 Z", menu);
        Assert.Contains("M8,12 H44 V36 H8 Z M52,12 H88 V36 H52 Z", menu);
        Assert.Contains("x:Name=\"InternetStatusText\"", menu);
        Assert.Contains("x:Name=\"UpdateServerStatusText\" Text=\"TCP: checking …\"", menu);
        Assert.DoesNotContain("Microsoft TCP", menu);
        Assert.Contains("x:Name=\"WuaStatusText\"", menu);
        Assert.Contains("x:Name=\"ProxyStatusText\"", menu);
        Assert.Contains("TextWrapping=\"WrapWithOverflow\"", menu);
        Assert.Contains("MaxWidth=\"{Binding ActualWidth, ElementName=NavStatusProxyRow}\"", menu);
        Assert.Contains("x:Name=\"HcpStatusText\"", menu);
        Assert.Contains("x:Name=\"UhpStatusText\"", menu);
        Assert.Contains("x:Name=\"InternetLamp\"", menu);
        Assert.Contains("x:Name=\"UpdateServerLamp\"", menu);
        Assert.Contains("x:Name=\"WuaLamp\"", menu);
        Assert.Contains("StackPanel x:Name=\"NavStatusConnectivityRow\" Orientation=\"Vertical\"", menu);
        Assert.Contains("StackPanel x:Name=\"NavStatusProxyRow\" Orientation=\"Vertical\"", menu);
        Assert.DoesNotContain("WrapPanel x:Name=\"NavStatusConnectivityRow\"", menu);
        Assert.DoesNotContain("WrapPanel x:Name=\"NavStatusProxyRow\"", menu);
        Assert.Contains("x:Name=\"NavStatusPanel\" Margin=\"26,0,8,12\"", xaml);
        Assert.Contains("x:Name=\"NavStatusDefenderRow\" LastChildFill=\"True\" Margin=\"0,0,0,4\"", menu);
        Assert.Contains("x:Name=\"NavStatusFirewallRow\" Orientation=\"Horizontal\" Margin=\"0,0,0,4\"", menu);
        Assert.Contains("LineHeight=\"16\"", menu);
        Assert.Contains("new Thickness(26, 0, 8, 12)", shell);
        Assert.DoesNotContain("new Thickness(26, 12, 8, 0)", shell);
        Assert.DoesNotContain("new Thickness(12, 10, 8, 4)", shell);
        Assert.DoesNotContain("new Thickness(12, 4, 8, 0)", shell);
        Assert.Contains("x:Name=\"HcpUhpInfoButton\"", menu);
        Assert.Contains("Click=\"HcpUhpInfo_Click\"", menu);
        Assert.Contains("Style=\"{StaticResource MaintenanceInfoButton}\"", menu);
        Assert.Contains("AutomationProperties.Name=\"What HCP and UHP mean\"", menu);
        Assert.Contains("PaintProxyStatusTooltip", code);
        Assert.Contains("endpoint + \"\\n\" + note", code);
        Assert.DoesNotContain("Click=\"Nav", menu);

        int defender = menu.IndexOf("x:Name=\"NavStatusDefenderRow\"", StringComparison.Ordinal);
        int firewall = menu.IndexOf("x:Name=\"NavStatusFirewallRow\"", StringComparison.Ordinal);
        int connectivity = menu.IndexOf("x:Name=\"NavStatusConnectivityRow\"", StringComparison.Ordinal);
        int proxy = menu.IndexOf("x:Name=\"NavStatusProxyRow\"", StringComparison.Ordinal);
        int internet = menu.IndexOf("x:Name=\"InternetStatusText\"", StringComparison.Ordinal);
        int tcp = menu.IndexOf("x:Name=\"UpdateServerStatusText\"", StringComparison.Ordinal);
        int wua = menu.IndexOf("x:Name=\"WuaStatusText\"", StringComparison.Ordinal);
        int proxyText = menu.IndexOf("x:Name=\"ProxyStatusText\"", StringComparison.Ordinal);
        int hcp = menu.IndexOf("x:Name=\"HcpStatusText\"", StringComparison.Ordinal);
        int uhp = menu.IndexOf("x:Name=\"UhpStatusText\"", StringComparison.Ordinal);
        Assert.True(defender >= 0 && firewall > defender && connectivity > firewall && proxy > connectivity);
        Assert.True(internet > connectivity && tcp > internet && wua > tcp && proxyText > wua && hcp > proxyText && uhp > hcp);

        string strip = xaml.Substring(health);
        int stripEnd = strip.IndexOf("x:Name=\"ResultsSection\"", StringComparison.Ordinal);
        Assert.True(stripEnd > 0);
        strip = strip.Substring(0, stripEnd);
        Assert.DoesNotContain("Windows Update Status – Health Check", strip);
        Assert.DoesNotContain("Windows Update Status – Health Check", xaml);
        Assert.Contains("Visibility=\"Collapsed\"", strip);
        Assert.DoesNotContain("x:Name=\"OsVersionLabel\"", strip);
        Assert.DoesNotContain("x:Name=\"DefenderShield\"", strip);
        Assert.DoesNotContain("x:Name=\"InternetStatusText\"", strip);
        Assert.DoesNotContain("x:Name=\"PrivateLamp\"", strip);
        Assert.DoesNotContain("Microsoft Defender", strip);

        Assert.Contains("ApplyNavStatusCollapsed", shell);
        Assert.Contains("FirewallNavStatus.ColorHex", code);
        Assert.Contains("DefenderRefresh_Click", code);
        Assert.Contains("await RefreshDefenderAsync(); await RefreshFirewallAsync();", code);
        Assert.Contains("Ui(\"TCP: \")", code);
        Assert.DoesNotContain("Microsoft TCP", code);
        Assert.Contains("x:Name=\"NavMenuScroll\" VerticalScrollBarVisibility=\"Hidden\"", xaml);
        Assert.DoesNotContain("x:Name=\"NavMenuScroll\" VerticalScrollBarVisibility=\"Disabled\"", xaml);
        Assert.DoesNotContain("x:Name=\"NavMenuScroll\" VerticalScrollBarVisibility=\"Auto\"", xaml);
        Assert.Contains("NavStatusFirewallName.Visibility", shell);
        string updateHealth = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.UpdateHealth.cs"));
        Assert.Contains("UpdateCompatibility.HardwareContextReady", updateHealth);
        Assert.Contains("Ui(\"HCP: Unknown\")", updateHealth);
        Assert.Contains("RefreshAsync(available, Array.Empty<string>()", updateHealth);
        Assert.DoesNotContain("HCP: Not checked", updateHealth);
        Assert.Contains("UpdateHealthProtectionService.SidebarHeaderStatus(report.HeaderStatus, norwegian)", updateHealth);
        Assert.Contains("UhpStatusText.Text = \"UHP: \" + status", updateHealth);
        Assert.Contains("HcpUhpInfo_Click", updateHealth);
        Assert.Contains("HcpUhpHelp.Body(norwegian)", updateHealth);
        Assert.Contains("HcpUhpHelp.Title(norwegian)", updateHealth);
        Assert.Contains("HcpUhpHelp.AutomationName(norwegian)", updateHealth);
        Assert.DoesNotContain("status = \"Unavailable\"", updateHealth);
        Assert.Equal("Ukjent", UpdateExpress.Services.UpdateHealth.UpdateHealthProtectionService.SidebarHeaderStatus("Ikke tilgjengelig", norwegian: true));
        Assert.Equal("Unknown", UpdateExpress.Services.UpdateHealth.UpdateHealthProtectionService.SidebarHeaderStatus("Ikke tilgjengelig", norwegian: false));
        Assert.Equal("Microsoft Defender", UiStrings.Norwegian["Microsoft Defender"]);
        Assert.Equal("Firewall status", UiStrings.Norwegian["Firewall status"]);
        Assert.Equal("Internett: ", UiStrings.Norwegian["Internet: "]);
        Assert.Equal("Tilkoblet", UiStrings.Norwegian["Connected"]);
        Assert.Equal("TCP: ", UiStrings.Norwegian["TCP: "]);
        Assert.Equal("TCP: sjekker …", UiStrings.Norwegian["TCP: checking …"]);
        Assert.Equal("HCP: Ukjent", UiStrings.Norwegian["HCP: Unknown"]);
        Assert.False(UiStrings.Norwegian.ContainsKey("Microsoft TCP: "));
        Assert.False(UiStrings.Norwegian.ContainsKey("HCP: Not checked"));
        Assert.Equal("Oppdater Defender- og brannmurstatus", UiStrings.Norwegian["Refresh Defender and firewall status"]);
        Assert.Equal("Hva HCP og UHP betyr", UiStrings.Norwegian["What HCP and UHP mean"]);
        Assert.Equal("Mer informasjon", UiStrings.Norwegian["More information"]);
    }

    [Fact]
    public void Left_menu_internet_connected_says_ok_and_proxy_hcp_uhp_each_have_their_own_line()
    {
        Assert.Equal("Internet: OK", SidebarInternetStatus.Line("Connected", "en"));
        Assert.Equal("Internett: OK", SidebarInternetStatus.Line("Connected", "no"));
        Assert.Equal("Internet: TCP failed", SidebarInternetStatus.Line("TCP failed", "en"));
        Assert.Equal("Internett: TCP feilet", SidebarInternetStatus.Line("TCP failed", "no"));
        Assert.Equal("Internet: DNS error", SidebarInternetStatus.Line("DNS error", "en"));
        Assert.Equal("Internet: Error", SidebarInternetStatus.Line("Error", "en"));
        Assert.NotEqual("Internet: Connected", SidebarInternetStatus.Line("Connected", "en"));
        Assert.NotEqual("Internett: Tilkoblet", SidebarInternetStatus.Line("Connected", "no"));
        Assert.Equal("Tilkoblet", UiStrings.Norwegian["Connected"]);

        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        string code = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml.cs"));
        int status = xaml.IndexOf("x:Name=\"NavStatusPanel\"", StringComparison.Ordinal);
        int health = xaml.IndexOf("x:Name=\"HealthSection\"", StringComparison.Ordinal);
        Assert.True(status >= 0 && health > status);
        string menu = xaml.Substring(status, health - status);

        Assert.Contains("<StackPanel x:Name=\"NavStatusProxyRow\" Orientation=\"Vertical\"", menu);
        Assert.DoesNotContain("<WrapPanel x:Name=\"NavStatusProxyRow\">", menu);
        Assert.Contains("x:Name=\"ProxyStatusText\"", menu);
        Assert.Contains("x:Name=\"HcpStatusText\"", menu);
        Assert.Contains("x:Name=\"UhpStatusText\"", menu);
        int proxy = menu.IndexOf("x:Name=\"ProxyStatusText\"", StringComparison.Ordinal);
        int hcp = menu.IndexOf("x:Name=\"HcpStatusText\"", StringComparison.Ordinal);
        int uhp = menu.IndexOf("x:Name=\"UhpStatusText\"", StringComparison.Ordinal);
        int info = menu.IndexOf("x:Name=\"HcpUhpInfoButton\"", StringComparison.Ordinal);
        Assert.True(proxy >= 0 && info > proxy && hcp > info && uhp > hcp);
        Assert.Contains("DockPanel.Dock=\"Right\"", menu);
        Assert.Contains("VerticalAlignment=\"Center\"", menu.Substring(info));
        Assert.Contains("SidebarInternetStatus.Line(internet.Message, _schedule.Language)", code);
        Assert.DoesNotContain("Ui(\"Internet: \")", code);
    }

    [Fact]
    public void Left_menu_hcp_and_uhp_info_explains_both_in_plain_language()
    {
        Assert.Equal("HCP and UHP", HcpUhpHelp.Title(norwegian: false));
        Assert.Equal("HCP og UHP", HcpUhpHelp.Title(norwegian: true));
        Assert.Equal("What HCP and UHP mean", HcpUhpHelp.AutomationName(norwegian: false));
        Assert.Equal("Hva HCP og UHP betyr", HcpUhpHelp.AutomationName(norwegian: true));

        string english = HcpUhpHelp.Body(norwegian: false);
        Assert.Contains("HCP is Hardware Compatibility Protection.", english);
        Assert.Contains("It hides updates that do not match this PC.", english);
        Assert.Contains("The left-menu line is OK when this PC's hardware and OS facts have been read.", english);
        Assert.Contains("Otherwise it shows Unknown.", english);
        Assert.Contains("UHP is Update Health Protection.", english);
        Assert.Contains("It checks Microsoft's known update problems against this PC.", english);
        Assert.Contains("Unknown means the app does not have a current Microsoft issue list", english);
        Assert.Contains("That does not mean there are no known problems.", english);

        string norwegian = HcpUhpHelp.Body(norwegian: true);
        Assert.Contains("HCP er Hardware Compatibility Protection.", norwegian);
        Assert.Contains("Det skjuler oppdateringer som ikke passer denne PC-en.", norwegian);
        Assert.Contains("Linjen i venstremenyen viser OK når maskinvare- og OS-opplysningene for denne PC-en er lest.", norwegian);
        Assert.Contains("Ellers viser den Ukjent.", norwegian);
        Assert.Contains("UHP er Update Health Protection.", norwegian);
        Assert.Contains("Det sjekker Microsofts kjente oppdateringsproblemer mot denne PC-en.", norwegian);
        Assert.Contains("Ukjent betyr at appen ikke har en gjeldende problemliste fra Microsoft", norwegian);
        Assert.Contains("Det betyr ikke at det ikke finnes kjente problemer.", norwegian);
        Assert.NotEqual(english, norwegian);

        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        Assert.Contains("x:Key=\"MaintenanceInfoButton\"", xaml);
        Assert.Contains("Source=\"Assets/InfoIcon.png\"", xaml);
        int infoStyle = xaml.IndexOf("x:Key=\"MaintenanceInfoButton\"", StringComparison.Ordinal);
        int infoImage = xaml.IndexOf("Source=\"Assets/InfoIcon.png\"", infoStyle, StringComparison.Ordinal);
        Assert.True(infoStyle >= 0 && infoImage > infoStyle);
    }

    private static Dictionary<string, bool?> Profiles(bool? privateOn, bool? publicOn, bool? domainOn) =>
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["Private"] = privateOn,
            ["Public"] = publicOn,
            ["Domain"] = domainOn
        };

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
