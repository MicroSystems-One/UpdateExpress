using System.Windows;
using UpdateExpress.Models;
using UpdateExpress.Services;

namespace UpdateExpress;

public partial class MainWindow
{
    private readonly IHistoryUninstallRuntime _historyUninstall = new WuaHistoryUninstallRuntime();

    private async void HistoryUninstall_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || !_showingHistory) return;

        var chosen = SelectedHistoryUninstallRows();
        if (chosen.Count == 0)
        {
            UiPrompt.Show(this, Ui(HistoryUninstall.SelectOne), Ui(HistoryUninstall.ConfirmCaption),
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (chosen.Count > 1)
        {
            UiPrompt.Show(this, Ui(HistoryUninstall.SelectOnlyOne), Ui(HistoryUninstall.ConfirmCaption),
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var entry = chosen[0];
        _busy = true;
        if (HistoryUninstallButton is not null) HistoryUninstallButton.IsEnabled = false;
        UpdateSelectionControls();
        StatusText.Text = Ui(HistoryUninstall.Checking);
        try
        {
            var catalog = await WindowsUpdateReader.RunStaAsync(() => _historyUninstall.ReadInstalled());
            var decision = HistoryUninstall.Evaluate(entry, catalog);
            if (!decision.CanUninstall)
            {
                StatusText.Text = Ui(decision.Reason);
                UiPrompt.Show(this, Ui(decision.Reason), Ui(HistoryUninstall.ConfirmCaption),
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            string confirm = UiFormat(
                HistoryUninstall.ConfirmPrompt,
                decision.Title,
                string.IsNullOrWhiteSpace(decision.Kb) ? "—" : decision.Kb);
            if (UiPrompt.Show(this, confirm, Ui(HistoryUninstall.ConfirmCaption),
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            {
                StatusText.Text = Ui(HistoryUninstall.Cancelled);
                return;
            }

            StatusText.Text = Ui(HistoryUninstall.Uninstalling);
            var outcome = await WindowsUpdateReader.RunStaAsync(() =>
                HistoryUninstall.UninstallConfirmed(entry, _historyUninstall));
            string shown = LocalizeUninstallOutcome(outcome);
            StatusText.Text = shown;
            UiPrompt.Show(this, shown, Ui(HistoryUninstall.ConfirmCaption),
                MessageBoxButton.OK,
                outcome.Succeeded ? MessageBoxImage.Information : MessageBoxImage.Warning);
            if (outcome.Succeeded)
            {
                AgentLog.Write("History uninstall completed for " + (string.IsNullOrWhiteSpace(entry.KB) ? entry.Title : entry.KB) + ".");
                try
                {
                    var history = await WindowsUpdateReader.RunStaAsync(WindowsUpdateReader.HistoryForDisplay);
                    _historySnapshot = history;
                    if (_showingHistory) SetTab("history");
                    RefreshHealthSummary();
                }
                catch (Exception ex)
                {
                    AgentLog.Write("History refresh after uninstall failed: " + ex.Message);
                }
            }
            else
            {
                AgentLog.Write("History uninstall did not complete: " + outcome.Message);
            }
        }
        catch (Exception ex)
        {
            StatusText.Text = Ui(HistoryUninstall.Failed);
            UiPrompt.Show(this, Ui(HistoryUninstall.Failed) + "\n\n" + ex.Message,
                Ui(HistoryUninstall.ConfirmCaption), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _busy = false;
            if (HistoryUninstallButton is not null)
                HistoryUninstallButton.IsEnabled = _showingHistory;
            UpdateSelectionControls();
        }
    }

    private List<UpdateEntry> SelectedHistoryUninstallRows()
    {
        var visible = Entries.Where(entry => VisibleInTab(entry)).ToList();
        var checkedRows = visible.Where(entry => entry.IsSelected).ToList();
        if (checkedRows.Count > 0) return checkedRows;
        if (UpdatesGrid.SelectedItem is UpdateEntry selected && VisibleInTab(selected))
            return new List<UpdateEntry> { selected };
        return new List<UpdateEntry>();
    }

    private string LocalizeUninstallOutcome(HistoryUninstallOutcome outcome)
    {
        string message = outcome.Message ?? "";
        if (message.StartsWith(HistoryUninstall.Failed, StringComparison.Ordinal)
            && message.Length > HistoryUninstall.Failed.Length)
            return Ui(HistoryUninstall.Failed) + message[HistoryUninstall.Failed.Length..];
        if (message.StartsWith(HistoryUninstall.Partial, StringComparison.Ordinal)
            && message.Length > HistoryUninstall.Partial.Length)
            return Ui(HistoryUninstall.Partial) + message[HistoryUninstall.Partial.Length..];
        return Ui(message);
    }
}
