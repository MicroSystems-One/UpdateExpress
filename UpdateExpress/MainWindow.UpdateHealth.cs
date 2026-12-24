using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using UpdateExpress.Services;
using UpdateExpress.Services.UpdateHealth;

namespace UpdateExpress;

public sealed class UpdateHealthRow
{
    public string Id { get; init; } = "";
    public string Kb { get; init; } = "";
    public string Title { get; init; } = "";
    public string MicrosoftStatus { get; init; } = "";
    public string Applicability { get; init; } = "";
    public string Severity { get; init; } = "";
    public string Action { get; init; } = "";
    public string ResolvingKb { get; init; } = "";
    public string SourceUrl { get; init; } = "";
    public string VerifiedAt { get; init; } = "";
}

public partial class MainWindow
{
    public System.Collections.ObjectModel.ObservableCollection<UpdateHealthRow> HealthRows { get; } = new();
    private UpdateHealthRow? _selectedHealthRow;

    private void StartUpdateHealth()
    {
        UpdateHealthMonitor.Changed += () => Dispatcher.BeginInvoke(new Action(RefreshUpdateHealthUi));
        UpdateHealthMonitor.EnsureLoaded();
        RefreshUpdateHealthUi();
        _ = RefreshUpdateHealthAsync(force: false);
    }

    private async Task RefreshUpdateHealthAsync(bool force)
    {
        try
        {
            var available = _pendingSnapshot.Select(entry => entry.KB).Where(kb => !string.IsNullOrWhiteSpace(kb)).ToList();
            await UpdateHealthMonitor.RefreshAsync(available, Array.Empty<string>(), force, CancellationToken.None);
        }
        catch (Exception ex)
        {
            UpdateHealthAuditLogger.Write("Refresh", "Failed", ex.Message);
        }
    }

    private void RefreshUpdateHealthUi()
    {
        var report = UpdateHealthMonitor.Latest;
        bool norwegian = _schedule.Language == "no";
        UpdateHealthProtectionService.ApplyVerification(_pendingSnapshot, report, norwegian);
        UpdateHealthProtectionService.ApplyVerification(Entries, report, norwegian);
        try { UpdatesGrid.Items.Refresh(); } catch { /* grid may still be loading */ }
        PaintUhpHeader(report, norwegian);
        HealthRows.Clear();
        foreach (var assessment in report.Assessments.Where(item => item.Applicability is not LocalApplicability.NotAffected and not LocalApplicability.UnableToDetermine))
        {
            string kb = assessment.Advisory.AffectedKbs.FirstOrDefault() ?? "";
            HealthRows.Add(new UpdateHealthRow
            {
                Id = assessment.Advisory.Id,
                Kb = kb.Length == 0 ? "—" : "KB" + UpdateAdvisoryMatcher.NormalizeKb(kb),
                Title = assessment.Advisory.Title,
                MicrosoftStatus = assessment.Advisory.Status.ToString(),
                Applicability = assessment.Applicability.ToString(),
                Severity = string.IsNullOrWhiteSpace(assessment.Advisory.MicrosoftSeverity) ? "—" : assessment.Advisory.MicrosoftSeverity,
                Action = assessment.RecommendedAction,
                ResolvingKb = string.IsNullOrWhiteSpace(assessment.Advisory.ResolvingKb) ? "—" : "KB" + UpdateAdvisoryMatcher.NormalizeKb(assessment.Advisory.ResolvingKb),
                SourceUrl = assessment.Advisory.SourceUrl,
                VerifiedAt = assessment.VerifiedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm")
            });
        }
        if (UhpSummaryText is not null)
        {
            string when = report.LastSuccessfulCheck?.ToLocalTime().ToString("dd.MM.yyyy HH:mm") ?? "—";
            if (!report.Source.IssueListRetrieved || report.Freshness != AdvisoryFreshness.Fresh)
            {
                UhpSummaryText.Text = norwegian
                    ? $"Ikke kontrollert. {UpdateHealthProtectionService.HonestUnavailableSentence(true)} Kilde: {report.HeaderStatus}"
                    : $"Not checked. {UpdateHealthProtectionService.HonestUnavailableSentence(false)} Source: {report.HeaderStatus}";
            }
            else
            {
                UhpSummaryText.Text = norwegian
                    ? $"Overvåkede oppdateringer: {report.MonitoredUpdates}   Aktuelle saker: {report.ApplicableIssues}   Mulige saker: {report.PotentialIssues}   Feilrettinger: {report.ResolutionsAvailable}   Sist sjekket: {when}   Kilde: {report.HeaderStatus}"
                    : $"Monitored updates: {report.MonitoredUpdates}   Applicable issues: {report.ApplicableIssues}   Possible issues: {report.PotentialIssues}   Resolutions: {report.ResolutionsAvailable}   Last check: {when}   Source: {report.HeaderStatus}";
            }
        }
        if (UhpIntervalBox is not null && !UhpIntervalBox.IsKeyboardFocused)
            UhpIntervalBox.Text = UpdateHealthMonitor.IntervalMinutes.ToString();
        UpdateUhpButtons();
        try { RefreshProtectionTexts(); } catch { /* protection texts follow the health report */ }
    }

    private void PaintUhpHeader(UpdateHealthReport report, bool norwegian)
    {
        if (HcpStatusText is not null)
        {
            bool ready = UpdateExpress.Services.UpdateCompatibility.HardwareContextReady;
            HcpStatusText.Text = ready ? "HCP: OK" : (Ui("HCP: Unknown"));
            HcpStatusText.Foreground = ready ? ShellChrome.Success : ShellChrome.TextUnknown;
        }
        if (HcpUhpInfoButton is not null)
        {
            HcpUhpInfoButton.ToolTip = Ui("More information");
            System.Windows.Automation.AutomationProperties.SetName(HcpUhpInfoButton, HcpUhpHelp.AutomationName(norwegian));
        }
        if (UhpStatusText is null) return;
        string status = UpdateHealthProtectionService.SidebarHeaderStatus(report.HeaderStatus, norwegian);
        UhpStatusText.Text = "UHP: " + status;
        UhpStatusText.Foreground = report.HeaderStatus == "OK"
            ? ShellChrome.Success
            : report.HeaderStatus == "Tiltak nødvendig"
                ? new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString("#C42B1C"))
                : report.HeaderStatus.Contains("varsel", StringComparison.Ordinal)
                    ? new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString("#CA5010"))
                    : ShellChrome.TextUnknown;
        UhpStatusText.ToolTip = report.Source.Detail;
    }

    private void HcpUhpInfo_Click(object sender, RoutedEventArgs e)
    {
        bool norwegian = _schedule.Language == "no";
        UiPrompt.Show(this, HcpUhpHelp.Body(norwegian), HcpUhpHelp.Title(norwegian), MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void UpdateHealthTab_Click(object sender, RoutedEventArgs e) => SetTab("health");

    private void UhpGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _selectedHealthRow = UhpGrid.SelectedItem as UpdateHealthRow;
        UpdateUhpButtons();
    }

    private void UpdateUhpButtons()
    {
        var assessment = SelectedAssessment();
        if (UhpInstallFixButton is not null)
            UhpInstallFixButton.IsEnabled = assessment is not null && assessment.Applicability == LocalApplicability.ResolutionAvailable;
        if (UhpArticleButton is not null)
            UhpArticleButton.IsEnabled = assessment is not null && UpdateRemediationService.IsMicrosoftDocumentationUrl(assessment.Advisory.SourceUrl);
        if (UhpMitigationButton is not null)
            UhpMitigationButton.IsEnabled = assessment is not null && (assessment.Applicability == LocalApplicability.MitigationAvailable || assessment.Advisory.DocumentedRemediation == RemediationKind.KnownIssueRollback);
        if (UhpUninstallButton is not null)
            UhpUninstallButton.IsEnabled = assessment is not null && assessment.Advisory.Removal == RemovalSupport.Supported && assessment.Advisory.DocumentedRemediation == RemediationKind.UninstallUpdate;
        if (UhpSnoozeButton is not null)
            UhpSnoozeButton.IsEnabled = assessment is not null;
    }

    private AdvisoryAssessment? SelectedAssessment()
    {
        if (_selectedHealthRow is null) return null;
        return UpdateHealthMonitor.Latest.Assessments.FirstOrDefault(item => item.Advisory.Id == _selectedHealthRow.Id);
    }

    private void UhpRecheck_Click(object sender, RoutedEventArgs e) => _ = RefreshUpdateHealthAsync(force: true);

    private void UhpInterval_LostFocus(object sender, RoutedEventArgs e)
    {
        if (int.TryParse(UhpIntervalBox.Text.Trim(), out int minutes))
            UpdateHealthMonitor.SetIntervalMinutes(minutes);
        UhpIntervalBox.Text = UpdateHealthMonitor.IntervalMinutes.ToString();
    }

    private void UhpArticle_Click(object sender, RoutedEventArgs e) => OpenHealthArticle(SelectedAssessment()?.Advisory.SourceUrl);

    private void UhpMitigation_Click(object sender, RoutedEventArgs e)
    {
        var assessment = SelectedAssessment();
        if (assessment is null) return;
        var plan = UpdateRemediationService.Plan(assessment, package: null, signatureWasChecked: false);
        if (plan.Outcome == RemediationOutcome.RejectedUntrustedContent)
        {
            UiPrompt.Show(this, plan.Reason, "Update Health Protection", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        OpenHealthArticle(string.IsNullOrWhiteSpace(plan.Url) ? assessment.Advisory.SourceUrl : plan.Url);
    }

    private void UhpInstallFix_Click(object sender, RoutedEventArgs e)
    {
        var assessment = SelectedAssessment();
        if (assessment is null) return;
        var plan = UpdateRemediationService.Plan(assessment, new RemediationPackage
        {
            Kb = assessment.Advisory.ResolvingKb,
            OfferedByWindowsUpdate = false,
            SignatureVerified = false
        }, signatureWasChecked: false);
        string kb = UpdateAdvisoryMatcher.NormalizeKb(assessment.Advisory.ResolvingKb);
        var match = _pendingSnapshot.FirstOrDefault(entry => UpdateAdvisoryMatcher.NormalizeKb(entry.KB) == kb);
        bool norwegian = _schedule.Language == "no";
        if (match is null || plan.Outcome == RemediationOutcome.Blocked)
        {
            UiPrompt.Show(this,
                norwegian
                    ? "Feilrettingen installeres ikke herfra. Windows Update må tilby KB" + kb + ", og pakkesignaturen er ikke kontrollert av Windows Update Express.\n\n" + plan.Reason
                    : "The fix is not installed from this button. Windows Update must offer KB" + kb + ", and Windows Update Express has not verified the package signature.\n\n" + plan.Reason,
                "Update Health Protection", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        match.IsSelected = true;
        SetTab("software");
    }

    private void UhpSnooze_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedHealthRow is null) return;
        UpdateHealthMonitor.Snooze(_selectedHealthRow.Id, TimeSpan.FromHours(24));
    }

    private void UhpUninstall_Click(object sender, RoutedEventArgs e)
    {
        var assessment = SelectedAssessment();
        if (assessment is null) return;
        bool norwegian = _schedule.Language == "no";
        var preview = UpdateUninstallSafetyValidator.Evaluate(assessment.Advisory, InstalledUpdateInventoryService.Read(), administratorConfirmed: false, unattended: false);
        string warning = norwegian
            ? "Å fjerne en kumulativ sikkerhetsoppdatering kan også fjerne andre sikkerhetsrettinger i samme pakke.\n\n" + preview.Reason
            : "Removing a cumulative security update can also remove other security fixes in the same package.\n\n" + preview.Reason;
        if (UiPrompt.Show(this, warning, "Update Health Protection", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        var allowed = UpdateUninstallSafetyValidator.Evaluate(assessment.Advisory, InstalledUpdateInventoryService.Read(), administratorConfirmed: true, unattended: false);
        if (!allowed.Allowed)
        {
            UiPrompt.Show(this, allowed.Reason, "Update Health Protection", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        string kb = UpdateAdvisoryMatcher.NormalizeKb(assessment.Advisory.AffectedKbs.FirstOrDefault());
        if (kb.Length is < 6 or > 8)
        {
            UiPrompt.Show(this, Ui("The KB number cannot be used for removal."), "Update Health Protection");
            return;
        }
        UpdateHealthAuditLogger.Write("Uninstall", "Requested", "KB" + kb);
        Process.Start(new ProcessStartInfo("wusa.exe", "/uninstall /kb:" + kb + " /norestart") { UseShellExecute = true });
    }

    private void OpenHealthArticle(string? url)
    {
        if (!UpdateRemediationService.IsMicrosoftDocumentationUrl(url)) return;
        Process.Start(new ProcessStartInfo(url!) { UseShellExecute = true });
    }

    private bool ConfirmHealthHold(IReadOnlyList<UpdateExpress.Models.UpdateEntry> held)
    {
        bool norwegian = _schedule.Language == "no";
        string names = string.Join("\n", held.Take(8).Select(entry => "• " + entry.Title));
        var answer = UiPrompt.Show(this,
            norwegian
                ? "Update Health Protection har et bekreftet alvorlig problem som gjelder denne PC-en:\n\n" + names + "\n\nJA installerer likevel etter en administratorbeslutning. NEI hopper over disse oppdateringene nå. De blokkeres ikke permanent."
                : "Update Health Protection has a confirmed severe issue that applies to this PC:\n\n" + names + "\n\nYES installs anyway after an administrator decision. NO skips these updates for now. They are not blocked permanently.",
            "Update Health Protection", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return false;
        foreach (var entry in held) UpdateHealthMonitor.ApproveMatching(entry);
        return true;
    }
}
