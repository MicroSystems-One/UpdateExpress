using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using UpdateExpress.Services;
using WpfPoint = System.Windows.Point;
using WpfSize = System.Windows.Size;

namespace UpdateExpress;

public partial class NetworkStabilityWindow : Window
{
    private readonly MainWindow _owner;
    private CancellationTokenSource? _run;
    private bool _detachOnClose = true;
    private bool _norwegian;
    private NetworkStabilityResult? _lastResult;
    private NetworkStabilityProgress? _lastProgress;
    private WanIdentity _wanIdentity;
    private bool _wanIpResolved;

    public NetworkStabilityWindow(MainWindow owner)
    {
        _owner = owner;
        InitializeComponent();
        AppIcon.Apply(this);
        FontFamily = ShellChrome.BodyFont;
        FontSize = 14;
        FitToWorkArea();
        Owner = owner;
        ApplyAppearance();
        Loaded += (_, _) =>
        {
            FitToWorkArea();
            ApplyAppearance();
            ApplyLanguage(_owner.ScheduleLanguageIsNorwegian());
            if (_lastResult is null && _run is null)
                ShowIdle();
            _ = LoadWanIpAsync();
        };
    }

    /// <summary>
    /// Open as large as the work area allows. Min sizes shrink with the work area
    /// so Start and Close stay above the taskbar on a short screen.
    /// </summary>
    private void FitToWorkArea()
    {
        var area = SystemParameters.WorkArea;
        double maxWidth = Math.Max(640, area.Width - 16);
        double maxHeight = Math.Max(480, area.Height - 16);
        MinWidth = Math.Min(900, maxWidth);
        MinHeight = Math.Min(520, maxHeight);
        Width = Math.Min(Math.Max(double.IsNaN(Width) ? MinWidth : Width, MinWidth), maxWidth);
        Height = maxHeight;
        if (!double.IsNaN(Left) && Left + Width > area.Right)
            Left = Math.Max(area.Left, area.Right - Width);
        if (!double.IsNaN(Top) && Top + Height > area.Bottom)
            Top = Math.Max(area.Top, area.Bottom - Height);
        if (!double.IsNaN(Top) && Top < area.Top) Top = area.Top;
        if (!double.IsNaN(Left) && Left < area.Left) Left = area.Left;
    }

    private async Task LoadWanIpAsync()
    {
        try
        {
            _wanIdentity = await WanIpLookup.LookupAsync(CancellationToken.None).ConfigureAwait(true);
        }
        catch
        {
            _wanIdentity = default;
        }
        _wanIpResolved = true;
        WanIpText.Text = WanIpLookup.FormatLine(_wanIdentity, _owner.ScheduleLanguageIsNorwegian());
    }

    internal void ApplyAppearance()
    {
        AppTheme.EnsureStarted();
        bool dark = AppTheme.IsDark;
        Background = Brush(dark ? "#202020" : "#F7F7F7");
        var primary = Brush(dark ? "#F3F3F3" : "#242424");
        var secondary = Brush(dark ? "#C8C8C8" : "#616161");
        foreach (var block in FindTextBlocks(this))
        {
            if (block.FontWeight == FontWeights.SemiBold && block.FontSize >= 16)
                block.Foreground = primary;
        }
        StatusText.Foreground = secondary;
        WanIpText.Foreground = secondary;
        StartButton.Style = (Style)FindResource("LightPrimaryButton");
        CloseButton.Style = (Style)FindResource("LightSecondaryButton");
        RetestButton.Style = (Style)FindResource("LightPrimaryButton");
        RestoreVisiblePanel();
    }

    /// <summary>Keep the finished report on screen when light/dark appearance changes.</summary>
    private void RestoreVisiblePanel()
    {
        if (_run is null && _lastResult is { Succeeded: true })
        {
            ShowResults(_lastResult);
            return;
        }
        if (_run is not null && _lastProgress is NetworkStabilityProgress live)
            ApplyLive(live);
    }

    internal void ApplyLanguage(bool norwegian)
    {
        _norwegian = norwegian;
        string T(string key) => AppLanguage.ForLanguage(key, norwegian ? "no" : "en");
        Title = T("Internet stability test");
        IdleTitleText.Text = T("Internet stability test");
        IdleSubtitleText.Text = T("Measures latency, jitter, packet loss, disconnects, and latency under download and upload load.");
        LiveTitleText.Text = T("Testing your connection");
        LiveSubtitleText.Text = T("Watch each measurement settle as the test runs");
        LiveBusyHeading.Text = T("Latency while your connection is busy");
        LiveLatencyLabel.Text = T("Latency");
        LiveJitterLabel.Text = T("Jitter");
        LiveLossLabel.Text = T("Packet loss");
        LiveDisconnectLabel.Text = T("Disconnects");
        LiveSpikeLabel.Text = T("Spikes");
        LiveIdleLabel.Text = T("Idle baseline");
        LiveDownLabel.Text = T("Download load");
        LiveUpLabel.Text = T("Upload load");
        ReportTitleText.Text = T("Stability report");
        ActivityHeading.Text = T("Scores by activity");
        MetricsHeading.Text = T("Metrics");
        ResultMedianLabel.Text = T("Median latency");
        ResultJitterLabel.Text = T("Jitter (average)");
        ResultAverageLabel.Text = T("Average");
        ResultP95Label.Text = T("P95");
        ResultP99Label.Text = T("P99");
        ResultLossLabel.Text = T("Packet loss");
        ResultMinLabel.Text = T("Minimum");
        ResultMaxLabel.Text = T("Maximum");
        ResultSpikeLabel.Text = T("Latency spikes");
        ResultDisconnectLabel.Text = T("Disconnects");
        LoadHeading.Text = T("Latency under load");
        ResultIdleLabel.Text = T("Idle baseline");
        ResultDownLabel.Text = T("Download load");
        ResultUpLabel.Text = T("Upload load");
        LoadExplainText.Text = T("Latency rises while the network is busy. Small increases are normal.");
        CloseButton.Content = T("Close");
        RetestButton.Content = T("Test again");
        if (_run is null)
            StartButton.Content = T("Start test");
        else
            StartButton.Content = T("Measuring…");
        LivePingTargetText.Text = string.Format(CultureInfo.InvariantCulture, T("Pinging {0}"), NetworkStabilityTest.PingHost);
        WanIpText.Text = _wanIpResolved
            ? WanIpLookup.FormatLine(_wanIdentity, norwegian)
            : T("Looking up WAN IP…");
        if (_lastProgress is NetworkStabilityProgress progress && LivePanel.Visibility == Visibility.Visible)
            ApplyLive(progress);
        if (_lastResult is not null && ResultsPanel.Visibility == Visibility.Visible)
            ShowResults(_lastResult);
        else if (IdlePanel.Visibility == Visibility.Visible)
            StatusText.Text = T("Press Start to measure internet stability.");
    }

    private void Window_Closed(object sender, EventArgs e)
    {
        _run?.Cancel();
        if (_detachOnClose)
            _owner.DetachNetworkStabilityWindow(this);
    }

    internal void SuppressDetach() => _detachOnClose = false;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        if (_run is not null) return;
        _norwegian = _owner.ScheduleLanguageIsNorwegian();
        _run = new CancellationTokenSource();
        _lastResult = null;
        StartButton.IsEnabled = false;
        RetestButton.IsEnabled = false;
        StartButton.Content = T("Measuring…");
        ShowLive();
        ResetLive();
        StatusText.Text = T("Measuring idle ping…");

        var progress = new Progress<NetworkStabilityProgress>(OnProgress);
        NetworkStabilityResult result;
        try
        {
            result = await NetworkStabilityTest.RunAsync(progress, _run.Token).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            result = new NetworkStabilityResult { Error = ex.Message };
        }
        finally
        {
            _run.Dispose();
            _run = null;
            StartButton.IsEnabled = true;
            RetestButton.IsEnabled = true;
            StartButton.Content = T("Start test");
        }

        _lastResult = result;
        ShowResults(result);
    }

    private void OnProgress(NetworkStabilityProgress progress)
    {
        _lastProgress = progress;
        ApplyLive(progress);
    }

    private void ApplyLive(NetworkStabilityProgress progress)
    {
        ShowLive();
        int expected = Math.Max(1, progress.ExpectedSamples);
        double percent = Math.Clamp(progress.CompletedSamples * 100.0 / expected, 0, 100);
        LivePercentText.Text = $"{percent:0}%";
        int remain = Math.Max(0, expected - progress.CompletedSamples);
        LiveRemainText.Text = string.Format(CultureInfo.InvariantCulture, T("{0} samples left"), remain);
        LiveProgressBar.Value = percent;
        PhaseChipText.Text = T(PhaseKey(progress.Phase));
        StatusText.Text = T(PhaseStatusKey(progress.Phase));
        PaintPhaseBars(progress.Phase);

        var metrics = progress.Metrics;
        int score = metrics?.Score ?? 0;
        DrawScoreRing(LiveScoreCanvas, score, metrics is null ? "Score" : "Score");
        if (metrics is null) return;

        LiveLatencyValue.Text = FormatMs(metrics.MedianLatencyMs);
        LiveLatencyDetail.Text = metrics.AverageLatencyMs is double avg
            ? string.Format(CultureInfo.InvariantCulture, T("average now {0}"), FormatMs(avg))
            : "";
        LiveJitterValue.Text = FormatMs(metrics.JitterMs);
        LiveJitterDetail.Text = metrics.MaxLatencyMs is double max
            ? string.Format(CultureInfo.InvariantCulture, T("max {0}"), FormatMs(max))
            : "";
        LiveLossValue.Text = FormatPercent(metrics.LossPercent);
        LiveLossDetail.Text = string.Format(CultureInfo.InvariantCulture, T("{0} of {1} lost"), metrics.LostCount, metrics.SampleCount);
        LiveDisconnectValue.Text = metrics.DisconnectCount.ToString(CultureInfo.InvariantCulture);
        LiveDisconnectDetail.Text = metrics.DisconnectCount == 0 ? T("None detected") : T("Detected");
        LiveSpikeValue.Text = metrics.SpikeCount.ToString(CultureInfo.InvariantCulture);
        LiveSpikeDetail.Text = string.Format(CultureInfo.InvariantCulture, T("{0} detected"), metrics.SpikeCount);

        LiveIdleValue.Text = FormatMs(metrics.IdleMedianMs);
        LiveIdleDetail.Text = T("median · your baseline");
        LiveDownValue.Text = FormatMs(metrics.DownloadLoadMedianMs);
        LiveDownDetail.Text = DeltaText(metrics.DownloadLoadMedianMs, metrics.IdleMedianMs);
        LiveUpValue.Text = FormatMs(metrics.UploadLoadMedianMs);
        LiveUpDetail.Text = DeltaText(metrics.UploadLoadMedianMs, metrics.IdleMedianMs);
    }

    private void ShowResults(NetworkStabilityResult result)
    {
        if (!result.Succeeded || result.Metrics is not NetworkStabilityMetrics metrics)
        {
            if (result.Metrics is not null && result.Metrics.SampleCount > 0)
            {
                ApplyLive(new NetworkStabilityProgress(NetworkStabilityPhase.Failed, result.Metrics.SampleCount, NetworkStabilityTest.ExpectedSampleCount(), result.Metrics));
            }
            else
            {
                ShowIdle();
            }
            StatusText.Text = LocalizedError(result.Error);
            return;
        }

        IdlePanel.Visibility = Visibility.Collapsed;
        LivePanel.Visibility = Visibility.Collapsed;
        ResultsPanel.Visibility = Visibility.Visible;
        DrawScoreRing(ResultScoreCanvas, metrics.Score, metrics.StatusKey);
        ResultSentenceText.Text = T(NetworkStabilityTest.StatusSentenceKey(metrics.Score));
        FillActivityRows(metrics);

        ResultMedianValue.Text = FormatMs(metrics.MedianLatencyMs);
        ResultMedianDetail.Text = T("The typical response time — resistant to occasional spikes");
        ResultJitterValue.Text = FormatMs(metrics.JitterMs);
        ResultJitterDetail.Text = string.Format(
            CultureInfo.InvariantCulture,
            T("P95 {0} · max {1}"),
            FormatMs(metrics.P95LatencyMs),
            FormatMs(metrics.MaxLatencyMs));
        ResultAverageValue.Text = FormatMs(metrics.AverageLatencyMs);
        ResultP95Value.Text = FormatMs(metrics.P95LatencyMs);
        ResultP95Detail.Text = T("95% of responses were this fast or faster");
        ResultP99Value.Text = FormatMs(metrics.P99LatencyMs);
        ResultP99Detail.Text = T("99% of responses were this fast or faster");
        ResultLossValue.Text = FormatPercent(metrics.LossPercent);
        ResultLossDetail.Text = string.Format(CultureInfo.InvariantCulture, T("{0} of {1} lost"), metrics.LostCount, metrics.SampleCount);
        ResultMinValue.Text = FormatMs(metrics.MinLatencyMs);
        ResultMaxValue.Text = FormatMs(metrics.MaxLatencyMs);
        ResultSpikeValue.Text = metrics.SpikeCount.ToString(CultureInfo.InvariantCulture);
        ResultDisconnectValue.Text = metrics.DisconnectCount.ToString(CultureInfo.InvariantCulture);
        ResultDisconnectDetail.Text = metrics.DisconnectCount == 0 ? T("None detected") : T("Detected");
        ResultIdleValue.Text = FormatMs(metrics.IdleMedianMs);
        ResultDownValue.Text = FormatMs(metrics.DownloadLoadMedianMs);
        ResultDownDetail.Text = DeltaText(metrics.DownloadLoadMedianMs, metrics.IdleMedianMs);
        ResultUpValue.Text = FormatMs(metrics.UploadLoadMedianMs);
        ResultUpDetail.Text = DeltaText(metrics.UploadLoadMedianMs, metrics.IdleMedianMs);
        StatusText.Text = string.Format(
            CultureInfo.InvariantCulture,
            T("Done. {0} samples, score {1}."),
            metrics.SampleCount,
            metrics.Score);
    }

    private void FillActivityRows(NetworkStabilityMetrics metrics)
    {
        ActivityRows.Children.Clear();
        AddActivityRow("Overall", "overall", metrics.OverallScore, metrics);
        AddActivityRow("Online games", "games", metrics.GamesScore, metrics);
        AddActivityRow("Video calls", "video", metrics.VideoCallsScore, metrics);
        AddActivityRow("Streaming", "streaming", metrics.StreamingScore, metrics);
        AddActivityRow("Work from home", "work", metrics.WorkFromHomeScore, metrics);
    }

    private void AddActivityRow(string titleKey, string activity, int score, NetworkStabilityMetrics metrics)
    {
        bool dark = AppTheme.IsDark;
        var row = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
        var header = new DockPanel();
        header.Children.Add(new TextBlock
        {
            Text = string.Format(CultureInfo.InvariantCulture, T("{0} / 100"), score),
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush(dark ? "#F3F3F3" : "#242424"),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right
        });
        DockPanel.SetDock(header.Children[0], Dock.Right);
        header.Children.Add(new TextBlock
        {
            Text = T(titleKey),
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush(dark ? "#F3F3F3" : "#242424")
        });
        row.Children.Add(header);

        var barHost = new Grid { Height = 6, Margin = new Thickness(0, 2, 0, 2) };
        barHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(score, 0.01), GridUnitType.Star) });
        barHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(100 - score, 0.01), GridUnitType.Star) });
        var fill = new Border
        {
            Height = 6,
            CornerRadius = new CornerRadius(3),
            Background = Brush(NetworkStabilityTest.ScoreColorHex(score, dark))
        };
        var track = new Border
        {
            Height = 6,
            CornerRadius = new CornerRadius(3),
            Background = Brush(dark ? "#3F3F3F" : "#E5E5E5")
        };
        Grid.SetColumn(track, 0);
        Grid.SetColumnSpan(track, 2);
        Grid.SetColumn(fill, 0);
        barHost.Children.Add(track);
        barHost.Children.Add(fill);
        row.Children.Add(barHost);

        string factor = T(NetworkStabilityTest.DominantFactorKey(activity, metrics));
        row.Children.Add(new TextBlock
        {
            Text = string.Format(CultureInfo.InvariantCulture, T(NetworkStabilityTest.ActivityReasonKey(activity)), factor),
            Foreground = Brush(dark ? "#C8C8C8" : "#616161"),
            FontSize = 13,
            TextWrapping = TextWrapping.Wrap
        });
        ActivityRows.Children.Add(row);
    }

    private void DrawScoreRing(Canvas canvas, int score, string statusKey)
    {
        canvas.Children.Clear();
        double size = canvas.Width;
        double cx = size / 2;
        double cy = size / 2;
        double radius = (size / 2) - 10;
        bool dark = AppTheme.IsDark;
        canvas.Children.Add(CreateArc(cx, cy, radius, 225, 225 - 270, ParseColor(dark ? "#3F3F3F" : "#E5E5E5"), 10));
        double sweep = 270 * Math.Clamp(score, 0, 100) / 100.0;
        if (sweep > 0.5)
            canvas.Children.Add(CreateArc(cx, cy, radius, 225, 225 - sweep, ParseColor(NetworkStabilityTest.ScoreColorHex(score, dark)), 10));

        var value = new TextBlock
        {
            Text = score.ToString(CultureInfo.InvariantCulture),
            FontSize = 28,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush(dark ? "#F3F3F3" : "#242424"),
            Width = size,
            TextAlignment = TextAlignment.Center
        };
        Canvas.SetTop(value, cy - 28);
        canvas.Children.Add(value);
        var caption = new TextBlock
        {
            Text = T(statusKey),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush(dark ? "#C8C8C8" : "#616161"),
            Width = size,
            TextAlignment = TextAlignment.Center
        };
        Canvas.SetTop(caption, cy + 6);
        canvas.Children.Add(caption);
    }

    private void ShowIdle()
    {
        IdlePanel.Visibility = Visibility.Visible;
        LivePanel.Visibility = Visibility.Collapsed;
        ResultsPanel.Visibility = Visibility.Collapsed;
    }

    private void ShowLive()
    {
        IdlePanel.Visibility = Visibility.Collapsed;
        LivePanel.Visibility = Visibility.Visible;
        ResultsPanel.Visibility = Visibility.Collapsed;
    }

    private void ResetLive()
    {
        _lastProgress = null;
        LivePercentText.Text = "0%";
        LiveRemainText.Text = "";
        LiveProgressBar.Value = 0;
        foreach (var block in new[]
                 {
                     LiveLatencyValue, LiveJitterValue, LiveLossValue, LiveDisconnectValue, LiveSpikeValue,
                     LiveIdleValue, LiveDownValue, LiveUpValue
                 })
            block.Text = "—";
        DrawScoreRing(LiveScoreCanvas, 0, "Score");
        PaintPhaseBars(NetworkStabilityPhase.IdlePing);
    }

    private void PaintPhaseBars(NetworkStabilityPhase phase)
    {
        bool dark = AppTheme.IsDark;
        string idle = dark ? "#3F3F3F" : "#E5E5E5";
        string active = "#005FB8";
        string done = dark ? "#66BB6A" : "#1B7F3A";
        PhaseIdleBar.Background = Brush(phase == NetworkStabilityPhase.IdlePing ? active : phase is NetworkStabilityPhase.DownloadLoad or NetworkStabilityPhase.UploadLoad or NetworkStabilityPhase.Done ? done : idle);
        PhaseDownBar.Background = Brush(phase == NetworkStabilityPhase.DownloadLoad ? active : phase is NetworkStabilityPhase.UploadLoad or NetworkStabilityPhase.Done ? done : idle);
        PhaseUpBar.Background = Brush(phase == NetworkStabilityPhase.UploadLoad ? active : phase == NetworkStabilityPhase.Done ? done : idle);
    }

    private string DeltaText(double? loaded, double? idle)
    {
        if (loaded is not double load || idle is not double baseline) return "";
        double delta = load - baseline;
        string signed = delta >= 0 ? $"+{delta:0} " + T("ms") : $"{delta:0} " + T("ms");
        return string.Format(CultureInfo.InvariantCulture, T("{0} vs idle"), signed);
    }

    private string FormatMs(double? value) =>
        value is double ms ? $"{ms:0.0} {T("ms")}" : "—";

    private string FormatPercent(double value) =>
        $"{value:0.0} %";

    private string LocalizedError(string? error)
    {
        if (string.Equals(error, "Cancelled", StringComparison.Ordinal))
            return T("Cancelled");
        if (string.Equals(error, "No ping replies during the idle baseline.", StringComparison.Ordinal))
            return T("No ping replies during the idle baseline.");
        return string.IsNullOrWhiteSpace(error) ? T("Measurement failed.") : error;
    }

    private static string PhaseKey(NetworkStabilityPhase phase) => phase switch
    {
        NetworkStabilityPhase.DownloadLoad => "Download load",
        NetworkStabilityPhase.UploadLoad => "Upload load",
        NetworkStabilityPhase.Done => "Done",
        _ => "Idle ping"
    };

    private static string PhaseStatusKey(NetworkStabilityPhase phase) => phase switch
    {
        NetworkStabilityPhase.DownloadLoad => "Measuring latency during download…",
        NetworkStabilityPhase.UploadLoad => "Measuring latency during upload…",
        _ => "Measuring idle ping…"
    };

    private string T(string key) => AppLanguage.ForLanguage(key, _norwegian ? "no" : "en");

    private static IEnumerable<TextBlock> FindTextBlocks(DependencyObject root)
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is TextBlock block) yield return block;
            foreach (var nested in FindTextBlocks(child))
                yield return nested;
        }
    }

    private static Path CreateArc(double cx, double cy, double r, double startDeg, double endDeg, Color color, double thickness)
    {
        return new Path
        {
            Data = ArcGeometry(cx, cy, r, startDeg, endDeg),
            Stroke = new SolidColorBrush(color),
            StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        };
    }

    private static PathGeometry ArcGeometry(double cx, double cy, double r, double startDeg, double endDeg)
    {
        double startRad = startDeg * Math.PI / 180.0;
        double endRad = endDeg * Math.PI / 180.0;
        WpfPoint start = new(cx + Math.Cos(startRad) * r, cy - Math.Sin(startRad) * r);
        WpfPoint end = new(cx + Math.Cos(endRad) * r, cy - Math.Sin(endRad) * r);
        double sweep = Math.Abs(startDeg - endDeg);
        if (sweep < 0.05)
            end = new WpfPoint(start.X + 0.01, start.Y);
        var fig = new PathFigure { StartPoint = start, IsClosed = false };
        fig.Segments.Add(new ArcSegment
        {
            Point = end,
            Size = new WpfSize(r, r),
            SweepDirection = SweepDirection.Clockwise,
            IsLargeArc = sweep > 180,
            IsStroked = true
        });
        var geo = new PathGeometry();
        geo.Figures.Add(fig);
        return geo;
    }

    private static SolidColorBrush Brush(string hex) => new(ParseColor(hex));

    private static Color ParseColor(string hex) =>
        (Color)System.Windows.Media.ColorConverter.ConvertFromString(hex)!;
}
