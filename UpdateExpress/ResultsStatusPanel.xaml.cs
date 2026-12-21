using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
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

    private bool _offersRestart;

    internal event EventHandler? RestartRequiredRequested;

    public ResultsStatusPanel()
    {
        InitializeComponent();
        AutomationProperties.SetName(this, "Update & Maintenance Status");
        foreach (var section in ProblemSections())
            WireProblemSection(section);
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
        ShowExplanation(host);
        e.Handled = true;
    }

    private void Section_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (sender is not FrameworkElement host || !host.Focusable) return;
        if (e.Key is not (Key.Enter or Key.Space)) return;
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
        if (sender is FrameworkElement host)
            CloseExplanation(host);
    }

    private void Section_MouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (sender is FrameworkElement host && !host.IsKeyboardFocused)
            CloseExplanation(host);
    }

    private bool TryRequestRestart(FrameworkElement host)
    {
        if (!_offersRestart || !ReferenceEquals(host, StatusPanelPlannedRestart)) return false;
        CloseExplanation(host);
        RestartRequiredRequested?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private static void ShowExplanation(FrameworkElement host)
    {
        if (host.ToolTip is not System.Windows.Controls.ToolTip tip) return;
        if (tip.Content is System.Windows.Controls.TextBlock block && string.IsNullOrWhiteSpace(block.Text)) return;
        if (tip.Content is string text && string.IsNullOrWhiteSpace(text)) return;
        tip.PlacementTarget = host;
        tip.IsOpen = true;
    }

    private static void CloseExplanation(FrameworkElement host)
    {
        if (host.ToolTip is System.Windows.Controls.ToolTip tip)
            tip.IsOpen = false;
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
        UpdateColumns();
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
                Brushes.Black,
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
        CloseExplanation(host);
        host.ToolTip = string.IsNullOrWhiteSpace(model.ToolTip) ? null : ExplanationTip(model.ToolTip);
        host.Focusable = explain;
        KeyboardNavigation.SetIsTabStop(host, explain);
        host.Cursor = explain ? System.Windows.Input.Cursors.Hand : System.Windows.Input.Cursors.Arrow;
        if (!explain) CloseExplanation(host);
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

    private static System.Windows.Controls.ToolTip ExplanationTip(string text) => new()
    {
        Content = new System.Windows.Controls.TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 400
        }
    };

    private System.Windows.Media.Brush BrushFor(StatusTone tone)
    {
        string key = ResultsStatusPresentation.ToneBrushKey(tone);
        if (TryFindResource(key) is System.Windows.Media.Brush brush)
            return brush;
        if (Application.Current?.TryFindResource(key) is System.Windows.Media.Brush appBrush)
            return appBrush;
        return Brushes.Gray;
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
