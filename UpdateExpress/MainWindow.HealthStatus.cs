using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Microsoft.Win32;
using UpdateExpress.Services;
using UpdateExpress.Services.Health;

namespace UpdateExpress;

public partial class MainWindow
{
    private HealthStatusReport? _healthStatusReport;
    private CancellationTokenSource? _healthStatusCts;
    private bool _healthStatusBusy;
    private bool _includeInternetTest;
    private int _internetEmployeeCount = 1;

    /// <summary>Bound rows for the Helsesjekk status ItemsControl (already localized).</summary>
    public ObservableCollection<HealthStatusRowVm> HealthStatusRows { get; } = new();

    /// <summary>Bound PC-information sections for page 1 of the report.</summary>
    public ObservableCollection<HealthPcSectionVm> HealthPcSections { get; } = new();

    /// <summary>Bound internet activity guidance rows for page 3.</summary>
    public ObservableCollection<HealthInternetActivityVm> HealthInternetActivities { get; } = new();

    /// <summary>Bound improvement recommendations at the end of the report.</summary>
    public ObservableCollection<string> HealthImprovementRows { get; } = new();

    /// <summary>Last 10 internet measurements shown on the report and Internet test window.</summary>
    public ObservableCollection<HealthInternetHistoryVm> HealthInternetHistoryRows { get; } = new();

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

    public sealed class HealthPcFieldVm
    {
        public string Label { get; init; } = "";
        public string Value { get; init; } = "";
    }

    public sealed class HealthPcSectionVm
    {
        public string Title { get; init; } = "";
        public ObservableCollection<HealthPcFieldVm> Fields { get; init; } = new();
    }

    public sealed class HealthInternetActivityVm
    {
        public string Title { get; init; } = "";
        public string Rating { get; init; } = "";
        public string Guidance { get; init; } = "";
        public System.Windows.Media.Brush RatingBrush { get; init; } = System.Windows.Media.Brushes.Gray;
    }

    public sealed class HealthInternetHistoryVm
    {
        public string When { get; init; } = "";
        public string Download { get; init; } = "";
        public string Upload { get; init; } = "";
        public string IdlePing { get; init; } = "";
        public string Score { get; init; } = "";
    }

    private async void HealthStatusRefresh_Click(object sender, RoutedEventArgs e) =>
        await RefreshHealthStatusReportAsync(force: true, promptForInternet: true);

    private void HealthStatusPdf_Click(object sender, RoutedEventArgs e)
    {
        if (_healthStatusReport is null)
        {
            UiPrompt.Show(this, Ui("Run the health status check first."), Ui("Health Check status"),
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dialog = new HealthReportDialog(
            _healthStatusReport,
            _schedule.Language,
            _includeInternetTest,
            async (options, token) =>
            {
                _includeInternetTest = options.IncludeInternetTest;
                await RefreshHealthStatusReportAsync(force: true, promptForInternet: false, cancellationToken: token);
                return token.IsCancellationRequested ? null : _healthStatusReport;
            })
        { Owner = this };
        dialog.ShowDialog();
        if (dialog.Saved && StatusText is not null)
            StatusText.Text = Ui("Health status report saved as PDF.");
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

    /// <summary>
    /// Asks Yes/No for an internet test (and employee count when Yes) before building the report.
    /// Returns false if the user cancels the employee-count prompt.
    /// </summary>
    private bool PromptHealthReportOptions()
    {
        var include = UiPrompt.Show(this,
            Ui("Include an Internet test in this Health Check report?"),
            Ui("Health Check status"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.Yes);

        _includeInternetTest = include == MessageBoxResult.Yes;
        if (!_includeInternetTest)
        {
            _internetEmployeeCount = 1;
            return true;
        }

        int? employees = AppNumberPrompt.Ask(
            this,
            "Users sharing this network",
            "How many users or employees share this network? Default is 1. The score uses shared bandwidth and latency under load.",
            defaultValue: _internetEmployeeCount > 0 ? _internetEmployeeCount : 1);
        if (employees is null)
            return false;

        _internetEmployeeCount = InternetTestAssessor.ClampEmployees(employees.Value);
        return true;
    }

    private async Task RefreshHealthStatusReportAsync(bool force, bool promptForInternet = false, CancellationToken cancellationToken = default)
    {
        if (_healthStatusBusy && !force) return;
        if (cancellationToken.IsCancellationRequested) return;

        if (promptForInternet || _healthStatusReport is null)
        {
            if (!PromptHealthReportOptions())
                return;
        }

        _healthStatusCts?.Cancel();
        _healthStatusCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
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
            if (HealthStatusInternetPanel is not null)
                HealthStatusInternetPanel.Visibility = Visibility.Collapsed;

            string deviceName = Environment.MachineName;
            MachineIdentityReader.Identity identity;
            try
            {
                identity = MachineIdentityReader.ReadFast();
                deviceName = identity.DeviceName;
            }
            catch
            {
                identity = new("—", "—", "—", "—", deviceName);
            }

            var local = LocalNetworkReader.Read();
            if (HealthStatusDeviceName is not null)
                HealthStatusDeviceName.Text = deviceName;
            if (HealthStatusLocalIp is not null)
                HealthStatusLocalIp.Text = local.LocalIp;

            RefreshUptime();
            var os = WindowsSupportReader.Read();
            string build = WindowsBuildNumber();
            string uptimeText = UptimeValue?.Text ?? "—";

            var defenderTask = DefenderStatusReader.ReadAsync(token);
            var firewallTask = FirewallStatusReader.ReadAsync(token);
            var drivesTask = DriveHealthReader.ReadAsync(token);
            var internetTask = HealthStatusAssessor.ProbeInternetAsync(token);
            var wanTask = WanIpLookup.LookupAsync(token);
            var win11Task = Task.Run(Windows11Eligibility.Evaluate, token);
            var hardwareTask = PcHardwareSession.RefreshAsync(token);

            await Task.WhenAll(defenderTask, firewallTask, drivesTask, internetTask, wanTask, win11Task, hardwareTask)
                .ConfigureAwait(true);
            token.ThrowIfCancellationRequested();
            _thisPcView?.ShowHardware(hardwareTask.Result);

            var wan = wanTask.Result;
            if (HealthStatusWanIp is not null)
            {
                HealthStatusWanIp.Text = string.IsNullOrWhiteSpace(wan.Ip)
                    ? Ui("Unavailable")
                    : wan.Ip!;
            }

            bool norwegian = _schedule.Language == "no";
            var hardwareDisplay = PcHardwareReader.Describe(hardwareTask.Result, norwegian);
            var pcInfo = PcInfoSnapshot.Build(identity, os.Name, build, uptimeText, local, hardwareDisplay);

            NetworkInternetResult? internetResult = null;
            if (_includeInternetTest)
            {
                if (HealthStatusScoreText is not null)
                    HealthStatusScoreText.Text = Ui("Running Internet test…");
                if (HealthStatusGeneratedText is not null)
                    HealthStatusGeneratedText.Text = Ui("Measuring download, upload, and latency…");

                var progress = new Progress<NetworkInternetProgress>(p =>
                {
                    if (HealthStatusGeneratedText is null) return;
                    int expected = Math.Max(1, p.ExpectedSamples);
                    int percent = (int)Math.Clamp(p.CompletedSamples * 100.0 / expected, 0, 100);
                    HealthStatusGeneratedText.Text = UiFormat("Internet test: {0}%", percent);
                });

                try
                {
                    internetResult = await NetworkInternetTest.RunAsync(progress, token).ConfigureAwait(true);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    internetResult = new NetworkInternetResult { Error = ex.Message };
                }
            }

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
                OsSupport: os,
                Windows11: win11Task.Result,
                WindowsInventoryKnown: windowsInventoryKnown,
                ApplicationInventoryKnown: applicationInventoryKnown,
                PcInfo: pcInfo,
                InternetTestResult: internetResult,
                InternetEmployeeCount: _internetEmployeeCount,
                IncludeInternetTest: _includeInternetTest);

            HealthAssessmentInputs assessmentInputs;
            try
            {
                assessmentInputs = await HealthLiveCollector.CollectAsync(
                        input, identity, wan.Provider, token, hardwareTask.Result, norwegian ? "no" : "en")
                    .ConfigureAwait(true);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                assessmentInputs = new HealthAssessmentInputs
                {
                    Legacy = input,
                    Machine = identity,
                    Hardware = hardwareTask.Result,
                    Language = norwegian ? "no" : "en"
                };
            }

            token.ThrowIfCancellationRequested();
            var report = HealthStatusAssessor.Build(assessmentInputs);
            token.ThrowIfCancellationRequested();
            _healthStatusReport = report;
            _windows11Decision ??= win11Task.Result;

            if (internetResult is { Succeeded: true })
            {
                NetworkInternetHistoryStore.Remember(
                    internetResult,
                    wanIp: wan.Ip,
                    isp: wan.Provider,
                    employeeCount: _internetEmployeeCount,
                    sharedScore: report.InternetTest?.Score);
            }

            ApplyHealthStatusReport(report);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Cancelled or superseded. Keep the previous report and do not apply a late result.
            if (_healthStatusReport is not null)
                ApplyHealthStatusReport(_healthStatusReport);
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

        var score = report.Assessment?.Score;
        if (HealthStatusScoreText is not null)
        {
            bool preliminary = score?.SystemHealthScore is int && score.CoveragePercent < 100;
            HealthStatusScoreText.Text = score?.SystemHealthScore is int systemScore
                ? UiFormat(preliminary
                    ? "System Health Score: {0} / 100 – preliminary result"
                    : "System Health Score: {0} / 100", systemScore)
                : Ui("System Health Score: Not calculated");
            HealthStatusScoreText.Foreground = new System.Windows.Media.SolidColorBrush(
                preliminary
                    ? System.Windows.Media.Color.FromRgb(0x64, 0x74, 0x8B)
                    : ScoreColor(score?.SystemHealthScore ?? 0));
        }

        if (HealthStatusCoverageText is not null)
            HealthStatusCoverageText.Text = UiFormat("Health Check Coverage: {0} %",
                (score?.CoveragePercent ?? 0).ToString("0", CultureInfo.CurrentCulture));
        if (HealthStatusInternetScoreSummaryText is not null)
        {
            HealthStatusInternetScoreSummaryText.Text = report.InternetTest is { } netScore
                ? UiFormat("Internet Performance Score: {0} / 100", netScore.Score)
                : Ui("Internet Performance Score: Not checked");
        }
        if (HealthStatusOverallText is not null)
            HealthStatusOverallText.Text = Ui("Overall status") + ": " +
                Ui(HealthStatusPresentation.OverallKey(score?.OverallStatus ?? HealthOverallStatus.NotCalculated));
        if (HealthStatusCompletedText is not null && score is not null)
            HealthStatusCompletedText.Text = UiFormat("Controls completed: {0} of {1}", score.CompletedCount, score.RelevantCount);
        if (HealthStatusCategoryText is not null)
        {
            HealthStatusCategoryText.Text = score is null
                ? ""
                : string.Join("   ", score.Categories.Select(category =>
                    Ui(CategoryLabel(category.Category)) + " " +
                    (category.Score is int value ? value + "/100" : Ui("Not calculated"))));
        }

        if (HealthStatusGeneratedText is not null)
            HealthStatusGeneratedText.Text = Ui("Generated") + ": " + report.GeneratedAt.ToString("dd.MM.yyyy HH:mm:ss");

        ApplyPcInfoSection(report.PcInfo);
        HealthStatusRows.Clear();
        foreach (var item in report.Items)
            HealthStatusRows.Add(ToRowVm(item, report.Assessment));

        ApplyInternetSection(report.InternetTest);
        ApplyImprovements(report);

        if (HealthStatusPdfButton is not null)
            HealthStatusPdfButton.IsEnabled = true;
        if (HealthStatusPrintButton is not null)
            HealthStatusPrintButton.IsEnabled = true;
    }

    private void ApplyPcInfoSection(PcInfoSnapshot? pc)
    {
        HealthPcSections.Clear();
        if (pc is null)
        {
            if (HealthStatusPcInfoPanel is not null)
                HealthStatusPcInfoPanel.Visibility = Visibility.Collapsed;
            return;
        }

        foreach (var section in pc.Sections)
        {
            var vm = new HealthPcSectionVm { Title = Ui(section.TitleKey) };
            foreach (var field in section.Fields)
                vm.Fields.Add(new HealthPcFieldVm { Label = Ui(field.LabelKey), Value = field.Value });
            HealthPcSections.Add(vm);
        }

        if (HealthStatusPcInfoPanel is not null)
            HealthStatusPcInfoPanel.Visibility = Visibility.Visible;
        if (HealthStatusPcInfoHeading is not null)
            HealthStatusPcInfoHeading.Text = Ui("PC information");
    }

    private void ApplyInternetSection(InternetSpeedAssessment? net)
    {
        HealthInternetActivities.Clear();
        HealthInternetHistoryRows.Clear();

        if (net is null)
        {
            if (HealthStatusInternetPanel is not null)
                HealthStatusInternetPanel.Visibility = Visibility.Collapsed;
            return;
        }

        if (HealthStatusInternetPanel is not null)
            HealthStatusInternetPanel.Visibility = Visibility.Visible;
        if (HealthStatusInternetHeading is not null)
            HealthStatusInternetHeading.Text = Ui("Internet test");
        if (HealthStatusInternetUsersText is not null)
            HealthStatusInternetUsersText.Text = UiFormat("Users sharing this network: {0}", net.EmployeeCount);
        if (HealthStatusInternetScoreText is not null)
        {
            HealthStatusInternetScoreText.Text = UiFormat("Internet performance score: {0} / 100", net.Score)
                + " — " + Ui(net.StatusKey);
            HealthStatusInternetScoreText.Foreground =
                new System.Windows.Media.SolidColorBrush(ScoreColor(net.Score));
        }

        if (HealthStatusInternetDetailText is not null)
        {
            HealthStatusInternetDetailText.Text = net.DetailArgs is { Length: > 0 }
                ? UiFormat(net.DetailKey, net.DetailArgs)
                : Ui(net.DetailKey);
        }

        void SetMetric(TextBlock? block, string labelKey, string value)
        {
            if (block is null) return;
            block.Text = Ui(labelKey) + ": " + value;
        }

        SetMetric(HealthStatusInternetDownText, "Download",
            net.DownloadMbps is double d ? $"{d.ToString("0.##", CultureInfo.CurrentCulture)} Mbps" : "—");
        SetMetric(HealthStatusInternetUpText, "Upload",
            net.UploadMbps is double u ? $"{u.ToString("0.##", CultureInfo.CurrentCulture)} Mbps" : "—");
        SetMetric(HealthStatusInternetIdlePingText, "Idle ping", FormatMsUi(net.IdlePingMs));
        SetMetric(HealthStatusInternetDownLatText, "Download latency", FormatMsUi(net.DownloadLatencyMs));
        SetMetric(HealthStatusInternetUpLatText, "Upload latency", FormatMsUi(net.UploadLatencyMs));
        SetMetric(HealthStatusInternetJitterText, "Jitter", FormatMsUi(net.JitterMs));
        SetMetric(HealthStatusInternetLossText, "Packet loss",
            net.LossPercent is double loss
                ? loss.ToString("0.#", CultureInfo.CurrentCulture) + " %"
                : "—");

        foreach (var activity in net.Activities)
        {
            string guidance = activity.GuidanceArgs is { Length: > 0 }
                ? UiFormat(activity.GuidanceKey, activity.GuidanceArgs)
                : Ui(activity.GuidanceKey);
            var brush = new System.Windows.Media.SolidColorBrush(
                (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(
                    NetworkSpeedTest.ActivityColorHex(activity.Rating, dark: false))!);
            HealthInternetActivities.Add(new HealthInternetActivityVm
            {
                Title = Ui(activity.ActivityKey),
                Rating = activity.Rating + "/5",
                Guidance = guidance,
                RatingBrush = brush
            });
        }

        foreach (var entry in NetworkInternetHistoryStore.List())
        {
            HealthInternetHistoryRows.Add(new HealthInternetHistoryVm
            {
                When = entry.At.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                Download = entry.DownloadMbps is double downHist
                    ? downHist.ToString("0.##", CultureInfo.CurrentCulture)
                    : "—",
                Upload = entry.UploadMbps is double upHist
                    ? upHist.ToString("0.##", CultureInfo.CurrentCulture)
                    : "—",
                IdlePing = FormatMsUi(entry.IdlePingMs),
                Score = entry.SharedScore?.ToString(CultureInfo.InvariantCulture)
                    ?? entry.StabilityScore?.ToString(CultureInfo.InvariantCulture)
                    ?? "—"
            });
        }

        if (HealthStatusInternetHistoryHeading is not null)
            HealthStatusInternetHistoryHeading.Text = Ui("Last 10 measurements");
        if (HealthStatusInternetHistoryPanel is not null)
            HealthStatusInternetHistoryPanel.Visibility =
                HealthInternetHistoryRows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ApplyImprovements(HealthStatusReport report)
    {
        var improvements = report.Improvements;
        HealthImprovementRows.Clear();
        if (improvements is null || improvements.Count == 0)
        {
            if (HealthStatusImprovementsPanel is not null)
                HealthStatusImprovementsPanel.Visibility = Visibility.Collapsed;
            return;
        }

        foreach (var rec in improvements)
        {
            string prefix = "";
            if (report.Assessment?.Recommendations.FirstOrDefault(r => r.Key == rec.Key) is { } typed)
            {
                prefix = typed.Kind switch
                {
                    HealthRecommendationKind.CriticalAction => Ui("Critical actions") + ": ",
                    HealthRecommendationKind.RecommendedAction => Ui("Recommended actions") + ": ",
                    HealthRecommendationKind.Preventive => Ui("Preventive maintenance") + ": ",
                    _ => Ui("Information") + ": "
                };
            }
            HealthImprovementRows.Add(prefix + (rec.Args is { Length: > 0 }
                ? UiFormat(rec.Key, rec.Args)
                : Ui(rec.Key)));
        }

        if (HealthStatusImprovementsPanel is not null)
            HealthStatusImprovementsPanel.Visibility = Visibility.Visible;
        if (HealthStatusImprovementsHeading is not null)
            HealthStatusImprovementsHeading.Text = Ui("Recommendations");
    }

    private static string FormatLifecycleDate(string value)
    {
        if (!DateTime.TryParseExact(value, "dd MMMM yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return value;
        return AppLanguage.IsNorwegian
            ? date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)
            : date.ToString("dd MMM yyyy", CultureInfo.GetCultureInfo("en-GB"));
    }

    private string FormatMsUi(double? ms) =>
        ms is double value
            ? value.ToString("0.#", CultureInfo.CurrentCulture) + " ms"
            : "—";

    private HealthStatusRowVm ToRowVm(HealthStatusItem item, HealthAssessmentSnapshot? snapshot = null)
    {
        object[]? detailArgs = HealthHardwareReadings.DetailArgs(item, snapshot, _schedule.Language == "no") ?? item.DetailArgs;
        if (detailArgs is { Length: > 0 })
        {
            detailArgs = detailArgs.Select(arg => arg is string text ? FormatLifecycleDate(text) : arg).ToArray();
        }
        string detail = detailArgs is { Length: > 0 }
            ? UiFormat(item.DetailKey, detailArgs)
            : Ui(item.DetailKey);
        string recommendation = "";
        if (!string.IsNullOrWhiteSpace(item.RecommendationKey))
        {
            recommendation = item.RecommendationArgs is { Length: > 0 }
                ? UiFormat(item.RecommendationKey, item.RecommendationArgs)
                : Ui(item.RecommendationKey);
        }

        var brush = new System.Windows.Media.SolidColorBrush(StatusColor(item.StatusKey));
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
        if (HealthStatusPcInfoHeading is not null)
            HealthStatusPcInfoHeading.Text = Ui("PC information");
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
        if (HealthStatusInternetHeading is not null)
            HealthStatusInternetHeading.Text = Ui("Internet test");
        if (HealthStatusInternetHistoryHeading is not null)
            HealthStatusInternetHistoryHeading.Text = Ui("Last 10 measurements");
        if (HealthStatusImprovementsHeading is not null)
            HealthStatusImprovementsHeading.Text = Ui("Recommendations");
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

        void Heading(string text, double size = 16, bool breakPageBefore = false)
        {
            doc.Blocks.Add(new Paragraph(new Run(text))
            {
                FontSize = size,
                FontWeight = FontWeights.SemiBold,
                Foreground = new System.Windows.Media.SolidColorBrush(
                    (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#005FB8")!),
                Margin = new Thickness(0, breakPageBefore ? 0 : 12, 0, 8),
                BreakPageBefore = breakPageBefore
            });
        }

        // Page 1 content: PC information
        Heading(Ui("PC information"));
        if (report.PcInfo is { } pc)
        {
            foreach (var section in pc.Sections)
            {
                doc.Blocks.Add(new Paragraph(new Bold(new Run(Ui(section.TitleKey))))
                {
                    Margin = new Thickness(0, 8, 0, 2)
                });
                foreach (var field in section.Fields)
                {
                    var row = new Paragraph();
                    row.Inlines.Add(new Run(Ui(field.LabelKey) + ": ") { Foreground = System.Windows.Media.Brushes.DimGray });
                    row.Inlines.Add(new Run(field.Value));
                    row.Margin = new Thickness(0, 0, 0, 0);
                    doc.Blocks.Add(row);
                }
            }
        }

        // Page 2: status (forced page break so Print matches the PDF page order)
        Heading(Ui("Health Report"), breakPageBefore: true);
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

        var printScore = report.Assessment?.Score;
        string scoreLine = printScore?.SystemHealthScore is int printed
            ? UiFormat(printScore.CoveragePercent < 100
                ? "System Health Score: {0} / 100 – preliminary result"
                : "System Health Score: {0} / 100", printed)
            : Ui("System Health Score: Not calculated");
        doc.Blocks.Add(new Paragraph(new Run(scoreLine))
        {
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = new System.Windows.Media.SolidColorBrush(ScoreColor(printScore?.SystemHealthScore ?? 0)),
            Margin = new Thickness(0, 0, 0, 4)
        });
        if (printScore is not null)
        {
            doc.Blocks.Add(new Paragraph(new Run(
                UiFormat("Health Check Coverage: {0} %", printScore.CoveragePercent.ToString("0", CultureInfo.CurrentCulture))
                + "  ·  " + Ui("Overall status") + ": " + Ui(HealthStatusPresentation.OverallKey(printScore.OverallStatus))
                + "  ·  " + UiFormat("Controls completed: {0} of {1}", printScore.CompletedCount, printScore.RelevantCount)))
            {
                Margin = new Thickness(0, 0, 0, 12)
            });
        }

        foreach (var item in report.Items)
        {
            var row = ToRowVm(item, report.Assessment);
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

        if (report.InternetTest is { } net)
        {
            // Page 3: internet test (optional; own page like the PDF exporter)
            Heading(Ui("Internet test"), breakPageBefore: true);
            doc.Blocks.Add(new Paragraph(new Run(UiFormat("Users sharing this network: {0}", net.EmployeeCount))));
            doc.Blocks.Add(new Paragraph(new Run(UiFormat("Internet performance score: {0} / 100", net.Score)
                + " — " + Ui(net.StatusKey)))
            {
                FontWeight = FontWeights.SemiBold,
                Foreground = new System.Windows.Media.SolidColorBrush(ScoreColor(net.Score))
            });
            doc.Blocks.Add(new Paragraph(new Run(net.DetailArgs is { Length: > 0 }
                ? UiFormat(net.DetailKey, net.DetailArgs)
                : Ui(net.DetailKey))));
            foreach (var activity in net.Activities)
            {
                string guidance = activity.GuidanceArgs is { Length: > 0 }
                    ? UiFormat(activity.GuidanceKey, activity.GuidanceArgs)
                    : Ui(activity.GuidanceKey);
                doc.Blocks.Add(new Paragraph(new Run(
                    Ui(activity.ActivityKey) + " (" + activity.Rating + "/5): " + guidance)));
            }
        }

        if (report.Improvements is { Count: > 0 })
        {
            Heading(Ui("Recommendations"), size: 14);
            foreach (var rec in report.Improvements)
            {
                string text = rec.Args is { Length: > 0 } ? UiFormat(rec.Key, rec.Args) : Ui(rec.Key);
                doc.Blocks.Add(new Paragraph(new Run("• " + text)));
            }
        }

        return doc;
    }

    private static string CategoryLabel(HealthCheckCategory category) => category switch
    {
        HealthCheckCategory.Security => "Security and protection",
        HealthCheckCategory.WindowsUpdates => "Windows updates",
        HealthCheckCategory.Hardware => "Hardware health",
        HealthCheckCategory.ApplicationUpdates => "Application updates",
        HealthCheckCategory.DriversFirmware => "Drivers and firmware",
        _ => category.ToString()
    };

    private static System.Windows.Media.Color StatusColor(string statusKey) => statusKey switch
    {
        "Healthy" => (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#059669")!,
        "Should be followed up" => (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#D97706")!,
        "Requires action" => (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#DC2626")!,
        "Information" => (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#0866B5")!,
        _ => (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString("#64748B")!
    };

    private static System.Windows.Media.Color LevelColor(HealthStatusLevel level) => level switch
    {
        HealthStatusLevel.Good => StatusColor("Healthy"),
        HealthStatusLevel.Warning => StatusColor("Should be followed up"),
        HealthStatusLevel.Critical => StatusColor("Requires action"),
        _ => StatusColor("")
    };

    private static System.Windows.Media.Color ScoreColor(int score) =>
        score >= 80 ? LevelColor(HealthStatusLevel.Good)
        : score >= 60 ? LevelColor(HealthStatusLevel.Warning)
        : LevelColor(HealthStatusLevel.Critical);
}
