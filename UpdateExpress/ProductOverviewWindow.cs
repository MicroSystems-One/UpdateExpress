using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using UpdateExpress.Services;

namespace UpdateExpress;

/// <summary>
/// Short overview: Update Express vs Windows Update, and who it is for.
/// </summary>
internal sealed class ProductOverviewWindow : Window
{
    private readonly ScrollViewer _scroll;

    public ProductOverviewWindow(bool norwegian)
    {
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
        Loaded += (_, _) => FitOverviewToWorkArea();

        var root = new Border
        {
            Margin = new Thickness(12),
            Background = Brushes.White,
            BorderBrush = ShellChrome.CardBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(16)
        };

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            CanContentScroll = false
        };
        _scroll = scroll;

        var body = new StackPanel();
        body.Children.Add(TitleBlock(
            AppLanguage.ForLanguage("Update Express – overview", norwegian ? "no" : "en"),
            16, true));
        body.Children.Add(Para(
            AppLanguage.ForLanguage("Update Express is for individuals and small businesses that do not have a dedicated patch management system (such as N-able). The goal is a more secure PC: background checks, clear reminders, and controlled install/restart — manually or more automatically based on your choices.", norwegian ? "no" : "en"),
            "#1C1C1C", bottom: 14));

        body.Children.Add(TitleBlock(
            AppLanguage.ForLanguage("Intended use", norwegian ? "no" : "en"),
            14, true));
        body.Children.Add(Bullet(AppLanguage.ForLanguage("Help the end user remember and complete Windows updates", norwegian ? "no" : "en")));
        body.Children.Add(Bullet(AppLanguage.ForLanguage("Automate what is safe (e.g. Defender), and ask before larger changes", norwegian ? "no" : "en")));
        body.Children.Add(Bullet(AppLanguage.ForLanguage("Provide a maintenance window with reminder and optional confirmed restart", norwegian ? "no" : "en")));
        body.Children.Add(Bullet(AppLanguage.ForLanguage("Help with stuck Windows Update problems (Fix update issues)", norwegian ? "no" : "en"), bottom: 14));

        body.Children.Add(TitleBlock(
            AppLanguage.ForLanguage("Update Express vs Windows Update", norwegian ? "no" : "en"),
            14, true));

        var grid = new Grid { Margin = new Thickness(0, 4, 0, 12) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var leftHead = HeaderCell(AppLanguage.ForLanguage("Update Express", norwegian ? "no" : "en"), "#005FB8");
        var rightHead = HeaderCell("Windows Update", "#5D5D5D");
        Grid.SetColumn(leftHead, 0);
        Grid.SetColumn(rightHead, 2);
        grid.Children.Add(leftHead);
        grid.Children.Add(rightHead);

        var left = new StackPanel();
        string lang = norwegian ? "no" : "en";
        foreach (var line in new[]
            {
                "One overview: Windows, drivers, applications (WinGet)",
                "Maintenance time + reminder you can confirm",
                "Background checks and optional automation",
                "Ask before install (except Defender when enabled)",
                "Repair help for common Windows Update failures",
                "Optional restart outside active hours / after confirm"
            })
            left.Children.Add(Bullet(AppLanguage.ForLanguage(line, lang), compact: true));

        var right = new StackPanel();
        foreach (var line in new[]
            {
                "Built into Windows (Settings)",
                "Microsoft largely controls timing",
                "Primarily Windows updates",
                "May install/restart more automatically",
                "Limited help when Windows Update is stuck",
                "No dedicated “problem PC” pipeline"
            })
            right.Children.Add(Bullet(AppLanguage.ForLanguage(line, lang), compact: true));

        var leftBox = new Border
        {
            Background = ShellChrome.Canvas,
            BorderBrush = ShellChrome.CardBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10),
            Child = left
        };
        var rightBox = new Border
        {
            Background = Brush("#F9F9F9"),
            BorderBrush = Brush("#E5E5E5"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10),
            Child = right
        };
        Grid.SetRow(leftBox, 1);
        Grid.SetColumn(leftBox, 0);
        Grid.SetRow(rightBox, 1);
        Grid.SetColumn(rightBox, 2);
        grid.Children.Add(leftBox);
        grid.Children.Add(rightBox);
        body.Children.Add(grid);

        body.Children.Add(TitleBlock(
            AppLanguage.ForLanguage("Good to know", norwegian ? "no" : "en"),
            14, true));
        body.Children.Add(Bullet(AppLanguage.ForLanguage("Update Express does not replace Microsoft’s update catalog — it controls when and how you follow up.", norwegian ? "no" : "en")));
        body.Children.Add(Bullet(AppLanguage.ForLanguage("Feature updates (major Windows versions) are still installed via Windows Settings.", norwegian ? "no" : "en")));
        body.Children.Add(Bullet(AppLanguage.ForLanguage("If you already have business patching (RMM), use Update Express as a complement on problem PCs — avoid dual control without turning the other off.", norwegian ? "no" : "en"),
            bottom: 10));
        body.Children.Add(Para(
            AppLanguage.ForLanguage("Update Express: Defender signatures may auto-update when enabled. Critical and general Windows updates download automatically and require confirmation before install. Optional auto-reboot after critical updates / general Windows update is off by default (confirm or outside active hours). Drivers and WinGet applications use the same ask-before-install path when enabled; firmware stays manual.", lang),
            "#5D5D5D", bottom: 4));
        // Extra scroll extent so the last disclaimer line can sit fully above Lukk.
        body.Margin = new Thickness(0, 0, 0, 8);

        var close = AppDialog.CreateChromeButton(AppLanguage.ForLanguage("Close", norwegian ? "no" : "en"), primary: true, isDefault: true);
        close.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;
        close.Margin = new Thickness(0, 8, 0, 0);
        close.Click += (_, _) => Close();

        scroll.Content = body;
        var layout = new System.Windows.Controls.DockPanel();
        System.Windows.Controls.DockPanel.SetDock(close, System.Windows.Controls.Dock.Bottom);
        layout.Children.Add(close);
        layout.Children.Add(scroll);
        root.Child = layout;
        Content = root;
    }

    /// <summary>
    /// Open tall enough for the disclaimer and Lukk. This window only: do not change the shared work-area clamp.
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
        double needed = ActualHeight + Math.Max(0, _scroll.ScrollableHeight);
        SizeToContent = SizeToContent.Manual;
        Height = Math.Min(Math.Max(needed, MinHeight), maxHeight);
        UpdateLayout();

        if (Left < area.Left) Left = area.Left;
        if (Top < area.Top) Top = area.Top;
        if (Left + ActualWidth > area.Right) Left = Math.Max(area.Left, area.Right - ActualWidth);
        if (Top + ActualHeight > area.Bottom) Top = Math.Max(area.Top, area.Bottom - ActualHeight);
        AppTheme.Apply(this);
    }

    private static TextBlock TitleBlock(string text, double size, bool bold) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
        Foreground = Brush("#1C1C1C"),
        Margin = new Thickness(0, 0, 0, 8),
        TextWrapping = TextWrapping.Wrap
    };

    private static TextBlock Para(string text, string color, double bottom = 8) => new()
    {
        Text = text,
        Foreground = Brush(color),
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 0, 0, bottom),
        LineHeight = 18
    };

    private static TextBlock Bullet(string text, bool compact = false, double bottom = 6) => new()
    {
        Text = "•  " + text,
        Foreground = Brush("#1C1C1C"),
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 0, 0, compact ? 4 : bottom),
        LineHeight = 17
    };

    private static TextBlock HeaderCell(string text, string color) => new()
    {
        Text = text,
        FontWeight = FontWeights.SemiBold,
        FontSize = 14,
        Foreground = Brush(color),
        Margin = new Thickness(0, 0, 0, 6)
    };

    private static SolidColorBrush Brush(string hex) =>
        (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
}

