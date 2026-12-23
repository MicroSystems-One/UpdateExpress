using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace UpdateExpress;

/// <summary>Score ring used on the health check page, drawn like the Extended PDF report.</summary>
public sealed class HealthScoreRing : System.Windows.Controls.UserControl
{
    // 80px fits "85/100", but not the skipped-internet phrases "Ikke kontrollert" / "Not checked".
    internal const double RingSize = 128;
    internal const double StrokeThickness = 6;
    internal const double ValueMaxWidth = 104;

    private readonly Path _arc = new()
    {
        StrokeThickness = StrokeThickness,
        StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round
    };
    private readonly TextBlock _value = new()
    {
        FontSize = 13,
        FontWeight = FontWeights.SemiBold,
        Foreground = new SolidColorBrush(Color.FromRgb(0x1E, 0x29, 0x3B)),
        HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
        VerticalAlignment = System.Windows.VerticalAlignment.Center,
        TextAlignment = TextAlignment.Center,
        TextWrapping = TextWrapping.Wrap,
        TextTrimming = TextTrimming.None,
        MaxWidth = ValueMaxWidth
    };
    private readonly TextBlock _label = new()
    {
        FontSize = 11,
        Foreground = new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B)),
        HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
        TextAlignment = TextAlignment.Center,
        TextWrapping = TextWrapping.Wrap,
        TextTrimming = TextTrimming.None,
        Margin = new Thickness(4, 4, 4, 0)
    };

    public HealthScoreRing()
    {
        var ring = new Grid
        {
            Width = RingSize,
            Height = RingSize,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
            ClipToBounds = false
        };
        ring.Children.Add(new Ellipse
        {
            Stroke = new SolidColorBrush(Color.FromRgb(0xE2, 0xE8, 0xF0)),
            StrokeThickness = StrokeThickness
        });
        ring.Children.Add(_arc);
        ring.Children.Add(_value);

        var panel = new StackPanel { HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch };
        panel.Children.Add(ring);
        panel.Children.Add(_label);
        Content = panel;
        HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch;
        MinWidth = 168;
        ClipToBounds = false;
    }

    public void Show(int? value, string valueText, string label, string colorHex)
    {
        _value.Text = valueText;
        _value.FontSize = IsCompactScore(valueText) ? 13 : 12;
        _label.Text = label;
        _arc.Stroke = BrushFrom(colorHex);
        _arc.Data = value is int score ? Arc(score / 100.0) : null;
    }

    private static bool IsCompactScore(string valueText) =>
        valueText.Contains("/100", StringComparison.Ordinal)
        || valueText.EndsWith('%')
        || valueText.EndsWith(" %", StringComparison.Ordinal);

    private static Geometry? Arc(double fraction)
    {
        fraction = Math.Clamp(fraction, 0, 1);
        if (fraction <= 0) return null;

        double cx = RingSize / 2;
        double cy = RingSize / 2;
        double radius = RingSize / 2 - StrokeThickness;
        // A single ArcSegment whose end matches the start is degenerate in WPF, so a
        // complete ring has to be a closed circle rather than a 360-degree arc.
        if (fraction >= 1)
            return new EllipseGeometry(new System.Windows.Point(cx, cy), radius, radius);

        double start = -Math.PI / 2;
        double sweep = 2 * Math.PI * fraction;
        var figure = new PathFigure
        {
            StartPoint = PointOn(cx, cy, radius, start),
            IsClosed = false
        };
        figure.Segments.Add(new ArcSegment(
            PointOn(cx, cy, radius, start + sweep),
            new System.Windows.Size(radius, radius),
            0,
            fraction > 0.5,
            SweepDirection.Clockwise,
            true));
        return new PathGeometry(new[] { figure });
    }

    private static System.Windows.Point PointOn(double cx, double cy, double radius, double angle) =>
        new(cx + Math.Cos(angle) * radius, cy + Math.Sin(angle) * radius);

    private static System.Windows.Media.Brush BrushFrom(string hex)
    {
        try
        {
            return (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString(hex)!;
        }
        catch
        {
            return new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x64, 0x74, 0x8B));
        }
    }
}
