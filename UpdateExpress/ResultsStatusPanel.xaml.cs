using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using UpdateExpress.Services;

namespace UpdateExpress;

public partial class ResultsStatusPanel : System.Windows.Controls.UserControl
{
    private static readonly Geometry RefreshGeometry = Geometry.Parse("M20.2,12 A8.2,8.2 0 1 1 17.6,5.6 M17.6,5.6 L17.8,9.4 M17.6,5.6 L13.8,5.8");
    private static readonly Geometry ClockGeometry = Geometry.Parse("M12,4.2 A7.8,7.8 0 1 1 11.9,4.2 M12,7.2 V12.2 L15.4,14.2");
    private static readonly Geometry CheckCircleGeometry = Geometry.Parse("M12,3.6 A8.4,8.4 0 1 1 11.9,3.6 M8.2,12.2 L10.8,14.8 L16.2,9.2");
    private static readonly Geometry CalendarClockGeometry = Geometry.Parse("M5,6.2 H15.2 V16.8 H5 Z M5,9.2 H15.2 M8,4.4 V7.2 M12.2,4.4 V7.2 M16.4,13.2 A4.2,4.2 0 1 1 16.3,13.2 M16.4,11.4 V13.4 L17.8,14.4");
    private static readonly Geometry HistoryGeometry = Geometry.Parse("M5.2,8.2 A7.6,7.6 0 1 0 6.4,6.2 M5.2,8.2 V4.8 M5.2,8.2 H8.6 M12,8 V12.2 L15,14");
    private static readonly Geometry PowerGeometry = Geometry.Parse("M12,4.2 V11.2 M7.4,6.6 A6.8,6.8 0 1 0 16.6,6.6");
    private static readonly Geometry ErrorCircleGeometry = Geometry.Parse("M12,3.6 A8.4,8.4 0 1 1 11.9,3.6 M12,7.6 V13 M12,15.6 V16.2");
    private static readonly Geometry WarningTriangleGeometry = Geometry.Parse("M12,4.2 L20.4,18.6 H3.6 Z M12,9.2 V13.4 M12,15.6 V16.2");
    private static readonly Geometry WarningCircleGeometry = Geometry.Parse("M12,3.6 A8.4,8.4 0 1 1 11.9,3.6 M12,7.6 V13 M12,15.6 V16.2");
    private static readonly Geometry InformationGeometry = Geometry.Parse("M12,3.6 A8.4,8.4 0 1 1 11.9,3.6 M12,10.6 V16.2 M12,7.6 V8.2");
    private static readonly Geometry SpinnerGeometry = Geometry.Parse("M12,3.2 A8.8,8.8 0 1 1 4.4,7.2");

    private readonly DoubleAnimation _spin = new(0, 360, TimeSpan.FromSeconds(1.15))
    {
        RepeatBehavior = RepeatBehavior.Forever
    };

    /// <summary>Slow, small opacity change for “Restart required” / “Omstart kreves”.</summary>
    internal const double RestartRequiredPulseSeconds = 2.8;
    internal const double RestartRequiredPulseMinOpacity = 0.78;

    private static readonly DoubleAnimation RestartRequiredPulse = CreateRestartRequiredPulse();

    private bool _offersRestart;
    private bool _restartRequiredPulsing;
    private FrameworkElement? _openExplanation;
    private bool _explanationPinned;
    private Window? _explanationWindow;
    private Popup? _explanationPopup;
    private Border? _explanationChrome;
    private TextBlock? _explanationText;

    internal event EventHandler? RestartRequiredRequested;

    public ResultsStatusPanel()
    {
        InitializeComponent();
        AutomationProperties.SetName(this, "Update & Maintenance Status");
        foreach (var section in ProblemSections())
            WireProblemSection(section);
        Loaded += (_, _) => HookOutsideClick();
        Unloaded += (_, _) =>
        {
            CloseOpenExplanation();
            UnhookOutsideClick();
            SetRestartRequiredPulse(false);
        };
    }

    private FrameworkElement[] ProblemSections() =>
    [
        StatusPanelLastCheck, StatusPanelNextCheck, StatusPanelLastMaintenance,
        StatusPanelNextInstall, StatusPanelLastRestart, StatusPanelPlannedRestart
    ];

    private void WireProblemSection(FrameworkElement host)
    {
        host.MouseLeftButtonUp += Section_MouseLeftButtonUp;
        host.KeyDown += Section_KeyDown;
        host.GotKeyboardFocus += Section_GotKeyboardFocus;
        host.LostKeyboardFocus += Section_LostKeyboardFocus;
        host.MouseLeave += Section_MouseLeave;
    }

    private void Section_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement host || !host.Focusable) return;
        host.Focus();
        if (TryRequestRestart(host))
        {
            e.Handled = true;
            return;
        }
        // Focus already opens the explanation. A click keeps it open; a click elsewhere dismisses it.
        ShowExplanation(host);
        e.Handled = true;
    }

    private void Section_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (sender is not FrameworkElement host || !host.Focusable) return;
        if (e.Key is not (Key.Enter or Key.Space or Key.Escape)) return;
        if (e.Key == Key.Escape)
        {
            CloseExplanation(host);
            e.Handled = true;
            return;
        }
        if (!TryRequestRestart(host))
            ShowExplanation(host);
        e.Handled = true;
    }

    private void Section_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is FrameworkElement host && host.Focusable)
            ShowExplanation(host);
    }

    private void Section_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        // A status refresh can move focus. Keep a pinned explanation until the user dismisses it.
        if (sender is FrameworkElement host && !_explanationPinned)
            CloseExplanation(host);
    }

    private void Section_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (sender is FrameworkElement host && !_explanationPinned && !host.IsKeyboardFocused)
            CloseExplanation(host);
    }

    private bool TryRequestRestart(FrameworkElement host)
    {
        if (!_offersRestart || !ReferenceEquals(host, StatusPanelPlannedRestart)) return false;
        CloseExplanation(host);
        // Show the Yes/No dialog after this click returns. No leaves the window open.
        Dispatcher.BeginInvoke(new Action(() => RestartRequiredRequested?.Invoke(this, EventArgs.Empty)));
        return true;
    }

    private void ShowExplanation(FrameworkElement host)
    {
        string? text = ExplanationText(host);
        if (string.IsNullOrWhiteSpace(text)) return;
        if (_openExplanation is not null && !ReferenceEquals(_openExplanation, host))
            CloseExplanation(_openExplanation);
        EnsureExplanationPopup();
        _explanationText!.Text = text;
        ThemeExplanationPopup();
        _explanationPopup!.PlacementTarget = host;
        _explanationPopup.IsOpen = true;
        _openExplanation = host;
        _explanationPinned = true;
        ToolTipService.SetIsEnabled(host, false);
        HookOutsideClick();
    }

    private void CloseExplanation(FrameworkElement host)
    {
        if (!ReferenceEquals(_openExplanation, host)) return;
        CloseOpenExplanation();
    }

    private void CloseOpenExplanation()
    {
        if (_explanationPopup is not null)
            _explanationPopup.IsOpen = false;
        if (_openExplanation is not null)
            ToolTipService.SetIsEnabled(_openExplanation, true);
        _openExplanation = null;
        _explanationPinned = false;
    }

    private bool ExplanationIsOpen(FrameworkElement host) =>
        ReferenceEquals(_openExplanation, host) && _explanationPopup is { IsOpen: true };

    private static string? ExplanationText(FrameworkElement host)
    {
        if (host.ToolTip is System.Windows.Controls.ToolTip tip)
        {
            if (tip.Content is System.Windows.Controls.TextBlock block) return block.Text;
            if (tip.Content is string tipText) return tipText;
        }
        return host.ToolTip as string;
    }

    private void EnsureExplanationPopup()
    {
        if (_explanationPopup is not null) return;
        _explanationText = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 400
        };
        _explanationChrome = new Border
        {
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 6, 8, 6),
            CornerRadius = new CornerRadius(4),
            MaxWidth = 420,
            Child = _explanationText
        };
        _explanationPopup = new Popup
        {
            Placement = PlacementMode.Bottom,
            VerticalOffset = 4,
            AllowsTransparency = true,
            StaysOpen = true,
            Child = _explanationChrome
        };
        // The pinned click explanation belongs to this panel.
        AddLogicalChild(_explanationPopup);
    }

    private void ThemeExplanationPopup()
    {
        if (_explanationChrome is null || _explanationText is null) return;
        bool dark = AppTheme.IsDark;
        var background = BrushFrom(dark ? "#2C2C2C" : "#FFFFFF");
        var foreground = BrushFrom(dark ? "#F3F3F3" : "#242424");
        var border = BrushFrom(dark ? "#3F3F3F" : "#E5E5E5");
        _explanationChrome.Background = background;
        _explanationChrome.BorderBrush = border;
        _explanationText.Foreground = foreground;
    }

    private void HookOutsideClick()
    {
        var window = Window.GetWindow(this);
        if (window is null || ReferenceEquals(window, _explanationWindow)) return;
        UnhookOutsideClick();
        _explanationWindow = window;
        window.PreviewMouseDown += Window_PreviewMouseDown;
        window.PreviewKeyDown += Window_PreviewKeyDown;
    }

    private void UnhookOutsideClick()
    {
        if (_explanationWindow is null) return;
        _explanationWindow.PreviewMouseDown -= Window_PreviewMouseDown;
        _explanationWindow.PreviewKeyDown -= Window_PreviewKeyDown;
        _explanationWindow = null;
    }

    private void Window_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_openExplanation is null || !_explanationPinned) return;
        if (e.OriginalSource is DependencyObject source &&
            (IsInside(_openExplanation, source) || IsInsidePopup(source)))
            return;
        CloseExplanation(_openExplanation);
    }

    private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != Key.Escape || _openExplanation is null) return;
        CloseExplanation(_openExplanation);
    }

    private bool IsInsidePopup(DependencyObject source)
    {
        if (_explanationChrome is null) return false;
        return IsInside(_explanationChrome, source);
    }

    private static bool IsInside(FrameworkElement host, DependencyObject source)
    {
        for (DependencyObject? node = source; node is not null; node = ParentOf(node))
        {
            if (ReferenceEquals(node, host)) return true;
        }
        return false;
    }

    private static DependencyObject? ParentOf(DependencyObject node)
    {
        if (node is Visual or System.Windows.Media.Media3D.Visual3D)
            return VisualTreeHelper.GetParent(node) ?? LogicalTreeHelper.GetParent(node);
        return LogicalTreeHelper.GetParent(node);
    }

    internal void Apply(StatusSectionModel[] sections, string panelName)
    {
        if (sections.Length != 6) return;
        AutomationProperties.SetName(this, panelName);
        _offersRestart = sections[5].OffersRestart;
        ApplySection(StatusPanelLastCheck, StatusPanelLastCheckLabel, StatusPanelLastCheckPrimary, StatusPanelLastCheckSecondary,
            StatusPanelLastCheckIcon, StatusPanelLastCheckSpin, StatusPanelLastCheckRotate, sections[0]);
        ApplySection(StatusPanelNextCheck, StatusPanelNextCheckLabel, StatusPanelNextCheckPrimary, StatusPanelNextCheckSecondary,
            StatusPanelNextCheckIcon, null, null, sections[1]);
        ApplySection(StatusPanelLastMaintenance, StatusPanelLastMaintenanceLabel, StatusPanelLastMaintenancePrimary, StatusPanelLastMaintenanceSecondary,
            StatusPanelLastMaintenanceIcon, StatusPanelLastMaintenanceSpin, StatusPanelLastMaintenanceRotate, sections[2]);
        ApplySection(StatusPanelNextInstall, StatusPanelNextInstallLabel, StatusPanelNextInstallPrimary, StatusPanelNextInstallSecondary,
            StatusPanelNextInstallIcon, null, null, sections[3]);
        ApplySection(StatusPanelLastRestart, StatusPanelLastRestartLabel, StatusPanelLastRestartPrimary, StatusPanelLastRestartSecondary,
            StatusPanelLastRestartIcon, null, null, sections[4]);
        ApplySection(StatusPanelPlannedRestart, StatusPanelPlannedRestartLabel, StatusPanelPlannedRestartPrimary, StatusPanelPlannedRestartSecondary,
            StatusPanelPlannedRestartIcon, StatusPanelPlannedRestartSpin, StatusPanelPlannedRestartRotate, sections[5]);
        SetRestartRequiredPulse(sections[5].OffersRestart);
        UpdateColumns();
    }

    private void SetRestartRequiredPulse(bool pulse)
    {
        // Status refresh runs on a timer. Restarting the animation each time would hitch the pulse.
        if (pulse)
        {
            if (_restartRequiredPulsing) return;
            StatusPanelPlannedRestartPrimary.BeginAnimation(UIElement.OpacityProperty, null);
            StatusPanelPlannedRestartPrimary.Opacity = 1;
            // Windows "Show animations" / reduced motion.
            if (!SystemParameters.ClientAreaAnimation) return;
            StatusPanelPlannedRestartPrimary.BeginAnimation(UIElement.OpacityProperty, RestartRequiredPulse);
            _restartRequiredPulsing = true;
            return;
        }

        StatusPanelPlannedRestartPrimary.BeginAnimation(UIElement.OpacityProperty, null);
        StatusPanelPlannedRestartPrimary.ClearValue(UIElement.OpacityProperty);
        StatusPanelPlannedRestartPrimary.Opacity = 1;
        _restartRequiredPulsing = false;
    }

    private static DoubleAnimation CreateRestartRequiredPulse()
    {
        var pulse = new DoubleAnimation
        {
            From = 1.0,
            To = RestartRequiredPulseMinOpacity,
            Duration = TimeSpan.FromSeconds(RestartRequiredPulseSeconds),
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        pulse.Freeze();
        return pulse;
    }

    private void Panel_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateColumns();

    private void UpdateColumns()
    {
        if (SectionGrid is null) return;
        // Use the panel content width the sections actually receive, not the window width.
        double width = SectionGrid.ActualWidth;
        if (width <= 0) width = Math.Max(0, ActualWidth - 26);
        // Six columns only when each section can keep the current words intact.
        double slot = ResultsStatusPresentation.SectionSlot(LongestCurrentWordWidth());
        foreach (var child in SectionGrid.Children)
        {
            if (child is FrameworkElement element)
            {
                double needed = element.MinWidth + element.Margin.Left + element.Margin.Right;
                if (needed > slot) slot = needed;
            }
        }
        int columns = ResultsStatusPresentation.ColumnCount(width, slot);
        if (SectionGrid.Columns != columns)
            SectionGrid.Columns = columns;
    }

    private double LongestCurrentWordWidth()
    {
        double longest = 0;
        foreach (var block in CurrentTextBlocks())
            longest = Math.Max(longest, LongestWordWidth(block));
        return longest;
    }

    private System.Windows.Controls.TextBlock[] CurrentTextBlocks() =>
    [
        StatusPanelLastCheckLabel, StatusPanelLastCheckPrimary, StatusPanelLastCheckSecondary,
        StatusPanelNextCheckLabel, StatusPanelNextCheckPrimary, StatusPanelNextCheckSecondary,
        StatusPanelLastMaintenanceLabel, StatusPanelLastMaintenancePrimary, StatusPanelLastMaintenanceSecondary,
        StatusPanelNextInstallLabel, StatusPanelNextInstallPrimary, StatusPanelNextInstallSecondary,
        StatusPanelLastRestartLabel, StatusPanelLastRestartPrimary, StatusPanelLastRestartSecondary,
        StatusPanelPlannedRestartLabel, StatusPanelPlannedRestartPrimary, StatusPanelPlannedRestartSecondary
    ];

    private static double LongestWordWidth(System.Windows.Controls.TextBlock block)
    {
        string text = block.Text ?? "";
        if (text.Length == 0) return 0;
        double longest = 0;
        double pixelsPerDip = 1;
        try { pixelsPerDip = VisualTreeHelper.GetDpi(block).PixelsPerDip; }
        catch { /* measure in DIPs if the visual is not yet on a screen */ }
        var typeface = new Typeface(block.FontFamily, block.FontStyle, block.FontWeight, block.FontStretch);
        foreach (string word in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var formatted = new FormattedText(
                word,
                CultureInfo.CurrentCulture,
                System.Windows.FlowDirection.LeftToRight,
                typeface,
                block.FontSize,
                ShellChrome.TextPrimary,
                pixelsPerDip);
            if (formatted.Width > longest)
                longest = formatted.Width;
        }
        return longest;
    }

    private void ApplySection(
        FrameworkElement host,
        System.Windows.Controls.TextBlock label,
        System.Windows.Controls.TextBlock primary,
        System.Windows.Controls.TextBlock secondary,
        Path icon,
        Path? spin,
        RotateTransform? rotate,
        StatusSectionModel model)
    {
        label.Text = model.Label;
        primary.Text = model.Primary;
        secondary.Text = model.Secondary;
        secondary.Visibility = string.IsNullOrWhiteSpace(model.Secondary) ? Visibility.Collapsed : Visibility.Visible;
        bool explain = model.ExplainsProblem && !string.IsNullOrWhiteSpace(model.ToolTip);
        bool keepOpen = ExplanationIsOpen(host) || (_explanationPinned && ReferenceEquals(_openExplanation, host));
        // Reuse the hover tooltip. The pinned explanation is a separate popup.
        UpdateExplanationTip(host, model.ToolTip);
        host.Focusable = explain;
        KeyboardNavigation.SetIsTabStop(host, explain);
        host.Cursor = explain ? System.Windows.Input.Cursors.Hand : System.Windows.Input.Cursors.Arrow;
        if (!explain)
            CloseExplanation(host);
        else if (keepOpen)
            ShowExplanation(host);
        string automation = string.IsNullOrWhiteSpace(model.Secondary)
            ? model.Label + ": " + model.Primary
            : model.Label + ": " + model.Primary + ", " + model.Secondary;
        AutomationProperties.SetName(host, automation);
        AutomationProperties.SetHelpText(host, model.ToolTip);

        System.Windows.Media.Brush brush = BrushFor(model.Tone);
        bool spinning = model.Animate || model.Icon == StatusIconKind.Spinner;
        if (spin is not null)
        {
            spin.Visibility = spinning ? Visibility.Visible : Visibility.Collapsed;
            spin.SetCurrentValue(Shape.StrokeProperty, brush);
            icon.Visibility = spinning ? Visibility.Collapsed : Visibility.Visible;
            if (rotate is not null)
            {
                rotate.BeginAnimation(RotateTransform.AngleProperty, null);
                if (spinning && SystemParameters.ClientAreaAnimation)
                    rotate.BeginAnimation(RotateTransform.AngleProperty, _spin);
            }
        }

        if (!spinning)
        {
            icon.Data = GeometryFor(model.Icon);
            icon.SetCurrentValue(Shape.StrokeProperty, brush);
        }
        else if (spin is null)
        {
            icon.Data = SpinnerGeometry;
            icon.SetCurrentValue(Shape.StrokeProperty, brush);
        }
    }

    private void UpdateExplanationTip(FrameworkElement host, string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            CloseExplanation(host);
            host.ToolTip = null;
            return;
        }

        if (host.ToolTip is System.Windows.Controls.ToolTip existing
            && existing.Content is System.Windows.Controls.TextBlock block)
        {
            block.Text = text;
            ThemeExplanation(existing);
            if (ExplanationIsOpen(host) && _explanationText is not null)
            {
                _explanationText.Text = text;
                ThemeExplanationPopup();
            }
            return;
        }

        host.ToolTip = ExplanationTip(text);
    }

    private System.Windows.Controls.ToolTip ExplanationTip(string text)
    {
        var tip = new System.Windows.Controls.ToolTip
        {
            Content = new System.Windows.Controls.TextBlock
            {
                Text = text,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 400
            }
        };
        // The popup is outside this control's tree, so assign the panel style explicitly.
        if (TryFindResource(typeof(System.Windows.Controls.ToolTip)) is Style style)
            tip.Style = style;
        tip.Opened += (_, _) => ThemeExplanation(tip);
        ThemeExplanation(tip);
        return tip;
    }

    private static void ThemeExplanation(System.Windows.Controls.ToolTip tip)
    {
        // Tooltips open in a popup that AppTheme does not walk with the window.
        // Use the same dark colors AppTheme maps from the light tooltip values.
        bool dark = AppTheme.IsDark;
        var background = BrushFrom(dark ? "#2C2C2C" : "#FFFFFF");
        var foreground = BrushFrom(dark ? "#F3F3F3" : "#242424");
        var border = BrushFrom(dark ? "#3F3F3F" : "#E5E5E5");
        tip.SetCurrentValue(System.Windows.Controls.Control.BackgroundProperty, background);
        tip.SetCurrentValue(System.Windows.Controls.Control.ForegroundProperty, foreground);
        tip.SetCurrentValue(System.Windows.Controls.Control.BorderBrushProperty, border);
        if (tip.Content is System.Windows.Controls.TextBlock block)
            block.SetCurrentValue(System.Windows.Controls.TextBlock.ForegroundProperty, foreground);
    }

    private static SolidColorBrush BrushFrom(string hex)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        return brush;
    }

    private System.Windows.Media.Brush BrushFor(StatusTone tone)
    {
        string key = ResultsStatusPresentation.ToneBrushKey(tone);
        if (TryFindResource(key) is System.Windows.Media.Brush brush)
            return brush;
        if (Application.Current?.TryFindResource(key) is System.Windows.Media.Brush appBrush)
            return appBrush;
        return ShellChrome.TextUnknown;
    }

    private static Geometry GeometryFor(StatusIconKind icon) => icon switch
    {
        StatusIconKind.Clock => ClockGeometry,
        StatusIconKind.CheckCircle => CheckCircleGeometry,
        StatusIconKind.CalendarClock => CalendarClockGeometry,
        StatusIconKind.History => HistoryGeometry,
        StatusIconKind.Power => PowerGeometry,
        StatusIconKind.ErrorCircle => ErrorCircleGeometry,
        StatusIconKind.WarningTriangle => WarningTriangleGeometry,
        StatusIconKind.WarningCircle => WarningCircleGeometry,
        StatusIconKind.Information => InformationGeometry,
        StatusIconKind.Spinner => SpinnerGeometry,
        _ => RefreshGeometry
    };
}
