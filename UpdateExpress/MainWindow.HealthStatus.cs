using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Microsoft.Win32;
using UpdateExpress.Services;

namespace UpdateExpress;

public partial class MainWindow
{
    private HealthStatusReport? _healthStatusReport;
    private CancellationTokenSource? _healthStatusCts;
    private bool _healthStatusBusy;

    /// <summary>Bound rows for the Helsesjekk status ItemsControl (already localized).</summary>
    public ObservableCollection<HealthStatusRowVm> HealthStatusRows { get; } = new();

    public sealed class HealthStatusRowVm
    {
        public string Title { get; init; } = "";
        public string Status { get; init; } = "";
        public string Detail { get; init; } = "";
        public string Recommendation { get; init; } = "";
        public System.Windows.Media.Brush StatusBrush { get; init; } = System.Windows.Media.Brushes.Gray;
        public System.Windows.Media.Brush StripeBrush { get; init; } = System.Windows.Media.Brushes.Gray;
        public Visibility RecommendationVisibility { get; init; } = Visibility.Collapsed;
    }

    private async void HealthStatusRefresh_Click(object sender, RoutedEventArgs e) =>
        await RefreshHealthStatusReportAsync(force: true);

    private void HealthStatusPdf_Click(object sender, RoutedEventArgs e)
    {
        if (_healthStatusReport is null)
        {
            UiPrompt.Show(this, Ui("Run the health status check first."), Ui("Health Check status"),
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dialog = new SaveFileDialog
        {
            Filter = "PDF document (*.pdf)|*.pdf",
            FileName = $"UpdateExpress-Helsesjekk-{_healthStatusReport.Identity.DeviceName}-{DateTime.Now:yyyyMMdd-HHmmss}.pdf"
        };
        if (dialog.ShowDialog(this) != true) return;

        try
        {
            HealthStatusPdfReport.Write(dialog.FileName, _healthStatusReport, _schedule.Language);
            if (StatusText is not null)
                StatusText.Text = Ui("Health status report saved as PDF.");
        }
        catch (Exception ex)
        {
            UiPrompt.Show(this, ex.Message, Ui("PDF export failed"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void HealthStatusPrint_Click(object sender, RoutedEventArgs e)
    {
        if (_healthStatusReport is null)
        {
            UiPrompt.Show(this, Ui("Run the health status check first."), Ui("Health Check status"),
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            var document = BuildHealthStatusFlowDocument(_healthStatusReport);
            var print = new System.Windows.Controls.PrintDialog();
            if (print.ShowDialog() != true) return;
            document.PageHeight = print.PrintableAreaHeight;
            document.PageWidth = print.PrintableAreaWidth;
            document.ColumnWidth = print.PrintableAreaWidth;
            IDocumentPaginatorSource source = document;
            print.PrintDocument(source.DocumentPaginator, Ui("Health Check status"));
            if (StatusText is not null)
                StatusText.Text = Ui("Health status report sent to printer.");
        }
        catch (Exception ex)
        {
            UiPrompt.Show(this, ex.Message, Ui("Print failed"), MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async Task RefreshHealthStatusReportAsync(bool force)
    {
        if (_healthStatusBusy && !force) return;
        _healthStatusCts?.Cancel();
        _healthStatusCts = new CancellationTokenSource();
        var token = _healthStatusCts.Token;
        _healthStatusBusy = true;
        SetHealthStatusBusy(true);

        try
        {
            if (HealthStatusDeviceName is not null)
                HealthStatusDeviceName.Text = "…";
            if (HealthStatusLocalIp is not null)
                HealthStatusLocalIp.Text = "…";
            if (HealthStatusWanIp is not null)
                HealthStatusWanIp.Text = Ui("Looking up WAN IP…");
            if (HealthStatusScoreText is not null)
                HealthStatusScoreText.Text = Ui("Checking…");
            if (HealthStatusGeneratedText is not null)
                HealthStatusGeneratedText.Text = "";

            string deviceName = Environment.MachineName;
            try { deviceName = MachineIdentityReader.ReadFast().DeviceName; } catch { /* keep MachineName */ }

            var local = LocalNetworkReader.Read();
            if (HealthStatusDeviceName is not null)
                HealthStatusDeviceName.Text = deviceName;
            if (HealthStatusLocalIp is not null)
                HealthStatusLocalIp.Text = local.LocalIp;

            var defenderTask = DefenderStatusReader.ReadAsync();
            var firewallTask = FirewallStatusReader.ReadAsync();
            var drivesTask = DriveHealthReader.ReadAsync(token);
            var internetTask = HealthStatusAssessor.ProbeInternetAsync(token);
            var wanTask = WanIpLookup.LookupAsync(token);
            var win11Task = Task.Run(Windows11Eligibility.Evaluate, token);

            await Task.WhenAll(defenderTask, firewallTask, drivesTask, internetTask, wanTask, win11Task)
                .ConfigureAwait(true);
            token.ThrowIfCancellationRequested();

            var wan = wanTask.Result;
            if (HealthStatusWanIp is not null)
            {
                HealthStatusWanIp.Text = string.IsNullOrWhiteSpace(wan.Ip)
                    ? Ui("Unavailable")
                    : wan.Ip!;
            }

            // Windows/driver inventory: last finished WUA search this session (including empty).
            // Application inventory: applied WinGet scan or on-disk cache (including empty) — never
            // treat a WinGet-only scan as making Windows Update inventory known.
            bool windowsInventoryKnown =
                UpdateExpress.Services.Security.WindowsUpdateSearchMemory.Last is not null;
            bool applicationInventoryKnown =
                _appliedWingetCacheAt is not null
                || UpdateExpress.Services.WingetAvailableCache.TryRead(out _, out _, out _);
            var (internetOk, internetDetail) = internetTask.Result;

            var input = new HealthStatusInputs(
                DeviceName: deviceName,
                LocalIp: local.LocalIp,
                WanIp: wan.Ip,
                Defender: defenderTask.Result,
                FirewallProfiles: firewallTask.Result,
                PendingUpdates: _pendingSnapshot.ToList(),
                ApplicationUpdateCount: AppEntries.Count,
                Drives: drivesTask.Result,
                InternetOk: internetOk,
                InternetDetail: internetDetail,
                OsSupport: WindowsSupportReader.Read(),
                Windows11: win11Task.Result,
                WindowsInventoryKnown: windowsInventoryKnown,
                ApplicationInventoryKnown: applicationInventoryKnown);

            var report = HealthStatusAssessor.Build(input);
            _healthStatusReport = report;
            _windows11Decision ??= win11Task.Result;
            ApplyHealthStatusReport(report);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Superseded by a newer refresh.
        }
        catch (Exception ex)
        {
            AgentLog.Write("Health status report failed: " + ex.Message);
            if (HealthStatusScoreText is not null)
                HealthStatusScoreText.Text = Ui("Status check failed: ") + ex.Message;
        }
        finally
        {
            _healthStatusBusy = false;
            SetHealthStatusBusy(false);
        }
    }

    private void SetHealthStatusBusy(bool busy)
    {
        if (HealthStatusRefreshButton is not null)
            HealthStatusRefreshButton.IsEnabled = !busy;
        if (HealthStatusPdfButton is not null)
            HealthStatusPdfButton.IsEnabled = !busy && _healthStatusReport is not null;
        if (HealthStatusPrintButton is not null)
            HealthStatusPrintButton.IsEnabled = !busy && _healthStatusReport is not null;
    }

    private void ApplyHealthStatusReport(HealthStatusReport report)
    {
        if (HealthStatusDeviceName is not null)
            HealthStatusDeviceName.Text = report.Identity.DeviceName;
        if (HealthStatusLocalIp is not null)
            HealthStatusLocalIp.Text = report.Identity.LocalIp;
        if (HealthStatusWanIp is not null)
        {
            HealthStatusWanIp.Text = string.IsNullOrWhiteSpace(report.Identity.WanIp)
                ? Ui("Unavailable")
                : report.Identity.WanIp!;
        }

        if (HealthStatusScoreText is not null)
        {
            HealthStatusScoreText.Text = UiFormat("Overall score: {0} / 100", report.OverallScore);
            HealthStatusScoreText.Foreground = new System.Windows.Media.SolidColorBrush(ScoreColor(report.OverallScore));
        }

        if (HealthStatusGeneratedText is not null)
            HealthStatusGeneratedText.Text = Ui("Generated") + ": " + report.GeneratedAt.ToString("yyyy-MM-dd HH:mm:ss");

        HealthStatusRows.Clear();
        foreach (var item in report.Items)
            HealthStatusRows.Add(ToRowVm(item));

        if (HealthStatusPdfButton is not null)
            HealthStatusPdfButton.IsEnabled = true;
        if (HealthStatusPrintButton is not null)
            HealthStatusPrintButton.IsEnabled = true;
    }

    private HealthStatusRowVm ToRowVm(HealthStatusItem item)
    {
        string detail = item.DetailArgs is { Length: > 0 }
            ? UiFormat(item.DetailKey, item.DetailArgs)
            : Ui(item.DetailKey);
        string recommendation = "";
        if (!string.IsNullOrWhiteSpace(item.RecommendationKey))
        {
            recommendation = item.RecommendationArgs is { Length: > 0 }
                ? UiFormat(item.RecommendationKey, item.RecommendationArgs)
                : Ui(item.RecommendationKey);
        }

        var brush = new System.Windows.Media.SolidColorBrush(LevelColor(item.Level));
        return new HealthStatusRowVm
        {
            Title = Ui(item.TitleKey),
            Status = Ui(item.StatusKey),
            Detail = detail,
            Recommendation = string.IsNullOrEmpty(recommendation) ? "" : Ui("Recommendation") + ": " + recommendation,
            StatusBrush = brush,
            StripeBrush = brush,
            RecommendationVisibility = string.IsNullOrEmpty(recommendation) ? Visibility.Collapsed : Visibility.Visible
        };
    }

    private void RefreshHealthStatusChrome()
    {
        if (HealthStatusHeading is not null)
            HealthStatusHeading.Text = Ui("Health Check status");
        if (HealthStatusIdentityHeading is not null)
            HealthStatusIdentityHeading.Text = Ui("This report is for");
        if (HealthStatusDeviceNameLabel is not null)
            HealthStatusDeviceNameLabel.Text = Ui("Device name");
        if (HealthStatusLocalIpLabel is not null)
            HealthStatusLocalIpLabel.Text = Ui("Local IP");
        if (HealthStatusWanIpLabel is not null)
            HealthStatusWanIpLabel.Text = Ui("WAN IP");
        if (HealthStatusRefreshButton is not null)
            HealthStatusRefreshButton.Content = Ui("Refresh status");
        if (HealthStatusPdfButton is not null)
            HealthStatusPdfButton.Content = Ui("Save as PDF");
        if (HealthStatusPrintButton is not null)
            HealthStatusPrintButton.Content = Ui("Print");
        if (_healthStatusReport is not null)
            ApplyHealthStatusReport(_healthStatusReport);
    }

    private FlowDocument BuildHealthStatusFlowDocument(HealthStatusReport report)
    {
        var doc = new FlowDocument
        {
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI Variable Text, Segoe UI"),
            FontSize = 12,
            PagePadding = new Thickness(48),
            Background = new System.Windows.Media.SolidColorBrush(
                (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#F7F7F7")!)
        };

        var header = new Paragraph(new Run(Ui("Update Express") + " — " + Ui("Health Check status")))
        {
            FontSize = 16,
            FontWeight = FontWeights.SemiBold,
            Foreground = new System.Windows.Media.SolidColorBrush(
                (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#005FB8")!)
        };
        doc.Blocks.Add(header);

        doc.Blocks.Add(new Paragraph(new Run(Ui("Generated") + ": " + report.GeneratedAt.ToString("yyyy-MM-dd HH:mm:ss zzz")))
        {
            Foreground = new System.Windows.Media.SolidColorBrush(
                (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#5D5D5D")!),
            Margin = new Thickness(0, 0, 0, 8)
        });

        var identity = new Paragraph();
        identity.Inlines.Add(new Bold(new Run(Ui("Device name") + ": ")));
        identity.Inlines.Add(new Run(report.Identity.DeviceName + "\n"));
        identity.Inlines.Add(new Bold(new Run(Ui("Local IP") + ": ")));
        identity.Inlines.Add(new Run(report.Identity.LocalIp + "\n"));
        identity.Inlines.Add(new Bold(new Run(Ui("WAN IP") + ": ")));
        identity.Inlines.Add(new Run(string.IsNullOrWhiteSpace(report.Identity.WanIp) ? Ui("Unavailable") : report.Identity.WanIp!));
        identity.Margin = new Thickness(0, 0, 0, 12);
        doc.Blocks.Add(identity);

        doc.Blocks.Add(new Paragraph(new Run(UiFormat("Overall score: {0} / 100", report.OverallScore)))
        {
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = new System.Windows.Media.SolidColorBrush(ScoreColor(report.OverallScore)),
            Margin = new Thickness(0, 0, 0, 12)
        });

        foreach (var item in report.Items)
        {
            var row = ToRowVm(item);
            var title = new Paragraph();
            title.Inlines.Add(new Bold(new Run(row.Title + " — ")));
            title.Inlines.Add(new Run(row.Status) { Foreground = row.StatusBrush, FontWeight = FontWeights.SemiBold });
            title.Margin = new Thickness(0, 8, 0, 0);
            doc.Blocks.Add(title);
            doc.Blocks.Add(new Paragraph(new Run(row.Detail))
            {
                Foreground = new System.Windows.Media.SolidColorBrush(
                    (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#5D5D5D")!),
                Margin = new Thickness(0, 0, 0, 0)
            });
            if (row.RecommendationVisibility == Visibility.Visible)
            {
                doc.Blocks.Add(new Paragraph(new Run(row.Recommendation))
                {
                    Foreground = row.StatusBrush,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, 0, 0, 4)
                });
            }
        }

        return doc;
    }

    private static System.Windows.Media.Color LevelColor(HealthStatusLevel level) => level switch
    {
        HealthStatusLevel.Good => (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#008B68")!,
        HealthStatusLevel.Warning => (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#B7791F")!,
        HealthStatusLevel.Critical => (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#C62828")!,
        _ => (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#9099A6")!
    };

    private static System.Windows.Media.Color ScoreColor(int score) =>
        score >= 80 ? LevelColor(HealthStatusLevel.Good)
        : score >= 50 ? LevelColor(HealthStatusLevel.Warning)
        : LevelColor(HealthStatusLevel.Critical);
}
