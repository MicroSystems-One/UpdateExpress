using System.Windows;
using System.Windows.Media;

namespace UpdateExpress;

/// <summary>PC Assist shell tokens shared by the main window and install dialogs.</summary>
internal static class ShellChrome
{
    internal static readonly System.Windows.Media.FontFamily BodyFont = new("Segoe UI Variable Text, Segoe UI");
    internal static readonly System.Windows.Media.FontFamily DisplayFont = new("Segoe UI Variable Display, Segoe UI");
    internal static readonly SolidColorBrush Canvas = Brush("#F7F7F7");
    internal static readonly SolidColorBrush Card = Brushes.White;
    internal static readonly SolidColorBrush CardBorder = Brush("#F0F0F0");
    internal static readonly SolidColorBrush Accent = Brush("#005FB8");
    internal static readonly SolidColorBrush TextPrimary = Brush("#242424");
    internal static readonly SolidColorBrush TextSecondary = Brush("#616161");
    internal static readonly SolidColorBrush ButtonBorder = Brush("#E5E5E5");

    internal static SolidColorBrush Brush(string hex)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        return brush;
    }

    /// <summary>Keep the opening size inside the current work area so the window can open fully on this screen.</summary>
    internal static void FitToWorkArea(Window window)
    {
        var area = SystemParameters.WorkArea;
        double maxWidth = Math.Max(window.MinWidth, area.Width - 24);
        double maxHeight = Math.Max(window.MinHeight, area.Height - 24);
        if (!double.IsNaN(window.Width) && window.Width > maxWidth) window.Width = maxWidth;
        if (!double.IsNaN(window.Height) && window.Height > maxHeight) window.Height = maxHeight;
        if (window.MinWidth > maxWidth) window.MinWidth = maxWidth;
        if (window.MinHeight > maxHeight) window.MinHeight = maxHeight;
    }

    internal static void ApplyWindow(Window window)
    {
        window.Background = Canvas;
        window.FontFamily = BodyFont;
        window.FontSize = 14;
        AppTheme.EnsureStarted();
        AppTheme.Apply(window);
    }
}
