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
using System.Windows.Media;
using UpdateExpress.Services;

namespace UpdateExpress;

public sealed class ProxySettingsWindow : Window
{
    private readonly RadioButton _current = new() { Content = AppLanguage.T("Use current config"), GroupName = "ProxyMode", Margin = new Thickness(0, 8, 0, 5) };
    private readonly RadioButton _manual = new() { Content = AppLanguage.T("Manually configure"), GroupName = "ProxyMode", Margin = new Thickness(0, 0, 0, 14) };
    private readonly TextBox _winHttp = new() { Margin = new Thickness(0, 4, 0, 12) };
    private readonly CheckBox _pacEnabled = new() { Content = AppLanguage.T("Enable PAC script"), Margin = new Thickness(0, 0, 0, 6) };
    private readonly TextBox _pac = new() { Margin = new Thickness(0, 4, 0, 12) };
    private readonly TextBox _report = new() { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MinHeight = 170, FontFamily = ShellChrome.BodyFont };
    private static readonly string ConfigPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UpdateExpress", "proxy-profile.json");
    private sealed record ProxyProfile(bool Manual, string ProxyServer, bool PacEnabled, string PacUrl);

    public ProxySettingsWindow()
    {
        Title = AppLanguage.T("Update Express – Proxy Settings");
        AppIcon.Apply(this);
        MinWidth = 760;
        MinHeight = 620;
        Width = 900;
        Height = Math.Max(MinHeight, SystemParameters.WorkArea.Height - 24);
        ShellChrome.ApplyWindow(this);
        ShellChrome.FitToWorkArea(this);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new DockPanel { Margin = new Thickness(18) };
        Content = panel;
        var form = new StackPanel();
        DockPanel.SetDock(form, Dock.Top);
        panel.Children.Add(form);
        form.Children.Add(new TextBlock { Text = AppLanguage.T("Proxy configuration mode"), FontWeight = FontWeights.SemiBold });
        form.Children.Add(_current); form.Children.Add(_manual);
        form.Children.Add(new TextBlock { Text = AppLanguage.T("Proxy server (host:port)"), FontWeight = FontWeights.SemiBold });
        form.Children.Add(_winHttp);
        form.Children.Add(_pacEnabled);
        form.Children.Add(new TextBlock { Text = AppLanguage.T("PAC script URL (HTTP/HTTPS)"), FontWeight = FontWeights.SemiBold });
        form.Children.Add(_pac);
        form.Children.Add(new TextBlock {
            Text = AppLanguage.T("Manual HTTP proxy is used by the connection test only. Windows Update, WinGet and Windows system settings remain unchanged. Manual PAC is saved but PAC execution is not implemented; use current Windows configuration for PAC routing."),
            TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 0, 0, 12)
        });
        var actions = new System.Windows.Controls.StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            Margin = new Thickness(0, 0, 0, 16),
            Height = 27
        };
        var test = new Button { Content = AppLanguage.T("Test connection"), Height = 27, MinHeight = 27, MaxHeight = 27, MinWidth = 180, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        var save = new Button { Content = AppLanguage.T("Save configuration"), Height = 27, MinHeight = 27, MaxHeight = 27, MinWidth = 180, Padding = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center, Background = ShellChrome.Accent, Foreground = Brushes.White, BorderBrush = ShellChrome.Accent, FontWeight = FontWeights.SemiBold };
        test.Click += async (_, _) => await TestConnectionAsync(test);
        save.Click += (_, _) => Save();
        actions.Children.Add(test); actions.Children.Add(save);
        form.Children.Add(actions);
        var reportHost = new DockPanel();
        var reportLabel = new TextBlock { Text = AppLanguage.T("Current Windows configuration (read only)"), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 5) };
        DockPanel.SetDock(reportLabel, Dock.Top);
        reportHost.Children.Add(reportLabel);
        _report.MinHeight = 220;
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
        catch (Exception ex) { UiPrompt.Show(this, AppLanguage.T("Unable to read saved profile: ") + ex.Message, AppLanguage.T("Proxy settings"), MessageBoxButton.OK, MessageBoxImage.Warning); }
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
                UiPrompt.Show(this, AppLanguage.T("Manual PAC execution is not supported yet. Choose 'Use current config' to test using the Windows user's configured proxy/PAC, or disable PAC and enter a manual host:port."), AppLanguage.T("PAC test unavailable"), MessageBoxButton.OK, MessageBoxImage.Information);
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
            UiPrompt.Show(this, AppLanguage.Tf("Route: {0}\nHTTP status: {1} {2}\nTarget: {3}\n\nThis tests Update Express HTTP connectivity only, not WUA or WinGet.", route, (int)response.StatusCode, response.ReasonPhrase ?? "", "https://www.microsoft.com/"), AppLanguage.T("Proxy connection test"), MessageBoxButton.OK, response.IsSuccessStatusCode ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        catch (Exception ex) { UiPrompt.Show(this, AppLanguage.T("Connection test failed: ") + ex.Message, AppLanguage.T("Proxy connection test"), MessageBoxButton.OK, MessageBoxImage.Warning); }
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
            { UiPrompt.Show(this, AppLanguage.T("Proxy must be host:port, for example kunde.proxy.nhn.no:8080."), AppLanguage.T("Invalid proxy"), MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        }
        if (manual && _pacEnabled.IsChecked == true && (!Uri.TryCreate(pac, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)))
        { UiPrompt.Show(this, AppLanguage.T("Enter a valid HTTP or HTTPS PAC URL."), AppLanguage.T("Invalid PAC URL"), MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
            var profile = new ProxyProfile(manual, server, _pacEnabled.IsChecked == true, pac);
            File.WriteAllText(ConfigPath, JsonSerializer.Serialize(profile, new JsonSerializerOptions { WriteIndented = true }));
            UiPrompt.Show(this, AppLanguage.T("Proxy profile saved. Windows system settings were not changed. Manual proxy is available for the connection test only. Windows Update and WinGet are unchanged."), AppLanguage.T("Proxy settings"), MessageBoxButton.OK, MessageBoxImage.Information);
            Close();
        }
        catch (Exception ex) { UiPrompt.Show(this, ex.Message, AppLanguage.T("Unable to save proxy profile"), MessageBoxButton.OK, MessageBoxImage.Error); }
    }
}
