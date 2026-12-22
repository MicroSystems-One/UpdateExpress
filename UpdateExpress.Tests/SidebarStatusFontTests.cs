using System.IO;
using Xunit;

namespace UpdateExpress.Tests;

public class SidebarStatusFontTests
{
    [Fact]
    public void Defender_and_firewall_status_text_match_left_menu_item_family_size_and_weight()
    {
        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        string navStyle = ShellNavButtonStyle(xaml);

        Assert.Contains("<Setter Property=\"FontFamily\" Value=\"Segoe UI Variable Text, Segoe UI\"/>", navStyle);
        Assert.Contains("<Setter Property=\"FontSize\" Value=\"16\"/>", navStyle);
        Assert.DoesNotContain("FontWeight", navStyle.Substring(0, navStyle.IndexOf("<ControlTemplate", StringComparison.Ordinal)));

        Assert.Contains("x:Name=\"NavThisPcLabel\" Text=\"This PC\" FontSize=\"16\" VerticalAlignment=\"Center\"", xaml);
        Assert.Contains("x:Name=\"NavDriveHealthLabel\" Text=\"Hard disk status\" FontSize=\"16\" VerticalAlignment=\"Center\"", xaml);
        Assert.DoesNotContain("x:Name=\"NavThisPcLabel\" Text=\"This PC\" FontSize=\"16\" FontWeight=", xaml);
        Assert.DoesNotContain("x:Name=\"NavDriveHealthLabel\" Text=\"Hard disk status\" FontSize=\"16\" FontWeight=", xaml);

        const string menuFamily = "FontFamily=\"Segoe UI Variable Text, Segoe UI\"";
        const string menuSize = "FontSize=\"16\"";
        const string menuWeight = "FontWeight=\"Normal\"";
        Assert.Contains($"x:Name=\"NavStatusDefenderName\" Text=\"Microsoft Defender\" {menuFamily} {menuSize} {menuWeight}", xaml);
        Assert.Contains($"x:Name=\"NavStatusFirewallName\" Text=\"Firewall status\" {menuFamily} {menuSize} {menuWeight}", xaml);
        Assert.DoesNotContain("x:Name=\"NavStatusDefenderName\" Text=\"Microsoft Defender\" FontSize=\"14\"", xaml);
        Assert.DoesNotContain("x:Name=\"NavStatusFirewallName\" Text=\"Firewall status\" FontSize=\"14\"", xaml);
        Assert.DoesNotContain("x:Name=\"NavStatusDefenderName\" Text=\"Microsoft Defender\" FontFamily=\"Segoe UI Variable Text, Segoe UI\" FontSize=\"16\" FontWeight=\"SemiBold\"", xaml);
        Assert.DoesNotContain("x:Name=\"NavStatusFirewallName\" Text=\"Firewall status\" FontFamily=\"Segoe UI Variable Text, Segoe UI\" FontSize=\"16\" FontWeight=\"SemiBold\"", xaml);

        // Connectivity lines keep their own compact 13px style and LineHeight 16.
        Assert.Contains("x:Name=\"InternetStatusText\" Text=\"Internet: checking …\" FontSize=\"13\" LineHeight=\"16\"", xaml);
        Assert.Contains("x:Name=\"UpdateServerStatusText\" Text=\"TCP: checking …\" FontSize=\"13\" LineHeight=\"16\"", xaml);
        Assert.Contains("x:Name=\"WuaStatusText\" Text=\"WUA: Not confirmed\" FontSize=\"13\" LineHeight=\"16\"", xaml);
        Assert.Contains("x:Name=\"ProxyStatusText\" Text=\"Proxy: checking …\" FontSize=\"13\" LineHeight=\"16\"", xaml);
        Assert.Contains("x:Name=\"HcpStatusText\" Text=\"HCP: …\" FontSize=\"13\" LineHeight=\"16\"", xaml);
        Assert.Contains("x:Name=\"UhpStatusText\" Text=\"UHP: …\" FontSize=\"13\" LineHeight=\"16\"", xaml);
    }

    private static string ShellNavButtonStyle(string xaml)
    {
        int start = xaml.IndexOf("<Style x:Key=\"ShellNavButton\"", StringComparison.Ordinal);
        Assert.True(start >= 0);
        int end = xaml.IndexOf("</Style>", start, StringComparison.Ordinal);
        Assert.True(end > start);
        return xaml.Substring(start, end - start);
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
