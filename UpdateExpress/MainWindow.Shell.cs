using System.Windows;
using System.Windows.Controls;
using UpdateExpress.Services;

namespace UpdateExpress;

public partial class MainWindow
{
    private string _shellPage = "updates";
    private bool _navCollapsed = true;
    private bool _homeGroupExpanded;
    private bool _updatesGroupExpanded;
    private bool _protectionGroupExpanded;
    private bool _storageGroupExpanded;
    private bool _toolsGroupExpanded;
    /// <summary>Startup keeps every group closed, even when the Updates page is showing.</summary>
    private bool _navGroupOpenedByUser;
    private PcInfoView? _thisPcView;
    private YourComputerView? _yourComputerView;
    private SecurityOverviewView? _securityView;
    private NetworkInternetView? _internetView;
    private NetworkInternetView? _healthInternetLiveView;
    private DriveHealthView? _driveHealthView;
    private SystemCleanerView? _systemCleanerView;
    private FixItView? _fixItView;
    private DebloatView? _debloatView;
    private ProxySettingsView? _proxyView;
    private SettingsView? _settingsView;
    private ProductOverviewView? _overviewView;
    private bool? _securityViewNorwegian;
    private string? _toolPageLanguage;

    private void NavUpdates_Click(object sender, RoutedEventArgs e) => ShowShellPage("updates");

    private void NavHealth_Click(object sender, RoutedEventArgs e) => ShowShellPage("health");

    private void NavComplete_Click(object sender, RoutedEventArgs e) => ShowShellPage("complete");

    private void NavMaintenance_Click(object sender, RoutedEventArgs e) => ShowShellPage("maintenance");

    private void NavYourComputer_Click(object sender, RoutedEventArgs e) => ShowShellPage("yourcomputer");

    private void NavThisPc_Click(object sender, RoutedEventArgs e) => ShowShellPage("thispc");

    private void NavSecurity_Click(object sender, RoutedEventArgs e) => ShowShellPage("security");

    private void NavInternetTest_Click(object sender, RoutedEventArgs e) => ShowShellPage("internet");

    private void NavDriveHealth_Click(object sender, RoutedEventArgs e) => ShowShellPage("drives");

    private void NavSystemCleaner_Click(object sender, RoutedEventArgs e) => ShowShellPage("cleaner");

    private void NavFixIt_Click(object sender, RoutedEventArgs e) => ShowShellPage("fixit");

    private void NavSettings_Click(object sender, RoutedEventArgs e) => ShowShellPage("settings");

    private void UnattendedScript_Click(object sender, RoutedEventArgs e)
    {
        var snapshot = UnattendedInstallSnapshot.LoadFromDisk();
        string script = UnattendedInstallScript.Build(snapshot);
        bool norwegian = _schedule.Language == "no";
        string notes = UnattendedInstallScript.WindowNotes(
            norwegian,
            WindowsProductType.IsServerOs,
            snapshot.Policy.WindowsAutomation.AutoReboot.Enabled);
        var window = new UnattendedScriptWindow(this, script, notes, norwegian);
        window.ShowDialog();
    }

    private void NavOverview_Click(object sender, RoutedEventArgs e) => ShowShellPage("overview");

    private void NavDebloat_Click(object sender, RoutedEventArgs e) => ShowShellPage("debloat");

    private void NavHomeGroup_Click(object sender, RoutedEventArgs e) => ToggleNavGroup(ref _homeGroupExpanded, "yourcomputer");

    private void NavUpdatesGroup_Click(object sender, RoutedEventArgs e) => ToggleNavGroup(ref _updatesGroupExpanded, "updates");

    private void NavProtectionGroup_Click(object sender, RoutedEventArgs e) => ToggleNavGroup(ref _protectionGroupExpanded, "security");

    private void NavStorageGroup_Click(object sender, RoutedEventArgs e) => ToggleNavGroup(ref _storageGroupExpanded, "drives");

    private void NavToolsGroup_Click(object sender, RoutedEventArgs e) => ToggleNavGroup(ref _toolsGroupExpanded, "maintenance");

    private void ToggleNavGroup(ref bool expanded, string collapsedPage)
    {
        if (_navCollapsed)
        {
            ShowShellPage(collapsedPage);
            return;
        }
        bool opening = !expanded;
        CloseNavGroups();
        expanded = opening;
        _navGroupOpenedByUser = true;
        ApplyNavCollapsed();
    }

    private void CloseNavGroups()
    {
        _homeGroupExpanded = false;
        _updatesGroupExpanded = false;
        _protectionGroupExpanded = false;
        _storageGroupExpanded = false;
        _toolsGroupExpanded = false;
    }

    private void NavToggle_Click(object sender, RoutedEventArgs e)
    {
        _navCollapsed = !_navCollapsed;
        ApplyNavCollapsed();
    }

    private void ApplyNavCollapsed()
    {
        if (NavColumn is not null)
            NavColumn.Width = new GridLength(_navCollapsed ? 64 : 320);
        if (NavPane is not null)
            NavPane.Padding = _navCollapsed ? new Thickness(4, 12, 4, 16) : new Thickness(8, 12, 8, 16);
        if (NavToolsHeading is not null)
            NavToolsHeading.Visibility = _navCollapsed ? Visibility.Collapsed : Visibility.Visible;

        foreach (var label in new TextBlock?[]
        {
            NavUpdatesLabel, NavHealthLabel, NavCompleteLabel, NavMaintenanceLabel,
            NavYourComputerLabel, NavThisPcLabel, NavSecurityLabel, NavInternetTestLabel, NavDriveHealthLabel, NavSystemCleanerLabel,
            NavFixItLabel, NavSettingsLabel, NavOverviewLabel, NavDebloatLabel,
            NavHomeGroupLabel, NavUpdatesGroupLabel, NavProtectionGroupLabel, NavStorageGroupLabel
        })
        {
            if (label is not null)
                label.Visibility = _navCollapsed ? Visibility.Collapsed : Visibility.Visible;
        }

        foreach (var button in new Button?[]
        {
            NavUpdatesButton, NavHealthButton, NavCompleteButton, NavMaintenanceButton,
            NavYourComputerButton, NavThisPcButton, NavSecurityButton, NavInternetTestButton, NavDriveHealthButton, NavSystemCleanerButton,
            NavFixItButton, NavSettingsButton, NavOverviewButton, NavDebloatButton,
            NavHomeGroupButton, NavUpdatesGroupButton, NavProtectionGroupButton,
            NavStorageGroupButton, NavToolsGroupButton
        })
        {
            if (button is null) continue;
            button.Padding = _navCollapsed ? new Thickness(0) : new Thickness(18, 0, 18, 0);
            bool groupHeader = button == NavHomeGroupButton
                || button == NavUpdatesGroupButton
                || button == NavProtectionGroupButton
                || button == NavStorageGroupButton
                || button == NavToolsGroupButton;
            button.HorizontalContentAlignment = _navCollapsed
                ? System.Windows.HorizontalAlignment.Center
                : groupHeader
                    ? System.Windows.HorizontalAlignment.Stretch
                    : System.Windows.HorizontalAlignment.Left;
            AlignNavIcon(button, _navCollapsed);
            string name = System.Windows.Automation.AutomationProperties.GetName(button);
            button.ToolTip = _navCollapsed && !string.IsNullOrWhiteSpace(name) ? name : null;
        }

        ApplyNavGroups();
        PlaceNavDividerTab();
        RefreshNavToggleChrome();
    }

    private void ApplyNavGroups()
    {
        bool open = !_navCollapsed;
        SetGroupChrome(NavHomeGroupButton, NavHomeGroupChevron, NavHomeGroupChildren, open, _homeGroupExpanded);
        SetGroupChrome(NavUpdatesGroupButton, NavUpdatesGroupChevron, NavUpdatesGroupChildren, open, _updatesGroupExpanded);
        SetGroupChrome(NavProtectionGroupButton, NavProtectionGroupChevron, NavProtectionGroupChildren, open, _protectionGroupExpanded);
        SetGroupChrome(NavStorageGroupButton, NavStorageGroupChevron, NavStorageGroupChildren, open, _storageGroupExpanded);
        SetGroupChrome(NavToolsGroupButton, NavToolsGroupChevron, NavToolsGroupChildren, open, _toolsGroupExpanded);
    }

    private static void SetGroupChrome(Button? header, TextBlock? chevron, StackPanel? children, bool open, bool expanded)
    {
        if (header is not null)
            header.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (chevron is not null)
        {
            chevron.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            chevron.Text = expanded ? "\uE70E" : "\uE70D";
        }
        if (children is null) return;
        children.Visibility = !open || expanded ? Visibility.Visible : Visibility.Collapsed;
        children.Margin = open ? new Thickness(12, 0, 0, 4) : new Thickness(0);
    }

    private static void AlignNavIcon(Button button, bool collapsed)
    {
        FrameworkElement? icon = button.Content as FrameworkElement;
        if (button.Content is StackPanel panel && panel.Children.Count > 0)
            icon = panel.Children[0] as FrameworkElement;
        if (button.Content is DockPanel dock)
        {
            foreach (var child in dock.Children)
            {
                if (child is StackPanel groupPanel && groupPanel.Children.Count > 0)
                {
                    icon = groupPanel.Children[0] as FrameworkElement;
                    break;
                }
            }
        }
        if (icon is null) return;
        icon.Margin = collapsed || button.Content is TextBlock ? new Thickness(0) : new Thickness(0, 0, 12, 0);
        icon.Width = 20;
        icon.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
        if (icon is TextBlock text)
            text.TextAlignment = TextAlignment.Center;
        if (icon is Viewbox)
            icon.Height = 20;
    }

    private string Ui(string english) =>
        UpdateExpress.Services.AppLanguage.ForLanguage(english, _schedule.Language);

    private string UiFormat(string english, params object[] args) =>
        UpdateExpress.Services.AppLanguage.FormatLanguage(english, _schedule.Language, args);

    private const double NavOpenWidth = 320;
    private const double NavCollapsedWidth = 64;
    private const double NavTabWidth = 16;

    /// <summary>Keep the blue tab centered on the divider when the menu is open or collapsed.</summary>
    private void PlaceNavDividerTab()
    {
        if (NavToggleButton is null) return;
        double navWidth = _navCollapsed ? NavCollapsedWidth : NavOpenWidth;
        NavToggleButton.Margin = new Thickness(navWidth - (NavTabWidth / 2), 20, 0, 0);
        NavToggleButton.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        NavToggleButton.VerticalAlignment = System.Windows.VerticalAlignment.Top;
    }

    private void RefreshNavToggleChrome()
    {
        string tip = Ui(_navCollapsed ? "Open menu" : "Collapse menu");
        if (NavToggleButton is not null)
        {
            NavToggleButton.ToolTip = tip;
            System.Windows.Automation.AutomationProperties.SetName(NavToggleButton, tip);
        }
        if (NavToggleCloseGlyph is not null)
            NavToggleCloseGlyph.Visibility = _navCollapsed ? Visibility.Collapsed : Visibility.Visible;
        if (NavToggleOpenGlyph is not null)
            NavToggleOpenGlyph.Visibility = _navCollapsed ? Visibility.Visible : Visibility.Collapsed;
        RefreshStatusPanelChrome();
    }

    private void RefreshStatusPanelChrome()
    {
        if (ResultsExpander is null) return;
        bool expanded = ResultsExpander.IsExpanded;
        string name = Ui(expanded
            ? "Collapse update and maintenance status"
            : "Expand update and maintenance status");
        ResultsExpander.ToolTip = name;
        System.Windows.Automation.AutomationProperties.SetName(ResultsExpander, name);
    }

    private static bool IsToolPage(string page) =>
        page is "yourcomputer" or "thispc" or "security" or "internet" or "drives" or "cleaner" or "fixit" or "debloat" or "proxy" or "settings" or "overview";

    private static string NormalizeShellPage(string page) =>
        page is "health" or "maintenance" or "complete" || IsToolPage(page) ? page : "updates";

    /// <summary>Switch the left nav. Every choice, including Tools, opens on the right.</summary>
    internal void ShowShellPage(string page)
    {
        _shellPage = NormalizeShellPage(page);
        if (_shellPage != "yourcomputer")
            _yourComputerView?.StopLiveUpdates();
        bool updates = _shellPage == "updates";
        bool health = _shellPage == "health";
        bool complete = _shellPage == "complete";
        bool maintenance = _shellPage == "maintenance";
        bool tool = IsToolPage(_shellPage);

        // The Updates health-check strip is gone. OS status is on the Updates title row.
        if (HealthSection is not null)
            HealthSection.Visibility = Visibility.Collapsed;
        if (HealthStatusSection is not null)
            HealthStatusSection.Visibility = health ? Visibility.Visible : Visibility.Collapsed;
        if (ResultsSection is not null)
            ResultsSection.Visibility = updates ? Visibility.Visible : Visibility.Collapsed;
        if (CompleteUpdateSection is not null)
            CompleteUpdateSection.Visibility = complete ? Visibility.Visible : Visibility.Collapsed;
        if (MaintenanceSection is not null)
            MaintenanceSection.Visibility = maintenance ? Visibility.Visible : Visibility.Collapsed;
        if (ToolPageHost is not null)
        {
            if (tool)
            {
                ToolPageHost.Content = CreateToolPage(_shellPage);
                ToolPageHost.Visibility = Visibility.Visible;
                _toolPageLanguage = _schedule.Language;
            }
            else
            {
                ToolPageHost.Visibility = Visibility.Collapsed;
            }
        }

        if (updates && ResultsExpander is not null)
            ResultsExpander.IsExpanded = true;
        if (maintenance && MaintenanceExpander is not null)
            MaintenanceExpander.IsExpanded = true;
        if (health)
        {
            // Ask every time. A previous report must not start the internet test automatically.
            _ = RefreshHealthStatusReportAsync(force: false);
        }

        ApplyNavSelection(NavUpdatesButton, updates);
        ApplyNavSelection(NavHealthButton, health);
        ApplyNavSelection(NavCompleteButton, complete);
        ApplyNavSelection(NavMaintenanceButton, maintenance);
        ApplyNavSelection(NavYourComputerButton, _shellPage == "yourcomputer");
        ApplyNavSelection(NavThisPcButton, _shellPage == "thispc");
        ApplyNavSelection(NavSecurityButton, _shellPage == "security");
        ApplyNavSelection(NavInternetTestButton, _shellPage == "internet");
        ApplyNavSelection(NavDriveHealthButton, _shellPage == "drives");
        ApplyNavSelection(NavSystemCleanerButton, _shellPage == "cleaner");
        ApplyNavSelection(NavFixItButton, _shellPage == "fixit");
        ApplyNavSelection(NavSettingsButton, _shellPage is "settings" or "proxy");
        ApplyNavSelection(NavOverviewButton, _shellPage == "overview");
        ApplyNavSelection(NavDebloatButton, _shellPage == "debloat");
        ExpandNavGroupForPage(_shellPage);
        RefreshShellPageChrome();
        if (MainScroll is not null)
            MainScroll.ScrollToHome();
        ApplyResultsRowLayout();
        if (_languageReady)
            ApplyLanguage();
    }

    private FrameworkElement CreateToolPage(string page)
    {
        switch (page)
        {
            case "yourcomputer":
                _yourComputerView?.StopLiveUpdates();
                bool dashboardNorwegian = _schedule.Language == "no";
                _yourComputerView = new YourComputerView(
                    dashboardNorwegian,
                    LatestHealthScore,
                    () => ShowShellPage("drives"),
                    () => ShowShellPage("health"),
                    CreateThisPcView);
                return _yourComputerView;
            case "thispc":
                return CreateThisPcView();
            case "security":
                bool securityNorwegian = _schedule.Language == "no";
                if (_securityView is null || _securityViewNorwegian != securityNorwegian)
                {
                    _securityView?.Shutdown();
                    _securityView = new SecurityOverviewView(securityNorwegian, _securitySnapshot, FormatTime, hostedInShell: true);
                    _securityViewNorwegian = securityNorwegian;
                    _securityView.AssessmentCompleted += snapshot =>
                    {
                        _securitySnapshot = snapshot;
                        RefreshSecurityShield();
                    };
                }
                else if (!_securityView.IsScanning)
                    _ = _securityView.StartScanAsync();
                return _securityView;
            case "internet":
                _internetView ??= new NetworkInternetView(this);
                _internetView.ApplyLanguage(_schedule.Language == "no");
                _internetView.ApplyAppearance();
                return _internetView;
            case "drives":
                _driveHealthView ??= new DriveHealthView(this);
                _driveHealthView.ApplyLanguage(_schedule.Language == "no");
                if (_driveHealthView.IsLoaded)
                    _ = _driveHealthView.ReloadNowAsync();
                return _driveHealthView;
            case "cleaner":
                _systemCleanerView ??= new SystemCleanerView(this);
                _systemCleanerView.ApplyLanguage(_schedule.Language == "no");
                return _systemCleanerView;
            case "fixit":
                _fixItView ??= new FixItView(this);
                _fixItView.ApplyLanguage(_schedule.Language == "no");
                SetHistoryActionsEnabled(_historyActionsEnabled);
                SetFixItHealthEnabled(!_healthCheckRunning);
                SetFixItDiagnosticsBusy(_diagnosticsRunning);
                return _fixItView;
            case "debloat":
                _debloatView ??= new DebloatView(this);
                _debloatView.ApplyLanguage(_schedule.Language == "no");
                return _debloatView;
            case "proxy":
                _proxyView = new ProxySettingsView();
                return _proxyView;
            case "settings":
                if (_settingsView is not null)
                {
                    _settingsView.Saved -= OnHostedSettingsSaved;
                    _settingsView.ProxySettingsRequested -= ShowProxySettings;
                }
                _settingsView = new SettingsView(hostedInShell: true);
                _settingsView.Saved += OnHostedSettingsSaved;
                _settingsView.ProxySettingsRequested += ShowProxySettings;
                return _settingsView;
            default:
                _overviewView = new ProductOverviewView(_schedule.Language == "no", hostedInShell: true);
                return _overviewView;
        }
    }

    private PcInfoView CreateThisPcView()
    {
        if (MachineIdentityPanel is not null)
            MachineIdentityPanel.Visibility = Visibility.Collapsed;
        bool norwegian = _schedule.Language == "no";
        RefreshUptime();
        var os = WindowsSupportReader.Read();
        _thisPcView = new PcInfoView(
            norwegian,
            _machineIdentity,
            os.Name,
            WindowsBuildNumber(),
            UptimeValue?.Text ?? "—",
            UptimeValue?.ToolTip as string ?? UptimeCopyText(),
            LocalNetworkReader.Read(),
            hostedInShell: true);
        return _thisPcView;
    }

    /// <summary>Existing health-check score only. Null until a report has been produced.</summary>
    private int? LatestHealthScore()
    {
        var report = _healthStatusReport;
        if (report is null) return null;
        if (report.Assessment?.Score.SystemHealthScore is int scored)
            return scored;
        if (report.Items.Count == 0 && report.Assessment is null)
            return null;
        return report.SystemHealthScore;
    }

    private void OnHostedSettingsSaved()
    {
        _schedule = ReminderSchedule.Load();
        ApplyLanguage();
    }

    /// <summary>
    /// Hosted pages own their text, so a language change has to refresh the ones that
    /// were built for the previous language. Pages that already call ApplyLanguage keep
    /// their live readings.
    /// </summary>
    private void RefreshHostedToolPageLanguage()
    {
        if (ToolPageHost is null || ToolPageHost.Visibility != Visibility.Visible || !IsToolPage(_shellPage))
            return;
        if (_shellPage is "internet" or "drives" or "cleaner" or "fixit" or "debloat")
        {
            _toolPageLanguage = _schedule.Language;
            return;
        }
        if (string.Equals(_toolPageLanguage, _schedule.Language, StringComparison.OrdinalIgnoreCase))
            return;
        ToolPageHost.Content = CreateToolPage(_shellPage);
        _toolPageLanguage = _schedule.Language;
    }

    private static void ApplyNavSelection(Button? button, bool selected)
    {
        if (button is null) return;
        button.Tag = selected ? "Selected" : null;
    }

    private void RefreshShellPageChrome()
    {
        string title = Ui(_shellPage switch
        {
            "health" => "Health Check status",
            "complete" => "Complete Windows Update",
            "maintenance" => "Maintenance",
            "yourcomputer" => "Your computer",
            "thispc" => "This PC",
            "security" => "Security Overview",
            "internet" => "Internet test",
            "drives" => "Harddrive status",
            "cleaner" => "System cleaner",
            "fixit" => "Fix update issues",
            "proxy" => "Proxy settings",
            "settings" => "Settings",
            "overview" => "Update Express - overview",
            "debloat" => "Debloat",
            _ => "Updates"
        });
        string subtitle = Ui(_shellPage switch
        {
            "health" => "Status report for Defender, firewall, updates, disks, internet, and overall score",
            "complete" => "Run Windows updates until this PC is current",
            "maintenance" => "Schedule automatic maintenance and notifications",
            "yourcomputer" => "Live CPU, memory, and free space while this page is open",
            "thispc" => "PC information",
            "security" => "Security Overview",
            "internet" => "Internet test",
            "drives" => "Harddrive status",
            "cleaner" => "Scan and clean junk files",
            "fixit" => "Fix update issues",
            "proxy" => "Connection-test proxy and saved PAC profile",
            "settings" => "Language, appearance, clock, date format, and install logs",
            "overview" => "About Update Express vs Windows Update",
            "debloat" => "Review preinstalled Store apps and remove only the ones you select",
            _ => "Search, install, and review Windows, driver, and application updates"
        });
        if (ShellPageTitle is not null)
            ShellPageTitle.Text = title;
        if (ShellPageSubtitle is not null)
        {
            // Drop a subtitle that only repeats the page title. Keep one that adds information.
            bool repeatsTitle = string.Equals(subtitle, title, StringComparison.Ordinal);
            ShellPageSubtitle.Text = repeatsTitle ? "" : subtitle;
            ShellPageSubtitle.Visibility = repeatsTitle ? Visibility.Collapsed : Visibility.Visible;
        }
        bool updatesPage = _shellPage == "updates";
        if (OperatingSystemTitleLine is not null)
            OperatingSystemTitleLine.Visibility = updatesPage ? Visibility.Visible : Visibility.Collapsed;
        RefreshIdentityQr();
        if (UpdatesNoticePanel is not null)
            UpdatesNoticePanel.Visibility = updatesPage ? Visibility.Visible : Visibility.Collapsed;
        if (OperatingSystemCaption is not null)
            OperatingSystemCaption.Text = Ui(UpdatesOsTitleLine.CaptionKey);
        if (AppSubtitle is not null)
        {
            // The shared Windows Update line stays off Updates, Tools, and Health Check status.
            AppSubtitle.Visibility = updatesPage || IsToolPage(_shellPage) || _shellPage == "health"
                ? Visibility.Collapsed
                : Visibility.Visible;
        }
        if (NavUpdatesLabel is not null)
            NavUpdatesLabel.Text = Ui("Updates");
        if (NavHealthLabel is not null)
            NavHealthLabel.Text = Ui("Health Check status");
        RefreshHealthStatusChrome();
        if (NavCompleteLabel is not null)
            NavCompleteLabel.Text = Ui("Complete Windows Update");
        if (NavMaintenanceLabel is not null)
            NavMaintenanceLabel.Text = Ui("Maintenance");
        if (NavToolsHeading is not null)
            NavToolsHeading.Text = Ui("Tools");
        if (NavYourComputerLabel is not null)
            NavYourComputerLabel.Text = Ui("Your computer");
        if (NavThisPcLabel is not null)
            NavThisPcLabel.Text = Ui("This PC");
        if (NavSecurityLabel is not null)
            NavSecurityLabel.Text = Ui("Security Overview");
        if (NavInternetTestLabel is not null)
            NavInternetTestLabel.Text = Ui("Internet test");
        if (NavDriveHealthLabel is not null)
            NavDriveHealthLabel.Text = Ui("Harddrive status");
        if (NavSystemCleanerLabel is not null)
            NavSystemCleanerLabel.Text = Ui("System cleaner");
        if (NavFixItLabel is not null)
            NavFixItLabel.Text = Ui("Fix update issues");
        if (NavSettingsLabel is not null)
            NavSettingsLabel.Text = Ui("Settings");
        if (NavOverviewLabel is not null)
            NavOverviewLabel.Text = Ui("Update Express - overview");
        if (NavDebloatLabel is not null)
            NavDebloatLabel.Text = Ui("Debloat");
        if (NavHomeGroupLabel is not null)
            NavHomeGroupLabel.Text = Ui("Home");
        if (NavUpdatesGroupLabel is not null)
            NavUpdatesGroupLabel.Text = Ui("Updates");
        if (NavProtectionGroupLabel is not null)
            NavProtectionGroupLabel.Text = Ui("Protection");
        if (NavStorageGroupLabel is not null)
            NavStorageGroupLabel.Text = Ui("Storage");
        if (NavYourComputerButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavYourComputerButton, NavYourComputerLabel?.Text ?? Ui("Your computer"));
        if (NavThisPcButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavThisPcButton, NavThisPcLabel?.Text ?? Ui("This PC"));
        if (NavSecurityButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavSecurityButton, NavSecurityLabel?.Text ?? Ui("Security Overview"));
        if (NavInternetTestButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavInternetTestButton, NavInternetTestLabel?.Text ?? Ui("Internet test"));
        if (NavDriveHealthButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavDriveHealthButton, NavDriveHealthLabel?.Text ?? Ui("Harddrive status"));
        if (NavSystemCleanerButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavSystemCleanerButton, NavSystemCleanerLabel?.Text ?? Ui("System cleaner"));
        if (NavFixItButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavFixItButton, NavFixItLabel?.Text ?? Ui("Fix update issues"));
        if (NavSettingsButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavSettingsButton, NavSettingsLabel?.Text ?? Ui("Settings"));
        if (NavOverviewButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavOverviewButton, NavOverviewLabel?.Text ?? Ui("Update Express - overview"));
        if (NavDebloatButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavDebloatButton, NavDebloatLabel?.Text ?? Ui("Debloat"));
        if (NavHomeGroupButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavHomeGroupButton, NavHomeGroupLabel?.Text ?? Ui("Home"));
        if (NavUpdatesGroupButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavUpdatesGroupButton, NavUpdatesGroupLabel?.Text ?? Ui("Updates"));
        if (NavProtectionGroupButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavProtectionGroupButton, NavProtectionGroupLabel?.Text ?? Ui("Protection"));
        if (NavStorageGroupButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavStorageGroupButton, NavStorageGroupLabel?.Text ?? Ui("Storage"));
        if (NavToolsGroupButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavToolsGroupButton, NavToolsHeading?.Text ?? Ui("Tools"));
        if (NavCompleteButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavCompleteButton, NavCompleteLabel?.Text ?? Ui("Complete Windows Update"));
        if (NavUpdatesButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavUpdatesButton, NavUpdatesLabel?.Text ?? Ui("Updates"));
        if (NavHealthButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavHealthButton, NavHealthLabel?.Text ?? Ui("Health Check status"));
        if (NavMaintenanceButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavMaintenanceButton, NavMaintenanceLabel?.Text ?? Ui("Maintenance"));
        // Check for updates belongs only on Oppdateringer — not Helsesjekk status / Complete / Maintenance / Tools.
        if (ScanButton is not null)
            ScanButton.Visibility = _shellPage == "updates" ? Visibility.Visible : Visibility.Collapsed;
        if (UnattendedScriptButton is not null)
        {
            bool showScript = _shellPage is "maintenance" or "settings";
            UnattendedScriptButton.Visibility = showScript ? Visibility.Visible : Visibility.Collapsed;
            UnattendedScriptButton.Content = Ui("Unattended script");
        }
        PlaceInternetStartButton();
        RefreshWindows11AssistantButton();
        RefreshUpdateStatusPanel();
        RefreshSecurityShield();
        RefreshNavToggleChrome();
        ApplyNavCollapsed();
    }

    private void ExpandNavGroupForPage(string page)
    {
        // The Updates page is the startup page. Keep the menu closed until a group is opened.
        if (!_navGroupOpenedByUser) return;
        if (page is "debloat" or "settings" or "overview" or "proxy") return;
        CloseNavGroups();
        if (page is "yourcomputer" or "thispc" or "health") _homeGroupExpanded = true;
        else if (page is "updates" or "complete") _updatesGroupExpanded = true;
        else if (page == "security") _protectionGroupExpanded = true;
        else if (page is "drives" or "cleaner") _storageGroupExpanded = true;
        else if (page is "maintenance" or "internet" or "fixit") _toolsGroupExpanded = true;
    }

    /// <summary>Internett-test keeps the title and info icon, with Start on that same line.</summary>
    private void PlaceInternetStartButton()
    {
        if (InternetTitleActionHost is null) return;
        bool onInternetPage = _shellPage == "internet" && _internetView is not null;
        if (onInternetPage)
        {
            InternetTitleActionHost.Visibility = Visibility.Visible;
            _internetView!.PlaceStartButtonOnTitleLine(InternetTitleActionHost);
            return;
        }

        _internetView?.RestoreStartButtonToView();
        InternetTitleActionHost.Visibility = Visibility.Collapsed;
    }
}
