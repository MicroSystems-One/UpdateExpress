using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class ResultsStatusPresentationTests
{
    private static readonly DateTime Now = new(2026, 12, 21, 15, 18, 0);
    private static string En(string key) => key;
    private static string EnFormat(string key, object[] args) => string.Format(key, args);
    private static string No(string key) => AppLanguage.ForLanguage(key, "no");
    private static string NoFormat(string key, object[] args) => AppLanguage.FormatLanguage(key, "no", args);

    [Fact]
    public void ColumnCount_uses_available_width_and_minimum_section_size()
    {
        // "oppdateringssjekk" is the long Norwegian label word that must stay intact.
        double slot = ResultsStatusPresentation.SectionSlot(118);
        Assert.True(slot >= ResultsStatusPresentation.MinSectionSlot);
        // Default 1280-wide Updates page with the nav open: content about 791 px.
        // Six columns would split words, so the panel uses three readable columns.
        Assert.Equal(3, ResultsStatusPresentation.ColumnCount(791, slot));
        // Nav collapsed: content about 1047 px, wide enough for six word-safe columns.
        Assert.Equal(6, ResultsStatusPresentation.ColumnCount(1047, slot));
        Assert.Equal(3, ResultsStatusPresentation.ColumnCount(700, slot));
        Assert.Equal(2, ResultsStatusPresentation.ColumnCount(300, slot));
        Assert.Equal(6, ResultsStatusPresentation.ColumnCount(0, slot));
        Assert.Equal(3, ResultsStatusPresentation.ColumnCount(6 * slot - 1, slot));
        Assert.Equal(2, ResultsStatusPresentation.ColumnCount(3 * slot - 1, slot));
        double wider = ResultsStatusPresentation.SectionSlot(140);
        Assert.True(wider > slot);
        Assert.Equal(3, ResultsStatusPresentation.ColumnCount(1047, wider));
    }

    [Fact]
    public void Relative_dates_follow_the_calendar_day()
    {
        var schedule = new ReminderSchedule { Language = "en", DateFormat = "dmy", Use24HourClock = true };
        Assert.Equal("Today", ResultsStatusPresentation.RelativeDate(Now, Now, schedule, En));
        Assert.Equal("Yesterday", ResultsStatusPresentation.RelativeDate(Now.AddDays(-1), Now, schedule, En));
        Assert.Equal("Tomorrow", ResultsStatusPresentation.RelativeDate(Now.AddDays(1), Now, schedule, En));
        Assert.Equal("24.12.2026", ResultsStatusPresentation.RelativeDate(new DateTime(2026, 12, 24, 9, 0, 0), Now, schedule, En));
        Assert.Equal("I dag", ResultsStatusPresentation.RelativeDate(Now, Now, schedule, No));
    }

    [Fact]
    public void Clock_and_tooltip_follow_schedule_settings()
    {
        var schedule = new ReminderSchedule { Language = "en", DateFormat = "dmy", Use24HourClock = true };
        Assert.Equal("15:18", ResultsStatusPresentation.FormatClock(Now, schedule));
        Assert.Equal("21.12.2026 15:18:00", ResultsStatusPresentation.FormatDateTime(Now, schedule, seconds: true));
        schedule.Use24HourClock = false;
        Assert.Equal("3:18 PM", ResultsStatusPresentation.FormatClock(Now, schedule));
    }

    [Fact]
    public void Missing_check_data_is_not_shown_as_healthy()
    {
        // The live panel leaves MonitorLastCompleted unset when monitor-status.json is missing.
        var snap = Copy(BaseSnap(), monitorAvailable: false, next: default, clearLastCompleted: true);
        Assert.Null(snap.MonitorLastCompleted);
        Assert.Null(snap.LastSuccessfulScan);
        var section = ResultsStatusPresentation.LastUpdateCheck(snap, En, EnFormat);
        Assert.Equal("Not yet checked", section.Primary);
        Assert.DoesNotContain(":", section.Primary);
        Assert.NotEqual("Successful", section.Primary);
        Assert.Equal(StatusTone.Neutral, section.Tone);

        var leftover = Copy(BaseSnap(), monitorAvailable: false, next: default);
        var leftoverSection = ResultsStatusPresentation.LastUpdateCheck(leftover, En, EnFormat);
        Assert.Equal("Not yet checked", leftoverSection.Primary);
        Assert.Equal(StatusTone.Neutral, leftoverSection.Tone);

        var kept = Copy(BaseSnap(), monitorAvailable: false, lastScan: Now, clearLastCompleted: true);
        var keptSection = ResultsStatusPresentation.LastUpdateCheck(kept, En, EnFormat);
        Assert.Equal("15:18", keptSection.Primary);
        Assert.Equal("Today", keptSection.Secondary);
        Assert.Equal(StatusTone.Accent, keptSection.Tone);

        var next = ResultsStatusPresentation.NextUpdateCheck(snap, En, EnFormat);
        Assert.Equal("Not available", next.Primary);
        Assert.Equal(StatusTone.Neutral, next.Tone);
    }

    [Fact]
    public void Failed_and_overdue_checks_use_real_monitor_state()
    {
        var failed = Copy(BaseSnap(), monitorState: "failed", monitorError: "timeout", monitorWrittenAt: Now.AddMinutes(-5));
        var failedSection = ResultsStatusPresentation.LastUpdateCheck(failed, En, EnFormat);
        Assert.Equal("Check failed", failedSection.Primary);
        Assert.Equal(StatusTone.Error, failedSection.Tone);
        Assert.Equal(StatusIconKind.ErrorCircle, failedSection.Icon);
        Assert.True(failedSection.ExplainsProblem);
        Assert.Contains("timeout", failedSection.ToolTip);

        var stale = Copy(BaseSnap(), monitorState: "failed", monitorError: "timeout",
            lastScan: Now.AddMinutes(-20), monitorWrittenAt: Now.AddMinutes(-5));
        Assert.Equal("Check failed", ResultsStatusPresentation.LastUpdateCheck(stale, En, EnFormat).Primary);

        var recovered = Copy(BaseSnap(), monitorState: "failed", monitorError: "timeout",
            lastScan: Now, monitorWrittenAt: Now.AddMinutes(-5));
        var recoveredSection = ResultsStatusPresentation.LastUpdateCheck(recovered, En, EnFormat);
        Assert.Equal("15:18", recoveredSection.Primary);
        Assert.Equal("Today", recoveredSection.Secondary);
        Assert.NotEqual("Check failed", recoveredSection.Primary);
        Assert.Equal(StatusTone.Accent, recoveredSection.Tone);

        var overdue = Copy(BaseSnap(), next: Now.AddMinutes(-10), lastCompleted: Now.AddHours(-6));
        var overdueSection = ResultsStatusPresentation.LastUpdateCheck(overdue, En, EnFormat);
        Assert.Equal("Check overdue", overdueSection.Primary);
        Assert.Equal(StatusTone.Warning, overdueSection.Tone);
        Assert.Equal(StatusIconKind.WarningTriangle, overdueSection.Icon);
    }

    [Fact]
    public void Checking_scan_uses_spinner_and_accent()
    {
        var snap = Copy(BaseSnap(), userScan: true, lastScan: Now);
        var section = ResultsStatusPresentation.LastUpdateCheck(snap, En, EnFormat);
        Assert.Equal("Checking", section.Primary);
        Assert.True(section.Animate);
        Assert.Equal(StatusIconKind.Spinner, section.Icon);
        Assert.Equal(StatusTone.Accent, section.Tone);
        Assert.Equal("Today", section.Secondary);
    }

    [Fact]
    public void Maintenance_never_is_not_successful_and_failure_is_explicit()
    {
        var never = ResultsStatusPresentation.LastMaintenance(BaseSnap(), En, EnFormat);
        Assert.Equal("Never", never.Primary);
        Assert.Equal(StatusTone.Neutral, never.Tone);

        var failed = Copy(BaseSnap(), lastFailed: true, completedAt: Now.AddHours(-2));
        var failedSection = ResultsStatusPresentation.LastMaintenance(failed, En, EnFormat);
        Assert.Equal("Failed", failedSection.Primary);
        Assert.Equal(StatusIconKind.ErrorCircle, failedSection.Icon);
        Assert.Equal("StatusErrorBrush", ResultsStatusPresentation.ToneBrushKey(failedSection.Tone));
        Assert.True(failedSection.ExplainsProblem);
        Assert.Equal(
            "Last maintenance: 21.12.2026 13:18:00\nThe update failed. No further explanation is available.",
            failedSection.ToolTip);

        var ok = Copy(BaseSnap(), lastFailed: false, completedAt: Now);
        var okSection = ResultsStatusPresentation.LastMaintenance(ok, En, EnFormat);
        Assert.Equal("Successful", okSection.Primary);
        Assert.Equal(StatusIconKind.CheckCircle, okSection.Icon);
        Assert.Equal("Today", okSection.Secondary);
        Assert.False(okSection.ExplainsProblem);
    }

    [Fact]
    public void Maintenance_in_progress_and_unavailable_are_distinct()
    {
        var running = Copy(BaseSnap(), maintenanceActive: true, phase: "installing");
        var section = ResultsStatusPresentation.LastMaintenance(running, En, EnFormat);
        Assert.Equal("In progress", section.Primary);
        Assert.Equal(StatusIconKind.Spinner, section.Icon);

        var missing = Copy(BaseSnap(), maintenanceAvailable: false);
        var unavailable = ResultsStatusPresentation.LastMaintenance(missing, En, EnFormat);
        Assert.Equal("Not available", unavailable.Primary);
        Assert.Equal(StatusIconKind.Information, unavailable.Icon);
    }

    [Fact]
    public void Install_window_distinguishes_disabled_from_unavailable()
    {
        var disabled = Copy(BaseSnap(), automation: false);
        Assert.Equal("Disabled", ResultsStatusPresentation.NextInstallWindow(disabled, En, EnFormat).Primary);

        var missing = Copy(BaseSnap(), policyAvailable: false);
        Assert.Equal("Not available", ResultsStatusPresentation.NextInstallWindow(missing, En, EnFormat).Primary);

        var scheduled = ResultsStatusPresentation.NextInstallWindow(BaseSnap(), En, EnFormat);
        Assert.Equal("17:00", scheduled.Primary);
        Assert.Equal("Today · Scheduled", scheduled.Secondary);
        Assert.Equal(StatusIconKind.CalendarClock, scheduled.Icon);
    }

    [Fact]
    public void Planned_restart_uses_pending_and_windows_reboot_state()
    {
        var none = ResultsStatusPresentation.PlannedRestart(BaseSnap(), En, EnFormat);
        Assert.Equal("Not scheduled", none.Primary);
        Assert.Equal(StatusIconKind.Power, none.Icon);
        Assert.Equal(StatusTone.Neutral, none.Tone);
        Assert.False(none.OffersRestart);

        var required = Copy(BaseSnap(), windowsReboot: true);
        var requiredSection = ResultsStatusPresentation.PlannedRestart(required, En, EnFormat);
        Assert.Equal("Restart required", requiredSection.Primary);
        Assert.Equal(StatusTone.Warning, requiredSection.Tone);
        Assert.True(requiredSection.OffersRestart);
        Assert.True(requiredSection.ExplainsProblem);
        Assert.Equal("Windows reports a pending restart.", requiredSection.ToolTip);
        Assert.DoesNotContain("KB", requiredSection.ToolTip);

        var scheduled = Copy(BaseSnap(), pendingPresent: true, pendingAt: Now.AddHours(2));
        var scheduledSection = ResultsStatusPresentation.PlannedRestart(scheduled, En, EnFormat);
        Assert.Equal("17:18", scheduledSection.Primary);
        Assert.Equal("Today · Scheduled", scheduledSection.Secondary);
        Assert.Equal(StatusIconKind.CalendarClock, scheduledSection.Icon);
        Assert.False(scheduledSection.OffersRestart);

        var overdue = Copy(BaseSnap(), pendingPresent: true, pendingAt: Now.AddMinutes(-10));
        var overdueSection = ResultsStatusPresentation.PlannedRestart(overdue, En, EnFormat);
        Assert.Equal("Restart overdue", overdueSection.Primary);
        Assert.Equal(StatusIconKind.WarningCircle, overdueSection.Icon);
        Assert.False(overdueSection.OffersRestart);

        var busy = Copy(BaseSnap(), countdown: true);
        var busySection = ResultsStatusPresentation.PlannedRestart(busy, En, EnFormat);
        Assert.Equal("Restart in progress", busySection.Primary);
        Assert.False(busySection.OffersRestart);

        var waitingRequired = Copy(BaseSnap(), maintenanceActive: true, phase: "reboot", windowsReboot: true);
        var waitingRequiredSection = ResultsStatusPresentation.PlannedRestart(waitingRequired, En, EnFormat);
        Assert.Equal("Restart required", waitingRequiredSection.Primary);
        Assert.NotEqual("Restart in progress", waitingRequiredSection.Primary);
        Assert.False(waitingRequiredSection.Animate);
        Assert.True(waitingRequiredSection.OffersRestart);

        var waitingScheduled = Copy(BaseSnap(), maintenanceActive: true, phase: "reboot",
            pendingPresent: true, pendingAt: Now.AddHours(2));
        var waitingScheduledSection = ResultsStatusPresentation.PlannedRestart(waitingScheduled, En, EnFormat);
        Assert.Equal("17:18", waitingScheduledSection.Primary);
        Assert.Equal("Today · Scheduled", waitingScheduledSection.Secondary);
        Assert.NotEqual("Restart in progress", waitingScheduledSection.Primary);
    }

    [Fact]
    public void Last_restart_and_successful_check_show_time_and_relative_day()
    {
        var snap = Copy(BaseSnap(), lastScan: Now, boot: Now.AddHours(-1));
        var check = ResultsStatusPresentation.LastUpdateCheck(snap, En, EnFormat);
        Assert.Equal("15:18", check.Primary);
        Assert.Equal("Today", check.Secondary);
        Assert.Contains("21.12.2026 15:18:00", check.ToolTip);

        var restart = ResultsStatusPresentation.LastRestart(snap, En, EnFormat);
        Assert.Equal("14:18", restart.Primary);
        Assert.Equal("Today", restart.Secondary);
    }

    [Fact]
    public void Norwegian_strings_exist_for_panel_copy()
    {
        string[] keys =
        [
            "Update & Maintenance Status",
            "Last update check",
            "Next update check",
            "Last maintenance",
            "Next install window",
            "Last restart",
            "Planned restart",
            "Not scheduled",
            "Not available",
            "Not yet checked",
            "Never",
            "Loading...",
            "Today",
            "Yesterday",
            "Tomorrow",
            "In progress",
            "Scheduled",
            "Checking",
            "Check overdue",
            "Check failed",
            "Restart required",
            "Restart this PC?",
            "Remember to save all open files. Restart in 30 seconds",
            "Restart overdue",
            "Restart in progress",
            "Last successful update check: {0}",
            "Next update check: {0}",
            "Last maintenance: {0}",
            "Next install window: {0}",
            "Last restart: {0}",
            "Planned restart: {0}",
            "Check failed: {0}",
            "The failure was recorded, but no further reason is available.",
            "The update failed. No further explanation is available.",
            "{0} failed. No further explanation is available.",
            "{0} could not be installed.",
            "{0} ({1})",
            "It may already be installed, or a newer update may have replaced it.",
            "It is already installed.",
            "The upgrade failed because this app is installed for all users. Close the app if it is running, or try again after a restart.",
            "The upgrade failed because this app is installed for all users and needs administrator approval.",
            "This update is hidden on this PC.",
            "This update needs someone to finish a prompt on this PC.",
            "This update was postponed because of a known issue.",
            "This update was not compatible with this PC.",
            "The next update check was scheduled for {0}.",
            "Windows reports a pending restart.",
            "Windows Update installed something that needs a restart.",
            "Windows servicing is waiting for a restart.",
            "Windows is waiting to replace or remove files at the next restart.",
            "A recorded install needs a restart: {0}.",
            "The restart was deferred until outside active hours.",
            "A restart countdown is already scheduled.",
            "Update Express recorded this restart from a confirmed maintenance reminder.",
            "Update Express recorded this restart from:",
            "Confirmed maintenance reminder.",
            "The next install window follows the installation schedule. Postponing a restart countdown does not change it.",
            "Planned restart fills only when a reboot is armed. Updates that do not need a reboot use only the install window."
        ];
        foreach (string key in keys)
        {
            Assert.True(UiStrings.Norwegian.ContainsKey(key), key);
            Assert.False(string.IsNullOrWhiteSpace(UiStrings.Norwegian[key]));
        }
        Assert.Equal("Ikke planlagt", No("Not scheduled"));
        Assert.Equal("Omstart av denne PC-en?", No("Restart this PC?"));
        Assert.Equal("Husk å lagre alle åpne filer. Omstart om 30 sekunder",
            No("Remember to save all open files. Restart in 30 seconds"));
        Assert.Equal("Windows rapporterer en ventende omstart.", No("Windows reports a pending restart."));
        Assert.Equal("Windows Update installerte noe som krever omstart.",
            No("Windows Update installed something that needs a restart."));
        Assert.Equal("En registrert installasjon krever omstart: {0}.",
            No("A recorded install needs a restart: {0}."));
        Assert.Equal("Feilen ble registrert, men ingen nærmere årsak er tilgjengelig.",
            No("The failure was recorded, but no further reason is available."));
        Assert.Equal("Oppdateringen mislyktes. Ingen nærmere forklaring er tilgjengelig.",
            No("The update failed. No further explanation is available."));
        Assert.Equal("Den kan allerede være installert, eller en nyere oppdatering kan ha erstattet den.",
            No("It may already be installed, or a newer update may have replaced it."));
        Assert.Equal("{0} ({1})", No("{0} ({1})"));
    }

    [Fact]
    public void Failed_sections_explain_the_recorded_reason()
    {
        var missingMonitor = Copy(BaseSnap(), monitorState: "failed", monitorError: "  ");
        var missingMonitorSection = ResultsStatusPresentation.LastUpdateCheck(missingMonitor, En, EnFormat);
        Assert.Equal("The failure was recorded, but no further reason is available.", missingMonitorSection.ToolTip);

        var recorded = Copy(BaseSnap(), lastFailed: true, completedAt: Now.AddHours(-2), phase: "complete",
            maintenanceMessage: "Finished.",
            failures:
            [
                new MaintenanceFailureRecord { Title = "KB5001", Detail = "Install failed with 0x800f081f" }
            ]);
        var recordedSection = ResultsStatusPresentation.LastMaintenance(recorded, En, EnFormat);
        Assert.Contains("KB5001 failed. No further explanation is available.", recordedSection.ToolTip);
        Assert.DoesNotContain("KB5001 (KB5001)", recordedSection.ToolTip);
        Assert.DoesNotContain("0x800f081f", recordedSection.ToolTip);
        Assert.DoesNotContain("Finished.", recordedSection.ToolTip);
        Assert.DoesNotContain("HRESULT", recordedSection.ToolTip);

        var knownCode = Copy(BaseSnap(), lastFailed: true, completedAt: Now.AddHours(-2), phase: "complete",
            failures:
            [
                new MaintenanceFailureRecord { Title = "KB5002", Detail = "Failed 0x80070002" }
            ]);
        var knownCodeSection = ResultsStatusPresentation.LastMaintenance(knownCode, En, EnFormat);
        Assert.Contains("KB5002 could not be installed.", knownCodeSection.ToolTip);
        Assert.Contains("A required update file could not be found.", knownCodeSection.ToolTip);
        Assert.DoesNotContain("KB5002 (KB5002)", knownCodeSection.ToolTip);
        Assert.DoesNotContain("0x80070002", knownCodeSection.ToolTip);

        var technical = Copy(BaseSnap(), lastFailed: true, completedAt: Now.AddHours(-2), phase: "complete",
            failures:
            [
                new MaintenanceFailureRecord
                {
                    Title = "KB2267602 — Sikkerhetsinnsiktsoppdatering for Microsoft Defender Antivirus – KB2267602 (versjon 1.467.28.0) – Gjeldende kanal (bred)",
                    Detail = "Ingen valgte oppdateringer kan installeres. WUA returnerte 1 oppdatering(er); 0 valgte ID-er ble funnet. Detaljer: ID=cdbb87cd-61d4-47b5-bfe8-cfd21cf0105: not returned by current WUA search (possibly superseded or already installed)"
                }
            ]);
        var technicalNo = ResultsStatusPresentation.LastMaintenance(technical, No, NoFormat);
        Assert.Contains("Siste vedlikehold:", technicalNo.ToolTip);
        Assert.Contains("Sikkerhetsinnsiktsoppdatering for Microsoft Defender Antivirus (KB2267602) kunne ikke installeres.", technicalNo.ToolTip);
        Assert.Contains("Den kan allerede være installert, eller en nyere oppdatering kan ha erstattet den.", technicalNo.ToolTip);
        Assert.DoesNotContain("WUA", technicalNo.ToolTip);
        Assert.DoesNotContain("HRESULT", technicalNo.ToolTip);
        Assert.DoesNotContain("cdbb87cd", technicalNo.ToolTip);
        Assert.DoesNotContain("Gjeldende kanal", technicalNo.ToolTip);
        Assert.DoesNotContain("1.467.28.0", technicalNo.ToolTip);
        Assert.DoesNotContain("not returned by current WUA search", technicalNo.ToolTip);
        Assert.Equal(1, CountOccurrences(technicalNo.ToolTip, "KB2267602"));

        var technicalEn = ResultsStatusPresentation.LastMaintenance(technical, En, EnFormat);
        Assert.Contains("Sikkerhetsinnsiktsoppdatering for Microsoft Defender Antivirus (KB2267602) could not be installed.", technicalEn.ToolTip);

        var stopped = Copy(BaseSnap(), lastFailed: true, completedAt: Now.AddMinutes(-30), phase: "stopped",
            maintenanceMessage: "Inventory scan failed.");
        var stoppedSection = ResultsStatusPresentation.LastMaintenance(stopped, No, NoFormat);
        Assert.Contains("Inventory scan failed.", stoppedSection.ToolTip);
        Assert.DoesNotContain("ingen nærmere forklaring", stoppedSection.ToolTip);

        var armed = Copy(BaseSnap(), lastFailed: true, phase: "armed", maintenanceActive: true,
            maintenanceMessage: "Armed for 16.12 17:00 (windows).");
        var armedSection = ResultsStatusPresentation.LastMaintenance(armed, No, NoFormat);
        Assert.Equal("Oppdateringen mislyktes. Ingen nærmere forklaring er tilgjengelig.", armedSection.ToolTip);
        Assert.DoesNotContain("Armed for", armedSection.ToolTip);

        var titleOnly = Copy(BaseSnap(), lastFailed: true, completedAt: Now.AddHours(-1), phase: "complete",
            failures: [new MaintenanceFailureRecord { Title = "Contoso App", Detail = "Failed" }]);
        var titleOnlySection = ResultsStatusPresentation.LastMaintenance(titleOnly, En, EnFormat);
        Assert.Contains("Contoso App failed. No further explanation is available.", titleOnlySection.ToolTip);
        Assert.DoesNotContain("HRESULT", titleOnlySection.ToolTip);
        Assert.DoesNotContain("KB", titleOnlySection.ToolTip);

        var kbInDetail = Copy(BaseSnap(), lastFailed: true, completedAt: Now.AddHours(-1), phase: "complete",
            failures:
            [
                new MaintenanceFailureRecord
                {
                    Title = "Security Update for Windows",
                    Detail = "KB5034123: not returned by current WUA search (possibly superseded or already installed)"
                }
            ]);
        var kbInDetailSection = ResultsStatusPresentation.LastMaintenance(kbInDetail, En, EnFormat);
        Assert.Contains("Security Update for Windows (KB5034123) could not be installed.", kbInDetailSection.ToolTip);
        Assert.Contains("It may already be installed, or a newer update may have replaced it.", kbInDetailSection.ToolTip);
        Assert.DoesNotContain("WUA", kbInDetailSection.ToolTip);

        var parentheticalKb = Copy(BaseSnap(), lastFailed: true, completedAt: Now.AddHours(-1), phase: "complete",
            failures:
            [
                new MaintenanceFailureRecord
                {
                    Title = "2026-12 Cumulative Update for Windows 11 (KB5072033)",
                    Detail = "already installed"
                }
            ]);
        var parentheticalKbSection = ResultsStatusPresentation.LastMaintenance(parentheticalKb, En, EnFormat);
        Assert.Contains("2026-12 Cumulative Update for Windows 11 (KB5072033) could not be installed.", parentheticalKbSection.ToolTip);
        Assert.Contains("It is already installed.", parentheticalKbSection.ToolTip);
        Assert.Equal(1, CountOccurrences(parentheticalKbSection.ToolTip, "KB5072033"));

        var noRecordedKb = Copy(BaseSnap(), lastFailed: true, completedAt: Now.AddHours(-1), phase: "complete",
            failures: [new MaintenanceFailureRecord { Title = "Security intelligence update for Microsoft Defender Antivirus", Detail = "Failed" }]);
        var noRecordedKbSection = ResultsStatusPresentation.LastMaintenance(noRecordedKb, En, EnFormat);
        Assert.Contains("Security intelligence update for Microsoft Defender Antivirus failed. No further explanation is available.", noRecordedKbSection.ToolTip);
        Assert.DoesNotContain("KB", noRecordedKbSection.ToolTip);

        var alreadyInstalled = Copy(BaseSnap(), lastFailed: true, completedAt: Now.AddHours(-1), phase: "complete",
            failures: [new MaintenanceFailureRecord { Title = "KB5003", Detail = "already installed" }]);
        var alreadyInstalledSection = ResultsStatusPresentation.LastMaintenance(alreadyInstalled, En, EnFormat);
        Assert.Contains("KB5003 could not be installed.", alreadyInstalledSection.ToolTip);
        Assert.Contains("It is already installed.", alreadyInstalledSection.ToolTip);
        Assert.DoesNotContain("KB5003 (KB5003)", alreadyInstalledSection.ToolTip);

        const string allUsersAdmin =
            "Failed (all users) — This app is already installed for all users. Upgrade with administrator, machine scope and ALLUSERS=1 still stopped (MSI 1603). Close the app if it is running, or retry after a restart. Uninstall only if the update keeps failing.";
        var allUsers = Copy(BaseSnap(), lastFailed: true, completedAt: Now.AddHours(-1), phase: "complete",
            failures: [new MaintenanceFailureRecord { Title = "WordCraft", Detail = allUsersAdmin }]);
        var allUsersSection = ResultsStatusPresentation.LastMaintenance(allUsers, En, EnFormat);
        Assert.Contains("WordCraft could not be installed.", allUsersSection.ToolTip);
        Assert.Contains("The upgrade failed because this app is installed for all users. Close the app if it is running, or try again after a restart.", allUsersSection.ToolTip);
        Assert.DoesNotContain("It is already installed.", allUsersSection.ToolTip);
        Assert.DoesNotContain("ALLUSERS=1", allUsersSection.ToolTip);
        Assert.DoesNotContain("MSI 1603", allUsersSection.ToolTip);
        Assert.DoesNotContain("KB", allUsersSection.ToolTip);

        const string allUsersNo =
            "Feilet (alle brukere) — Appen er allerede installert for alle brukere. Oppgradering med administrator, maskinomfang og ALLUSERS=1 stoppet likevel (MSI 1603). Lukk appen hvis den kjører, eller prøv igjen etter omstart. Avinstaller bare hvis oppdateringen fortsatt feiler.";
        var allUsersNorwegian = Copy(BaseSnap(), lastFailed: true, completedAt: Now.AddHours(-1), phase: "complete",
            failures: [new MaintenanceFailureRecord { Title = "WordCraft", Detail = allUsersNo }]);
        var allUsersNorwegianSection = ResultsStatusPresentation.LastMaintenance(allUsersNorwegian, No, NoFormat);
        Assert.Contains("WordCraft kunne ikke installeres.", allUsersNorwegianSection.ToolTip);
        Assert.Contains("Oppgraderingen mislyktes fordi denne appen er installert for alle brukere. Lukk appen hvis den kjører, eller prøv igjen etter omstart.", allUsersNorwegianSection.ToolTip);
        Assert.DoesNotContain("Den er allerede installert.", allUsersNorwegianSection.ToolTip);

        const string allUsersNeedsAdmin =
            "Failed (all users) — This app is already installed for all users. MSI stopped with 1603 because the upgrade lacked ALLUSERS=1. Approve administrator — Update Express retries against the Program Files copy without uninstalling.";
        var allUsersAdminNeeded = Copy(BaseSnap(), lastFailed: true, completedAt: Now.AddHours(-1), phase: "complete",
            failures: [new MaintenanceFailureRecord { Title = "WordCraft", Detail = allUsersNeedsAdmin }]);
        var allUsersAdminNeededSection = ResultsStatusPresentation.LastMaintenance(allUsersAdminNeeded, En, EnFormat);
        Assert.Contains("The upgrade failed because this app is installed for all users and needs administrator approval.", allUsersAdminNeededSection.ToolTip);
        Assert.DoesNotContain("It is already installed.", allUsersAdminNeededSection.ToolTip);

        var overdueRestart = Copy(BaseSnap(), pendingPresent: true, pendingAt: Now.AddMinutes(-10),
            pendingReason: "Windows updates require a restart.");
        var overdueRestartSection = ResultsStatusPresentation.PlannedRestart(overdueRestart, En, EnFormat);
        Assert.True(overdueRestartSection.ExplainsProblem);
        Assert.Contains("Windows updates require a restart.", overdueRestartSection.ToolTip);

        var required = Copy(BaseSnap(), windowsReboot: true, pendingReason: "Pending updates need a reboot.");
        var requiredSection = ResultsStatusPresentation.PlannedRestart(required, En, EnFormat);
        Assert.True(requiredSection.ExplainsProblem);
        Assert.Contains("Windows reports a pending restart.", requiredSection.ToolTip);
        Assert.Contains("Pending updates need a reboot.", requiredSection.ToolTip);

        var windowsOnly = Copy(BaseSnap(), windowsReboot: true, windowsUpdateReboot: true);
        var windowsOnlySection = ResultsStatusPresentation.PlannedRestart(windowsOnly, En, EnFormat);
        Assert.Equal(
            "Windows reports a pending restart.\nWindows Update installed something that needs a restart.",
            windowsOnlySection.ToolTip);
        Assert.DoesNotContain("KB", windowsOnlySection.ToolTip);
        Assert.True(windowsOnlySection.OffersRestart);

        var servicingAndFiles = Copy(BaseSnap(), windowsReboot: true,
            servicingReboot: true, pendingFileRename: true);
        var servicingSection = ResultsStatusPresentation.PlannedRestart(servicingAndFiles, No, NoFormat);
        Assert.Contains("Windows rapporterer en ventende omstart.", servicingSection.ToolTip);
        Assert.Contains("Windows-vedlikehold venter på omstart.", servicingSection.ToolTip);
        Assert.Contains("Windows venter med å bytte ut eller fjerne filer til neste omstart.", servicingSection.ToolTip);
        Assert.DoesNotContain("CBS", servicingSection.ToolTip);
        Assert.DoesNotContain("PendingFileRenameOperations", servicingSection.ToolTip);

        var recordedUpdate = Copy(BaseSnap(), windowsReboot: true, windowsUpdateReboot: true,
            restartCauses:
            [
                new RestartCauseRecord
                {
                    Title = "2026-12 Cumulative Update for Windows 11 (KB5072033)",
                    Detail = "KB5072033"
                }
            ]);
        var recordedUpdateSection = ResultsStatusPresentation.PlannedRestart(recordedUpdate, En, EnFormat);
        Assert.Contains("A recorded install needs a restart: 2026-12 Cumulative Update for Windows 11 (KB5072033).",
            recordedUpdateSection.ToolTip);
        Assert.Equal(1, CountOccurrences(recordedUpdateSection.ToolTip, "KB5072033"));
        Assert.True(recordedUpdateSection.OffersRestart);

        var recordedNoKb = Copy(BaseSnap(), windowsReboot: true,
            restartCauses: [new RestartCauseRecord { Title = "Contoso App", Detail = "Completed (restart needed)" }]);
        var recordedNoKbSection = ResultsStatusPresentation.PlannedRestart(recordedNoKb, En, EnFormat);
        Assert.Contains("A recorded install needs a restart: Contoso App.", recordedNoKbSection.ToolTip);
        Assert.DoesNotContain("KB", recordedNoKbSection.ToolTip);

        var recordedNorwegian = ResultsStatusPresentation.PlannedRestart(recordedUpdate, No, NoFormat);
        Assert.Contains("En registrert installasjon krever omstart: 2026-12 Cumulative Update for Windows 11 (KB5072033).",
            recordedNorwegian.ToolTip);

        var deferred = Copy(BaseSnap(), windowsReboot: true,
            pendingReason: "Deferred until outside active hours.", pendingSource: "Applications");
        var deferredSection = ResultsStatusPresentation.PlannedRestart(deferred, No, NoFormat);
        Assert.Contains("Omstarten ble utsatt til utenfor arbeidstid.", deferredSection.ToolTip);
        Assert.Contains("Update Express registrerte denne omstarten fra: Applications", deferredSection.ToolTip);
        Assert.DoesNotContain("Deferred until outside active hours.", deferredSection.ToolTip);

        var healthy = ResultsStatusPresentation.LastUpdateCheck(Copy(BaseSnap(), lastScan: Now), En, EnFormat);
        Assert.False(healthy.ExplainsProblem);
    }

    private static int CountOccurrences(string text, string value)
    {
        int count = 0;
        int index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }
        return count;
    }

    private static ResultsStatusSnapshot BaseSnap() => new()
    {
        Now = Now,
        BootedAt = Now.AddHours(-1),
        MonitorStatusAvailable = true,
        MonitorState = "completed",
        MonitorLastCompleted = Now,
        MonitorNextScheduled = Now.AddHours(5),
        MaintenanceStateAvailable = true,
        PolicyAvailable = true,
        WindowsAutomationEnabled = true,
        CriticalOrGeneralEnabled = true,
        InstallDaysMask = 0b0011111,
        InstallTime = "17:00",
        NextInstallAt = Now.Date.AddHours(17),
        Schedule = new ReminderSchedule { Language = "en", DateFormat = "dmy", Use24HourClock = true }
    };

    private static ResultsStatusSnapshot Copy(
        ResultsStatusSnapshot snap,
        bool? monitorAvailable = null,
        DateTime? lastScan = null,
        DateTime? lastCompleted = null,
        DateTime? next = null,
        string? monitorState = null,
        string? monitorError = null,
        DateTime? monitorWrittenAt = null,
        bool? userScan = null,
        bool? maintenanceAvailable = null,
        bool? maintenanceActive = null,
        string? phase = null,
        bool? lastFailed = null,
        DateTime? completedAt = null,
        string? maintenanceMessage = null,
        MaintenanceFailureRecord[]? failures = null,
        string? pendingReason = null,
        string? pendingSource = null,
        bool? windowsUpdateReboot = null,
        bool? servicingReboot = null,
        bool? pendingFileRename = null,
        RestartCauseRecord[]? restartCauses = null,
        bool? policyAvailable = null,
        bool? automation = null,
        bool? windowsReboot = null,
        bool? pendingPresent = null,
        DateTime? pendingAt = null,
        bool? countdown = null,
        DateTime? boot = null,
        bool clearLastCompleted = false) => new()
    {
        Now = snap.Now,
        BootedAt = boot ?? snap.BootedAt,
        LastSuccessfulScan = lastScan ?? snap.LastSuccessfulScan,
        UserScanRunning = userScan ?? snap.UserScanRunning,
        MonitorStatusAvailable = monitorAvailable ?? snap.MonitorStatusAvailable,
        MonitorState = monitorState ?? snap.MonitorState,
        MonitorLastCompleted = clearLastCompleted ? null : lastCompleted ?? snap.MonitorLastCompleted,
        MonitorNextScheduled = next ?? snap.MonitorNextScheduled,
        MonitorError = monitorError ?? snap.MonitorError,
        MonitorStatusWrittenAt = monitorWrittenAt ?? snap.MonitorStatusWrittenAt,
        MaintenanceStateAvailable = maintenanceAvailable ?? snap.MaintenanceStateAvailable,
        MaintenanceActive = maintenanceActive ?? snap.MaintenanceActive,
        MaintenancePhase = phase ?? snap.MaintenancePhase,
        LastMaintenanceFailed = lastFailed ?? snap.LastMaintenanceFailed,
        LastMaintenanceCompletedAt = completedAt ?? snap.LastMaintenanceCompletedAt,
        MaintenanceMessage = maintenanceMessage ?? snap.MaintenanceMessage,
        MaintenanceFailures = failures ?? snap.MaintenanceFailures,
        PolicyAvailable = policyAvailable ?? snap.PolicyAvailable,
        WindowsAutomationEnabled = automation ?? snap.WindowsAutomationEnabled,
        CriticalOrGeneralEnabled = snap.CriticalOrGeneralEnabled,
        InstallDaysMask = snap.InstallDaysMask,
        InstallTime = snap.InstallTime,
        NextInstallAt = snap.NextInstallAt,
        PendingRebootReadFailed = snap.PendingRebootReadFailed,
        PendingRebootPresent = pendingPresent ?? snap.PendingRebootPresent,
        PendingRebootCancelled = snap.PendingRebootCancelled,
        PendingRebootAt = pendingAt ?? snap.PendingRebootAt,
        PendingRebootReason = pendingReason ?? snap.PendingRebootReason,
        PendingRebootSource = pendingSource ?? snap.PendingRebootSource,
        WindowsRebootPending = windowsReboot ?? snap.WindowsRebootPending,
        WindowsUpdateRebootRequired = windowsUpdateReboot ?? snap.WindowsUpdateRebootRequired,
        ServicingRebootPending = servicingReboot ?? snap.ServicingRebootPending,
        PendingFileRenameOperations = pendingFileRename ?? snap.PendingFileRenameOperations,
        RecordedRestartCauses = restartCauses ?? snap.RecordedRestartCauses,
        RestartCountdownVisible = countdown ?? snap.RestartCountdownVisible,
        Schedule = snap.Schedule
    };
}
