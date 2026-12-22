using System.Windows;
using System.Windows.Controls;
using UpdateExpress.Services;

namespace UpdateExpress;

/// <summary>
/// Window wrapper kept for layout tests. The left-menu overview page hosts
/// <see cref="ProductOverviewView"/> in the main window.
/// </summary>
internal sealed class ProductOverviewWindow : Window
{
    private readonly ScrollViewer? _scroll;
    private readonly ProductOverviewView _view;

    internal static readonly string[] AbbreviationLines = ProductOverviewView.AbbreviationLines;

    public ProductOverviewWindow(bool norwegian)
    {
        _view = new ProductOverviewView(norwegian);
        Title = AppLanguage.ForLanguage("About Update Express", norwegian ? "no" : "en");
        AppIcon.Apply(this);
        Width = 1040;
        MinWidth = 920;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.CanResizeWithGrip;
        ShowInTaskbar = false;
        ShellChrome.ApplyWindow(this);
        SizeToContent = SizeToContent.Height;
        Content = _view;
        Loaded += (_, _) => FitOverviewToWorkArea();
        _scroll = FindScroll(_view);
    }

    private static ScrollViewer? FindScroll(DependencyObject root)
    {
        if (root is ScrollViewer scroll) return scroll;
        if (root is System.Windows.Controls.UserControl control && control.Content is DependencyObject child)
            return FindScroll(child);
        if (root is Border border && border.Child is DependencyObject inner)
            return FindScroll(inner);
        if (root is System.Windows.Controls.Panel panel)
        {
            foreach (UIElement item in panel.Children)
            {
                var found = FindScroll(item);
                if (found is not null) return found;
            }
        }
        return null;
    }

    /// <summary>
    /// Open tall enough for the abbreviations, disclaimer, and Lukk. This window only: do not change the shared work-area clamp.
    /// </summary>
    private void FitOverviewToWorkArea()
    {
        var area = SystemParameters.WorkArea;
        double maxWidth = Math.Max(MinWidth, area.Width - 16);
        double maxHeight = Math.Max(MinHeight, area.Height - 8);
        MaxWidth = maxWidth;
        MaxHeight = maxHeight;
        if (Width > maxWidth) Width = maxWidth;

        SizeToContent = SizeToContent.Height;
        UpdateLayout();
        double needed = ActualHeight + Math.Max(0, _scroll?.ScrollableHeight ?? 0);
        SizeToContent = SizeToContent.Manual;
        Height = Math.Min(Math.Max(needed, MinHeight), maxHeight);
        UpdateLayout();

        if (Left < area.Left) Left = area.Left;
        if (Top < area.Top) Top = area.Top;
        if (Left + ActualWidth > area.Right) Left = Math.Max(area.Left, area.Right - ActualWidth);
        if (Top + ActualHeight > area.Bottom) Top = Math.Max(area.Top, area.Bottom - ActualHeight);
        AppTheme.Apply(this);
    }

    private static void PlaceClose(Button close)
    {
        DockPanel.SetDock(close, System.Windows.Controls.Dock.Bottom);
    }
}
