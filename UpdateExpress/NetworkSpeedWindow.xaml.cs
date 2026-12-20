using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using UpdateExpress.Services;
using WpfPoint = System.Windows.Point;
using WpfSize = System.Windows.Size;

namespace UpdateExpress;

public partial class NetworkSpeedWindow : Window
{
    private const double Cx = 210;
    private const double Cy = 196;
    private const double Radius = 148;
    private const double ArcThickness = 26;
    private const double NeedleLength = 112;
    private const int FineTickCount = 54;

    private static readonly Color Cyan = Color.FromRgb(0x1A, 0xD4, 0xFF);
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
    private bool _detachOnClose = true;
    private Polygon? _needle;
    private Ellipse? _hub;
    private TextBlock? _gaugeUnit;
    private bool _norwegian;
    private WanIdentity _wanIdentity;
    private bool _wanIpResolved;

    public NetworkSpeedWindow(MainWindow owner)
    {
        _owner = owner;
        InitializeComponent();
        AppIcon.Apply(this);
        FontFamily = ShellChrome.BodyFont;
        FontSize = 14;
        ShellChrome.OpenToContent(this);
        Owner = owner;
        ApplyAppearance();
        Loaded += (_, _) =>
        {
            ApplyAppearance();
            ApplyLanguage(_owner.ScheduleLanguageIsNorwegian());
            EnsureActivityDots();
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
        WanIpText.Text = WanIpLookup.FormatLine(_wanIdentity, _owner.ScheduleLanguageIsNorwegian());
    }

    internal void ApplyAppearance()
    {
        AppTheme.EnsureStarted();
        bool dark = AppTheme.IsDark;
        Background = Brush(dark ? "#0B0F14" : "#F7F7F7");
        _valueColor = ParseColor(dark ? "#FFFFFF" : "#242424");
        _labelColor = ParseColor(dark ? "#C5CDD6" : "#616161");
        _dotOff = ParseColor(dark ? "#3A4654" : "#D0D0D0");
        var secondary = Brush(dark ? "#8B97A5" : "#616161");
        var primary = new SolidColorBrush(_valueColor);
        TitleText.Foreground = primary;
        SubtitleText.Foreground = secondary;
        UnitText.Foreground = secondary;
        StatusText.Foreground = secondary;
        WanIpText.Foreground = secondary;
        PingRowLabel.Foreground = secondary;
        ResultDownloadLabel.Foreground = primary;
        ResultUploadLabel.Foreground = primary;
        BrowsingLabel.Foreground = secondary;
        GamingLabel.Foreground = secondary;
        StreamingLabel.Foreground = secondary;
        VideoLabel.Foreground = secondary;
        if (MbpsText.Text == "—")
            MbpsText.Foreground = primary;
        ResultDownloadValue.Foreground = primary;
        ResultUploadValue.Foreground = primary;
        IdlePingValue.Foreground = primary;
        DownPingValue.Foreground = primary;
        UpPingValue.Foreground = primary;
        StartButton.Style = (Style)FindResource(dark ? "DarkPrimaryButton" : "LightPrimaryButton");
        CloseButton.Style = (Style)FindResource(dark ? "DarkSecondaryButton" : "LightSecondaryButton");
        foreach (var border in FindResultCards())
        {
            border.Background = Brush(dark ? "#141A22" : "#FFFFFF");
            border.BorderBrush = Brush(dark ? "#2A3441" : "#F0F0F0");
        }
        DrawGaugeBase();
        SetGaugeValue(_lastMbps);
        ApplyStoredActivityRatings();
    }

    private IEnumerable<Border> FindResultCards()
    {
        foreach (var child in ResultsPanel.Children)
        {
            if (child is UniformGrid grid)
            {
                foreach (var item in grid.Children)
                {
                    if (item is Border border)
                        yield return border;
                }
            }
        }
    }

    private void ApplyStoredActivityRatings()
    {
        SetActivity(BrowsingDots, _browsingRating, BrowsingIconFrame, BrowsingIconDot);
        SetActivity(GamingDots, _gamingRating, GamingIcon);
        SetActivity(StreamingDots, _streamingRating, StreamingIconRing, StreamingIconPlay);
        SetActivity(VideoDots, _videoRating, VideoIconFrame, VideoIconHead, VideoIconBody);
    }

    private void Window_Closed(object sender, EventArgs e)
    {
        _run?.Cancel();
        if (_detachOnClose)
            _owner.DetachNetworkSpeedWindow(this);
    }

    internal void SuppressDetach() => _detachOnClose = false;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        if (_run is not null) return;
        _norwegian = _owner.ScheduleLanguageIsNorwegian();
        _run = new CancellationTokenSource();
        StartButton.IsEnabled = false;
        StartButton.Content = AppLanguage.ForLanguage("Measuring…", _norwegian ? "no" : "en");
        ShowLive();
        ResetLiveReadouts();
        StatusText.Text = AppLanguage.ForLanguage("Measuring idle ping…", _norwegian ? "no" : "en");
        SetPhaseIcon(download: true);
        SetGaugeValue(0);

        var progress = new Progress<NetworkSpeedProgress>(OnProgress);

        NetworkSpeedResult result;
        try
        {
            result = await NetworkSpeedTest.RunAsync(progress, _run.Token).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            result = new NetworkSpeedResult { Error = ex.Message };
        }
        finally
        {
            _run.Dispose();
            _run = null;
            StartButton.IsEnabled = true;
            StartButton.Content = AppLanguage.ForLanguage("Start test", _norwegian ? "no" : "en");
        }

        ShowResults(result);
    }

    private void OnProgress(NetworkSpeedProgress p)
    {
        // Keep the live gauge visible for the entire download + upload run.
        LivePanel.Visibility = Visibility.Visible;
        ResultsPanel.Visibility = Visibility.Collapsed;

        switch (p.Phase)
        {
            case NetworkSpeedPhase.IdlePing:
                StatusText.Text = AppLanguage.ForLanguage("Measuring idle ping…", _norwegian ? "no" : "en");
                break;
            case NetworkSpeedPhase.Download:
                SetPhaseIcon(download: true);
                StatusText.Text = AppLanguage.ForLanguage("Download (~10 s)…", _norwegian ? "no" : "en");
                ApplyLiveMbps(p.LiveMbps);
                break;
            case NetworkSpeedPhase.Upload:
                SetPhaseIcon(download: false);
                StatusText.Text = AppLanguage.ForLanguage("Upload (~10 s)…", _norwegian ? "no" : "en");
                ApplyLiveMbps(p.LiveMbps);
                break;
        }
    }

    private void ApplyLiveMbps(double? mbps)
    {
        if (mbps is not double value) return;
        MbpsText.Text = $"{value:0.00}";
        MbpsText.Foreground = BrushFromHex(NetworkSpeedTest.ColorForMbps(value));
        SetGaugeValue(value);
    }

    private void ShowResults(NetworkSpeedResult result)
    {
        if (!string.IsNullOrWhiteSpace(result.Error) && result is not { DownloadMbps: > 0, UploadMbps: > 0 })
        {
            LivePanel.Visibility = Visibility.Visible;
            ResultsPanel.Visibility = Visibility.Collapsed;
            MbpsText.Text = "—";
            StatusText.Text = string.IsNullOrWhiteSpace(result.Error)
                ? (AppLanguage.ForLanguage("Measurement failed.", _norwegian ? "no" : "en"))
                : result.Error;
            return;
        }

        LivePanel.Visibility = Visibility.Collapsed;
        ResultsPanel.Visibility = Visibility.Visible;

        ResultDownloadValue.Text = result.DownloadMbps is double d ? $"{d:0.00}" : "—";
        ResultUploadValue.Text = result.UploadMbps is double u ? $"{u:0.00}" : "—";
        IdlePingValue.Text = result.IdlePingMs is double ip ? $"{ip:0}" : "—";
        DownPingValue.Text = result.DownloadLatencyMs is double dl ? $"{dl:0}" : "—";
        UpPingValue.Text = result.UploadLatencyMs is double ul ? $"{ul:0}" : "—";

        _browsingRating = NetworkSpeedTest.ActivityRating("browsing", result.DownloadMbps, result.UploadMbps, result.IdlePingMs);
        _gamingRating = NetworkSpeedTest.ActivityRating("gaming", result.DownloadMbps, result.UploadMbps, result.IdlePingMs);
        _streamingRating = NetworkSpeedTest.ActivityRating("streaming", result.DownloadMbps, result.UploadMbps, result.IdlePingMs);
        _videoRating = NetworkSpeedTest.ActivityRating("video", result.DownloadMbps, result.UploadMbps, result.IdlePingMs);
        ApplyStoredActivityRatings();

        double downMb = result.BytesDownloaded / (1024.0 * 1024.0);
        double upMb = result.BytesUploaded / (1024.0 * 1024.0);
        StatusText.Text = string.Format(
            System.Globalization.CultureInfo.InvariantCulture,
            AppLanguage.ForLanguage("Done. Down {0} MB · Up {1} MB.", _norwegian ? "no" : "en"),
            downMb.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture),
            upMb.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
    }

    private void ShowLive()
    {
        LivePanel.Visibility = Visibility.Visible;
        ResultsPanel.Visibility = Visibility.Collapsed;
    }

    private void ResetLiveReadouts()
    {
        MbpsText.Text = "—";
        MbpsText.Foreground = new SolidColorBrush(_valueColor);
        ResultDownloadValue.Text = "—";
        ResultUploadValue.Text = "—";
        IdlePingValue.Text = "—";
        DownPingValue.Text = "—";
        UpPingValue.Text = "—";
        _browsingRating = 0;
        _gamingRating = 0;
        _streamingRating = 0;
        _videoRating = 0;
        ApplyStoredActivityRatings();
    }

    private void SetPhaseIcon(bool download)
    {
        PhaseIconBorder.Background = new SolidColorBrush(download ? Cyan : Color.FromRgb(0xB3, 0x88, 0xFF));
        PhaseIconPath.Data = Geometry.Parse(download
            ? "M5,1 L5,7 M2,5 L5,8 L8,5"
            : "M5,8 L5,2 M2,4 L5,1 L8,4");
    }

    internal void ApplyLanguage(bool norwegian)
    {
        _norwegian = norwegian;
        Title = AppLanguage.ForLanguage("Internet speed", norwegian ? "no" : "en");
        TitleText.Text = Title;
        string unit = AppLanguage.ForLanguage("Mbps", norwegian ? "no" : "en");
        UnitText.Text = unit;
        if (_gaugeUnit is not null)
            _gaugeUnit.Text = unit;
        SubtitleText.Text = AppLanguage.ForLanguage("Live Cloudflare download (~10s) then upload (~10s), with ping and latency.", norwegian ? "no" : "en");
        ResultDownloadLabel.Text = AppLanguage.ForLanguage("Download", norwegian ? "no" : "en");
        ResultUploadLabel.Text = AppLanguage.ForLanguage("Upload", norwegian ? "no" : "en");
        PingRowLabel.Text = AppLanguage.ForLanguage("Ping ms", norwegian ? "no" : "en");
        BrowsingLabel.Text = AppLanguage.ForLanguage("Browsing", norwegian ? "no" : "en");
        GamingLabel.Text = AppLanguage.ForLanguage("Gaming", norwegian ? "no" : "en");
        StreamingLabel.Text = AppLanguage.ForLanguage("Streaming", norwegian ? "no" : "en");
        VideoLabel.Text = AppLanguage.ForLanguage("Video", norwegian ? "no" : "en");
        CloseButton.Content = AppLanguage.ForLanguage("Close", norwegian ? "no" : "en");
        WanIpText.Text = _wanIpResolved
            ? WanIpLookup.FormatLine(_wanIdentity, norwegian)
            : AppLanguage.ForLanguage("Looking up WAN IP…", norwegian ? "no" : "en");
        if (_run is null)
        {
            StartButton.Content = AppLanguage.ForLanguage("Start test", norwegian ? "no" : "en");
            if (StatusText.Text.StartsWith("Press ", StringComparison.Ordinal) ||
                StatusText.Text.StartsWith("Trykk ", StringComparison.Ordinal))
                StatusText.Text = AppLanguage.ForLanguage("Press Start to run a live measurement.", norwegian ? "no" : "en");
        }
    }

    private void DrawGaugeBase()
    {
        GaugeCanvas.Children.Clear();
        _needle = null;
        _hub = null;
        _gaugeUnit = null;

        var tickBrush = new SolidColorBrush(_labelColor);
        double innerArc = Radius - (ArcThickness / 2);

        // Multi-color spectrum arc (dark red → dark green) on the nonlinear scale.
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

        // Fine ticks around the scale, with longer marks at the labeled values.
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
            Text = AppLanguage.ForLanguage("Mbps", _norwegian ? "no" : "en"),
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

    private static SolidColorBrush Brush(string hex) => new(ParseColor(hex));

    private static SolidColorBrush BrushFromHex(string hex) =>
        new(ParseColor(hex));

    private static Color ParseColor(string hex) =>
        (Color)System.Windows.Media.ColorConverter.ConvertFromString(hex)!;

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
        {
            // Degenerate — tiny stub so Path has geometry
            end = new WpfPoint(start.X + 0.01, start.Y);
        }
        bool large = sweep > 180;
        var fig = new PathFigure { StartPoint = start, IsClosed = false };
        fig.Segments.Add(new ArcSegment
        {
            Point = end,
            Size = new WpfSize(r, r),
            SweepDirection = SweepDirection.Clockwise,
            IsLargeArc = large,
            IsStroked = true
        });
        var geo = new PathGeometry();
        geo.Figures.Add(fig);
        return geo;
    }
}

