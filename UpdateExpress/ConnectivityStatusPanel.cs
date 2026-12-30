using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using UpdateExpress.Services;
using UpdateExpress.Services.UpdateHealth;

namespace UpdateExpress;

/// <summary>
/// Live Internet, TCP, WUA, Proxy, HCP, and UHP lines. Shown on Settings after
/// leaving the left sidebar.
/// </summary>
internal sealed class ConnectivityStatusPanel : System.Windows.Controls.UserControl
{
    private static readonly List<ConnectivityStatusPanel> Live = new();
    private static ConnectivityMonitor.Probe? _internet;
    private static ConnectivityMonitor.Probe? _update;
    private static string _proxy = "";
    private static string _language = "en";
    private static UpdateHealthReport? _health;

    private readonly Ellipse _internetLamp = Lamp();
    private readonly Ellipse _tcpLamp = Lamp();
    private readonly Ellipse _wuaLamp = Lamp();
    private readonly TextBlock _internetText = Line("Internet: checking …");
    private readonly TextBlock _tcpText = Line("TCP: checking …");
    private readonly TextBlock _wuaText = Line("WUA: Not confirmed");
    private readonly TextBlock _proxyText = Line("Proxy: checking …");
    private readonly TextBlock _hcpText = Line("HCP: …");
    private readonly TextBlock _uhpText = Line("UHP: …");
    private readonly System.Windows.Controls.Button _info = new();

    public ConnectivityStatusPanel()
    {
        Name = "SettingsConnectivityStatus";
        Margin = new Thickness(0, 0, 0, 16);
        _internetLamp.Name = "InternetLamp";
        _tcpLamp.Name = "UpdateServerLamp";
        _wuaLamp.Name = "WuaLamp";
        _internetText.Name = "InternetStatusText";
        _tcpText.Name = "UpdateServerStatusText";
        _wuaText.Name = "WuaStatusText";
        _proxyText.Name = "ProxyStatusText";
        _hcpText.Name = "HcpStatusText";
        _uhpText.Name = "UhpStatusText";
        _proxyText.TextWrapping = TextWrapping.Wrap;
        _info.Name = "HcpUhpInfoButton";
        _info.Width = 16;
        _info.Height = 16;
        _info.Padding = new Thickness(0);
        _info.Margin = new Thickness(6, 0, 0, 0);
        _info.Background = Brushes.Transparent;
        _info.BorderThickness = new Thickness(0);
        _info.Cursor = System.Windows.Input.Cursors.Hand;
        _info.VerticalAlignment = VerticalAlignment.Center;
        _info.Focusable = true;
        _info.ToolTip = "More information";
        _info.Content = new System.Windows.Controls.Image
        {
            Source = LoadInfoIcon(),
            Stretch = Stretch.Uniform
        };
        _info.Click += (_, _) => ShowHelp();
        System.Windows.Automation.AutomationProperties.SetName(_info, "What HCP and UHP mean");

        var connectivity = new StackPanel { Name = "NavStatusConnectivityRow" };
        connectivity.Children.Add(StatusRow(_internetLamp, _internetText));
        connectivity.Children.Add(StatusRow(_tcpLamp, _tcpText));
        connectivity.Children.Add(StatusRow(_wuaLamp, _wuaText));

        var protection = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 2, 0, 0) };
        DockPanel.SetDock(_info, Dock.Right);
        protection.Children.Add(_info);
        protection.Children.Add(new StackPanel { Children = { _hcpText, _uhpText } });

        Content = new StackPanel
        {
            Name = "NavStatusProxyRow",
            Children = { connectivity, _proxyText, protection }
        };

        Loaded += (_, _) =>
        {
            if (!Live.Contains(this)) Live.Add(this);
            ApplyCached();
        };
        Unloaded += (_, _) => Live.Remove(this);
    }

    internal static void PublishConnectivity(
        ConnectivityMonitor.Probe internet,
        ConnectivityMonitor.Probe update,
        string proxy,
        string language)
    {
        _internet = internet;
        _update = update;
        _proxy = proxy ?? "";
        _language = string.IsNullOrWhiteSpace(language) ? "en" : language;
        foreach (var panel in Live.ToArray())
            panel.ApplyConnectivity();
    }

    internal static void PublishHealth(UpdateHealthReport report, bool norwegian)
    {
        _health = report;
        _language = norwegian ? "no" : "en";
        foreach (var panel in Live.ToArray())
            panel.ApplyHealth();
    }

    internal void ApplyLanguage(string language)
    {
        _language = string.IsNullOrWhiteSpace(language) ? "en" : language;
        ApplyCached();
    }

    internal static void ApplyLanguageToLive(string language)
    {
        _language = string.IsNullOrWhiteSpace(language) ? "en" : language;
        foreach (var panel in Live.ToArray())
            panel.ApplyCached();
    }

    private void ApplyCached()
    {
        if (_internet is not null && _update is not null)
            ApplyConnectivity();
        if (_health is not null)
            ApplyHealth();
        else
            ApplyHelpChrome();
    }

    private void ApplyConnectivity()
    {
        if (_internet is null || _update is null) return;
        var internet = _internet;
        var update = _update;
        _internetLamp.Fill = internet.Ok ? ShellChrome.Success : ShellChrome.Error;
        _tcpLamp.Fill = update.Ok ? ShellChrome.Success : ShellChrome.Error;
        _internetText.Text = SidebarInternetStatus.Line(internet.Message, _language);
        _tcpText.Text = AppLanguage.ForLanguage("TCP: ", _language)
            + (update.Message == "TCP OK" ? "OK" : AppLanguage.ForLanguage(update.Message, _language));
        var wua = MonitorStatus.Read();
        bool wuaOk = wua?.LastCompleted is not null && wua.State != "failed";
        _wuaLamp.Fill = wuaOk ? ShellChrome.Success : wua?.State == "failed" ? ShellChrome.Error : ShellChrome.TextUnknown;
        _wuaText.Text = wuaOk
            ? "WUA: OK"
            : wua?.State == "failed"
                ? AppLanguage.ForLanguage("WUA: Error", _language)
                : AppLanguage.ForLanguage("WUA: Not confirmed", _language);
        _wuaText.ToolTip = wuaOk
            ? string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                AppLanguage.ForLanguage("Last successful WUA check: {0}", _language),
                wua!.LastCompleted?.ToString("dd.MM HH:mm") ?? "")
            : wua?.Error ?? AppLanguage.ForLanguage("Waiting for successful background-agent check.", _language);
        _proxyText.Text = AppLanguage.ForLanguage(_proxy, _language);
        _internetText.ToolTip = internet.Detail;
        _tcpText.ToolTip = update.Detail;
        string note = AppLanguage.ForLanguage(
            "Proxy configuration from .NET. DNS/TCP/ICMP probes use direct connections and do not test the proxy. Windows Update may use WinHTTP or other proxy settings.",
            _language);
        string endpoint = _proxyText.Text ?? "";
        _proxyText.ToolTip = string.IsNullOrWhiteSpace(endpoint) ? note : endpoint + "\n" + note;
        ApplyHelpChrome();
    }

    private void ApplyHealth()
    {
        bool ready = UpdateCompatibility.HardwareContextReady;
        bool norwegian = string.Equals(_language, "no", StringComparison.OrdinalIgnoreCase);
        _hcpText.Text = ready ? "HCP: OK" : AppLanguage.ForLanguage("HCP: Unknown", _language);
        _hcpText.Foreground = ready ? ShellChrome.Success : ShellChrome.TextUnknown;
        if (_health is null)
        {
            ApplyHelpChrome();
            return;
        }
        string status = UpdateHealthProtectionService.SidebarHeaderStatus(_health.HeaderStatus, norwegian);
        _uhpText.Text = "UHP: " + status;
        _uhpText.Foreground = _health.HeaderStatus == "OK"
            ? ShellChrome.Success
            : _health.HeaderStatus == "Tiltak nødvendig"
                ? ShellChrome.Error
                : _health.HeaderStatus.Contains("varsel", StringComparison.Ordinal)
                    ? ShellChrome.Warning
                    : ShellChrome.TextUnknown;
        _uhpText.ToolTip = _health.Source.Detail;
        ApplyHelpChrome();
    }

    private void ApplyHelpChrome()
    {
        bool norwegian = string.Equals(_language, "no", StringComparison.OrdinalIgnoreCase);
        _info.ToolTip = AppLanguage.ForLanguage("More information", _language);
        System.Windows.Automation.AutomationProperties.SetName(_info, HcpUhpHelp.AutomationName(norwegian));
    }

    private void ShowHelp()
    {
        bool norwegian = string.Equals(_language, "no", StringComparison.OrdinalIgnoreCase);
        UiPrompt.Show(
            Window.GetWindow(this),
            HcpUhpHelp.Body(norwegian),
            HcpUhpHelp.Title(norwegian),
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    /// <summary>
    /// MainWindow.xaml loads this icon as a relative Assets path. Testhost is not
    /// UpdateExpress.exe, so a bare pack URI cannot find the resource. Load it
    /// from the UpdateExpress assembly and keep the info button either way.
    /// </summary>
    internal static ImageSource? LoadInfoIcon()
    {
        string[] candidates =
        [
            "pack://application:,,,/UpdateExpress;component/Assets/InfoIcon.png",
            "/UpdateExpress;component/Assets/InfoIcon.png",
            "Assets/InfoIcon.png",
            "pack://application:,,,/Assets/InfoIcon.png"
        ];
        foreach (string candidate in candidates)
        {
            try
            {
                UriKind kind = candidate.StartsWith("pack:", StringComparison.Ordinal)
                    ? UriKind.Absolute
                    : UriKind.Relative;
                var image = new BitmapImage();
                image.BeginInit();
                image.UriSource = new Uri(candidate, kind);
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.EndInit();
                if (image.CanFreeze) image.Freeze();
                return image;
            }
            catch
            {
                // Try the next URI the current host can resolve.
            }
        }
        return null;
    }

    private static Ellipse Lamp() => new()
    {
        Width = 9,
        Height = 9,
        Fill = ShellChrome.TextUnknown,
        HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
        VerticalAlignment = System.Windows.VerticalAlignment.Center
    };

    private static TextBlock Line(string text) => new()
    {
        Text = text,
        FontSize = 12,
        LineHeight = 16,
        LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
        Foreground = ShellChrome.TextSecondary,
        VerticalAlignment = System.Windows.VerticalAlignment.Center
    };

    private static StackPanel StatusRow(Ellipse lamp, TextBlock text)
    {
        var row = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = System.Windows.VerticalAlignment.Center };
        row.Children.Add(new Grid
        {
            Width = 20,
            Height = 16,
            Margin = new Thickness(0, 0, 12, 0),
            Children = { lamp }
        });
        row.Children.Add(text);
        return row;
    }
}
