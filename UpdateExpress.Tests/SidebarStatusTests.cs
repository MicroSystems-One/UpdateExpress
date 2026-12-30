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
    public void Left_menu_has_no_status_block_and_header_and_settings_keep_the_moved_status()
    {
        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        string shell = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.Shell.cs"));
        string code = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml.cs"));
        string settings = File.ReadAllText(Path.Combine(root, "UpdateExpress", "SettingsView.cs"));
        string panel = File.ReadAllText(Path.Combine(root, "UpdateExpress", "ConnectivityStatusPanel.cs"));
        string updateHealth = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.UpdateHealth.cs"));

        int menuStart = xaml.IndexOf("x:Name=\"NavMenuScroll\"", StringComparison.Ordinal);
        int menuEnd = xaml.IndexOf("</ScrollViewer>", menuStart, StringComparison.Ordinal);
        Assert.True(menuStart >= 0 && menuEnd > menuStart);
        string menu = xaml.Substring(menuStart, menuEnd - menuStart);
        int home = xaml.IndexOf("x:Name=\"NavHomeGroupButton\"", StringComparison.Ordinal);
        int updates = xaml.IndexOf("x:Name=\"NavUpdatesButton\"", StringComparison.Ordinal);
        int maintenance = xaml.IndexOf("x:Name=\"NavMaintenanceButton\"", StringComparison.Ordinal);
        int health = xaml.IndexOf("x:Name=\"HealthSection\"", StringComparison.Ordinal);
        Assert.True(home >= 0 && updates > home && maintenance > updates);
        Assert.Contains("x:Name=\"NavToolsHeading\"", xaml);
        Assert.True(health > maintenance);

        Assert.DoesNotContain("x:Name=\"NavStatusPanel\"", xaml);
        Assert.DoesNotContain("x:Name=\"NavStatusDefenderName\"", menu);
        Assert.DoesNotContain("x:Name=\"NavStatusFirewallName\"", menu);
        Assert.DoesNotContain("Microsoft Defender", menu);
        Assert.DoesNotContain("Firewall status", menu);
        Assert.DoesNotContain("InternetStatusText", menu);
        Assert.DoesNotContain("UpdateServerStatusText", menu);
        Assert.DoesNotContain("WuaStatusText", menu);
        Assert.DoesNotContain("ProxyStatusText", menu);
        Assert.DoesNotContain("HcpStatusText", menu);
        Assert.DoesNotContain("UhpStatusText", menu);
        Assert.DoesNotContain("InternetLamp", menu);
        Assert.DoesNotContain("UpdateServerLamp", menu);
        Assert.DoesNotContain("WuaLamp", menu);
        Assert.DoesNotContain("HcpUhpInfoButton", menu);
        Assert.DoesNotContain("Microsoft TCP", menu);
        Assert.DoesNotContain("Click=\"Nav", menu.Substring(0, Math.Min(80, menu.Length)));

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

        Assert.DoesNotContain("ApplyNavStatusCollapsed", shell);
        Assert.Contains("FirewallNavStatus.ColorHex", code);
        Assert.Contains("DefenderRefresh_Click", code);
        Assert.Contains("await RefreshDefenderAsync(); await RefreshFirewallAsync();", code);
        Assert.DoesNotContain("Microsoft TCP", code);
        Assert.Contains("x:Name=\"NavMenuScroll\" VerticalScrollBarVisibility=\"Hidden\"", xaml);
        Assert.DoesNotContain("x:Name=\"NavMenuScroll\" VerticalScrollBarVisibility=\"Disabled\"", xaml);
        Assert.DoesNotContain("x:Name=\"NavMenuScroll\" VerticalScrollBarVisibility=\"Auto\"", xaml);
        Assert.DoesNotContain("NavStatusFirewallName.Visibility", shell);
        Assert.DoesNotContain("NavStatusDefenderName.Visibility", shell);

        Assert.Contains("ConnectivityStatusPanel.PublishConnectivity", code);
        Assert.Contains("ConnectivityStatusPanel.ApplyLanguageToLive", code);
        Assert.Contains("ConnectivityStatusPanel.PublishHealth", updateHealth);
        Assert.Contains("RefreshAsync(available, Array.Empty<string>()", updateHealth);
        Assert.DoesNotContain("HCP: Not checked", updateHealth);
        Assert.DoesNotContain("status = \"Unavailable\"", updateHealth);

        Assert.Contains("ConnectivityStatusPanel _connectivityStatus = new()", settings);
        Assert.Contains("_connectivityStatus", settings);
        Assert.Contains("hostedInShell", settings);
        Assert.Contains("Name = \"SettingsConnectivityStatus\"", panel);
        Assert.Contains("Name = \"InternetStatusText\"", panel);
        Assert.Contains("Line(\"TCP: checking …\")", panel);
        Assert.Contains("Name = \"WuaStatusText\"", panel);
        Assert.Contains("Name = \"ProxyStatusText\"", panel);
        Assert.Contains("Name = \"HcpStatusText\"", panel);
        Assert.Contains("Name = \"UhpStatusText\"", panel);
        Assert.Contains("Name = \"InternetLamp\"", panel);
        Assert.Contains("Name = \"UpdateServerLamp\"", panel);
        Assert.Contains("Name = \"WuaLamp\"", panel);
        Assert.Contains("Name = \"NavStatusConnectivityRow\"", panel);
        Assert.Contains("Name = \"NavStatusProxyRow\"", panel);
        Assert.Contains("Name = \"HcpUhpInfoButton\"", panel);
        Assert.Contains("What HCP and UHP mean", panel);
        Assert.Contains("Assets/InfoIcon.png", panel);
        Assert.Contains("SidebarInternetStatus.Line(internet.Message, _language)", panel);
        Assert.Contains("AppLanguage.ForLanguage(\"TCP: \", _language)", panel);
        Assert.DoesNotContain("Microsoft TCP", panel);
        Assert.Contains("Proxy configuration from .NET. DNS/TCP/ICMP probes use direct connections and do not test the proxy. Windows Update may use WinHTTP or other proxy settings.", panel);
        Assert.Contains("endpoint + \"\\n\" + note", panel);
        Assert.Contains("UpdateCompatibility.HardwareContextReady", panel);
        Assert.Contains("HCP: Unknown", panel);
        Assert.Contains("UpdateHealthProtectionService.SidebarHeaderStatus(_health.HeaderStatus, norwegian)", panel);
        Assert.Contains("_uhpText.Text = \"UHP: \" + status", panel);
        Assert.Contains("HcpUhpHelp.Body(norwegian)", panel);
        Assert.Contains("HcpUhpHelp.Title(norwegian)", panel);
        Assert.Contains("HcpUhpHelp.AutomationName(norwegian)", panel);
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

        int header = xaml.IndexOf("x:Name=\"HeaderGrid\"", StringComparison.Ordinal);
        int protection = xaml.IndexOf("x:Name=\"HeaderProtectionStatus\"", StringComparison.Ordinal);
        int title = xaml.IndexOf("x:Name=\"ShellPageTitle\"", StringComparison.Ordinal);
        int osLine = xaml.IndexOf("x:Name=\"OperatingSystemTitleLine\"", StringComparison.Ordinal);
        int scan = xaml.IndexOf("x:Name=\"ScanButton\"", StringComparison.Ordinal);
        int healthStrip = xaml.IndexOf("x:Name=\"HealthSection\"", StringComparison.Ordinal);
        Assert.True(header >= 0 && title > header && osLine > title && scan > osLine && healthStrip > scan);
        Assert.True(protection > healthStrip);
        string headerBlock = xaml.Substring(header, healthStrip - header);
        Assert.DoesNotContain("x:Name=\"HeaderProtectionStatus\"", headerBlock);
        Assert.DoesNotContain("x:Name=\"DefenderShield\"", headerBlock);

        // Slice through HeaderProtectionStatus closing tag (LF or CRLF agnostic).
        int windowEnd = xaml.IndexOf("</Window>", protection, StringComparison.Ordinal);
        Assert.True(windowEnd > protection);
        int shellRootClose = xaml.LastIndexOf("</Grid>", windowEnd, StringComparison.Ordinal);
        Assert.True(shellRootClose > protection);
        int protectionClose = xaml.LastIndexOf("</StackPanel>", shellRootClose, StringComparison.Ordinal);
        Assert.True(protectionClose > protection);
        int protectionEnd = protectionClose + "</StackPanel>".Length;
        string protectionBlock = xaml.Substring(protection, protectionEnd - protection);
        Assert.Contains("x:Name=\"HeaderProtectionStatus\" Orientation=\"Horizontal\"", protectionBlock);
        Assert.Contains("Visibility=\"Collapsed\"", protectionBlock);
        Assert.Contains("x:Name=\"DefenderShield\"", protectionBlock);
        Assert.Contains("x:Name=\"NavStatusDefenderName\" Text=\"Microsoft Defender\"", protectionBlock);
        Assert.Contains("x:Name=\"DefenderRefreshButton\"", protectionBlock);
        Assert.Contains("Click=\"DefenderRefresh_Click\"", protectionBlock);
        Assert.Contains("Stroke=\"#005FB8\"", protectionBlock);
        Assert.Contains("Fill=\"#005FB8\"", protectionBlock);
        Assert.Contains("x:Name=\"FirewallStatusIcon\"", protectionBlock);
        Assert.Contains("x:Name=\"NavStatusFirewallName\" Text=\"Firewall status\"", protectionBlock);
        Assert.Contains("M8,12 H44 V36 H8 Z M52,12 H88 V36 H52 Z", protectionBlock);
        Assert.Contains("ToolTip=\"Antivirus protection status\"", protectionBlock);
        Assert.Contains("ToolTip=\"Windows Defender Firewall profiles\"", protectionBlock);
        Assert.Contains("ToolTip=\"Refresh Defender and firewall status\"", protectionBlock);
        int defender = protectionBlock.IndexOf("x:Name=\"NavStatusDefenderRow\"", StringComparison.Ordinal);
        int firewall = protectionBlock.IndexOf("x:Name=\"NavStatusFirewallRow\"", StringComparison.Ordinal);
        int refresh = protectionBlock.IndexOf("x:Name=\"DefenderRefreshButton\"", StringComparison.Ordinal);
        Assert.True(defender >= 0 && refresh > defender && firewall > refresh);
        Assert.DoesNotContain("InternetStatusText", protectionBlock);
        Assert.DoesNotContain("ProxyStatusText", protectionBlock);
        Assert.DoesNotContain("HcpStatusText", protectionBlock);
        Assert.DoesNotContain("UhpStatusText", protectionBlock);

        string main = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml.cs"));
        Assert.Contains("RoundedWindowChrome.Apply(this, cornerRadius: 0, titleBarCenter: HeaderProtectionStatus)", main);
    }

    [Fact]
    public void Settings_internet_connected_says_ok_and_proxy_hcp_uhp_each_have_their_own_line()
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
        string panel = File.ReadAllText(Path.Combine(root, "UpdateExpress", "ConnectivityStatusPanel.cs"));
        string settings = File.ReadAllText(Path.Combine(root, "UpdateExpress", "SettingsView.cs"));
        Assert.DoesNotContain("x:Name=\"NavStatusPanel\"", xaml);
        Assert.DoesNotContain("x:Name=\"ProxyStatusText\"", xaml);
        Assert.Contains("_connectivityStatus", settings);
        Assert.Contains("Name = \"NavStatusProxyRow\"", panel);
        Assert.Contains("Name = \"ProxyStatusText\"", panel);
        Assert.Contains("Name = \"HcpStatusText\"", panel);
        Assert.Contains("Name = \"UhpStatusText\"", panel);
        int proxy = panel.IndexOf("Name = \"ProxyStatusText\"", StringComparison.Ordinal);
        int info = panel.IndexOf("Name = \"HcpUhpInfoButton\"", StringComparison.Ordinal);
        int hcp = panel.IndexOf("Name = \"HcpStatusText\"", StringComparison.Ordinal);
        int uhp = panel.IndexOf("Name = \"UhpStatusText\"", StringComparison.Ordinal);
        Assert.True(proxy >= 0 && info > 0 && hcp > 0 && uhp > hcp);
        Assert.Contains("DockPanel.SetDock(_info, Dock.Right)", panel);
        Assert.Contains("VerticalAlignment = VerticalAlignment.Center", panel);
        Assert.Contains("SidebarInternetStatus.Line(internet.Message, _language)", panel);
        Assert.DoesNotContain("Ui(\"Internet: \")", panel);
    }

    [Fact]
    public void Settings_hcp_and_uhp_info_explains_both_in_plain_language()
    {
        Assert.Equal("HCP and UHP", HcpUhpHelp.Title(norwegian: false));
        Assert.Equal("HCP og UHP", HcpUhpHelp.Title(norwegian: true));
        Assert.Equal("What HCP and UHP mean", HcpUhpHelp.AutomationName(norwegian: false));
        Assert.Equal("Hva HCP og UHP betyr", HcpUhpHelp.AutomationName(norwegian: true));

        string english = HcpUhpHelp.Body(norwegian: false);
        Assert.Contains("HCP is Hardware Compatibility Protection.", english);
        Assert.Contains("It hides updates that do not match this PC.", english);
        Assert.Contains("The Settings line is OK when this PC's hardware and OS facts have been read.", english);
        Assert.Contains("Otherwise it shows Unknown.", english);
        Assert.Contains("UHP is Update Health Protection.", english);
        Assert.Contains("It checks Microsoft's known update problems against this PC.", english);
        Assert.Contains("Unknown means the app does not have a current Microsoft issue list", english);
        Assert.Contains("That does not mean there are no known problems.", english);

        string norwegian = HcpUhpHelp.Body(norwegian: true);
        Assert.Contains("HCP er Hardware Compatibility Protection.", norwegian);
        Assert.Contains("Det skjuler oppdateringer som ikke passer denne PC-en.", norwegian);
        Assert.Contains("Linjen under Innstillinger viser OK når maskinvare- og OS-opplysningene for denne PC-en er lest.", norwegian);
        Assert.Contains("Ellers viser den Ukjent.", norwegian);
        Assert.Contains("UHP er Update Health Protection.", norwegian);
        Assert.Contains("Det sjekker Microsofts kjente oppdateringsproblemer mot denne PC-en.", norwegian);
        Assert.Contains("Ukjent betyr at appen ikke har en gjeldende problemliste fra Microsoft", norwegian);
        Assert.Contains("Det betyr ikke at det ikke finnes kjente problemer.", norwegian);
        Assert.NotEqual(english, norwegian);

        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        string panel = File.ReadAllText(Path.Combine(root, "UpdateExpress", "ConnectivityStatusPanel.cs"));
        Assert.Contains("x:Key=\"MaintenanceInfoButton\"", xaml);
        Assert.Contains("Source=\"Assets/InfoIcon.png\"", xaml);
        int infoStyle = xaml.IndexOf("x:Key=\"MaintenanceInfoButton\"", StringComparison.Ordinal);
        int infoImage = xaml.IndexOf("Source=\"Assets/InfoIcon.png\"", infoStyle, StringComparison.Ordinal);
        Assert.True(infoStyle >= 0 && infoImage > infoStyle);
        Assert.Contains("Assets/InfoIcon.png", panel);
        Assert.Contains("Name = \"HcpUhpInfoButton\"", panel);
        Assert.DoesNotContain("HcpUhpInfo_Click", xaml);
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
