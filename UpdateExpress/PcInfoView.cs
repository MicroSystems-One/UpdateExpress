using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using UpdateExpress.Services;
using WpfOrientation = System.Windows.Controls.Orientation;
using WpfHorizontalAlignment = System.Windows.HorizontalAlignment;
using WpfVerticalAlignment = System.Windows.VerticalAlignment;
using WpfFontFamily = System.Windows.Media.FontFamily;
using WpfClipboard = System.Windows.Clipboard;

namespace UpdateExpress;

/// <summary>
/// Detailed PC identity + network window opened from the header PC icon.
/// </summary>
internal sealed class PcInfoView : System.Windows.Controls.UserControl
{
    private readonly bool _norwegian;
    private Action<PcHardwareReader.Snapshot>? _showHardware;

    internal void ShowHardware(PcHardwareReader.Snapshot snapshot) => _showHardware?.Invoke(snapshot);

    private void OnSharedHardwareChanged()
    {
        var snapshot = PcHardwareSession.Current;
        if (snapshot is null) return;
        Dispatcher.BeginInvoke(() => ShowHardware(snapshot));
    }

    public PcInfoView(
        bool norwegian,
        MachineIdentityReader.Identity identity,
        string windowsVersion,
        string windowsBuild,
        string uptimeText,
        string uptimeTooltip,
        LocalNetworkReader.Info network,
        Func<PcHardwareReader.Snapshot>? hardwareReader = null,
        bool hostedInShell = false)
    {
        _norwegian = norwegian;
        var root = new Border
        {
            Margin = new Thickness(0),
            Background = Brushes.White,
            BorderBrush = ShellChrome.CardBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(16, 8, 16, 8)
        };

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };

        var body = new StackPanel();
        // The main-window header already shows this page name; keep the heading on the window wrapper.
        if (!hostedInShell)
        {
            body.Children.Add(new TextBlock
            {
                Text = AppLanguage.ForLanguage("PC information", norwegian ? "no" : "en"),
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brush("#242424"),
                Margin = new Thickness(0, 0, 0, 4)
            });
        }

        // Windows version at top (requested).
        body.Children.Add(SectionLabel(AppLanguage.ForLanguage("Windows version", norwegian ? "no" : "en")));
        body.Children.Add(ValueRow(windowsVersion));
        body.Children.Add(SectionLabel(AppLanguage.ForLanguage("Build / number", norwegian ? "no" : "en"), top: 4));
        body.Children.Add(ValueRow(windowsBuild));

        body.Children.Add(Divider());

        // Device above Network (UPD-150).
        body.Children.Add(SectionLabel(AppLanguage.ForLanguage("Device", norwegian ? "no" : "en")));
        string manufacturerModel = CombineManufacturerModel(identity.Manufacturer, identity.Model);
        body.Children.Add(Field(
            AppLanguage.ForLanguage("Manufacturer/model no.", norwegian ? "no" : "en"),
            manufacturerModel,
            copy: true));
        body.Children.Add(Field(AppLanguage.ForLanguage("Product no.", norwegian ? "no" : "en"), identity.Product, copy: true));
        body.Children.Add(Field(AppLanguage.ForLanguage("Serial no.", norwegian ? "no" : "en"), identity.Serial, copy: true));
        body.Children.Add(Field(AppLanguage.ForLanguage("Device name", norwegian ? "no" : "en"), identity.DeviceName, copy: true));
        body.Children.Add(Field(
            AppLanguage.ForLanguage("Uptime", norwegian ? "no" : "en"),
            uptimeText,
            copy: false,
            valueTooltip: uptimeTooltip));

        body.Children.Add(Divider());

        // Hardware above Network. The rows start as "…" and are filled when the read, which
        // runs off the UI thread, is done.
        body.Children.Add(SectionLabel(AppLanguage.ForLanguage("Hardware", norwegian ? "no" : "en")));
        var processor = AddHardwareRow(body, AppLanguage.ForLanguage("Processor", norwegian ? "no" : "en"), copy: true);
        var memory = AddHardwareRow(body, AppLanguage.ForLanguage("Memory", norwegian ? "no" : "en"), copy: true);
        var storage = AddHardwareRow(body, AppLanguage.ForLanguage("Local storage", norwegian ? "no" : "en"), copy: true);
        var cpuTemperature = AddHardwareRow(body, AppLanguage.ForLanguage("CPU temperature", norwegian ? "no" : "en"), copy: false);
        var gpuTemperature = AddHardwareRow(body, AppLanguage.ForLanguage("GPU temperature", norwegian ? "no" : "en"), copy: false);
        var fanRpm = AddHardwareRow(body, AppLanguage.ForLanguage("Fan RPM", norwegian ? "no" : "en"), copy: false);
        var cpuUsage = AddHardwareRow(body, AppLanguage.ForLanguage("CPU usage", norwegian ? "no" : "en"), copy: false);
        var memoryUsage = AddHardwareRow(body, AppLanguage.ForLanguage("Memory usage", norwegian ? "no" : "en"), copy: false);
        var diskUsage = AddHardwareRow(body, AppLanguage.ForLanguage("Disk usage", norwegian ? "no" : "en"), copy: false);
        var diskSpace = AddHardwareRow(body, AppLanguage.ForLanguage("Disk space", norwegian ? "no" : "en"), copy: false);
        var firmwareHost = new StackPanel();
        firmwareHost.Children.Add(Field(AppLanguage.ForLanguage("Firmware", norwegian ? "no" : "en"), "…", copy: false));
        body.Children.Add(firmwareHost);
        void Apply(PcHardwareReader.Snapshot snapshot)
        {
            var display = PcHardwareReader.Describe(snapshot, norwegian);
            processor.Show(display.Processor);
            memory.Show(display.Memory);
            storage.Show(display.Storage);
            cpuTemperature.Show(display.CpuTemperature);
            gpuTemperature.Show(display.GpuTemperature);
            fanRpm.Show(display.FanRpm ?? Missing(norwegian));
            cpuUsage.Show(display.CpuUsage ?? Missing(norwegian));
            memoryUsage.Show(display.MemoryUsage ?? Missing(norwegian));
            diskUsage.Show(display.DiskUsage ?? Missing(norwegian));
            diskSpace.Show(display.DiskSpace ?? Missing(norwegian));
            firmwareHost.Children.Clear();
            foreach (var line in display.Firmware)
                firmwareHost.Children.Add(Field(line.Label, line.Row.Value, copy: line.Row.Available, valueTooltip: line.Row.Tooltip));
            HardwareLoaded = true;
        }

        _showHardware = Apply;
        Loaded += async (_, _) =>
        {
            try
            {
                var snapshot = hardwareReader is not null
                    ? await System.Threading.Tasks.Task.Run(hardwareReader)
                    : await PcHardwareSession.CurrentOrRefreshAsync();
                Apply(snapshot);
            }
            catch
            {
                Apply(new PcHardwareReader.Snapshot());
            }
        };
        if (hardwareReader is null)
        {
            PcHardwareSession.Changed += OnSharedHardwareChanged;
            Unloaded += (_, _) => PcHardwareSession.Changed -= OnSharedHardwareChanged;
        }

        body.Children.Add(Divider());

        body.Children.Add(SectionLabel(AppLanguage.ForLanguage("Network", norwegian ? "no" : "en")));
        body.Children.Add(Field(AppLanguage.ForLanguage("Local IP", norwegian ? "no" : "en"), network.LocalIp, copy: true));
        body.Children.Add(Field(AppLanguage.ForLanguage("Subnet mask", norwegian ? "no" : "en"), network.SubnetMask, copy: false));
        body.Children.Add(Field("Gateway", network.Gateway, copy: false));
        body.Children.Add(Field(AppLanguage.ForLanguage("Primary DNS", norwegian ? "no" : "en"), network.PrimaryDns, copy: false));
        body.Children.Add(Field(AppLanguage.ForLanguage("Secondary DNS", norwegian ? "no" : "en"), network.SecondaryDns, copy: false));

        var close = AppDialog.CreateChromeButton(AppLanguage.ForLanguage("Close", norwegian ? "no" : "en"), primary: true, isDefault: true);
        close.HorizontalAlignment = WpfHorizontalAlignment.Right;
        close.Margin = new Thickness(0, 8, 0, 0);
        close.Visibility = Visibility.Collapsed;
        close.Click += (_, _) => { };

        scroll.Content = body;
        var layout = new DockPanel();
        DockPanel.SetDock(close, Dock.Bottom);
        layout.Children.Add(close);
        layout.Children.Add(scroll);
        root.Child = layout;
        Content = root;

    }

    private static string CombineManufacturerModel(string manufacturer, string model)
    {
        bool hasManufacturer = !string.IsNullOrWhiteSpace(manufacturer);
        bool hasModel = !string.IsNullOrWhiteSpace(model);
        if (hasManufacturer && hasModel)
            return $"{manufacturer.Trim()} {model.Trim()}";
        if (hasManufacturer)
            return manufacturer.Trim();
        if (hasModel)
            return model.Trim();
        return "";
    }

    private static PcHardwareReader.Row Missing(bool norwegian) =>
        new(PcHardwareReader.Unavailable(norwegian), "", false);

    /// <summary>True once the hardware rows show what was read (or "unavailable").</summary>
    internal bool HardwareLoaded { get; private set; }

    private sealed class HardwareRow(TextBlock value, Button? copy)
    {
        public void Show(PcHardwareReader.Row row)
        {
            value.Text = row.Value;
            value.ToolTip = row.Tooltip;
            if (copy is null) return;
            // Nothing to copy from a row that has no reading.
            copy.Tag = row.Available ? row.Value : "";
            copy.Visibility = row.Available ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private HardwareRow AddHardwareRow(StackPanel body, string label, bool copy)
    {
        var field = Field(label, "…", copy);
        var row = (Grid)field.Child;
        body.Children.Add(field);
        return new HardwareRow((TextBlock)row.Children[1], copy ? (Button)row.Children[2] : null);
    }

    private Border Field(string label, string value, bool copy, string? valueTooltip = null, string? copyText = null)
    {
        var row = new Grid
        {
            Margin = new Thickness(0, 0, 0, 1),
            VerticalAlignment = WpfVerticalAlignment.Center
        };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var labelBlock = new TextBlock
        {
            Text = label,
            FontSize = 14,
            Foreground = Brush("#616161"),
            VerticalAlignment = WpfVerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        var valueBlock = new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(value) ? "—" : value,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush("#242424"),
            VerticalAlignment = WpfVerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            ToolTip = string.IsNullOrWhiteSpace(valueTooltip) ? value : valueTooltip
        };
        Grid.SetColumn(valueBlock, 1);
        row.Children.Add(labelBlock);
        row.Children.Add(valueBlock);
        if (copy)
        {
            var button = CopyButton(copyText ?? value);
            Grid.SetColumn(button, 2);
            row.Children.Add(button);
        }

        return new Border { Child = row };
    }

    private UIElement ValueRow(string value)
    {
        var row = new StackPanel
        {
            Orientation = WpfOrientation.Horizontal,
            Margin = new Thickness(0, 0, 0, 2),
            VerticalAlignment = WpfVerticalAlignment.Center
        };
        row.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(value) ? "—" : value,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush("#242424"),
            VerticalAlignment = WpfVerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 560
        });
        return row;
    }

    private Button CopyButton(string value)
    {
        var btn = new Button
        {
            Width = 22,
            Height = 22,
            MinWidth = 22,
            MinHeight = 22,
            MaxHeight = 22,
            Padding = new Thickness(2),
            Margin = new Thickness(6, 0, 0, 0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Cursor = System.Windows.Input.Cursors.Hand,
            VerticalAlignment = WpfVerticalAlignment.Center,
            ToolTip = AppLanguage.ForLanguage("Copy this value", _norwegian ? "no" : "en"),
            Tag = value,
            Focusable = true
        };
        var canvas = new Canvas { Width = 24, Height = 24 };
        canvas.Children.Add(new Path
        {
            Fill = Brush("#F3F3F3"),
            Stroke = Brush("#0067C0"),
            StrokeThickness = 1.6,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Data = Geometry.Parse("M3,4 H12 L15.2,7.2 V16.2 H3 Z")
        });
        canvas.Children.Add(new Path
        {
            Stroke = Brush("#0067C0"),
            StrokeThickness = 1.6,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Data = Geometry.Parse("M12,4 V7.2 H15.2")
        });
        canvas.Children.Add(new Path
        {
            Fill = Brush("#F3F3F3"),
            Stroke = Brush("#0067C0"),
            StrokeThickness = 1.6,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Data = Geometry.Parse("M8.2,8 H16.4 L20,11.6 V21 H8.2 Z")
        });
        canvas.Children.Add(new Path
        {
            Stroke = Brush("#0067C0"),
            StrokeThickness = 1.6,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Data = Geometry.Parse("M16.4,8 V11.6 H20")
        });
        btn.Content = new Viewbox
        {
            Width = 14,
            Height = 14,
            Stretch = Stretch.Uniform,
            Child = canvas
        };
        btn.Click += (_, _) =>
        {
            string text = btn.Tag as string ?? "";
            if (string.IsNullOrWhiteSpace(text) || text is "…" or "—") return;
            try
            {
                WpfClipboard.SetDataObject(text, true);
                btn.ToolTip = AppLanguage.ForLanguage("Copied!", _norwegian ? "no" : "en");
                CopiedToast.Show(btn, _norwegian);
                var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
                timer.Tick += (_, _) =>
                {
                    timer.Stop();
                    btn.ToolTip = AppLanguage.ForLanguage("Copy this value", _norwegian ? "no" : "en");
                };
                timer.Start();
            }
            catch { }
        };
        return btn;
    }

    private static TextBlock SectionLabel(string text, double top = 0) => new()
    {
        Text = text,
        FontSize = 14,
        FontWeight = FontWeights.SemiBold,
        Foreground = Brush("#616161"),
        Margin = new Thickness(0, top, 0, 2)
    };

    private static Border Divider() => new()
    {
        Height = 1,
        Background = Brush("#E5E5E5"),
        Margin = new Thickness(0, 2, 0, 4)
    };

    private static SolidColorBrush Brush(string hex) =>
        (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
}

