using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WpfOrientation = System.Windows.Controls.Orientation;
using WpfHorizontalAlignment = System.Windows.HorizontalAlignment;
using WpfVerticalAlignment = System.Windows.VerticalAlignment;

namespace UpdateExpress;

/// <summary>
/// The look the restart notice and the scheduled-install notice share: app icon in the title
/// bar, grey page, white rounded card, heading, bold line, large blue line, grey text and one
/// centred row of rounded buttons. Look only; each window decides how it behaves.
/// </summary>
internal static class NoticeLook
{
    internal const double ButtonHeight = 27;

    internal static void ApplyTo(Window window)
    {
        AppIcon.Apply(window);
        window.Width = 640;
        window.MinWidth = 560;
        ShellChrome.FitToWorkArea(window);
        window.SizeToContent = SizeToContent.Height;
        window.ResizeMode = ResizeMode.NoResize;
        window.Background = ShellChrome.Canvas;
        window.FontFamily = ShellChrome.BodyFont;
        window.FontSize = 14;
    }

    internal static TextBlock Heading(string text) => new()
    {
        Text = text,
        FontFamily = ShellChrome.DisplayFont,
        FontSize = 16,
        FontWeight = FontWeights.SemiBold,
        Foreground = ShellChrome.TextPrimary,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 0, 0, 6)
    };

    internal static TextBlock Strong(string text) => new()
    {
        Text = text,
        FontSize = 14,
        FontWeight = FontWeights.SemiBold,
        Foreground = ShellChrome.TextPrimary,
        TextTrimming = TextTrimming.CharacterEllipsis,
        Margin = new Thickness(0, 0, 0, 8)
    };

    internal static TextBlock Highlight() => new()
    {
        FontSize = 16,
        FontWeight = FontWeights.SemiBold,
        FontFamily = ShellChrome.DisplayFont,
        Foreground = ShellChrome.Accent,
        Margin = new Thickness(0, 0, 0, 10)
    };

    internal static TextBlock Body(string text) => new()
    {
        Text = text,
        FontSize = 14,
        TextWrapping = TextWrapping.Wrap,
        Foreground = ShellChrome.TextSecondary,
        LineHeight = 20,
        Margin = new Thickness(0, 0, 0, 16)
    };

    internal static Button ChromeButton(string content, bool primary)
    {
        var b = AppDialog.CreateChromeButton(content, primary);
        b.Height = ButtonHeight;
        b.MinHeight = ButtonHeight;
        b.MaxHeight = ButtonHeight;
        b.MinWidth = 132;
        b.Padding = new Thickness(12, 0, 12, 0);
        b.Margin = new Thickness(4, 0, 4, 0);
        b.VerticalAlignment = WpfVerticalAlignment.Center;
        b.FontSize = 14;
        return b;
    }

    internal static StackPanel ButtonRow(params Button[] buttons)
    {
        var row = new StackPanel
        {
            Orientation = WpfOrientation.Horizontal,
            HorizontalAlignment = WpfHorizontalAlignment.Center,
            VerticalAlignment = WpfVerticalAlignment.Center,
            Height = ButtonHeight
        };
        foreach (var button in buttons) row.Children.Add(button);
        return row;
    }

    internal static Border Card(params UIElement[] rows)
    {
        var stack = new StackPanel();
        foreach (var row in rows) stack.Children.Add(row);
        return new Border
        {
            Margin = new Thickness(18),
            Background = Brushes.White,
            BorderBrush = ShellChrome.CardBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(22),
            Child = stack
        };
    }
}
