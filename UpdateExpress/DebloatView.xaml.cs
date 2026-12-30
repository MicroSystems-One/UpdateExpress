using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using UpdateExpress.Services;
using UpdateExpress.Services.Debloat;

namespace UpdateExpress;

public partial class DebloatView : System.Windows.Controls.UserControl
{
    private readonly MainWindow _owner;
    private readonly ObservableCollection<DebloatRow> _rows = new();
    private IReadOnlyList<DebloatOffer> _offers = Array.Empty<DebloatOffer>();
    private bool _norwegian;
    private bool _busy;

    public DebloatView(MainWindow owner)
    {
        _owner = owner;
        InitializeComponent();
        AppList.ItemsSource = _rows;
        ApplyLanguage(_owner.ScheduleLanguageIsNorwegian());
    }

    internal void ApplyLanguage(bool norwegian)
    {
        _norwegian = norwegian;
        StepScanText.Text = T("01  Scan installed apps");
        StepReviewText.Text = T("02  Review each package");
        StepRemoveText.Text = T("03  Remove selected apps");
        WarningText.Text = T("Removed apps can be reinstalled from the Microsoft Store. Review the selection carefully. Nothing is removed until you confirm.");
        ScanButton.Content = T("Scan");
        SelectAllButton.Content = T("Select all");
        DeselectAllButton.Content = T("Deselect all");
        RefreshCountAndRemove();
        foreach (var row in _rows)
            row.RefreshLanguage(norwegian);
        if (_rows.Count == 0 && string.IsNullOrWhiteSpace(StatusText.Text))
            CountText.Text = T("No scan yet");
    }

    private async void Scan_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        _busy = true;
        ScanButton.IsEnabled = false;
        RemoveButton.IsEnabled = false;
        StatusText.Text = T("Scanning installed Store apps…");
        try
        {
            var (apps, error) = await DebloatScanner.ScanAsync(CancellationToken.None).ConfigureAwait(true);
            _offers = DebloatPolicy.OfferFrom(apps);
            ClearRows();
            foreach (var offer in _offers)
                AddRow(DebloatRow.FromOffer(offer, _norwegian));
            StatusText.Text = string.IsNullOrWhiteSpace(error)
                ? T("Scan finished. Select the apps to remove, then confirm.")
                : T("Scan could not finish.") + " " + error;
        }
        catch (Exception ex)
        {
            StatusText.Text = T("Scan could not finish.") + " " + ex.Message;
        }
        finally
        {
            _busy = false;
            ScanButton.IsEnabled = true;
            RefreshCountAndRemove();
        }
    }

    private async void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var selected = SelectedNames();
        var planned = DebloatRemoval.PackagesToRemove(_offers, selected);
        if (planned.Count == 0)
        {
            StatusText.Text = T("No apps are selected. Nothing was removed.");
            return;
        }

        var confirm = UiPrompt.Show(
            Window.GetWindow(this),
            T("Remove the selected apps from this user account? This cannot be undone from Update Express."),
            T("Debloat"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (confirm != MessageBoxResult.Yes)
        {
            StatusText.Text = T("Removal cancelled. Nothing was removed.");
            return;
        }

        _busy = true;
        ScanButton.IsEnabled = false;
        RemoveButton.IsEnabled = false;
        StatusText.Text = T("Removing selected apps…");
        try
        {
            var results = await DebloatRemoval.ExecuteAsync(
                _offers,
                selected,
                new DebloatAppxRemover(),
                CancellationToken.None).ConfigureAwait(true);
            foreach (var result in results)
            {
                var row = _rows.FirstOrDefault(item =>
                    string.Equals(item.PackageFullName, result.PackageFullName, StringComparison.OrdinalIgnoreCase));
                if (row is null) continue;
                row.Result = result.Succeeded
                    ? T("Removed.")
                    : T("Not removed.") + " " + result.Detail;
                if (result.Succeeded)
                    row.Selected = false;
            }
            int removed = results.Count(item => item.Succeeded);
            StatusText.Text = AppLanguage.FormatLanguage(
                "Removed {0} of {1} selected apps.",
                _norwegian ? "no" : "en",
                removed,
                results.Count);
        }
        catch (Exception ex)
        {
            StatusText.Text = T("Removal did not complete.") + " " + ex.Message;
        }
        finally
        {
            _busy = false;
            ScanButton.IsEnabled = true;
            RefreshCountAndRemove();
        }
    }

    private void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var row in _rows)
            row.Selected = true;
        RefreshCountAndRemove();
    }

    private void DeselectAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var row in _rows)
            row.Selected = false;
        RefreshCountAndRemove();
    }

    private void AddRow(DebloatRow row)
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
        if (e.PropertyName is null or nameof(DebloatRow.Selected))
            RefreshCountAndRemove();
    }

    private List<string> SelectedNames() =>
        _rows.Where(row => row.Selected).Select(row => row.PackageFullName).ToList();

    private void RefreshCountAndRemove()
    {
        int selected = DebloatRow.CountSelected(_rows);
        CountText.Text = _rows.Count == 0
            ? T("No scan yet")
            : AppLanguage.FormatLanguage("{0} apps found", _norwegian ? "no" : "en", _rows.Count);
        RemoveButton.Content = selected == 0
            ? T("Remove selected")
            : AppLanguage.FormatLanguage("Remove selected ({0})", _norwegian ? "no" : "en", selected);
        RemoveButton.IsEnabled = !_busy && selected > 0;
    }

    private string T(string english) => AppLanguage.ForLanguage(english, _norwegian ? "no" : "en");
}
