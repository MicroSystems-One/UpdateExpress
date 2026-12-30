using System.Windows;
using System.Windows.Media;

namespace UpdateExpress;

/// <summary>PC Assist shell tokens shared by the main window and install dialogs.</summary>
internal static class ShellChrome
{
    internal static readonly System.Windows.Media.FontFamily BodyFont = new("Segoe UI Variable Text, Segoe UI");
    /// <summary>Same family as body text. Titles use a larger size, not a different face.</summary>
    internal static readonly System.Windows.Media.FontFamily DisplayFont = BodyFont;
    internal const double CaptionSize = 12;
    internal const double BodySize = 14;
    /// <summary>Header, page title, and left-nav labels share this size.</summary>
    internal const double TitleSize = 16;
    internal const double SectionSize = 18;
    internal const double ScoreSize = 22;
    internal const double ActionButtonHeight = 27;
    internal static readonly SolidColorBrush Canvas = Brush("#F7F7F7");
    internal static readonly SolidColorBrush Card = Brushes.White;
    internal static readonly SolidColorBrush CardBorder = Brush("#F0F0F0");
    internal static readonly SolidColorBrush Accent = Brush("#005FB8");
    internal static readonly SolidColorBrush TextPrimary = Brush("#242424");
    internal static readonly SolidColorBrush TextSecondary = Brush("#616161");
    internal static readonly SolidColorBrush TextDisabled = Brush("#8A8A8A");
    internal static readonly SolidColorBrush TextUnknown = TextDisabled;
    internal static readonly SolidColorBrush Success = Brush("#107C41");
    internal static readonly SolidColorBrush Warning = Brush("#CA5010");
    internal static readonly SolidColorBrush Error = Brush("#C42B1C");
    internal static readonly SolidColorBrush PriorityPurple = Brush("#6A1B9A");
    internal static readonly SolidColorBrush PriorityBrown = Brush("#6D4C41");
    internal static readonly SolidColorBrush ButtonBorder = Brush("#E5E5E5");
    internal const string SuccessHex = "#107C41";
    internal const string WarningHex = "#CA5010";
    internal const string ErrorHex = "#C42B1C";
    internal const string UnknownHex = "#8A8A8A";
    internal const string AccentHex = "#005FB8";
    internal const string PrimaryHex = "#242424";
    internal const string SecondaryHex = "#616161";
    /// <summary>Large card corner radius for the setup window and installer windows.</summary>
    internal const double WindowCornerRadius = RoundedWindowChrome.CornerRadiusValue;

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
        KeepInsideWorkArea(window, area);
    }

    /// <summary>
    /// After a shown window grows, move it so the bottom stays above the taskbar
    /// and the sides stay inside the work area.
    /// </summary>
    private static void KeepInsideWorkArea(Window window, Rect area)
    {
        if (!window.IsLoaded) return;
        double width = Math.Max(double.IsNaN(window.Width) ? 0 : window.Width, window.ActualWidth);
        double height = Math.Max(double.IsNaN(window.Height) ? 0 : window.Height, window.ActualHeight);
        if (double.IsNaN(width) || double.IsNaN(height) || double.IsNaN(window.Left) || double.IsNaN(window.Top))
            return;
        if (window.Left + width > area.Right)
            window.Left = Math.Max(area.Left, area.Right - width);
        if (window.Top + height > area.Bottom)
            window.Top = Math.Max(area.Top, area.Bottom - height);
        if (window.Left < area.Left) window.Left = area.Left;
        if (window.Top < area.Top) window.Top = area.Top;
    }

    internal static void ApplyWindow(Window window)
    {
        window.Background = Canvas;
        window.Foreground = TextPrimary;
        window.FontFamily = BodyFont;
        window.FontSize = 14;
        AppTheme.EnsureStarted();
        AppTheme.Apply(window);
    }

    /// <summary>
    /// Open tall enough for the content. If the content is taller than the work area,
    /// use the work area and leave scrolling to the window's own content.
    /// </summary>
    internal static void OpenToContent(Window window)
    {
        window.SizeToContent = SizeToContent.Height;
        FitToWorkArea(window);
        window.Loaded += (_, _) =>
        {
            FitToWorkArea(window);
            double limit = Math.Max(window.MinHeight, SystemParameters.WorkArea.Height - 24);
            if (window.ActualHeight > limit + 0.5)
            {
                window.SizeToContent = SizeToContent.Manual;
                window.Height = limit;
            }
        };
    }
}
