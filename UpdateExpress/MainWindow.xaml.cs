using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Data;
using System.IO;
using System.Text.Json;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using UpdateExpress.Models;
using UpdateExpress.Services;
using UpdateExpress.Services.OemDrivers;
namespace UpdateExpress;
public partial class MainWindow : Window
{
    public ObservableCollection<UpdateEntry> Entries { get; } = new();
    private ReminderSchedule _schedule = new();
    private readonly ICollectionView _entriesView;
    private string _activeTab = "all";
    private bool _showingHistory;
    public ObservableCollection<AppUpdate> AppEntries { get; } = new();
    public bool AutomaticAppsEnabled => AutoApplications?.IsChecked == true;
    private readonly ObservableCollection<AppUpdate> _appEntries;
    private string _rawWinget = "";
    private DateTimeOffset? _appliedWingetCacheAt;
    private UpdatePolicy _policy = UpdatePolicy.Load();
    private DateTime? _lastSuccessfulScan;
    private ApplicationScanVisibleNotice? _applicationScanVisibleNotice;
    private bool _lastApplicationScanPersisted = true;
    private readonly ObservableCollection<UpdateEntry> _pendingSnapshot = new();
    private List<UpdateEntry> _historySnapshot = new();
    private DateTime? _pendingSnapshotAt;
    // Keep Historikk↔pending sync snappy so Defender «Sjekket» can follow installs quickly.
    private readonly DispatcherTimer _pendingReconcileTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private int _reconcileRunning;
    private int _maintenanceHistoryRefreshRunning;
    private DateTime _lastMaintenanceHistoryRefresh = DateTime.MinValue;
    private DateTime _lastReconcileAttempt = DateTime.MinValue;
    private bool VisibleInTab(object item)
    {
        if (item is not UpdateEntry e) return false;
        if (_activeTab is "history" or "all") return true;
        return _activeTab switch
        {
            "software" => e.Category != "Driver / firmware",
            "drivers" => e.Category == "Driver / firmware",
            _ => false
        };
    }
    public bool CanSelectDisplayedEntry => _activeTab is "history" or "drivers" or "software" or "all";
    private static readonly SolidColorBrush InstallPrimaryBackground = CreateFrozenBrush("#005FB8");
    private static readonly SolidColorBrush InstallPrimaryBorder = CreateFrozenBrush("#0055A8");
    private static SolidColorBrush CreateFrozenBrush(string hex)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        return brush;
    }
    private bool _busy;
    private bool _scanButtonSearching;
    private bool _historyActionsEnabled = true;
    private bool _healthCheckRunning;
    private bool _diagnosticsRunning;
    private static bool IsManuallyInstallableDriver(UpdateEntry e) =>
        e.Category == "Driver / firmware" &&
        !string.IsNullOrWhiteSpace(e.UpdateId) &&
        !string.IsNullOrWhiteSpace(e.DriverHardwareId);

    private static bool IsOemDownloadable(UpdateEntry e) =>
        e.Category == "Driver / firmware" && e.OpensExternalUrl;

    private bool IsEligiblePending(UpdateEntry e) =>
        !_showingHistory &&
        !string.IsNullOrWhiteSpace(e.UpdateId) &&
        (e.Category == "Driver / firmware" ? IsManuallyInstallableDriver(e) : e.SafeDefault);

    /// <summary>WUA-installable rows plus OEM catalog rows (both handled by Install Selected).</summary>
    private bool IsSelectablePending(UpdateEntry e) =>
        IsEligiblePending(e) || (!_showingHistory && IsOemDownloadable(e));

    private const string WinGetSource = "WinGet";

    private static bool IsWinGetRow(UpdateEntry e) =>
        string.Equals(e.Source, WinGetSource, StringComparison.OrdinalIgnoreCase);

    private UpdateEntry ToAllListAppEntry(AppUpdate app) => new()
    {
        IsSelected = app.IsSelected,
        UpdateId = app.Id,
        Category = "Application",
        SafeDefault = true,
        Title = app.DisplayName,
        VersionDisplay = app.VersionSummary,
        Status = app.Status,
        Priority = "Unrated",
        PriorityExplanation = app.PriorityExplanation,
        Source = WinGetSource,
        KB = app.KB,
        ShowVerification = app.ShowVerification,
        VerificationLabel = app.VerificationLabel,
        VerificationColorHex = app.VerificationColorHex,
        VerificationTooltip = app.VerificationTooltip,
        VerificationChecks = app.VerificationChecks.ToList(),
        VerificationSource = app.VerificationSource,
        VerifiedAt = app.VerifiedAt
    };

    private void SyncWingetSelectionFromAllEntries()
    {
        if (_activeTab != "all") return;
        foreach (var app in _appEntries)
        {
            var row = Entries.FirstOrDefault(e => IsWinGetRow(e) &&
                string.Equals(e.UpdateId, app.Id, StringComparison.OrdinalIgnoreCase));
            if (row is not null) app.IsSelected = row.IsSelected;
        }
    }

    private void UpdateSelectionControls()
    {
        SyncWingetSelectionFromAllEntries();
        var visible = Entries.Where(e => VisibleInTab(e)).ToList();
        // On All, WinGet rows share the grid but selection is counted via _appEntries (avoid double-count).
        var eligibleWindows = visible.Where(e => !IsWinGetRow(e) && IsSelectablePending(e)).ToList();
        var selected = eligibleWindows.Count(e => e.IsSelected);
        int appCount = _appEntries.Count(a => a.IsSelected);
        bool includeApps = _activeTab is "apps" or "all";
        bool includeWindows = _activeTab is not "apps";
        int windowEligible = includeWindows ? eligibleWindows.Count : 0;
        int appEligible = includeApps ? _appEntries.Count : 0;
        int totalEligible = windowEligible + appEligible;
        int totalSelected = (includeWindows ? selected : 0) + (includeApps ? appCount : 0);
        SelectAllUpdates.IsEnabled = !_busy && totalEligible > 0;
        SelectAllUpdates.IsChecked = totalEligible > 0 && totalSelected == totalEligible;
        SelectedCountText.Text = UiFormat("{0} selected", totalSelected);
        bool installEnabled = !_busy && !_showingHistory &&
            (_pendingSnapshot.Any(e => e.IsSelected && (!string.IsNullOrWhiteSpace(e.UpdateId) || IsOemDownloadable(e))) || appCount > 0);
        InstallButton.IsEnabled = installEnabled;
        ApplyInstallButtonEnabledChrome(installEnabled);
    }

    /// <summary>
    /// Force primary chrome when selection enables the button. On Windows, disabled chrome
    /// left Button and/or Outer on sticky #F0F1F4 (3b4aa45–ebb8047). Clear Outer’s local
    /// Background so the TemplatedParent Binding paints #005FB8 (Windows diagnostic on ebb8047).
    /// </summary>
    private void ApplyInstallButtonEnabledChrome(bool enabled)
    {
        ClearInstallButtonOuterBackgroundLocal();
        if (InstallButtonActive) return;
        if (enabled)
        {
            InstallButton.ClearValue(BackgroundProperty);
            InstallButton.ClearValue(ForegroundProperty);
            InstallButton.ClearValue(BorderBrushProperty);
            InstallButton.SetCurrentValue(BackgroundProperty, InstallPrimaryBackground);
            InstallButton.SetCurrentValue(ForegroundProperty, System.Windows.Media.Brushes.White);
            InstallButton.SetCurrentValue(BorderBrushProperty, InstallPrimaryBorder);
            // Binding may not replace an existing Local Outer fill until cleared again after SetCurrentValue.
            ClearInstallButtonOuterBackgroundLocal();
        }
        else
        {
            // Drop the enabled SetCurrentValue so the disabled trigger can paint #F0F1F4.
            InstallButton.ClearValue(BackgroundProperty);
            InstallButton.ClearValue(ForegroundProperty);
            InstallButton.ClearValue(BorderBrushProperty);
            ClearInstallButtonOuterBackgroundLocal();
        }
        // Disabled template chrome is #F0F1F4. Reapply so that fill follows dark mode
        // after selection changes, not only after the next Settings save.
        if (AppTheme.IsDark)
            AppTheme.Apply(this);
    }

    private void ClearInstallButtonOuterBackgroundLocal()
    {
        InstallButton.ApplyTemplate();
        if (InstallButton.Template?.FindName("Outer", InstallButton) is System.Windows.Controls.Border outer)
        {
            outer.ClearValue(System.Windows.Controls.Border.BackgroundProperty);
            outer.ClearValue(System.Windows.Controls.Border.BorderBrushProperty);
        }
    }

    private void UpdateCheckbox_Click(object sender, RoutedEventArgs e)
    {
        SyncWingetSelectionFromAllEntries();
        UpdateSelectionControls();
    }
    private void SelectAllUpdates_Click(object sender, RoutedEventArgs e)
    {
        bool value = SelectAllUpdates.IsChecked == true;
        if (_activeTab is "apps" or "all")
            foreach (var app in _appEntries) app.IsSelected = value;
        if (_activeTab is not "apps")
            foreach (var item in Entries.Where(e => VisibleInTab(e) && IsSelectablePending(e))) item.IsSelected = value;
        if (_activeTab == "all")
            SyncWingetSelectionFromAllEntries();
        UpdatesGrid.Items.Refresh(); AppsGrid.Items.Refresh();
        UpdateSelectionControls();
    }
    private void SetTab(string tab)
    {
        _activeTab = tab;
        _showingHistory = tab == "history";
        // Entries is the visible table only. Keep pending and history in separate snapshots.
        // Never reuse history rows when returning to Windows Updates / Drivers.
        Entries.Clear();
        if (_showingHistory)
        {
            // Keep raw Date on the same objects (EventKey / hide / Fixed). Format only DateDisplay for the grid.
            foreach (var entry in _historySnapshot)
            {
                entry.DateDisplay = _schedule.FormatDateValue(entry.Date);
                Entries.Add(entry);
            }
        }
        else
        {
            foreach (var entry in _pendingSnapshot)
            {
                entry.DateDisplay = string.IsNullOrWhiteSpace(entry.Date) ? "" : _schedule.FormatDateValue(entry.Date);
                Entries.Add(entry);
            }
            // All: one shared list — append WinGet apps into the same grid (no second header).
            if (tab == "all")
            {
                foreach (var app in _appEntries)
                    Entries.Add(ToAllListAppEntry(app));
            }
        }
        _entriesView.Refresh();
        // All tabs share the same visible column order. Empty values remain blank.
        AllTab.FontWeight = SoftwareTab.FontWeight = DriversTab.FontWeight = HistoryTab.FontWeight = AppsTab.FontWeight = FontWeights.Normal;
        if (UpdateHealthTab != null) UpdateHealthTab.FontWeight = FontWeights.Normal;
        PaintResultTab(AllTab, tab == "all");
        PaintResultTab(SoftwareTab, tab == "software");
        PaintResultTab(DriversTab, tab == "drivers");
        PaintResultTab(AppsTab, tab == "apps");
        PaintResultTab(HistoryTab, tab == "history");
        if (UpdateHealthTab != null) PaintResultTab(UpdateHealthTab, tab == "health");
        bool showHealth = tab == "health";
        bool showWindowsGrid = tab is not "apps" and not "health";
        bool showAppsGrid = tab == "apps";
        bool showAppsToolbar = tab is "apps" or "all";
        WindowsUpdatesTable.Visibility = showWindowsGrid ? Visibility.Visible : Visibility.Collapsed;
        if (UpdateHealthPanel != null)
            UpdateHealthPanel.Visibility = showHealth ? Visibility.Visible : Visibility.Collapsed;
        AppsActions.Visibility = showAppsGrid ? Visibility.Visible : Visibility.Collapsed;
        WindowsResultsRow.Height = showWindowsGrid || showHealth ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        AppsResultsRow.Height = showAppsGrid ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        // Strip stays hidden; WinGet actions appear in the gear menu on apps/all tabs.
        AppsToolbar.Visibility = Visibility.Collapsed;
        var wingetMenu = showAppsToolbar ? Visibility.Visible : Visibility.Collapsed;
        if (AppsScanMenuItem != null) AppsScanMenuItem.Visibility = wingetMenu;
        if (AppsExportMenuItem != null) AppsExportMenuItem.Visibility = wingetMenu;
        SelectAllUpdates.Visibility = Visibility.Visible;
        SelectedCountText.Visibility = Visibility.Visible;
        HistoryPdfButton.Visibility = tab == "history" ? Visibility.Visible : Visibility.Collapsed;
        HistoryResetButton.Visibility = tab == "history" ? Visibility.Visible : Visibility.Collapsed;
        RefreshHistoryUninstallButton();
        StabilizeFilterTabSizes();
        // History must not expose the OEM DOC download (even if a row still has URLs).
        if (OemDocColumn != null)
            OemDocColumn.Visibility = tab == "history" ? Visibility.Collapsed : Visibility.Visible;
        // Active lists show compatibility. History keeps the date and time column.
        if (VerificationColumn != null)
            VerificationColumn.Visibility = _showingHistory ? Visibility.Collapsed : Visibility.Visible;
        if (PendingDateColumn != null)
            PendingDateColumn.Visibility = _showingHistory ? Visibility.Visible : Visibility.Collapsed;
        if (AppsDateColumn != null)
            AppsDateColumn.Visibility = Visibility.Collapsed;
        UpdatesGrid.Items.Refresh();
        UpdateSelectionControls();
        if (_languageReady) ApplyLanguage();
        RefreshFeatureUpdateButton();
        RefreshUpdateStatusPanel();
    }
    private static void PaintResultTab(Button button, bool selected)
    {
        // Drive selected chrome from a style trigger. Local Background/Foreground paints
        // lose to AppTheme/template locals on Windows, which left Alle stuck selected.
        ResultTabChrome.SetSelected(button, selected);
        button.ClearValue(BackgroundProperty);
        button.ClearValue(ForegroundProperty);
        button.ClearValue(BorderBrushProperty);
        button.FontWeight = FontWeights.Normal;
        button.Padding = new Thickness(10, 0, 10, 0);
        button.BorderThickness = new Thickness(1);
        button.Height = 27;
        button.MinHeight = 27;
        button.MaxHeight = 27;
        button.ApplyTemplate();
        if (button.Template?.FindName("Outer", button) is System.Windows.Controls.Border outer)
        {
            outer.ClearValue(System.Windows.Controls.Border.BackgroundProperty);
            outer.ClearValue(System.Windows.Controls.Border.BorderBrushProperty);
        }
        ClearLocalContentForeground(button);
    }

    /// <summary>Keep each filter tab the same width whether it is selected or not.</summary>
    private void StabilizeFilterTabSizes()
    {
        Button[] tabs = [AllTab, SoftwareTab, AppsTab, DriversTab, HistoryTab, UpdateHealthTab];
        foreach (var tab in tabs)
        {
            if (tab is null) continue;
            tab.ClearValue(WidthProperty);
            tab.FontWeight = FontWeights.Normal;
            tab.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            double width = Math.Ceiling(tab.DesiredSize.Width);
            if (width > 0)
                tab.Width = width;
        }
    }

    private static void ClearLocalContentForeground(System.Windows.DependencyObject node)
    {
        if (node is System.Windows.Controls.TextBlock text
            && System.Windows.DependencyPropertyHelper.GetValueSource(text, System.Windows.Controls.TextBlock.ForegroundProperty).BaseValueSource
                == System.Windows.BaseValueSource.Local)
        {
            text.ClearValue(System.Windows.Controls.TextBlock.ForegroundProperty);
        }
        int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(node);
        for (int i = 0; i < count; i++)
            ClearLocalContentForeground(System.Windows.Media.VisualTreeHelper.GetChild(node, i));
    }
    public static readonly System.Windows.DependencyProperty InstallButtonActiveProperty =
        System.Windows.DependencyProperty.Register(nameof(InstallButtonActive), typeof(bool), typeof(MainWindow), new System.Windows.PropertyMetadata(false));
    public bool InstallButtonActive
    {
        get => (bool)GetValue(InstallButtonActiveProperty);
        set => SetValue(InstallButtonActiveProperty, value);
    }
    private void AllTab_Click(object sender, RoutedEventArgs e)
    {
        SetTab("all");
        HidePendingAlreadyInHistory(_historySnapshot);
        UpdateAppSelection();
    }
    private void SoftwareTab_Click(object sender, RoutedEventArgs e)
    {
        SetTab("software");
        HidePendingAlreadyInHistory(_historySnapshot);
    }
    private void DriverMode_Changed(object sender, RoutedEventArgs e)
    {
        // Mode changes the WUA / OEM query, not just the UI. A fresh scan is required.
        if (!IsLoaded || StatusText is null) return;
        StatusText.Text = Ui("Driver mode changed. Click Check for Updates to refresh WUA / OEM results.");
    }

    private static bool IsMissingIdentity(string value) =>
        string.IsNullOrWhiteSpace(value) || value is "—" or "…" or "-" or "N/A" or "n/a";

    private void OpenOemDriverEntry(UpdateEntry entry) =>
        _ = DownloadOemEntryAsync(entry, package: true, quiet: false);

    private void OpenOemReadmeEntry(UpdateEntry entry) =>
        _ = DownloadOemEntryAsync(entry, package: false, quiet: false);

    /// <summary>
    /// OEM part of Install Selected. Each package takes the same path as a double-clicked OEM row
    /// (download, then run its installer and wait for it), one at a time, without per-package questions.
    /// </summary>
    /// <param name="confirm">False when the combined Install Selected dialog already asked.</param>
    private async Task InstallSelectedOemAsync(IReadOnlyList<UpdateEntry> selected, bool confirm)
    {
        if (selected.Count == 0 || _busy) return;
        var blockedReasons = new List<string>();
        var allowed = UpdateCompatibility.WithoutBlocked(selected.ToList(), blockedReasons);
        if (allowed.Count == 0)
        {
            if (blockedReasons.Count > 0)
            {
                UiPrompt.Show(this, string.Join("\n", blockedReasons.Take(8)),
                    Ui("Compatibility rejected"),
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            return;
        }
        selected = allowed;
        bool norwegian = _schedule.Language == "no";
        string title = Ui("OEM install");
        static string Bullets(IReadOnlyList<UpdateEntry> items, bool norwegian)
        {
            const int max = 12;
            string list = string.Join("\n", items.Take(max).Select(x => "• " + x.DisplayTitle));
            if (items.Count > max)
                list += norwegian ? $"\n… og {items.Count - max} til" : $"\n… and {items.Count - max} more";
            return list;
        }
        if (confirm)
        {
            string question = selected.Count == 1
                ? (Ui("Download and install 1 selected OEM package?"))
                : (norwegian
                    ? $"Laste ned og installere {selected.Count} valgte OEM-pakker?"
                    : $"Download and install {selected.Count} selected OEM packages?");
            var answer = UiPrompt.Show(this,
                question + "\n\n" + Bullets(selected, norwegian) + (Ui("\n\nEach package is downloaded to Downloads\\UpdateExpress-OEM and its installer is run, one at a time. Follow each installer's own window. Packages without an installer (e.g. zip) are only saved.\n\nAn OEM installer may require or perform a restart itself.\n\nYES: start.\nNO: cancel.")),
                title, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes);
            if (answer != MessageBoxResult.Yes) return;
        }

        _busy = true;
        InstallButtonActive = true;
        InstallButton.Content = Ui("Installing OEM packages…");
        UpdateSelectionControls();
        int ran = 0;
        var savedOnly = new List<UpdateEntry>();
        var notDownloaded = new List<UpdateEntry>();
        var installerFailed = new List<UpdateEntry>();
        try
        {
            for (int i = 0; i < selected.Count; i++)
            {
                var entry = selected[i];
                StatusText.Text = $"OEM {i + 1}/{selected.Count}: {entry.DisplayTitle}";
                switch (await DownloadOemEntryAsync(
                    entry, package: true, quiet: true, oemIndex: i + 1, oemCount: selected.Count)
                    .ConfigureAwait(true))
                {
                    case OemPackageOutcome.InstallerRan: ran++; break;
                    case OemPackageOutcome.Saved: savedOnly.Add(entry); break;
                    case OemPackageOutcome.InstallerFailed: installerFailed.Add(entry); break;
                    default: notDownloaded.Add(entry); break;
                }
            }
            int failed = notDownloaded.Count + installerFailed.Count;
            StatusText.Text = norwegian
                ? $"OEM ferdig: {ran} installasjonsprogram kjørt, {savedOnly.Count} bare lagret, {failed} feilet."
                : $"OEM finished: {ran} installer(s) run, {savedOnly.Count} saved only, {failed} failed.";
            if (savedOnly.Count + failed > 0)
            {
                if (savedOnly.Count > 0)
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = OemPackageDownload.DownloadsRoot,
                            UseShellExecute = true
                        });
                    }
                    catch { /* folder open is best-effort */ }
                }

                // One summary instead of the per-package dialogs of the per-row flow.
                var summary = new StringBuilder(StatusText.Text);
                void Section(string heading, IReadOnlyList<UpdateEntry> items)
                {
                    if (items.Count > 0)
                        summary.Append("\n\n").Append(heading).Append('\n').Append(Bullets(items, norwegian));
                }
                Section(Ui("Saved without an installer to run – install from Downloads\\UpdateExpress-OEM (opened):"), savedOnly);
                Section(Ui("Download failed:"), notDownloaded);
                Section(Ui("Installer failed or did not start:"), installerFailed);
                summary.Append(Ui("\n\nThese entries stay available under Drivers / Firmware."));
                UiPrompt.Show(this, summary.ToString(), title, MessageBoxButton.OK,
                    failed > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information);
            }
        }
        finally
        {
            _busy = false;
            InstallButtonActive = false;
            HideTransferProgress();
            ResetInstallButtonLabel();
            UpdateSelectionControls();
            RefreshHealthSummary();
        }
    }

    /// <summary>Main-window bar in Results, so a long download is visible even if Installation Manager is behind.</summary>
    private void ShowTransferProgress(WuaActivity update, bool norwegian)
    {
        string text = WuaProgressText.Stage(
            norwegian, update.Phase, update.Kb, update.Number, update.Total, update.Percent,
            update.BytesDownloaded, update.BytesTotal);
        bool waiting = update.Phase == "download"
            ? update.BytesTotal <= 0 && update.BytesDownloaded <= 0
            : update.Percent < 0 && update.BytesTotal <= 0;
        double value = update.BytesTotal > 0
            ? Math.Clamp(update.BytesDownloaded * 100.0 / update.BytesTotal, 0, 100)
            : update.Percent < 0 ? 0 : update.Percent;
        ShowTransferMessage(text, waiting, value);
    }

    private void ShowOemTransferProgress(
        string title,
        int number,
        int total,
        long bytesDownloaded,
        long bytesTotal,
        bool norwegian)
    {
        int percent = WuaProgressText.ResolvePercent(-1, bytesDownloaded, bytesTotal);
        string text = WuaProgressText.OemPackage(norwegian, title, number, total, bytesDownloaded, bytesTotal);
        // Unknown Content-Length: keep the bar indeterminate but still refresh MB text.
        bool indeterminate = bytesTotal <= 0;
        double value = bytesTotal > 0
            ? Math.Clamp(bytesDownloaded * 100.0 / bytesTotal, 0, 100)
            : percent < 0 ? 0 : percent;
        ShowTransferMessage(text, indeterminate, value);
    }

    private void ShowTransferMessage(string text, bool indeterminate, double value = 0)
    {
        if (InstallProgressPanel is null || InstallProgressLabel is null || InstallProgressBar is null) return;
        // Progress lives on the Updates page. Switch there once when a transfer starts,
        // then leave later nav choices alone so Health/Maintenance stay reachable.
        if (_shellPage != "updates" && InstallProgressPanel.Visibility != Visibility.Visible)
            ShowShellPage("updates");
        if (ResultsExpander is not null && !ResultsExpander.IsExpanded)
            ResultsExpander.IsExpanded = true;
        InstallProgressPanel.Visibility = Visibility.Visible;
        InstallProgressLabel.Text = text;
        InstallProgressBar.IsIndeterminate = indeterminate;
        if (!indeterminate)
        {
            InstallProgressBar.Maximum = 100;
            InstallProgressBar.Value = value;
        }
    }

    private void HideTransferProgress()
    {
        if (InstallProgressPanel is null || InstallProgressBar is null) return;
        InstallProgressPanel.Visibility = Visibility.Collapsed;
        InstallProgressBar.IsIndeterminate = true;
        InstallProgressBar.Value = 0;
    }

    private enum OemPackageOutcome { NotDownloaded, Saved, InstallerRan, InstallerFailed }

    private static bool LooksLikeOemInstaller(string path) =>
        path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith(".msi", StringComparison.OrdinalIgnoreCase);

    /// <param name="quiet">
    /// True from Install Selected, which asked once for the whole selection: nothing is asked
    /// per package, and a saved installer is run straight away.
    /// </param>
    private async Task<OemPackageOutcome> DownloadOemEntryAsync(
        UpdateEntry entry,
        bool package,
        bool quiet,
        int oemIndex = 1,
        int oemCount = 1)
    {
        bool norwegian = _schedule.Language == "no";
        string url = package ? entry.ExternalUrl : entry.ReadmeUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            if (!quiet)
            {
                UiPrompt.Show(this,
                    package
                        ? (Ui("No package download link for this OEM entry."))
                        : (Ui("No TXT/readme link for this OEM entry.")),
                    Ui("OEM driver"),
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            return OemPackageOutcome.NotDownloaded;
        }

        string brand = entry.Source.StartsWith("OEM / ", StringComparison.OrdinalIgnoreCase)
            ? entry.Source["OEM / ".Length..].Trim()
            : "OEM";
        if (!quiet)
        {
            string kindNo = package ? "pakken (exe/zip/…)" : "TXT/readme-filen";
            string kindEn = package ? "the package (exe/zip/…)" : "the TXT/readme file";
            string details =
                $"{(Ui("Driver"))}: {entry.DisplayTitle}\n" +
                $"{(Ui("Version"))}: {entry.UnifiedVersion}\n" +
                $"{(Ui("Category"))}: {entry.DriverClass}\n" +
                $"{(Ui("Source"))}: {entry.Source}\n" +
                $"{(Ui("Status"))}: {entry.DriverStatus}\n\n" +
                $"{entry.DriverReason}\n\n" +
                (norwegian
                    ? $"JA: last ned {kindNo} i Windows Update Express (uten nettleser).\nNEI: lukk."
                    : $"YES: download {kindEn} in Windows Update Express (no browser).\nNO: close.");
            var answer = UiPrompt.Show(this, details,
                norwegian ? $"OEM-driver ({brand})" : $"OEM driver ({brand})",
                MessageBoxButton.YesNo, MessageBoxImage.Information, MessageBoxResult.Yes);
            if (answer != MessageBoxResult.Yes) return OemPackageOutcome.NotDownloaded;
        }

        string? path = null;
        try
        {
            // Always show the Results transfer bar (quiet Install Selected and per-row open).
            ShowOemTransferProgress(entry.DisplayTitle, oemIndex, Math.Max(1, oemCount), 0, 0, norwegian);
            path = await OemPackageDownload.DownloadAsync(
                url,
                preferredFileName: null,
                allowTextReadme: !package,
                progress: msg => Dispatcher.BeginInvoke(() =>
                {
                    if (StatusText is not null) StatusText.Text = msg;
                }),
                onTransfer: (downloaded, total) => Dispatcher.BeginInvoke(() =>
                {
                    ShowOemTransferProgress(
                        entry.DisplayTitle, oemIndex, Math.Max(1, oemCount), downloaded, total, norwegian);
                }),
                oemBrand: brand).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            ActivityLog.TryWrite("OemDownload", "Failed", new
            {
                Package = package,
                Title = entry.DisplayTitle,
                Url = url,
                Exception = ex.ToString()
            });
            if (!quiet)
            {
                var fallback = UiPrompt.Show(this,
                    norwegian
                        ? $"Nedlasting i appen feilet:\n{ex.Message}\n\nÅpne lenken i nettleseren i stedet?"
                        : $"In-app download failed:\n{ex.Message}\n\nOpen the link in the browser instead?",
                    Ui("OEM download"),
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
                if (fallback == MessageBoxResult.Yes)
                {
                    try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
                    catch (Exception openEx)
                    {
                        UiPrompt.Show(this, openEx.Message,
                            Ui("Could not open link"),
                            MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                }
            }
            if (!quiet) HideTransferProgress();
            return OemPackageOutcome.NotDownloaded;
        }

        ActivityLog.TryWrite("OemDownload", "Saved", new
        {
            Package = package,
            Title = entry.DisplayTitle,
            Path = path,
            OemPackageId = entry.OemPackageId
        });

        string note = package
            ? (norwegian
                ? $"OEM-pakke lastet ned til {path}"
                : $"OEM package downloaded to {path}")
            : (norwegian
                ? $"OEM TXT/readme lastet ned til {path}"
                : $"OEM TXT/readme downloaded to {path}");

        var outcome = OemPackageOutcome.Saved;
        if (package)
        {
            // Track download without hiding — reboot-pending can promote Chipset/Graphics
            // that were run from Downloads outside TryRunOemInstallerAsync.
            OemHandledStore.RememberDownloadPending(entry, path);
            if (StatusText != null) StatusText.Text = note;

            bool looksExe = LooksLikeOemInstaller(path);
            if (quiet && looksExe)
                outcome = await TryRunOemInstallerAsync(entry, path, norwegian, quiet: true).ConfigureAwait(true)
                    ? OemPackageOutcome.InstallerRan
                    : OemPackageOutcome.InstallerFailed;
            if (!quiet)
            {
                if (looksExe)
                {
                    var run = UiPrompt.Show(this,
                        norwegian
                            ? $"Lagret:\n{path}\n\nJA: kjør installasjonsprogrammet nå.\nNEI: behold filen — du kan installere fra mappen (merk deretter som installert)."
                            : $"Saved:\n{path}\n\nYES: run the installer now.\nNO: keep the file — you can install from the folder (then mark as installed).",
                        norwegian ? $"OEM-driver ({brand})" : $"OEM driver ({brand})",
                        MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes);
                    if (run == MessageBoxResult.Yes)
                    {
                        outcome = await TryRunOemInstallerAsync(entry, path, norwegian).ConfigureAwait(true)
                            ? OemPackageOutcome.InstallerRan
                            : OemPackageOutcome.InstallerFailed;
                    }
                    else
                    {
                        var mark = UiPrompt.Show(this,
                            Ui("Are you installing this OEM package now (e.g. from Downloads), or is it already installed / reboot-required?\n\nYES: hide from Drivers/Firmware and mark as Successful.\nNO: keep available (a pending reboot can still promote it)."),
                            norwegian ? $"OEM-driver ({brand})" : $"OEM driver ({brand})",
                            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes);
                        if (mark == MessageBoxResult.Yes)
                            ConfirmOemInstalled(entry, path, norwegian);
                    }
                }
                else
                {
                    UiPrompt.Show(this,
                        norwegian
                            ? $"Lagret:\n{path}\n\nOppføringen forblir tilgjengelig til du bekrefter installasjon."
                            : $"Saved:\n{path}\n\nThe entry stays available until you confirm install.",
                        norwegian ? $"OEM-driver ({brand})" : $"OEM driver ({brand})",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
        }
        else if (!quiet)
        {
            UiPrompt.Show(this,
                norwegian ? $"Lagret:\n{path}" : $"Saved:\n{path}",
                Ui("OEM TXT/readme"),
                MessageBoxButton.OK, MessageBoxImage.Information);
        }

        if (!quiet)
        {
            RefreshHealthSummary();
            HideTransferProgress();
        }
        return outcome;
    }

    /// <returns>
    /// False when the installer did not start or exited with a failure code, so the entry stays
    /// available. True otherwise, including a wait cut short by a restart (hold kept).
    /// </returns>
    /// <param name="quiet">True from Install Selected: failures go to its one summary, not a dialog each.</param>
    private async Task<bool> TryRunOemInstallerAsync(UpdateEntry entry, string path, bool norwegian, bool quiet = false)
    {
        bool holdRecorded = false;
        List<UpdateEntry> removedPending = new();
        UpdateEntry? startedRow = null;
        try
        {
            try
            {
                string brand = entry.Source.StartsWith("OEM / ", StringComparison.OrdinalIgnoreCase)
                    ? entry.Source["OEM / ".Length..].Trim()
                    : "OEM";
                OemPackageDownload.VerifyPackageSignature(path, brand, entry.ExternalUrl);
            }
            catch (Exception signatureEx)
            {
                ActivityLog.TryWrite("OemInstall", "SignatureRejected", new { Title = entry.DisplayTitle, Path = path, Exception = signatureEx.Message });
                if (!quiet)
                    UiPrompt.Show(this, signatureEx.Message, Ui("OEM install"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            var start = new ProcessStartInfo(path) { UseShellExecute = true };
            using var process = Process.Start(start);
            if (process is null)
            {
                ActivityLog.TryWrite("OemInstall", "NotStarted", new { Title = entry.DisplayTitle, Path = path });
                if (!quiet)
                    UiPrompt.Show(this,
                        Ui("Could not start the installer."),
                        Ui("OEM install"),
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            // Persist hold + History as soon as the installer is running. Chipset/Graphics
            // often reboot before WaitForExit returns — without this, OemInstall never logged
            // and the next Search re-offered (+ re-downloaded) the same Id+Version.
            string startedNote = norwegian
                ? $"OEM-installasjon startet. Fil: {path}"
                : $"OEM installer started. File: {path}";
            OemHandledStore.RememberRebootHold(entry, path);
            holdRecorded = true;
            removedPending = RemoveOemPending(entry);
            startedRow = HistoryArchive.RecordOemOutcome(entry, "Vellykket", startedNote);
            RememberOemHistory(startedRow);
            ActivityLog.TryWrite("OemInstall", "RebootHold", new
            {
                Title = entry.DisplayTitle,
                Path = path,
                OemPackageId = entry.OemPackageId,
                Version = entry.UnifiedVersion
            });

            StatusText.Text = Ui("Waiting for OEM installer…");
            await process.WaitForExitAsync().ConfigureAwait(true);
            // 0 = success; 3010 = reboot required; 1641 = reboot initiated.
            if (process.ExitCode is 0 or 3010 or 1641)
            {
                // History already written at start — upgrade hold to Installed only.
                OemHandledStore.RememberInstalled(entry, path);
                ActivityLog.TryWrite("OemInstall", "Installert", new
                {
                    Title = entry.DisplayTitle,
                    ExitCode = process.ExitCode,
                    Path = path,
                    OemPackageId = entry.OemPackageId
                });
                if (process.ExitCode is 3010 or 1641 || RebootPendingReader.IsRebootPending())
                    RefreshRebootNeededBanner();
                return true;
            }
            else
            {
                string note = norwegian
                    ? $"OEM-installasjon avsluttet med kode {process.ExitCode}. Fil: {path}"
                    : $"OEM installer exited with code {process.ExitCode}. File: {path}";
                // The row written at start was provisional: this attempt ends as one failed row.
                var failedRow = HistoryArchive.RecordOemOutcome(entry, "Mislykket", note, replaces: startedRow);
                ForgetOemHistory(startedRow);
                RememberOemHistory(failedRow);
                OemHandledStore.Forget(entry);
                holdRecorded = false;
                // Early RemoveOemPending cleared the Drivers row — put it back for retry.
                RestoreOemPending(removedPending);
                removedPending = new();
                ActivityLog.TryWrite("OemInstall", "Failed", new
                {
                    Title = entry.DisplayTitle,
                    ExitCode = process.ExitCode,
                    Path = path,
                    OemPackageId = entry.OemPackageId
                });
                return false;
            }
        }
        catch (Exception ex)
        {
            // Keep RebootHold if the process was interrupted (common when reboot starts).
            if (holdRecorded && RebootPendingReader.IsRebootPending())
            {
                RefreshRebootNeededBanner();
                ActivityLog.TryWrite("OemInstall", "RebootHold", new
                {
                    Title = entry.DisplayTitle,
                    Path = path,
                    OemPackageId = entry.OemPackageId,
                    Note = "Installer wait interrupted with reboot pending — hold kept."
                });
            }
            else if (holdRecorded)
            {
                // Still keep the hold: Search must not resurrect solely because wait failed.
                ActivityLog.TryWrite("OemInstall", "RebootHold", new
                {
                    Title = entry.DisplayTitle,
                    Path = path,
                    OemPackageId = entry.OemPackageId,
                    Note = "Installer wait interrupted — hold kept until confirmed or forgotten.",
                    Exception = ex.Message
                });
            }
            else
            {
                ActivityLog.TryWrite("OemInstall", "NotStarted", new
                {
                    Title = entry.DisplayTitle,
                    Path = path,
                    Exception = ex.Message
                });
            }
            if (!quiet)
                UiPrompt.Show(this, ex.Message,
                    Ui("OEM install"),
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            return holdRecorded;
        }
    }

    private void ConfirmOemInstalled(
        UpdateEntry entry,
        string? path,
        bool norwegian,
        string? note = null,
        int? exitCode = null)
    {
        note ??= norwegian
            ? $"OEM-installasjon bekreftet. Fil: {path}"
            : $"OEM install confirmed. File: {path}";
        RememberOemHistory(HistoryArchive.RecordOemOutcome(entry, "Vellykket", note));
        OemHandledStore.RememberInstalled(entry, path);
        RemoveOemPending(entry);
        ActivityLog.TryWrite("OemInstall", "Installert", new
        {
            Title = entry.DisplayTitle,
            ExitCode = exitCode,
            Path = path,
            OemPackageId = entry.OemPackageId
        });
    }

    private void RememberOemHistory(UpdateEntry? historyRow)
    {
        if (historyRow is null) return;
        historyRow.DateDisplay = _schedule.FormatDateValue(historyRow.Date);
        _historySnapshot.Insert(0, historyRow);
        if (_showingHistory)
        {
            Entries.Insert(0, historyRow);
            _entriesView.Refresh();
        }
        RefreshHealthSummary();
    }

    /// <summary>
    /// Drop a row from the loaded History. Matched by event, not by reference: History may
    /// have been reloaded from the archive while the installer ran.
    /// </summary>
    private void ForgetOemHistory(UpdateEntry? historyRow)
    {
        if (historyRow is null) return;
        HistoryArchive.RemoveEvent(_historySnapshot, historyRow);
        if (!_showingHistory) return;
        string key = HistoryArchive.EventKey(historyRow);
        foreach (var row in Entries
                     .Where(row => string.Equals(HistoryArchive.EventKey(row), key, StringComparison.OrdinalIgnoreCase))
                     .ToList())
            Entries.Remove(row);
    }

    /// <returns>Removed pending OEM rows (so a failed installer can restore them).</returns>
    private List<UpdateEntry> RemoveOemPending(UpdateEntry entry)
    {
        var remove = _pendingSnapshot
            .Where(e => IsOemDownloadable(e) && MatchesOemIdentity(e, entry))
            .ToList();
        if (remove.Count == 0) return remove;
        foreach (var item in remove) _pendingSnapshot.Remove(item);
        RefreshPendingGrid();
        return remove;
    }

    private void RestoreOemPending(IReadOnlyList<UpdateEntry> rows)
    {
        if (rows.Count == 0) return;
        foreach (var item in rows)
        {
            if (_pendingSnapshot.Any(e => IsOemDownloadable(e) && MatchesOemIdentity(e, item)))
                continue;
            _pendingSnapshot.Insert(0, item);
        }
        RefreshPendingGrid();
    }

    private void RefreshPendingGrid()
    {
        if (_showingHistory) return;
        Entries.Clear();
        foreach (var item in _pendingSnapshot) Entries.Add(item);
        if (_activeTab == "all")
        {
            foreach (var app in _appEntries)
                Entries.Add(ToAllListAppEntry(app));
        }
        _entriesView.Refresh();
        UpdateSelectionControls();
    }

    private static bool MatchesOemIdentity(UpdateEntry pending, UpdateEntry reference)
    {
        if (!string.IsNullOrWhiteSpace(reference.OemPackageId) &&
            string.Equals(pending.OemPackageId, reference.OemPackageId, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(pending.UnifiedVersion, reference.UnifiedVersion, StringComparison.OrdinalIgnoreCase))
            return true;
        if (!string.IsNullOrWhiteSpace(reference.ExternalUrl) &&
            string.Equals(pending.ExternalUrl, reference.ExternalUrl, StringComparison.OrdinalIgnoreCase))
            return true;
        // History dismiss may have cleared URLs; match title+version for OEM rows.
        return string.Equals((pending.Title ?? "").Trim(), (reference.Title ?? "").Trim(), StringComparison.OrdinalIgnoreCase) &&
               string.Equals(pending.UnifiedVersion, reference.UnifiedVersion, StringComparison.OrdinalIgnoreCase);
    }

    private void OpenOemReadme_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: UpdateEntry entry })
            OpenOemReadmeEntry(entry);
    }
    private async void PmeControl_Click(object sender, RoutedEventArgs e)
    {
        const string service = "PME.Agent.PmeService";
        try
        {
            var state = await Task.Run(() => Services.PmeServiceControl.ReadState(service));
            if (!state.Exists)
            {
                UiPrompt.Show(this, "N-able PME service not detected.", "PME Control", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var question = AppLanguage.Tf(
                "PME service: {0}\nStartup: {1}\n\nYES: Stop PME and disable service startup.\nNO: Restore Automatic startup and start PME.\nCANCEL: Make no changes.\n\nThis is a LOCAL temporary change. N-able RMM policy may override it. Windows Update may start downloading or installing updates after PME is stopped. This action does NOT change Windows Update registry policies.",
                state.State, state.StartMode);
            var answer = UiPrompt.Show(this, question, "N-able PME Control (administrator required)", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel);
            if (answer == MessageBoxResult.Cancel) return;
            PmeControlButton.IsEnabled = false;
            try
            {
                // Elevation is requested by Windows if the app is not already elevated.
                await Task.Run(() => Services.PmeServiceControl.SetEnabled(service, answer == MessageBoxResult.No));
                var after = await Task.Run(() => Services.PmeServiceControl.ReadState(service));
                UiPrompt.Show(this, AppLanguage.Tf("PME state: {0}\nStartup: {1}\n\nCheck RMM policy before relying on this setting.", after.State, after.StartMode), "PME Control", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            finally { PmeControlButton.IsEnabled = true; }
        }
        catch (Exception ex) { UiPrompt.Show(this, ex.Message, "PME Control error", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
    private void DriversTab_Click(object sender, RoutedEventArgs e)
    {
        SetTab("drivers");
        HidePendingAlreadyInHistory(_historySnapshot);
    }
    private void AppsTab_Click(object sender, RoutedEventArgs e) { SetTab("apps"); UpdateAppSelection(); }
    private void UpdateAppSelection()
    {
        int count = _appEntries.Count(a => a.IsSelected);

        UpdateSelectionControls();
    }
    private void AppCheckbox_Click(object sender, RoutedEventArgs e) => UpdateAppSelection();
    private void AutoApplications_Click(object sender, RoutedEventArgs e) => AppsGrid.Items.Refresh();
    private void AppAutoCheckbox_Click(object sender, RoutedEventArgs e)
    {
        // Only persist after Save Policy; checkbox changes never start installation.
        AppsGrid.CommitEdit();
    }
    private void LoadAppPreferences(IEnumerable<AppUpdate> updates)
    {
        var ids = _policy.AutomaticApplicationIds ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var app in updates)
        {
            app.AutoUpdate = ids.Contains(app.Id);
            _appEntries.Add(app);
        }
    }

    private void ApplyAppScanResult(IReadOnlyList<AppUpdate> updates, string? raw, DateTimeOffset? cacheWrittenAt = null)
    {
        if (raw is not null) _rawWinget = raw;
        _appEntries.Clear();
        LoadAppPreferences(updates);
        foreach (var app in _appEntries)
            UpdateCompatibility.RefreshApp(app, _schedule.Language == "no");
        if (cacheWrittenAt is DateTimeOffset at)
            _appliedWingetCacheAt = at;
        else
            _appliedWingetCacheAt = DateTimeOffset.Now;
        RefreshHealthSummary();
        if (_activeTab == "all")
            SetTab("all");
        else
            UpdateAppSelection();
    }

    /// <summary>Pull tray/automation WinGet snapshot into the Applications grid when newer than last apply.</summary>
    private void TrySyncAppsFromWingetCache()
    {
        if (_busy) return;
        if (!WingetAvailableCache.TryRead(out var writtenAt, out var updates, out var raw)) return;
        if (_appliedWingetCacheAt is DateTimeOffset applied && writtenAt <= applied) return;
        ApplyAppScanResult(updates, raw, writtenAt);
        if (updates.Count == 0)
            CategoryPromptState.Clear("applications");
    }

    /// <summary>
    /// The tray's Windows Update queues are a reason for Påminnelse and the tray does not scan
    /// again while one is waiting, so drop from them what this window's scan no longer offers.
    /// </summary>
    private static void ReconcileWindowsPromptsWithScan(IReadOnlyList<UpdateEntry> offered) =>
        CategoryPromptState.KeepOnlyOfferedInWindowsQueues(offered.Select(entry => entry.UpdateId ?? ""));

    private void ReportApplicationScanCheckpoint(ApplicationScanCheckpoint checkpoint)
    {
        string message = checkpoint switch
        {
            ApplicationScanCheckpoint.WinGet => "Scanning applications (WinGet)…",
            ApplicationScanCheckpoint.Chocolatey => "Scanning applications (Chocolatey)…",
            ApplicationScanCheckpoint.Scoop => "Scanning applications (Scoop)…",
            ApplicationScanCheckpoint.Npm => "Scanning applications (npm)…",
            _ => "Scanning applications…"
        };
        ScanProgressText.Text = Ui(message);
        ScanProgressText.Visibility = Visibility.Visible;
    }

    private Task<ApplicationScanResult> ScanApplicationsWithProgressAsync() =>
        ApplicationUpdateScanner.ScanAllAsync(
            checkpoint => Dispatcher.Invoke(() => ReportApplicationScanCheckpoint(checkpoint)));

    private bool TryPersistApplicationScanResult(ApplicationScanResult result, bool reconcilePrompt = true)
    {
        if (!ApplicationUpdateScanner.ShouldPersistApplicationScan(result))
            return false;
        WingetAvailableCache.Write(result.Updates, result.CombinedRaw);
        ApplyAppScanResult(result.Updates, result.CombinedRaw);
        if (reconcilePrompt && ApplicationUpdateScanner.ShouldReconcileApplicationsPrompt(result))
            ReconcileApplicationsPromptWithScan(result.Updates);
        return true;
    }

    private string LocalizeApplicationScanNotice(ApplicationScanVisibleNotice notice)
    {
        string text = Ui(notice.TitleEnglish);
        if (string.IsNullOrWhiteSpace(notice.DetailEnglish)) return text;
        string detail = notice.DetailEnglish is "WinGet scan failed; other sources may still list updates."
            ? Ui(notice.DetailEnglish)
            : notice.DetailEnglish;
        return text + " " + detail;
    }

    private void ApplyApplicationScanVisibleNotice(ApplicationScanResult scan, bool persisted)
    {
        _lastApplicationScanPersisted = persisted;
        _applicationScanVisibleNotice = ApplicationUpdateScanner.ResolveVisibleApplicationScanNotice(scan, persisted);
        if (_applicationScanVisibleNotice is null)
        {
            if (ScanProgressText is not null)
                ScanProgressText.Visibility = Visibility.Collapsed;
            return;
        }

        if (ScanProgressText is not null)
        {
            ScanProgressText.Text = LocalizeApplicationScanNotice(_applicationScanVisibleNotice);
            ScanProgressText.Visibility = Visibility.Visible;
        }
    }

    private void AppendApplicationScanCaveatToHealthSummary()
    {
        if (_applicationScanVisibleNotice is null || HealthSummary is null) return;
        string line = "\n" + LocalizeApplicationScanNotice(_applicationScanVisibleNotice);
        if (HealthSummary.Inlines.Count > 0)
        {
            HealthSummary.Inlines.Add(new Run(line)
            {
                Foreground = new SolidColorBrush(Color.FromRgb(0xCA, 0x50, 0x10))
            });
        }
        else
            HealthSummary.Text += line;
    }

    private string FormatApplicationScanStatus(ApplicationScanResult result, string countLine)
    {
        string text = countLine;
        if (!result.WingetInventoryEstablished)
        {
            string? wingetNote = ApplicationUpdateScanner.PrimaryWingetFailureNote(result);
            text += " " + Ui("WinGet scan failed.");
            if (!string.IsNullOrWhiteSpace(wingetNote))
                text += " " + wingetNote;
        }
        else if (result.SkippedOrFailed.Count > 0)
        {
            text += " " + string.Join(" ", result.SkippedOrFailed.Take(2));
        }
        return text;
    }

    private void ReconcileApplicationsPromptWithScan(IReadOnlyList<AppUpdate> remaining)
    {
        try
        {
            var prompt = CategoryPromptState.Load("applications");
            if (prompt.Updates.Count == 0)
            {
                if (remaining.Count == 0) CategoryPromptState.Clear("applications");
                return;
            }

            var still = prompt.Updates
                .Where(u => remaining.Any(r => r.Id.Equals(u.UpdateId, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            if (still.Count == 0)
            {
                CategoryPromptState.Clear("applications");
                return;
            }

            if (still.Count != prompt.Updates.Count)
            {
                prompt.Updates = still;
                prompt.Save();
            }
        }
        catch { /* prompt reconcile is best-effort */ }
    }

    private async void AppsScan_Click(object sender, RoutedEventArgs e)
    {
        AppsScanButton.IsEnabled = false;
        try
        {
            var result = await ScanApplicationsWithProgressAsync();
            bool persisted = TryPersistApplicationScanResult(result);
            ApplyApplicationScanVisibleNotice(result, persisted);
            if (persisted)
            {
                HealthSummary.Text = CategorySummary() + $"\nHistory: {_historySnapshot.Count}  |  Run Check Status for detailed history.";
                StatusText.Text = FormatApplicationScanStatus(
                    result,
                    UiFormat("Applications: {0} available updates (WinGet, Chocolatey, Scoop, npm).", result.Updates.Count));
            }
            else
            {
                StatusText.Text = Ui("Application scan incomplete — previous application results kept.");
                string? wingetNote = ApplicationUpdateScanner.PrimaryWingetFailureNote(result);
                if (!string.IsNullOrWhiteSpace(wingetNote))
                    StatusText.Text += " " + wingetNote;
            }
            RefreshHealthSummary();
            RefreshUpdateStatusPanel();
        }
        catch (Exception ex) { UiPrompt.Show(this, Ui("Application scan error: ") + ex.Message, "Applications", MessageBoxButton.OK, MessageBoxImage.Warning); }
        finally
        {
            AppsScanButton.IsEnabled = true;
            UpdateAppSelection();
            if (_applicationScanVisibleNotice is null && ScanProgressText is not null)
                ScanProgressText.Visibility = Visibility.Collapsed;
        }
    }
    private async void AppsInstall_Click(object sender, RoutedEventArgs e)
    {
        var selected = _appEntries.Where(a => a.IsSelected).ToList();
        if (selected.Count == 0) return;
        var blockedApps = new List<string>();
        selected = UpdateCompatibility.WithoutBlockedApps(selected, blockedApps);
        if (selected.Count == 0)
        {
            AppDialog.Show(this, string.Join("\n", blockedApps.Take(8)),
                Ui("Compatibility rejected"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var names = string.Join("\n", selected.Select(a => $"• {a.Name} ({a.Id}): {a.Installed} → {a.Available}"));
        if (AppDialog.Show(this, $"Install {selected.Count} selected application updates?\n\n{names}\n\nEach package upgrades through the source that reported it (WinGet, Chocolatey, Scoop, or npm).\n\nSave your work and close affected applications. Remote support software may disconnect. No automatic restart will be initiated by Windows Update Express.", "Confirm application installation", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        _busy = true; AppsScanButton.IsEnabled = false; UpdateAppSelection();
        var logs = new List<string>();
        var activityRunId = Guid.NewGuid().ToString("N");
        ActivityLog.TryWrite("WinGetUpgrade", "Started", selected.Select(a => new { a.Name, a.Id, a.Installed, a.Available }).ToArray(), runId: activityRunId);
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UpdateExpress");
        Directory.CreateDirectory(directory);
        var logPath = Path.Combine(directory, "winget-install-history.jsonl");
        try
        {
            foreach (var app in selected)
            {
                ScanProgressText.Text = $"Installing {app.Name}…";
                int code; string output; string classificationOutput; bool adminAttempted = false;
                try
                {
                    using var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromMinutes(20));
                    bool norwegian = _schedule.Language == "no";
                    string name = app.DisplayName;
                    if (!UpdateCompatibility.TryPermitApplication(name, app.Id, app.Installed, app.Available, out var why))
                        throw new InvalidOperationException("Compatibility rejected: " + why);
                    var upgraded = await ApplicationPackageUpgrader.UpgradeAsync(
                        app,
                        timeout.Token,
                        beforeElevatedWingetRetry: () => ScanProgressText.Text = norwegian
                            ? name + " er installert for alle brukere. Godta administrator for å oppdatere den kopien…"
                            : name + " is installed for all users. Approve administrator access to update that copy…");
                    code = upgraded.ExitCode;
                    output = upgraded.Output;
                    classificationOutput = upgraded.ClassificationOutput;
                    adminAttempted = upgraded.AdminAttempted;
                }
                catch (Exception ex) { code = -1; output = ex.Message; classificationOutput = output; }
                var record = new { Timestamp = DateTimeOffset.Now, app.Name, app.Id, app.Installed, app.Available, ExitCode = code, Output = output };
                File.AppendAllText(logPath, JsonSerializer.Serialize(record) + Environment.NewLine, Encoding.UTF8);
                bool upgradeOk = ApplicationPackageManagers.IsSuccessfulUpgradeExit(app.PackageManager, code);
                ActivityLog.TryWrite("WinGetUpgrade", upgradeOk ? "Command completed - verification pending" : "Failed", new { app.Name, app.Id, app.Installed, app.Available, ExitCode = code, Output = output }, source: "WinGet", runId: activityRunId);
                if (upgradeOk)
                    logs.Add($"{app.Name}: Command completed");
                else if (output.StartsWith("Compatibility rejected:", StringComparison.Ordinal))
                    logs.Add($"{app.Name}: {output}");
                else
                {
                    var (state, tip, _) = WingetReader.DescribeUpgradeFailure(code, app.DisplayName, _schedule.Language == "no", output, adminAttempted, classificationOutput);
                    logs.Add($"{app.Name}: {state}" + (string.IsNullOrWhiteSpace(tip) ? "" : "\n  " + tip));
                }
            }

            ScanProgressText.Text = Ui("Refreshing application results…");
            try
            {
                var scan = await ApplicationUpdateScanner.ScanAllAsync();
                bool persisted = TryPersistApplicationScanResult(scan);
                ActivityLog.TryWrite("WinGetUpgrade", "Completed", new { Count = selected.Count, Remaining = scan.Updates.Count, persisted }, source: "Applications", runId: activityRunId);
                string refreshNote = persisted
                    ? $"\n\nAvailable after refresh: {scan.Updates.Count}."
                    : "\n\nPost-install refresh did not replace application results (application inventory incomplete).";
                if (!scan.WingetInventoryEstablished && scan.Updates.Count > 0)
                    refreshNote += " " + Ui("WinGet scan failed; other sources may still list updates.");
                UiPrompt.Show(this, string.Join("\n", logs) + refreshNote + "\nLog: " + logPath, "Application installation results", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                ActivityLog.TryWrite("WinGetUpgrade", "Completed - rescan failed", new { Count = selected.Count, Error = ex.Message }, source: "Applications", runId: activityRunId);
                UiPrompt.Show(this, string.Join("\n", logs) + "\n\nPost-install application refresh failed: " + ex.Message + "\nLog: " + logPath, "Application installation results", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        finally { _busy = false; AppsScanButton.IsEnabled = true; UpdateAppSelection(); }
    }
    private void AppsRaw_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_rawWinget)) { UiPrompt.Show(this, "Run an application scan first."); return; }
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), $"UpdateExpress-winget-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
        File.WriteAllText(path, _rawWinget, new UTF8Encoding(true));
        UiPrompt.Show(this, Ui("Report saved: ") + path);
    }
    private bool _quietMaintenanceSave;
    private bool _policySaveSucceeded;

    private void SavePolicy_Click(object sender, RoutedEventArgs e)
    {
        _policySaveSucceeded = false;
        if (!int.TryParse(DefenderIntervalMinutes.Text.Trim(), out int defenderMinutes) || defenderMinutes < 15)
        {
            UiPrompt.Show(this, "Defender interval must be at least 15 minutes.", "Windows Update Express", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!int.TryParse(CriticalIntervalMinutes.Text.Trim(), out int criticalMinutes) || criticalMinutes < 60)
        {
            UiPrompt.Show(this, "Critical interval must be at least 60 minutes.", "Windows Update Express", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!int.TryParse(GeneralIntervalMinutes.Text.Trim(), out int generalMinutes) || generalMinutes < 1440)
        {
            UiPrompt.Show(this, "General interval must be at least 1440 minutes (1 day).", "Windows Update Express", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        EnsureTimeClocks();
        string sharedTime = ReadSharedInstallClock();
        if (!MaintenancePresentation.TryParseClock(sharedTime, out _, out _))
        {
            UiPrompt.Show(this, "Install time must be HH:mm, for example 18:00.", "Windows Update Express", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        WriteSharedInstallClock(sharedTime);
        if (_activeStartClock is null || _activeEndClock is null)
        {
            UiPrompt.Show(this, "Active hours must be HH:mm, for example 08:00.", "Windows Update Express", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        int activeStart = _activeStartClock.GetActiveStored();
        int activeEnd = _activeEndClock.GetActiveStored();
        if (!int.TryParse(RebootCountdownSeconds.Text.Trim(), out int countdown) || countdown < 60 || countdown > 3600)
        {
            UiPrompt.Show(this, "Reboot countdown must be between 60 and 3600 seconds.", "Windows Update Express", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!int.TryParse(ApplicationsCheckHours.Text.Trim(), out int appsHours) || appsHours < 1)
        {
            UiPrompt.Show(this, "Applications check interval must be at least 1 hour.", "Windows Update Express", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!int.TryParse(DriversCheckHours.Text.Trim(), out int driversHours) || driversHours < 24)
        {
            UiPrompt.Show(this, "Drivers check interval must be at least 24 hours.", "Windows Update Express", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!int.TryParse(WindowsMonitorHours.Text.Trim(), out int monitorHours) || monitorHours < 1)
        {
            UiPrompt.Show(this, "Windows updates interval must be at least 1 hour.", "Windows Update Express", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _policy.WindowsAutomation.Enabled = WindowsAutomationEnabled.IsChecked == true;
        if (InstallWindowsUpdatesWhenNoUserLoggedOn is not null)
            _policy.InstallWindowsUpdatesWhenNoUserLoggedOn = InstallWindowsUpdatesWhenNoUserLoggedOn.IsChecked == true;
        _policy.WindowsAutomation.Defender.Enabled = DefenderAutoEnabled.IsChecked == true;
        _policy.WindowsAutomation.Defender.IntervalMinutes = defenderMinutes;
        _policy.WindowsAutomation.Defender.Mode = "autoInstall";
        _policy.WindowsAutomation.Critical.Enabled = CriticalAutoEnabled.IsChecked == true;
        _policy.WindowsAutomation.Critical.IntervalMinutes = criticalMinutes;
        _policy.WindowsAutomation.Critical.PreferredInstallTime = sharedTime;
        _policy.WindowsAutomation.Critical.Mode = "downloadAndPrompt";
        _policy.WindowsAutomation.General.Enabled = GeneralAutoEnabled.IsChecked == true;
        _policy.WindowsAutomation.General.IntervalMinutes = generalMinutes;
        _policy.WindowsAutomation.General.PreferredInstallTime = sharedTime;
        _policy.WindowsAutomation.General.Mode = "downloadAndPrompt";
        _policy.WindowsAutomation.AutoReboot.Enabled = AutoRebootEnabled.IsChecked == true;
        _policy.WindowsAutomation.AutoReboot.Mode = AutoRebootOutsideOption.IsChecked == true ? "outsideActiveHours" : "confirm";
        _policy.WindowsAutomation.AutoReboot.ActiveHoursStart = activeStart;
        _policy.WindowsAutomation.AutoReboot.ActiveHoursEnd = activeEnd;
        _policy.WindowsAutomation.AutoReboot.CountdownSeconds = countdown;
        _policy.WindowsAutomation.NeverAutoReboot = !_policy.WindowsAutomation.AutoReboot.Enabled;
        if (AllowInstallDuringWork is not null)
            _policy.AllowInstallDuringActiveHours = AllowInstallDuringWork.IsChecked == true;

        int daysMask = ReadInstallDaysMaskFromUi();
        if (daysMask == 0) daysMask = MaintenanceSetup.AllDaysMask;
        MaintenanceSetup.ApplyToPolicy(_policy, daysMask, sharedTime);
        _policy.SetupCompleted = true;

        _policy.AutomaticDrivers = AutoDrivers.IsChecked == true;
        _policy.AutomaticApplications = AutoApplications.IsChecked == true;
        _policy.ApplicationsIntervalMinutes = appsHours * 60;
        _policy.DriversIntervalMinutes = driversHours * 60;
        _policy.WindowsMonitorIntervalMinutes = monitorHours * 60;
        _policy.AutomaticApplicationIds ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var app in _appEntries)
        {
            if (app.AutoUpdate) _policy.AutomaticApplicationIds.Add(app.Id);
            else _policy.AutomaticApplicationIds.Remove(app.Id);
        }
        _policy.Save();
        MaintenanceSetup.SyncReminderFromPolicy(_policy);
        _schedule = ReminderSchedule.Load();
        if (!_quietMaintenanceSave)
            RemindersEnabled.IsChecked = _schedule.Enabled;
        RefreshMaintenanceSummary();
        RefreshScheduleStatus();
        RefreshAutomationStatusTexts();
        if (!_quietMaintenanceSave)
        {
            UiPrompt.Show(this,
                "Windows automation policy saved.\n\n" +
                "Defender (K1) can auto-install via the background agent.\n" +
                "Critical updates and general Windows update download in the background and ask before install.\n" +
                "Drivers: " + (_policy.AutomaticDrivers ? "automatic (download + ask; firmware manual)" : "manual only") + ".\n" +
                "Applications: " + (_policy.AutomaticApplications ? "automatic (WinGet ask before install)" : "manual only") + ".\n" +
                "Optional auto-reboot: " + (_policy.WindowsAutomation.AutoReboot.Enabled
                    ? (_policy.WindowsAutomation.AutoReboot.Mode == "outsideActiveHours"
                        ? "outside active hours"
                        : "ask for confirmation")
                    : "off") + ".",
                "Windows Update Express");
        }
        _policySaveSucceeded = true;
    }

    private void LoadAutomationPolicyIntoUi()
    {
        _loadingMaintenance = true;
        try
        {
            _policy.Normalize();
            var wa = _policy.WindowsAutomation;
            WindowsAutomationEnabled.IsChecked = wa.Enabled;
            if (InstallWindowsUpdatesWhenNoUserLoggedOn is not null)
                InstallWindowsUpdatesWhenNoUserLoggedOn.IsChecked = _policy.InstallWindowsUpdatesWhenNoUserLoggedOn;
            DefenderAutoEnabled.IsChecked = wa.Defender.Enabled;
            DefenderIntervalMinutes.Text = wa.Defender.IntervalMinutes.ToString();
            CriticalAutoEnabled.IsChecked = wa.Critical.Enabled;
            CriticalIntervalMinutes.Text = wa.Critical.IntervalMinutes.ToString();
            string installTime = string.IsNullOrWhiteSpace(_policy.InstallTime)
                ? (string.IsNullOrWhiteSpace(wa.Critical.PreferredInstallTime) ? AutomationSchedule.DefaultPreferredTime : wa.Critical.PreferredInstallTime)
                : _policy.InstallTime;
            installTime = MaintenanceSetup.NormalizeTime(installTime);
            WriteSharedInstallClock(installTime);
            GeneralAutoEnabled.IsChecked = wa.General.Enabled;
            GeneralIntervalMinutes.Text = wa.General.IntervalMinutes.ToString();
            AutoRebootEnabled.IsChecked = wa.AutoReboot.Enabled;
            if (string.Equals(wa.AutoReboot.Mode, "outsideActiveHours", StringComparison.OrdinalIgnoreCase))
                AutoRebootOutsideOption.IsChecked = true;
            else
                AutoRebootConfirmOption.IsChecked = true;
            WriteActiveHoursClocks(wa.AutoReboot.ActiveHoursStart, wa.AutoReboot.ActiveHoursEnd);
            RebootCountdownSeconds.Text = wa.AutoReboot.CountdownSeconds.ToString();
            AutoDrivers.IsChecked = _policy.AutomaticDrivers;
            AutoApplications.IsChecked = _policy.AutomaticApplications;
            if (ApplicationsCheckHours is not null)
                ApplicationsCheckHours.Text = Math.Max(1, (_policy.ApplicationsIntervalMinutes + 59) / 60).ToString();
            if (DriversCheckHours is not null)
                DriversCheckHours.Text = Math.Max(24, (_policy.DriversIntervalMinutes + 59) / 60).ToString();
            if (WindowsMonitorHours is not null)
                WindowsMonitorHours.Text = Math.Max(1, (_policy.WindowsMonitorIntervalMinutes + 59) / 60).ToString();
            if (!wa.AutoReboot.Enabled && RebootNeverOption is not null)
                RebootNeverOption.IsChecked = true;
            BuildInstallDayChips(MaintenanceSetup.ClampMask(_policy.InstallDaysMask));
        }
        finally { _loadingMaintenance = false; }
        BindMaintenanceEditors();
        RefreshMaintenanceSummary();
        RefreshAutomationStatusTexts();
    }

    private void MaybeShowSetupWizard()
    {
        // Prefer App startup wizard (before MainWindow). Reload policy if setup finished there.
        try
        {
            _policy = UpdatePolicy.Load();
            _policy.Normalize();
            if (_policy.SetupCompleted)
            {
                LoadAutomationPolicyIntoUi();
                _schedule = ReminderSchedule.Load();
                RemindersEnabled.IsChecked = _schedule.Enabled;
                TimeChoice.Text = _schedule.Time;
                DayChoice.SelectedIndex = _schedule.Weekday == 7 ? 0 : Math.Clamp(_schedule.Weekday, 0, 6) + 1;
                RefreshScheduleStatus();
                return;
            }
            var wizard = new SetupWizardWindow(this) { Owner = this };
            wizard.ShowDialog();
            _policy = UpdatePolicy.Load();
            LoadAutomationPolicyIntoUi();
            _schedule = ReminderSchedule.Load();
            RemindersEnabled.IsChecked = _schedule.Enabled;
            TimeChoice.Text = _schedule.Time;
            DayChoice.SelectedIndex = _schedule.Weekday == 7 ? 0 : Math.Clamp(_schedule.Weekday, 0, 6) + 1;
            RefreshScheduleStatus();
            ShowShellPage("maintenance");
            if (MaintenanceExpander is not null)
                MaintenanceExpander.IsExpanded = true;
            try { InstallationManager.EnsureBackgroundAgentRunning(); }
            catch (Exception ex) { AgentLog.Write("Post-setup agent ensure failed: " + ex.Message); }
        }
        catch (Exception ex)
        {
            AgentLog.Write("Setup wizard failed: " + ex);
        }
    }

    private void ChangeSetup_Click(object sender, RoutedEventArgs e)
    {
        var wizard = new SetupWizardWindow(this) { Owner = this };
        if (wizard.ShowDialog() == true)
        {
            _policy = UpdatePolicy.Load();
            LoadAutomationPolicyIntoUi();
            _schedule = ReminderSchedule.Load();
            RemindersEnabled.IsChecked = _schedule.Enabled;
            RefreshScheduleStatus();
        }
    }

    private readonly System.Windows.Controls.CheckBox[] _installDayBoxes = new System.Windows.Controls.CheckBox[7];

    private void BuildInstallDayChips(int? maskOverride = null)
    {
        if (InstallDayChips is null) return;
        int? kept = InstallDayChips.Children.Count == 7 ? ReadInstallDaysMaskFromUi() : null;
        InstallDayChips.Children.Clear();
        bool no = _schedule.Language == "no";
        var labels = MaintenanceSetup.DayLabelsEn.Select(day => Ui(day)).ToArray();
        int mask = maskOverride ?? kept ?? MaintenanceSetup.ClampMask(_policy.InstallDaysMask);
        if (mask == 0) mask = MaintenanceSetup.AllDaysMask;
        for (int i = 0; i < 7; i++)
        {
            var box = new System.Windows.Controls.CheckBox
            {
                Content = labels[i],
                IsChecked = MaintenanceSetup.HasDay(mask, i),
                Margin = new Thickness(0, 0, 6, 6),
                Style = TryFindResource("DayChip") as Style,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            box.Checked += MaintenanceEdited;
            box.Unchecked += MaintenanceEdited;
            _installDayBoxes[i] = box;
            InstallDayChips.Children.Add(box);
        }
    }

    private int ReadInstallDaysMaskFromUi()
    {
        int mask = 0;
        for (int i = 0; i < 7; i++)
            if (_installDayBoxes[i]?.IsChecked == true) mask |= 1 << i;
        return mask;
    }

    private void RefreshMaintenanceSummary()
    {
        if (MaintenanceSummaryText is null) return;
        _policy.Normalize();
        bool no = _schedule.Language == "no";
        MaintenanceSummaryText.Text = MaintenanceSetup.SummaryText(_policy, no);
    }

    private void RefreshAutomationStatusTexts()
    {
        var status = WindowsAutomationStatus.Load();
        bool no = _schedule.Language == "no";
        string Format(CategoryAutomationStatus item, string pendingNote)
        {
            if (item.LastRun is null) return (Ui("Status: ")) + pendingNote;
            string next = item.NextDue?.ToString("dd.MM HH:mm") ?? "—";
            return no
                ? $"Status: {item.LastResult} · sist {item.LastRun:dd.MM HH:mm} · neste {next}"
                : $"Status: {item.LastResult} · last {item.LastRun:dd.MM HH:mm} · next {next}";
        }
        string waiting = Ui("waiting for agent");
        DefenderAutomationStatus.Text = Format(status.Defender, waiting);
        CriticalAutomationStatus.Text = Format(status.Critical, waiting);
        GeneralAutomationStatus.Text = Format(status.General, waiting);
        AutomationStatusText.Text = no
            ? $"Windows-automatisering: Defender={status.Defender.LastResult}" +
              $"  |  Kritisk={status.Critical.LastResult}" +
              $"  |  Generell={status.General.LastResult}" +
              $"  |  Drivere={status.Drivers.LastResult}" +
              $"  |  Programmer={status.Applications.LastResult}"
            : $"Windows automation: Defender={status.Defender.LastResult}" +
              $"  |  Critical={status.Critical.LastResult}" +
              $"  |  General={status.General.LastResult}" +
              $"  |  Drivers={status.Drivers.LastResult}" +
              $"  |  Apps={status.Applications.LastResult}";
        AutomationStatusText.ToolTip =
            $"Defender: {status.Defender.Detail}\nCritical: {status.Critical.Detail}\nGeneral: {status.General.Detail}\nDrivers: {status.Drivers.Detail}\nApplications: {status.Applications.Detail}";
        FollowDefenderAutomation(status.Defender);
    }
    private async void HistoryTab_Click(object sender, RoutedEventArgs e)
    {
        await LoadAsync(WindowsUpdateReader.HistoryForDisplay);
        if (_showingHistory) RefreshHealthSummary();
    }
    private async void Health_Click(object sender, RoutedEventArgs e) => await RunHealthCheckAsync();

    private async Task RunHealthCheckAsync()
    {
        if (_healthCheckRunning) return;
        _healthCheckRunning = true;
        SetFixItHealthEnabled(false);
        HealthSummary.Text = Ui("Reading update history and pending updates…");
        try
        {
            // Separate STA calls: no COM objects cross thread boundaries.
            var history = await WindowsUpdateReader.RunStaAsync(WindowsUpdateReader.HistoryForDisplay);
            var pending = await WindowsUpdateReader.RunStaAsync(() => WindowsUpdateReader.AdvancedPending(true, true));
            _historySnapshot = history;
            ReplacePendingSnapshot(pending);
            ReconcileWindowsPromptsWithScan(pending);
            RefreshHealthSummary();
            StatusText.Text = Ui("Status check complete. No installation performed.");
            SyncDefenderHeaderFromHistory();
            HidePendingAlreadyInHistory(history);
            RefreshResultsHeading();
            await RefreshDefenderAsync(quiet: true);
        }
        catch (Exception ex) { HealthSummary.Text = Ui("Status check failed: ") + ex.Message; }
        finally
        {
            _healthCheckRunning = false;
            SetFixItHealthEnabled(true);
        }
    }
    private string CategorySummary()
    {
        int windows = _pendingSnapshot.Count(x => x.Category != "Driver / firmware" &&
            (!string.IsNullOrEmpty(x.UpdateId) || x.Source == FeatureUpdateOfferReader.Source));
        // OEM catalog rows are listed in Drivers but are not WUA "available" installs.
        int drivers = _pendingSnapshot.Count(x => x.Category == "Driver / firmware" && !string.IsNullOrEmpty(x.UpdateId));
        int oem = _pendingSnapshot.Count(x => x.Category == "Driver / firmware" && x.OpensExternalUrl);
        bool staleAppList = _applicationScanVisibleNotice is not null && !_lastApplicationScanPersisted;
        return oem > 0
            ? staleAppList
                ? UiFormat("Windows: {0} available  |  Drivers: {1} available (+{2} OEM)  |  Applications: {3} available (previous results kept)", windows, drivers, oem, _appEntries.Count)
                : UiFormat("Windows: {0} available  |  Drivers: {1} available (+{2} OEM)  |  Applications: {3} available", windows, drivers, oem, _appEntries.Count)
            : staleAppList
                ? UiFormat("Windows: {0} available  |  Drivers: {1} available  |  Applications: {2} available (previous results kept)", windows, drivers, _appEntries.Count)
                : UiFormat("Windows: {0} available  |  Drivers: {1} available  |  Applications: {2} available", windows, drivers, _appEntries.Count);
    }

    private void RefreshHealthSummary()
    {
        if (HealthSummary is null) return;
        if (_historySnapshot.Count == 0 && _pendingSnapshot.Count == 0 && _installOutcomeSuccess is null && _installOutcomeFailures is null)
        {
            HealthSummary.Inlines.Clear();
            HealthSummary.Text = CategorySummary() + (Ui("\nHistory not checked yet."));
            AppendApplicationScanCaveatToHealthSummary();
            return;
        }
        var failures = _historySnapshot.Where(x => x.IsHistoryFailed).ToList();
        var success = _historySnapshot.Where(x => x.IsHistorySuccessful).ToList();
        var fixedEntries = _historySnapshot.Where(x => x.IsHistoryFixed).ToList();
        var pendingKbs = _pendingSnapshot.SelectMany(x => SplitKbs(x.KB)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var resolvedEntries = new List<UpdateEntry>();
        int laterSuccess = 0, stillPending = 0, unresolved = 0;
        foreach (var failure in failures)
        {
            var keys = SplitKbs(failure.KB).ToArray();
            if (keys.Length == 0) { unresolved++; continue; }
            var failureDate = ReminderSchedule.TryParseDate(failure.Date) ?? DateTime.MinValue;
            if (keys.Any(k => pendingKbs.Contains(k))) { stillPending++; continue; }
            if (success.Any(x => (ReminderSchedule.TryParseDate(x.Date) ?? DateTime.MinValue) > failureDate && SplitKbs(x.KB).Intersect(keys, StringComparer.OrdinalIgnoreCase).Any()))
            {
                laterSuccess++;
                resolvedEntries.Add(failure);
            }
            else unresolved++;
        }

        int failureCount = _installOutcomeFailures ?? failures.Count;
        int successCount = _installOutcomeSuccess ?? success.Count;
        bool blinkFailures = _installOutcomeFailures is > 0;
        bool blinkSuccess = _installOutcomeSuccess is > 0;
        string failuresLabel = Ui("Failures");
        string successLabel = Ui("Success");
        string fixedLabel = Ui("Fixed");
        string resolvedLabel = Ui("Resolved KB");
        string unresolvedLabel = Ui("Unresolved");

        HealthSummary.Inlines.Clear();
        HealthSummary.Inlines.Add(new Run(CategorySummary() + "\n"));
        HealthSummary.Inlines.Add(new Run(UiFormat("History: {0}  |  ", _historySnapshot.Count)));
        AppendOutcomeLink(failuresLabel, failureCount, "failures", blinkFailures, highlightRed: true);
        HealthSummary.Inlines.Add(new Run("  |  "));
        AppendOutcomeLink(successLabel, successCount, "success", blinkSuccess, highlightRed: false);
        HealthSummary.Inlines.Add(new Run("  |  "));
        AppendOutcomeLink(fixedLabel, fixedEntries.Count, "fixed", blink: false, highlightRed: false);
        HealthSummary.Inlines.Add(new Run("  |  "));
        AppendOutcomeLink(resolvedLabel, laterSuccess, "resolved", blink: false, highlightRed: false);
        HealthSummary.Inlines.Add(new Run("  |  "));
        if (unresolved > 0)
            AppendOutcomeLink(unresolvedLabel, unresolved, "unresolved", blink: false, highlightRed: true);
        else
            HealthSummary.Inlines.Add(new Run($"{unresolvedLabel}: {unresolved}"));
        AppendApplicationScanCaveatToHealthSummary();
        HealthSummary.ToolTip = Ui("Click Failures / Success / Fixed / Resolved KB / Unresolved for a list. Unresolved: clear the counter or hide incompatible OEM packages. Fixed means a later success for the same KB, or the failed update is no longer offered.");
    }

    private void AppendOutcomeLink(string label, int count, string kind, bool blink, bool highlightRed)
    {
        var brush = blink && _installOutcomeBlinkOn
            ? (highlightRed
                ? new SolidColorBrush(Color.FromRgb(196, 43, 28))
                : new SolidColorBrush(Color.FromRgb(16, 124, 65)))
            : new SolidColorBrush(Color.FromRgb(97, 97, 97));
        var run = new Run($"{label}: {count}")
        {
            // Bold only while the brief outcome blink is on, so the flash stays readable.
            FontWeight = blink && _installOutcomeBlinkOn ? FontWeights.Bold : FontWeights.SemiBold
        };
        var link = new Hyperlink(run)
        {
            Tag = kind,
            Foreground = brush,
            TextDecorations = null,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = Ui("Click for overview")
        };
        link.Click += OutcomeLink_Click;
        HealthSummary.Inlines.Add(link);
    }

    private void OutcomeLink_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Hyperlink { Tag: string kind }) return;
        ShowOutcomeOverview(kind);
    }

    private void ShowOutcomeOverview(string kind)
    {
        bool norwegian = _schedule.Language == "no";
        var failures = MergeOutcomeEntries(
            _historySnapshot.Where(x => x.IsHistoryFailed),
            _installOutcomeFailureEntries);
        var success = MergeOutcomeEntries(
            _historySnapshot.Where(x => x.IsHistorySuccessful),
            _installOutcomeSuccessEntries);
        var fixedEntries = _historySnapshot.Where(x => x.IsHistoryFixed).ToList();
        var pendingKbs = _pendingSnapshot.SelectMany(x => SplitKbs(x.KB)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var resolvedEntries = new List<UpdateEntry>();
        var unresolvedEntries = new List<UpdateEntry>();
        foreach (var failure in failures.Where(x => !string.Equals(x.StatusNote, "install-outcome", StringComparison.OrdinalIgnoreCase)))
        {
            var keys = SplitKbs(failure.KB).ToArray();
            if (keys.Length == 0)
            {
                unresolvedEntries.Add(failure);
                continue;
            }
            var failureDate = ReminderSchedule.TryParseDate(failure.Date) ?? DateTime.MinValue;
            if (keys.Any(k => pendingKbs.Contains(k))) continue;
            if (success.Any(x => (ReminderSchedule.TryParseDate(x.Date) ?? DateTime.MinValue) > failureDate &&
                                 SplitKbs(x.KB).Intersect(keys, StringComparer.OrdinalIgnoreCase).Any()))
                resolvedEntries.Add(failure);
            else
                unresolvedEntries.Add(failure);
        }

        string heading;
        string subtitle;
        IReadOnlyList<UpdateEntry> entries;
        bool showFixIt = false;
        bool showUnresolvedActions = false;
        switch (kind)
        {
            case "failures":
                heading = Ui("Failures");
                subtitle = Ui("Failed history entries and failures from the latest Installation Manager run. Use Fix it / help when an error code is available.");
                entries = failures;
                showFixIt = true;
                break;
            case "success":
                heading = Ui("Success");
                subtitle = Ui("Successful history entries and completed rows from the latest install run.");
                entries = success;
                break;
            case "fixed":
                heading = Ui("Fixed");
                subtitle = Ui("History rows marked Fixed after a later success or a completed fix.");
                entries = fixedEntries;
                break;
            case "resolved":
                heading = Ui("Resolved KB");
                subtitle = Ui("Earlier failures where the same KB later installed successfully.");
                entries = resolvedEntries;
                break;
            case "unresolved":
                heading = Ui("Unresolved");
                subtitle = Ui("Failures without a later success for the same KB (including OEM with no KB). Clear Unresolved resets the counter (marks Fixed). Hide from future updates removes the package from History and the OEM catalog (e.g. Seagate firmware when the PC lacks the component).");
                entries = unresolvedEntries;
                showUnresolvedActions = true;
                break;
            default:
                return;
        }

        var dlg = new OutcomeOverviewWindow(kind, heading, subtitle, entries, showFixIt, norwegian, showUnresolvedActions) { Owner = this };
        if (dlg.ShowDialog() != true) return;
        if (dlg.FixRequestedEntry is UpdateEntry fixEntry)
            OpenOutcomeFix(fixEntry, norwegian);
        else if (dlg.ClearUnresolvedEntry is UpdateEntry clearEntry)
            ClearUnresolvedEntry(clearEntry, norwegian);
        else if (dlg.HideFromFutureEntry is UpdateEntry hideEntry)
            HideUnresolvedFromFuture(hideEntry, norwegian);
    }

    private void ClearUnresolvedEntry(UpdateEntry entry, bool norwegian)
    {
        string note = Ui("Marked Fixed because Unresolved was cleared by the user. The original error code is unchanged.");
        HistoryArchive.MarkClearedUnresolved(entry, note);
        entry.Status = "Fixed";
        entry.StatusNote = note;
        entry.ExternalUrl = "";
        entry.ReadmeUrl = "";
        foreach (var row in _historySnapshot.Where(r =>
                     string.Equals(HistoryArchive.DisplayIdentityKey(r), HistoryArchive.DisplayIdentityKey(entry), StringComparison.OrdinalIgnoreCase) &&
                     r.IsHistoryFailed))
        {
            row.Status = "Fixed";
            row.StatusNote = note;
            row.ExternalUrl = "";
            row.ReadmeUrl = "";
        }
        if (_showingHistory) SetTab("history");
        RefreshHealthSummary();
        StatusText.Text = Ui("Unresolved cleared.");
    }

    private void HideUnresolvedFromFuture(UpdateEntry entry, bool norwegian)
    {
        HistoryArchive.HideFromDisplay(entry);
        OemHandledStore.RememberDismissed(entry);
        RemoveOemPending(entry);
        _historySnapshot.RemoveAll(row => OutcomeIdentity.SameUpdate(row, entry));
        if (_showingHistory) SetTab("history");
        else if (_activeTab is "drivers" or "all" or "software") SetTab(_activeTab);
        RefreshHealthSummary();
        StatusText.Text = Ui("Hidden from future updates.");
        ActivityLog.TryWrite("OemHandled", "Dismissed", new
        {
            Title = entry.DisplayTitle,
            OemPackageId = entry.OemPackageId,
            Source = entry.Source
        });
    }

    private static List<UpdateEntry> MergeOutcomeEntries(IEnumerable<UpdateEntry> history, IReadOnlyList<UpdateEntry> recent) =>
        OutcomeIdentity.MergeRecentWithHistory(history, recent, ReminderSchedule.TryParseDate);

    private void OpenOutcomeFix(UpdateEntry entry, bool norwegian)
    {
        if (string.Equals(entry.Source, "WinGet", StringComparison.OrdinalIgnoreCase)
            || string.Equals(entry.Source, ApplicationPackageManagers.Chocolatey, StringComparison.OrdinalIgnoreCase)
            || string.Equals(entry.Source, ApplicationPackageManagers.Scoop, StringComparison.OrdinalIgnoreCase)
            || string.Equals(entry.Source, ApplicationPackageManagers.Npm, StringComparison.OrdinalIgnoreCase)
            || string.Equals(entry.Category, "Application", StringComparison.OrdinalIgnoreCase)
            || string.Equals(entry.ErrorCode, "0x8A15008E", StringComparison.OrdinalIgnoreCase))
        {
            var item = new InstallationQueueItem(entry.Source, entry.Title)
            {
                State = entry.ErrorCode == "0x8A15008E"
                    ? (Ui("Failed (tech mismatch)"))
                    : (string.IsNullOrWhiteSpace(entry.ErrorCode) ? entry.Status : "Failed " + entry.ErrorCode),
                Tip = string.IsNullOrWhiteSpace(entry.StatusNote) || entry.StatusNote == "install-outcome"
                    ? null
                    : entry.StatusNote
            };
            if (string.IsNullOrWhiteSpace(item.Tip) && entry.ErrorCode == "0x8A15008E")
            {
                var (_, tip, _) = WingetReader.DescribeUpgradeFailure(
                    WingetReader.ExitInstallTechnologyMismatch, entry.Title, norwegian);
                item.Tip = tip;
            }
            new InstallStatusHelpWindow(item, norwegian) { Owner = this }.ShowDialog();
            return;
        }
        ShowErrorFix(entry);
    }

    internal static UpdateEntry ToInstallOutcomeEntry(InstallationQueueItem item)
    {
        string blob = item.State + " " + (item.Tip ?? "");
        string error = WindowsUpdateHResult.BestFromText(blob);
        if (string.IsNullOrWhiteSpace(error) &&
            (item.State.Contains("tech mismatch", StringComparison.OrdinalIgnoreCase)
             || item.State.Contains("teknologi-mismatch", StringComparison.OrdinalIgnoreCase)
             || (item.Tip?.Contains("0x8A15008E", StringComparison.OrdinalIgnoreCase) ?? false)
             || (item.Tip?.Contains("-1978335090", StringComparison.OrdinalIgnoreCase) ?? false)))
            error = "0x8A15008E";

        string category = item.Source.Contains("WinGet", StringComparison.OrdinalIgnoreCase)
            || item.Source.Contains("Chocolatey", StringComparison.OrdinalIgnoreCase)
            || item.Source.Contains("Scoop", StringComparison.OrdinalIgnoreCase)
            || string.Equals(item.Source, ApplicationPackageManagers.Npm, StringComparison.OrdinalIgnoreCase)
            ? "Application"
            : item.Source.Contains("Driver", StringComparison.OrdinalIgnoreCase) ? "Driver / firmware"
            : "Windows Update";
        bool failed = item.State.StartsWith("Failed", StringComparison.OrdinalIgnoreCase)
            || item.State.StartsWith("Feilet", StringComparison.OrdinalIgnoreCase);
        bool completed = InstallationManagerWindow.IsCompletedState(item.State);

        return new UpdateEntry
        {
            Title = item.Name,
            // KB and UpdateId as Windows Update history records them, so this row and the
            // history row for the same install are recognised as one.
            KB = string.Join(", ", SplitKbs(item.Name)),
            Category = category,
            Source = item.Source,
            Status = failed ? "Failed" : completed ? "Successful" : item.State,
            ErrorCode = error,
            StatusNote = string.IsNullOrWhiteSpace(item.Tip) ? "install-outcome" : item.Tip,
            Date = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            UpdateId = item.UpdateId,
            SafeDefault = false
        };
    }

    private void SetInstallOutcome(int completed, int failed, IReadOnlyList<InstallationQueueItem>? queue = null)
    {
        _installOutcomeSuccess = completed;
        _installOutcomeFailures = failed;
        _installOutcomeFailureEntries.Clear();
        _installOutcomeSuccessEntries.Clear();
        if (queue is not null)
        {
            foreach (var item in queue)
            {
                if (item.State.StartsWith("Failed", StringComparison.OrdinalIgnoreCase)
                    || item.State.StartsWith("Feilet", StringComparison.OrdinalIgnoreCase))
                    _installOutcomeFailureEntries.Add(ToInstallOutcomeEntry(item));
                else if (InstallationManagerWindow.IsCompletedState(item.State))
                    _installOutcomeSuccessEntries.Add(ToInstallOutcomeEntry(item));
            }
            // Persist Completed/Failed into Historikk's archive (WinGet never appears in WUA history).
            try { HistoryArchive.RecordInstallationManagerQueue(queue); }
            catch (Exception ex) { ActivityLog.TryWrite("InstallationManager", "HistoryRecordFailed", ex.Message); }
        }
        _installOutcomeBlinkOn = true;
        if (!_installOutcomeBlinkTimer.IsEnabled)
            _installOutcomeBlinkTimer.Start();
        RefreshHealthSummary();
    }

    private void ClearInstallOutcomeHighlight()
    {
        if (_installOutcomeSuccess is null && _installOutcomeFailures is null
            && _installOutcomeFailureEntries.Count == 0 && _installOutcomeSuccessEntries.Count == 0)
            return;
        _installOutcomeBlinkTimer.Stop();
        _installOutcomeSuccess = null;
        _installOutcomeFailures = null;
        _installOutcomeFailureEntries.Clear();
        _installOutcomeSuccessEntries.Clear();
        _installOutcomeBlinkOn = false;
        RefreshHealthSummary();
    }

    private void InstallOutcomeBlinkTimer_Tick(object? sender, EventArgs e)
    {
        if (_installOutcomeSuccess is null && _installOutcomeFailures is null)
        {
            _installOutcomeBlinkTimer.Stop();
            return;
        }
        _installOutcomeBlinkOn = !_installOutcomeBlinkOn;
        RefreshHealthSummary();
    }

    private void ReplacePendingSnapshot(IEnumerable<UpdateEntry> items)
    {
        var applicable = UpdateCompatibility.KeepApplicable(
            items.ToList(), UpdateCompatibility.Current(), _schedule.Language == "no", logRejections: true);
        _pendingSnapshot.Clear();
        foreach (var item in applicable.Updates) _pendingSnapshot.Add(item);
        _pendingSnapshotAt = _pendingSnapshot.Count == 0 ? null : DateTime.Now;
        // Every caller passes the result of a finished Windows Update search.
        UpdateExpress.Services.Security.WindowsUpdateSearchMemory.Record(_pendingSnapshot, DateTimeOffset.Now);
        RefreshFeatureUpdateButton();
        try { RefreshUpdateHealthUi(); } catch { /* health panel is optional until the window is ready */ }
    }

    /// <summary>
    /// After install: keep the last search results, minus rows that completed successfully.
    /// Failed / cancelled / not-verified rows stay listed.
    /// </summary>
    private void PruneSuccessfullyInstalledFromPending(
        IReadOnlyList<UpdateEntry> software,
        IReadOnlyList<UpdateEntry> drivers,
        IReadOnlyList<InstallationQueueItem> queue)
    {
        if (queue.Count == 0 || (software.Count == 0 && drivers.Count == 0)) return;
        try { _ = RefreshUpdateHealthAsync(force: true); } catch { /* the next scheduled check still runs */ }
        var removeIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var removeTitles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < software.Count; i++)
        {
            if (i >= queue.Count || !InstallationManagerWindow.IsCompletedState(queue[i].State)) continue;
            if (!string.IsNullOrWhiteSpace(software[i].UpdateId))
                removeIds.Add(software[i].UpdateId);
            else if (!string.IsNullOrWhiteSpace(software[i].Title))
                removeTitles.Add(software[i].Title.Trim());
        }
        for (int i = 0; i < drivers.Count; i++)
        {
            int qi = software.Count + i;
            if (qi >= queue.Count || !InstallationManagerWindow.IsCompletedState(queue[qi].State)) continue;
            if (!string.IsNullOrWhiteSpace(drivers[i].UpdateId))
                removeIds.Add(drivers[i].UpdateId);
            else if (!string.IsNullOrWhiteSpace(drivers[i].Title))
                removeTitles.Add(drivers[i].Title.Trim());
        }
        if (removeIds.Count == 0 && removeTitles.Count == 0) return;
        CategoryPromptState.RemoveInstalledFromWindowsQueues(removeIds);

        for (int i = _pendingSnapshot.Count - 1; i >= 0; i--)
        {
            var entry = _pendingSnapshot[i];
            bool byId = !string.IsNullOrWhiteSpace(entry.UpdateId) && removeIds.Contains(entry.UpdateId);
            bool byTitle = !string.IsNullOrWhiteSpace(entry.Title) && removeTitles.Contains(entry.Title.Trim());
            if (byId || byTitle)
            {
                entry.IsSelected = false;
                _pendingSnapshot.RemoveAt(i);
            }
        }
        RefreshFeatureUpdateButton();
    }

    private void RefreshFeatureUpdateButton()
    {
        if (OpenWindowsUpdateButton is null) return;
        bool show = (_activeTab is "software" or "all") && _pendingSnapshot.Any(entry => entry.Source == FeatureUpdateOfferReader.Source);
        OpenWindowsUpdateButton.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    private void IncludeOptionalUpdates_Changed(object sender, RoutedEventArgs e) => RefreshOptionalParityHint();

    private void RefreshOptionalParityHint()
    {
        bool optionalOn = IncludeOptionalUpdates?.IsChecked == true;
        if (OptionalParityInfo is not null)
            OptionalParityInfo.Visibility = optionalOn ? Visibility.Visible : Visibility.Collapsed;
        if (OptionalOpenWindowsUpdateButton is not null)
            OptionalOpenWindowsUpdateButton.Visibility = optionalOn ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OpenWindowsUpdate_Click(object sender, RoutedEventArgs e)
    {
        // Opens Settings only (ms-settings:windowsupdate). No scan/download/install.
        try { FeatureUpdateOfferReader.OpenWindowsUpdate(); }
        catch (Exception ex) { UiPrompt.Show(this, ex.Message, "Windows Update Express", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    /// <summary>
    /// Read History and drop pending rows it already records as successful.
    /// Skips while a scan or install owns the pending list.
    /// </summary>
    private async Task ReconcilePendingFromHistoryAsync()
    {
        if (_busy || _pendingSnapshot.Count == 0 || _pendingSnapshotAt is null) return;
        if (DateTime.Now - _lastReconcileAttempt < TimeSpan.FromSeconds(3)) return;
        if (_healthCheckRunning) return;
        if (Interlocked.CompareExchange(ref _reconcileRunning, 1, 0) != 0) return;
        _lastReconcileAttempt = DateTime.Now;
        try
        {
            var history = await WindowsUpdateReader.RunStaAsync(WindowsUpdateReader.HistoryForDisplay);
            if (_busy || _pendingSnapshotAt is null) return;
            _historySnapshot = history;
            // Push Historikk Defender success into the header immediately (before Mp poll).
            bool defenderMoved = SyncDefenderHeaderFromHistory();
            HidePendingAlreadyInHistory(history);
            RefreshResultsHeading();
            // This runs every few seconds: start PowerShell only when Historikk shows a new Defender install.
            if (defenderMoved) await RefreshDefenderAsync(quiet: true);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("Pending history reconcile failed: " + ex.Message);
        }
        finally
        {
            Interlocked.Exchange(ref _reconcileRunning, 0);
        }
    }

    private int HidePendingAlreadyInHistory(IReadOnlyList<UpdateEntry> history)
    {
        if (_pendingSnapshotAt is not DateTime taken || history.Count == 0) return 0;
        var installedDefender = TryParseDefenderSignatureVersion(_lastDefender?.SignatureVersion);
        var hide = _pendingSnapshot
            .Where(item => PendingHistoryReconcile.ShouldHide(item, history, taken, installedDefender))
            .ToList();
        if (hide.Count == 0)
        {
            PruneMonitorDefenderOffers(installedDefender);
            return 0;
        }
        foreach (var item in hide) _pendingSnapshot.Remove(item);
        // Entries can hold an older copy of the pending rows. Rebuild it from the snapshot
        // unless History is on screen, so the Windows Updates grid drops the installed item.
        if (!_showingHistory)
        {
            Entries.Clear();
            foreach (var entry in _pendingSnapshot) Entries.Add(entry);
            _entriesView.Refresh();
        }
        PruneMonitorDefenderOffers(installedDefender);
        RefreshHealthSummary();
        UpdateSelectionControls();
        if (StatusText is null) return hide.Count;
        bool norwegian = _schedule.Language == "no";
        StatusText.Text = hide.Count == 1
            ? (Ui("1 update was removed from Windows Updates because History already shows it as successful."))
            : (norwegian
                ? $"{hide.Count} oppdateringer er fjernet fra Windows-oppdateringer fordi de allerede er vellykket i Historikk."
                : $"{hide.Count} updates were removed from Windows Updates because History already shows them as successful.");
        return hide.Count;
    }

    private void PruneMonitorDefenderOffers(Version? installedDefender)
    {
        if (installedDefender is null) return;
        MonitorStatus.PruneInstalledDefender(installedDefender);
        RefreshMonitorPanel();
    }

    private static Version? TryParseDefenderSignatureVersion(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = text.Trim();
        if (text.Count(c => c == '.') == 2) text += ".0";
        return Version.TryParse(text, out var version) ? version : null;
    }

    private static IEnumerable<string> SplitKbs(string? value) =>
        System.Text.RegularExpressions.Regex.Matches(value ?? "", @"KB\d{5,9}", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
            .Select(m => m.Value.ToUpperInvariant()).Distinct();
    private DefenderState? _lastDefender;
    /// <summary>Newest Defender automation run already handled. Null until the first status read sets the baseline.</summary>
    private DateTime? _lastSeenDefenderAutomationRun;
    private bool _defenderAutomationBaselineSet;
    /// <summary>
    /// When the tray last installed signatures while this window was open. Defender stamps the
    /// same install a few seconds earlier, so without this the re-read after the run could move
    /// «Sjekket» back across a minute.
    /// </summary>
    private DateTime? _defenderAutomationInstallAt;
    private DateTime _lastActivationDefenderRead = DateTime.MinValue;
    /// <summary>Counts Defender reads so that only the newest one in flight writes the header.</summary>
    private int _defenderReadSeq;

    private async void DefenderRefresh_Click(object sender, RoutedEventArgs e) { await RefreshDefenderAsync(); await RefreshFirewallAsync(); }

    /// <summary>
    /// Apply Historikk's newest Defender success to the header without waiting for Get-MpComputerStatus.
    /// </summary>
    /// <returns>True when «Sjekket» moved forward.</returns>
    private bool SyncDefenderHeaderFromHistory()
    {
        if (_historySnapshot.Count == 0) return false;
        var fromHistory = PendingHistoryReconcile.LatestDefenderSuccessAt(_historySnapshot);
        if (fromHistory is null) return false;
        return ApplyDefenderShownTime(fromHistory.Value, "Historikk");
    }

    /// <summary>
    /// When the tray's Defender automation has installed new signatures, move «Sjekket» to that
    /// run and quietly re-read Defender. The first call only records the run that was already
    /// there when the window opened: the startup read covers it.
    /// </summary>
    private void FollowDefenderAutomation(CategoryAutomationStatus defender)
    {
        if (!_defenderAutomationBaselineSet)
        {
            _defenderAutomationBaselineSet = true;
            _lastSeenDefenderAutomationRun = defender.LastRun;
            return;
        }
        if (defender.LastRun is not DateTime run) return;
        if (_lastSeenDefenderAutomationRun is DateTime seen && seen >= run) return;
        _lastSeenDefenderAutomationRun = run;
        if (!DefenderHeaderSync.InstalledNewSignatures(defender.LastResult)) return;
        _defenderAutomationInstallAt = run;
        ApplyDefenderShownTime(run, "automation");
        _ = RefreshDefenderAsync(quiet: true);
    }

    /// <summary>
    /// Move «Sjekket» forward on the status already shown. Before the first Defender read there
    /// is no level or label to show next to a time, so nothing is drawn; that read picks up
    /// Historikk itself.
    /// </summary>
    private bool ApplyDefenderShownTime(DateTime when, string source)
    {
        if (_lastDefender is null) return false;
        var updated = DefenderHeaderSync.WithNewerSignatureTime(_lastDefender, when, source);
        if (ReferenceEquals(updated, _lastDefender)) return false;
        _lastDefender = updated;
        ApplyDefenderUi(updated);
        return true;
    }

    /// <summary>
    /// Read Defender status into the header. <paramref name="quiet"/> keeps the current label and
    /// «Sjekket» on screen while reading and when the read fails.
    /// </summary>
    private async System.Threading.Tasks.Task RefreshDefenderAsync(bool quiet = false)
    {
        bool norwegian = _schedule.Language == "no";
        int read = ++_defenderReadSeq;
        if (!quiet)
        {
            DefenderRefreshButton.IsEnabled = false;
            DefenderLabel.Text = Ui("Checking…");
        }
        try
        {
            var status = await UpdateExpress.Services.DefenderStatusReader.ReadAsync();
            // A read started later is still running and will show a newer status than this one.
            if (read != _defenderReadSeq) return;
            if (DefenderHeaderSync.KeepShownStatus(_lastDefender, status, quiet))
            {
                // Redraw: a refresh the user started may have left «Sjekker…» on screen.
                ApplyDefenderUi(_lastDefender!);
                return;
            }
            status = EnrichDefenderWithHistory(status, _historySnapshot);
            if (_defenderAutomationInstallAt is DateTime trayInstall)
                status = DefenderHeaderSync.WithNewerSignatureTime(status, trayInstall, "automation");
            _lastDefender = status;
            ApplyDefenderUi(_lastDefender);
            var installed = TryParseDefenderSignatureVersion(_lastDefender.SignatureVersion);
            if (installed is not null)
            {
                // Drop already-installed Defender lines from Results «Vis» / monitor-status.
                HidePendingCoveredByDefenderSignature(installed);
                PruneMonitorDefenderOffers(installed);
            }
        }
        catch (Exception ex)
        {
            if (!quiet)
            {
                _lastDefender = null;
                DefenderLabel.Text = Ui("Unknown");
                DefenderChecked.Text = ex.Message;
            }
            else
                System.Diagnostics.Debug.WriteLine("Quiet Defender refresh failed: " + ex.Message);
        }
        finally
        {
            if (!quiet) DefenderRefreshButton.IsEnabled = true;
        }
    }

    /// <summary>
    /// Prefer the newer of Mp signature last-updated and Historikk's latest successful KB2267602.
    /// </summary>
    private static DefenderState EnrichDefenderWithHistory(DefenderState status, IReadOnlyList<UpdateEntry> history)
    {
        var fromHistory = PendingHistoryReconcile.LatestDefenderSuccessAt(history);
        return fromHistory is null
            ? status
            : DefenderHeaderSync.WithNewerSignatureTime(status, fromHistory.Value, "Historikk");
    }

    private void HidePendingCoveredByDefenderSignature(Version installed)
    {
        if (_pendingSnapshot.Count == 0) return;
        var hide = _pendingSnapshot
            .Where(item => PendingHistoryReconcile.DefenderInstalledCovers(item, installed))
            .ToList();
        if (hide.Count == 0) return;
        foreach (var item in hide) _pendingSnapshot.Remove(item);
        if (!_showingHistory)
        {
            Entries.Clear();
            foreach (var entry in _pendingSnapshot) Entries.Add(entry);
            _entriesView.Refresh();
        }
        RefreshHealthSummary();
        UpdateSelectionControls();
    }

    private void ApplyDefenderUi(DefenderState status)
    {
        bool norwegian = _schedule.Language == "no";
        DefenderShield.Fill = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(status.Level switch
        {
            "green" => "#107C41", "orange" => "#CA5010", "red" => "#C42B1C", _ => "#8A8A8A"
        }));
        DefenderLabel.Text = LocalizeDefenderLabel(status.Label, norwegian);
        // «Sjekket» is the latest successful definition install / signature update — not the UI poll time.
        var shown = status.SignatureLastUpdated ?? status.CheckedAt;
        DefenderChecked.Text = UiFormat("Checked {0}", shown.ToString("HH:mm"));
        System.Windows.Controls.ToolTipService.SetToolTip(DefenderShield, status.Details);
        System.Windows.Controls.ToolTipService.SetToolTip(DefenderLabel, status.Details);
        System.Windows.Controls.ToolTipService.SetToolTip(DefenderChecked, status.Details);
        if (NavStatusDefenderName is not null)
            System.Windows.Controls.ToolTipService.SetToolTip(NavStatusDefenderName, status.Details);
        if (NavStatusDefenderIcon is not null)
            System.Windows.Controls.ToolTipService.SetToolTip(NavStatusDefenderIcon, status.Details);
    }

    private static string LocalizeDefenderLabel(string label, bool norwegian)
    {
        if (!norwegian) return label;
        return UpdateExpress.Services.AppLanguage.ForLanguage(label, "no");
    }
    private async Task RefreshFirewallAsync()
    {
        var profiles = await FirewallStatusReader.ReadAsync();
        void Lamp(System.Windows.Controls.Border border, System.Windows.Controls.TextBlock text, string name)
        {
            var state = profiles.TryGetValue(name, out var value) ? value : null;
            border.Background = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(state switch { true => "#107C41", false => "#C42B1C", _ => "#8A8A8A" }));
            text.Text = state switch { true => Ui("ON"), false => Ui("OFF"), _ => "?" };
            border.ToolTip = UiFormat("{0} firewall: {1}. This is the configured profile status, not necessarily the currently active network.", Ui(name), text.Text);
        }
        Lamp(PrivateLamp, PrivateLampText, "Private"); Lamp(PublicLamp, PublicLampText, "Public"); Lamp(DomainLamp, DomainLampText, "Domain");
        _lastFirewallProfiles = profiles;
        PaintFirewallNavStatus(profiles);
    }

    private Dictionary<string, bool?>? _lastFirewallProfiles;

    /// <summary>One left-menu firewall icon: red if any profile is off, green if all three are on.</summary>
    private void PaintFirewallNavStatus(IReadOnlyDictionary<string, bool?> profiles)
    {
        if (FirewallStatusIcon is null) return;
        string hex = FirewallNavStatus.ColorHex(profiles);
        FirewallStatusIcon.Fill = new System.Windows.Media.SolidColorBrush(
            (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));
        string tip = FirewallNavTooltip(profiles);
        if (NavStatusFirewallRow is not null)
            NavStatusFirewallRow.ToolTip = tip;
        if (FirewallStatusIconHost is not null)
            FirewallStatusIconHost.ToolTip = tip;
    }

    private string FirewallNavTooltip(IReadOnlyDictionary<string, bool?> profiles)
    {
        string Line(string name)
        {
            bool? state = FirewallNavStatus.Read(profiles, name);
            string text = state switch { true => Ui("ON"), false => Ui("OFF"), _ => "?" };
            return UiFormat("{0} firewall: {1}. This is the configured profile status, not necessarily the currently active network.", Ui(name), text);
        }
        return Line("Private") + "\n" + Line("Public") + "\n" + Line("Domain");
    }
    private readonly DispatcherTimer _reminderTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    /// <summary>True while a ReminderDialog Present callback is queued or modal — prevents stacking.</summary>
    private bool _reminderPresentQueued;
    private (bool IsTest, DateTime Occurrence, bool Norwegian, bool ShowMissed, string ReasonKey, IReadOnlyList<string>? PendingLines)? _pendingReminder;
    private readonly DispatcherTimer _monitorUiTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer _uptimeTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DateTime _bootedAt = DateTime.Now - TimeSpan.FromMilliseconds(Environment.TickCount64);
    private static readonly TimeSpan LongUptimeThreshold = TimeSpan.FromDays(7);
    private DispatcherTimer? _confirmedRebootTimer;
    private bool _windowsRebootPending;
    /// <summary>One session prompt for DownloadPending without installed-version evidence.</summary>
    private bool _oemDownloadPromotePromptShown;
    private readonly DispatcherTimer _installOutcomeBlinkTimer = new() { Interval = TimeSpan.FromMilliseconds(900) };
    private int? _installOutcomeSuccess;
    private int? _installOutcomeFailures;
    private bool _installOutcomeBlinkOn;
    /// <summary>Last Installation Manager failed rows (WinGet/WUA/driver) shown under Failures until the next scan clears the highlight.</summary>
    private readonly List<UpdateEntry> _installOutcomeFailureEntries = new();
    private readonly List<UpdateEntry> _installOutcomeSuccessEntries = new();

    private void RefreshRebootNeededBanner()
    {
        bool needed = RebootPendingReader.IsRebootPending();
        bool becamePending = needed && !_windowsRebootPending;
        _windowsRebootPending = needed;
        bool norwegian = _schedule.Language == "no";
        // Evidence-gated promote only — never Installed solely because reboot is pending.
        if (becamePending)
            PromoteOemDownloads(norwegian, previousBootOnly: false, allowConfirmPrompt: true);
        // After reboot (flags often cleared): evidence-first; one session confirm if still ambiguous.
        PromoteOemDownloads(norwegian, previousBootOnly: true, allowConfirmPrompt: true);
        RefreshLongUptimeHint();
        RefreshPatchConflictBanner();
    }

    /// <summary>
    /// Promote DownloadPending → Installed/Vellykket only with installed-version evidence,
    /// or (once per session, when allowed) explicit user confirmation.
    /// Never auto-mark solely because a download predates boot / reboot-pending (Codex P1).
    /// </summary>
    private void PromoteOemDownloads(bool norwegian, bool previousBootOnly, bool allowConfirmPrompt)
    {
        var pending = previousBootOnly
            ? OemHandledStore.ListDownloadPendingFromPreviousBoot()
            : OemHandledStore.ListDownloadPending(TimeSpan.FromDays(2));
        if (pending.Count == 0) return;

        var evidenced = new List<UpdateEntry>();
        var needsConfirm = new List<UpdateEntry>();
        foreach (var entry in pending)
        {
            if (OemHandledStore.IsHandled(entry)) continue;
            if (OemInstalledVersionFilter.IsOfferSatisfiedByInstalled(entry))
                evidenced.Add(entry);
            else
                needsConfirm.Add(entry);
        }

        string evidenceNote = Ui("OEM package marked: installed version ≥ offer (after download).");
        foreach (var entry in evidenced)
            ConfirmOemInstalled(entry, null, norwegian, evidenceNote);

        if (!allowConfirmPrompt || needsConfirm.Count == 0 || _oemDownloadPromotePromptShown)
            return;
        if (!IsLoaded || !IsVisible) return;

        _oemDownloadPromotePromptShown = true;
        var titles = string.Join("\n", needsConfirm.Select(e => "• " + e.DisplayTitle).Take(8));
        if (needsConfirm.Count > 8)
            titles += norwegian ? $"\n… (+{needsConfirm.Count - 8} til)" : $"\n… (+{needsConfirm.Count - 8} more)";
        var answer = UiPrompt.Show(this,
            norwegian
                ? $"Disse OEM-pakkene er lastet ned, men installasjon er ikke bekreftet via Windows Update Express:\n\n{titles}\n\nJA: merk som Vellykket / skjult (du har installert dem).\nNEI: behold dem tilgjengelige i Drivers."
                : $"These OEM packages were downloaded, but install was not confirmed through Windows Update Express:\n\n{titles}\n\nYES: mark as Successful / hidden (you installed them).\nNO: keep them available in Drivers.",
            Ui("OEM downloads"),
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return;

        string confirmNote = Ui("OEM package marked after user confirmation (download without WaitForExit).");
        foreach (var entry in needsConfirm)
        {
            if (OemHandledStore.IsHandled(entry)) continue;
            ConfirmOemInstalled(entry, null, norwegian, confirmNote);
        }
    }

    private void RefreshPatchConflictBanner()
    {
        if (PatchConflictBanner is null) return;
        try
        {
            var conflict = PatchConflictGuard.Evaluate(_policy);
            bool norwegian = _schedule.Language == "no";
            if (!conflict.ShowBanner)
            {
                PatchConflictBanner.Visibility = Visibility.Collapsed;
                return;
            }

            PatchConflictBanner.Visibility = Visibility.Visible;
            PatchConflictBanner.Text = Ui("⚠  Conflict: N-able PME is active while Update Express automation is on. Click for PME control.");
            PatchConflictBanner.ToolTip = conflict.Summary;
        }
        catch
        {
            PatchConflictBanner.Visibility = Visibility.Collapsed;
        }
    }

    private void PatchConflictBanner_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) =>
        PmeControl_Click(sender, e);

    private void RefreshLongUptimeHint()
    {
        if (LongUptimeHint is null) return;
        var up = DateTime.Now - _bootedAt;
        if (up < TimeSpan.Zero) up = TimeSpan.Zero;
        bool show = up >= LongUptimeThreshold && !_windowsRebootPending;
        LongUptimeHint.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) return;
        bool norwegian = _schedule.Language == "no";
        int days = Math.Max(7, up.Days);
        LongUptimeHint.Text = norwegian
            ? $"PC-en har vært på i {days} dager. En omstart før installasjon anbefales."
            : $"This PC has been running for {days} days. A restart before installing updates is recommended.";
        LongUptimeHint.ToolTip = Ui("This is a recommendation, not a Windows requirement. Click to restart this PC.");
    }

    private void LongUptimeHint_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (LongUptimeHint.Visibility != Visibility.Visible) return;
        ConfirmAndRestart();
    }

    private bool _requiredRestartPromptOpen;

    /// <summary>
    /// Planned restart offers this only while Windows reports a required restart.
    /// Ja waits 30 seconds, then uses the existing RebootCoordinator.RestartNow path.
    /// </summary>
    private void OfferRequiredRestart()
    {
        if (_requiredRestartPromptOpen) return;
        if (!RebootPendingReader.IsRebootPending()) return;
        _requiredRestartPromptOpen = true;
        try
        {
            var answer = AppDialog.Show(this,
                "Restart this PC?",
                "Windows Update Express – Restart",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (answer != MessageBoxResult.Yes) return;
            var wait = new RestartRequiredWaitWindow { Owner = this };
            if (wait.ShowDialog() != true) return;
            RebootCoordinator.RestartNow(
                "status panel",
                AppLanguage.T("Windows Update Express: restart now."),
                userChoice: true);
        }
        finally
        {
            _requiredRestartPromptOpen = false;
        }
    }

    private void ConfirmAndRestart()
    {
        bool norwegian = _schedule.Language == "no";
        var answer = AppDialog.Show(this,
            Ui("Restart this computer now?\n\nSave your work first. Anything you have not saved will be lost."),
            Ui("Restart computer"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes) return;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "shutdown.exe",
                Arguments = "/r /t 0",
                UseShellExecute = false,
                CreateNoWindow = true
            });
        }
        catch (Exception ex)
        {
            UiPrompt.Show(this, ex.Message, Ui("Restart computer"),
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RefreshMonitorPanel()
    {
        var installedDefender = TryParseDefenderSignatureVersion(_lastDefender?.SignatureVersion);
        var status = installedDefender is null
            ? MonitorStatus.Read()
            : MonitorStatus.PruneInstalledDefender(installedDefender) ?? MonitorStatus.Read();
        if (MonitorDetailsText is null || MonitorUpdatesText is null) { RefreshResultsHeading(); return; }
        if (status is null)
        {
            MonitorDetailsText.Text = Ui("Install/start the background agent to see status");
            MonitorUpdatesText.Text = Ui("Updates: —");
            if (AutomationStatusText is not null)
                AutomationStatusText.Text = Ui("Windows automation: —");
            RefreshResultsHeading();
            return;
        }
        var updates = installedDefender is null
            ? status.Updates
            : PendingHistoryReconcile.FilterInstalledDefenderLines(status.Updates, installedDefender);
        MonitorDetailsText.Text = UiFormat("Available: {0}  |  New: {1}", Math.Min(status.Pending, updates.Length), status.New);
        MonitorUpdatesText.Text = updates.Length == 0
            ? (Ui("Updates: none recorded"))
            : (Ui("Updates: ")) + string.Join("; ", updates.Take(3));
        MonitorUpdatesText.ToolTip = updates.Length == 0
            ? (Ui("No recorded updates"))
            : string.Join(Environment.NewLine, updates);
        RefreshResultsHeading();
    }

    /// <summary>
    /// Results expander status panel. Reuses the same monitor, maintenance, schedule, and restart
    /// sources as the previous heading lines. The install window is not moved when a restart
    /// countdown is postponed.
    /// </summary>
    private void RefreshResultsHeading()
    {
        if (ListHeading is null) return;
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(RefreshResultsHeading);
            return;
        }

        ListHeading.Text = Ui("Update & Maintenance Status");
        ListHeading.ToolTip = Ui("Update & Maintenance Status");
        if (ResultsStatusPanel is null) return;

        var status = MonitorStatus.Read();
        UnattendedUntilClearState maintenance;
        bool maintenanceAvailable = true;
        try { maintenance = UnattendedUntilClear.Load(); }
        catch
        {
            maintenance = new UnattendedUntilClearState();
            maintenanceAvailable = false;
        }

        bool pendingFailed = false;
        PendingRebootState? pending = null;
        try
        {
            pending = RebootCoordinator.LoadPending();
            string pendingPath = System.IO.Path.Combine(AutomationStatePaths.Directory, "pending-reboot.json");
            if (pending is null && System.IO.File.Exists(pendingPath))
                pendingFailed = true;
        }
        catch
        {
            pendingFailed = true;
        }

        var policy = _policy;
        var automation = policy?.WindowsAutomation;
        bool countdownVisible = false;
        try
        {
            countdownVisible = System.Windows.Application.Current?.Windows
                .OfType<RebootCountdownWindow>()
                .Any(window => window.IsVisible) == true;
        }
        catch { /* window enumeration is best-effort presentation only */ }

        var rebootIndicators = RebootPendingReader.Read();

        bool recoveredMaintenance = maintenance.Recovered
            || MaintenanceFailureRecovery.RecoveredByHistory(maintenance, _historySnapshot);
        if (recoveredMaintenance && !maintenance.Recovered)
        {
            try { UnattendedUntilClear.MarkLastRunRecovered(maintenance); }
            catch { /* presentation still uses the recovered snapshot if the ledger write fails */ }
        }
        var snap = new ResultsStatusSnapshot
        {
            Now = DateTime.Now,
            BootedAt = _bootedAt,
            LastSuccessfulScan = _lastSuccessfulScan,
            UserScanRunning = _scanButtonSearching,
            MonitorStatusAvailable = status is not null,
            MonitorState = status?.State,
            MonitorLastCompleted = status?.LastCompleted,
            MonitorNextScheduled = status?.NextScheduled ?? default,
            MonitorError = status?.Error,
            MonitorStatusWrittenAt = ReadMonitorStatusWrittenAt(),
            MaintenanceStateAvailable = maintenanceAvailable,
            MaintenanceActive = UnattendedUntilClear.IsRunActive(maintenance),
            MaintenancePhase = maintenance.Phase,
            LastMaintenanceFailed = recoveredMaintenance ? false : UnattendedUntilClear.LastFinishedFailed(maintenance),
            LastMaintenanceCompletedAt = maintenance.CompletedAt,
            MaintenanceMessage = recoveredMaintenance ? null : maintenance.Message,
            MaintenanceFailures = recoveredMaintenance
                ? []
                : (maintenance.Failed ?? [])
                    .Select(item => new MaintenanceFailureRecord { Title = item.Title, Detail = item.Detail })
                    .ToArray(),
            PolicyAvailable = policy is not null,
            WindowsAutomationEnabled = automation?.Enabled == true,
            CriticalOrGeneralEnabled = automation is { Critical.Enabled: true } or { General.Enabled: true },
            InstallDaysMask = policy?.InstallDaysMask ?? 0,
            InstallTime = policy?.InstallTime ?? "",
            NextInstallAt = policy is null
                ? null
                : MaintenanceSetup.NextInstallOccurrence(policy.InstallDaysMask, policy.InstallTime, DateTime.Now),
            PendingRebootReadFailed = pendingFailed,
            PendingRebootPresent = pending is not null,
            PendingRebootCancelled = pending?.Cancelled == true,
            PendingRebootAt = pending?.RestartAt ?? pending?.EarliestRebootAt,
            PendingRebootReason = pending?.Reason,
            PendingRebootSource = pending?.Source,
            WindowsRebootPending = rebootIndicators.Any,
            WindowsUpdateRebootRequired = rebootIndicators.WindowsUpdate,
            ServicingRebootPending = rebootIndicators.Servicing,
            PendingFileRenameOperations = rebootIndicators.FileOperations,
            RecordedRestartCauses = rebootIndicators.Any
                ? RestartRequiredCauses.Collect(
                    DriverRebootHoldStore.ListHeld(),
                    OemHandledStore.ListRebootHolds(),
                    maintenance.Successful,
                    _historySnapshot,
                    _bootedAt)
                : [],
            RestartCountdownVisible = countdownVisible,
            Schedule = _schedule
        };

        var sections = ResultsStatusPresentation.Build(snap, Ui, (key, args) => UiFormat(key, args));
        ResultsStatusPanel.Apply(sections, Ui("Update & Maintenance Status"));
        if (IsLoaded)
            AppTheme.Apply(this);
    }

    /// <summary>
    /// When last maintenance failed because of specific updates, re-read History so a later
    /// successful install of those same updates can clear the failed status.
    /// </summary>
    private async Task RefreshHistoryForFailedMaintenanceAsync(bool force = false)
    {
        UnattendedUntilClearState maintenance;
        try { maintenance = UnattendedUntilClear.Load(); }
        catch { return; }

        if (UnattendedUntilClear.LastFinishedFailed(maintenance) is not true) return;
        if ((maintenance.Failed ?? []).Count == 0) return;
        if (!force && DateTime.Now - _lastMaintenanceHistoryRefresh < TimeSpan.FromSeconds(5)) return;
        if ((!force && _busy) || _healthCheckRunning) return;
        if (Interlocked.CompareExchange(ref _maintenanceHistoryRefreshRunning, 1, 0) != 0) return;

        _lastMaintenanceHistoryRefresh = DateTime.Now;
        try
        {
            var history = await WindowsUpdateReader.RunStaAsync(WindowsUpdateReader.HistoryForDisplay);
            _historySnapshot = history;
            RefreshResultsHeading();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("Failed-maintenance History refresh failed: " + ex.Message);
        }
        finally
        {
            Interlocked.Exchange(ref _maintenanceHistoryRefreshRunning, 0);
        }
    }

    private static DateTime? ReadMonitorStatusWrittenAt()
    {
        try
        {
            string path = System.IO.Path.Combine(InstallationManager.InstallDir, "monitor-status.json");
            return System.IO.File.Exists(path) ? System.IO.File.GetLastWriteTime(path) : null;
        }
        catch
        {
            return null;
        }
    }

    public void ShowProxySettings() => ShowShellPage("proxy");

    private void ShowSettings() => ShowShellPage("settings");

    private readonly ConnectivityMonitor _connectivity = new();
    private void UpdateConnectivity(ConnectivityMonitor.Probe internet, ConnectivityMonitor.Probe update, string proxy)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(() => UpdateConnectivity(internet, update, proxy))); return; }
        bool no = _schedule.Language == "no";
        ConnectivityStatusPanel.PublishConnectivity(internet, update, proxy, _schedule.Language);
        PaintUhpHeader(UpdateExpress.Services.UpdateHealth.UpdateHealthMonitor.Latest, no);
    }
    private MachineIdentityReader.Identity _machineIdentity = new("—", "—", "—", "—", "—");
    private void RefreshUptime()
    {
        var up = DateTime.Now - _bootedAt;
        if (up < TimeSpan.Zero) up = TimeSpan.Zero;
        string text = $"{up.Days:00}:{up.Hours:00}:{up.Minutes:00}:{up.Seconds:00}";
        if (UptimeValue.Text != text)
        {
            UptimeValue.Text = text;
            FitIdentityBox(UptimeValue);
        }
        string when = _bootedAt.ToString("dd.MM.yyyy HH:mm:ss");
        UptimeValue.ToolTip = UiFormat("Last reboot: {0}", when);
        RefreshLongUptimeHint();
    }
    private string UptimeCopyText()
    {
        string when = _bootedAt.ToString("dd.MM.yyyy HH:mm:ss");
        string duration = UptimeValue.Text;
        return UiFormat("{0} (last reboot {1})", duration, when);
    }
    private void ShowMachineIdentity(MachineIdentityReader.Identity identity)
    {
        _machineIdentity = identity;
        MachineManufacturerValue.Text = identity.Manufacturer;
        MachineModelValue.Text = identity.Model;
        MachineProductValue.Text = identity.Product;
        MachineSerialValue.Text = identity.Serial;
        MachineDeviceValue.Text = identity.DeviceName;
        foreach (var box in new System.Windows.Controls.TextBox[] { MachineManufacturerValue, MachineModelValue, MachineProductValue, MachineSerialValue, MachineDeviceValue, UptimeValue })
        {
            box.ToolTip = box.Text;
            FitIdentityBox(box);
        }
        RefreshUptime();
        RefreshManufacturerSupportButton();
        RefreshIdentityQr();
    }
    private static void FitIdentityBox(System.Windows.Controls.TextBox box)
    {
        string text = string.IsNullOrEmpty(box.Text) ? "—" : box.Text;
        double dpi = 1;
        try { dpi = System.Windows.Media.VisualTreeHelper.GetDpi(box).PixelsPerDip; } catch { }
        var formatted = new System.Windows.Media.FormattedText(
            text,
            System.Globalization.CultureInfo.CurrentCulture,
            System.Windows.FlowDirection.LeftToRight,
            new System.Windows.Media.Typeface(box.FontFamily, box.FontStyle, FontWeights.SemiBold, FontStretches.Normal),
            box.FontSize,
            ShellChrome.TextPrimary,
            dpi);
        box.Width = Math.Clamp(formatted.WidthIncludingTrailingWhitespace + 14, 28, 260);
    }
    private async Task LoadMachineIdentityAsync()
    {
        try
        {
            var identity = await Task.Run(MachineIdentityReader.Read);
            ShowMachineIdentity(identity);
        }
        catch { }
        finally
        {
            // Show the identity QR only after the CIM read, so the serial is not the empty ReadFast value.
            _cimIdentityReady = true;
            RefreshIdentityQr();
        }
    }
    private void CopyMachineField_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button) return;
        string value = button.Name switch
        {
            "MachineModelCopy" => _machineIdentity.Model,
            "MachineProductCopy" => _machineIdentity.Product,
            "MachineSerialCopy" => _machineIdentity.Serial,
            "MachineDeviceCopy" => _machineIdentity.DeviceName,
            _ => ""
        };
        if (CopyIdentityText(value)) FlashCopied(button);
    }
    private static bool CopyIdentityText(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text is "…" or "—") return false;
        try
        {
            System.Windows.Clipboard.SetDataObject(text, true);
            return true;
        }
        catch { return false; }
    }
    private void FlashCopied(Button button)
    {
        bool norwegian = _schedule.Language == "no";
        button.ToolTip = Ui("Copied!");
        CopiedToast.Show(button, norwegian);
        var iconTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        iconTimer.Tick += (_, _) =>
        {
            iconTimer.Stop();
            button.ToolTip = Ui("Copy this value");
        };
        iconTimer.Start();
    }
    public MainWindow()
    {
        InitializeComponent();
        Title = ProductVersion.WindowTitle;
        RoundedWindowChrome.Apply(this, cornerRadius: 0, titleBarCenter: HeaderProtectionStatus);
        if (ResultsStatusPanel is not null)
            ResultsStatusPanel.RestartRequiredRequested += (_, _) => OfferRequiredRestart();
        AppTheme.EnsureStarted();
        AppTheme.Apply(this);
        ShellChrome.FitToWorkArea(this);
        // This screen is only 1280 px wide; open at the work-area size so labels stay on screen.
        var area = SystemParameters.WorkArea;
        Left = area.Left;
        Top = area.Top;
        Width = Math.Max(MinWidth, area.Width);
        Height = Math.Max(MinHeight, area.Height);
        if (UpdatesGrid is not null)
            UpdatesGrid.RowHeight = double.NaN;
        if (AppsGrid is not null)
            AppsGrid.RowHeight = double.NaN;
        // Rows leave the pending list as their updates are installed; the Security Overview's
        // count of waiting security updates follows, with the time of the search kept.
        _pendingSnapshot.CollectionChanged += (_, change) =>
        {
            if (change.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Remove && change.OldItems is not null)
                UpdateExpress.Services.Security.WindowsUpdateSearchMemory.Remove(change.OldItems.OfType<UpdateEntry>());
        };
        // Search results stay visible; the row stretches whenever the Updates page is showing.
        ApplyResultsRowLayout();
        RefreshStatusPanelChrome();
        ShowShellPage("updates");
        AppIcon.Apply(this);
        // Tray skips Påminnelse while this Main UI session is open.
        MaintenanceReminderPromptGate.RegisterMainUiSession();
        Closed += (_, _) =>
        {
            MaintenanceReminderPromptGate.UnregisterMainUiSession();
            _internetView?.CancelRunningTest();
            _securityView?.Shutdown();
        };
        ShowMachineIdentity(MachineIdentityReader.ReadFast());
        RefreshOsSupportStatus();
        _appEntries = AppEntries; DataContext = this;
        _entriesView = CollectionViewSource.GetDefaultView(Entries);
        _entriesView.Filter = VisibleInTab;
        UpdatesGrid.ItemsSource = _entriesView;
        SetTab("all");
        _schedule = ReminderSchedule.Load();
        DayChoice.SelectedIndex = _schedule.Weekday == 7 ? 0 : Math.Clamp(_schedule.Weekday, 0, 6) + 1;
        TimeChoice.Text = _schedule.Time;
        ApplyLanguage(); // sets AppSubtitle / Title from language + version
        RefreshOptionalParityHint();
        RemindersEnabled.IsChecked = _schedule.Enabled;
        LoadAutomationPolicyIntoUi();
        BuildInstallDayChips();
        RefreshMaintenanceSummary();
        RefreshScheduleStatus();
        _reminderTimer.Tick += (_, _) => CheckReminder();
        _reminderTimer.Start();
        _monitorUiTimer.Tick += (_, _) =>
        {
            ReloadDisplaySettings();
            RefreshMonitorPanel();
            RefreshAutomationStatusTexts();
            RefreshRebootNeededBanner();
            TrySyncAppsFromWingetCache();
            _ = RefreshHistoryForFailedMaintenanceAsync();
        };
        _monitorUiTimer.Start();
        _uptimeTimer.Tick += (_, _) => RefreshUptime();
        _uptimeTimer.Start();
        RefreshUptime();
        _pendingReconcileTimer.Tick += (_, _) => { _ = ReconcilePendingFromHistoryAsync(); };
        _pendingReconcileTimer.Start();
        Activated += (_, _) =>
        {
            ReloadDisplaySettings();
            TrySyncAppsFromWingetCache();
            bool defenderMoved = SyncDefenderHeaderFromHistory();
            _ = ReconcilePendingFromHistoryAsync();
            // No read and no assessment: an assessment that has grown old in the meantime changes the shield.
            RefreshSecurityShield();
            // Activated also fires before Loaded (which reads Defender itself) and when one of our
            // own dialogs closes; do not start PowerShell each time.
            if (IsLoaded && (defenderMoved || DateTime.Now - _lastActivationDefenderRead >= TimeSpan.FromSeconds(10)))
            {
                _lastActivationDefenderRead = DateTime.Now;
                _ = RefreshDefenderAsync(quiet: true);
            }
        };
        WingetAvailableCache.Changed += () =>
        {
            try { Dispatcher.BeginInvoke(new Action(TrySyncAppsFromWingetCache)); }
            catch { /* window may be closing */ }
        };
        TrySyncAppsFromWingetCache();
        _installOutcomeBlinkTimer.Tick += InstallOutcomeBlinkTimer_Tick;
        RefreshMonitorPanel();
        _ = RefreshHistoryForFailedMaintenanceAsync();
        RefreshAutomationStatusTexts();
        RefreshRebootNeededBanner();
        Loaded += async (_, _) =>
        {
            ApplyLanguage();
            try
            {
                if (FleetPolicy.TryApplyOnStartup())
                {
                    _policy = UpdatePolicy.Load();
                    LoadAutomationPolicyIntoUi();
                }
            }
            catch (Exception ex) { AgentLog.Write("Fleet policy startup apply failed: " + ex.Message); }
            RmmStatusExport.WriteBestEffort("mainwindow-loaded", force: true);
            try { StartUpdateHealth(); }
            catch (Exception ex) { AgentLog.Write("Update health startup failed: " + ex.Message); }
            CheckReminder();
            _ = LoadMachineIdentityAsync();
            _ = LoadWindows11EligibilityAsync();
            _ = LoadSecurityShieldAsync();
            // Read Historikk alongside Defender so «Sjekket» can use the latest Defender success
            // without waiting for a later history load. Whichever finishes last applies both.
            var defenderTask = RefreshDefenderAsync();
            try
            {
                var history = await WindowsUpdateReader.RunStaAsync(WindowsUpdateReader.HistoryForDisplay);
                // A check or install started meanwhile has read a newer history; keep that one.
                if (_historySnapshot.Count == 0) _historySnapshot = history;
                SyncDefenderHeaderFromHistory();
                RefreshResultsHeading();
            }
            catch (Exception ex)
            {
                AgentLog.Write("Startup Historikk read for the Defender header failed: " + ex.Message);
            }
            await defenderTask;
            await RefreshFirewallAsync();
            RefreshRebootNeededBanner();
            // Quiet self-update check when the main window opens (prompt only if newer).
            AppUpdatePrompt.StartCheck(
                automatic: true,
                onUpdateInstallRequested: StartAppSelfUpdateInstall,
                balloon: null);
            MaybeShowSetupWizard();
            if (UpdateUntilCurrent.Load().Active)
            {
                // Defense-in-depth: App elevates before MainWindow, but never resume
                // the cycle from a medium-IL process (would Access Denied and clear Active).
                if (!ElevationHelper.IsElevated)
                {
                    try
                    {
                        ElevationHelper.RestartElevated("--installed");
                        Close();
                    }
                    catch (Exception ex)
                    {
                        AgentLog.WriteInstall("Update-until-current resume needs elevation: " + ex.Message);
                    }
                    return;
                }
                await RunUpdateUntilCurrentAsync();
            }
        };
        _connectivity.Updated += UpdateConnectivity;
        Loaded += (_, _) => _connectivity.Start();
        Closed += (_, _) => _connectivity.Dispose();
    }

    private void StartAppSelfUpdateInstall(AppUpdateCheckResult offer)
    {
        _ = Dispatcher.InvokeAsync(async () =>
        {
            var progressUi = new SelfUpdateProgressWindow { Owner = this };
            progressUi.Show();
            try
            {
                StatusText.Visibility = Visibility.Visible;
                StatusText.Text = Ui("Downloading Update Express update…");
                progressUi.SetStage("Downloading Update Express update…");
                await AppUpdateInstaller.PrepareAndLaunchAsync(offer, stage =>
                {
                    AgentLog.Write("App update (UI): " + stage);
                    try
                    {
                        Dispatcher.BeginInvoke(new Action(() =>
                        {
                            StatusText.Text = stage;
                            progressUi.SetStage(stage);
                        }));
                    }
                    catch { }
                }).ConfigureAwait(true);
                // LaunchSelfUpdate shuts down this process on success.
            }
            catch (Exception ex)
            {
                AgentLog.Write("App update install from main window failed: " + ex);
                AppUpdatePrompt.ReleaseCheckLock();
                try { progressUi.Close(); } catch { }
                StatusText.Text = Ui("Update Express update failed.");
                UiPrompt.Show(this,
                    "Could not install the Windows Update Express update.\n\n" + ex.Message +
                    "\n\nThe installed version was not changed.",
                    "Windows Update Express",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        });
    }
    private string _osSupportDetails = "";
    private string _osSupportReferenceUrl = WindowsSupportReader.ClientReferenceUrl;
    private void RefreshOsSupportStatus()
    {
        var info = WindowsSupportReader.Read();
        _osSupportReferenceUrl = info.ReferenceUrl;
        OsVersionLabel.Text = info.Name;
        if (OsSupportIcon is not null)
        {
            OsSupportIcon.Text = info.Status switch { "supported" => "✔", "expired" => "✖", _ => "⚠" };
            OsSupportIcon.Foreground = new System.Windows.Media.SolidColorBrush(
                (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(
                    info.Status switch { "supported" => "#107C41", "expired" => "#C42B1C", _ => "#CA5010" })!);
            OsSupportIcon.ToolTip = info.Details;
        }
        _osSupportDetails = info.Details;
        OsVersionLabel.ToolTip = info.Details;
        if (OperatingSystemCaption is not null)
            OperatingSystemCaption.ToolTip = info.Details;
        if (OsSupportInfo is not null)
            OsSupportInfo.ToolTip = "Show Windows support details";
    }
    private void OsSupportInfo_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OsSupportInfoDialog(_osSupportDetails, _schedule.Language == "no", _osSupportReferenceUrl) { Owner = this };
        dlg.ShowDialog();
    }

    private const string Windows11AssistantLabel = "Windows 11 Assistant";
    private Windows11Eligibility.Decision? _windows11Decision;
    private bool _windows11AssistantBusy;

    /// <summary>
    /// The button stays hidden until the check, which runs off the UI thread, says this is a
    /// Windows 10 PC that meets every Windows 11 requirement. A check that fails or cannot
    /// decide leaves it hidden.
    /// </summary>
    private async Task LoadWindows11EligibilityAsync()
    {
        try
        {
            var decision = await Task.Run(Windows11Eligibility.Evaluate);
            _windows11Decision = decision;
            AgentLog.Write("Windows 11 Assistant button " + (decision.Eligible ? "shown" : "hidden") + ". " + decision.Summary);
        }
        catch (Exception ex)
        {
            _windows11Decision = null;
            AgentLog.Write("Windows 11 eligibility check failed; the Windows 11 Assistant button stays hidden: " + ex.Message);
        }
        RefreshWindows11AssistantButton();
    }

    private void RefreshWindows11AssistantButton()
    {
        if (Windows11AssistantButton is null || Windows11AssistantTestMark is null) return;
        bool norwegian = _schedule.Language == "no";
        bool test = Windows11Assistant.TestSwitchOn;
        bool show = _shellPage == "updates" && (test || _windows11Decision?.Eligible == true);
        Windows11AssistantButton.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        Windows11AssistantTestMark.Visibility = show && test ? Visibility.Visible : Visibility.Collapsed;
        if (!show) return;

        // Same label in both languages. Tag keeps Translate() from replacing a busy label.
        Windows11AssistantButton.Tag = Windows11AssistantLabel;
        if (!_windows11AssistantBusy) Windows11AssistantButton.Content = Windows11AssistantLabel;
        Windows11AssistantButton.ToolTip = test
            ? (Ui("TEST: the button is shown because of the test switch. A click downloads and checks Microsoft's Installation Assistant but does not start it."))
            : (Ui("This PC meets the Windows 11 requirements. Download and start Microsoft's Windows 11 Installation Assistant."));
        Windows11AssistantTestMark.ToolTip = norwegian
            ? $"Testbryteren {Windows11Assistant.TestSwitchVariable}=1 er satt. Knappen sier ikke noe om denne PC-en kan oppgraderes."
            : $"The test switch {Windows11Assistant.TestSwitchVariable}=1 is set. The button says nothing about whether this PC can be upgraded.";
    }

    private async void Windows11Assistant_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (_windows11AssistantBusy) return;
        bool norwegian = _schedule.Language == "no";
        bool test = Windows11Assistant.TestSwitchOn;
        // The switch may have been the only reason the button was visible.
        if (!test && _windows11Decision?.Eligible != true) { RefreshWindows11AssistantButton(); return; }

        string title = test ? Windows11AssistantLabel + " (TEST)" : Windows11AssistantLabel;
        string question = test
            ? (Ui("TEST MODE\n\nThe button is shown because of the test switch, not because this PC was found ready for Windows 11.\n\nWindows Update Express downloads Microsoft's Windows 11 Installation Assistant from Microsoft and checks that the file is signed by Microsoft. The Assistant is NOT started, and the file is deleted afterwards.\n\nContinue?"))
            : (Ui("Windows Update Express downloads Microsoft's Windows 11 Installation Assistant from Microsoft, checks that the file is signed by Microsoft, and starts it.\n\nThe Assistant is Microsoft's own program. It checks this PC again and asks before it upgrades. The upgrade itself takes a long time and restarts the PC, so save your work and take a backup first.\n\nDownload and start the Assistant now?"));
        if (AppDialog.Show(this, question, title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        _windows11AssistantBusy = true;
        Windows11AssistantButton.IsEnabled = false;
        string mode = test ? "Test" : "Manual";
        ActivityLog.TryWrite("Windows11Assistant", "Started", new { Windows11Assistant.DownloadUrl, Test = test }, mode);
        try
        {
            void Progress(string step) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!_windows11AssistantBusy) return;
                Windows11AssistantButton.Content = step switch
                {
                    "download" => Ui("Downloading…"),
                    "verify" => Ui("Checking…"),
                    _ => Ui("Starting…")
                };
            }));
            var outcome = await Task.Run(() => Windows11Assistant.RunAsync(start: !test, Progress));
            ActivityLog.TryWrite("Windows11Assistant", outcome.Started ? "AssistantStarted" : "VerifiedNotStarted",
                new { outcome.DownloadedFrom, outcome.Bytes, outcome.Signer, outcome.FilePath }, mode);
            if (!outcome.Started)
            {
                AppDialog.Show(this,
                    norwegian
                        ? $"TESTMODUS: assistenten ble ikke startet.\n\nLastet ned fra: {outcome.DownloadedFrom}\nStørrelse: {outcome.Bytes:N0} byte\nSignert av: {outcome.Signer}\n\nFilen er slettet."
                        : $"TEST MODE: the Assistant was not started.\n\nDownloaded from: {outcome.DownloadedFrom}\nSize: {outcome.Bytes:N0} bytes\nSigned by: {outcome.Signer}\n\nThe file has been deleted.",
                    title, MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
        catch (Exception ex)
        {
            ActivityLog.TryWrite("Windows11Assistant", "Failed", new { ex.Message }, mode);
            var open = AppDialog.Show(this,
                (Ui("The Installation Assistant was not started.\n\n"))
                + ex.Message
                + (Ui("\n\nOpen Microsoft's Windows 11 download page in your browser instead?")),
                title, MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (open == MessageBoxResult.Yes)
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = Windows11Assistant.DownloadPageUrl,
                        UseShellExecute = true
                    });
                }
                catch (Exception openEx)
                {
                    AppDialog.Show(this, openEx.Message, title, MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }
        finally
        {
            _windows11AssistantBusy = false;
            Windows11AssistantButton.IsEnabled = true;
            RefreshWindows11AssistantButton();
        }
    }

    private void ProductOverviewInfo_Click(object sender, RoutedEventArgs e) => ShowShellPage("overview");

    private void ShowProductOverview() => ShowShellPage("overview");

    /// <summary>The last finished security assessment this window knows of; null until one is stored or run.</summary>
    private UpdateExpress.Services.Security.SecurityAssessmentSnapshot? _securitySnapshot;

    /// <summary>
    /// Reads the stored assessment for the header shield. Nothing is assessed here: without a
    /// stored result the shield stays grey until the user opens the Security Overview.
    /// </summary>
    private async Task LoadSecurityShieldAsync()
    {
        try
        {
            var stored = await Task.Run(() => UpdateExpress.Services.Security.SecurityAssessmentRunner.LoadStored(
                UpdateExpress.Services.Security.SecurityBaselineV1.Create()));
            // An assessment finished in the meantime is newer than the file was.
            _securitySnapshot ??= stored;
        }
        catch (Exception ex)
        {
            AgentLog.Write("Reading the stored security assessment failed: " + ex.GetType().Name);
        }
        RefreshSecurityShield();
    }

    private void RefreshSecurityShield()
    {
        if (NavSecurityButton is null) return;
        bool norwegian = _schedule.Language == "no";
        var overall = UpdateExpress.Services.Security.SecurityOverallStatus.Evaluate(_securitySnapshot, DateTimeOffset.Now);
        NavSecurityButton.ToolTip =
            UpdateExpress.Services.Security.SecurityOverviewPresentation.ShieldToolTip(overall, norwegian, FormatTime);
        System.Windows.Automation.AutomationProperties.SetName(NavSecurityButton,
            UpdateExpress.Services.Security.SecurityOverviewPresentation.ShieldAccessibleName(overall, norwegian));
    }

    private void SecurityOverviewShield_Click(object sender, RoutedEventArgs e) => ShowShellPage("security");
    private string FormatTime(DateTime time) => _schedule.Format(time);

    /// <summary>Keep appearance chosen in Settings when the main window writes the rest of the schedule.</summary>
    private void SaveSchedule()
    {
        var fresh = ReminderSchedule.Load();
        _schedule.Appearance = string.IsNullOrWhiteSpace(fresh.Appearance) ? "light" : fresh.Appearance;
        _schedule.MachineTag = MachineTag.Normalize(fresh.MachineTag);
        _schedule.Save();
    }

    private void ReloadDisplaySettings()
    {
        var fresh = ReminderSchedule.Load();
        string dateFormat = string.IsNullOrWhiteSpace(fresh.DateFormat) ? "text" : fresh.DateFormat;
        bool appearanceChanged = !string.Equals(fresh.Appearance ?? "light", _schedule.Appearance ?? "light", StringComparison.OrdinalIgnoreCase);
        bool changed = !string.Equals(fresh.Language, _schedule.Language, StringComparison.OrdinalIgnoreCase)
            || fresh.Use24HourClock != _schedule.Use24HourClock
            || !string.Equals(dateFormat, _schedule.DateFormat ?? "text", StringComparison.OrdinalIgnoreCase)
            || appearanceChanged;
        if (!changed) return;
        _schedule.Language = fresh.Language;
        _schedule.Use24HourClock = fresh.Use24HourClock;
        _schedule.DateFormat = dateFormat;
        _schedule.Appearance = string.IsNullOrWhiteSpace(fresh.Appearance) ? "light" : fresh.Appearance;
        _schedule.MachineTag = MachineTag.Normalize(fresh.MachineTag);
        if (appearanceChanged) AppTheme.ApplyAll();
        ApplyLanguage();
        RefreshScheduleStatus();
        // History Date/Time follows Settings date format + 12h/24h clock.
        if (_showingHistory)
            SetTab("history");
    }
    private bool _languageReady;
    private static readonly Dictionary<string, string> Norwegian = UpdateExpress.Services.UiStrings.Norwegian;
    private readonly Dictionary<System.Windows.FrameworkElement, string> _tooltipOriginals = new();
    private readonly Dictionary<System.Windows.Controls.ContentControl, string> _contentOriginals = new();

    private void ApplyLanguage()
    {
        HistoryStatusDisplay.NorwegianUi = _schedule.Language == "no";
        _languageReady = true;
        bool norwegian = _schedule.Language == "no";
        UpdateCompatibility.RefreshPresentation(_pendingSnapshot, norwegian);
        UpdateCompatibility.RefreshPresentation(Entries, norwegian);
        try { RefreshUpdateHealthUi(); } catch { /* health controls are created with the window */ }
        foreach (var app in _appEntries)
            UpdateCompatibility.RefreshApp(app, norwegian);
        var seen = new HashSet<object>();
        void Translate(object? element)
        {
            if (element is null || !seen.Add(element)) return;
            // Hosted tool pages own their labels and live readings. The shell translator
            // would cache placeholders such as "…" and later write them back over the values.
            if (ReferenceEquals(element, ToolPageHost)) return;
            if (element is System.Windows.Controls.ContentControl control && control.Content is string content)
            {
                // ScanButton caption lives on ScanButtonLabel; skip string-Content Tag restore.
                if (!ReferenceEquals(control, ScanButton))
                    ApplyContentControlLanguage(control, norwegian, _schedule.Language, content, _contentOriginals);
            }
            if (element is System.Windows.Controls.MenuItem menu && menu.Header is string menuHeader)
            {
                if (menu.Tag is not string originalHeader) { originalHeader = menuHeader; menu.Tag = originalHeader; }
                menu.Header = UpdateExpress.Services.AppLanguage.ForLanguage(originalHeader, _schedule.Language);
            }
            if (element is System.Windows.Controls.TextBlock block
                && block.Name is not (
                    "DefenderLabel" or "DefenderChecked" or "HealthSummary" or "StatusText" or "ScheduleStatus"
                    or "AppsInfo" or "AppsSelectedCount" or "SelectedCountText" or "AutomationStatusText"
                    or "DefenderAutomationStatus" or "CriticalAutomationStatus" or "GeneralAutomationStatus"
                    or "LongUptimeHint" or "UpdateUntilCurrentStatus"
                    or "UpdateStatusTitle" or "UpdateStatusChecked" or "AppSubtitle" or "ListHeading"
                    or "StatusPanelLastCheckLabel" or "StatusPanelLastCheckPrimary" or "StatusPanelLastCheckSecondary"
                    or "StatusPanelNextCheckLabel" or "StatusPanelNextCheckPrimary" or "StatusPanelNextCheckSecondary"
                    or "StatusPanelLastMaintenanceLabel" or "StatusPanelLastMaintenancePrimary" or "StatusPanelLastMaintenanceSecondary"
                    or "StatusPanelNextInstallLabel" or "StatusPanelNextInstallPrimary" or "StatusPanelNextInstallSecondary"
                    or "StatusPanelLastRestartLabel" or "StatusPanelLastRestartPrimary" or "StatusPanelLastRestartSecondary"
                    or "StatusPanelPlannedRestartLabel" or "StatusPanelPlannedRestartPrimary" or "StatusPanelPlannedRestartSecondary"
                    or "ShellPageTitle" or "ShellPageSubtitle" or "OperatingSystemCaption" or "NavUpdatesLabel" or "NavHealthLabel" or "NavMaintenanceLabel"
                    or "NavCompleteLabel" or "NavToolsHeading" or "NavYourComputerLabel" or "NavThisPcLabel" or "NavSecurityLabel" or "NavInternetTestLabel" or "NavDriveHealthLabel" or "NavSystemCleanerLabel" or "NavFixItLabel"
                    or "NavSettingsLabel" or "NavOverviewLabel" or "NavDebloatLabel"
                    or "NavHomeGroupLabel" or "NavUpdatesGroupLabel" or "NavProtectionGroupLabel" or "NavStorageGroupLabel"
                    or "NavHomeGroupChevron" or "NavUpdatesGroupChevron" or "NavProtectionGroupChevron" or "NavStorageGroupChevron" or "NavToolsGroupChevron"
                    or "MonitorDetailsText"
                    or "MonitorUpdatesText" or "InternetStatusText" or "UpdateServerStatusText"
                    or "InstallProgressLabel"
                    or "WuaStatusText" or "ProxyStatusText" or "HcpStatusText" or "UhpStatusText" or "UhpSummaryText" or "OsVersionLabel" or "OsSupportIcon"
                    or "MaintenanceSummaryText" or "ScanButtonLabel")
                && !string.IsNullOrEmpty(block.Text)
                && !System.Windows.Data.BindingOperations.IsDataBound(block, System.Windows.Controls.TextBlock.TextProperty)
                && !IsGeneratedButtonContentText(block))
            {
                if (block.Tag is not string original) { original = block.Text; block.Tag = original; }
                block.Text = UpdateExpress.Services.AppLanguage.ForLanguage(original, _schedule.Language);
            }
            if (element is System.Windows.FrameworkElement tipHost
                && tipHost.ToolTip is string tip && tip.Length > 0
                && !System.Windows.Data.BindingOperations.IsDataBound(tipHost, System.Windows.FrameworkElement.ToolTipProperty))
            {
                if (!_tooltipOriginals.TryGetValue(tipHost, out var originalTip))
                {
                    originalTip = tip;
                    _tooltipOriginals[tipHost] = originalTip;
                }
                tipHost.ToolTip = UpdateExpress.Services.AppLanguage.ForLanguage(originalTip, _schedule.Language);
            }
            if (element is System.Windows.Controls.DataGrid grid)
                foreach (var column in grid.Columns)
                {
                    if (column.Header is string header)
                    {
                        var english = Norwegian.FirstOrDefault(kv => kv.Value == header).Key ?? header;
                        column.Header = UpdateExpress.Services.AppLanguage.ForLanguage(english, _schedule.Language);
                    }
                }
            // Header is a logical child, and the window tree exists before the visual tree is shown.
            if (element is System.Windows.Controls.HeaderedContentControl headered && headered.Header is not null)
                Translate(headered.Header);
            if (element is System.Windows.Controls.Expander expander && expander.Header is not null
                && expander is not System.Windows.Controls.HeaderedContentControl)
                Translate(expander.Header);
            if (element is System.Windows.DependencyObject logical)
            {
                foreach (object child in System.Windows.LogicalTreeHelper.GetChildren(logical))
                    Translate(child);
            }
            if (element is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D)
            {
                var visual = (System.Windows.DependencyObject)element;
                for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(visual); i++)
                    Translate(System.Windows.Media.VisualTreeHelper.GetChild(visual, i));
            }
        }
        Translate(this);
        // A Button.ContextMenu is in neither the window logical tree nor its visual tree.
        ApplyToolsGearMenuLanguage();
        string copyTip = UpdateExpress.Services.AppLanguage.ForLanguage("Copy this value", _schedule.Language);
        MachineModelCopy.ToolTip = copyTip;
        MachineProductCopy.ToolTip = copyTip;
        MachineSerialCopy.ToolTip = copyTip;
        MachineDeviceCopy.ToolTip = copyTip;
        const string optionalParityEn = "Some optional and preview updates may be available directly in Windows Update without appearing in UpdateExpress.";
        string optionalParityTip = norwegian && Norwegian.TryGetValue(optionalParityEn, out var optionalNo) ? optionalNo : optionalParityEn;
        if (IncludeOptionalUpdates is not null) IncludeOptionalUpdates.ToolTip = optionalParityTip;
        if (OptionalParityInfo is not null) OptionalParityInfo.ToolTip = optionalParityTip;
        const string openWuEn = "Opens Windows Update in Settings (ms-settings:windowsupdate). Does not scan, download, or install.";
        if (OptionalOpenWindowsUpdateButton is not null)
            OptionalOpenWindowsUpdateButton.ToolTip = norwegian && Norwegian.TryGetValue(openWuEn, out var openWuNo) ? openWuNo : openWuEn;
        if (HistoryResetButton is not null)
            HistoryResetButton.ToolTip = Ui("Hide failures, cancelled installs, and fixed rows so History shows only successful updates. Windows' own history is not deleted. A new failure after this will show again.");
        RefreshLongUptimeHint();
        RefreshAppChromeLanguage();
        RefreshSecurityShield();
        RefreshOptionalParityHint();
        RefreshScheduleStatus();
        RefreshUpdateUntilCurrentUi();
        RefreshMonitorPanel(); // also refreshes Results heading times
        RefreshResultsHeading();
        RefreshThisPcButton();
        RefreshManufacturerSupportButton();
        RefreshWindows11AssistantButton();
        RefreshMaintenanceSummary();
        BuildInstallDayChips();
        RefreshAutomationStatusTexts();
        try { RefreshMaintenanceInfoTips(); } catch { /* maintenance icons may not be loaded yet */ }
        if (ProductOverviewInfo is not null)
            ProductOverviewInfo.ToolTip = Ui("About Update Express vs Windows Update");
        if (DefenderRefreshButton is not null)
            DefenderRefreshButton.ToolTip = Ui("Refresh Defender and firewall status");
        if (_lastDefender is not null) ApplyDefenderUi(_lastDefender);
        else if (DefenderChecked is not null && (DefenderChecked.Text == "Not checked" || DefenderChecked.Text == "Ikke sjekket"))
            DefenderChecked.Text = Ui("Not checked");
        if (_lastFirewallProfiles is not null)
            PaintFirewallNavStatus(_lastFirewallProfiles);
        ConnectivityStatusPanel.ApplyLanguageToLive(_schedule.Language);
        RefreshHealthSummary();
        // Translate() restores ScanButton from Tag; keep the busy label while a scan is running.
        if (_scanButtonSearching)
            RefreshScanButtonSearchingBase();
        else
            ResetScanButtonLabel();
        ResetInstallButtonLabel();
        _fixItView?.ApplyLanguage(norwegian);
        _internetView?.ApplyLanguage(norwegian);
        _healthInternetLiveView?.ApplyLanguage(norwegian);
        _driveHealthView?.ApplyLanguage(norwegian);
        _systemCleanerView?.ApplyLanguage(norwegian);
        _debloatView?.ApplyLanguage(norwegian);
        RefreshHostedToolPageLanguage();
        RefreshUpdateStatusPanel();
        StabilizeFilterTabSizes();
        UpdatesGrid.Items.Refresh();
        AppsGrid.Items.Refresh();
    }

    /// <summary>
    /// Translate a ContentControl caption. Clock, interval, and countdown items keep
    /// integer Tags. English originals for those items live in <paramref name="originals"/>,
    /// the same way tooltips keep <c>_tooltipOriginals</c>.
    /// </summary>
    internal static void ApplyContentControlLanguage(
        System.Windows.Controls.ContentControl control,
        bool norwegian,
        string language,
        string? content = null,
        IDictionary<System.Windows.Controls.ContentControl, string>? originals = null)
    {
        content ??= control.Content as string;
        if (control is null || content is null) return;

        string original;
        if (control.Tag is string tagged)
        {
            original = tagged;
        }
        else if (control.Tag is null)
        {
            original = content;
            control.Tag = original;
        }
        else if (originals is not null)
        {
            if (!originals.TryGetValue(control, out original!))
            {
                original = EnglishOriginal(content);
                originals[control] = original;
            }
        }
        else
        {
            original = EnglishOriginal(content);
        }

        var match = Norwegian.Keys.FirstOrDefault(k => original == k || original.EndsWith("  " + k, StringComparison.Ordinal));
        if (match != null)
            control.Content = norwegian ? original.Replace(match, UpdateExpress.Services.AppLanguage.ForLanguage(match, language)) : original;
    }

    private static string EnglishOriginal(string content)
    {
        if (Norwegian.ContainsKey(content)) return content;
        foreach (var pair in Norwegian)
        {
            if (string.Equals(pair.Value, content, StringComparison.Ordinal))
                return pair.Key;
        }
        return content;
    }

    private void RefreshAppChromeLanguage()
    {
        bool norwegian = _schedule.Language == "no";
        if (AppSubtitle is not null)
        {
            AppSubtitle.Text = UpdateExpress.Services.AppLanguage.ForLanguage("Windows Update Management · Background Monitoring", _schedule.Language);
        }
        Title = ProductVersion.WindowTitle;
        RefreshShellPageChrome();
    }
    private void RefreshScheduleStatus()
    {
        bool no = _schedule.Language == "no";
        ScheduleStatus.Text = _schedule.Enabled
            ? (no
                ? $"Påminnelser aktivert. Neste: {FormatTime(_schedule.NextOccurrence(DateTime.Now))}. Vises også fra bakgrunnsagenten når hovedvinduet er lukket."
                : $"Reminders enabled. Next: {FormatTime(_schedule.NextOccurrence(DateTime.Now))}. Also shown from the background agent when the main window is closed.")
            : (Ui("Reminders disabled. You can test notifications without modifying Windows."));
    }
    private void SaveSchedule_Click(object sender, RoutedEventArgs e)
    {
        string timeText = ReadSharedInstallClock();
        if (!MaintenancePresentation.TryParseClock(timeText, out _, out _))
        {
            UiPrompt.Show(this, "Enter time as HH:mm, for example 18:00.", "Invalid time", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        int mask = ReadInstallDaysMaskFromUi();
        if (mask == 0)
        {
            UiPrompt.Show(this, Ui("Select at least one day."), "Windows Update Express", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        _policy = UpdatePolicy.Load();
        MaintenanceSetup.ApplyToPolicy(_policy, mask, timeText);
        _policy.SetupCompleted = true;
        _policy.Save();
        WriteSharedInstallClock(timeText);
        if (TimeChoice is not null) TimeChoice.Text = timeText;
        DayChoice.SelectedIndex = mask == MaintenanceSetup.AllDaysMask ? 0 : MaintenanceSetup.FirstSelectedWeekday(mask) + 1;
        _schedule.Weekday = mask == MaintenanceSetup.AllDaysMask ? 7 : MaintenanceSetup.FirstSelectedWeekday(mask);
        _schedule.Time = timeText;
        _schedule.Enabled = RemindersEnabled.IsChecked == true;
        if (NotifyAvailableUpdates is not null) _schedule.NotifyAvailableUpdates = NotifyAvailableUpdates.IsChecked == true;
        if (NotifyRestartRequired is not null) _schedule.NotifyRestartRequired = NotifyRestartRequired.IsChecked == true;
        if (NotifyKnownIssues is not null) _schedule.NotifyKnownIssues = NotifyKnownIssues.IsChecked == true;
        if (NotifyRemediation is not null) _schedule.NotifyRemediation = NotifyRemediation.IsChecked == true;
        if (NotifyInstallFailures is not null) _schedule.NotifyInstallFailures = NotifyInstallFailures.IsChecked == true;
        if (NotifyAgentFailures is not null) _schedule.NotifyAgentFailures = NotifyAgentFailures.IsChecked == true;
        if (VerboseAgentLogging is not null) _schedule.VerboseInstallLogging = VerboseAgentLogging.IsChecked == true;
        _schedule.LastPromptedOccurrence = null;
        _schedule.ConfirmedOccurrence = null;
        _schedule.SnoozedUntil = null;
        SaveSchedule();
        ReminderSchedule.Log("schedule_saved", $"Mask={mask}; Time={_schedule.Time}; Enabled={_schedule.Enabled}");
        RefreshMaintenanceSummary();
        RefreshScheduleStatus();
    }
    private void TestReminder_Click(object sender, RoutedEventArgs e) => ShowReminder(true, DateTime.Now);
    private void ReminderHistory_Click(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(ReminderSchedule.EventsPath))
        {
            UiPrompt.Show(this, "No notification history yet.", "Notification History"); return;
        }
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("notepad.exe", $"\"{ReminderSchedule.EventsPath}\"") { UseShellExecute = true });
    }
    private void CheckReminder()
    {
        // Tray may have snoozed/confirmed/prompted while Main was closed or while a tray
        // dialog was still open after Main opened — honor schedule.json, not a stale cache.
        SyncReminderPromptStateFromDisk();
        if (!_schedule.Enabled) return;
        // Another process (tray) already owns the live Påminnelse — do not stack a second one.
        if (MaintenanceReminderPromptGate.IsReminderPromptHeldElsewhere()) return;
        var now = DateTime.Now;
        if (_schedule.SnoozedUntil is DateTime snooze && now < snooze) return;
        var todayIndex = ((int)now.DayOfWeek + 6) % 7;
        int mask = MaintenanceSetup.ClampMask(_policy.InstallDaysMask);
        if (mask != 0)
        {
            if (!MaintenanceSetup.HasDay(mask, todayIndex)) return;
        }
        else if (_schedule.Weekday != 7 && todayIndex != _schedule.Weekday) return;
        if (!TimeSpan.TryParseExact(_schedule.Time, @"hh\:mm", System.Globalization.CultureInfo.InvariantCulture, out var at)) return;

        // Already confirmed for today — do not keep prompting.
        if (_schedule.ConfirmedOccurrence is DateTime confirmed && confirmed.Date == now.Date) return;

        var due = now.Date.Add(at);
        var slot = ReminderSchedule.EffectiveReminderSlot(now, at);
        if (slot is null)
        {
            // Past the last :00/:30 before midnight with no confirm → remember for next day's dialog.
            if (now >= due
                && ReminderSchedule.NextHalfHourSlot(now) is null
                && _schedule.ConfirmedOccurrence?.Date != now.Date)
            {
                MarkMissedUnconfirmedDay(now.Date);
            }
            return;
        }

        if (_schedule.LastPromptedOccurrence == slot.Value) return;
        // Only prompt when maintenance is useful: pending updates, Windows reboot pending,
        // or long uptime (same 7-day floor as the Oppetid hint). Skip quietly otherwise so a
        // clean PC is not asked to confirm a restart for no reason.
        if (!TryGetMaintenanceReminderReason(out _))
            return;
        ShowReminder(false, slot.Value);
    }

    /// <summary>
    /// Pull prompt-related fields from schedule.json so tray decisions (snooze / confirm /
    /// LastPrompted) are visible to Main's timer without requiring a display-settings change.
    /// </summary>
    private void SyncReminderPromptStateFromDisk()
    {
        try
        {
            var fresh = ReminderSchedule.Load();
            _schedule.Enabled = fresh.Enabled;
            _schedule.Weekday = fresh.Weekday;
            _schedule.Time = fresh.Time;
            _schedule.LastPromptedOccurrence = fresh.LastPromptedOccurrence;
            _schedule.ConfirmedOccurrence = fresh.ConfirmedOccurrence;
            _schedule.SnoozedUntil = fresh.SnoozedUntil;
            _schedule.MissedUnconfirmedDate = fresh.MissedUnconfirmedDate;
        }
        catch
        {
            /* keep in-memory schedule */
        }
    }

    /// <summary>
    /// Real (non-test) reminders need a concrete reason: updates waiting, reboot pending, or uptime ≥ 7 days.
    /// </summary>
    private bool TryGetMaintenanceReminderReason(out string reasonKey)
    {
        reasonKey = "";
        int pending = CountAvailableUpdates();
        // The tray skips its updates-ready dialogs while this window is open and a Påminnelse
        // is due, so the updates it found must count here even before this window has scanned.
        if (pending > 0 || CategoryPromptState.LoadUpdatesWaitingForUser(DateTime.Now).Count > 0)
        {
            reasonKey = "pending";
            return true;
        }
        if (RebootPendingReader.IsRebootPending())
        {
            reasonKey = "reboot";
            return true;
        }
        var up = DateTime.Now - _bootedAt;
        if (up < TimeSpan.Zero) up = TimeSpan.Zero;
        if (up >= LongUptimeThreshold)
        {
            reasonKey = "uptime";
            return true;
        }
        return false;
    }

    /// <summary>
    /// Compact lines for the reminder dialog (name / KB / version), same sources as Results.
    /// </summary>
    private List<string> BuildPendingReminderLines()
    {
        var lines = new List<string>();
        const int maxLines = 12;

        foreach (var entry in _pendingSnapshot)
        {
            if (lines.Count >= maxLines) break;
            bool include = !string.IsNullOrWhiteSpace(entry.UpdateId)
                || entry.Source == FeatureUpdateOfferReader.Source;
            if (!include) continue;

            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(entry.KB))
                parts.Add(entry.KB.Trim());
            string title = (entry.DisplayTitle ?? "").Trim();
            if (!string.IsNullOrWhiteSpace(title))
                parts.Add(title);
            string version = (entry.UnifiedVersion ?? "").Trim();
            if (!string.IsNullOrWhiteSpace(version) &&
                !title.Contains(version, StringComparison.OrdinalIgnoreCase))
                parts.Add(version);
            if (parts.Count == 0) continue;
            lines.Add("•  " + string.Join("  ·  ", parts));
        }

        foreach (var app in _appEntries)
        {
            if (lines.Count >= maxLines) break;
            string name = (app.DisplayName ?? app.Name ?? "").Trim();
            if (string.IsNullOrWhiteSpace(name)) continue;
            string ver = (app.VersionSummary ?? "").Trim();
            lines.Add(string.IsNullOrWhiteSpace(ver)
                ? "•  " + name
                : "•  " + name + "  ·  " + ver);
        }

        var trayOnly = CategoryPromptState.NotAlreadyListed(
            CategoryPromptState.LoadUpdatesWaitingForUser(DateTime.Now),
            _pendingSnapshot.Select(e => e.UpdateId ?? "").Concat(_appEntries.Select(a => a.Id ?? "")));
        foreach (var item in trayOnly)
        {
            if (lines.Count >= maxLines) break;
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(item.KB)) parts.Add(item.KB.Trim());
            if (!string.IsNullOrWhiteSpace(item.Title)) parts.Add(item.Title.Trim());
            if (parts.Count == 0) continue;
            lines.Add("•  " + string.Join("  ·  ", parts));
        }

        int total = CountAvailableUpdates() + trayOnly.Count;
        if (total > lines.Count)
        {
            bool norwegian = _schedule.Language == "no";
            lines.Add(norwegian
                ? $"… og {total - lines.Count} til (se Søke resultater)."
                : $"… and {total - lines.Count} more (see Search results).");
        }

        return lines;
    }

    private void MarkMissedUnconfirmedDay(DateTime day)
    {
        var date = day.Date;
        if (_schedule.MissedUnconfirmedDate?.Date == date) return;
        _schedule.MissedUnconfirmedDate = date;
        SaveSchedule();
        ReminderSchedule.Log("reminder_deferred_next_day", date.ToString("yyyy-MM-dd"));
    }

    private void ShowReminder(bool isTest, DateTime occurrence)
    {
        bool norwegian = _schedule.Language == "no";
        bool showMissed = !isTest
            && _schedule.MissedUnconfirmedDate is DateTime missed
            && missed.Date < DateTime.Now.Date;

        string reasonKey = "";
        if (!isTest)
            TryGetMaintenanceReminderReason(out reasonKey);

        IReadOnlyList<string>? pendingLines = null;
        if (!isTest && string.Equals(reasonKey, "pending", StringComparison.OrdinalIgnoreCase))
            pendingLines = BuildPendingReminderLines();

        if (!isTest)
        {
            _schedule.LastPromptedOccurrence = occurrence;
            _schedule.SnoozedUntil = null;
            SaveSchedule();
        }

        _pendingReminder = (isTest, occurrence, norwegian, showMissed, reasonKey, pendingLines);

        // One instance only: refresh the open Påminnelse instead of stacking another window
        // (CheckReminder keeps firing inside ShowDialog's nested dispatcher loop / BeginInvoke queue).
        if (ReminderDialog.IsShowing && ReminderDialog.Current is ReminderDialog open)
        {
            open.ApplyContent(isTest, occurrence, norwegian, showMissed, reasonKey, pendingLines);
            ReminderSchedule.Log(isTest ? "test_reminder_refresh" : "reminder_refresh",
                occurrence.ToString("o") + (string.IsNullOrEmpty(reasonKey) ? "" : "|" + reasonKey));
            return;
        }

        if (_reminderPresentQueued)
            return;

        _reminderPresentQueued = true;

        // Defer until ApplicationIdle so a reminder that fires during lock/sleep/display
        // wake does not open a blank white WPF frame over a half-ready desktop.
        void Present()
        {
            try
            {
                var args = _pendingReminder
                    ?? (isTest, occurrence, norwegian, showMissed, reasonKey, pendingLines);

                if (ReminderDialog.IsShowing && ReminderDialog.Current is ReminderDialog existing)
                {
                    existing.ApplyContent(
                        args.IsTest, args.Occurrence, args.Norwegian, args.ShowMissed,
                        args.ReasonKey, args.PendingLines);
                    ReminderSchedule.Log(args.IsTest ? "test_reminder_refresh" : "reminder_refresh",
                        args.Occurrence.ToString("o") + (string.IsNullOrEmpty(args.ReasonKey) ? "" : "|" + args.ReasonKey));
                    return;
                }

                if (WindowState == WindowState.Minimized)
                    WindowState = WindowState.Normal;
                if (IsLoaded) Activate();

                // Tray may still own an open Påminnelse in another process.
                if (!MaintenanceReminderPromptGate.TryEnterReminderPrompt())
                {
                    ReminderSchedule.Log(
                        args.IsTest ? "test_reminder_skipped_tray_owns" : "reminder_skipped_tray_owns",
                        args.Occurrence.ToString("o"));
                    return;
                }

                try
                {
                    bool ownerOk = IsLoaded && IsVisible && WindowState != WindowState.Minimized;
                    var dialog = new ReminderDialog(
                        args.IsTest, args.Occurrence, args.Norwegian, args.ShowMissed,
                        args.ReasonKey, args.PendingLines)
                    {
                        Owner = ownerOk ? this : null,
                        WindowStartupLocation = ownerOk
                            ? WindowStartupLocation.CenterOwner
                            : WindowStartupLocation.CenterScreen
                    };
                    dialog.ShowDialog();
                    // Use dialog mode/occurrence after possible ApplyContent refresh (test↔real).
                    bool decidedIsTest = dialog.IsTest;
                    var decidedOccurrence = dialog.Occurrence;
                    string reasonForLog = "";
                    if (!decidedIsTest)
                    {
                        string key = args.ReasonKey;
                        if (_pendingReminder is { } latest && !latest.IsTest)
                            key = latest.ReasonKey;
                        if (!string.IsNullOrEmpty(key))
                            reasonForLog = "|" + key;
                    }

                    ReminderSchedule.Log(
                        decidedIsTest ? "test_reminder" : "reminder",
                        dialog.Decision + reasonForLog);
                    if (!decidedIsTest)
                    {
                        if (dialog.ShowMissedPreviousDay)
                            _schedule.MissedUnconfirmedDate = null;

                        if (dialog.Decision == "confirmed")
                        {
                            _schedule.ConfirmedOccurrence = decidedOccurrence;
                            _schedule.SnoozedUntil = null;
                            ScheduleConfirmedReboot(decidedOccurrence);
                        }
                        else if (dialog.Decision == "snoozed")
                        {
                            _schedule.SnoozedUntil = DateTime.Now.AddMinutes(30);
                        }
                        else
                        {
                            // Lukk / AFK auto-close (30 min): soft dismiss — roll forward; never confirm restart.
                            var next = ReminderSchedule.NextHalfHourSlot(DateTime.Now);
                            if (next is DateTime rolled)
                            {
                                _schedule.SnoozedUntil = rolled;
                                ReminderSchedule.Log("reminder_rolled", rolled.ToString("o"));
                            }
                            else
                            {
                                MarkMissedUnconfirmedDay(decidedOccurrence.Date);
                            }
                        }
                        SaveSchedule();
                    }
                    RefreshScheduleStatus();
                }
                finally
                {
                    MaintenanceReminderPromptGate.ReleaseReminderPrompt();
                }
            }
            catch (Exception ex)
            {
                ReminderSchedule.Log(isTest ? "test_reminder_error" : "reminder_error", ex.Message);
            }
            finally
            {
                _reminderPresentQueued = false;
            }
        }

        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, Present);
    }

    /// <summary>
    /// After the user confirms the reminder, persist a pending reboot so tray/service
    /// can fire it even if MainWindow is closed. UI timer is a fast path while open.
    /// </summary>
    private void ScheduleConfirmedReboot(DateTime occurrence)
    {
        bool norwegian = _schedule.Language == "no";
        _confirmedRebootTimer?.Stop();
        _confirmedRebootTimer = null;

        int countdown = Math.Clamp(_policy.WindowsAutomation.AutoReboot.CountdownSeconds, 60, 3600);
        var when = occurrence <= DateTime.Now ? DateTime.Now : occurrence;
        var delay = when - DateTime.Now;
        string reason = Ui("Confirmed maintenance reminder.");
        string comment = Ui("Windows Update Express: restart after confirmed maintenance reminder. Save your work.");

        // Persist for tray agent / Windows service (survives closing MainWindow).
        RebootCoordinator.SchedulePending("reminder", when, reason);
        ReminderSchedule.Log("confirmed_reboot_armed", when.ToString("o"));

        if (delay <= TimeSpan.FromSeconds(5))
        {
            StatusText.Text = norwegian
                ? $"Omstart planlagt — Windows starter på nytt om {countdown} sekunder."
                : $"Restart scheduled — Windows will restart in {countdown} seconds.";
            RebootCoordinator.ClearPending();
            RebootCoordinator.StartCountdownReboot("reminder", countdown, comment);
            return;
        }

        StatusText.Text = norwegian
            ? $"Omstart bekreftet for {_schedule.Format(when)}. PC-en starter på nytt da (også hvis vinduet lukkes)."
            : $"Restart confirmed for {_schedule.Format(when)}. This PC will restart then (even if you close this window).";

        _confirmedRebootTimer = new DispatcherTimer { Interval = delay };
        _confirmedRebootTimer.Tick += (_, _) =>
        {
            _confirmedRebootTimer?.Stop();
            _confirmedRebootTimer = null;
            // Show the countdown notice; without it the user sees only the Windows sign-out notice.
            RebootCoordinator.RunDueJob(allowUiPrompt: true);
        };
        _confirmedRebootTimer.Start();
    }
    private void ResetInstallButtonLabel()
    {
        const string english = "↓  Install Selected Updates";
        // ApplyLanguage stores the first text it sees in Tag. A "Please wait…" label
        // captured there would be restored on the next language pass.
        if (InstallButton.Tag is not string tag || tag.Contains("Please wait", StringComparison.Ordinal))
            InstallButton.Tag = english;
        InstallButton.Content = UpdateExpress.Services.AppLanguage.ForLanguage(english, _schedule.Language);
    }

    private void ResetScanButtonLabel()
    {
        StopScanButtonSearchingChrome();
        _scanButtonSearching = false;
        const string english = "Check for updates";
        // ApplyLanguage stores the first text it sees in Tag. A busy "Searching" /
        // "Søker" label captured there would be restored on the next language pass.
        if (ScanButton.Tag is not string tag
            || tag.Contains("Searching", StringComparison.Ordinal)
            || tag.Contains("Søker", StringComparison.Ordinal)
            || tag.Contains("⌕", StringComparison.Ordinal))
            ScanButton.Tag = english;
        SetScanButtonLabel(UpdateExpress.Services.AppLanguage.ForLanguage(english, _schedule.Language));
        ScanButtonChrome.UnlockWidth(ScanButton);
    }

    /// <summary>
    /// Paint ScanButton via the named TextBlock. Do not assign string Content: ContentPresenter
    /// then generates a TextBlock whose Text ApplyLanguage can pin locally, so the button keeps
    /// showing the idle caption while Content already says Søker.
    /// </summary>
    private void SetScanButtonLabel(string text)
    {
        if (ScanButton is null) return;
        if (ScanButtonLabel is not null)
            ScanButtonLabel.Text = text;
        System.Windows.Automation.AutomationProperties.SetName(ScanButton, text);
    }

    /// <summary>
    /// ContentPresenter / AccessText children are generated from Button.Content. Writing
    /// TextBlock.Text there replaces the Content binding (TemplateBinding is not IsDataBound).
    /// </summary>
    private static bool IsGeneratedButtonContentText(System.Windows.Controls.TextBlock block)
    {
        for (System.Windows.DependencyObject? parent = System.Windows.Media.VisualTreeHelper.GetParent(block);
             parent is not null;
             parent = System.Windows.Media.VisualTreeHelper.GetParent(parent))
        {
            if (parent is System.Windows.Controls.ContentPresenter
                || parent is System.Windows.Controls.AccessText)
                return true;
            if (parent is System.Windows.Controls.Button)
                return string.IsNullOrEmpty(block.Name);
        }
        return false;
    }

    private void SetScanButtonSearching()
    {
        _scanButtonSearching = true;
        // Keep Tag on the idle English key so ApplyLanguage does not learn a busy label.
        const string english = "Check for updates";
        if (ScanButton.Tag is not string tag
            || tag.Contains("Searching", StringComparison.Ordinal)
            || tag.Contains("Søker", StringComparison.Ordinal)
            || tag.Contains("⌕", StringComparison.Ordinal))
            ScanButton.Tag = english;
        ScanButtonChrome.SetSearching(ScanButton, true);
        RefreshScanButtonSearchingBase();
        ScanButtonChrome.LockWidth(ScanButton);
    }

    private void RefreshScanButtonSearchingBase()
    {
        if (ScanButton is null) return;
        SetScanButtonLabel(Ui("Searching"));
        if (_scanButtonSearching)
            ScanButtonChrome.LockWidth(ScanButton);
    }

    private void StopScanButtonSearchingChrome()
    {
        if (ScanButton is null) return;
        ScanButtonChrome.SetSearching(ScanButton, false);
        ScanButtonChrome.StopPulse(ScanButton);
    }

    private async Task LoadAsync(Func<List<UpdateEntry>> operation)
    {
        if (_busy) return;
        _busy = true;
        InstallButton.Content = "Please wait…";
        ScanButton.IsEnabled = InstallButton.IsEnabled = false;
        SetHistoryActionsEnabled(false);
        RefreshHistoryUninstallButton();
        UpdateSelectionControls();
        StatusText.Text = Ui("Loading installation history…");
        try
        {
            var result = await WindowsUpdateReader.RunStaAsync(operation);
            _historySnapshot = result;
            RefreshHealthSummary();
            SetTab("history");
            StatusText.Text = UiFormat("History loaded: {0} entries. Pending updates remain separate.", result.Count);
            if (!string.IsNullOrWhiteSpace(WindowsUpdateReader.HistoryReadNote))
                StatusText.Text += " " + WindowsUpdateReader.HistoryReadNote;
            SyncDefenderHeaderFromHistory();
            HidePendingAlreadyInHistory(result);
            RefreshResultsHeading();
            // Historikk may show a newer Defender install than the last header poll.
            await RefreshDefenderAsync(quiet: true);
        }
        catch (Exception ex)
        {
            StatusText.Text = Ui("History load failed. See error details.");
            UiPrompt.Show(this, ex.Message, "Windows Update history error", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _busy = false;
            ScanButton.IsEnabled = true;
            SetHistoryActionsEnabled(true);
            ResetInstallButtonLabel();
            UpdateSelectionControls();
            RefreshHistoryUninstallButton();
        }
    }
    private async void Scan_Click(object sender, RoutedEventArgs e)
    {
        // Always run the search on Oppdateringer (button is Updates-only; keep navigation as a safety net).
        if (_shellPage != "updates")
            ShowShellPage("updates");
        if (_busy) return;
        ClearInstallOutcomeHighlight();
        _applicationScanVisibleNotice = null;
        _lastApplicationScanPersisted = true;
        _busy = true;
        ScanButton.IsEnabled = AppsScanButton.IsEnabled = false;
        SetHistoryActionsEnabled(false);
        UpdateSelectionControls(); UpdateAppSelection();
        SetScanButtonSearching();
        RefreshResultsHeading();
        try
        {
            // Capture WPF checkbox state on the UI thread BEFORE passing work to the STA worker.
            // Accessing IncludeOptionalUpdates from the worker throws InvalidOperationException.
            bool includeOptional = IncludeOptionalUpdates.IsChecked == true;
            bool allDrivers = ShowAllDrivers.IsChecked == true;
            bool oemDrivers = ShowOemDrivers.IsChecked == true;
            var windows = await WindowsUpdateReader.RunStaAsync(() => WindowsUpdateReader.AdvancedPending(includeOptional, allDrivers));
            ReconcileWindowsPromptsWithScan(windows);
            int oemCount = 0;
            if (oemDrivers)
            {
                try
                {
                    // Evidence-first before catalog merge; one session confirm if still ambiguous.
                    PromoteOemDownloads(_schedule.Language == "no", previousBootOnly: true, allowConfirmPrompt: true);
                    var identity = _machineIdentity;
                    if (IsMissingIdentity(identity.Manufacturer) || IsMissingIdentity(identity.Product) && IsMissingIdentity(identity.Model))
                        identity = await Task.Run(MachineIdentityReader.Read).ConfigureAwait(true);
                    var oem = await OemDriverSearch.SearchAsync(
                        identity,
                        msg => Dispatcher.Invoke(() =>
                        {
                            if (StatusText is not null) StatusText.Text = msg;
                        })).ConfigureAwait(true);
                    oemCount = oem.Count;
                    if (oemCount > 0)
                    {
                        // Keep WUA rows first, then OEM with Critical already grouped at the top of that block.
                        var merged = new List<UpdateEntry>(windows.Count + oem.Count);
                        merged.AddRange(windows);
                        merged.AddRange(oem);
                        windows = merged;
                    }
                }
                catch (Exception ex)
                {
                    ActivityLog.TryWrite("OemDriverSearch", "Failed", new { Exception = ex.ToString() });
                    StatusText.Text = (Ui("OEM driver search failed: ")) + ex.Message;
                }
            }
            ReplacePendingSnapshot(windows);
            _lastSuccessfulScan = DateTime.Now;
            // Keep the user's current results tab (All is the startup default).
            SetTab(_activeTab);
            SyncResultsExpandedForPending(windows.Count);
            int driverCount = windows.Count(e => e.Category == "Driver / firmware");
            int wuaDriverCount = windows.Count(e => e.Category == "Driver / firmware" && !e.OpensExternalUrl);
            try
            {
                ScanProgressText.Visibility = Visibility.Visible;
                var apps = await ScanApplicationsWithProgressAsync();
                bool appsPersisted = TryPersistApplicationScanResult(apps);
                ApplyApplicationScanVisibleNotice(apps, appsPersisted);
                if (appsPersisted)
                {
                    StatusText.Text = FormatApplicationScanStatus(
                        apps,
                        oemCount > 0
                            ? UiFormat("Windows: {0}, drivers: {1} WUA + {2} OEM, applications: {3}.", windows.Count - driverCount, wuaDriverCount, oemCount, apps.Updates.Count)
                            : UiFormat("Windows: {0}, drivers: {1}, applications: {2}.", windows.Count - driverCount, driverCount, apps.Updates.Count));
                }
                else
                {
                    StatusText.Text = UiFormat("Windows scan complete; application inventory incomplete (previous application results kept). {0}",
                        ApplicationUpdateScanner.PrimaryWingetFailureNote(apps) ?? "");
                }
            }
            catch (Exception ex)
            {
                ScanProgressText.Visibility = Visibility.Collapsed;
                StatusText.Text = UiFormat("Windows scan complete; application sources failed: {0}", ex.Message);
            }
            RefreshHealthSummary();
            RefreshUpdateStatusPanel();
            await RefreshHistoryForFailedMaintenanceAsync(force: true);
            RefreshResultsHeading();
            SyncResultsExpandedForPending(CountAvailableUpdates());
        }
        catch (Exception ex)
        {
            ActivityLog.TryWrite("UpdateScan", "Failed", new { Exception = ex.ToString() });
            UiPrompt.Show(this, "The update search could not be completed. You can try again.", "Update scan error", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _busy = false;
            ScanButton.IsEnabled = AppsScanButton.IsEnabled = true;
            SetHistoryActionsEnabled(true);
            ResetScanButtonLabel();
            UpdateSelectionControls(); UpdateAppSelection();
            RefreshResultsHeading();
            RefreshHistoryUninstallButton();
        }
    }
    private async void WindowsUpdateFix_Click(object sender, RoutedEventArgs e) => await RunWindowsUpdateFixAsync();

    internal bool ScheduleLanguageIsNorwegian() =>
        string.Equals(_schedule.Language, "no", StringComparison.OrdinalIgnoreCase);

    private void SetHistoryActionsEnabled(bool enabled)
    {
        _historyActionsEnabled = enabled;
        if (_fixItView?.HistoryButton is { } history)
            history.IsEnabled = enabled;
    }

    private void RefreshHistoryUninstallButton()
    {
        if (HistoryUninstallButton is null) return;
        HistoryUninstallButton.Visibility = _showingHistory ? Visibility.Visible : Visibility.Collapsed;
        HistoryUninstallButton.IsEnabled = HistoryUninstall.ButtonEnabled(_showingHistory, _busy);
    }

    private void SetFixItHealthEnabled(bool enabled)
    {
        if (_fixItView?.HealthButton is { } health)
            health.IsEnabled = enabled;
    }

    private void SetFixItDiagnosticsBusy(bool busy)
    {
        if (_fixItView?.DiagnosticsButton is not { } diagnostics) return;
        diagnostics.IsEnabled = !busy;
        if (busy)
            diagnostics.Content = "Please wait…";
        else
            diagnostics.Content = Ui("⚙  Diagnostics");
    }

    internal void FixItWindowsUpdateFix() => _ = RunWindowsUpdateFixAsync();
    internal void FixItProblemPcPipeline() => _ = RunProblemPcPipelineAsync();
    internal void FixItWuaDeepCheck() => RunWuaDeepCheck();
    internal void FixItHistory()
    {
        // History lives on Oppdateringer. The hosted Fix it page replaces that pane, so open it first.
        ShowShellPage("updates");
        if (_busy)
        {
            // A scan already owns the load. Show the history tab with whatever is already there.
            SetTab("history");
            return;
        }
        _ = LoadAsync(WindowsUpdateReader.HistoryForDisplay);
    }
    internal void FixItExportCsv() => Export_Click(_fixItView ?? (object)this, new RoutedEventArgs());
    internal void FixItErrorReport() => RunErrorReport();
    internal void FixItWuaStatusReport() => RunWuaStatusReport();
    internal void FixItDiagnostics() => _ = RunDiagnosticsAsync();
    internal void FixItHealth() => _ = RunHealthCheckAsync();

    private async Task RunWindowsUpdateFixAsync()
    {
        if (_busy) return;
        var dlg = new WindowsUpdateFixDialog(null, null, IncludeOptionalUpdates.IsChecked == true, ShowAllDrivers.IsChecked == true) { Owner = this };
        dlg.ShowDialog();
        if (dlg.FixCompleted)
            await ReloadAfterWindowsUpdateFixAsync(dlg.ReplacedUpdateCache, dlg.ScanCompleted);
    }

    private async Task RunProblemPcPipelineAsync()
    {
        if (_busy) return;
        bool norwegian = _schedule.Language == "no";
        var confirm = AppDialog.Show(
            this,
            Ui("The Problem PC pipeline runs a deep check, then Medium/Deep Windows Update fix when needed, and finally retries the search.\n\nThis can take a long time and requires administrator. Continue?"),
            Ui("Problem PC pipeline"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes) return;

        if (!ElevationHelper.IsElevated)
        {
            var elevate = AppDialog.Show(
                this,
                Ui("Administrator privileges are required. Restart Windows Update Express as administrator?"),
                Ui("Problem PC pipeline"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (elevate != MessageBoxResult.Yes) return;
            try
            {
                ElevationHelper.RestartElevated("--installed");
                Application.Current.Shutdown();
            }
            catch (Exception ex)
            {
                UiPrompt.Show(this, ex.Message,
                    Ui("Problem PC pipeline"),
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            return;
        }

        _busy = true;
        ScanButton.IsEnabled = false;
        StatusText.Visibility = Visibility.Visible;
        StatusText.Text = Ui("Problem PC pipeline running…");
        try
        {
            var progress = new Progress<string>(msg =>
            {
                try { StatusText.Text = msg; } catch { /* closing */ }
            });
            var report = await ProblemPcRepair.RunAsync(
                progress,
                IncludeOptionalUpdates.IsChecked == true,
                ShowAllDrivers.IsChecked == true).ConfigureAwait(true);

            await ReloadAfterWindowsUpdateFixAsync(replacedUpdateCache: report.FixCompleted, scanCompleted: false)
                .ConfigureAwait(true);
            try
            {
                if (File.Exists(ProblemPcRepair.LastTextPath))
                    Process.Start(new ProcessStartInfo(ProblemPcRepair.LastTextPath) { UseShellExecute = true });
            }
            catch { /* ignore */ }

            UiPrompt.Show(
                this,
                norwegian
                    ? $"Ferdig.\n\nDybdesjekk: FAIL={report.DeepCheckFail}, WARN={report.DeepCheckWarn}\nFiks: {report.FixLevel ?? "hoppet over"}\nVentende etter søk: {report.PendingAfter}\n\nRapport: {ProblemPcRepair.LastTextPath}"
                    : $"Finished.\n\nDeep check: FAIL={report.DeepCheckFail}, WARN={report.DeepCheckWarn}\nFix: {report.FixLevel ?? "skipped"}\nPending after search: {report.PendingAfter}\n\nReport: {ProblemPcRepair.LastTextPath}",
                Ui("Problem PC pipeline"),
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            RefreshPatchConflictBanner();
            RmmStatusExport.WriteBestEffort("problem-pc-ui-complete", force: true);
        }
        catch (Exception ex)
        {
            UiPrompt.Show(this, ex.Message,
                Ui("Problem PC pipeline"),
                MessageBoxButton.OK, MessageBoxImage.Error);
            StatusText.Text = Ui("Problem PC pipeline failed.");
        }
        finally
        {
            _busy = false;
            ScanButton.IsEnabled = true;
            UpdateSelectionControls();
        }
    }

    internal async Task ReloadAfterWindowsUpdateFixAsync(bool replacedUpdateCache, bool scanCompleted)
    {
        if (_busy) return;
        _busy = true;
        ScanButton.IsEnabled = false;
        SetHistoryActionsEnabled(false);
        try
        {
            StatusText.Text = Ui("Reloading history after Windows Update fix…");
            if (scanCompleted)
            {
                var stored = HistoryArchive.CopyPendingEntries();
                ReplacePendingSnapshot(stored ?? new List<UpdateEntry>());
                // An empty list that stands for "no stored scan" is not a search that found nothing.
                if (stored is null) UpdateExpress.Services.Security.WindowsUpdateSearchMemory.Forget();
                _lastSuccessfulScan = DateTime.Now;
            }
            else if (replacedUpdateCache)
            {
                _pendingSnapshot.Clear();
                _pendingSnapshotAt = null;
                UpdateExpress.Services.Security.WindowsUpdateSearchMemory.Forget();
                RefreshFeatureUpdateButton();
            }
            var history = await WindowsUpdateReader.RunStaAsync(WindowsUpdateReader.HistoryForDisplay);
            _historySnapshot = history;
            RefreshHealthSummary();
            RefreshResultsHeading();
            SetTab(_activeTab);
            if (scanCompleted)
                SyncResultsExpandedForPending(CountAvailableUpdates());
            int fixedCount = history.Count(entry => entry.IsHistoryFixed);
            StatusText.Text = scanCompleted
                ? $"History kept: {history.Count} events ({fixedCount} marked Fixed). Pending updates were scanned again."
                : replacedUpdateCache
                    ? $"History kept: {history.Count} events ({fixedCount} marked Fixed). The new scan did not finish. Click Check for Updates."
                    : $"History kept: {history.Count} events ({fixedCount} marked Fixed).";
        }
        catch (Exception ex)
        {
            StatusText.Text = Ui("Reload after Windows Update fix failed.");
            UiPrompt.Show(this, ex.Message, "Windows Update Express", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _busy = false;
            ScanButton.IsEnabled = true;
            SetHistoryActionsEnabled(true);
            UpdateSelectionControls();
            RefreshHistoryUninstallButton();
        }
    }

    private void WuaDeepCheck_Click(object sender, RoutedEventArgs e) => RunWuaDeepCheck();

    private void RunWuaDeepCheck()
    {
        if (_busy) return;
        var dlg = new WuaDeepCheckDialog { Owner = this };
        dlg.ShowDialog();
    }

    private void WuaStatusReport_Click(object sender, RoutedEventArgs e) => RunWuaStatusReport();

    private void RunWuaStatusReport()
    {
        var dlg = new WuaStatusReportDialog { Owner = this };
        dlg.ShowDialog();
    }

    private void ErrorReport_Click(object sender, RoutedEventArgs e) => RunErrorReport();

    private void RunErrorReport()
    {
        var dlg = new ErrorReportDialog { Owner = this };
        dlg.ShowDialog();
    }

    private async void Diagnostics_Click(object sender, RoutedEventArgs e) => await RunDiagnosticsAsync();

    private async Task RunDiagnosticsAsync()
    {
        if (_diagnosticsRunning) return;
        _diagnosticsRunning = true;
        SetFixItDiagnosticsBusy(true);
        try
        {
            StatusText.Text = Ui("Collecting diagnostics…");
            var report = await WindowsUpdateReader.RunStaAsync(() => new List<UpdateEntry> { new() { Title = WindowsUpdateReader.Diagnostics() } });
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), $"UpdateExpress-Diagnostikk-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
            File.WriteAllText(path, report[0].Title, new UTF8Encoding(true));
            StatusText.Text = Ui("Diagnostics saved: ") + path;
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("notepad.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex) { UiPrompt.Show(this, ex.Message, "Diagnostics error", MessageBoxButton.OK, MessageBoxImage.Warning); }
        finally
        {
            _diagnosticsRunning = false;
            SetFixItDiagnosticsBusy(false);
        }
    }
    private async void History_Click(object sender, RoutedEventArgs e) => await LoadAsync(WindowsUpdateReader.HistoryForDisplay);
    private void HistoryReset_Click(object sender, RoutedEventArgs e)
    {
        if (_activeTab != "history") return;
        bool norwegian = _schedule.Language == "no";
        var answer = UiPrompt.Show(this,
            Ui("Clear history so only successful updates stay visible?\n\nFailures, cancelled installs, and fixed rows up to now are hidden in Windows Update Express. Successful installs stay. Windows' own history is not deleted. A new failure after this reset will show again."),
            Ui("Clear / reset history"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return;

        int hidden = HistoryArchive.KeepSuccessfulOnly(_historySnapshot);
        _historySnapshot.RemoveAll(HistoryArchive.ClearedByCurrentSuccessReset);
        SetTab("history");
        RefreshHealthSummary();
        StatusText.Text = norwegian
            ? $"Historikk nullstilt. {hidden} rader som ikke var vellykkede er skjult."
            : $"History reset. {hidden} rows that were not successful are hidden.";
        AgentLog.Write($"History reset. {hidden} non-successful rows hidden. Windows Update history was not deleted.");
    }

    private void HistoryPdf_Click(object sender, RoutedEventArgs e)
    {
        if (_activeTab != "history") return;
        var visible = Entries.Where(e => VisibleInTab(e)).ToList();
        var selected = visible.Where(x => x.IsSelected).ToList();
        var rows = selected.Count > 0 ? selected : visible;
        if (rows.Count == 0) { UiPrompt.Show(this, "No history records available."); return; }
        var dialog = new SaveFileDialog { Filter = "PDF document (*.pdf)|*.pdf", FileName = $"UpdateExpress-History-{DateTime.Now:yyyyMMdd-HHmmss}.pdf" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            Services.HistoryPdfReport.Write(dialog.FileName, rows, selected.Count > 0 ? "Selected history entries" : "All displayed history entries");
            StatusText.Text = UiFormat("Exported {0} history entries to PDF.", rows.Count);
        }
        catch (Exception ex) { UiPrompt.Show(this, ex.Message, "PDF export failed", MessageBoxButton.OK, MessageBoxImage.Error); }
    }
    private void ErrorCodeFix_Click(object sender, RoutedEventArgs e)
    {
        UpdateEntry? entry = null;
        if (sender is FrameworkElement fe && fe.DataContext is UpdateEntry fromSender)
            entry = fromSender;
        else if (UpdatesGrid.SelectedItem is UpdateEntry selected)
            entry = selected;
        if (entry is null || !entry.HasFixableErrorCode) return;
        ShowErrorFix(entry);
    }

    private void ShowErrorFix(UpdateEntry entry)
    {
        bool offered = HistoryArchive.IsStillOffered(entry, _pendingSnapshot.ToList());
        var dlg = new ErrorCodeFixDialog(entry, IncludeOptionalUpdates.IsChecked == true, ShowAllDrivers.IsChecked == true, offered) { Owner = this };
        dlg.ShowDialog();
        if (dlg.Hidden)
        {
            _historySnapshot.RemoveAll(row => OutcomeIdentity.SameUpdate(row, entry));
            if (_showingHistory) SetTab("history");
            RefreshHealthSummary();
        }
        if (dlg.ReinstallRequested)
            ReinstallOffered(entry);
    }

    private void ReinstallOffered(UpdateEntry history)
    {
        var match = HistoryArchive.FindOffered(history, _pendingSnapshot.ToList());
        if (match is null)
        {
            bool norwegian = _schedule.Language == "no";
            UiPrompt.Show(this,
                Ui("Windows is not offering this update now, so it cannot be installed again from here."),
                "Windows Update Express", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        foreach (var item in _pendingSnapshot) item.IsSelected = false;
        foreach (var app in _appEntries) app.IsSelected = false;
        match.IsSelected = true;
        Install_Click(this, new RoutedEventArgs());
    }

    private void UpdateDetails_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (UpdatesGrid.SelectedItem is not UpdateEntry entry) return;
        if (entry.OpensWindowsUpdate)
        {
            OpenWindowsUpdate_Click(sender, e);
            return;
        }
        if (entry.OpensExternalUrl)
        {
            OpenOemDriverEntry(entry);
            return;
        }
        if (entry.HasFixableErrorCode)
        {
            ShowErrorFix(entry);
            return;
        }
        string assessment = _activeTab == "history"
            ? Ui(HistoryUninstall.DetailsHint)
            : _activeTab == "drivers"
                ? "Pending driver/firmware update. Removal is not supported in Windows Update Express."
                : "Pending Windows update. Removal is not applicable until installation is verified.";
        if (entry.Category == "Driver / firmware")
        {
            UiPrompt.Show(this,
                $"Driver: {entry.DisplayTitle}\nOffered version: {entry.DriverVersion}\nClassification: {entry.DriverStatus}\n" +
                $"Hardware ID: {entry.DriverHardwareId}\nModel: {entry.DriverModel}\n" +
                $"Manufacturer: {entry.DriverManufacturer}\nClass: {entry.DriverClass}\n" +
                $"Installed version: {(string.IsNullOrWhiteSpace(entry.InstalledDriverVersion) ? "Not verified" : entry.InstalledDriverVersion)}\nReason: {entry.DriverReason}",
                "Driver details (read-only)", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        string note = string.IsNullOrWhiteSpace(entry.StatusNote) ? "" : entry.StatusNote + "\n\n";
        UiPrompt.Show(this, $"Update: {entry.Title}\nKB: {entry.KB}\nCategory: {entry.Category}\nPriority: {entry.PriorityDisplay}\nStatus: {HistoryStatusDisplay.Format(entry.Status)}\nDate: {entry.DateShown}\nError: {entry.ErrorCode}\n\n{note}{assessment}", "Update Details (read-only)", MessageBoxButton.OK, MessageBoxImage.Information);
    }
    private void Export_Click(object sender, RoutedEventArgs e)
    {
        if (Entries.Count == 0) { UiPrompt.Show(this, "No entries to export."); return; }
        var dialog = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = $"UpdateExpress-{DateTime.Now:yyyyMMdd-HHmmss}.csv" };
        if (dialog.ShowDialog(this) != true) return;
        static string Q(string? s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
        var sb = new StringBuilder("KB;Update;Status;DateTime;Source;ErrorCode\r\n");
        foreach (var x in Entries) sb.AppendLine(string.Join(';', new[] { x.KB, x.Title, x.Status, x.DateShown, x.Source, x.ErrorCode }.Select(Q)));
        File.WriteAllText(dialog.FileName, sb.ToString(), new UTF8Encoding(true));
        StatusText.Text = UiFormat("Exported {0} entries to {1}", Entries.Count, dialog.FileName);
    }
    private void ActivityLog_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!File.Exists(ActivityLog.FilePath))
            {
                UiPrompt.Show(this, AppLanguage.T("No Windows Update Express activity has been logged yet.\n\n") + ActivityLog.FilePath, "Activity Log");
                return;
            }
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("notepad.exe")
            {
                ArgumentList = { ActivityLog.FilePath }, UseShellExecute = true
            });
        }
        catch (Exception ex) { UiPrompt.Show(this, ex.Message, "Activity Log", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
    private void ActivityExport_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!File.Exists(ActivityLog.FilePath)) { UiPrompt.Show(this, "No activity log exists yet."); return; }
            var dialog = new SaveFileDialog { Filter = "Text log (*.txt)|*.txt|JSON Lines (*.jsonl)|*.jsonl", FileName = $"UpdateExpress-Activity-{DateTime.Now:yyyyMMdd-HHmmss}.txt" };
            if (dialog.ShowDialog(this) != true) return;
            // Export unchanged JSONL records: avoids losing identity, timestamps or event details.
            File.Copy(ActivityLog.FilePath, dialog.FileName, true);
            UiPrompt.Show(this, "Activity log exported to:\n" + dialog.FileName, "Activity Log");
        }
        catch (Exception ex) { UiPrompt.Show(this, ex.Message, "Activity Log", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private async void Install_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        // Pending snapshots persist when switching tabs. History is never installable.
        var software = _pendingSnapshot.Where(x => x.IsSelected && x.Category != "Driver / firmware" && x.SafeDefault && !string.IsNullOrWhiteSpace(x.UpdateId)).ToList();
        // Distinct by UpdateId — Search already collapses Title+Version lookalikes, but a stale
        // snapshot can still hold two selected rows for the same WUA package.
        var drivers = _pendingSnapshot
            .Where(x => x.IsSelected && x.Category == "Driver / firmware" && !string.IsNullOrWhiteSpace(x.UpdateId))
            .GroupBy(x => x.UpdateId.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(x => x.DriverAssigned).First())
            .ToList();
        var apps = _appEntries.Where(x => x.IsSelected).ToList();
        // OEM catalog rows never go through WUA (empty UpdateId): each package is downloaded
        // and its own installer is run.
        var oem = _pendingSnapshot.Where(x => x.IsSelected && IsOemDownloadable(x)).ToList();
        var blockedReasons = new List<string>();
        var compatibility = await Task.Run(UpdateCompatibility.Current);
        software = UpdateCompatibility.WithoutBlocked(software, blockedReasons, compatibility);
        drivers = UpdateCompatibility.WithoutBlocked(drivers, blockedReasons, compatibility);
        apps = UpdateCompatibility.WithoutBlockedApps(apps, blockedReasons, compatibility);
        oem = UpdateCompatibility.WithoutBlocked(oem, blockedReasons, compatibility);
        if (software.Count + drivers.Count + apps.Count + oem.Count == 0)
        {
            if (blockedReasons.Count > 0)
            {
                AppDialog.Show(this,
                    string.Join("\n", blockedReasons.Take(8)),
                    Ui("Compatibility rejected"),
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            return;
        }
        try { await RefreshUpdateHealthAsync(force: false); } catch { /* the hold uses the last saved advisory check */ }
        var healthHeld = software.Concat(drivers).Where(entry => !UpdateExpress.Services.UpdateHealth.UpdateHealthMonitor.Allows(entry)).ToList();
        if (healthHeld.Count > 0 && !ConfirmHealthHold(healthHeld))
        {
            var skip = healthHeld.Select(entry => entry.UpdateId).ToHashSet(StringComparer.OrdinalIgnoreCase);
            software = software.Where(entry => !skip.Contains(entry.UpdateId)).ToList();
            drivers = drivers.Where(entry => !skip.Contains(entry.UpdateId)).ToList();
            if (software.Count + drivers.Count + apps.Count + oem.Count == 0) return;
        }
        if (software.Count + drivers.Count + apps.Count == 0)
        {
            // No restart-as-administrator step, like the per-row button: the installer is
            // shell-started, so Windows asks for elevation itself if this process lacks it.
            await InstallSelectedOemAsync(oem, confirm: true);
            return;
        }
        // Only installation requires elevation; scanning and diagnostics remain available.
        // WUA may return 0x80240044 when a non-elevated process attempts a download.
        if (!UpdateExpress.Services.ElevationHelper.IsElevated)
        {
            var choice = AppDialog.Show(this,
                "Installation requires administrator privileges.\n\n" +
                "Restart Windows Update Express as administrator?\n\n" +
                "No updates will be installed automatically. Scan again and select updates after restart.",
                "Administrator privileges required", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (choice != MessageBoxResult.Yes) return;
            try
            {
                UpdateExpress.Services.ElevationHelper.RestartElevated();
                System.Windows.Application.Current.Shutdown();
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                AppDialog.Show(this, "Administrator approval cancelled. No installation was started.",
                    "Windows Update Express", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                AppDialog.Show(this, "Unable to restart as administrator: " + ex.Message,
                    "Windows Update Express", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            return;
        }
        if (drivers.Any(x => !IsManuallyInstallableDriver(x)))
        {
            AppDialog.Show(this, "A selected driver or firmware update has no verified hardware ID, so it was not installed.", "Driver safety", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (drivers.Count > 0)
        {
            var summary = string.Join("\n", drivers.Select(d => $"• {d.Title} [{d.DriverHardwareId}]"));
            if (AppDialog.Show(this,
                $"Install {drivers.Count} manually selected driver or firmware update(s), sequentially?\n\n{summary}\n\nEach one is rechecked against WUA and its hardware ID. A failure will not stop the next one. Nothing is installed automatically, and there is no automatic restart.",
                "Confirm driver installation", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        }
        bool norwegian = _schedule.Language == "no";
        var queue = new List<InstallationQueueItem>();
        queue.AddRange(software.Select(x => new InstallationQueueItem("Windows Update", x.Title) { UpdateId = x.UpdateId }));
        queue.AddRange(drivers.Select(x => new InstallationQueueItem("Driver", x.Title) { UpdateId = x.UpdateId }));
        queue.AddRange(apps.Select(x => new InstallationQueueItem(x.PackageManager, x.DisplayName) { UpdateId = x.Id }));
        var manager = new InstallationManagerWindow(queue, norwegian: norwegian) { Owner = this };
        string oemLines = oem.Count == 0 ? "" : norwegian
            ? $"\nOEM-pakker: {oem.Count}\n\nEtter de andre installasjonene lastes hver OEM-pakke ned, og installasjonsprogrammet kjøres, én om gangen. Pakker uten installasjonsprogram (f.eks. zip) blir bare lagret."
            : $"\nOEM packages: {oem.Count}\n\nAfter the other installations, each OEM package is downloaded and its installer is run, one at a time. Packages without an installer (e.g. zip) are only saved.";
        string blockedLine = blockedReasons.Count == 0 ? "" : norwegian
            ? $"\n\n{blockedReasons.Count} valgte oppdateringer ble avvist av kompatibilitetskontrollen og blir ikke installert."
            : $"\n\n{blockedReasons.Count} selected updates were rejected by compatibility validation and will not be installed.";
        string restartLine = oem.Count == 0
            ? (Ui("No automatic restart will be performed."))
            : (Ui("Windows Update Express does not restart automatically, but an OEM installer may require or perform a restart itself."));
        if (AppDialog.Show(this,
                norwegian
                    ? $"Installere {queue.Count + oem.Count} valgte oppdateringer fra alle faner?\n\nWindows-oppdateringer: {software.Count}\nDrivere: {drivers.Count}\nWinGet: {apps.Count}{oemLines}\n\n{restartLine}{blockedLine}"
                    : $"Install {queue.Count + oem.Count} selected updates from all tabs?\n\nWindows Updates: {software.Count}\nDrivers: {drivers.Count}\nWinGet: {apps.Count}{oemLines}\n\n{restartLine}{blockedLine}",
                Ui("Confirm combined installation"),
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        _busy = true;
        InstallButtonActive = true;
        InstallButton.Content = Ui("Installing updates…");
        ShowTransferMessage(Ui("Preparing download…"), indeterminate: true);
        ScanButton.IsEnabled = AppsScanButton.IsEnabled = false;
        SetHistoryActionsEnabled(false);
        UpdateSelectionControls();
        manager.Show();
        manager.PrepareRunning();
        var runId = Guid.NewGuid().ToString("N");
        var logDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UpdateExpress");
        Directory.CreateDirectory(logDir);
        var logPath = Path.Combine(logDir, "installation-manager.jsonl");
        void Log(string source, string status, object detail)
        {
            try { File.AppendAllText(logPath, JsonSerializer.Serialize(new { Timestamp = DateTimeOffset.Now, RunId = runId, Source = source, Status = status, Detail = detail }) + Environment.NewLine); } catch { }
            ActivityLog.TryWrite("InstallationManager", status, detail, source: source, runId: runId);
        }
        int cursor = 0;
        string completedLabel = InstallationManagerWindow.StatusCompleted(norwegian);
        string verifyingLabel = InstallationManagerWindow.StatusVerifying(norwegian);
        string notVerifiedLabel = InstallationManagerWindow.StatusNotVerified(norwegian);
        string timedOutLabel = InstallationManagerWindow.StatusVerifyTimedOut(norwegian);
        string retryGuidance = Ui("Close, rescan, and retry install if the update is still offered.");
        // Soft-timeout UI must not start overlapping WUA work: keep references and await
        // them before clearing _busy / enabling another install.
        var outstandingWork = new List<Task>();
        try
        {
            Log("InstallationManager", "Started", queue.Select(q => new { q.Source, q.Name }).ToArray());
            if (software.Count > 0)
            {
                int start = cursor;
                manager.SetNotice(WuaProgressText.PleaseWait(norwegian));
                manager.SetStage(Ui("Preparing download…"));
                try
                {
                    bool acceptUiProgress = true;
                    IProgress<WuaActivity> activity = new Progress<WuaActivity>(update =>
                    {
                        if (!acceptUiProgress) return;
                        manager.ApplyActivity(update, norwegian);
                        ShowTransferProgress(update, norwegian);
                    });
                    IProgress<string> progress = new Progress<string>(stage => Log("WUA", "Progress", stage));
                    // Always await WUA install completion — never abandon the STA thread mid-install.
                    var results = await AwaitInstallationTaskAsync(
                        WindowsUpdateReader.RunStaAsync(() => WindowsUpdateReader.InstallSelected(software, progress.Report, activity.Report)),
                        manager,
                        softTimeout: TimeSpan.FromMinutes(90),
                        timeoutMessage: Ui("WUA installation is taking longer than expected — still waiting for Windows Update Agent…"),
                        abandonOnTimeout: false);
                    acceptUiProgress = false;
                    foreach (var entry in results) Log("WUA", entry.Status, new { entry.Title, entry.KB, entry.UpdateId, entry.ErrorCode });
                    for (int i = 0; i < software.Count; i++)
                    {
                        var requested = software[i];
                        var result = WindowsUpdateReader.MatchInstallResult(results, requested, i, software.Count);
                        var state = result == null ? notVerifiedLabel :
                            result.Status is "Installert" or "Already up to date" ? verifyingLabel :
                            result.Status is "Delvis fullført" ? notVerifiedLabel :
                            "Failed" + (string.IsNullOrWhiteSpace(result.ErrorCode) ? "" : " " + result.ErrorCode);
                        string? tip = null;
                        if (state.StartsWith("Failed", StringComparison.Ordinal) && result is not null && !string.IsNullOrWhiteSpace(result.ErrorCode))
                        {
                            var info = WindowsUpdateErrorCatalog.Lookup(result.ErrorCode);
                            tip = string.IsNullOrWhiteSpace(info.Summary)
                                ? result.ErrorCode
                                : $"{info.Code} — {info.Name}. {info.Summary} {info.Guidance}".Trim();
                        }
                        manager.CompleteItem(start + i, state, state.StartsWith("Failed", StringComparison.Ordinal), tip);
                    }
                }
                catch (Exception ex) { for (int i = 0; i < software.Count; i++) manager.CompleteItem(start + i, "Failed", true); Log("WUA", "Failed", ex.ToString()); }
                cursor += software.Count;
            }
            foreach (var d in drivers)
            {
                int idx = cursor++;
                manager.SetStage((Ui("Rechecking driver identity: ")) + d.Title + "…");
                try
                {
                    bool acceptUiProgress = true;
                    IProgress<WuaActivity> activity = new Progress<WuaActivity>(update =>
                    {
                        if (!acceptUiProgress) return;
                        manager.ApplyActivity(update, norwegian);
                        ShowTransferProgress(update, norwegian);
                    });
                    IProgress<string> progress = new Progress<string>(stage => Log("Driver", "Progress", new { d.Title, Stage = stage }));
                    var results = await AwaitInstallationTaskAsync(
                        WindowsUpdateReader.RunStaAsync(() => WindowsUpdateReader.InstallSelectedDriver(d, progress.Report, true, activity.Report)),
                        manager,
                        softTimeout: TimeSpan.FromMinutes(45),
                        timeoutMessage: Ui("Driver installation is taking longer than expected — still waiting…"),
                        abandonOnTimeout: false);
                    acceptUiProgress = false;
                    foreach (var entry in results) Log("Driver", entry.Status, new { entry.Title, entry.UpdateId, entry.ErrorCode });
                    var driverResult = results.FirstOrDefault();
                    // Only hold after a successful install — failed/partial must stay retryable.
                    if (driverResult is not null &&
                        driverResult.Status == "Installert" &&
                        (driverResult.Source ?? "").Contains("Restart required", StringComparison.OrdinalIgnoreCase))
                    {
                        // Hold this UpdateId until Windows reboot indicators clear (avoids Realtek-style second install).
                        DriverRebootHoldStore.Remember(d, "Restart required after WUA driver install");
                    }
                    string driverState = driverResult == null ? notVerifiedLabel :
                        driverResult.Status is "Installert" or "Already up to date" ? verifyingLabel :
                        driverResult.Status is "Delvis fullført" or "Verification unavailable" ? notVerifiedLabel :
                        "Failed" + (string.IsNullOrWhiteSpace(driverResult.ErrorCode) ? "" : " " + driverResult.ErrorCode);
                    string? driverTip = null;
                    if (driverState.StartsWith("Failed", StringComparison.Ordinal) && driverResult is not null && !string.IsNullOrWhiteSpace(driverResult.ErrorCode))
                    {
                        var info = WindowsUpdateErrorCatalog.Lookup(driverResult.ErrorCode);
                        driverTip = string.IsNullOrWhiteSpace(info.Summary)
                            ? driverResult.ErrorCode
                            : $"{info.Code} — {info.Name}. {info.Summary} {info.Guidance}".Trim();
                    }
                    manager.CompleteItem(idx, driverState, driverState.StartsWith("Failed", StringComparison.Ordinal), driverTip);
                }
                catch (Exception ex)
                {
                    string code = WindowsUpdateHResult.BestFromException(ex);
                    string? tip = null;
                    if (!string.IsNullOrWhiteSpace(code))
                    {
                        var info = WindowsUpdateErrorCatalog.Lookup(code);
                        tip = string.IsNullOrWhiteSpace(info.Summary)
                            ? code
                            : $"{info.Code} — {info.Name}. {info.Summary} {info.Guidance}".Trim();
                    }
                    manager.CompleteItem(idx, WindowsUpdateHResult.FormatForFailedState(ex), true, tip);
                    Log("Driver", "Failed", new { d.Title, d.UpdateId, d.DriverHardwareId, Exception = ex.ToString(), InnerException = ex.InnerException?.ToString() });
                    manager.SetStage((Ui("Driver failed: ")) + ex.Message);
                }
            }
            foreach (var app in apps)
            {
                int idx = cursor++;
                manager.BeginItem(idx, norwegian ? ("Installerer " + app.DisplayName + "…") : ("Installing " + app.DisplayName + "…"));
                int code; string output; string classificationOutput; bool adminAttempted = false;
                try
                {
                    using var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromMinutes(20));
                    string name = app.DisplayName;
                    if (!UpdateCompatibility.TryPermitApplication(name, app.Id, app.Installed, app.Available, out var why))
                        throw new InvalidOperationException("Compatibility rejected: " + why);
                    var upgraded = await ApplicationPackageUpgrader.UpgradeAsync(
                        app,
                        timeout.Token,
                        beforeElevatedWingetRetry: () => manager.SetStage(norwegian
                            ? name + " er installert for alle brukere. Godta administrator for å oppdatere den kopien…"
                            : name + " is installed for all users. Approve administrator access to update that copy…"));
                    code = upgraded.ExitCode;
                    output = upgraded.Output;
                    classificationOutput = upgraded.ClassificationOutput;
                    adminAttempted = upgraded.AdminAttempted;
                }
                catch (Exception ex)
                {
                    code = -1;
                    output = ex.Message.StartsWith("Compatibility rejected:", StringComparison.Ordinal) ? ex.Message : ex.ToString();
                    classificationOutput = output;
                }
                bool upgradeOk = ApplicationPackageManagers.IsSuccessfulUpgradeExit(app.PackageManager, code);
                Log(app.PackageManager, upgradeOk ? "Verification pending" : "Failed", new { app.Name, app.Id, app.Installed, app.Available, ExitCode = code, Output = output });
                if (upgradeOk)
                    manager.CompleteItem(idx, verifyingLabel, false);
                else if (output.StartsWith("Compatibility rejected:", StringComparison.Ordinal))
                    manager.CompleteItem(idx, Ui("Rejected"), true, output);
                else
                {
                    var (state, tip, notice) = ApplicationPackageManagers.IsWinGet(app.PackageManager)
                        ? WingetReader.DescribeUpgradeFailure(code, app.DisplayName, norwegian, output, adminAttempted, classificationOutput)
                        : (Ui("Failed (exit " + code + ")"), output.Trim(), (string?)null);
                    manager.CompleteItem(idx, state, true, tip);
                    if (!string.IsNullOrWhiteSpace(notice))
                    {
                        manager.SetNotice(notice);
                        manager.SetStage(notice);
                    }
                }
            }
            // Terminal install outcomes are on screen — unlock Close before the long rescan.
            manager.AllowClose(norwegian);
            bool verifyTimedOut = false;
            bool stillOfferedAfterSuccess = false;
            string catalogLagGuidance = Ui("Install succeeded, but Windows may still offer the update until its catalog refreshes or the PC is restarted.");

            bool needWuaVerify = software.Count + drivers.Count > 0 &&
                queue.Take(software.Count + drivers.Count).Any(q =>
                    !q.State.StartsWith("Failed", StringComparison.OrdinalIgnoreCase) &&
                    !q.State.StartsWith("Feilet", StringComparison.OrdinalIgnoreCase));
            // WinGet often locks while Microsoft Store is installing the same package (tech-mismatch path).
            // Skip a blocking rescan when every WinGet row already failed — refresh in the background later.
            bool allWingetFailed = apps.Count > 0 && apps.Select((_, i) => queue[software.Count + drivers.Count + i])
                .All(q => q.State.StartsWith("Failed", StringComparison.OrdinalIgnoreCase)
                       || q.State.StartsWith("Feilet", StringComparison.OrdinalIgnoreCase));
            bool needWingetVerify = apps.Count > 0 && !allWingetFailed;

            if (needWuaVerify || needWingetVerify)
                manager.SetStage(Ui("Refreshing Windows Update and WinGet results…"));
            else
                manager.SetStage(Ui("Skipping WinGet rescan (all WinGet rows failed — Store/winget may be busy)."));

            if (needWuaVerify)
            {
                try
                {
                    var pendingTask = WindowsUpdateReader.RunStaAsync(() => WindowsUpdateReader.AdvancedPending(true, true));
                    outstandingWork.Add(pendingTask);
                    var pending = await AwaitInstallationTaskAsync(
                        pendingTask,
                        manager,
                        softTimeout: TimeSpan.FromMinutes(3),
                        timeoutMessage: Ui("Verification (WUA rescan) timed out."),
                        abandonOnTimeout: true);
                    outstandingWork.Remove(pendingTask);
                    ReconcileWindowsPromptsWithScan(pending);
                    UpdateExpress.Services.Security.WindowsUpdateSearchMemory.Learn(pending, DateTimeOffset.Now);
                    // Keep last search results for display; rescan is only for verification.
                    // Successfully installed rows are pruned below after queue states are resolved.
                    var historyTask = WindowsUpdateReader.RunStaAsync(WindowsUpdateReader.HistoryForDisplay);
                    outstandingWork.Add(historyTask);
                    _historySnapshot = await AwaitInstallationTaskAsync(
                        historyTask,
                        manager,
                        softTimeout: TimeSpan.FromMinutes(2),
                        timeoutMessage: Ui("Verification (history) timed out."),
                        abandonOnTimeout: true);
                    outstandingWork.Remove(historyTask);
                    SyncDefenderHeaderFromHistory();
                    HidePendingAlreadyInHistory(_historySnapshot);
                    RefreshResultsHeading();
                    _ = RefreshDefenderAsync(quiet: true);
                    foreach (var item in software.Select((update, i) => new { update, i }))
                    {
                        if (queue[item.i].State.StartsWith("Failed", StringComparison.Ordinal)) continue;
                        bool remains = pending.Any(x => x.UpdateId.Equals(item.update.UpdateId, StringComparison.OrdinalIgnoreCase));
                        bool historyOk = HistoryConfirmsInstall(_historySnapshot, item.update);
                        string next = ResolveVerifiedState(queue[item.i].State, remains, historyOk, completedLabel, notVerifiedLabel);
                        if (InstallationManagerWindow.IsCompletedState(next) && remains)
                            stillOfferedAfterSuccess = true;
                        manager.CompleteItem(item.i, next, InstallationManagerWindow.IsUnverifiedState(next));
                        Log("WUA", next, new { item.update.UpdateId, item.update.Title, remains, historyOk });
                    }
                    for (int i = 0; i < drivers.Count; i++)
                    {
                        int driverIndex = software.Count + i;
                        if (queue[driverIndex].State.StartsWith("Failed", StringComparison.Ordinal)) continue;
                        bool remains = pending.Any(x => x.UpdateId.Equals(drivers[i].UpdateId, StringComparison.OrdinalIgnoreCase));
                        bool historyOk = HistoryConfirmsInstall(_historySnapshot, drivers[i]);
                        string next = ResolveVerifiedState(queue[driverIndex].State, remains, historyOk, completedLabel, notVerifiedLabel);
                        if (InstallationManagerWindow.IsCompletedState(next) && remains)
                            stillOfferedAfterSuccess = true;
                        manager.CompleteItem(driverIndex, next, InstallationManagerWindow.IsUnverifiedState(next));
                        Log("Driver", next, new { drivers[i].UpdateId, drivers[i].Title, remains, historyOk });
                    }
                    PruneSuccessfullyInstalledFromPending(software, drivers, queue);
                    Log("WUA", "Rescan completed", new { Count = pending.Count, PendingKept = _pendingSnapshot.Count });
                }
                catch (TimeoutException tex)
                {
                    verifyTimedOut = true;
                    Log("WUA", "Rescan timed out", tex.Message);
                    manager.SetStage(tex.Message + " " + retryGuidance);
                    for (int i = 0; i < software.Count + drivers.Count; i++)
                        if (InstallationManagerWindow.IsVerifyingState(queue[i].State))
                            manager.CompleteItem(i, completedLabel, false);
                    PruneSuccessfullyInstalledFromPending(software, drivers, queue);
                }
                catch (Exception ex)
                {
                    Log("WUA", "Rescan failed", ex.Message);
                    manager.SetStage((Ui("Windows Update rescan failed: ")) + ex.Message);
                    PruneSuccessfullyInstalledFromPending(software, drivers, queue);
                }
            }

            if (needWingetVerify)
            {
                try
                {
                    var scanTask = ApplicationUpdateScanner.ScanAllAsync();
                    outstandingWork.Add(scanTask);
                    // Keep this short: Store installs often block winget for a long time.
                    var scan = await AwaitInstallationTaskAsync(
                        scanTask,
                        manager,
                        softTimeout: TimeSpan.FromSeconds(120),
                        timeoutMessage: Ui("Verification (application rescan) timed out."),
                        abandonOnTimeout: true);
                    outstandingWork.Remove(scanTask);
                    bool persisted = TryPersistApplicationScanResult(scan);
                    if (!persisted)
                    {
                        manager.SetStage(Ui("Application verification skipped — application inventory incomplete."));
                        for (int i = 0; i < apps.Count; i++)
                        {
                            int qi = software.Count + drivers.Count + i;
                            if (InstallationManagerWindow.IsVerifyingState(queue[qi].State))
                                manager.CompleteItem(qi, notVerifiedLabel, true);
                        }
                    }
                    else
                    {
                        foreach (var item in apps.Select((app, i) => new { app, i }))
                        {
                            int qi = software.Count + drivers.Count + item.i;
                            // Keep Failed/Feilet (incl. all-users MSI 1603) — do not overwrite with Not verified.
                            if (queue[qi].State.StartsWith("Failed", StringComparison.OrdinalIgnoreCase) ||
                                queue[qi].State.StartsWith("Feilet", StringComparison.OrdinalIgnoreCase))
                                continue;
                            bool remains = scan.Updates.Any(x => x.Id.Equals(item.app.Id, StringComparison.OrdinalIgnoreCase));
                            bool verifying = InstallationManagerWindow.IsVerifyingState(queue[qi].State);
                            string next = ApplicationUpdateScanner.ResolveInstallVerificationState(
                                scan.WingetInventoryEstablished,
                                remains,
                                verifying,
                                completedLabel,
                                notVerifiedLabel,
                                scan.ExtraSourcesEstablished);
                            manager.CompleteItem(qi, next, InstallationManagerWindow.IsUnverifiedState(next));
                            Log("WinGet",
                                !scan.WingetInventoryEstablished || !scan.ExtraSourcesEstablished
                                    ? "Not verified (application inventory incomplete)"
                                    : remains ? "Not verified" : "Verified absent from upgrade list",
                                new { item.app.Id, item.app.Available });
                        }
                        if (!scan.WingetInventoryEstablished)
                            manager.SetNotice(Ui("WinGet scan failed during application verification."));
                        else if (!scan.ExtraSourcesEstablished)
                            manager.SetNotice(Ui("Application scan incomplete during verification."));
                    }
                }
                catch (TimeoutException tex)
                {
                    verifyTimedOut = true;
                    Log("WinGet", "Rescan timed out", tex.Message);
                    manager.SetStage(tex.Message + " " + retryGuidance);
                    for (int i = 0; i < apps.Count; i++)
                    {
                        int qi = software.Count + drivers.Count + i;
                        if (InstallationManagerWindow.IsVerifyingState(queue[qi].State))
                            manager.CompleteItem(qi, timedOutLabel, true);
                    }
                }
                catch (Exception ex) { Log("WinGet", "Rescan failed", ex.Message); manager.SetStage((Ui("WinGet rescan failed: ")) + ex.Message); }
            }
            else if (apps.Count > 0)
            {
                // Deferred refresh so Store/winget contention cannot freeze the main window.
                ScheduleBackgroundWingetRefresh();
            }

            // Always prune completed WUA rows from the last search (even if verify was skipped).
            PruneSuccessfullyInstalledFromPending(software, drivers, queue);
            SetTab(_activeTab);
            RefreshHealthSummary();
            Log("InstallationManager", "Finished", new { Total = queue.Count, verifyTimedOut, stillOfferedAfterSuccess, needWuaVerify, needWingetVerify, allWingetFailed });
            string? guidance = queue.Any(q => InstallationManagerWindow.IsUnverifiedState(q.State))
                ? retryGuidance
                : stillOfferedAfterSuccess || verifyTimedOut
                    ? catalogLagGuidance
                    : null;
            var outcome = manager.Finish(norwegian, guidance, verifyTimedOut ? timedOutLabel : notVerifiedLabel);
            SetInstallOutcome(outcome.Completed, outcome.Failed, queue);
            StatusText.Text = outcome.Failed > 0
                ? Ui("Installation finished with failures. Close Installation Manager after you have read the status.")
                : Ui("Installation finished. Installation Manager closes automatically in 15 seconds.");
        }
        catch (Exception ex)
        {
            Log("InstallationManager", "Failed", ex.ToString());
            manager.SetStage((Ui("Installation interrupted: ")) + ex.Message);
            var outcome = manager.Finish(norwegian, retryGuidance, notVerifiedLabel);
            SetInstallOutcome(outcome.Completed, outcome.Failed, queue);
            UiPrompt.Show(this, ex.Message, "Installation Manager", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            // Never wait forever — hung winget/WUA (e.g. Store install) used to keep _busy true.
            if (outstandingWork.Count > 0)
            {
                try
                {
                    await DrainOutstandingWithTimeoutAsync(
                        outstandingWork,
                        TimeSpan.FromSeconds(20),
                        manager,
                        Ui("Background work timed out — unlocking UI. Run Check for Updates later."));
                }
                catch { /* never block unlock */ }
            }
            _busy = false;
            InstallButtonActive = false;
            HideTransferProgress();
            ResetInstallButtonLabel();
            ScanButton.IsEnabled = AppsScanButton.IsEnabled = true;
            SetHistoryActionsEnabled(true);
            UpdateSelectionControls();
            RefreshRebootNeededBanner();
        }
        // Already confirmed in the combined dialog. Runs after the installs so OEM installer
        // windows (and any restart they trigger) do not interrupt Installation Manager.
        await InstallSelectedOemAsync(oem, confirm: false);
    }

    private void ScheduleBackgroundWingetRefresh()
    {
        _ = RefreshWingetInBackgroundAsync();
    }

    private async Task RefreshWingetInBackgroundAsync()
    {
        try
        {
            var scan = await ApplicationUpdateScanner.ScanAllAsync().ConfigureAwait(false);
            await Dispatcher.InvokeAsync(() =>
            {
                try
                {
                    if (_busy) return;
                    if (!TryPersistApplicationScanResult(scan))
                        return;
                    if (_activeTab is "all" or "apps") SetTab(_activeTab);
                    RefreshHealthSummary();
                }
                catch (Exception ex) { LogStatic("WinGet", "Background refresh apply failed", ex.Message); }
            });
        }
        catch (Exception ex) { LogStatic("WinGet", "Background refresh failed", ex.Message); }
    }

    private static async Task DrainOutstandingWithTimeoutAsync(
        IReadOnlyList<Task> tasks,
        TimeSpan limit,
        InstallationManagerWindow manager,
        string timeoutStage)
    {
        var drain = Task.WhenAll(tasks.Select(DrainTaskAsync));
        var winner = await Task.WhenAny(drain, Task.Delay(limit)).ConfigureAwait(true);
        if (winner != drain)
        {
            try { manager.SetStage(timeoutStage); } catch { /* window may be closed */ }
            LogStatic("InstallationManager", "Drain timed out", new { Seconds = limit.TotalSeconds, Count = tasks.Count });
        }
        else
        {
            try { await drain.ConfigureAwait(true); } catch { /* individual drains log */ }
        }
    }

    private static void LogStatic(string source, string status, object detail)
    {
        try { ActivityLog.TryWrite(source, status, detail); } catch { /* ignore */ }
    }

    /// <summary>
    /// Results stays open by default when updates are pending or a successful scan
    /// found none (header status is visible either way); never force-collapse.
    /// </summary>
    private void SyncResultsExpandedForPending(int pendingCount)
    {
        if (ResultsExpander is null) return;
        if (pendingCount >= 1 || IsFullyUpToDate())
            ResultsExpander.IsExpanded = true;
        ApplyResultsRowLayout();
    }

    private int CountAvailableUpdates()
    {
        int windows = _pendingSnapshot.Count(x => x.Category != "Driver / firmware" &&
            (!string.IsNullOrEmpty(x.UpdateId) || x.Source == FeatureUpdateOfferReader.Source));
        int drivers = _pendingSnapshot.Count(x => x.Category == "Driver / firmware" && !string.IsNullOrEmpty(x.UpdateId));
        return windows + drivers + _appEntries.Count;
    }

    private bool IsFullyUpToDate() =>
        _lastSuccessfulScan is not null && !_showingHistory && CountAvailableUpdates() == 0;

    private bool IsOutOfDateAfterScan() =>
        _lastSuccessfulScan is not null && !_showingHistory && CountAvailableUpdates() > 0;

    /// <summary>
    /// Header status: one PNG (up-to-date or not) + two-line text left of Check for updates.
    /// </summary>
    private void RefreshUpdateStatusPanel()
    {
        if (UpdateStatusPanel is null || UpdateStatusTitle is null || UpdateStatusChecked is null) return;
        // Status + Check for updates are Updates-page chrome only (same HeaderGrid as shell titles).
        if (_shellPage != "updates")
        {
            UpdateStatusPanel.Visibility = Visibility.Collapsed;
            return;
        }
        if (_applicationScanVisibleNotice is { } scanNotice && _lastSuccessfulScan is not null)
        {
            UpdateStatusPanel.Visibility = Visibility.Visible;
            if (UpdateStatusIconUpToDate is not null)
                UpdateStatusIconUpToDate.Visibility = Visibility.Collapsed;
            if (UpdateStatusIconNotUpToDate is not null)
                UpdateStatusIconNotUpToDate.Visibility = Visibility.Collapsed;
            UpdateStatusTitle.Text = Ui(scanNotice.TitleEnglish);
            UpdateStatusTitle.TextWrapping = TextWrapping.Wrap;
            bool scanNorwegian = _schedule.Language == "no";
            var scanWhen = _lastSuccessfulScan.Value;
            var scanLocal = scanWhen.Kind == DateTimeKind.Utc ? scanWhen.ToLocalTime() : scanWhen;
            string whenLine = scanNorwegian
                ? $"Sist sjekket: {scanLocal:dd.MM.yyyy} {scanLocal:HH:mm}"
                : $"Last checked: {scanLocal:dd.MM.yyyy} {scanLocal:HH:mm}";
            string detail = scanNotice.DetailEnglish switch
            {
                null or "" => whenLine,
                "WinGet scan failed; other sources may still list updates." => Ui(scanNotice.DetailEnglish) + " " + whenLine,
                _ => scanNotice.DetailEnglish + " " + whenLine
            };
            UpdateStatusChecked.Text = detail;
            UpdateStatusChecked.TextWrapping = TextWrapping.Wrap;
            return;
        }

        UpdateStatusTitle.TextWrapping = TextWrapping.NoWrap;
        UpdateStatusChecked.TextWrapping = TextWrapping.NoWrap;
        bool upToDate = IsFullyUpToDate();
        bool notUpToDate = IsOutOfDateAfterScan();
        bool show = upToDate || notUpToDate;
        UpdateStatusPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (UpdateStatusIconUpToDate is not null)
            UpdateStatusIconUpToDate.Visibility = upToDate ? Visibility.Visible : Visibility.Collapsed;
        if (UpdateStatusIconNotUpToDate is not null)
            UpdateStatusIconNotUpToDate.Visibility = notUpToDate ? Visibility.Visible : Visibility.Collapsed;
        if (!show) return;

        bool norwegian = _schedule.Language == "no";
        var when = _lastSuccessfulScan!.Value;
        var local = when.Kind == DateTimeKind.Utc ? when.ToLocalTime() : when;
        bool today = local.Date == DateTime.Now.Date;
        if (upToDate)
        {
            UpdateStatusTitle.Text = Ui("You're up to date");
            UpdateStatusChecked.Text = norwegian
                ? (today
                    ? $"Sist sjekket i dag: {local:HH:mm}"
                    : $"Sist sjekket: {local:dd.MM.yyyy} {local:HH:mm}")
                : (today
                    ? $"Last checked today: {local:HH:mm}"
                    : $"Last checked: {local:dd.MM.yyyy} {local:HH:mm}");
        }
        else
        {
            UpdateStatusTitle.Text = Ui("You're not up to date");
            UpdateStatusChecked.Text = norwegian
                ? $"Sist sjekket: {local:dd.MM.yyyy} {local:HH:mm}"
                : $"Last checked: {local:dd.MM.yyyy} {local:HH:mm}";
        }
    }

    /// <summary>
    /// Search results stay visible. Stretch the Results row whenever that section is showing,
    /// including when the status panel is collapsed.
    /// </summary>
    private void ApplyResultsRowLayout()
    {
        if (ResultsRow is null) return;
        bool resultsVisible = ResultsSection is null || ResultsSection.Visibility == Visibility.Visible;
        ResultsRow.Height = resultsVisible
            ? new GridLength(1, GridUnitType.Star)
            : GridLength.Auto;
        if (ShellBodyRow is not null)
            ShellBodyRow.Height = IsToolPage(_shellPage)
                ? new GridLength(1, GridUnitType.Star)
                : GridLength.Auto;
    }

    private void ResultsExpander_Expanded(object sender, RoutedEventArgs e)
    {
        ApplyResultsRowLayout();
        RefreshStatusPanelChrome();
    }

    private void ResultsExpander_Collapsed(object sender, RoutedEventArgs e)
    {
        ApplyResultsRowLayout();
        RefreshStatusPanelChrome();
    }

    private void ResultsExpander_SizeChanged(object sender, SizeChangedEventArgs e) => StretchResultsHeader();

    /// <summary>
    /// On expand, scroll MainScroll so «Vedlikehold og varsler» sits near the top of the viewport.
    /// Collapse leaves scroll position unchanged.
    /// </summary>
    private void MaintenanceExpander_Expanded(object sender, RoutedEventArgs e)
    {
        // Nested expanders (e.g. Advanced categories) also bubble Expanded here — ignore those.
        if (!ReferenceEquals(e.OriginalSource, MaintenanceExpander))
            return;

        // Wait until expanded content has measured/arranged, then scroll.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, ScrollMaintenanceSectionToTop);
        });
    }

    private void ScrollMaintenanceSectionToTop()
    {
        if (MainScroll is null || MaintenanceExpander is null || !MaintenanceExpander.IsExpanded)
            return;
        if (MaintenanceSection is null || MaintenanceSection.Visibility != Visibility.Visible)
            return;

        // Shell pages keep the page title above the section, so stay at the top of the viewport.
        MainScroll.ScrollToHome();
    }

    private void RefreshUpdateUntilCurrentUi()
    {
        if (UpdateUntilCurrentButton is null || UpdateUntilCurrentStatus is null) return;
        bool norwegian = _schedule.Language == "no";
        var state = UpdateUntilCurrent.Load();
        UpdateUntilCurrentButton.Content = state.Active
            ? (Ui("Stop update cycle"))
            : (Ui("Start update cycle"));
        UpdateUntilCurrentStatus.Text = string.IsNullOrWhiteSpace(state.Message)
            ? (Ui("Not running"))
            : state.Message;
        if (UpdateUntilCurrentDetail is null) return;
        string restart = state.ResumeAfterReboot
            ? (Ui("Restart pending"))
            : (Ui("No restart pending"));
        UpdateUntilCurrentDetail.Text = norwegian
            ? $"Status: {state.Phase}   Runde: {state.Round} av {Math.Max(state.MaxRounds, 1)}   Installert: {state.InstalledCount}   {restart}"
            : $"Status: {state.Phase}   Cycle: {state.Round} of {Math.Max(state.MaxRounds, 1)}   Installed: {state.InstalledCount}   {restart}";
    }

    private async void UpdateUntilCurrent_Click(object sender, RoutedEventArgs e)
    {
        bool norwegian = _schedule.Language == "no";
        var state = UpdateUntilCurrent.Load();
        if (state.Active || UpdateUntilCurrent.IsRunning)
        {
            UpdateUntilCurrent.Stop(Ui("Stopped. The current round finishes, without another restart."));
            RebootCoordinator.CancelCountdownReboot("Update until current stopped by user.");
            RefreshUpdateUntilCurrentUi();
            return;
        }

        if (_busy)
        {
            UiPrompt.Show(this,
                Ui("Another operation is already running. Wait until it finishes."),
                Ui("Update until current"),
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var answer = AppDialog.Show(this,
            Ui("Update until current searches, downloads, and installs Windows software updates.\n\nWhen Windows requires a restart, the PC restarts after 90 seconds. After you sign in, approve the administrator prompt and the cycle continues until none of those updates remain.\n\nDrivers, firmware, and feature updates are not included. The cycle stops after 8 rounds."),
            Ui("Update until current"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Information);
        if (answer != MessageBoxResult.Yes) return;
        if (!ElevationHelper.IsElevated)
        {
            UiPrompt.Show(this,
                Ui("Administrator privileges are required. Restart Windows Update Express as administrator."),
                Ui("Update until current"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        ShowShellPage(_shellPage == "complete" ? "complete" : "updates");
        MaintenanceExpander.IsExpanded = true;
        if (!UpdateUntilCurrent.TryEnter())
        {
            UiPrompt.Show(this,
                Ui("The update cycle is already running."),
                Ui("Update until current"),
                MessageBoxButton.OK, MessageBoxImage.Information);
            RefreshUpdateUntilCurrentUi();
            return;
        }

        UpdateUntilCurrent.Start();
        RefreshUpdateUntilCurrentUi();
        await RunUpdateUntilCurrentAsync(alreadyEntered: true);
    }

    private async Task RunUpdateUntilCurrentAsync(bool alreadyEntered = false)
    {
        if (!alreadyEntered && !UpdateUntilCurrent.TryEnter())
        {
            RefreshUpdateUntilCurrentUi();
            return;
        }

        bool norwegian = _schedule.Language == "no";
        string[] previousIds = Array.Empty<string>();
        _busy = true;
        ScanButton.IsEnabled = InstallButton.IsEnabled = AppsScanButton.IsEnabled = false;
        SetHistoryActionsEnabled(false);
        UpdateSelectionControls();
        UpdateUntilCurrent.ClearResumeLaunchMarker();
        try
        {
            while (true)
            {
                var state = UpdateUntilCurrent.Load();
                if (!state.Active)
                {
                    RefreshUpdateUntilCurrentUi();
                    return;
                }

                state.ResumeAfterReboot = false;
                if (state.Round >= state.MaxRounds)
                {
                    UpdateUntilCurrent.Stop(norwegian
                        ? $"Stoppet etter {state.MaxRounds} runder. Kjør runden på nytt hvis Windows fortsatt tilbyr oppdateringer."
                        : $"Stopped after {state.MaxRounds} rounds. Start it again if Windows still offers updates.");
                    RefreshUpdateUntilCurrentUi();
                    return;
                }

                if (RebootPendingReader.IsRebootPending())
                {
                    BeginUpdateUntilCurrentReboot(state, norwegian);
                    return;
                }

                state.Round++;
                state.Phase = "scanning";
                state.Message = norwegian
                    ? $"Runde {state.Round} av {state.MaxRounds}: søker…"
                    : $"Round {state.Round} of {state.MaxRounds}: searching…";
                UpdateUntilCurrent.Save(state);
                RefreshUpdateUntilCurrentUi();

                List<UpdateEntry> pending;
                try
                {
                    pending = await WindowsUpdateReader.RunStaAsync(() => WindowsUpdateReader.AdvancedPending(false, false));
                }
                catch (Exception ex)
                {
                    UpdateUntilCurrent.Stop(Ui("Search failed: ") + ex.Message);
                    RefreshUpdateUntilCurrentUi();
                    return;
                }
                ReconcileWindowsPromptsWithScan(pending);
                UpdateExpress.Services.Security.WindowsUpdateSearchMemory.Learn(pending, DateTimeOffset.Now);

                var matches = pending.Where(UpdateUntilCurrent.IsInCycle).ToList();
                if (matches.Count == 0)
                {
                    var done = UpdateUntilCurrent.Load();
                    done.Active = false;
                    done.Phase = "complete";
                    done.ResumeAfterReboot = false;
                    done.Message = Ui("Finished. No further Windows software updates to install here.");
                    UpdateUntilCurrent.Save(done);
                    ActivityLog.TryWrite("UpdateUntilCurrent", "Complete", new { done.Round }, mode: "Manual", source: "MainWindow");
                    RefreshUpdateUntilCurrentUi();
                    UiPrompt.Show(this, done.Message, Ui("Update until current"),
                        MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                var ids = matches.Select(entry => entry.UpdateId).Where(id => !string.IsNullOrWhiteSpace(id)).OrderBy(id => id, StringComparer.OrdinalIgnoreCase).ToArray();
                if (previousIds.Length > 0 && ids.SequenceEqual(previousIds, StringComparer.OrdinalIgnoreCase))
                {
                    UpdateUntilCurrent.Stop(Ui("The same updates are still offered after installation, so the cycle stopped."));
                    RefreshUpdateUntilCurrentUi();
                    return;
                }
                previousIds = ids;

                state = UpdateUntilCurrent.Load();
                if (!state.Active) { RefreshUpdateUntilCurrentUi(); return; }
                state.Phase = "installing";
                state.Message = norwegian
                    ? $"Runde {state.Round} av {state.MaxRounds}: installerer {matches.Count} oppdatering(er)…"
                    : $"Round {state.Round} of {state.MaxRounds}: installing {matches.Count} update(s)…";
                UpdateUntilCurrent.Save(state);
                RefreshUpdateUntilCurrentUi();

                var queue = matches.Select(entry => new InstallationQueueItem("Windows Update", entry.Title) { UpdateId = entry.UpdateId }).ToList();
                string subtitle = Ui("Update until current. Windows restarts when a round requires it, then the search runs again.");
                var manager = new InstallationManagerWindow(queue, subtitle, norwegian) { Owner = this };
                manager.Show();
                manager.PrepareRunning();
                manager.SetNotice(WuaProgressText.PleaseWait(norwegian));
                manager.SetStage(Ui("Preparing download…"));

                List<UpdateEntry> results;
                try
                {
                    IProgress<WuaActivity> activity = new Progress<WuaActivity>(update =>
                    {
                        try
                        {
                            manager.ApplyActivity(update, norwegian);
                            ShowTransferProgress(update, norwegian);
                        }
                        catch { }
                    });
                    IProgress<string> progress = new Progress<string>(stage => AgentLog.Write("Update until current: " + stage));
                    results = await WindowsUpdateReader.RunStaAsync(() =>
                        WindowsUpdateReader.InstallSelected(matches, progress.Report, activity.Report));
                    // This cycle has no list on screen to prune, so it tells the Security Overview itself.
                    var installed = new List<UpdateEntry>();
                    for (int i = 0; i < matches.Count; i++)
                    {
                        var result = WindowsUpdateReader.MatchInstallResult(results, matches[i], i, matches.Count);
                        if (result?.Status is "Installert" or "Already up to date") installed.Add(matches[i]);
                        string itemState = result == null ? InstallationManagerWindow.StatusNotVerified(norwegian) :
                            result.Status is "Installert" or "Already up to date" ? InstallationManagerWindow.StatusCompleted(norwegian) :
                            result.Status == "Delvis fullført" ? InstallationManagerWindow.StatusNotVerified(norwegian) :
                            "Failed" + (string.IsNullOrWhiteSpace(result.ErrorCode) ? "" : " " + result.ErrorCode);
                        manager.CompleteItem(i, itemState, itemState.StartsWith("Failed", StringComparison.Ordinal));
                    }
                    UpdateExpress.Services.Security.WindowsUpdateSearchMemory.Remove(installed);
                    var outcome = manager.Finish(norwegian);
                    SetInstallOutcome(outcome.Completed, outcome.Failed, queue);
                }
                catch (Exception ex)
                {
                    try
                    {
                        var outcome = manager.Finish();
                        SetInstallOutcome(outcome.Completed, outcome.Failed, queue);
                        manager.SetStage(ex.Message);
                    }
                    catch { }
                    UpdateUntilCurrent.Stop(Ui("Installation failed: ") + ex.Message);
                    RefreshUpdateUntilCurrentUi();
                    return;
                }

                bool anyOk = results.Any(result => result.Status is "Installert" or "Already up to date" or "Delvis fullført");
                bool reboot = results.Any(result => (result.Source ?? "").Contains("Restart required", StringComparison.OrdinalIgnoreCase))
                    || RebootPendingReader.IsRebootPending();
                if (!anyOk)
                {
                    UpdateUntilCurrent.Stop(Ui("No updates were installed, so the cycle stopped."));
                    RefreshUpdateUntilCurrentUi();
                    return;
                }

                state = UpdateUntilCurrent.Load();
                state.InstalledCount += results.Count(result => string.Equals(result.Status, "Installert", StringComparison.Ordinal));
                UpdateUntilCurrent.Save(state);
                if (!state.Active)
                {
                    RefreshUpdateUntilCurrentUi();
                    return;
                }
                if (reboot)
                {
                    BeginUpdateUntilCurrentReboot(state, norwegian);
                    return;
                }
            }
        }
        finally
        {
            _busy = false;
            ScanButton.IsEnabled = AppsScanButton.IsEnabled = true;
            SetHistoryActionsEnabled(true);
            ResetInstallButtonLabel();
            UpdateSelectionControls();
            UpdateUntilCurrent.Exit();
            RefreshUpdateUntilCurrentUi();
        }
    }

    private void BeginUpdateUntilCurrentReboot(UpdateUntilCurrentState state, bool norwegian)
    {
        state.Active = true;
        state.ResumeAfterReboot = true;
        state.Phase = "reboot";
        state.Message = Ui("Restart in 90 seconds. Sign in again and approve the administrator prompt.");
        UpdateUntilCurrent.Save(state);
        RefreshUpdateUntilCurrentUi();
        ActivityLog.TryWrite("UpdateUntilCurrent", "Reboot", new { state.Round }, mode: "Manual", source: "MainWindow");
        RebootCoordinator.StartCountdownReboot(
            "Update until current",
            UpdateUntilCurrent.RebootCountdownSeconds,
            Ui("Windows Update Express continues the update cycle after restart."),
            showUi: true,
            owner: this);
    }

    private void StretchResultsHeader()
    {
        if (ResultsHeaderBar == null) return;
        // Do not force an explicit Width — the header already fills the expander title row,
        // with the gear and the status-panel chevron sharing the top-right corner.
        if (!double.IsNaN(ResultsHeaderBar.Width))
            ResultsHeaderBar.Width = double.NaN;
    }

    private void ToolsGear_PreviewMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        // Keep the section Expander from toggling when opening the tools menu.
        e.Handled = true;
        ToolsGear_Click(sender, e);
    }

    private void ScanButton_PreviewMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        // Keep the section Expander from toggling when checking for updates from the header.
        e.Handled = true;
        Scan_Click(sender, e);
    }

    private void ToolsGear_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not System.Windows.Controls.Button btn || btn.ContextMenu is null) return;
        ApplyToolsGearMenuLanguage();
        btn.ContextMenu.PlacementTarget = btn;
        btn.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        btn.ContextMenu.IsOpen = true;
    }

    private void ApplyToolsGearMenuLanguage()
    {
        if (ToolsGearButton?.ContextMenu is not System.Windows.Controls.ContextMenu menu) return;
        foreach (object item in menu.Items)
        {
            if (item is not System.Windows.Controls.MenuItem menuItem) continue;
            if (menuItem.Header is string menuHeader)
            {
                if (menuItem.Tag is not string originalHeader) { originalHeader = menuHeader; menuItem.Tag = originalHeader; }
                menuItem.Header = UpdateExpress.Services.AppLanguage.ForLanguage(originalHeader, _schedule.Language);
            }
            if (menuItem.ToolTip is string tip && tip.Length > 0
                && !System.Windows.Data.BindingOperations.IsDataBound(menuItem, System.Windows.FrameworkElement.ToolTipProperty))
            {
                if (!_tooltipOriginals.TryGetValue(menuItem, out var originalTip))
                {
                    originalTip = tip;
                    _tooltipOriginals[menuItem] = originalTip;
                }
                menuItem.ToolTip = UpdateExpress.Services.AppLanguage.ForLanguage(originalTip, _schedule.Language);
            }
        }
    }

    private void ThisPc_Click(object sender, RoutedEventArgs e) => ShowShellPage("thispc");

    private static string WindowsBuildNumber()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            int build = Environment.OSVersion.Version.Build;
            string ubr = key?.GetValue("UBR")?.ToString()?.Trim() ?? "";
            string current = key?.GetValue("CurrentBuildNumber")?.ToString()?.Trim()
                             ?? key?.GetValue("CurrentBuild")?.ToString()?.Trim()
                             ?? build.ToString();
            return string.IsNullOrWhiteSpace(ubr) ? current : $"{current}.{ubr}";
        }
        catch
        {
            return Environment.OSVersion.Version.Build.ToString();
        }
    }

    private void RefreshThisPcButton()
    {
        if (NavThisPcButton is null) return;
        bool no = _schedule.Language == "no";
        const string english = "This PC";
        string label = no && Norwegian.TryGetValue(english, out var translated) ? translated : english;
        NavThisPcButton.ToolTip = label;
        System.Windows.Automation.AutomationProperties.SetName(NavThisPcButton, label);
    }

    private ManufacturerSupportLinks.SupportLink? _manufacturerSupport;

    private void RefreshManufacturerSupportButton()
    {
        if (ManufacturerSupportButton is null) return;
        bool norwegian = _schedule.Language == "no";
        if (!ManufacturerSupportLinks.TryResolve(
                _machineIdentity.Manufacturer,
                _machineIdentity.Product,
                _machineIdentity.Model,
                _machineIdentity.Serial,
                out var link) || link is null)
        {
            _manufacturerSupport = null;
            ManufacturerSupportButton.Visibility = Visibility.Collapsed;
            return;
        }

        _manufacturerSupport = link;
        // Brand + "support" kept in both languages (matches SVHA wording / OEM site language).
        string label = $"{link.Brand} support";
        ManufacturerSupportButton.Content = label;
        ManufacturerSupportButton.Tag = label;
        ManufacturerSupportButton.ToolTip = norwegian
            ? $"Åpne {link.Brand}-støtte i nettleseren"
            : $"Open {link.Brand} support in your browser";
        System.Windows.Automation.AutomationProperties.SetName(ManufacturerSupportButton, label);
        ManufacturerSupportButton.Visibility = Visibility.Visible;
    }

    private void ManufacturerSupport_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        var link = _manufacturerSupport;
        if (link is null &&
            !ManufacturerSupportLinks.TryResolve(
                _machineIdentity.Manufacturer,
                _machineIdentity.Product,
                _machineIdentity.Model,
                _machineIdentity.Serial,
                out link))
            return;
        if (link is null || string.IsNullOrWhiteSpace(link.Url)) return;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = link.Url,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            bool norwegian = _schedule.Language == "no";
            UiPrompt.Show(
                this,
                ex.Message,
                Ui("Open support"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void BrandSiteLink_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "https://www.microsystems.one",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            UiPrompt.Show(this, ex.Message, "Open website", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>
    /// Await install/verify work while pulsing the Installation Manager elapsed clock.
    /// When <paramref name="abandonOnTimeout"/> is false (installs), soft timeout only updates
    /// the stage text and keeps waiting so overlapping WUA work cannot start.
    /// When true (verify rescans), throws TimeoutException for a terminal UI state; callers
    /// must keep the Task in outstandingWork and await it before clearing _busy.
    /// </summary>
    private static async Task<T> AwaitInstallationTaskAsync<T>(
        Task<T> task,
        InstallationManagerWindow manager,
        TimeSpan? softTimeout,
        string? timeoutMessage,
        bool abandonOnTimeout)
    {
        var started = DateTime.UtcNow;
        bool softNotified = false;
        while (!task.IsCompleted)
        {
            if (softTimeout is { } limit && DateTime.UtcNow - started > limit)
            {
                if (abandonOnTimeout)
                    throw new TimeoutException(timeoutMessage ?? "Timed out.");
                if (!softNotified && !string.IsNullOrWhiteSpace(timeoutMessage))
                {
                    softNotified = true;
                    manager.SetStage(timeoutMessage);
                }
            }
            manager.PulseElapsed();
            await Task.WhenAny(task, Task.Delay(500)).ConfigureAwait(true);
        }
        return await task.ConfigureAwait(true);
    }

    private static async Task DrainTaskAsync(Task task)
    {
        try { await task.ConfigureAwait(true); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("Outstanding install/verify drain: " + ex.Message); }
    }

    private static string ResolveVerifiedState(
        string prior,
        bool remainsInPending,
        bool historyOk,
        string completedLabel,
        string notVerifiedLabel)
    {
        if (prior.StartsWith("Failed", StringComparison.Ordinal) ||
            prior.StartsWith("Feilet", StringComparison.Ordinal))
            return prior;
        // WUA/installer ResultCode success was mapped to Verifying. Catalog lag or reboot-needed
        // can leave KB-less packages (e.g. PowerShell LTS) in pending briefly — trust the
        // installer result instead of demoting to Not verified.
        if (InstallationManagerWindow.IsVerifyingState(prior))
            return completedLabel;
        // Unmatched installer row: only accept history success when the update is also gone.
        if (historyOk && !remainsInPending)
            return completedLabel;
        return notVerifiedLabel;
    }

    private static bool HistoryConfirmsInstall(IEnumerable<UpdateEntry>? history, UpdateEntry requested)
    {
        if (history == null || requested == null) return false;
        foreach (var entry in history)
        {
            if (!entry.IsHistorySuccessful) continue;
            if (!string.IsNullOrWhiteSpace(requested.UpdateId) &&
                !string.IsNullOrWhiteSpace(entry.UpdateId) &&
                entry.UpdateId.Equals(requested.UpdateId, StringComparison.OrdinalIgnoreCase))
                return true;
            if (!string.IsNullOrWhiteSpace(requested.Title) &&
                !string.IsNullOrWhiteSpace(entry.Title) &&
                entry.Title.Equals(requested.Title, StringComparison.OrdinalIgnoreCase))
                return true;
            if (!string.IsNullOrWhiteSpace(requested.KB) &&
                !string.IsNullOrWhiteSpace(entry.KB) &&
                entry.KB.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                    .Any(kb => requested.KB.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                        .Any(r => r.Equals(kb, StringComparison.OrdinalIgnoreCase))))
                return true;
        }
        return false;
    }

}

