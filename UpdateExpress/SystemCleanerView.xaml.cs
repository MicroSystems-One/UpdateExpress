using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using UpdateExpress.Services;
using UpdateExpress.Services.SystemCleaner;

namespace UpdateExpress;

public partial class SystemCleanerView : System.Windows.Controls.UserControl
{
    private readonly MainWindow _owner;
    private readonly ObservableCollection<SystemCleanerRow> _rows = new();
    private SystemCleanerScanResult? _scan;
    private SystemCleanerRoots _roots = SystemCleanerRoots.FromEnvironment();
    private bool _norwegian;
    private bool _busy;

    public SystemCleanerView(MainWindow owner)
    {
        _owner = owner;
        InitializeComponent();
        CategoryList.ItemsSource = _rows;
        ApplyLanguage(_owner.ScheduleLanguageIsNorwegian());
    }

    internal void ApplyLanguage(bool norwegian)
    {
        _norwegian = norwegian;
        StepScanText.Text = T("01  Scan for clutter");
        StepCompareText.Text = T("02  Compare categories");
        StepCleanText.Text = T("03  Review and clean");
        WarningText.Text = T("Only known junk locations are scanned. Documents, Desktop, Downloads, browser history, and passwords are never deleted. Nothing is removed until you confirm.");
        ScanButton.Content = T("Scan");
        SelectAllButton.Content = T("Select all");
        DeselectAllButton.Content = T("Deselect all");
        foreach (var row in _rows)
            row.RefreshLanguage(norwegian);
        RefreshCountAndClean();
        if (_scan is null)
            CountText.Text = T("No scan yet");
    }

    private async void Scan_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        _busy = true;
        ScanButton.IsEnabled = false;
        CleanButton.IsEnabled = false;
        StatusText.Text = T("Scanning junk files…");
        try
        {
            _roots = SystemCleanerRoots.FromEnvironment();
            var scan = await Task.Run(() => SystemCleanerScanner.Scan(_roots)).ConfigureAwait(true);
            _scan = scan;
            ShowScan(scan);
            StatusText.Text = scan.SkippedInaccessible > 0
                ? T("Scan finished. Select the categories to clean, then confirm.") + " "
                    + AppLanguage.FormatLanguage("{0} items could not be read.", _norwegian ? "no" : "en", scan.SkippedInaccessible)
                : T("Scan finished. Select the categories to clean, then confirm.");
        }
        catch (Exception ex)
        {
            _scan = null;
            ClearRows();
            StatusText.Text = T("Scan could not finish.") + " " + ex.Message;
        }
        finally
        {
            _busy = false;
            ScanButton.IsEnabled = true;
            RefreshCountAndClean();
        }
    }

    private async void Clean_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        if (_scan is null || !_scan.Completed)
        {
            StatusText.Text = T("Scan first. Cleaning stays unavailable until a scan has results.");
            return;
        }

        var selected = SelectedCategories();
        var planned = SystemCleanerCleaner.FilesToDelete(_scan, selected, _roots);
        if (planned.Count == 0)
        {
            StatusText.Text = T("No categories are selected. Nothing was deleted.");
            return;
        }

        var confirm = UiPrompt.Show(
            Window.GetWindow(this),
            T("Delete the junk files in the selected categories? This cannot be undone from Update Express."),
            T("System cleaner"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes)
        {
            StatusText.Text = T("Cleaning cancelled. Nothing was deleted.");
            return;
        }

        _busy = true;
        ScanButton.IsEnabled = false;
        CleanButton.IsEnabled = false;
        StatusText.Text = T("Cleaning selected junk files…");
        try
        {
            var scan = _scan;
            var roots = _roots;
            var result = await Task.Run(() => SystemCleanerCleaner.Execute(scan, selected, roots)).ConfigureAwait(true);
            var selectedCategories = selected.ToHashSet();
            _scan = SystemCleanerCleaner.RemainingAfterClean(scan, result);
            foreach (var row in _rows)
            {
                var total = _scan.Categories.First(item => item.Category == row.Category);
                row.FileCount = total.FileCount;
                row.SizeBytes = total.SizeBytes;
                if (!selectedCategories.Contains(row.Category)) continue;
                row.Result = result.Skipped > 0 && total.FileCount > 0
                    ? T("Cleaned. Some files were locked or inaccessible and were skipped.")
                    : T("Cleaned.");
                row.Selected = false;
            }
            StatusText.Text = result.Skipped > 0
                ? AppLanguage.FormatLanguage(
                    "Deleted {0} files ({1}). Skipped {2} locked or inaccessible files.",
                    _norwegian ? "no" : "en",
                    result.Deleted,
                    SystemCleanerRow.FormatSize(result.DeletedBytes),
                    result.Skipped)
                : AppLanguage.FormatLanguage(
                    "Deleted {0} files ({1}).",
                    _norwegian ? "no" : "en",
                    result.Deleted,
                    SystemCleanerRow.FormatSize(result.DeletedBytes));
        }
        catch (Exception ex)
        {
            StatusText.Text = T("Cleaning did not complete.") + " " + ex.Message;
        }
        finally
        {
            _busy = false;
            ScanButton.IsEnabled = true;
            RefreshCountAndClean();
        }
    }

    private void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var row in _rows)
            row.Selected = row.FileCount > 0;
        RefreshCountAndClean();
    }

    private void DeselectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var row in _rows)
            row.Selected = false;
        RefreshCountAndClean();
    }

    private void ShowScan(SystemCleanerScanResult scan)
    {
        ClearRows();
        foreach (var total in scan.Categories)
        {
            AddRow(new SystemCleanerRow
            {
                Category = total.Category,
                NameEnglish = SystemCleanerRow.NameEnglishFor(total.Category),
                DetailEnglish = SystemCleanerRow.DetailEnglishFor(total.Category),
                FileCount = total.FileCount,
                SizeBytes = total.SizeBytes
            });
            _rows[^1].RefreshLanguage(_norwegian);
        }
    }

    private void AddRow(SystemCleanerRow row)
    {
        row.PropertyChanged += Row_PropertyChanged;
        _rows.Add(row);
    }

    private void ClearRows()
    {
        foreach (var row in _rows)
            row.PropertyChanged -= Row_PropertyChanged;
        _rows.Clear();
    }

    private void Row_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null or nameof(SystemCleanerRow.Selected))
            RefreshCountAndClean();
    }

    private List<SystemCleanerCategory> SelectedCategories() =>
        _rows.Where(row => row.Selected).Select(row => row.Category).ToList();

    private void RefreshCountAndClean()
    {
        var selected = SystemCleanerRow.SelectedTotals(_rows);
        if (_scan is null)
            CountText.Text = T("No scan yet");
        else
            CountText.Text = AppLanguage.FormatLanguage(
                "{0} files, {1} selected",
                _norwegian ? "no" : "en",
                _scan.TotalFiles,
                selected.Files);

        CleanButton.Content = selected.Files == 0
            ? T("Clean selected")
            : AppLanguage.FormatLanguage("Clean selected ({0})", _norwegian ? "no" : "en", selected.Files);
        CleanButton.IsEnabled = !_busy && _scan is not null && _scan.Completed && selected.Files > 0;
    }

    private string T(string english) => AppLanguage.ForLanguage(english, _norwegian ? "no" : "en");
}
