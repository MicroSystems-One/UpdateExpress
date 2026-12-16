using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using UpdateExpress.Services;
using WpfPoint = System.Windows.Point;
using WpfSize = System.Windows.Size;

namespace UpdateExpress;

public partial class NetworkSpeedWindow : Window
{
    private const double Cx = 210;
    private const double Cy = 200;
    private const double Radius = 145;
    private const double NeedleLength = 118;

    private static readonly Color TrackColor = Color.FromRgb(0x1E, 0x2A, 0x3A);
    private static readonly Color Cyan = Color.FromRgb(0x1A, 0xD4, 0xFF);
    private static readonly Color Mint = Color.FromRgb(0x7C, 0xFF, 0xB2);
    private static readonly Color NeedleColor = Color.FromArgb(0xC0, 0xC5, 0xCD, 0xD6);
    private static readonly Color LabelColor = Color.FromRgb(0xC5, 0xCD, 0xD6);
    private static readonly Color DotOn = Color.FromRgb(0xF2, 0xF5, 0xF8);
    private static readonly Color DotOff = Color.FromRgb(0x3A, 0x46, 0x54);

    private readonly MainWindow _owner;
    private CancellationTokenSource? _run;
    private bool _detachOnClose = true;
    private Canvas? _fillLayer;
    private Line? _needle;
    private Ellipse? _hub;
    private bool _norwegian;

    public NetworkSpeedWindow(MainWindow owner)
    {
        _owner = owner;
        InitializeComponent();
        AppIcon.Apply(this);
        Owner = owner;
        Loaded += (_, _) =>
        {
            DrawGaugeBase();
            SetGaugeValue(0);
            ApplyLanguage(_owner.ScheduleLanguageIsNorwegian());
            EnsureActivityDots();
        };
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
        StartButton.Content = _norwegian ? "Måler…" : "Measuring…";
        ShowLive();
        ResetLiveReadouts();
        StatusText.Text = _norwegian ? "Måler idle-ping…" : "Measuring idle ping…";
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
            StartButton.Content = _norwegian ? "Start test" : "Start test";
        }

        ShowResults(result);
    }

    private void OnProgress(NetworkSpeedProgress p)
    {
        switch (p.Phase)
        {
            case NetworkSpeedPhase.IdlePing:
                StatusText.Text = _norwegian ? "Måler idle-ping…" : "Measuring idle ping…";
                break;
            case NetworkSpeedPhase.Download:
                SetPhaseIcon(download: true);
                StatusText.Text = _norwegian ? "Nedlasting (~10 s)…" : "Download (~10 s)…";
                if (p.LiveMbps is double down)
                {
                    MbpsText.Text = $"{down:0.00}";
                    SetGaugeValue(down);
                }
                break;
            case NetworkSpeedPhase.Upload:
                SetPhaseIcon(download: false);
                StatusText.Text = _norwegian ? "Opplasting (~10 s)…" : "Upload (~10 s)…";
                if (p.LiveMbps is double up)
                {
                    MbpsText.Text = $"{up:0.00}";
                    SetGaugeValue(up);
                }
                break;
        }
    }

    private void ShowResults(NetworkSpeedResult result)
    {
        if (!string.IsNullOrWhiteSpace(result.Error) && result is not { DownloadMbps: > 0, UploadMbps: > 0 })
        {
            LivePanel.Visibility = Visibility.Visible;
            ResultsPanel.Visibility = Visibility.Collapsed;
            MbpsText.Text = "—";
            StatusText.Text = string.IsNullOrWhiteSpace(result.Error)
                ? (_norwegian ? "Måling feilet." : "Measurement failed.")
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

        SetActivityDots(BrowsingDots, NetworkSpeedTest.ActivityRating("browsing", result.DownloadMbps, result.UploadMbps, result.IdlePingMs));
        SetActivityDots(GamingDots, NetworkSpeedTest.ActivityRating("gaming", result.DownloadMbps, result.UploadMbps, result.IdlePingMs));
        SetActivityDots(StreamingDots, NetworkSpeedTest.ActivityRating("streaming", result.DownloadMbps, result.UploadMbps, result.IdlePingMs));
        SetActivityDots(VideoDots, NetworkSpeedTest.ActivityRating("video", result.DownloadMbps, result.UploadMbps, result.IdlePingMs));

        double downMb = result.BytesDownloaded / (1024.0 * 1024.0);
        double upMb = result.BytesUploaded / (1024.0 * 1024.0);
        StatusText.Text = _norwegian
            ? $"Ferdig. Ned {downMb:0.0} MB · Opp {upMb:0.0} MB."
            : $"Done. Down {downMb:0.0} MB · Up {upMb:0.0} MB.";
    }

    private void ShowLive()
    {
        LivePanel.Visibility = Visibility.Visible;
        ResultsPanel.Visibility = Visibility.Collapsed;
    }

    private void ResetLiveReadouts()
    {
        MbpsText.Text = "—";
        ResultDownloadValue.Text = "—";
        ResultUploadValue.Text = "—";
        IdlePingValue.Text = "—";
        DownPingValue.Text = "—";
        UpPingValue.Text = "—";
        SetActivityDots(BrowsingDots, 0);
        SetActivityDots(GamingDots, 0);
        SetActivityDots(StreamingDots, 0);
        SetActivityDots(VideoDots, 0);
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
        Title = norwegian ? "Internett-hastighet" : "Internet speed";
        TitleText.Text = Title;
        SubtitleText.Text = norwegian
            ? "Live Cloudflare-nedlasting (~10 s) deretter opplasting (~10 s), med ping og latens."
            : "Live Cloudflare download (~10s) then upload (~10s), with ping and latency.";
        ResultDownloadLabel.Text = norwegian ? "Nedlasting" : "Download";
        ResultUploadLabel.Text = norwegian ? "Opplasting" : "Upload";
        PingRowLabel.Text = "Ping ms";
        BrowsingLabel.Text = norwegian ? "Surfing" : "Browsing";
        GamingLabel.Text = norwegian ? "Gaming" : "Gaming";
        StreamingLabel.Text = norwegian ? "Strømming" : "Streaming";
        VideoLabel.Text = norwegian ? "Video" : "Video";
        CloseButton.Content = norwegian ? "Lukk" : "Close";
        if (_run is null)
        {
            StartButton.Content = norwegian ? "Start test" : "Start test";
            if (StatusText.Text.StartsWith("Press ", StringComparison.Ordinal) ||
                StatusText.Text.StartsWith("Trykk ", StringComparison.Ordinal))
                StatusText.Text = norwegian
                    ? "Trykk Start for å kjøre en live-måling."
                    : "Press Start to run a live measurement.";
        }
    }

    private void DrawGaugeBase()
    {
        GaugeCanvas.Children.Clear();
        _fillLayer = null;
        _needle = null;
        _hub = null;

        // Dark track (full 270° arc)
        GaugeCanvas.Children.Add(CreateArc(Cx, Cy, Radius,
            NetworkSpeedTest.ArcStartDegrees,
            NetworkSpeedTest.ArcStartDegrees - NetworkSpeedTest.ArcSweepDegrees,
            TrackColor, thickness: 18));

        // Soft inner glow track
        GaugeCanvas.Children.Add(CreateArc(Cx, Cy, Radius - 1,
            NetworkSpeedTest.ArcStartDegrees,
            NetworkSpeedTest.ArcStartDegrees - NetworkSpeedTest.ArcSweepDegrees,
            Color.FromArgb(0x40, 0x1A, 0xD4, 0xFF), thickness: 4));

        _fillLayer = new Canvas { Width = GaugeCanvas.Width, Height = GaugeCanvas.Height, IsHitTestVisible = false };
        GaugeCanvas.Children.Add(_fillLayer);

        // Scale marks + labels
        foreach (double mark in NetworkSpeedTest.ScaleMarks)
        {
            double angleDeg = NetworkSpeedTest.NeedleAngleDegrees(mark);
            double angle = angleDeg * Math.PI / 180.0;
            double x1 = Cx + Math.Cos(angle) * (Radius - 26);
            double y1 = Cy - Math.Sin(angle) * (Radius - 26);
            double x2 = Cx + Math.Cos(angle) * (Radius - 12);
            double y2 = Cy - Math.Sin(angle) * (Radius - 12);
            GaugeCanvas.Children.Add(new Line
            {
                X1 = x1, Y1 = y1, X2 = x2, Y2 = y2,
                Stroke = new SolidColorBrush(Color.FromRgb(0x5A, 0x68, 0x78)),
                StrokeThickness = 1.4
            });

            string text = mark >= 1000 ? "1000" : mark.ToString("0");
            var label = new TextBlock
            {
                Text = text,
                FontSize = 11,
                Foreground = new SolidColorBrush(LabelColor),
                FontWeight = FontWeights.SemiBold
            };
            double lx = Cx + Math.Cos(angle) * (Radius - 44) - (text.Length * 3.2);
            double ly = Cy - Math.Sin(angle) * (Radius - 44) - 8;
            Canvas.SetLeft(label, lx);
            Canvas.SetTop(label, ly);
            GaugeCanvas.Children.Add(label);
        }

        _needle = new Line
        {
            Stroke = new SolidColorBrush(NeedleColor),
            StrokeThickness = 3.5,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        };
        _hub = new Ellipse
        {
            Width = 16, Height = 16,
            Fill = new SolidColorBrush(Color.FromRgb(0x2A, 0x34, 0x41)),
            Stroke = new SolidColorBrush(NeedleColor),
            StrokeThickness = 2
        };
        Canvas.SetLeft(_hub, Cx - 8);
        Canvas.SetTop(_hub, Cy - 8);
        GaugeCanvas.Children.Add(_needle);
        GaugeCanvas.Children.Add(_hub);
    }

    private void SetGaugeValue(double mbps)
    {
        if (_fillLayer is not null)
        {
            _fillLayer.Children.Clear();
            double t = Math.Clamp(NetworkSpeedTest.MbpsToScaleT(mbps), 0, 1);
            if (t > 0.0001)
            {
                const int segments = 28;
                double start = NetworkSpeedTest.ArcStartDegrees;
                for (int i = 0; i < segments; i++)
                {
                    double t0 = (double)i / segments;
                    double t1 = (double)(i + 1) / segments;
                    if (t0 >= t) break;
                    double localEnd = Math.Min(t1, t);
                    double a0 = start - t0 * NetworkSpeedTest.ArcSweepDegrees;
                    double a1 = start - localEnd * NetworkSpeedTest.ArcSweepDegrees;
                    Color c = Lerp(Cyan, Mint, (t0 + localEnd) * 0.5);
                    _fillLayer.Children.Add(CreateArc(Cx, Cy, Radius, a0, a1, c, 18));
                }
            }
        }

        if (_needle is not null)
        {
            double angle = NetworkSpeedTest.NeedleAngleDegrees(mbps) * Math.PI / 180.0;
            _needle.X1 = Cx;
            _needle.Y1 = Cy;
            _needle.X2 = Cx + Math.Cos(angle) * NeedleLength;
            _needle.Y2 = Cy - Math.Sin(angle) * NeedleLength;
        }
    }

    private void EnsureActivityDots()
    {
        EnsureDots(BrowsingDots);
        EnsureDots(GamingDots);
        EnsureDots(StreamingDots);
        EnsureDots(VideoDots);
    }

    private static void EnsureDots(StackPanel panel)
    {
        if (panel.Children.Count == 5) return;
        panel.Children.Clear();
        for (int i = 0; i < 5; i++)
        {
            panel.Children.Add(new Ellipse
            {
                Width = 6, Height = 6,
                Margin = new Thickness(2, 0, 2, 0),
                Fill = new SolidColorBrush(DotOff)
            });
        }
    }

    private static void SetActivityDots(StackPanel panel, int rating)
    {
        EnsureDots(panel);
        int on = Math.Clamp(rating, 0, 5);
        for (int i = 0; i < 5; i++)
        {
            if (panel.Children[i] is Ellipse el)
                el.Fill = new SolidColorBrush(i < on ? DotOn : DotOff);
        }
    }

    private static Color Lerp(Color a, Color b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return Color.FromRgb(
            (byte)(a.R + (b.R - a.R) * t),
            (byte)(a.G + (b.G - a.G) * t),
            (byte)(a.B + (b.B - a.B) * t));
    }

    private static Path CreateArc(double cx, double cy, double r, double startDeg, double endDeg, Color color, double thickness)
    {
        return new Path
        {
            Data = ArcGeometry(cx, cy, r, startDeg, endDeg),
            Stroke = new SolidColorBrush(color),
            StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Flat,
            StrokeEndLineCap = PenLineCap.Flat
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
