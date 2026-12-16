using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using UpdateExpress.Services;
using MediaBrush = System.Windows.Media.Brush;
using WpfPoint = System.Windows.Point;
using WpfSize = System.Windows.Size;

namespace UpdateExpress;

public partial class NetworkSpeedWindow : Window
{
    private readonly MainWindow _owner;
    private CancellationTokenSource? _run;
    private bool _detachOnClose = true;
    private Line? _needle;
    private Ellipse? _hub;

    public NetworkSpeedWindow(MainWindow owner)
    {
        _owner = owner;
        InitializeComponent();
        AppIcon.Apply(this);
        Owner = owner;
        Loaded += (_, _) =>
        {
            DrawGaugeBands();
            SetNeedle(0, animate: false);
            ApplyLanguage(_owner.ScheduleLanguageIsNorwegian());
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
        bool norwegian = _owner.ScheduleLanguageIsNorwegian();
        _run = new CancellationTokenSource();
        StartButton.IsEnabled = false;
        StartButton.Content = norwegian ? "Måler…" : "Measuring…";
        StatusText.Text = norwegian ? "Kjører ping, latens og nedlasting…" : "Running ping, latency and download…";
        PingValue.Text = "—";
        LatencyValue.Text = "—";
        DownloadValue.Text = "—";
        MbpsText.Text = "— Mbps";
        SetNeedle(0, animate: false);

        var progress = new Progress<(string Stage, double? LiveMbps)>(p =>
        {
            StatusText.Text = LocalizeStage(p.Stage, norwegian);
            if (p.LiveMbps is double live)
            {
                ApplyMbpsUi(live, liveOnly: true);
                SetNeedle(live, animate: true);
            }
        });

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
            StartButton.Content = norwegian ? "Start test" : "Start test";
        }

        PingValue.Text = result.PingMs is double ping ? $"{ping:0} ms" : "—";
        LatencyValue.Text = result.LatencyMs is double lat ? $"{lat:0} ms" : "—";
        if (result.DownloadMbps is double mbps)
        {
            ApplyMbpsUi(mbps, liveOnly: false);
            SetNeedle(mbps, animate: true);
            DownloadValue.Text = $"{mbps:0.0} Mbps";
            StatusText.Text = norwegian
                ? $"Ferdig. Lastet ned {result.BytesDownloaded / (1024.0 * 1024.0):0.0} MB."
                : $"Done. Downloaded {result.BytesDownloaded / (1024.0 * 1024.0):0.0} MB.";
        }
        else
        {
            MbpsText.Text = "— Mbps";
            MbpsText.Foreground = new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1C));
            StatusText.Text = string.IsNullOrWhiteSpace(result.Error)
                ? (norwegian ? "Nedlasting feilet." : "Download failed.")
                : result.Error;
        }
    }

    private void ApplyMbpsUi(double mbps, bool liveOnly)
    {
        string hex = NetworkSpeedTest.ColorForMbps(mbps);
        MbpsText.Text = liveOnly ? $"{mbps:0.0} Mbps…" : $"{mbps:0.0} Mbps";
        MbpsText.Foreground = (MediaBrush)new BrushConverter().ConvertFromString(hex)!;
    }

    private static string LocalizeStage(string stage, bool norwegian) => stage switch
    {
        "Ping…" => norwegian ? "Ping…" : stage,
        "Latency…" => norwegian ? "Latens…" : stage,
        "Download…" => norwegian ? "Nedlasting…" : stage,
        _ => stage
    };

    internal void ApplyLanguage(bool norwegian)
    {
        Title = norwegian ? "Internett-hastighet" : "Internet speed";
        TitleText.Text = Title;
        SubtitleText.Text = norwegian
            ? "Måler ping, HTTP-latens og nedlastingshastighet mot Cloudflare."
            : "Measures ping, HTTP latency, and download throughput against Cloudflare.";
        PingLabel.Text = "Ping";
        LatencyLabel.Text = norwegian ? "Latens" : "Latency";
        DownloadLabel.Text = norwegian ? "Nedlasting" : "Download";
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

    private void DrawGaugeBands()
    {
        GaugeCanvas.Children.Clear();
        const double cx = 180, cy = 170, r = 130;
        // Dial spans 0–250 Mbps across 180°. Band edges in Mbps.
        (double From, double To, string Hex)[] bands =
        [
            (0, 25, "#8B0000"),
            (25, 50, "#E53935"),
            (50, 75, "#C9A227"),
            (75, 100, "#FDD835"),
            (100, 190, "#81C784"),
            (190, 250, "#1B5E20")
        ];
        foreach (var band in bands)
        {
            double a0 = NetworkSpeedTest.NeedleAngleDegrees(band.From);
            double a1 = NetworkSpeedTest.NeedleAngleDegrees(band.To);
            GaugeCanvas.Children.Add(CreateArc(cx, cy, r, a0, a1, band.Hex, thickness: 16));
        }

        // Tick marks at major Mbps
        foreach (double tick in new[] { 0d, 25, 50, 75, 100, 190, 250 })
        {
            double angle = NetworkSpeedTest.NeedleAngleDegrees(tick) * Math.PI / 180.0;
            double x1 = cx + Math.Cos(angle) * (r - 22);
            double y1 = cy - Math.Sin(angle) * (r - 22);
            double x2 = cx + Math.Cos(angle) * (r - 8);
            double y2 = cy - Math.Sin(angle) * (r - 8);
            GaugeCanvas.Children.Add(new Line
            {
                X1 = x1, Y1 = y1, X2 = x2, Y2 = y2,
                Stroke = new SolidColorBrush(Color.FromRgb(0x5D, 0x5D, 0x5D)),
                StrokeThickness = 1.5
            });
            var label = new TextBlock
            {
                Text = tick >= 250 ? "250+" : tick.ToString("0"),
                FontSize = 10,
                Foreground = new SolidColorBrush(Color.FromRgb(0x5D, 0x5D, 0x5D))
            };
            double lx = cx + Math.Cos(angle) * (r - 36) - 10;
            double ly = cy - Math.Sin(angle) * (r - 36) - 7;
            Canvas.SetLeft(label, lx);
            Canvas.SetTop(label, ly);
            GaugeCanvas.Children.Add(label);
        }

        _needle = new Line
        {
            Stroke = new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1C)),
            StrokeThickness = 3,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        };
        _hub = new Ellipse
        {
            Width = 14, Height = 14,
            Fill = new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1C))
        };
        Canvas.SetLeft(_hub, cx - 7);
        Canvas.SetTop(_hub, cy - 7);
        GaugeCanvas.Children.Add(_needle);
        GaugeCanvas.Children.Add(_hub);
    }

    private void SetNeedle(double mbps, bool animate)
    {
        if (_needle is null) return;
        const double cx = 180, cy = 170, r = 110;
        double angle = NetworkSpeedTest.NeedleAngleDegrees(mbps) * Math.PI / 180.0;
        _needle.X1 = cx;
        _needle.Y1 = cy;
        _needle.X2 = cx + Math.Cos(angle) * r;
        _needle.Y2 = cy - Math.Sin(angle) * r;
        string hex = NetworkSpeedTest.ColorForMbps(mbps);
        _needle.Stroke = (MediaBrush)new BrushConverter().ConvertFromString(hex)!;
        if (_hub is not null)
            _hub.Fill = _needle.Stroke;
        _ = animate;
    }

    private static Path CreateArc(double cx, double cy, double r, double startDeg, double endDeg, string hex, double thickness)
    {
        // Angles: 180° = left, 0° = right (standard math, Y up on canvas via subtraction).
        double startRad = startDeg * Math.PI / 180.0;
        double endRad = endDeg * Math.PI / 180.0;
        WpfPoint start = new(cx + Math.Cos(startRad) * r, cy - Math.Sin(startRad) * r);
        WpfPoint end = new(cx + Math.Cos(endRad) * r, cy - Math.Sin(endRad) * r);
        double sweep = Math.Abs(startDeg - endDeg);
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
        return new Path
        {
            Data = geo,
            Stroke = (MediaBrush)new BrushConverter().ConvertFromString(hex)!,
            StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Flat,
            StrokeEndLineCap = PenLineCap.Flat
        };
    }
}
