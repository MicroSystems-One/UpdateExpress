using System;
using System.IO;
using System.Text.Json;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using RadioButton = System.Windows.Controls.RadioButton;
using TextBox = System.Windows.Controls.TextBox;
using CheckBox = System.Windows.Controls.CheckBox;
using UpdateExpress.Services;

namespace UpdateExpress;

public sealed class ProxySettingsView : System.Windows.Controls.UserControl
{
    private readonly RadioButton _current = new() { Content = AppLanguage.T("Use current config"), GroupName = "ProxyMode" };
    private readonly RadioButton _manual = new() { Content = AppLanguage.T("Manually configure"), GroupName = "ProxyMode" };
    private readonly TextBox _winHttp = new() { Margin = new Thickness(0, 0, 0, 12) };
    private readonly CheckBox _pacEnabled = new() { Content = AppLanguage.T("Enable PAC script") };
    private readonly TextBox _pac = new() { Margin = new Thickness(0, 0, 0, 12) };
    private readonly TextBox _report = new() { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MinHeight = 220 };
    private readonly TextBlock _modeCaption = new() { Text = AppLanguage.T("Proxy configuration mode") };
    private readonly TextBlock _serverCaption = new() { Text = AppLanguage.T("Proxy server (host:port)") };
    private readonly TextBlock _pacCaption = new() { Text = AppLanguage.T("PAC script URL (HTTP/HTTPS)") };
    private readonly TextBlock _help = new()
    {
        Text = AppLanguage.T("Manual HTTP proxy is used by the connection test only. Windows Update, WinGet and Windows system settings remain unchanged. Manual PAC is saved but PAC execution is not implemented; use current Windows configuration for PAC routing."),
        Margin = new Thickness(0, 0, 0, 12)
    };
    private readonly TextBlock _reportCaption = new() { Text = AppLanguage.T("Current Windows configuration (read only)"), Margin = new Thickness(0, 0, 0, 8) };
    private static readonly string ConfigPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UpdateExpress", "proxy-profile.json");
    private sealed record ProxyProfile(bool Manual, string ProxyServer, bool PacEnabled, string PacUrl);

    public ProxySettingsView()
    {
        SettingsFormChrome.ApplyPage(this);
        SettingsFormChrome.StyleChoice(_current, new Thickness(0, 0, 6, 0));
        SettingsFormChrome.StyleChoice(_manual, new Thickness(0, 0, 6, 0));
        SettingsFormChrome.StyleCaption(_modeCaption, new Thickness(0, 0, 0, 8));
        SettingsFormChrome.StyleCaption(_serverCaption, new Thickness(0, 16, 0, 8));
        SettingsFormChrome.StyleCaption(_pacCaption, new Thickness(0, 12, 0, 8));
        SettingsFormChrome.StyleCaption(_reportCaption, new Thickness(0, 0, 0, 8));
        SettingsFormChrome.StyleInput(_winHttp);
        SettingsFormChrome.StyleInput(_pac);
        SettingsFormChrome.StyleInput(_report, multiline: true);
        SettingsFormChrome.StyleSwitch(_pacEnabled, new Thickness(0, 0, 0, 8));
        SettingsFormChrome.StyleSecondary(_help);

        var panel = new DockPanel();
        Content = SettingsFormChrome.PageCard(panel);
        var form = new StackPanel();
        DockPanel.SetDock(form, Dock.Top);
        panel.Children.Add(form);
        form.Children.Add(_modeCaption);
        form.Children.Add(new StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            Margin = new Thickness(0, 0, 0, 4),
            Children = { _current, _manual }
        });
        form.Children.Add(_serverCaption);
        form.Children.Add(_winHttp);
        form.Children.Add(_pacEnabled);
        form.Children.Add(_pacCaption);
        form.Children.Add(_pac);
        form.Children.Add(_help);
        var actions = new System.Windows.Controls.StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            Margin = new Thickness(0, 0, 0, 16),
            Height = 27
        };
        var test = new Button { Content = AppLanguage.T("Test connection"), MinWidth = 180 };
        var save = new Button { Content = AppLanguage.T("Save configuration"), MinWidth = 180 };
        SettingsFormChrome.StyleSecondaryButton(test);
        SettingsFormChrome.StylePrimaryButton(save);
        test.Click += async (_, _) => await TestConnectionAsync(test);
        save.Click += (_, _) => Save();
        actions.Children.Add(test); actions.Children.Add(save);
        form.Children.Add(actions);
        var reportHost = new DockPanel();
        DockPanel.SetDock(_reportCaption, Dock.Top);
        reportHost.Children.Add(_reportCaption);
        _report.VerticalAlignment = VerticalAlignment.Stretch;
        reportHost.Children.Add(_report);
        panel.Children.Add(reportHost);
        _current.Checked += (_, _) => UpdateEnabled();
        _manual.Checked += (_, _) => UpdateEnabled();
        _pacEnabled.Checked += (_, _) => UpdateEnabled();
        _pacEnabled.Unchecked += (_, _) => UpdateEnabled();
        Load();
        _report.Text = Services.ProxyDiagnostics.ReadOnlyReport();
    }
    private void UpdateEnabled()
    {
        bool manual = _manual.IsChecked == true;
        _winHttp.IsEnabled = manual;
        _pacEnabled.IsEnabled = manual;
        _pac.IsEnabled = manual && _pacEnabled.IsChecked == true;
    }
    private void Load()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                var saved = JsonSerializer.Deserialize<ProxyProfile>(File.ReadAllText(ConfigPath));
                if (saved != null)
                {
                    _winHttp.Text = saved.ProxyServer;
                    _pacEnabled.IsChecked = saved.PacEnabled;
                    _pac.Text = saved.PacUrl;
                    if (saved.Manual) _manual.IsChecked = true;
                    else _current.IsChecked = true;
                }
            }
        }
        catch (Exception ex) { UiPrompt.Show(ShellHost.OwnerOf(this), AppLanguage.T("Unable to read saved profile: ") + ex.Message, AppLanguage.T("Proxy settings"), MessageBoxButton.OK, MessageBoxImage.Warning); }
        if (_current.IsChecked != true && _manual.IsChecked != true) _current.IsChecked = true;
        UpdateEnabled();
    }
    private async Task TestConnectionAsync(Button button)
    {
        button.IsEnabled = false;
        var previous = button.Content;
        button.Content = AppLanguage.T("Please wait...");
        try
        {
            bool manual = _manual.IsChecked == true;
            string server = _winHttp.Text.Trim();
            if (manual && _pacEnabled.IsChecked == true)
            {
                UiPrompt.Show(ShellHost.OwnerOf(this), AppLanguage.T("Manual PAC execution is not supported yet. Choose 'Use current config' to test using the Windows user's configured proxy/PAC, or disable PAC and enter a manual host:port."), AppLanguage.T("PAC test unavailable"), MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            using var handler = new HttpClientHandler();
            if (manual)
            {
                if (server.Length == 0) handler.UseProxy = false;
                else
                {
                    if (!Uri.TryCreate("http://" + server, UriKind.Absolute, out var proxyUri) || proxyUri.Port < 1 || proxyUri.Port > 65535 || proxyUri.Host.Length == 0 || server.Contains('/'))
                        throw new ArgumentException(AppLanguage.T("Enter a valid proxy as host:port."));
                    handler.UseProxy = true;
                    handler.Proxy = new WebProxy(proxyUri);
                }
            }
            else handler.UseProxy = true; // Default Windows per-user proxy resolver.
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };
            using var response = await client.GetAsync("https://www.microsoft.com/", HttpCompletionOption.ResponseHeadersRead);
            string route = manual
                ? (server.Length == 0 ? AppLanguage.T("Direct (manual)") : AppLanguage.Tf("Manual proxy {0}", server))
                : AppLanguage.T("Windows current user proxy (system resolver)");
            UiPrompt.Show(ShellHost.OwnerOf(this), AppLanguage.Tf("Route: {0}\nHTTP status: {1} {2}\nTarget: {3}\n\nThis tests Windows Update Express HTTP connectivity only, not WUA or WinGet.", route, (int)response.StatusCode, response.ReasonPhrase ?? "", "https://www.microsoft.com/"), AppLanguage.T("Proxy connection test"), MessageBoxButton.OK, response.IsSuccessStatusCode ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        catch (Exception ex) { UiPrompt.Show(ShellHost.OwnerOf(this), AppLanguage.T("Connection test failed: ") + ex.Message, AppLanguage.T("Proxy connection test"), MessageBoxButton.OK, MessageBoxImage.Warning); }
        finally { button.Content = previous; button.IsEnabled = true; }
    }

    private void Save()
    {
        bool manual = _manual.IsChecked == true;
        string server = _winHttp.Text.Trim();
        string pac = _pac.Text.Trim();
        if (manual && server.Length > 0)
        {
            var parts = server.Split(':');
            if (parts.Length != 2 || string.IsNullOrWhiteSpace(parts[0]) || parts[0].Contains(' ') || parts[0].Contains('/') || !int.TryParse(parts[1], out int port) || port < 1 || port > 65535)
            { UiPrompt.Show(ShellHost.OwnerOf(this), AppLanguage.T("Proxy must be host:port, for example kunde.proxy.nhn.no:8080."), AppLanguage.T("Invalid proxy"), MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        }
        if (manual && _pacEnabled.IsChecked == true && (!Uri.TryCreate(pac, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)))
        { UiPrompt.Show(ShellHost.OwnerOf(this), AppLanguage.T("Enter a valid HTTP or HTTPS PAC URL."), AppLanguage.T("Invalid PAC URL"), MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
            var profile = new ProxyProfile(manual, server, _pacEnabled.IsChecked == true, pac);
            File.WriteAllText(ConfigPath, JsonSerializer.Serialize(profile, new JsonSerializerOptions { WriteIndented = true }));
            UiPrompt.Show(ShellHost.OwnerOf(this), AppLanguage.T("Proxy profile saved. Windows system settings were not changed. Manual proxy is available for the connection test only. Windows Update and WinGet are unchanged."), AppLanguage.T("Proxy settings"), MessageBoxButton.OK, MessageBoxImage.Information);
            // Stay on the proxy page after a successful save.
        }
        catch (Exception ex) { UiPrompt.Show(ShellHost.OwnerOf(this), ex.Message, AppLanguage.T("Unable to save proxy profile"), MessageBoxButton.OK, MessageBoxImage.Error); }
    }
}
