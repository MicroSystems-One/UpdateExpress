using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using UpdateExpress.Services;
using UpdateExpress.Services.Health;

namespace UpdateExpress;

public partial class HealthReportDialog : Window
{
    private readonly HealthStatusReport _report;
    private readonly string _language;
    private readonly Func<HealthReportOptions, CancellationToken, Task<HealthStatusReport?>>? _freshCheck;
    private CancellationTokenSource? _freshCts;
    private string? _lastPath;

    internal HealthReportOptions Options { get; private set; } = new();
    internal HealthStatusReport Report { get; private set; }
    internal bool Saved { get; private set; }

    internal HealthReportDialog(
        HealthStatusReport report,
        string language,
        bool internetAlreadyIncluded,
        Func<HealthReportOptions, CancellationToken, Task<HealthStatusReport?>>? freshCheck = null)
    {
        InitializeComponent();
        _report = report;
        Report = report;
        _language = language;
        _freshCheck = freshCheck;
        InternetCheck.IsChecked = internetAlreadyIncluded;
        SourceText.Text = AppLanguage.ForLanguage(
            internetAlreadyIncluded
                ? "This report uses the current health check and the internet measurement already included."
                : "This report uses the current health check. A new internet speed test starts only if you select Internet test and run a new check.",
            language);
        UiLocalizer.Apply(this, language);
    }

    private HealthReportOptions ReadOptions() => new()
    {
        Kind = StandardRadio.IsChecked == true ? HealthReportKind.Standard : HealthReportKind.Extended,
        IncludeSystemInformation = SystemCheck.IsChecked == true,
        IncludeSecurity = SecurityCheck.IsChecked == true,
        IncludeHardware = HardwareCheck.IsChecked == true,
        IncludeInternetTest = InternetCheck.IsChecked == true,
        IncludeRecommendations = RecommendationsCheck.IsChecked == true,
        IncludeIdentifyingInformation = IdentityCheck.IsChecked == true,
        RunFreshHealthCheck = FreshCheck.IsChecked == true
    };

    private async Task<HealthStatusReport?> EnsureReportAsync()
    {
        Options = ReadOptions();
        if (Options.RunFreshHealthCheck && _freshCheck is not null)
        {
            ProgressText.Text = AppLanguage.ForLanguage("Running health check…", _language);
            _freshCts?.Cancel();
            _freshCts = new CancellationTokenSource();
            var token = _freshCts.Token;
            HealthStatusReport? fresh;
            try
            {
                fresh = await _freshCheck(Options, token);
            }
            catch (OperationCanceledException)
            {
                fresh = null;
            }
            if (token.IsCancellationRequested || fresh is null)
            {
                ProgressText.Text = AppLanguage.ForLanguage("The health check was cancelled.", _language);
                return null;
            }
            Report = fresh;
        }
        else if (Options.IncludeInternetTest && Report.InternetTest is null)
        {
            ProgressText.Text = AppLanguage.ForLanguage(
                "Internet test was selected, but no measurement is available. Run a new health check and approve the internet test.",
                _language);
        }

        ProgressText.Text = AppLanguage.ForLanguage(
            Options.RunFreshHealthCheck
                ? "The report uses a new health check."
                : "The report uses existing measurements.",
            _language);
        return Report;
    }

    private async void Preview_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var report = await EnsureReportAsync();
            if (report is null) return;
            string path = Path.Combine(Path.GetTempPath(), "UpdateExpress-Helsesjekk-preview.pdf");
            HealthStatusPdfReport.Write(path, report, _language, Options);
            _lastPath = path;
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowExportError(ex);
        }
    }

    private async void Generate_Click(object sender, RoutedEventArgs e) => await SaveInternalAsync(choosePath: false);

    private async void Save_Click(object sender, RoutedEventArgs e) => await SaveInternalAsync(choosePath: true);

    private async Task SaveInternalAsync(bool choosePath)
    {
        try
        {
            var report = await EnsureReportAsync();
            if (report is null) return;
            var snapshot = report.Assessment ?? HealthAssessmentService.AssessLegacy(
                new HealthStatusInputs(report.Identity.DeviceName, report.Identity.LocalIp, report.Identity.WanIp,
                    null, new Dictionary<string, bool?>(), Array.Empty<UpdateExpress.Models.UpdateEntry>(),
                    0, Array.Empty<DriveHealthInfo>(), null, null,
                    new WindowsSupportReader.Result("", "", "unknown", ""), null, false, false,
                    MachineTag: report.Identity.MachineTag));
            string suggested = HealthReportPrivacy.FileName(snapshot, Options, _language);
            string path;
            if (choosePath)
            {
                var dialog = new SaveFileDialog
                {
                    Filter = "PDF document (*.pdf)|*.pdf",
                    FileName = suggested
                };
                if (dialog.ShowDialog(this) != true) return;
                path = dialog.FileName;
            }
            else
            {
                string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                if (string.IsNullOrWhiteSpace(documents) || !Directory.Exists(documents))
                {
                    ProgressText.Text = AppLanguage.ForLanguage(
                        "The Documents folder is not available. Choose Save PDF and pick another folder.",
                        _language);
                    return;
                }
                path = Path.Combine(documents, suggested);
            }

            HealthStatusPdfReport.Write(path, report, _language, Options);
            _lastPath = path;
            Saved = true;
            ProgressText.Text = AppLanguage.ForLanguage("Health status report saved as PDF.", _language) + " " + path;
            if (!choosePath)
                DialogResult = true;
        }
        catch (Exception ex)
        {
            ShowExportError(ex);
        }
    }

    private void ShowExportError(Exception ex)
    {
        ProgressText.Text = AppLanguage.ForLanguage(
            "The health report could not be saved. Close any program using the PDF, then choose Save PDF and pick a folder you can write to.",
            _language) + " " + ex.Message;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        _freshCts?.Cancel();
        DialogResult = false;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _freshCts?.Cancel();
        base.OnClosing(e);
    }
}
