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
    private string? _healthQrPayload;
    private bool _healthQrVisible;
    private CancellationTokenSource? _healthStatusCts;
    private bool _healthStatusBusy;
    private bool _includeInternetTest;
    private int _internetEmployeeCount = 1;

    /// <summary>Bound detailed control results, matching the Extended PDF.</summary>
    public ObservableCollection<HealthScreenPresentation.CheckRow> HealthStatusRows { get; } = new();

    public ObservableCollection<HealthScreenPresentation.CategoryRow> HealthCategoryRows { get; } = new();
    public ObservableCollection<string> HealthRecommendationRows { get; } = new();
    public ObservableCollection<HealthScreenPresentation.ReadingRow> HealthReadingRows { get; } = new();
    public ObservableCollection<HealthScreenPresentation.CheckRow> HealthCompactCheckRows { get; } = new();
    public ObservableCollection<HealthScreenPresentation.Section> HealthSystemSections { get; } = new();
    public ObservableCollection<HealthScreenPresentation.FieldRow> HealthInternetMetricRows { get; } = new();

    /// <summary>Bound internet activity rows, matching the Extended PDF.</summary>
    public ObservableCollection<HealthScreenPresentation.ActivityRow> HealthInternetActivities { get; } = new();

    /// <summary>Last 5 internet measurements shown on the report and Internet test window.</summary>
    public ObservableCollection<HealthInternetHistoryVm> HealthInternetHistoryRows { get; } = new();

    public sealed class HealthInternetHistoryVm
    {
        public string When { get; init; } = "";
        public string Download { get; init; } = "";
        public string Upload { get; init; } = "";
        public string IdlePing { get; init; } = "";
        public string Score { get; init; } = "";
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

        var dialog = new HealthReportDialog(
            _healthStatusReport,
            _schedule.Language,
            _includeInternetTest,
            async (options, token) =>
            {
                _includeInternetTest = options.IncludeInternetTest;
                await RefreshHealthStatusReportAsync(
                    force: true,
                    internetChoiceAlreadyMade: true,
                    cancellationToken: token);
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
            "How many users or employees share this network? Default is 1. The score uses shared bandwidth and response time under load.",
            defaultValue: _internetEmployeeCount > 0 ? _internetEmployeeCount : 1);
        if (employees is null)
            return false;

        _internetEmployeeCount = InternetTestAssessor.ClampEmployees(employees.Value);
        return true;
    }

    private async Task RefreshHealthStatusReportAsync(
        bool force,
        bool internetChoiceAlreadyMade = false,
        CancellationToken cancellationToken = default)
    {
        if (_healthStatusBusy && !force) return;
        if (cancellationToken.IsCancellationRequested) return;

        // Every health check asks first, including a return visit after a previous test.
        // The PDF dialog already recorded the choice, so that path does not ask again.
        bool askedThisCheck = internetChoiceAlreadyMade;
        if (!internetChoiceAlreadyMade)
        {
            if (!PromptHealthReportOptions())
                return;
            askedThisCheck = true;
        }

        bool runInternetTest = HealthInternetTestPolicy.ShouldRunInternetTest(
            askedThisCheck,
            _includeInternetTest);

        _healthStatusCts?.Cancel();
        _healthStatusCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var token = _healthStatusCts.Token;
        _healthStatusBusy = true;
        SetHealthStatusBusy(true);

        try
        {
            ShowHealthStatusBusy(Ui("Checking…"));

            string deviceName = Environment.MachineName;
            MachineIdentityReader.Identity identity;
            try
            {
                identity = await Task.Run(MachineIdentityReader.ReadForHealthCheck, token).ConfigureAwait(true);
                deviceName = identity.DeviceName;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                identity = new("—", "—", "—", "—", deviceName);
            }

            var local = LocalNetworkReader.Read();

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
            bool norwegian = _schedule.Language == "no";
            var hardwareDisplay = PcHardwareReader.Describe(hardwareTask.Result, norwegian);
            var pcInfo = PcInfoSnapshot.Build(identity, os.Name, build, uptimeText, local, hardwareDisplay);

            NetworkInternetResult? internetResult = null;
            if (runInternetTest)
            {
                ShowHealthInternetLiveView();

                var progress = new Progress<NetworkInternetProgress>(p =>
                {
                    _healthInternetLiveView?.ApplyHostedLiveProgress(p);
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
                finally
                {
                    HideHealthInternetLiveView();
                }

                token.ThrowIfCancellationRequested();
                ShowHealthStatusBusy(Ui("Checking…"));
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
                IncludeInternetTest: runInternetTest,
                MachineTag: MachineTag.Load());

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
            HideHealthInternetLiveView();
            // Cancelled or superseded. Keep the previous report and do not apply a late result.
            if (_healthStatusReport is not null)
                ApplyHealthStatusReport(_healthStatusReport);
        }
        catch (Exception ex)
        {
            HideHealthInternetLiveView();
            AgentLog.Write("Health status report failed: " + ex.Message);
            ShowHealthStatusBusy(Ui("Status check failed: ") + ex.Message);
        }
        finally
        {
            HideHealthInternetLiveView();
            _healthStatusBusy = false;
            SetHealthStatusBusy(false);
        }
    }

    /// <summary>Show the dedicated internet-test live view while Helsesjekk measures the connection.</summary>
    private void ShowHealthInternetLiveView()
    {
        if (HealthStatusScoreText is not null)
        {
            HealthStatusScoreText.Text = "";
            HealthStatusScoreText.Visibility = Visibility.Collapsed;
        }
        if (HealthStatusGeneratedText is not null)
        {
            HealthStatusGeneratedText.Text = "";
            HealthStatusGeneratedText.Visibility = Visibility.Collapsed;
        }
        if (HealthStatusReportBody is not null)
            HealthStatusReportBody.Visibility = Visibility.Collapsed;
        ApplyHealthQrVisibility();

        _healthInternetLiveView ??= new NetworkInternetView(this);
        _healthInternetLiveView.ApplyLanguage(_schedule.Language == "no");
        _healthInternetLiveView.ApplyAppearance();
        _healthInternetLiveView.BeginHostedLiveDisplay();
        if (HealthStatusInternetLiveHost is not null)
        {
            HealthStatusInternetLiveHost.Content = _healthInternetLiveView;
            HealthStatusInternetLiveHost.Visibility = Visibility.Visible;
        }
    }

    private void HideHealthInternetLiveView()
    {
        _healthInternetLiveView?.EndHostedLiveDisplay();
        if (HealthStatusInternetLiveHost is not null)
        {
            HealthStatusInternetLiveHost.Content = null;
            HealthStatusInternetLiveHost.Visibility = Visibility.Collapsed;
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

    private void ShowHealthStatusBusy(string status, string detail = "")
    {
        if (HealthStatusScoreText is not null)
        {
            HealthStatusScoreText.Text = status;
            HealthStatusScoreText.Visibility = Visibility.Visible;
        }
        if (HealthStatusGeneratedText is not null)
        {
            HealthStatusGeneratedText.Text = detail;
            HealthStatusGeneratedText.Visibility = string.IsNullOrEmpty(detail) ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    private void ApplyHealthStatusReport(HealthStatusReport report)
    {
        var snapshot = report.Assessment ?? HealthAssessmentService.AssessLegacy(ToLegacyInputs(report));
        var screen = HealthScreenPresentation.Build(snapshot, _schedule.Language);

        if (HealthStatusScoreText is not null)
        {
            HealthStatusScoreText.Text = "";
            HealthStatusScoreText.Visibility = Visibility.Collapsed;
        }
        if (HealthStatusGeneratedText is not null)
        {
            HealthStatusGeneratedText.Text = "";
            HealthStatusGeneratedText.Visibility = Visibility.Collapsed;
        }
        HideHealthInternetLiveView();
        if (HealthStatusReportBody is not null)
            HealthStatusReportBody.Visibility = Visibility.Visible;

        ApplyHealthQr(snapshot);
        if (HealthStatusReportHeading is not null)
            HealthStatusReportHeading.Text = screen.ReportTitle;
        if (HealthStatusIdentityLine is not null)
            HealthStatusIdentityLine.Text = screen.IdentityLine;
        if (HealthStatusOverallText is not null)
        {
            HealthStatusOverallText.Text = screen.OverallStatus;
            HealthStatusOverallText.Foreground = BrushFrom(screen.OverallColorHex);
        }

        HealthStatusScoreRing?.Show(screen.ScoreRing.Value, screen.ScoreRing.ValueText, screen.ScoreRing.Label, screen.ScoreRing.ColorHex);
        HealthStatusCoverageRing?.Show(screen.CoverageRing.Value, screen.CoverageRing.ValueText, screen.CoverageRing.Label, screen.CoverageRing.ColorHex);
        HealthStatusInternetRing?.Show(screen.InternetRing.Value, screen.InternetRing.ValueText, screen.InternetRing.Label, screen.InternetRing.ColorHex);

        if (HealthStatusCompletedText is not null)
            HealthStatusCompletedText.Text = screen.CompletedText;
        if (HealthStatusCountsText is not null)
            HealthStatusCountsText.Text = screen.CountsText;
        if (HealthStatusReadingsHeading is not null)
            HealthStatusReadingsHeading.Text = screen.ReadingsHeading;
        if (HealthStatusCompactHeading is not null)
            HealthStatusCompactHeading.Text = screen.CompactChecksHeading;
        if (HealthStatusDetailHeading is not null)
            HealthStatusDetailHeading.Text = screen.DetailChecksHeading;
        if (HealthStatusSystemHeading is not null)
            HealthStatusSystemHeading.Text = screen.SystemHeading;
        if (HealthStatusDisclaimerText is not null)
            HealthStatusDisclaimerText.Text = screen.Disclaimer;
        if (HealthStatusBriefHeading is not null)
            HealthStatusBriefHeading.Text = screen.BriefHeading;
        if (HealthStatusBriefText is not null)
            HealthStatusBriefText.Text = screen.BriefText;

        Replace(HealthCategoryRows, screen.Categories);
        Replace(HealthRecommendationRows, screen.Recommendations);
        Replace(HealthReadingRows, screen.Readings);
        Replace(HealthCompactCheckRows, screen.CompactChecks);
        Replace(HealthStatusRows, screen.DetailChecks);
        Replace(HealthSystemSections, screen.SystemSections);

        ApplyInternetSection(screen.Internet);

        if (HealthStatusPdfButton is not null)
            HealthStatusPdfButton.IsEnabled = true;
        if (HealthStatusPrintButton is not null)
            HealthStatusPrintButton.IsEnabled = true;
    }

    private void ApplyHealthQr(HealthAssessmentSnapshot snapshot)
    {
        if (HealthStatusQrCaption is not null)
            HealthStatusQrCaption.Text = Ui("Health report QR");
        _healthQrVisible = !HealthQrView.ClosedByDefault;
        if (HealthStatusQrImage is null) return;
        try
        {
            _healthQrPayload = HealthQrPayload.Build(snapshot, includeIdentifyingInformation: true);
            ShowHealthQrImage(HealthStatusQrImage, _healthQrPayload, enlarged: false);
            HealthStatusQrImage.ToolTip = Ui("Click the QR code to enlarge it for scanning.");
            ApplyHealthQrVisibility();
        }
        catch
        {
            _healthQrPayload = null;
            _healthQrVisible = false;
            HealthStatusQrImage.Source = null;
            ApplyHealthQrVisibility();
        }
    }

    private void HealthStatusQrToggle_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_healthQrPayload)) return;
        _healthQrVisible = HealthQrView.Toggle(_healthQrVisible);
        ApplyHealthQrVisibility();
        if (_healthQrVisible && HealthStatusQrImage is not null)
            ShowHealthQrImage(HealthStatusQrImage, _healthQrPayload, enlarged: false);
    }

    private void ApplyHealthQrVisibility()
    {
        bool hasQr = !string.IsNullOrEmpty(_healthQrPayload);
        bool reportShown = HealthStatusReportBody?.Visibility == Visibility.Visible;
        bool showQr = hasQr && _healthQrVisible && reportShown;
        if (HealthStatusQrHost is not null)
            HealthStatusQrHost.Visibility = showQr ? Visibility.Visible : Visibility.Collapsed;
        if (HealthStatusQrPanel is not null)
            HealthStatusQrPanel.Visibility = showQr ? Visibility.Visible : Visibility.Collapsed;
        if (HealthStatusQrToggleButton is not null)
        {
            HealthStatusQrToggleButton.Visibility = hasQr && reportShown ? Visibility.Visible : Visibility.Collapsed;
            HealthStatusQrToggleButton.Content = Ui(HealthQrView.ButtonKey(_healthQrVisible));
        }
    }

    private void ShowHealthQrImage(System.Windows.Controls.Image image, string payload, bool enlarged)
    {
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(image.IsLoaded ? image : this);
        int modules = HealthQrCode.Modules(payload).GetLength(0);
        double availableDip = HealthStatusSection?.ActualWidth > 40
            ? HealthStatusSection.ActualWidth - 24
            : HealthQrCode.OnScreenMaxDip;
        double maxDip = enlarged
            ? Math.Max(320, SystemParameters.WorkArea.Width * 0.8)
            : Math.Min(HealthQrCode.OnScreenMaxDip, Math.Max(240, availableDip));
        int ppm = HealthQrCode.ChoosePixelsPerModule(
            modules,
            dpi.DpiScaleX,
            maxDip,
            enlarged ? HealthQrCode.EnlargedPixelsPerModule : HealthQrCode.PreferredPixelsPerModule);
        var bitmap = HealthQrCode.ToBitmap(payload, ppm, dpi.DpiScaleX);
        image.Source = bitmap;
        image.Width = HealthQrCode.DisplayDip(modules, ppm, dpi.DpiScaleX);
        image.Height = image.Width;
        image.Stretch = System.Windows.Media.Stretch.None;
    }

    private void HealthStatusQr_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (string.IsNullOrEmpty(_healthQrPayload)) return;
        var image = new System.Windows.Controls.Image
        {
            SnapsToDevicePixels = true,
            UseLayoutRounding = true,
            Stretch = System.Windows.Media.Stretch.None
        };
        System.Windows.Media.RenderOptions.SetBitmapScalingMode(image, System.Windows.Media.BitmapScalingMode.NearestNeighbor);
        var window = new Window
        {
            Title = Ui("Health report QR"),
            Owner = this,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            Background = System.Windows.Media.Brushes.White,
            Content = new System.Windows.Controls.Border
            {
                Padding = new Thickness(16),
                Child = image
            }
        };
        window.Loaded += (_, _) => ShowHealthQrImage(image, _healthQrPayload, enlarged: true);
        window.ShowDialog();
    }

    private void ApplyInternetSection(HealthScreenPresentation.InternetBlock? internet)
    {
        HealthInternetActivities.Clear();
        HealthInternetMetricRows.Clear();
        HealthInternetHistoryRows.Clear();

        if (internet is null)
        {
            if (HealthStatusInternetPanel is not null)
                HealthStatusInternetPanel.Visibility = Visibility.Collapsed;
            FillInternetHistory();
            if (HealthStatusReportBody is not null && HealthInternetHistoryRows.Count > 0)
                HealthStatusReportBody.Visibility = Visibility.Visible;
            return;
        }

        if (HealthStatusInternetPanel is not null)
            HealthStatusInternetPanel.Visibility = Visibility.Visible;
        if (HealthStatusInternetHeading is not null)
            HealthStatusInternetHeading.Text = internet.Heading;
        if (HealthStatusInternetScoreText is not null)
        {
            HealthStatusInternetScoreText.Text = internet.ScoreText;
            HealthStatusInternetScoreText.Foreground = BrushFrom(internet.ScoreColorHex);
        }
        if (HealthStatusInternetStatusText is not null)
            HealthStatusInternetStatusText.Text = internet.StatusText;
        if (HealthStatusInternetDetailText is not null)
            HealthStatusInternetDetailText.Text = internet.ScoreNote;
        if (HealthStatusInternetActivityHeading is not null)
            HealthStatusInternetActivityHeading.Text = internet.ActivityHeading;
        if (HealthStatusInternetStabilityText is not null)
            HealthStatusInternetStabilityText.Text = internet.StabilityNote;

        Replace(HealthInternetMetricRows, internet.Metrics);
        Replace(HealthInternetActivities, internet.Activities);
        FillInternetHistory();
    }

    private void FillInternetHistory()
    {
        HealthInternetHistoryRows.Clear();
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
                IdlePing = entry.IdlePingMs is double ping
                    ? ping.ToString("0.#", CultureInfo.CurrentCulture) + " ms"
                    : "—",
                Score = entry.SharedScore?.ToString(CultureInfo.InvariantCulture)
                    ?? entry.StabilityScore?.ToString(CultureInfo.InvariantCulture)
                    ?? "—"
            });
        }

        ApplyInternetHistoryHeaders();
        if (HealthStatusInternetHistoryPanel is not null)
            HealthStatusInternetHistoryPanel.Visibility =
                HealthInternetHistoryRows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ApplyInternetHistoryHeaders()
    {
        if (HealthStatusInternetHistoryHeading is not null)
            HealthStatusInternetHistoryHeading.Text = Ui("Last 5 measurements");
        if (HealthStatusInternetHistoryWhenHeader is not null)
            HealthStatusInternetHistoryWhenHeader.Text = Ui("When");
        if (HealthStatusInternetHistoryDownHeader is not null)
            HealthStatusInternetHistoryDownHeader.Text = Ui("Download");
        if (HealthStatusInternetHistoryUpHeader is not null)
            HealthStatusInternetHistoryUpHeader.Text = Ui("Upload");
        if (HealthStatusInternetHistoryPingHeader is not null)
            HealthStatusInternetHistoryPingHeader.Text = Ui("Response time (without load)");
        if (HealthStatusInternetHistoryScoreHeader is not null)
            HealthStatusInternetHistoryScoreHeader.Text = Ui("Score");
    }

    private void RefreshHealthStatusChrome()
    {
        if (HealthStatusRefreshButton is not null)
            HealthStatusRefreshButton.Content = Ui("Refresh status");
        if (HealthStatusPdfButton is not null)
            HealthStatusPdfButton.Content = Ui("Save as PDF");
        if (HealthStatusPrintButton is not null)
            HealthStatusPrintButton.Content = Ui("Print");
        ApplyInternetHistoryHeaders();
        if (HealthStatusQrCaption is not null)
            HealthStatusQrCaption.Text = Ui("Health report QR");
        if (HealthStatusQrToggleButton is not null)
            HealthStatusQrToggleButton.Content = Ui(HealthQrView.ButtonKey(_healthQrVisible));
        _healthInternetLiveView?.ApplyLanguage(_schedule.Language == "no");
        if (_healthStatusReport is not null && HealthStatusInternetLiveHost?.Visibility != Visibility.Visible)
            ApplyHealthStatusReport(_healthStatusReport);
    }

    private FlowDocument BuildHealthStatusFlowDocument(HealthStatusReport report)
    {
        var snapshot = report.Assessment ?? HealthAssessmentService.AssessLegacy(ToLegacyInputs(report));
        var screen = HealthScreenPresentation.Build(snapshot, _schedule.Language);
        var doc = new FlowDocument
        {
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI Variable Text, Segoe UI"),
            FontSize = 12,
            PagePadding = new Thickness(48),
            Background = System.Windows.Media.Brushes.White
        };

        void Heading(string text, double size = 16)
        {
            doc.Blocks.Add(new Paragraph(new Run(text))
            {
                FontSize = size,
                FontWeight = FontWeights.SemiBold,
                Foreground = BrushFrom("#242424"),
                Margin = new Thickness(0, 12, 0, 6)
            });
        }

        void Line(string text, string? color = null, bool bold = false)
        {
            doc.Blocks.Add(new Paragraph(new Run(text))
            {
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = BrushFrom(color ?? "#242424"),
                Margin = new Thickness(0, 0, 0, 2)
            });
        }

        Heading(screen.ReportTitle, 22);
        Line(screen.IdentityLine, "#616161");
        Line(screen.OverallStatus, screen.OverallColorHex, bold: true);
        Line(screen.ScoreRing.Label + ": " + screen.ScoreRing.ValueText, screen.ScoreRing.ColorHex, bold: true);
        Line(screen.CoverageRing.Label + ": " + screen.CoverageRing.ValueText, screen.CoverageRing.ColorHex, bold: true);
        Line(screen.InternetRing.Label + ": " + screen.InternetRing.ValueText, screen.InternetRing.ColorHex, bold: true);
        Line(screen.CompletedText);
        Line(screen.CountsText);
        foreach (var category in screen.Categories)
            Line(category.Name + "    " + category.Score);

        Heading(screen.ReadingsHeading, 14);
        foreach (var reading in screen.Readings)
            Line(reading.Name + "    " + reading.Value + "    " + reading.Status, reading.StatusColorHex);

        Heading(screen.CompactChecksHeading, 14);
        foreach (var check in screen.CompactChecks)
            Line(check.Title + "    " + check.Status, check.StatusColorHex);

        Heading(screen.DetailChecksHeading, 18);
        foreach (var check in screen.DetailChecks)
        {
            Line(check.Title + "    " + check.Status, check.StatusColorHex, bold: true);
            if (!string.IsNullOrWhiteSpace(check.Detail))
                Line(check.Detail, "#616161");
        }

        Heading(screen.SystemHeading, 18);
        foreach (var section in screen.SystemSections)
        {
            if (!string.IsNullOrWhiteSpace(section.Title))
                Heading(section.Title, 14);
            foreach (var field in section.Fields)
                Line(field.Label + "    " + field.Value);
        }

        if (screen.Internet is { } internet)
        {
            Heading(internet.Heading, 18);
            Line(internet.ScoreText, internet.ScoreColorHex, bold: true);
            Line(internet.StatusText, "#616161");
            Line(internet.ScoreNote, "#616161");
            foreach (var metric in internet.Metrics)
                Line(metric.Label + "    " + metric.Value);
            Heading(internet.ActivityHeading, 14);
            if (internet.Activities.Count > 0)
                doc.Blocks.Add(ActivityTable(internet.Activities));
            Line(internet.StabilityNote, "#616161");
        }

        if (HealthInternetHistoryRows.Count > 0)
        {
            Heading(Ui("Last 5 measurements"), 14);
            Line(Ui("When") + "    " + Ui("Download") + "    " + Ui("Upload") + "    " + Ui("Response time (without load)") + "    " + Ui("Score"), bold: true);
            foreach (var row in HealthInternetHistoryRows)
                Line(row.When + "    " + row.Download + "    " + row.Upload + "    " + row.IdlePing + "    " + row.Score);
        }

        Line(screen.Disclaimer, "#616161");
        Heading(screen.BriefHeading, 16);
        foreach (var rec in screen.Recommendations)
            Line(rec);
        Line(screen.BriefText);
        return doc;
    }

    private Table ActivityTable(IReadOnlyList<HealthScreenPresentation.ActivityRow> activities)
    {
        var table = new Table { CellSpacing = 0, Margin = new Thickness(0, 0, 0, 4) };
        table.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
        table.Columns.Add(new TableColumn { Width = GridLength.Auto });
        table.Columns.Add(new TableColumn { Width = new GridLength(140) });
        var group = new TableRowGroup();
        foreach (var activity in activities)
        {
            var row = new TableRow();
            row.Cells.Add(ActivityCell(activity.Name, "#242424", TextAlignment.Left, bold: false));
            row.Cells.Add(ActivityCell(activity.Score, activity.ColorHex, TextAlignment.Right, bold: true));
            row.Cells.Add(ActivityCell(activity.Grade, activity.ColorHex, TextAlignment.Right, bold: true));
            group.Rows.Add(row);
        }
        table.RowGroups.Add(group);
        return table;
    }

    private static TableCell ActivityCell(string text, string color, TextAlignment align, bool bold) =>
        new(new Paragraph(new Run(text))
        {
            TextAlignment = align,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = BrushFrom(color),
            Margin = new Thickness(align == TextAlignment.Right ? 12 : 0, 0, 0, 2)
        });

    private static HealthStatusInputs ToLegacyInputs(HealthStatusReport report) =>
        new(report.Identity.DeviceName, report.Identity.LocalIp, report.Identity.WanIp, null,
            new Dictionary<string, bool?>(), Array.Empty<UpdateExpress.Models.UpdateEntry>(),
            0, Array.Empty<DriveHealthInfo>(), null, null,
            new WindowsSupportReader.Result("", "", "unknown", ""),
            null, false, false, report.PcInfo, null, null, report.IncludesInternetTest,
            report.Identity.MachineTag);

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> source)
    {
        target.Clear();
        foreach (var item in source)
            target.Add(item);
    }

    private static System.Windows.Media.Brush BrushFrom(string hex)
    {
        try
        {
            return (System.Windows.Media.Brush)new System.Windows.Media.BrushConverter().ConvertFromString(hex)!;
        }
        catch
        {
            return ShellChrome.TextUnknown;
        }
    }
}
