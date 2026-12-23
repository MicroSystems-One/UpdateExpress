using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using UpdateExpress.Services;

namespace UpdateExpress;

public sealed class InstallationQueueItem(string source, string name) : System.ComponentModel.INotifyPropertyChanged
{
    public string Source { get; } = source;
    public string Name { get; } = name;
    /// <summary>WUA UpdateID of the queued update. Empty for WinGet. Ties the outcome row to its Windows Update history event.</summary>
    public string UpdateId { get; init; } = "";
    private string _state = "Pending";
    public string State
    {
        get => _state;
        set
        {
            _state = value;
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(State)));
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(IsClickableStatus)));
        }
    }
    private string? _tip;
    public string? Tip
    {
        get => _tip;
        set
        {
            _tip = value;
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Tip)));
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(IsClickableStatus)));
        }
    }
    /// <summary>Non-success terminal statuses can open installation help.</summary>
    public bool IsClickableStatus => InstallationManagerWindow.IsHelpfulStatus(_state);
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
}

public sealed class InstallationManagerWindow : Window
{
    private readonly ObservableCollection<InstallationQueueItem> _items;
    private readonly TextBlock _stage;
    private readonly TextBlock _notice;
    private readonly TextBlock _counter;
    private readonly System.Windows.Controls.ProgressBar _bar;
    private readonly Button _start;
    private readonly Button _cancel;
    private readonly DispatcherTimer _clock;
    private readonly TextBlock _elapsed;
    private readonly TextBlock _autoCloseCountdown;
    private DispatcherTimer? _autoCloseTimer;
    private readonly bool _norwegian;
    private readonly bool _unattended;
    private DateTime _started;
    private bool _running;
    private readonly System.Windows.Controls.ListView _list;
    private WuaActivity? _live;
    private DateTime _liveSince;

    /// <summary>Matches Installation Manager's existing post-finish auto-close (15 s).</summary>
    private const int AutoCloseSeconds = 15;
    public InstallationManagerWindow(List<InstallationQueueItem> items, string? subtitle = null, bool norwegian = false, bool unattended = false)
    {
        _norwegian = norwegian;
        _unattended = unattended;
        Title = AppLanguage.ForLanguage("Update Express – Installation Manager", norwegian ? "no" : "en");
        AppIcon.Apply(this);
        Width = 940; Height = 580; MinWidth = 760; MinHeight = 460;
        ShellChrome.FitToWorkArea(this);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShellChrome.ApplyWindow(this);
        _items = new ObservableCollection<InstallationQueueItem>(items);
        foreach (var item in _items)
        {
            if (item.State is "Pending" or "Venter")
                item.State = AppLanguage.ForLanguage("Pending", norwegian ? "no" : "en");
        }
        var root = new DockPanel { Margin = new Thickness(20) };
        Content = root;
        // Fixed-height footer: countdown (when finished) + Install + Close on one 27-DIP row.
        // A local template removes theme-specific minimum sizing and internal padding.
        var bottom = new Grid { Height = 27, MinHeight = 27, MaxHeight = 27, VerticalAlignment = System.Windows.VerticalAlignment.Bottom, HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch, Margin = new Thickness(0, 12, 0, 0) };
        bottom.RowDefinitions.Add(new RowDefinition { Height = new GridLength(27) });
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);
        var buttonStyle = CreateFooterButtonStyle(primary: false);
        var primaryStyle = CreateFooterButtonStyle(primary: true);
        _autoCloseCountdown = new TextBlock
        {
            Text = "",
            FontSize = 14,
            Foreground = ShellChrome.TextSecondary,
            VerticalAlignment = System.Windows.VerticalAlignment.Center,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            Margin = new Thickness(0, 0, 4, 0),
            Visibility = Visibility.Collapsed
        };
        _start = new Button
        {
            Content = AppLanguage.ForLanguage("Install selected updates", norwegian ? "no" : "en"),
            Style = primaryStyle, Height = 27, MinHeight = 27, MaxHeight = 27,
            MinWidth = 220,
            Padding = new Thickness(10, 0, 10, 0),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
            VerticalAlignment = System.Windows.VerticalAlignment.Stretch
        };
        _cancel = new Button
        {
            Content = AppLanguage.ForLanguage("Close", norwegian ? "no" : "en"),
            Style = buttonStyle, Height = 27, MinHeight = 27, MaxHeight = 27,
            MinWidth = 90,
            Padding = new Thickness(10, 0, 10, 0),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
            VerticalAlignment = System.Windows.VerticalAlignment.Stretch
        };
        _start.Click += (_, _) => { };
        _cancel.Click += (_, _) => Close();
        Grid.SetRow(_autoCloseCountdown, 0); Grid.SetColumn(_autoCloseCountdown, 1);
        Grid.SetRow(_start, 0); Grid.SetColumn(_start, 3);
        Grid.SetRow(_cancel, 0); Grid.SetColumn(_cancel, 5);
        bottom.Children.Add(_autoCloseCountdown);
        bottom.Children.Add(_start);
        bottom.Children.Add(_cancel);
        var top = new StackPanel(); DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
        top.Children.Add(new TextBlock
        {
            Text = AppLanguage.ForLanguage("Installation Manager", norwegian ? "no" : "en"),
            FontFamily = ShellChrome.DisplayFont,
            FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = ShellChrome.TextPrimary,
            Margin = new Thickness(0, 0, 0, 8)
        });
        string defaultSubtitle = AppLanguage.ForLanguage("Review the combined Windows Update / driver / WinGet queue. No automatic restart.", norwegian ? "no" : "en");
        top.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(subtitle) ? defaultSubtitle : subtitle,
            FontSize = 14, Foreground = ShellChrome.TextSecondary, Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap
        });
        _notice = new TextBlock
        {
            Text = WuaProgressText.PleaseWait(norwegian),
            FontSize = 14,
            Foreground = ShellChrome.TextSecondary,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10)
        };
        top.Children.Add(_notice);
        _stage = new TextBlock
        {
            Text = AppLanguage.ForLanguage("Ready to install", norwegian ? "no" : "en"),
            FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = ShellChrome.TextPrimary, TextWrapping = TextWrapping.Wrap
        };
        top.Children.Add(_stage);
        _bar = new System.Windows.Controls.ProgressBar { Minimum = 0, Maximum = items.Count, Value = 0, Height = 9, Margin = new Thickness(0, 9, 0, 8), Foreground = ShellChrome.Accent };
        top.Children.Add(_bar);
        var meta = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        _counter = new TextBlock { Text = FormatProcessed(0, items.Count), FontSize = 14, Foreground = ShellChrome.TextSecondary, Width = 200 };
        _elapsed = new TextBlock { Text = FormatElapsed(TimeSpan.Zero), FontSize = 14, Foreground = ShellChrome.TextSecondary };
        meta.Children.Add(_counter); meta.Children.Add(_elapsed); top.Children.Add(meta);
        var list = new System.Windows.Controls.ListView { ItemsSource = _items, BorderThickness = new Thickness(0), Background = Brushes.White, Margin = new Thickness(1), HorizontalContentAlignment = System.Windows.HorizontalAlignment.Stretch };
        System.Windows.Controls.ScrollViewer.SetHorizontalScrollBarVisibility(list, System.Windows.Controls.ScrollBarVisibility.Disabled);
        _list = list;
        var view = new GridView();
        view.Columns.Add(new GridViewColumn
        {
            Header = AppLanguage.ForLanguage("Source", norwegian ? "no" : "en"),
            Width = 150,
            DisplayMemberBinding = new System.Windows.Data.Binding("Source")
        });
        view.Columns.Add(new GridViewColumn
        {
            Header = AppLanguage.ForLanguage("Update", norwegian ? "no" : "en"),
            Width = 520,
            DisplayMemberBinding = new System.Windows.Data.Binding("Name")
        });
        // Status ~30% wider than previous 140; non-success terminal states are clickable for help.
        var statusColumn = new GridViewColumn { Header = AppLanguage.ForLanguage("Status", norwegian ? "no" : "en"), Width = 200 };
        var statusFactory = new FrameworkElementFactory(typeof(TextBlock));
        statusFactory.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(InstallationQueueItem.State)));
        statusFactory.SetBinding(FrameworkElement.ToolTipProperty, new System.Windows.Data.Binding(nameof(InstallationQueueItem.Tip)));
        statusFactory.SetValue(TextBlock.TextAlignmentProperty, TextAlignment.Center);
        statusFactory.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
        statusFactory.SetValue(FrameworkElement.HorizontalAlignmentProperty, System.Windows.HorizontalAlignment.Stretch);
        statusFactory.SetValue(FrameworkElement.VerticalAlignmentProperty, System.Windows.VerticalAlignment.Center);
        statusFactory.AddHandler(UIElement.MouseLeftButtonUpEvent, new MouseButtonEventHandler(StatusCell_Click));
        statusColumn.CellTemplate = new DataTemplate { VisualTree = statusFactory };
        view.Columns.Add(statusColumn);
        list.View = view;
        list.MouseDoubleClick += List_MouseDoubleClick;
        var frame = new Border { CornerRadius = new CornerRadius(8), BorderBrush = ShellChrome.CardBorder, BorderThickness = new Thickness(1), Background = Brushes.White, SnapsToDevicePixels = true, Child = list };
        root.Children.Add(frame);
        _clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clock.Tick += (_, _) => PulseElapsed();
        Closing += (_, e) =>
        {
            if (_running) { e.Cancel = true; return; }
            // Closing the owner while Installation help is modal leaves WPF's nested
            // dispatcher loop without a live owner and freezes the UI.
            if (HasVisibleOwnedWindow()) e.Cancel = true;
        };
        Closed += (_, _) =>
        {
            _clock.Stop();
            StopAutoCloseCountdown();
        };
    }

    public static bool IsHelpfulStatus(string state)
    {
        if (string.IsNullOrWhiteSpace(state)) return false;
        if (IsCompletedState(state)) return false;
        if (IsStillRunning(state) || IsVerifyingState(state)) return false;
        if (state is "Pending" or "Downloaded" or "Lastet ned") return false;
        return state.StartsWith("Failed", StringComparison.OrdinalIgnoreCase)
            || state.StartsWith("Feilet", StringComparison.OrdinalIgnoreCase)
            || IsUnverifiedState(state)
            || state.Contains("mismatch", StringComparison.OrdinalIgnoreCase)
            || state.Contains("0x", StringComparison.OrdinalIgnoreCase);
    }

    private void StatusCell_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: InstallationQueueItem item } && item.IsClickableStatus)
        {
            e.Handled = true;
            ShowStatusHelp(item);
        }
    }

    private void List_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_list.SelectedItem is InstallationQueueItem item && item.IsClickableStatus)
            ShowStatusHelp(item);
    }

    private void ShowStatusHelp(InstallationQueueItem item)
    {
        bool norwegian = false;
        try { norwegian = string.Equals(ReminderSchedule.Load().Language, "no", StringComparison.OrdinalIgnoreCase); }
        catch { /* default EN */ }
        // Enrich empty tips from HRESULT in the status text when possible.
        if (string.IsNullOrWhiteSpace(item.Tip))
        {
            var match = System.Text.RegularExpressions.Regex.Match(item.State, @"0x[0-9A-Fa-f]{8}");
            if (!match.Success)
            {
                var decimalExit = System.Text.RegularExpressions.Regex.Match(item.State, @"-?\d{6,}");
                if (decimalExit.Success && int.TryParse(decimalExit.Value, out int exitCode))
                    item.Tip = WingetReader.FormatGenericUpgradeFailureTip(exitCode, null, norwegian);
            }
            else
            {
                var info = WindowsUpdateErrorCatalog.Lookup(match.Value);
                item.Tip = string.IsNullOrWhiteSpace(info.Summary)
                    ? match.Value
                    : $"{info.Code} — {info.Name}. {info.Summary} {info.Guidance}".Trim();
            }
        }
        bool resumeAutoClose = _autoCloseTimer is not null;
        StopAutoCloseCountdown();
        try
        {
            new InstallStatusHelpWindow(item, norwegian) { Owner = this }.ShowDialog();
        }
        finally
        {
            if (resumeAutoClose && IsLoaded && !_running)
                ScheduleAutoClose(AutoCloseSeconds);
        }
    }

    private bool HasVisibleOwnedWindow()
    {
        foreach (Window owned in OwnedWindows)
        {
            if (owned.IsVisible) return true;
        }
        return false;
    }

    private void RefreshStatusCellVisuals()
    {
        bool norwegian = false;
        try { norwegian = string.Equals(ReminderSchedule.Load().Language, "no", StringComparison.OrdinalIgnoreCase); }
        catch { /* EN */ }
        foreach (var item in _items)
        {
            if (_list.ItemContainerGenerator.ContainerFromItem(item) is not System.Windows.Controls.ListViewItem container) continue;
            if (FindStatusTextBlock(container, item.State) is not TextBlock tb) continue;
            if (item.IsClickableStatus)
            {
                tb.Cursor = System.Windows.Input.Cursors.Hand;
                tb.Foreground = new SolidColorBrush(Color.FromRgb(196, 43, 28));
                tb.TextDecorations = TextDecorations.Underline;
                string clickHint = AppLanguage.ForLanguage("Click for suggestions.", norwegian ? "no" : "en");
                tb.ToolTip = string.IsNullOrWhiteSpace(item.Tip) ? clickHint : item.Tip + "\n\n" + clickHint;
            }
            else
            {
                tb.Cursor = System.Windows.Input.Cursors.Arrow;
                tb.ClearValue(TextBlock.ForegroundProperty);
                tb.TextDecorations = null;
            }
        }
    }

    private static TextBlock? FindStatusTextBlock(DependencyObject root, string state)
    {
        if (root is TextBlock tb && tb.DataContext is InstallationQueueItem &&
            string.Equals(tb.Text, state, StringComparison.Ordinal))
            return tb;
        int n = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
        {
            var found = FindStatusTextBlock(VisualTreeHelper.GetChild(root, i), state);
            if (found is not null) return found;
        }
        return null;
    }

    /// <summary>Keep the elapsed label current even when the dispatcher is busy between ticks.</summary>
    public void PulseElapsed()
    {
        if (!_running && !_clock.IsEnabled) return;
        _elapsed.Text = FormatElapsed(DateTime.Now - _started);
        if (_live is WuaActivity live)
            PaintTransfer(live);
    }

    private string FormatElapsed(TimeSpan span) =>
        (AppLanguage.ForLanguage("Elapsed: ", _norwegian ? "no" : "en")) + span.ToString(@"hh\:mm\:ss");

    private string FormatProcessed(double done, int total) =>
        string.Format(System.Globalization.CultureInfo.InvariantCulture, AppLanguage.ForLanguage("{0} of {1} processed", _norwegian ? "no" : "en"), done.ToString("0", System.Globalization.CultureInfo.InvariantCulture), total);

    public static string StatusCompleted(bool norwegian) => AppLanguage.ForLanguage("Completed", norwegian ? "no" : "en");
    public static string StatusVerifying(bool norwegian) => AppLanguage.ForLanguage("Verifying", norwegian ? "no" : "en");
    public static string StatusNotVerified(bool norwegian) => AppLanguage.ForLanguage("Not verified", norwegian ? "no" : "en");
    public static string StatusVerifyTimedOut(bool norwegian) => AppLanguage.ForLanguage("Verify timed out", norwegian ? "no" : "en");
    public static string StatusInstalling(bool norwegian) => AppLanguage.ForLanguage("Installing...", norwegian ? "no" : "en");

    public static bool IsCompletedState(string state) =>
        state is "Completed" or "Fullført";

    public static bool IsVerifyingState(string state) =>
        state is "Verifying" or "Verifiserer";

    public static bool IsUnverifiedState(string state) =>
        state is "Not verified" or "Ikke verifisert" or "Check results"
            or "Verify timed out" or "Verifisering tidsavbrutt";
    private static Style CreateFooterButtonStyle(bool primary)
    {
        var style = new Style(typeof(Button));
        style.Setters.Add(new Setter(System.Windows.Controls.Control.BackgroundProperty, primary ? ShellChrome.Accent : Brushes.White));
        style.Setters.Add(new Setter(System.Windows.Controls.Control.ForegroundProperty, primary ? Brushes.White : ShellChrome.TextPrimary));
        style.Setters.Add(new Setter(System.Windows.Controls.Control.BorderBrushProperty, primary ? ShellChrome.Accent : ShellChrome.ButtonBorder));
        style.Setters.Add(new Setter(System.Windows.Controls.Control.BorderThicknessProperty, new Thickness(1)));
        style.Setters.Add(new Setter(System.Windows.Controls.Control.FontFamilyProperty, ShellChrome.BodyFont));
        style.Setters.Add(new Setter(System.Windows.Controls.Control.FontSizeProperty, 12.0));
        if (primary)
            style.Setters.Add(new Setter(System.Windows.Controls.Control.FontWeightProperty, FontWeights.SemiBold));
        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border));
        border.Name = "ButtonBorder";
        border.SetValue(Border.BackgroundProperty, new System.Windows.TemplateBindingExtension(System.Windows.Controls.Control.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new System.Windows.TemplateBindingExtension(System.Windows.Controls.Control.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new System.Windows.TemplateBindingExtension(System.Windows.Controls.Control.BorderThicknessProperty));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(ContentPresenter.ContentProperty, new System.Windows.TemplateBindingExtension(ContentControl.ContentProperty));
        presenter.SetValue(ContentPresenter.ContentTemplateProperty, new System.Windows.TemplateBindingExtension(ContentControl.ContentTemplateProperty));
        presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, System.Windows.HorizontalAlignment.Center);
        presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, System.Windows.VerticalAlignment.Center);
        border.AppendChild(presenter);
        template.VisualTree = border;
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, primary ? ShellChrome.Accent : ShellChrome.Canvas, "ButtonBorder"));
        hover.Setters.Add(new Setter(UIElement.OpacityProperty, primary ? 0.88 : 1.0));
        template.Triggers.Add(hover);
        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.5));
        template.Triggers.Add(disabled);
        style.Setters.Add(new Setter(System.Windows.Controls.Control.TemplateProperty, template));
        return style;
    }

    public void PrepareRunning()
    {
        _running = true; _started = DateTime.Now; _clock.Start(); _start.IsEnabled = false; _cancel.IsEnabled = false;
    }

    /// <summary>
    /// Install phase reached a terminal outcome (Failed / Verifying / etc.).
    /// Unlock Close immediately so the user is not stuck during the post-install refresh.
    /// </summary>
    public void AllowClose(bool norwegian = false)
    {
        _running = false;
        _cancel.Content = AppLanguage.ForLanguage("Close", norwegian ? "no" : "en");
        _cancel.IsEnabled = true;
    }
    public void BeginItem(int index, string stage)
    {
        if (!IsLoaded) return;
        if (index >= 0 && index < _items.Count) _items[index].State = StatusInstalling(_norwegian);
        SetStage(stage);
    }
    public void SetNotice(string text)
    {
        if (!IsLoaded) return;
        _notice.Text = text;
    }
    public void SetItemState(int index, string state)
    {
        if (!IsLoaded || index < 0 || index >= _items.Count) return;
        _items[index].State = state;
        _list.ScrollIntoView(_items[index]);
    }

    public void ApplyActivity(WuaActivity activity, bool norwegian)
    {
        if (!IsLoaded) return;
        int row = FindRow(activity.Kb);
        int number = row >= 0 ? row + 1 : activity.Number;
        int total = _items.Count > 0 ? _items.Count : Math.Max(activity.Total, 1);
        if (row < 0 && _items.Count > 0 && _items.Count == activity.Total)
            row = Math.Clamp(activity.Number - 1, 0, _items.Count - 1);
        if (activity.Phase == "downloaded")
        {
            _live = null;
            if (row >= 0) SetItemState(row, AppLanguage.ForLanguage("Downloaded", norwegian ? "no" : "en"));
            _stage.Text = WuaProgressText.Stage(norwegian, activity.Phase, activity.Kb, number, total, 100, activity.BytesDownloaded, activity.BytesTotal);
            return;
        }
        activity = activity with { Number = number, Total = total };
        bool sameFile = _live is WuaActivity prev
            && prev.Phase == activity.Phase
            && prev.Number == activity.Number
            && string.Equals(prev.Kb, activity.Kb, StringComparison.OrdinalIgnoreCase);
        if (!sameFile) _liveSince = DateTime.Now;
        _live = activity.Phase is "download" or "install" ? activity : null;
        if (row >= 0 && activity.Phase is "download" or "install")
        {
            for (int i = 0; i < _items.Count; i++)
            {
                if (i == row) continue;
                if (IsActiveDownload(_items[i].State))
                    _items[i].State = AppLanguage.ForLanguage("Downloaded", norwegian ? "no" : "en");
            }
            string state = activity.Phase == "download"
                ? (AppLanguage.ForLanguage("Downloading", norwegian ? "no" : "en"))
                : (AppLanguage.ForLanguage("Installing", norwegian ? "no" : "en"));
            if (activity.Phase == "download" && activity.Percent <= 0 && activity.BytesDownloaded > 0)
                state += " " + WuaProgressText.FormatBytes(activity.BytesDownloaded);
            else if (activity.Percent > 0)
                state += $" {activity.Percent}%";
            else
                state += "…";
            SetItemState(row, state);
        }
        _counter.Text = activity.Phase switch
        {
            "download" => string.Format(System.Globalization.CultureInfo.InvariantCulture, AppLanguage.ForLanguage("Downloading {0} of {1}", norwegian ? "no" : "en"), number, total),
            "install" => string.Format(System.Globalization.CultureInfo.InvariantCulture, AppLanguage.ForLanguage("Installing {0} of {1}", norwegian ? "no" : "en"), number, total),
            _ => $"{number} of {total}"
        };
        if (activity.Phase == "download" && (activity.BytesTotal <= 0 || activity.BytesTotal >= 50L * 1024 * 1024))
            _notice.Text = WuaProgressText.LargeFileNote(norwegian);
        else if (activity.Phase == "install")
            _notice.Text = WuaProgressText.PleaseWait(norwegian);
        PaintTransfer(activity);
        _elapsed.Text = FormatElapsed(DateTime.Now - _started);
    }

    /// <summary>Redraw the stage line and bar from the latest transfer, including the running clock.</summary>
    private void PaintTransfer(WuaActivity activity)
    {
        int number = activity.Number;
        int total = _items.Count > 0 ? _items.Count : Math.Max(activity.Total, 1);
        string label = string.IsNullOrWhiteSpace(activity.Kb) ? "…" : activity.Kb;
        var elapsed = _liveSince == default ? TimeSpan.Zero : DateTime.Now - _liveSince;
        _stage.Text = WuaProgressText.Stage(
            _norwegian, activity.Phase, label, number, total, activity.Percent,
            activity.BytesDownloaded, activity.BytesTotal, elapsed);

        // No known size yet: keep the bar moving. Once the size is known, fill it from the bytes.
        bool waitingForData = activity.Phase == "download" && activity.BytesTotal <= 0;
        if (waitingForData)
        {
            _bar.IsIndeterminate = true;
            return;
        }

        double fileFraction = activity.BytesTotal > 0
            ? Math.Clamp((double)activity.BytesDownloaded / activity.BytesTotal, 0, 1)
            : activity.Percent < 0 ? 0 : activity.Percent / 100.0;
        double slot = total <= 0 ? 0 : (Math.Max(number, 1) - 1 + fileFraction) / total;
        double fraction = activity.Phase == "install" ? 0.5 + slot * 0.5 : slot * 0.5;
        _bar.IsIndeterminate = false;
        _bar.Maximum = Math.Max(_bar.Maximum, 1);
        _bar.Value = Math.Clamp(fraction, 0, 1) * _bar.Maximum;
    }

    private int FindRow(string kb)
    {
        if (string.IsNullOrWhiteSpace(kb)) return -1;
        for (int i = 0; i < _items.Count; i++)
            if (_items[i].Name.Contains(kb, StringComparison.OrdinalIgnoreCase))
                return i;
        return -1;
    }

    private static bool IsActiveDownload(string state) =>
        state.StartsWith("Downloading", StringComparison.Ordinal) || state.StartsWith("Laster ned", StringComparison.Ordinal);

    private static bool IsStillRunning(string state) =>
        state is "Pending" or "Venter" or "Installing..." or "Installerer…" or "Verifying" or "Verifiserer"
            or "Downloaded" or "Lastet ned"
        || state.StartsWith("Downloading", StringComparison.Ordinal)
        || state.StartsWith("Installing", StringComparison.Ordinal)
        || state.StartsWith("Laster ned", StringComparison.Ordinal)
        || state.StartsWith("Installerer", StringComparison.Ordinal);

    public void CompleteItem(int index, string state, bool failed, string? tip = null)
    {
        _live = null;
        if (!IsLoaded) return;
        if (index >= 0 && index < _items.Count)
        {
            _items[index].State = state;
            if (!string.IsNullOrWhiteSpace(tip))
                _items[index].Tip = tip;
            _list.ScrollIntoView(_items[index]);
            Dispatcher.BeginInvoke(RefreshStatusCellVisuals, DispatcherPriority.Loaded);
        }
        PulseElapsed();
        _bar.IsIndeterminate = false;
        _bar.Value = _items.Count(x => !IsStillRunning(x.State));
        _counter.Text = FormatProcessed(_bar.Value, _items.Count);
    }

    public void SetStage(string stage)
    {
        if (!IsLoaded) return;
        _live = null;
        _stage.Text = stage;
        if (_started != default)
            _elapsed.Text = FormatElapsed(DateTime.Now - _started);
    }

    public (int Completed, int Failed, int Unverified) Finish(bool norwegian = false, string? guidance = null, string unresolvedLabel = "Not verified")
    {
        _running = false;
        _clock.Stop();
        if (!IsLoaded)
        {
            int failedGone = _items.Count(x =>
                x.State.StartsWith("Failed", StringComparison.OrdinalIgnoreCase) ||
                x.State.StartsWith("Feilet", StringComparison.OrdinalIgnoreCase));
            int completedGone = _items.Count(x => IsCompletedState(x.State) || IsVerifyingState(x.State));
            int unverifiedGone = Math.Max(0, _items.Count - failedGone - completedGone);
            return (completedGone, failedGone, unverifiedGone);
        }
        _elapsed.Text = FormatElapsed(DateTime.Now - _started);
        // Verifying means the installer already reported success — promote to Completed.
        // Only unmatched / still-running rows become the unresolved label.
        for (int i = 0; i < _items.Count; i++)
        {
            if (!IsStillRunning(_items[i].State)) continue;
            _items[i].State = IsVerifyingState(_items[i].State)
                ? StatusCompleted(norwegian)
                : unresolvedLabel;
        }
        _bar.IsIndeterminate = false;
        _bar.Value = _items.Count;
        _counter.Text = FormatProcessed(_items.Count, _items.Count);
        int failed = _items.Count(x =>
            x.State.StartsWith("Failed", StringComparison.OrdinalIgnoreCase) ||
            x.State.StartsWith("Feilet", StringComparison.OrdinalIgnoreCase));
        int unverified = _items.Count(x => IsUnverifiedState(x.State));
        int completed = _items.Count(x => IsCompletedState(x.State));
        string summary = string.Format(
            System.Globalization.CultureInfo.InvariantCulture,
            AppLanguage.ForLanguage("Finished: {0} completed, {1} failed, {2} unverified", norwegian ? "no" : "en"),
            completed, failed, unverified);
        if (!string.IsNullOrWhiteSpace(guidance) && unverified > 0)
            summary += " — " + guidance;
        _stage.Text = summary;
        // Show guidance for unverified rows and for soft notices (catalog lag after success).
        if (!string.IsNullOrWhiteSpace(guidance))
            _notice.Text = guidance;
        else if (failed > 0)
            _notice.Text = AppLanguage.ForLanguage("Click a failed/non-success Status for suggestions (fix/catalog/Store).", norwegian ? "no" : "en");
        _cancel.Content = AppLanguage.ForLanguage("Close", norwegian ? "no" : "en");
        _cancel.IsEnabled = true;
        Dispatcher.BeginInvoke(RefreshStatusCellVisuals, DispatcherPriority.Loaded);
        // Interactive failed rows stay open so the user can read Installation help.
        // Unattended helpers must still auto-close: ShowDialog() holds the helper
        // mutex until the window closes. Auto-close while a modal is open froze the UI.
        if (ShouldAutoCloseAfterFinish(failed, _unattended))
            ScheduleAutoClose(AutoCloseSeconds);
        return (completed, failed, unverified);
    }

    /// <summary>
    /// Interactive Installation Manager stays open after a failure. Unattended helpers
    /// auto-close even then, so <c>ShowDialog()</c> returns and the helper mutex is released.
    /// </summary>
    internal static bool ShouldAutoCloseAfterFinish(int failed, bool unattended) =>
        failed == 0 || unattended;

    /// <summary>
    /// Close stays enabled; show remaining seconds (same pattern as <see cref="AutoCloseInfoDialog"/>)
    /// and dismiss when the countdown reaches 0 unless the user closes sooner.
    /// </summary>
    public void ScheduleAutoClose(int seconds = AutoCloseSeconds)
    {
        if (!IsLoaded) return;
        StopAutoCloseCountdown();

        int remaining = Math.Max(1, seconds);
        _autoCloseCountdown.Text = FormatAutoClose(remaining);
        _autoCloseCountdown.Visibility = Visibility.Visible;

        _autoCloseTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _autoCloseTimer.Tick += (_, _) =>
        {
            remaining--;
            if (remaining <= 0)
            {
                if (HasVisibleOwnedWindow())
                {
                    remaining = 1;
                    _autoCloseCountdown.Text = FormatAutoClose(remaining);
                    return;
                }
                StopAutoCloseCountdown();
                if (IsLoaded) Close();
                return;
            }
            _autoCloseCountdown.Text = FormatAutoClose(remaining);
        };
        _autoCloseTimer.Start();
    }

    private void StopAutoCloseCountdown()
    {
        if (_autoCloseTimer is not null)
        {
            _autoCloseTimer.Stop();
            _autoCloseTimer = null;
        }
        _autoCloseCountdown.Visibility = Visibility.Collapsed;
        _autoCloseCountdown.Text = "";
    }

    private string FormatAutoClose(int remaining) =>
        string.Format(
            System.Globalization.CultureInfo.InvariantCulture,
            AppLanguage.ForLanguage("Closing in {0} s…", _norwegian ? "no" : "en"),
            remaining);
}

