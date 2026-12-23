using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using UpdateExpress.Services;
using WpfPoint = System.Windows.Point;
using WpfSize = System.Windows.Size;

namespace UpdateExpress;

public partial class NetworkInternetView : System.Windows.Controls.UserControl
{
    private const double Cx = 210;
    private const double Cy = 196;
    private const double Radius = 148;
    private const double ArcThickness = 26;
    private const double NeedleLength = 112;
    private const int FineTickCount = 54;

    private static readonly Color Cyan = Color.FromRgb(0x00, 0x5F, 0xB8);
    private Color _labelColor = Color.FromRgb(0x61, 0x61, 0x61);
    private Color _dotOff = Color.FromRgb(0xD0, 0xD0, 0xD0);
    private Color _valueColor = Color.FromRgb(0x24, 0x24, 0x24);
    private double _lastMbps;
    private int _browsingRating;
    private int _gamingRating;
    private int _streamingRating;
    private int _videoRating;

    private readonly MainWindow _owner;
    private CancellationTokenSource? _run;
    private bool _norwegian;
    private Polygon? _needle;
    private Ellipse? _hub;
    private TextBlock? _gaugeUnit;
    private NetworkInternetResult? _lastResult;
    private NetworkInternetProgress? _lastProgress;
    private WanIdentity _wanIdentity;
    private bool _wanIpResolved;
    private bool _hostedByHealthCheck;

    public NetworkInternetView(MainWindow owner)
    {
        _owner = owner;
        InitializeComponent();
        FontFamily = ShellChrome.BodyFont;
        FontSize = 14;
        // The main-window header already shows this page name.
        TitleText.Visibility = Visibility.Collapsed;
        ApplyAppearance();
        Loaded += (_, _) =>
        {
            ApplyAppearance();
            ApplyLanguage(_owner.ScheduleLanguageIsNorwegian());
            EnsureActivityDots();
            RefreshHistoryUi();
            if (_hostedByHealthCheck)
                ShowLive();
            else if (_lastResult is null && _run is null)
                ShowIdle();
            _ = LoadWanIpAsync();
        };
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
        WanIpText.Text = HeaderWanLine(_wanIdentity, _owner.ScheduleLanguageIsNorwegian());
    }

    internal void ApplyAppearance()
    {
        AppTheme.EnsureStarted();
        bool dark = AppTheme.IsDark;
        Background = Brush(dark ? "#202020" : "#F7F7F7");
        _valueColor = ParseColor(dark ? "#F3F3F3" : "#242424");
        _labelColor = ParseColor(dark ? "#C8C8C8" : "#616161");
        _dotOff = ParseColor(dark ? "#3F3F3F" : "#D0D0D0");
        var primary = new SolidColorBrush(_valueColor);
        var secondary = new SolidColorBrush(_labelColor);
        TitleText.Foreground = primary;
        SubtitleText.Foreground = secondary;
        WanIpText.Foreground = secondary;
        StatusText.Foreground = secondary;
        UnitText.Foreground = secondary;
        if (MbpsText.Text == "—")
            MbpsText.Foreground = primary;
        StartButton.Style = (Style)FindResource("LightPrimaryButton");
        CloseButton.Style = (Style)FindResource("LightSecondaryButton");
        foreach (var border in FindMetricCards(this))
        {
            border.Background = Brush(dark ? "#2C2C2C" : "#FFFFFF");
            border.BorderBrush = Brush(dark ? "#3F3F3F" : "#F0F0F0");
        }
        ResultDownloadCard.Background = Brush(dark ? "#2C2C2C" : "#FFFFFF");
        ResultDownloadCard.BorderBrush = Brush(dark ? "#3F3F3F" : "#F0F0F0");
        ResultUploadCard.Background = Brush(dark ? "#2C2C2C" : "#FFFFFF");
        ResultUploadCard.BorderBrush = Brush(dark ? "#3F3F3F" : "#F0F0F0");
        ResultScoreCard.Background = Brush(dark ? "#2C2C2C" : "#FFFFFF");
        ResultScoreCard.BorderBrush = Brush(dark ? "#3F3F3F" : "#F0F0F0");
        BrowsingLabel.Foreground = secondary;
        GamingLabel.Foreground = secondary;
        StreamingLabel.Foreground = secondary;
        VideoLabel.Foreground = secondary;
        DrawGaugeBase();
        SetGaugeValue(_lastMbps);
        ApplyStoredActivityRatings();
        RestoreVisiblePanel();
    }

    /// <summary>Keep the finished report on screen when light/dark appearance changes.</summary>
    private void RestoreVisiblePanel()
    {
        if (_hostedByHealthCheck)
        {
            if (_lastProgress is NetworkInternetProgress hostedLive)
                ApplyLive(hostedLive);
            else
                ShowLive();
            return;
        }
        if (_run is null && _lastResult is { Succeeded: true })
        {
            ShowResults(_lastResult);
            return;
        }
        if (_run is not null && _lastProgress is NetworkInternetProgress live)
            ApplyLive(live);
    }

    internal void ApplyLanguage(bool norwegian)
    {
        _norwegian = norwegian;
        TitleText.Text = T("Internet test");
        SubtitleText.Text = T("Measures download and upload speed, response time without load, response time during download and upload, and connection stability in one run.");
        UnitText.Text = T("Mbps");
        ResultDownloadUnit.Text = T("Mbps");
        ResultUploadUnit.Text = T("Mbps");
        if (_gaugeUnit is not null)
            _gaugeUnit.Text = T("Mbps");
        ResultDownloadLabel.Text = T("Download");
        ResultUploadLabel.Text = T("Upload");
        ResultIdlePingLabel.Text = T("Response time (without load)");
        ResultDownPingLabel.Text = T("Response time during download (under load)");
        ResultUpPingLabel.Text = T("Response time during upload (under load)");
        BrowsingLabel.Text = T("Browsing");
        GamingLabel.Text = T("Gaming");
        StreamingLabel.Text = T("Streaming");
        VideoLabel.Text = T("Video");
        LiveTitleText.Text = T("Testing the internet connection");
        LiveBusyHeading.Text = T("When the connection is under load");
        LiveLatencyLabel.Text = T("Response time\n(without load)");
        LiveJitterLabel.Text = T("Variation in response time\n(Jitter)");
        LiveLossLabel.Text = T("Packet loss");
        LiveDisconnectLabel.Text = T("Connection interruptions");
        LiveSpikeLabel.Text = T("Delay spikes\n(highest response time)");
        LiveIdleLabel.Text = T("Response time\n(reference before load)");
        LiveDownLabel.Text = T("Response time during download\n(under load)");
        LiveUpLabel.Text = T("Response time during upload\n(under load)");
        LiveSpeedPingLabel.Text = T("Response time\n(without load)");
        if (_run is null)
            PhaseChipText.Text = T("Without load");
        LiveSpeedDownLabel.Text = T("Response time during download\n(under load)");
        LiveSpeedUpLabel.Text = T("Response time during upload\n(under load)");
        ReportTitleText.Text = T("Stability report");
        ActivityHeading.Text = T("Scores by activity");
        MetricsHeading.Text = T("Metrics");
        ResultMedianLabel.Text = T("Median response time");
        ResultJitterLabel.Text = T("Variation in response time (Jitter)");
        ResultAverageLabel.Text = T("Average");
        ResultP95Label.Text = T("P95");
        ResultP99Label.Text = T("P99");
        ResultLossLabel.Text = T("Packet loss");
        ResultMinLabel.Text = T("Minimum");
        ResultMaxLabel.Text = T("Maximum");
        ResultSpikeLabel.Text = T("Delay spikes (highest response time)");
        ResultDisconnectLabel.Text = T("Connection interruptions");
        LoadHeading.Text = T("Response time under load");
        ResultIdleLabel.Text = T("Response time (reference before load)");
        ResultDownLabel.Text = T("Response time during download (under load)");
        ResultUpLabel.Text = T("Response time during upload (under load)");
        LoadExplainText.Text = T("Response time rises while the network is busy. Small increases are normal.");
        if (HistoryHeading is not null)
            HistoryHeading.Text = T("Last 5 measurements");
        if (HistoryWhenHeader is not null)
            HistoryWhenHeader.Text = T("When");
        if (HistoryDownHeader is not null)
            HistoryDownHeader.Text = T("Download");
        if (HistoryUpHeader is not null)
            HistoryUpHeader.Text = T("Upload");
        if (HistoryPingHeader is not null)
            HistoryPingHeader.Text = T("Response time (without load)");
        if (HistoryScoreHeader is not null)
            HistoryScoreHeader.Text = T("Score");
        if (HistoryEmptyText is not null)
            HistoryEmptyText.Text = T("No saved measurements yet.");
        CloseButton.Content = T("Close");
        bool measuring = _run is not null || _hostedByHealthCheck;
        if (!measuring)
            StartButton.Content = T("Start test");
        else
            StartButton.Content = T("Measuring…");
        StartButton.IsEnabled = !measuring;
        WanIpText.Text = _wanIpResolved
            ? HeaderWanLine(_wanIdentity, norwegian)
            : T("Looking up WAN IP…");
        if (_lastProgress is NetworkInternetProgress progress && LivePanel.Visibility == Visibility.Visible && measuring)
            ApplyLive(progress);
        if (_lastResult is not null && ResultsPanel.Visibility == Visibility.Visible)
            ShowResults(_lastResult);
        else if (!measuring && ResultsPanel.Visibility != Visibility.Visible)
            StatusText.Text = T("Press Start to run the internet test.");
        else if (_hostedByHealthCheck && _lastProgress is null)
            StatusText.Text = T("Measuring response time without load…");
        RefreshHistoryUi();
    }

    /// <summary>
    /// Show the same live internet-test panel used on the dedicated page.
    /// The health check owns the measurement and feeds progress here.
    /// </summary>
    internal void BeginHostedLiveDisplay()
    {
        _hostedByHealthCheck = true;
        _norwegian = _owner.ScheduleLanguageIsNorwegian();
        ApplyLanguage(_norwegian);
        ApplyAppearance();
        _lastResult = null;
        StartButton.IsEnabled = false;
        StartButton.Content = T("Measuring…");
        ShowLive();
        ResetLive();
        StatusText.Text = T("Measuring response time without load…");
        SetPhaseIcon(download: true);
        SetGaugeValue(0);
    }

    internal void ApplyHostedLiveProgress(NetworkInternetProgress progress)
    {
        if (!_hostedByHealthCheck) return;
        OnProgress(progress);
    }

    internal void EndHostedLiveDisplay()
    {
        if (!_hostedByHealthCheck) return;
        _hostedByHealthCheck = false;
        StartButton.IsEnabled = true;
        StartButton.Content = T("Start test");
    }

    private void View_Unloaded(object sender, RoutedEventArgs e)
    {
        // Leaving the page does not cancel a running test; the result stays on this view.
    }

    internal void CancelRunningTest() => _run?.Cancel();

    /// <summary>Puts Start on the page title line. The view keeps the same button and click handler.</summary>
    internal void PlaceStartButtonOnTitleLine(System.Windows.Controls.Panel host)
    {
        if (!ReferenceEquals(StartButton.Parent, host))
        {
            if (StartButton.Parent is System.Windows.Controls.Panel parent)
                parent.Children.Remove(StartButton);
            host.Children.Add(StartButton);
        }

        StartButton.ClearValue(DockPanel.DockProperty);
        StartButton.Margin = new Thickness(6, 0, 0, 0);
        StartButton.VerticalAlignment = System.Windows.VerticalAlignment.Center;
        StartButton.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;
        StartButtonRow.Visibility = CloseButton.Visibility == Visibility.Visible
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    internal void RestoreStartButtonToView()
    {
        if (!ReferenceEquals(StartButton.Parent, StartButtonRow))
        {
            if (StartButton.Parent is System.Windows.Controls.Panel parent)
                parent.Children.Remove(StartButton);
            DockPanel.SetDock(StartButton, Dock.Left);
            StartButton.Margin = new Thickness(0);
            StartButton.ClearValue(HorizontalAlignmentProperty);
            StartButton.ClearValue(VerticalAlignmentProperty);
            StartButtonRow.Children.Add(StartButton);
        }

        StartButtonRow.Visibility = Visibility.Visible;
    }

    private void Close_Click(object sender, RoutedEventArgs e) { }

    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        if (_run is not null || _hostedByHealthCheck) return;
        _norwegian = _owner.ScheduleLanguageIsNorwegian();
        _run = new CancellationTokenSource();
        _lastResult = null;
        StartButton.IsEnabled = false;
        StartButton.Content = T("Measuring…");
        ShowLive();
        ResetLive();
        StatusText.Text = T("Measuring response time without load…");
        SetPhaseIcon(download: true);
        SetGaugeValue(0);

        var progress = new Progress<NetworkInternetProgress>(OnProgress);
        NetworkInternetResult result;
        try
        {
            result = await NetworkInternetTest.RunAsync(progress, _run.Token).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            result = new NetworkInternetResult { Error = ex.Message };
        }
        finally
        {
            _run.Dispose();
            _run = null;
            StartButton.IsEnabled = true;
            StartButton.Content = T("Start test");
        }

        _lastResult = result;
        if (result.Succeeded)
        {
            NetworkInternetHistoryStore.Remember(
                result,
                wanIp: _wanIdentity.Ip,
                isp: _wanIdentity.Provider);
        }
        ShowResults(result);
        RefreshHistoryUi();
    }

    private void OnProgress(NetworkInternetProgress progress)
    {
        _lastProgress = progress;
        ApplyLive(progress);
    }

    private void ApplyLive(NetworkInternetProgress progress)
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

        if (progress.Phase == NetworkInternetPhase.Upload)
            SetPhaseIcon(download: false);
        else
            SetPhaseIcon(download: true);

        if (progress.LiveMbps is double mbps)
            ApplyLiveMbps(mbps);

        LiveSpeedPingValue.Text = FormatMs(progress.IdlePingMs);
        LiveSpeedDownValue.Text = FormatMs(progress.DownloadLatencyMs);
        LiveSpeedUpValue.Text = FormatMs(progress.UploadLatencyMs);

        var metrics = progress.Metrics;
        if (metrics is null) return;

        LiveLatencyValue.Text = FormatMs(metrics.MedianLatencyMs);
        LiveJitterValue.Text = FormatMs(metrics.JitterMs);
        LiveLossValue.Text = FormatPercent(metrics.LossPercent);
        LiveDisconnectValue.Text = metrics.DisconnectCount.ToString(CultureInfo.InvariantCulture);
        LiveSpikeValue.Text = metrics.SpikeCount.ToString(CultureInfo.InvariantCulture);
        LiveIdleValue.Text = FormatMs(metrics.IdleMedianMs);
        LiveDownValue.Text = FormatMs(metrics.DownloadLoadMedianMs);
        LiveUpValue.Text = FormatMs(metrics.UploadLoadMedianMs);
    }

    private void ApplyLiveMbps(double mbps)
    {
        MbpsText.Text = $"{mbps:0.00}";
        MbpsText.Foreground = BrushFromHex(NetworkSpeedTest.ColorForMbps(mbps));
        SetGaugeValue(mbps);
    }

    private void ShowResults(NetworkInternetResult result)
    {
        if (!result.Succeeded)
        {
            ShowLive();
            StatusText.Text = LocalizedError(result.Error ?? result.Speed.Error ?? result.Stability.Error);
            return;
        }

        var speed = result.Speed;
        LivePanel.Visibility = Visibility.Collapsed;
        BodyScroll.Visibility = Visibility.Collapsed;
        ResultsPanel.Visibility = Visibility.Visible;

        ResultDownloadValue.Text = speed.DownloadMbps is double d ? $"{d:0.00}" : "—";
        ResultUploadValue.Text = speed.UploadMbps is double u ? $"{u:0.00}" : "—";
        IdlePingValue.Text = FormatPing(speed.IdlePingMs);
        DownPingValue.Text = FormatPing(speed.DownloadLatencyMs);
        UpPingValue.Text = FormatPing(speed.UploadLatencyMs);
        _browsingRating = SpeedActivityRating("browsing", speed);
        _gamingRating = SpeedActivityRating("gaming", speed);
        _streamingRating = SpeedActivityRating("streaming", speed);
        _videoRating = SpeedActivityRating("video", speed);
        ApplyStoredActivityRatings();

        double downMb = speed.BytesDownloaded / (1024.0 * 1024.0);
        double upMb = speed.BytesUploaded / (1024.0 * 1024.0);
        if (result.Stability.Succeeded && result.Stability.Metrics is { } metrics)
        {
            DrawScoreRing(ResultScoreCanvas, metrics.Score, metrics.StatusKey);
            ResultSentenceText.Text = T(NetworkStabilityTest.StatusSentenceKey(metrics.Score));
            FillActivityRows(metrics);

            ResultMedianValue.Text = FormatMs(metrics.MedianLatencyMs);
            ResultJitterValue.Text = FormatMs(metrics.JitterMs);
            ResultAverageValue.Text = FormatMs(metrics.AverageLatencyMs);
            ResultP95Value.Text = FormatMs(metrics.P95LatencyMs);
            ResultP99Value.Text = FormatMs(metrics.P99LatencyMs);
            ResultLossValue.Text = FormatPercent(metrics.LossPercent);
            ResultLossDetail.Text = string.Format(CultureInfo.InvariantCulture, T("{0} of {1} lost"), metrics.LostCount, metrics.SampleCount);
            ResultMinValue.Text = FormatMs(metrics.MinLatencyMs);
            ResultMaxValue.Text = FormatMs(metrics.MaxLatencyMs);
            ResultSpikeValue.Text = metrics.SpikeCount.ToString(CultureInfo.InvariantCulture);
            ResultDisconnectValue.Text = metrics.DisconnectCount.ToString(CultureInfo.InvariantCulture);
            ResultDisconnectDetail.Text = metrics.DisconnectCount == 0 ? T("None detected") : T("Detected");
            ResultIdleValue.Text = FormatMs(metrics.IdleMedianMs);
            ResultIdleDetail.Text = T("median · your baseline");
            ResultDownValue.Text = FormatMs(metrics.DownloadLoadMedianMs);
            ResultDownDetail.Text = DeltaText(metrics.DownloadLoadMedianMs, metrics.IdleMedianMs);
            ResultUpValue.Text = FormatMs(metrics.UploadLoadMedianMs);
            ResultUpDetail.Text = DeltaText(metrics.UploadLoadMedianMs, metrics.IdleMedianMs);

            StatusText.Text = string.Format(
                CultureInfo.InvariantCulture,
                T("Done. Down {0} MB · Up {1} MB. {2} samples, score {3}."),
                downMb.ToString("0.0", CultureInfo.InvariantCulture),
                upMb.ToString("0.0", CultureInfo.InvariantCulture),
                metrics.SampleCount,
                metrics.Score);
            return;
        }

        ShowUnavailableStability();
        StatusText.Text = string.Format(
            CultureInfo.InvariantCulture,
            T("Done. Down {0} MB · Up {1} MB. Ping and stability unavailable."),
            downMb.ToString("0.0", CultureInfo.InvariantCulture),
            upMb.ToString("0.0", CultureInfo.InvariantCulture));
    }

    private void RefreshHistoryUi()
    {
        if (HistoryItems is null) return;
        HistoryItems.Items.Clear();
        var entries = NetworkInternetHistoryStore.List();
        bool dark = AppTheme.IsDark;
        var primary = Brush(dark ? "#F3F3F3" : "#242424");
        var secondary = Brush(dark ? "#C8C8C8" : "#616161");
        if (HistoryEmptyText is not null)
            HistoryEmptyText.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        foreach (var entry in entries)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });

            void Cell(int col, string text, bool right = false)
            {
                var block = new TextBlock
                {
                    Text = text,
                    FontSize = 12,
                    Foreground = col == 0 ? secondary : primary,
                    HorizontalAlignment = right
                        ? System.Windows.HorizontalAlignment.Right
                        : System.Windows.HorizontalAlignment.Left
                };
                Grid.SetColumn(block, col);
                row.Children.Add(block);
            }

            Cell(0, entry.At.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.CurrentCulture));
            Cell(1, entry.DownloadMbps is double d ? d.ToString("0.##", CultureInfo.CurrentCulture) : "—");
            Cell(2, entry.UploadMbps is double u ? u.ToString("0.##", CultureInfo.CurrentCulture) : "—");
            Cell(3, FormatMs(entry.IdlePingMs));
            Cell(4, (entry.SharedScore ?? entry.StabilityScore)?.ToString(CultureInfo.InvariantCulture) ?? "—", right: true);
            HistoryItems.Items.Add(row);
        }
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
        var row = new StackPanel { Margin = new Thickness(0, 0, 0, 1) };
        var header = new DockPanel();
        header.Children.Add(new TextBlock
        {
            Text = string.Format(CultureInfo.InvariantCulture, T("{0} / 100"), score),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush(dark ? "#F3F3F3" : "#242424"),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right
        });
        DockPanel.SetDock(header.Children[0], Dock.Right);
        header.Children.Add(new TextBlock
        {
            Text = T(titleKey),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush(dark ? "#F3F3F3" : "#242424")
        });
        row.Children.Add(header);

        var barHost = new Grid { Height = 6, Margin = new Thickness(0, 1, 0, 1) };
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
            FontSize = 12,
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
            FontSize = 22,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush(dark ? "#F3F3F3" : "#242424"),
            Width = size,
            TextAlignment = TextAlignment.Center
        };
        Canvas.SetTop(value, cy - 22);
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
        LivePanel.Visibility = Visibility.Visible;
        BodyScroll.Visibility = Visibility.Visible;
        ResultsPanel.Visibility = Visibility.Collapsed;
        ResetLive();
        StatusText.Text = T("Press Start to run the internet test.");
    }

    private void ShowLive()
    {
        LivePanel.Visibility = Visibility.Visible;
        BodyScroll.Visibility = Visibility.Visible;
        ResultsPanel.Visibility = Visibility.Collapsed;
    }

    private void ResetLive()
    {
        _lastProgress = null;
        MbpsText.Text = "—";
        MbpsText.Foreground = new SolidColorBrush(_valueColor);
        LivePercentText.Text = "0%";
        LiveRemainText.Text = "";
        LiveProgressBar.Value = 0;
        foreach (var block in new[]
                 {
                     LiveLatencyValue, LiveJitterValue, LiveLossValue, LiveDisconnectValue, LiveSpikeValue,
                     LiveIdleValue, LiveDownValue, LiveUpValue,
                     LiveSpeedPingValue, LiveSpeedDownValue, LiveSpeedUpValue
                 })
            block.Text = "—";
        _browsingRating = 0;
        _gamingRating = 0;
        _streamingRating = 0;
        _videoRating = 0;
        ApplyStoredActivityRatings();
        PaintPhaseBars(NetworkInternetPhase.IdlePing);
        SetGaugeValue(0);
    }

    private void PaintPhaseBars(NetworkInternetPhase phase)
    {
        bool dark = AppTheme.IsDark;
        string idle = dark ? "#3F3F3F" : "#E5E5E5";
        string active = "#005FB8";
        string done = dark ? "#66BB6A" : "#107C41";
        PhaseIdleBar.Background = Brush(phase == NetworkInternetPhase.IdlePing ? active : phase is NetworkInternetPhase.Download or NetworkInternetPhase.Upload or NetworkInternetPhase.Done ? done : idle);
        PhaseDownBar.Background = Brush(phase == NetworkInternetPhase.Download ? active : phase is NetworkInternetPhase.Upload or NetworkInternetPhase.Done ? done : idle);
        PhaseUpBar.Background = Brush(phase == NetworkInternetPhase.Upload ? active : phase == NetworkInternetPhase.Done ? done : idle);
    }

    private void SetPhaseIcon(bool download)
    {
        PhaseIconBorder.Background = new SolidColorBrush(download ? Cyan : Color.FromRgb(0xCA, 0x50, 0x10));
        PhaseIconPath.Data = Geometry.Parse(download
            ? "M5,1 L5,7 M2,5 L5,8 L8,5"
            : "M5,8 L5,2 M2,4 L5,1 L8,4");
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

    private string FormatPing(double? value) =>
        value is double ms ? $"{ms:0.0} {T("ms")}" : T("Unavailable");

    private static int SpeedActivityRating(string activity, NetworkSpeedResult speed)
    {
        if (speed.IdlePingMs is null && activity != "streaming")
            return 0;
        return NetworkSpeedTest.ActivityRating(activity, speed.DownloadMbps, speed.UploadMbps, speed.IdlePingMs);
    }

    private void ShowUnavailableStability()
    {
        DrawUnavailableScore(ResultScoreCanvas);
        ResultSentenceText.Text = T("Ping and stability unavailable.");
        ActivityRows.Children.Clear();
        ActivityRows.Children.Add(new TextBlock
        {
            Text = T("Unavailable"),
            Foreground = Brush(AppTheme.IsDark ? "#C8C8C8" : "#616161"),
            FontSize = 12
        });

        string unavailable = T("Unavailable");
        ResultMedianValue.Text = unavailable;
        ResultJitterValue.Text = unavailable;
        ResultAverageValue.Text = unavailable;
        ResultP95Value.Text = unavailable;
        ResultP99Value.Text = unavailable;
        ResultLossValue.Text = unavailable;
        ResultLossDetail.Text = "";
        ResultMinValue.Text = unavailable;
        ResultMaxValue.Text = unavailable;
        ResultSpikeValue.Text = unavailable;
        ResultDisconnectValue.Text = unavailable;
        ResultDisconnectDetail.Text = "";
        ResultIdleValue.Text = unavailable;
        ResultIdleDetail.Text = "";
        ResultDownValue.Text = unavailable;
        ResultDownDetail.Text = "";
        ResultUpValue.Text = unavailable;
        ResultUpDetail.Text = "";
    }

    private void DrawUnavailableScore(Canvas canvas)
    {
        canvas.Children.Clear();
        double size = canvas.Width;
        double cx = size / 2;
        double cy = size / 2;
        double radius = (size / 2) - 10;
        bool dark = AppTheme.IsDark;
        canvas.Children.Add(CreateArc(cx, cy, radius, 225, 225 - 270, ParseColor(dark ? "#3F3F3F" : "#E5E5E5"), 10));
        var value = new TextBlock
        {
            Text = "—",
            FontSize = 22,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush(dark ? "#F3F3F3" : "#242424"),
            Width = size,
            TextAlignment = TextAlignment.Center
        };
        Canvas.SetTop(value, cy - 22);
        canvas.Children.Add(value);
        var caption = new TextBlock
        {
            Text = T("Unavailable"),
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brush(dark ? "#C8C8C8" : "#616161"),
            Width = size,
            TextAlignment = TextAlignment.Center
        };
        Canvas.SetTop(caption, cy + 6);
        canvas.Children.Add(caption);
    }

    private string FormatPercent(double value) =>
        $"{value:0.0} %";

    private string LocalizedError(string? error)
    {
        if (string.Equals(error, "Cancelled", StringComparison.Ordinal))
            return T("Cancelled");
        if (string.Equals(error, "No ping replies during response time without load.", StringComparison.Ordinal)
            || string.Equals(error, "No ping replies during the idle line.", StringComparison.Ordinal)
            || string.Equals(error, "No ping replies during the idle baseline.", StringComparison.Ordinal))
            return T("No ping replies during response time without load.");
        if (string.Equals(error, "Measurement failed.", StringComparison.Ordinal))
            return T("Measurement failed.");
        return string.IsNullOrWhiteSpace(error) ? T("Measurement failed.") : error;
    }

    private static string PhaseKey(NetworkInternetPhase phase) => phase switch
    {
        NetworkInternetPhase.Download => "Download load",
        NetworkInternetPhase.Upload => "Upload load",
        NetworkInternetPhase.Done => "Done",
        _ => "Without load"
    };

    private static string PhaseStatusKey(NetworkInternetPhase phase) => phase switch
    {
        NetworkInternetPhase.Download => "Download (~12 s)…",
        NetworkInternetPhase.Upload => "Upload (~12 s)…",
        _ => "Measuring response time without load…"
    };

    private string T(string key) => AppLanguage.ForLanguage(key, _norwegian ? "no" : "en");

    private static string HeaderWanLine(WanIdentity identity, bool norwegian) =>
        WanIpLookup.FormatLine(identity, norwegian).Replace(Environment.NewLine, "   ");

    private void ApplyStoredActivityRatings()
    {
        SetActivity(BrowsingDots, _browsingRating, BrowsingIconFrame, BrowsingIconDot);
        SetActivity(GamingDots, _gamingRating, GamingIcon);
        SetActivity(StreamingDots, _streamingRating, StreamingIconRing, StreamingIconPlay);
        SetActivity(VideoDots, _videoRating, VideoIconFrame, VideoIconHead, VideoIconBody);
    }

    private void EnsureActivityDots()
    {
        EnsureDots(BrowsingDots);
        EnsureDots(GamingDots);
        EnsureDots(StreamingDots);
        EnsureDots(VideoDots);
    }

    private void EnsureDots(StackPanel panel)
    {
        if (panel.Children.Count == 5) return;
        panel.Children.Clear();
        for (int i = 0; i < 5; i++)
        {
            panel.Children.Add(new Ellipse
            {
                Width = 6, Height = 6,
                Margin = new Thickness(2, 0, 2, 0),
                Tag = false,
                Fill = new SolidColorBrush(_dotOff)
            });
        }
    }

    private void SetActivity(StackPanel dots, int rating, params Shape[] iconParts)
    {
        EnsureDots(dots);
        int on = Math.Clamp(rating, 0, 5);
        Color color = ParseColor(NetworkSpeedTest.ActivityColorHex(on, AppTheme.IsDark));
        var brush = new SolidColorBrush(color);
        foreach (var part in iconParts)
            PaintIconPart(part, brush);

        for (int i = 0; i < 5; i++)
        {
            if (dots.Children[i] is Ellipse el)
            {
                el.Tag = i < on;
                el.Fill = new SolidColorBrush(i < on ? color : _dotOff);
            }
        }
    }

    private static void PaintIconPart(Shape part, System.Windows.Media.Brush brush)
    {
        if (part.Stroke is not null)
            part.Stroke = brush;
        if (part.Fill is SolidColorBrush fill && fill.Color.A > 0)
            part.Fill = brush;
    }

    private void DrawGaugeBase()
    {
        GaugeCanvas.Children.Clear();
        _needle = null;
        _hub = null;
        _gaugeUnit = null;

        var tickBrush = new SolidColorBrush(_labelColor);
        double innerArc = Radius - (ArcThickness / 2);

        var bands = NetworkSpeedTest.ColorBands;
        for (int i = 0; i < bands.Length; i++)
        {
            var band = bands[i];
            double a0 = NetworkSpeedTest.NeedleAngleDegrees(band.FromMbps);
            double a1 = NetworkSpeedTest.NeedleAngleDegrees(band.ToMbps);
            GaugeCanvas.Children.Add(CreateArc(
                Cx, Cy, Radius, a0, a1, ParseColor(band.Hex), ArcThickness,
                startCap: i == 0 ? PenLineCap.Round : PenLineCap.Flat,
                endCap: i == bands.Length - 1 ? PenLineCap.Round : PenLineCap.Flat));
        }

        for (int i = 0; i <= FineTickCount; i++)
        {
            double t = i / (double)FineTickCount;
            double angleDeg = NetworkSpeedTest.ArcStartDegrees - (t * NetworkSpeedTest.ArcSweepDegrees);
            if (IsGaugeLabelAngle(angleDeg)) continue;
            AddTick(angleDeg, innerArc - 1, 7, 1.1, tickBrush);
        }
        foreach (double mark in NetworkSpeedTest.GaugeLabelMarks)
            AddTick(NetworkSpeedTest.NeedleAngleDegrees(mark), innerArc - 1, 14, 1.8, tickBrush);

        foreach (double mark in NetworkSpeedTest.GaugeLabelMarks)
        {
            double angleDeg = NetworkSpeedTest.NeedleAngleDegrees(mark);
            double angle = angleDeg * Math.PI / 180.0;
            string text = mark >= 1000 ? "1000" : mark.ToString("0");
            var label = new TextBlock
            {
                Text = text,
                FontSize = 14,
                Foreground = tickBrush,
                FontWeight = FontWeights.SemiBold
            };
            label.Measure(new WpfSize(double.PositiveInfinity, double.PositiveInfinity));
            double labelRadius = innerArc - 32;
            double lx = Cx + Math.Cos(angle) * labelRadius - (label.DesiredSize.Width / 2);
            double ly = Cy - Math.Sin(angle) * labelRadius - (label.DesiredSize.Height / 2);
            Canvas.SetLeft(label, lx);
            Canvas.SetTop(label, ly);
            GaugeCanvas.Children.Add(label);
        }

        DrawGlobe(tickBrush);

        _gaugeUnit = new TextBlock
        {
            Text = T("Mbps"),
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = tickBrush,
            TextAlignment = TextAlignment.Center,
            Width = 80
        };
        Canvas.SetLeft(_gaugeUnit, Cx - 40);
        Canvas.SetTop(_gaugeUnit, Cy + 86);
        GaugeCanvas.Children.Add(_gaugeUnit);

        _needle = new Polygon
        {
            Fill = BrushFromHex(NetworkSpeedTest.ColorForMbps(0)),
            StrokeThickness = 0
        };
        var hubRing = new Ellipse
        {
            Width = 28,
            Height = 28,
            Fill = Brushes.Transparent,
            Stroke = tickBrush,
            StrokeThickness = 2.2
        };
        Canvas.SetLeft(hubRing, Cx - 14);
        Canvas.SetTop(hubRing, Cy - 14);
        _hub = new Ellipse
        {
            Width = 12,
            Height = 12,
            Fill = BrushFromHex(NetworkSpeedTest.ColorForMbps(0)),
            Stroke = tickBrush,
            StrokeThickness = 1.2
        };
        Canvas.SetLeft(_hub, Cx - 6);
        Canvas.SetTop(_hub, Cy - 6);
        GaugeCanvas.Children.Add(_needle);
        GaugeCanvas.Children.Add(hubRing);
        GaugeCanvas.Children.Add(_hub);
    }

    private void SetGaugeValue(double mbps)
    {
        _lastMbps = mbps;
        if (_needle is null) return;
        double angle = NetworkSpeedTest.NeedleAngleDegrees(mbps) * Math.PI / 180.0;
        _needle.Points = NeedlePoints(angle);
        var brush = BrushFromHex(NetworkSpeedTest.ColorForMbps(mbps));
        _needle.Fill = brush;
        if (_hub is not null)
            _hub.Fill = brush;
    }

    private static PointCollection NeedlePoints(double angleRad)
    {
        double nx = Math.Cos(angleRad);
        double ny = -Math.Sin(angleRad);
        double px = -ny;
        double py = nx;
        const double tail = 8;
        const double halfBase = 4.4;
        const double halfTip = 0.7;
        WpfPoint tip = new(Cx + nx * NeedleLength, Cy + ny * NeedleLength);
        WpfPoint back = new(Cx - nx * tail, Cy - ny * tail);
        return new PointCollection
        {
            new WpfPoint(tip.X + px * halfTip, tip.Y + py * halfTip),
            new WpfPoint(back.X + px * halfBase, back.Y + py * halfBase),
            new WpfPoint(back.X - px * halfBase, back.Y - py * halfBase),
            new WpfPoint(tip.X - px * halfTip, tip.Y - py * halfTip)
        };
    }

    private static bool IsGaugeLabelAngle(double angleDeg)
    {
        foreach (double mark in NetworkSpeedTest.GaugeLabelMarks)
        {
            if (Math.Abs(NetworkSpeedTest.NeedleAngleDegrees(mark) - angleDeg) < 2.6)
                return true;
        }
        return false;
    }

    private void AddTick(double angleDeg, double outer, double length, double thickness, System.Windows.Media.Brush brush)
    {
        double angle = angleDeg * Math.PI / 180.0;
        double x1 = Cx + Math.Cos(angle) * (outer - length);
        double y1 = Cy - Math.Sin(angle) * (outer - length);
        double x2 = Cx + Math.Cos(angle) * outer;
        double y2 = Cy - Math.Sin(angle) * outer;
        GaugeCanvas.Children.Add(new Line
        {
            X1 = x1, Y1 = y1, X2 = x2, Y2 = y2,
            Stroke = brush,
            StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        });
    }

    private void DrawGlobe(System.Windows.Media.Brush brush)
    {
        const double globeR = 13;
        double gy = Cy + 50;
        var globe = new Ellipse
        {
            Width = globeR * 2,
            Height = globeR * 2,
            Stroke = brush,
            StrokeThickness = 1.4,
            Fill = Brushes.Transparent
        };
        Canvas.SetLeft(globe, Cx - globeR);
        Canvas.SetTop(globe, gy - globeR);
        GaugeCanvas.Children.Add(globe);

        var meridian = new Ellipse
        {
            Width = globeR,
            Height = globeR * 2,
            Stroke = brush,
            StrokeThickness = 1.2,
            Fill = Brushes.Transparent
        };
        Canvas.SetLeft(meridian, Cx - (globeR / 2));
        Canvas.SetTop(meridian, gy - globeR);
        GaugeCanvas.Children.Add(meridian);

        GaugeCanvas.Children.Add(new Line
        {
            X1 = Cx, Y1 = gy - globeR, X2 = Cx, Y2 = gy + globeR,
            Stroke = brush, StrokeThickness = 1.1
        });
        foreach (double dy in new[] { -6.0, 0.0, 6.0 })
        {
            double half = Math.Sqrt(Math.Max(0, globeR * globeR - dy * dy));
            GaugeCanvas.Children.Add(new Line
            {
                X1 = Cx - half, Y1 = gy + dy, X2 = Cx + half, Y2 = gy + dy,
                Stroke = brush, StrokeThickness = 1.1
            });
        }

        const double lineInner = 20;
        const double lineOuter = 52;
        GaugeCanvas.Children.Add(new Line
        {
            X1 = Cx - lineOuter, Y1 = gy, X2 = Cx - lineInner, Y2 = gy,
            Stroke = brush, StrokeThickness = 1.6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
        });
        GaugeCanvas.Children.Add(new Line
        {
            X1 = Cx + lineInner, Y1 = gy, X2 = Cx + lineOuter, Y2 = gy,
            Stroke = brush, StrokeThickness = 1.6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
        });
    }

    private static IEnumerable<Border> FindMetricCards(DependencyObject root)
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is Border border && border.Style is not null)
                yield return border;
            foreach (var nested in FindMetricCards(child))
                yield return nested;
        }
    }

    private static Path CreateArc(
        double cx, double cy, double r, double startDeg, double endDeg, Color color, double thickness,
        PenLineCap startCap = PenLineCap.Flat, PenLineCap endCap = PenLineCap.Flat)
    {
        return new Path
        {
            Data = ArcGeometry(cx, cy, r, startDeg, endDeg),
            Stroke = new SolidColorBrush(color),
            StrokeThickness = thickness,
            StrokeStartLineCap = startCap,
            StrokeEndLineCap = endCap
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
    private static SolidColorBrush BrushFromHex(string hex) => new(ParseColor(hex));
    private static Color ParseColor(string hex) =>
        (Color)System.Windows.Media.ColorConverter.ConvertFromString(hex)!;
}
