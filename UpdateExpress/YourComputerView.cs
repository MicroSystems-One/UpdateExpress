using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using UpdateExpress.Services;
using WpfOrientation = System.Windows.Controls.Orientation;
using WpfHorizontalAlignment = System.Windows.HorizontalAlignment;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfButton = System.Windows.Controls.Button;
using WpfUserControl = System.Windows.Controls.UserControl;

namespace UpdateExpress;

/// <summary>
/// Home dashboard with live CPU, memory, and free space. Advanced shows the
/// same PC information list as This PC. Readings refresh only while this page is open.
/// </summary>
internal sealed class YourComputerView : WpfUserControl
{
    private const int SparklineSamples = 30;
    private readonly bool _norwegian;
    private readonly Func<PcHardwareReader.Snapshot> _reader;
    private readonly Func<int?> _healthScore;
    private readonly Action _openDrives;
    private readonly Action _openHealth;
    private readonly Func<FrameworkElement> _createAdvanced;
    private readonly DispatcherTimer _timer;
    private readonly List<double> _cpuSamples = new();
    private readonly TextBlock _statusLine;
    private readonly TextBlock _cpuValue;
    private readonly Canvas _sparkline;
    private readonly Polyline _sparklineLine;
    private readonly TextBlock _memoryValue;
    private readonly Border _memoryFill;
    private readonly Border _memoryTrack;
    private readonly TextBlock _storageValue;
    private readonly Border _storageFill;
    private readonly Border _storageTrack;
    private readonly TextBlock _scoreValue;
    private readonly TextBlock _scoreDetail;
    private readonly TextBlock _latestCpu;
    private readonly TextBlock _latestMemory;
    private readonly StackPanel _simpleHost;
    private readonly ContentControl _advancedHost;
    private readonly WpfButton _simpleButton;
    private readonly WpfButton _advancedButton;
    private bool _advanced;
    private bool _reading;
    private bool _live;
    private int _generation;
    private PcHardwareReader.Snapshot? _latest;

    internal YourComputerView(
        bool norwegian,
        Func<int?> healthScore,
        Action openDrives,
        Action openHealth,
        Func<FrameworkElement> createAdvanced,
        Func<PcHardwareReader.Snapshot>? reader = null)
    {
        _norwegian = norwegian;
        _healthScore = healthScore;
        _openDrives = openDrives;
        _openHealth = openHealth;
        _createAdvanced = createAdvanced;
        _reader = reader ?? PcHardwareReader.ReadLive;
        FontFamily = ShellChrome.BodyFont;
        Background = ShellChrome.Canvas;

        _statusLine = ValueText("", 14, ShellChrome.TextSecondary);
        _cpuValue = ValueText(Waiting(), 22, ShellChrome.TextPrimary, semiBold: true);
        _sparkline = new Canvas { Height = 36, Margin = new Thickness(0, 8, 0, 0), ClipToBounds = true };
        _sparklineLine = new Polyline
        {
            Stroke = ShellChrome.Accent,
            StrokeThickness = 2,
            StrokeLineJoin = PenLineJoin.Round
        };
        _sparkline.Children.Add(_sparklineLine);
        _sparkline.SizeChanged += (_, _) => DrawSparkline();

        _memoryValue = ValueText(Waiting(), 22, ShellChrome.TextPrimary, semiBold: true);
        _memoryTrack = BarTrack();
        _memoryFill = BarFill();
        _memoryTrack.Child = _memoryFill;
        _memoryTrack.SizeChanged += (_, _) => ApplyBars();

        _storageValue = ValueText(Waiting(), 22, ShellChrome.TextPrimary, semiBold: true);
        _storageTrack = BarTrack();
        _storageFill = BarFill();
        _storageTrack.Child = _storageFill;
        _storageTrack.SizeChanged += (_, _) => ApplyBars();

        _scoreValue = ValueText(Waiting(), 22, ShellChrome.TextPrimary, semiBold: true);
        _scoreDetail = ValueText("", 14, ShellChrome.TextSecondary);
        _latestCpu = ValueText(Waiting(), 16, ShellChrome.TextPrimary);
        _latestMemory = ValueText(Waiting(), 16, ShellChrome.TextPrimary);

        _simpleButton = ModeButton(T("Simple"), selected: true);
        _advancedButton = ModeButton(T("Advanced"), selected: false);
        _simpleButton.Click += (_, _) => ShowSimple();
        _advancedButton.Click += (_, _) => ShowAdvanced();

        _simpleHost = BuildSimple();
        _advancedHost = new ContentControl { Visibility = Visibility.Collapsed };

        var modeRow = new StackPanel
        {
            Orientation = WpfOrientation.Horizontal,
            Margin = new Thickness(0, 0, 0, 12)
        };
        modeRow.Children.Add(_simpleButton);
        modeRow.Children.Add(_advancedButton);

        var root = new DockPanel();
        DockPanel.SetDock(modeRow, Dock.Top);
        root.Children.Add(modeRow);
        var body = new Grid();
        body.Children.Add(_simpleHost);
        body.Children.Add(_advancedHost);
        root.Children.Add(body);
        Content = root;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += async (_, _) => await RefreshAsync();
        Loaded += async (_, _) =>
        {
            _live = true;
            int generation = _generation;
            ApplyScore();
            await RefreshAsync();
            StartLiveTimer(generation);
        };
        Unloaded += (_, _) => StopLiveUpdates();
    }

    internal void StopLiveUpdates()
    {
        _live = false;
        _generation++;
        _timer.Stop();
        _reading = false;
    }

    private void StartLiveTimer(int generation)
    {
        if (!_live || _advanced || generation != _generation || !IsLoaded)
            return;
        _timer.Start();
    }

    private StackPanel BuildSimple()
    {
        var panel = new StackPanel();
        panel.Children.Add(_statusLine);

        var cards = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        cards.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cards.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        cards.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var cpuCard = Card(T("CPU usage"), _cpuValue, _sparkline);
        var memoryCard = Card(T("Memory"), _memoryValue, _memoryTrack);
        var storageOpen = LinkButton(T("Open Harddrive status"), _openDrives);
        var storageBody = new StackPanel();
        storageBody.Children.Add(_storageValue);
        storageBody.Children.Add(_storageTrack);
        storageBody.Children.Add(storageOpen);
        var storageCard = Card(T("Free storage"), storageBody);
        var scoreOpen = LinkButton(T("Open Health Check status"), _openHealth);
        var scoreBody = new StackPanel();
        scoreBody.Children.Add(_scoreValue);
        scoreBody.Children.Add(_scoreDetail);
        scoreBody.Children.Add(scoreOpen);
        var scoreCard = Card(T("Overall score"), scoreBody);

        Grid.SetColumn(cpuCard, 0);
        Grid.SetRow(cpuCard, 0);
        Grid.SetColumn(memoryCard, 2);
        Grid.SetRow(memoryCard, 0);
        Grid.SetColumn(storageCard, 0);
        Grid.SetRow(storageCard, 1);
        Grid.SetColumn(scoreCard, 2);
        Grid.SetRow(scoreCard, 1);
        cards.Children.Add(cpuCard);
        cards.Children.Add(memoryCard);
        cards.Children.Add(storageCard);
        cards.Children.Add(scoreCard);
        panel.Children.Add(cards);

        var latest = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        latest.Children.Add(LabelValue(T("CPU usage"), _latestCpu));
        latest.Children.Add(LabelValue(T("Memory"), _latestMemory));
        panel.Children.Add(Card(T("Latest readings this visit"), latest));
        return panel;
    }

    private void ShowSimple()
    {
        _advanced = false;
        _simpleHost.Visibility = Visibility.Visible;
        _advancedHost.Visibility = Visibility.Collapsed;
        _advancedHost.Content = null;
        PaintMode();
        if (IsLoaded)
            _live = true;
        StartLiveTimer(_generation);
    }

    private void ShowAdvanced()
    {
        _advanced = true;
        StopLiveUpdates();
        _simpleHost.Visibility = Visibility.Collapsed;
        _advancedHost.Content = _createAdvanced();
        _advancedHost.Visibility = Visibility.Visible;
        PaintMode();
    }

    private void PaintMode()
    {
        PaintModeButton(_simpleButton, !_advanced);
        PaintModeButton(_advancedButton, _advanced);
    }

    private async Task RefreshAsync()
    {
        if (!IsLoaded || !_live || _advanced || _reading) return;
        _reading = true;
        int generation = _generation;
        try
        {
            var snapshot = await Task.Run(_reader).ConfigureAwait(true);
            if (!IsLoaded || !_live || generation != _generation || _advanced) return;
            _latest = snapshot;
            ApplySnapshot(snapshot);
        }
        catch
        {
            if (!IsLoaded || !_live || generation != _generation || _advanced) return;
            ApplySnapshot(new PcHardwareReader.Snapshot());
        }
        finally
        {
            if (generation == _generation)
                _reading = false;
        }
    }

    private void ApplySnapshot(PcHardwareReader.Snapshot snapshot)
    {
        var dash = YourComputerPresentation.FromSnapshot(snapshot, _norwegian, _healthScore());
        _statusLine.Text = dash.StatusLine;
        _cpuValue.Text = dash.CpuValue;
        _memoryValue.Text = dash.MemoryValue;
        _storageValue.Text = dash.StorageValue;
        _latestCpu.Text = dash.LatestCpu;
        _latestMemory.Text = dash.LatestMemory;
        ApplyBars(dash);
        if (dash.CpuPercent is double cpu)
        {
            _cpuSamples.Add(cpu);
            if (_cpuSamples.Count > SparklineSamples)
                _cpuSamples.RemoveAt(0);
        }
        DrawSparkline();
        ApplyScore(dash);
    }

    private void ApplyScore(YourComputerPresentation.Dashboard? dash = null)
    {
        dash ??= YourComputerPresentation.FromSnapshot(_latest ?? new PcHardwareReader.Snapshot(), _norwegian, _healthScore());
        _scoreValue.Text = dash.ScoreValue;
        _scoreValue.Foreground = Brush(dash.ScoreColorHex);
        _scoreDetail.Text = dash.ScoreDetail;
    }

    private void ApplyBars(YourComputerPresentation.Dashboard? dash = null)
    {
        dash ??= YourComputerPresentation.FromSnapshot(_latest ?? new PcHardwareReader.Snapshot(), _norwegian, _healthScore());
        SetBar(_memoryFill, _memoryTrack, dash.MemoryUsedRatio);
        SetBar(_storageFill, _storageTrack, dash.StorageUsedRatio);
    }

    private void DrawSparkline()
    {
        double width = _sparkline.ActualWidth;
        double height = _sparkline.ActualHeight;
        if (width <= 1 || height <= 1 || _cpuSamples.Count == 0)
        {
            _sparklineLine.Points = new PointCollection();
            return;
        }

        var points = new PointCollection();
        int count = _cpuSamples.Count;
        for (int i = 0; i < count; i++)
        {
            double x = count == 1 ? 0 : i * width / (count - 1);
            double y = height - (_cpuSamples[i] / 100.0 * height);
            points.Add(new System.Windows.Point(x, y));
        }
        _sparklineLine.Points = points;
    }

    private static void SetBar(Border fill, Border track, double? ratio)
    {
        if (ratio is not double value)
        {
            fill.Width = 0;
            return;
        }
        double width = track.ActualWidth;
        fill.Width = width <= 0 ? 0 : Math.Max(0, width * value);
        fill.HorizontalAlignment = WpfHorizontalAlignment.Left;
    }

    private Border Card(string title, params UIElement[] body) => Card(title, Wrap(body));

    private Border Card(string title, UIElement body)
    {
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = ShellChrome.TextSecondary,
            Margin = new Thickness(0, 0, 0, 8)
        });
        stack.Children.Add(body);
        return new Border
        {
            Background = ShellChrome.Card,
            BorderBrush = ShellChrome.CardBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14),
            Margin = new Thickness(0, 0, 0, 12),
            Child = stack
        };
    }

    private static StackPanel Wrap(UIElement[] body)
    {
        var stack = new StackPanel();
        foreach (var child in body)
            stack.Children.Add(child);
        return stack;
    }

    private static StackPanel LabelValue(string label, TextBlock value)
    {
        var row = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
        row.Children.Add(new TextBlock
        {
            Text = label,
            FontSize = 12,
            Foreground = ShellChrome.TextSecondary
        });
        row.Children.Add(value);
        return row;
    }

    private WpfButton ModeButton(string text, bool selected)
    {
        var button = new WpfButton
        {
            Content = text,
            Height = ShellChrome.ActionButtonHeight,
            MinWidth = 88,
            Padding = new Thickness(12, 0, 12, 0),
            Margin = new Thickness(0, 0, 8, 0),
            Cursor = System.Windows.Input.Cursors.Hand,
            FontFamily = ShellChrome.BodyFont,
            FontSize = 14
        };
        PaintModeButton(button, selected);
        return button;
    }

    private static void PaintModeButton(WpfButton button, bool selected)
    {
        button.Background = selected ? ShellChrome.Accent : ShellChrome.Card;
        button.Foreground = selected ? WpfBrushes.White : ShellChrome.TextPrimary;
        button.BorderBrush = selected ? ShellChrome.Accent : ShellChrome.ButtonBorder;
        button.BorderThickness = new Thickness(1);
    }

    private WpfButton LinkButton(string text, Action click)
    {
        var button = new WpfButton
        {
            Content = text,
            Margin = new Thickness(0, 10, 0, 0),
            Padding = new Thickness(0),
            Background = WpfBrushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = ShellChrome.Accent,
            HorizontalAlignment = WpfHorizontalAlignment.Left,
            Cursor = System.Windows.Input.Cursors.Hand,
            FontFamily = ShellChrome.BodyFont,
            FontSize = 14
        };
        button.Click += (_, _) => click();
        return button;
    }

    private static Border BarTrack() => new()
    {
        Height = 8,
        Background = Brush("#EDEDED"),
        CornerRadius = new CornerRadius(4),
        Margin = new Thickness(0, 10, 0, 0),
        ClipToBounds = true
    };

    private static Border BarFill() => new()
    {
        Height = 8,
        Background = ShellChrome.Accent,
        CornerRadius = new CornerRadius(4),
        HorizontalAlignment = WpfHorizontalAlignment.Left,
        Width = 0
    };

    private static TextBlock ValueText(string text, double size, System.Windows.Media.Brush foreground, bool semiBold = false) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = semiBold ? FontWeights.SemiBold : FontWeights.Normal,
        Foreground = foreground,
        TextWrapping = TextWrapping.Wrap
    };

    private string Waiting() => "…";

    private string T(string english) => AppLanguage.ForLanguage(english, _norwegian ? "no" : "en");

    private static SolidColorBrush Brush(string hex)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        return brush;
    }
}
