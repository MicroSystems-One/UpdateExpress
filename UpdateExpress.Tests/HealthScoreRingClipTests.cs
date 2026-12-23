using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using UpdateExpress.Services;
using UpdateExpress.Services.Health;
using Xunit;
using TextBlock = System.Windows.Controls.TextBlock;

namespace UpdateExpress.Tests;

public class HealthScoreRingClipTests
{
    [Theory]
    [InlineData("no", "Ikke kontrollert", "Internett-ytelsesscore")]
    [InlineData("en", "Not checked", "Internet Performance Score")]
    public void Skipped_internet_score_text_is_not_clipped(string language, string valueText, string label)
    {
        Assert.Equal(valueText, AppLanguage.ForLanguage("Not checked", language));
        Assert.Equal(label, AppLanguage.ForLanguage("Internet Performance Score", language));

        WpfTestHost.Run(() =>
        {
            var internet = new HealthScoreRing();
            internet.Show(null, valueText, label, "#64748B");

            var row = new UniformGrid { Columns = 3 };
            var score = new HealthScoreRing();
            score.Show(86, "86/100", AppLanguage.ForLanguage("System Health Score", language), "#059669");
            var coverage = new HealthScoreRing();
            coverage.Show(90, "90 %", AppLanguage.ForLanguage("Health Check Coverage", language), "#059669");
            row.Children.Add(score);
            row.Children.Add(coverage);
            row.Children.Add(internet);

            var window = new Window
            {
                Content = row,
                Width = 900,
                Height = 280,
                Left = -32000,
                Top = -32000,
                ShowInTaskbar = false,
                ShowActivated = false,
                WindowStartupLocation = WindowStartupLocation.Manual,
                FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI")
            };
            window.Show();
            window.UpdateLayout();

            TextBlock value = FindText(internet, valueText);
            TextBlock caption = FindText(internet, label);
            Grid ring = FindRing(internet);

            Assert.Equal(valueText, value.Text);
            Assert.Equal(label, caption.Text);
            Assert.Equal(TextTrimming.None, value.TextTrimming);
            Assert.Equal(TextTrimming.None, caption.TextTrimming);
            AssertFitsWithoutClipping(value);
            AssertFitsWithoutClipping(caption);
            AssertInsideRing(value, ring);
            AssertInsideControl(caption, internet);

            window.Close();
        });
    }

    [Fact]
    public void Score_ring_gives_skipped_internet_text_room_inside_the_circle()
    {
        string ring = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "HealthScoreRing.cs"));
        Assert.Contains("internal const double RingSize = 128;", ring);
        Assert.Contains("TextWrapping = TextWrapping.Wrap", ring);
        Assert.Contains("MaxWidth = ValueMaxWidth", ring);
        Assert.Contains("TextTrimming = TextTrimming.None", ring);
        Assert.DoesNotContain("Width = 80, Height = 80", ring);
        Assert.DoesNotContain("Width = 180;", ring);

        string xaml = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "MainWindow.xaml"));
        Assert.Contains("x:Name=\"HealthStatusInternetRing\" HorizontalAlignment=\"Stretch\"", xaml);
        Assert.Equal("Ikke kontrollert", UiStrings.Norwegian["Not checked"]);
        Assert.Equal("Internett-ytelsesscore", UiStrings.Norwegian["Internet Performance Score"]);
        Assert.Equal("Internet Performance Score", AppLanguage.ForLanguage("Internet Performance Score", "en"));
    }

    private static void AssertFitsWithoutClipping(TextBlock block)
    {
        Assert.True(block.ActualWidth > 1, block.Text + " has no layout width");
        Assert.True(block.ActualHeight > 1, block.Text + " has no layout height");

        FormattedText fitted = Format(block, block.ActualWidth);
        Assert.True(fitted.Width <= block.ActualWidth + 0.75,
            block.Text + " is wider than its layout slot");
        Assert.True(fitted.Height <= block.ActualHeight + 0.75,
            block.Text + " is taller than its layout slot");

        foreach (string part in UnbreakableParts(block.Text))
        {
            FormattedText word = Format(block, 0, part);
            Assert.True(word.Width <= block.ActualWidth + 0.75,
                part + " is clipped inside " + block.Text);
        }
    }

    private static void AssertInsideRing(TextBlock value, Grid ring)
    {
        Point origin = value.TransformToAncestor(ring).Transform(new Point(0, 0));
        Assert.True(origin.X >= -0.5, value.Text + " starts left of the ring");
        Assert.True(origin.Y >= -0.5, value.Text + " starts above the ring");
        Assert.True(origin.X + value.ActualWidth <= ring.ActualWidth + 0.5,
            value.Text + " extends past the ring");
        Assert.True(origin.Y + value.ActualHeight <= ring.ActualHeight + 0.5,
            value.Text + " extends below the ring");

        double cx = ring.ActualWidth / 2;
        double cy = ring.ActualHeight / 2;
        double inner = Math.Min(ring.ActualWidth, ring.ActualHeight) / 2 - HealthScoreRing.StrokeThickness;
        foreach (Point corner in new[]
                 {
                     origin,
                     new Point(origin.X + value.ActualWidth, origin.Y),
                     new Point(origin.X, origin.Y + value.ActualHeight),
                     new Point(origin.X + value.ActualWidth, origin.Y + value.ActualHeight)
                 })
        {
            double dx = corner.X - cx;
            double dy = corner.Y - cy;
            Assert.True(Math.Sqrt(dx * dx + dy * dy) <= inner + 1.5,
                value.Text + " sits outside the ring stroke");
        }
    }

    private static void AssertInsideControl(TextBlock caption, HealthScoreRing ring)
    {
        Point origin = caption.TransformToAncestor(ring).Transform(new Point(0, 0));
        Assert.True(origin.X >= -0.5, caption.Text + " starts left of the score ring");
        Assert.True(origin.X + caption.ActualWidth <= ring.ActualWidth + 0.5,
            caption.Text + " extends past the score ring");
    }

    private static FormattedText Format(TextBlock block, double maxWidth, string? text = null)
    {
        double pixelsPerDip = VisualTreeHelper.GetDpi(block).PixelsPerDip;
        var formatted = new FormattedText(
            text ?? block.Text,
            CultureInfo.CurrentUICulture,
            block.FlowDirection,
            new Typeface(block.FontFamily, block.FontStyle, block.FontWeight, block.FontStretch),
            block.FontSize,
            block.Foreground,
            pixelsPerDip);
        if (maxWidth > 0)
            formatted.MaxTextWidth = maxWidth;
        return formatted;
    }

    private static IEnumerable<string> UnbreakableParts(string text)
    {
        foreach (string part in text.Split(new[] { ' ', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
            yield return part;
    }

    private static TextBlock FindText(DependencyObject root, string text)
    {
        TextBlock? found = FindTextCore(root, text);
        Assert.NotNull(found);
        return found!;
    }

    private static TextBlock? FindTextCore(DependencyObject root, string text)
    {
        if (root is TextBlock block && block.Text == text)
            return block;
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            TextBlock? found = FindTextCore(VisualTreeHelper.GetChild(root, i), text);
            if (found is not null)
                return found;
        }
        return null;
    }

    private static Grid FindRing(DependencyObject root)
    {
        Grid? found = FindRingCore(root);
        Assert.NotNull(found);
        return found!;
    }

    private static Grid? FindRingCore(DependencyObject root)
    {
        if (root is Grid grid && Math.Abs(grid.Width - HealthScoreRing.RingSize) < 0.1
            && Math.Abs(grid.Height - HealthScoreRing.RingSize) < 0.1)
            return grid;
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            Grid? found = FindRingCore(VisualTreeHelper.GetChild(root, i));
            if (found is not null)
                return found;
        }
        return null;
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "UpdateExpress", "MainWindow.xaml")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("UpdateExpress repo root");
    }
}
