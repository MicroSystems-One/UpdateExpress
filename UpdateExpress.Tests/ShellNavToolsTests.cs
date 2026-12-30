using System.IO;
using Xunit;

namespace UpdateExpress.Tests;

public class ShellNavToolsTests
{
    [Fact]
    public void Left_menu_tools_open_in_the_main_window_right_pane()
    {
        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        string shell = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.Shell.cs"));
        string code = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml.cs"));

        Assert.Contains("x:Name=\"ToolPageHost\"", xaml);
        Assert.Contains("Click=\"NavYourComputer_Click\"", xaml);
        Assert.Contains("Click=\"NavThisPc_Click\"", xaml);
        Assert.Contains("Click=\"NavSecurity_Click\"", xaml);
        Assert.Contains("Click=\"NavInternetTest_Click\"", xaml);
        Assert.Contains("Click=\"NavDriveHealth_Click\"", xaml);
        Assert.Contains("Click=\"NavSystemCleaner_Click\"", xaml);
        Assert.Contains("Click=\"NavFixIt_Click\"", xaml);
        Assert.DoesNotContain("Click=\"NavProxy_Click\"", xaml);
        Assert.Contains("Click=\"NavSettings_Click\"", xaml);
        Assert.Contains("Click=\"NavOverview_Click\"", xaml);
        Assert.Contains("Click=\"NavDebloat_Click\"", xaml);

        Assert.Contains("ShowShellPage(\"yourcomputer\")", shell);
        Assert.Contains("ShowShellPage(\"thispc\")", shell);
        Assert.Contains("ShowShellPage(\"security\")", shell);
        Assert.Contains("ShowShellPage(\"internet\")", shell);
        Assert.Contains("ShowShellPage(\"drives\")", shell);
        Assert.Contains("ShowShellPage(\"cleaner\")", shell);
        Assert.Contains("ShowShellPage(\"fixit\")", shell);
        Assert.Contains("ShowShellPage(\"settings\")", shell);
        Assert.Contains("ShowShellPage(\"overview\")", shell);
        Assert.Contains("ShowShellPage(\"debloat\")", shell);
        Assert.Contains("ToolPageHost.Content = CreateToolPage(_shellPage)", shell);
        Assert.Contains("new YourComputerView(", shell);
        Assert.Contains("new PcInfoView(", shell);
        Assert.Contains("new SecurityOverviewView(", shell);
        Assert.Contains("new NetworkInternetView(this)", shell);
        Assert.Contains("new DriveHealthView(this)", shell);
        Assert.Contains("new SystemCleanerView(this)", shell);
        Assert.Contains("new FixItView(this)", shell);
        Assert.Contains("new ProxySettingsView()", shell);
        Assert.Contains("new SettingsView(hostedInShell: true)", shell);
        Assert.Contains("new ProductOverviewView(", shell);
        Assert.Contains("new DebloatView(this)", shell);

        Assert.DoesNotContain("new PcInfoWindow(", code);
        Assert.DoesNotContain("new SecurityOverviewWindow(", code);
        Assert.DoesNotContain("new NetworkInternetWindow(", code);
        Assert.DoesNotContain("new DriveHealthWindow(", code);
        Assert.DoesNotContain("new FixItWindow(", code);
        Assert.DoesNotContain("new ProxySettingsWindow", code);
        Assert.Contains("ShowProxySettings() => ShowShellPage(\"proxy\")", code);
        Assert.Contains("ShowSettings() => ShowShellPage(\"settings\")", code);
        Assert.DoesNotContain(".ShowDialog()", ExtractShowProductOverview(code));
    }

    [Fact]
    public void Left_menu_drops_proxy_and_settings_opens_the_proxy_page()
    {
        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        string shell = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.Shell.cs"));
        string settings = File.ReadAllText(Path.Combine(root, "UpdateExpress", "SettingsView.cs"));
        string code = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml.cs"));

        int toolsChildren = xaml.IndexOf("x:Name=\"NavToolsGroupChildren\"", StringComparison.Ordinal);
        int debloat = xaml.IndexOf("x:Name=\"NavDebloatButton\"", StringComparison.Ordinal);
        Assert.True(toolsChildren >= 0 && debloat > toolsChildren);
        string tools = xaml.Substring(toolsChildren, debloat - toolsChildren);
        Assert.Contains("x:Name=\"NavMaintenanceButton\"", tools);
        Assert.Contains("x:Name=\"NavInternetTestButton\"", tools);
        Assert.Contains("x:Name=\"NavFixItButton\"", tools);
        Assert.DoesNotContain("x:Name=\"NavProxyButton\"", xaml);
        Assert.DoesNotContain("NavProxyButton", shell);
        Assert.DoesNotContain("Proxy settings", tools);

        Assert.Contains("Name = \"SettingsProxyButton\"", settings);
        Assert.Contains("ForLanguage(\"Proxy settings\"", settings);
        Assert.Contains("_proxySettings.Click += (_, _) => OpenProxySettings();", settings);
        Assert.DoesNotContain("OpenProxySettings() { Apply(save: true)", settings);
        string openProxy = settings.Substring(settings.IndexOf("private void OpenProxySettings()", StringComparison.Ordinal));
        Assert.Contains("if (ProxySettingsRequested is not null)", openProxy);
        Assert.Contains("ProxySettingsRequested.Invoke();", openProxy);
        Assert.DoesNotContain("Apply(save: true)", openProxy);
        Assert.DoesNotContain("_schedule.Save()", openProxy);

        Assert.Contains("_settingsView.ProxySettingsRequested += ShowProxySettings;", shell);
        Assert.Contains("ShowProxySettings() => ShowShellPage(\"proxy\")", code);
        Assert.Contains("case \"proxy\":", shell);
        Assert.Contains("new ProxySettingsView()", shell);
        Assert.Contains("\"proxy\" => \"Proxy settings\"", shell);
        Assert.Contains("ApplyNavSelection(NavSettingsButton, _shellPage is \"settings\" or \"proxy\");", shell);
        Assert.DoesNotContain("ApplyNavSelection(NavProxyButton", shell);
        Assert.Contains("Proxy settings are on this page", settings);
        Assert.DoesNotContain("Proxy is in the left menu", settings);
        Assert.Equal("Proxy-innstillinger", UpdateExpress.Services.UiStrings.Norwegian["Proxy settings"]);
        Assert.Equal(
            "Påminnelser og Windows-automatisering endres andre steder. Proxy-innstillinger ligger på denne siden. Påminnelser og automatisering ligger i hovedvinduet.",
            UpdateExpress.Services.UiStrings.Norwegian["Reminders and Windows automation stay elsewhere. Proxy settings are on this page. Reminders and automation are in the main window."]);
    }

    [Fact]
    public void Hosted_tool_views_keep_their_actions()
    {
        string root = RepoRoot();
        string fixIt = File.ReadAllText(Path.Combine(root, "UpdateExpress", "FixItView.xaml"));
        string internet = File.ReadAllText(Path.Combine(root, "UpdateExpress", "NetworkInternetView.xaml"));
        string drives = File.ReadAllText(Path.Combine(root, "UpdateExpress", "DriveHealthView.xaml"));
        string proxy = File.ReadAllText(Path.Combine(root, "UpdateExpress", "ProxySettingsView.cs"));
        string settings = File.ReadAllText(Path.Combine(root, "UpdateExpress", "SettingsView.cs"));

        Assert.Contains("ProblemPc_Click", fixIt);
        Assert.Contains("WindowsUpdateFix_Click", fixIt);
        Assert.Contains("Start_Click", internet);
        Assert.Contains("Refresh_Click", drives);
        Assert.Contains("Test connection", proxy);
        Assert.Contains("Save configuration", proxy);
        Assert.Contains("Open log folder", settings);
        Assert.Contains("hostedInShell", settings);
        Assert.Contains("ConnectivityStatusPanel _connectivityStatus = new()", settings);
    }

    [Fact]
    public void Fix_it_history_opens_the_updates_page_and_hosted_pages_keep_their_own_text()
    {
        string root = RepoRoot();
        string code = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml.cs"));
        string fixIt = File.ReadAllText(Path.Combine(root, "UpdateExpress", "FixItView.xaml"));

        int history = code.IndexOf("internal void FixItHistory()", StringComparison.Ordinal);
        Assert.True(history >= 0);
        string method = code.Substring(history, Math.Min(520, code.Length - history));
        Assert.Contains("ShowShellPage(\"updates\")", method);
        Assert.Contains("SetTab(\"history\")", method);
        Assert.Contains("LoadAsync(WindowsUpdateReader.HistoryForDisplay)", method);
        Assert.Contains("Show Windows Update installation history in the main window", fixIt);

        int translate = code.IndexOf("void Translate(object? element)", StringComparison.Ordinal);
        Assert.True(translate >= 0);
        string walker = code.Substring(translate, Math.Min(700, code.Length - translate));
        Assert.Contains("ReferenceEquals(element, ToolPageHost)", walker);
        string shell = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.Shell.cs"));
        Assert.Contains("RefreshHostedToolPageLanguage()", code);
        Assert.Contains("_fixItView?.ApplyLanguage(norwegian)", code);
        Assert.Contains("_internetView?.ApplyLanguage(norwegian)", code);
        Assert.Contains("_driveHealthView?.ApplyLanguage(norwegian)", code);
        Assert.Contains("_systemCleanerView?.ApplyLanguage(norwegian)", code);
        Assert.Contains("_debloatView?.ApplyLanguage(norwegian)", code);
        Assert.Contains("CreateToolPage(_shellPage)", shell);
    }

    private static string ExtractShowProductOverview(string code)
    {
        int start = code.IndexOf("private void ShowProductOverview()", StringComparison.Ordinal);
        Assert.True(start >= 0);
        return code.Substring(start, Math.Min(180, code.Length - start));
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
