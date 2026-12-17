using System.Windows;
using UpdateExpress.Services;
using UpdateExpress.Services.UpdateHealth;

namespace UpdateExpress;

public partial class MainWindow
{
    private bool _loadingMaintenance;
    private TimeClockCombos? _activeStartClock;
    private TimeClockCombos? _activeEndClock;
    private TimeClockCombos? _sharedInstallClock;

    private void MaintenanceEdited(object sender, RoutedEventArgs e)
    {
        if (_loadingMaintenance || MaintenanceDirtyText is null) return;
        MaintenanceDirtyText.Text = _schedule.Language == "no" ? "Ulagrede endringer" : "Unsaved changes";
    }

    private void EnsureTimeClocks()
    {
        if (ActiveHoursStartHour is null || ActiveHoursEndHour is null || SharedInstallHour is null) return;
        if (_activeStartClock is null)
            _activeStartClock = TimeClockCombos.Attach(ActiveHoursStartHour, ActiveHoursStartMinute, "07:00");
        if (_activeEndClock is null)
            _activeEndClock = TimeClockCombos.Attach(ActiveHoursEndHour, ActiveHoursEndMinute, "18:00");
        if (_sharedInstallClock is null)
            _sharedInstallClock = TimeClockCombos.Attach(SharedInstallHour, SharedInstallMinute, "18:00");
    }

    private void TimeClockCombo_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loadingMaintenance) return;
        MaintenanceEdited(sender, e);
        RefreshRestartWindow();
    }

    private string ReadSharedInstallClock()
    {
        EnsureTimeClocks();
        return _sharedInstallClock?.GetClock()
            ?? MaintenancePresentation.NormalizeQuarterClock(CriticalPreferredTime?.Text, "18:00");
    }

    private void WriteSharedInstallClock(string hhmm)
    {
        EnsureTimeClocks();
        string clock = MaintenancePresentation.NormalizeQuarterClock(hhmm, "18:00");
        _sharedInstallClock?.SetClock(clock);
        if (CriticalPreferredTime is not null) CriticalPreferredTime.Text = clock;
        if (GeneralPreferredTime is not null) GeneralPreferredTime.Text = clock;
        if (TimeChoice is not null) TimeChoice.Text = clock;
    }

    private void WriteActiveHoursClocks(int startStored, int endStored)
    {
        EnsureTimeClocks();
        _activeStartClock?.SetFromActiveStored(startStored);
        _activeEndClock?.SetFromActiveStored(endStored);
    }

    private void MaintenanceInfo_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button button || button.Tag is not string key) return;
        bool no = _schedule.Language == "no";
        if (!MaintenanceHelp.TryGet(key, no, out string title, out string body)) return;
        MessageBox.Show(this, body, title, MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void RefreshMaintenanceInfoTips()
    {
        string tip = _schedule.Language == "no" ? "Mer informasjon" : "More information";
        var root = MaintenanceSection?.Parent as System.Windows.DependencyObject ?? MaintenanceSection;
        ApplyMaintenanceInfoTips(root, tip);
    }

    private static void ApplyMaintenanceInfoTips(System.Windows.DependencyObject? root, string tip)
    {
        if (root is null) return;
        if (root is System.Windows.Controls.Button button &&
            button.Tag is string key &&
            MaintenanceHelp.TryGet(key, norwegian: false, out _, out _))
            button.ToolTip = tip;
        int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
            ApplyMaintenanceInfoTips(System.Windows.Media.VisualTreeHelper.GetChild(root, i), tip);
    }

    private void MaintenanceInterval_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_loadingMaintenance) return;
        SyncMaintenanceChoicesToFields();
        MaintenanceEdited(sender, e);
        RefreshRestartWindow();
    }

    private void RebootMode_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingMaintenance || AutoRebootEnabled is null) return;
        AutoRebootEnabled.IsChecked = RebootNeverOption?.IsChecked != true;
        MaintenanceEdited(sender, e);
        RefreshRestartWindow();
    }

    private void BindMaintenanceEditors()
    {
        if (DefenderIntervalChoice is null) return;
        _loadingMaintenance = true;
        try
        {
            bool no = _schedule.Language == "no";
            FillInterval(DefenderIntervalChoice, 15, ReadMinutes(DefenderIntervalMinutes, 60), no);
            FillInterval(CriticalIntervalChoice, 60, ReadMinutes(CriticalIntervalMinutes, 1440), no);
            FillInterval(GeneralIntervalChoice, 1440, ReadMinutes(GeneralIntervalMinutes, 10080), no);
            FillInterval(ApplicationsIntervalChoice, 60, ReadHours(ApplicationsCheckHours, 4) * 60, no);
            FillInterval(DriversIntervalChoice, 1440, ReadHours(DriversCheckHours, 24) * 60, no);
            FillInterval(WindowsMonitorChoice, 60, ReadHours(WindowsMonitorHours, 6) * 60, no);
            FillInterval(UhpIntervalChoice, 15, UpdateHealthMonitor.IntervalMinutes, no, 1440);
            FillCountdown(no);
            EnsureTimeClocks();
            if (AllowInstallDuringWork is not null &&
                _sharedInstallClock is not null &&
                _activeStartClock is not null &&
                _activeEndClock is not null)
            {
                _sharedInstallClock.GetHourMinute(out int hour, out int minute);
                AllowInstallDuringWork.IsChecked = _policy.AllowInstallDuringActiveHours ||
                    MaintenancePresentation.InstallsDuringActiveHours(
                        hour, minute, _activeStartClock.GetActiveStored(), _activeEndClock.GetActiveStored());
            }
            if (UhpMonitoringEnabled is not null)
                UhpMonitoringEnabled.IsChecked = UpdateHealthMonitor.MonitoringEnabled;
            if (NotifyAvailableUpdates is not null) NotifyAvailableUpdates.IsChecked = _schedule.NotifyAvailableUpdates;
            if (NotifyRestartRequired is not null) NotifyRestartRequired.IsChecked = _schedule.NotifyRestartRequired;
            if (NotifyKnownIssues is not null) NotifyKnownIssues.IsChecked = _schedule.NotifyKnownIssues;
            if (NotifyRemediation is not null) NotifyRemediation.IsChecked = _schedule.NotifyRemediation;
            if (NotifyInstallFailures is not null) NotifyInstallFailures.IsChecked = _schedule.NotifyInstallFailures;
            if (NotifyAgentFailures is not null) NotifyAgentFailures.IsChecked = _schedule.NotifyAgentFailures;
            if (VerboseAgentLogging is not null) VerboseAgentLogging.IsChecked = _schedule.VerboseInstallLogging;
            if (MaintenanceDirtyText is not null) MaintenanceDirtyText.Text = "";
            RefreshRestartWindow();
            RefreshProtectionTexts();
            RefreshMaintenanceInfoTips();
        }
        finally { _loadingMaintenance = false; }
    }

    private static int ReadMinutes(System.Windows.Controls.TextBox box, int fallback) =>
        int.TryParse(box?.Text?.Trim(), out int value) && value > 0 ? value : fallback;

    private static int ReadHours(System.Windows.Controls.TextBox box, int fallback) =>
        int.TryParse(box?.Text?.Trim(), out int value) && value > 0 ? value : fallback;

    private static void FillInterval(System.Windows.Controls.ComboBox box, int minimum, int current, bool norwegian, int maximum = 20160)
    {
        if (box is null) return;
        box.Items.Clear();
        System.Windows.Controls.ComboBoxItem? select = null;
        foreach (var choice in MaintenancePresentation.ForMinimum(minimum))
        {
            if (choice.Minutes > maximum) continue;
            var item = new System.Windows.Controls.ComboBoxItem
            {
                Content = norwegian ? choice.Norwegian : choice.English,
                Tag = choice.Minutes
            };
            box.Items.Add(item);
            if (choice.Minutes == current) select = item;
        }
        if (select is null)
        {
            select = new System.Windows.Controls.ComboBoxItem { Content = MaintenancePresentation.IntervalLabel(current, norwegian), Tag = current };
            box.Items.Insert(0, select);
        }
        box.SelectedItem = select;
    }

    private void FillCountdown(bool norwegian)
    {
        if (RebootCountdownChoice is null) return;
        int current = ReadMinutes(RebootCountdownSeconds, 300);
        RebootCountdownChoice.Items.Clear();
        System.Windows.Controls.ComboBoxItem? select = null;
        foreach (int seconds in MaintenancePresentation.CountdownSeconds)
        {
            var item = new System.Windows.Controls.ComboBoxItem { Content = MaintenancePresentation.CountdownLabel(seconds, norwegian), Tag = seconds };
            RebootCountdownChoice.Items.Add(item);
            if (seconds == current) select = item;
        }
        if (select is null)
        {
            select = new System.Windows.Controls.ComboBoxItem { Content = MaintenancePresentation.CountdownLabel(current, norwegian), Tag = current };
            RebootCountdownChoice.Items.Insert(0, select);
        }
        RebootCountdownChoice.SelectedItem = select;
    }

    private void SyncMaintenanceChoicesToFields()
    {
        WriteMinutes(DefenderIntervalChoice, DefenderIntervalMinutes);
        WriteMinutes(CriticalIntervalChoice, CriticalIntervalMinutes);
        WriteMinutes(GeneralIntervalChoice, GeneralIntervalMinutes);
        WriteHours(ApplicationsIntervalChoice, ApplicationsCheckHours);
        WriteHours(DriversIntervalChoice, DriversCheckHours);
        WriteHours(WindowsMonitorChoice, WindowsMonitorHours);
        if (RebootCountdownChoice?.SelectedItem is System.Windows.Controls.ComboBoxItem countdown && countdown.Tag is int seconds)
            RebootCountdownSeconds.Text = seconds.ToString();
    }

    private static void WriteMinutes(System.Windows.Controls.ComboBox? box, System.Windows.Controls.TextBox target)
    {
        if (box?.SelectedItem is System.Windows.Controls.ComboBoxItem item && item.Tag is int minutes)
            target.Text = minutes.ToString();
    }

    private static void WriteHours(System.Windows.Controls.ComboBox? box, System.Windows.Controls.TextBox target)
    {
        if (box?.SelectedItem is System.Windows.Controls.ComboBoxItem item && item.Tag is int minutes)
            target.Text = Math.Max(1, minutes / 60).ToString();
    }

    private void RefreshRestartWindow()
    {
        if (RestartWindowText is null) return;
        EnsureTimeClocks();
        int start = _activeStartClock?.GetActiveStored() ?? MaintenancePresentation.PackActiveStored(7, 0);
        int end = _activeEndClock?.GetActiveStored() ?? MaintenancePresentation.PackActiveStored(18, 0);
        string mode = AutoRebootOutsideOption?.IsChecked == true ? "outsideActiveHours" : "confirm";
        RestartWindowText.Text = MaintenancePresentation.RestartWindow(
            AutoRebootEnabled?.IsChecked == true, mode, start, end, _schedule.Language == "no");
    }

    private void RefreshProtectionTexts()
    {
        bool no = _schedule.Language == "no";
        if (HcpProtectionText is not null)
        {
            bool ready = UpdateCompatibility.HardwareContextReady;
            HcpProtectionText.Text = ready
                ? (no ? "HCP: aktiv. Fastvarekontroller kan ikke slås av." : "HCP: active. Firmware checks cannot be turned off.")
                : (no ? "HCP: ikke kontrollert ennå. Fastvarekontroller kjøres før installasjon." : "HCP: not checked yet. Firmware checks run before installation.");
            HcpProtectionText.ToolTip = no
                ? "Maskinvarekompatibilitet kontrolleres mot denne PC-en. En fastvarepakke uten sikker identifikasjon blir avvist."
                : "Hardware compatibility is checked against this PC. A firmware package without a safe identity is rejected.";
        }
        if (UhpProtectionText is null) return;
        var report = UpdateHealthMonitor.Latest;
        string when = report.LastSuccessfulCheck?.ToLocalTime().ToString("dd.MM.yyyy HH:mm") ?? "—";
        UhpProtectionText.Text = no
            ? $"UHP: {report.HeaderStatus}. Siste sjekk: {when}. Aktuelle saker: {report.ApplicableIssues}. Mulige: {report.PotentialIssues}."
            : $"UHP: {report.HeaderStatus}. Last check: {when}. Applicable issues: {report.ApplicableIssues}. Possible: {report.PotentialIssues}.";
        UhpProtectionText.ToolTip = string.IsNullOrWhiteSpace(report.Source.Detail)
            ? (no ? "Rådgivning vises bare når en problemliste faktisk er hentet." : "Advisories are shown only when an issue list was actually retrieved.")
            : report.Source.Detail;
    }

    private void SaveMaintenance_Click(object sender, RoutedEventArgs e)
    {
        SyncMaintenanceChoicesToFields();
        EnsureTimeClocks();
        if (_activeStartClock is null || _activeEndClock is null || _sharedInstallClock is null)
        {
            MessageBox.Show(this,
                _schedule.Language == "no" ? "Sjekk arbeidstid og installasjonstid." : "Check the working hours and the installation time.",
                "Update Express", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        int startStored = _activeStartClock.GetActiveStored();
        int endStored = _activeEndClock.GetActiveStored();
        _sharedInstallClock.GetHourMinute(out int hour, out int minute);
        WriteSharedInstallClock(_sharedInstallClock.GetClock());
        if (MaintenancePresentation.InstallsDuringActiveHours(hour, minute, startStored, endStored) &&
            AllowInstallDuringWork.IsChecked != true)
        {
            MessageBox.Show(this,
                _schedule.Language == "no"
                    ? "Installasjonstiden ligger i arbeidstiden. Slå på tillatelsen, eller flytt tidspunktet."
                    : "The installation time is inside working hours. Turn on the permission, or move the time.",
                "Update Express", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        _quietMaintenanceSave = true;
        try
        {
            SavePolicy_Click(sender, e);
            if (!_policySaveSucceeded) return;
            SaveSchedule_Click(sender, e);
            if (UhpIntervalChoice?.SelectedItem is System.Windows.Controls.ComboBoxItem item && item.Tag is int minutes)
                UpdateHealthMonitor.SetIntervalMinutes(Math.Min(minutes, 1440));
            UpdateHealthMonitor.SetMonitoringEnabled(UhpMonitoringEnabled?.IsChecked != false);
        }
        finally { _quietMaintenanceSave = false; }
        if (MaintenanceDirtyText is not null) MaintenanceDirtyText.Text = "";
        bool no = _schedule.Language == "no";
        MessageBox.Show(this,
            no ? "Endringene er lagret. Eksisterende omstartstillatelse er beholdt slik den står i skjemaet." : "Changes are saved. The restart permission is kept as shown in the form.",
            "Update Express");
    }

    private void CancelMaintenance_Click(object sender, RoutedEventArgs e)
    {
        _policy = UpdatePolicy.Load();
        _schedule = ReminderSchedule.Load();
        LoadAutomationPolicyIntoUi();
        RemindersEnabled.IsChecked = _schedule.Enabled;
        if (MaintenanceDirtyText is not null) MaintenanceDirtyText.Text = "";
    }

    private void RestoreMaintenanceDefaults_Click(object sender, RoutedEventArgs e)
    {
        bool no = _schedule.Language == "no";
        if (MessageBox.Show(this,
                no ? "Vis standardinnstillingene i skjemaet? Ingenting lagres før du trykker Lagre endringer." : "Show the default settings in the form? Nothing is saved until you press Save changes.",
                "Update Express", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        ApplyPolicyDraft(new UpdatePolicy());
    }

    private void ReviewMaintenanceProfile_Click(object sender, RoutedEventArgs e)
    {
        bool no = _schedule.Language == "no";
        string label = (MaintenanceProfileChoice?.SelectedItem as System.Windows.Controls.ComboBoxItem)?.Content as string ?? "Custom";
        string key = label switch
        {
            "Business" => "business",
            "Mission Critical / Healthcare" => "healthcare",
            "Personal" => "personal",
            _ => "custom"
        };
        var draft = MaintenancePresentation.ProposeProfile(_policy, key);
        string body = string.Join("\n", MaintenancePresentation.DescribeChanges(_policy, draft, no));
        if (MessageBox.Show(this, body, no ? "Se over profil" : "Review profile", MessageBoxButton.YesNo, MessageBoxImage.Information, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        ApplyPolicyDraft(draft);
    }

    private void ApplyPolicyDraft(UpdatePolicy draft)
    {
        draft.Normalize();
        _loadingMaintenance = true;
        try
        {
            WindowsAutomationEnabled.IsChecked = draft.WindowsAutomation.Enabled;
            WriteActiveHoursClocks(
                draft.WindowsAutomation.AutoReboot.ActiveHoursStart,
                draft.WindowsAutomation.AutoReboot.ActiveHoursEnd);
            WriteSharedInstallClock(MaintenanceSetup.NormalizeTime(draft.InstallTime));
            DefenderAutoEnabled.IsChecked = draft.WindowsAutomation.Defender.Enabled;
            DefenderIntervalMinutes.Text = draft.WindowsAutomation.Defender.IntervalMinutes.ToString();
            CriticalAutoEnabled.IsChecked = draft.WindowsAutomation.Critical.Enabled;
            CriticalIntervalMinutes.Text = draft.WindowsAutomation.Critical.IntervalMinutes.ToString();
            GeneralAutoEnabled.IsChecked = draft.WindowsAutomation.General.Enabled;
            GeneralIntervalMinutes.Text = draft.WindowsAutomation.General.IntervalMinutes.ToString();
            AutoDrivers.IsChecked = draft.AutomaticDrivers;
            AutoApplications.IsChecked = draft.AutomaticApplications;
            ApplicationsCheckHours.Text = Math.Max(1, draft.ApplicationsIntervalMinutes / 60).ToString();
            DriversCheckHours.Text = Math.Max(24, draft.DriversIntervalMinutes / 60).ToString();
            WindowsMonitorHours.Text = Math.Max(1, draft.WindowsMonitorIntervalMinutes / 60).ToString();
            RebootCountdownSeconds.Text = draft.WindowsAutomation.AutoReboot.CountdownSeconds.ToString();
            AutoRebootEnabled.IsChecked = draft.WindowsAutomation.AutoReboot.Enabled;
            if (!draft.WindowsAutomation.AutoReboot.Enabled) RebootNeverOption.IsChecked = true;
            else if (string.Equals(draft.WindowsAutomation.AutoReboot.Mode, "outsideActiveHours", StringComparison.OrdinalIgnoreCase))
                AutoRebootOutsideOption.IsChecked = true;
            else AutoRebootConfirmOption.IsChecked = true;
            AllowInstallDuringWork.IsChecked = draft.AllowInstallDuringActiveHours;
            BuildInstallDayChips(draft.InstallDaysMask);
        }
        finally { _loadingMaintenance = false; }
        BindMaintenanceEditors();
        MaintenanceSummaryText.Text = MaintenanceSetup.SummaryText(draft, _schedule.Language == "no");
        MaintenanceEdited(this, new RoutedEventArgs());
    }
}
