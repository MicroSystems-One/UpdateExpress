using System.Windows;
using System.Windows.Controls;

namespace UpdateExpress;

public partial class MainWindow
{
    private string _shellPage = "updates";
    private bool _navCollapsed;

    private void NavUpdates_Click(object sender, RoutedEventArgs e) => ShowShellPage("updates");

    private void NavHealth_Click(object sender, RoutedEventArgs e) => ShowShellPage("health");

    private void NavComplete_Click(object sender, RoutedEventArgs e) => ShowShellPage("complete");

    private void NavMaintenance_Click(object sender, RoutedEventArgs e) => ShowShellPage("maintenance");

    private void NavSecurity_Click(object sender, RoutedEventArgs e) => SecurityOverviewShield_Click(sender, e);

    private void NavProxy_Click(object sender, RoutedEventArgs e) => ShowProxySettings();

    private void NavSettings_Click(object sender, RoutedEventArgs e) => ShowSettings();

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
            NavThisPcLabel, NavSecurityLabel, NavNetworkSpeedLabel, NavNetworkStabilityLabel, NavDriveHealthLabel,
            NavFixItLabel, NavProxyLabel, NavSettingsLabel
        })
        {
            if (label is not null)
                label.Visibility = _navCollapsed ? Visibility.Collapsed : Visibility.Visible;
        }

        foreach (var button in new Button?[]
        {
            NavUpdatesButton, NavHealthButton, NavCompleteButton, NavMaintenanceButton,
            NavThisPcButton, NavSecurityButton, NavNetworkSpeedButton, NavNetworkStabilityButton, NavDriveHealthButton,
            NavFixItButton, NavProxyButton, NavSettingsButton
        })
        {
            if (button is null) continue;
            button.Padding = _navCollapsed ? new Thickness(0) : new Thickness(18, 0, 18, 0);
            button.HorizontalContentAlignment = _navCollapsed
                ? System.Windows.HorizontalAlignment.Center
                : System.Windows.HorizontalAlignment.Left;
            AlignNavIcon(button, _navCollapsed);
            string name = System.Windows.Automation.AutomationProperties.GetName(button);
            button.ToolTip = _navCollapsed && !string.IsNullOrWhiteSpace(name) ? name : null;
        }

        if (NavToggleButton is not null)
        {
            NavToggleButton.Padding = _navCollapsed ? new Thickness(0) : new Thickness(18, 0, 18, 0);
            NavToggleButton.HorizontalContentAlignment = _navCollapsed
                ? System.Windows.HorizontalAlignment.Center
                : System.Windows.HorizontalAlignment.Left;
            NavToggleButton.HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch;
            NavToggleButton.Width = double.NaN;
        }

        RefreshNavToggleChrome();
    }

    private static void AlignNavIcon(Button button, bool collapsed)
    {
        FrameworkElement? icon = button.Content as FrameworkElement;
        if (button.Content is StackPanel panel && panel.Children.Count > 0)
            icon = panel.Children[0] as FrameworkElement;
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

    private void RefreshNavToggleChrome()
    {
        string tip = Ui(_navCollapsed ? "Open menu" : "Collapse menu");
        if (NavToggleButton is not null)
        {
            NavToggleButton.ToolTip = tip;
            System.Windows.Automation.AutomationProperties.SetName(NavToggleButton, tip);
        }
    }

    /// <summary>Switch the PC Assist-style left nav. Tools that moved into the nav stay on that entry.</summary>
    internal void ShowShellPage(string page)
    {
        _shellPage = page is "health" or "maintenance" or "complete" ? page : "updates";
        bool updates = _shellPage == "updates";
        bool health = _shellPage == "health";
        bool complete = _shellPage == "complete";
        bool maintenance = _shellPage == "maintenance";

        if (HealthSection is not null)
            HealthSection.Visibility = updates || health ? Visibility.Visible : Visibility.Collapsed;
        if (ResultsSection is not null)
            ResultsSection.Visibility = updates ? Visibility.Visible : Visibility.Collapsed;
        if (CompleteUpdateSection is not null)
            CompleteUpdateSection.Visibility = complete ? Visibility.Visible : Visibility.Collapsed;
        if (MaintenanceSection is not null)
            MaintenanceSection.Visibility = maintenance ? Visibility.Visible : Visibility.Collapsed;

        if (health && WindowsUpdateControlExpander is not null)
            WindowsUpdateControlExpander.IsExpanded = true;
        if (updates && ResultsExpander is not null)
            ResultsExpander.IsExpanded = true;
        if (maintenance && MaintenanceExpander is not null)
            MaintenanceExpander.IsExpanded = true;

        ApplyNavSelection(NavUpdatesButton, updates);
        ApplyNavSelection(NavHealthButton, health);
        ApplyNavSelection(NavCompleteButton, complete);
        ApplyNavSelection(NavMaintenanceButton, maintenance);
        RefreshShellPageChrome();
        if (MainScroll is not null)
            MainScroll.ScrollToHome();
        ApplyResultsRowLayout();
        if (_languageReady)
            ApplyLanguage();
    }

    private static void ApplyNavSelection(Button? button, bool selected)
    {
        if (button is null) return;
        button.Tag = selected ? "Selected" : null;
    }

    private void RefreshShellPageChrome()
    {
        if (ShellPageTitle is not null)
        {
            ShellPageTitle.Text = Ui(_shellPage switch
            {
                "health" => "Health Check",
                "complete" => "Complete Windows Update",
                "maintenance" => "Maintenance",
                _ => "Updates"
            });
        }
        if (ShellPageSubtitle is not null)
        {
            ShellPageSubtitle.Text = Ui(_shellPage switch
            {
                "health" => "See Windows, Defender, and connectivity status for this PC",
                "complete" => "Run Windows updates until this PC is current",
                "maintenance" => "Schedule automatic maintenance and notifications",
                _ => "Search, install, and review Windows, driver, and application updates"
            });
        }
        if (NavUpdatesLabel is not null)
            NavUpdatesLabel.Text = Ui("Updates");
        if (NavHealthLabel is not null)
            NavHealthLabel.Text = Ui("Health Check");
        if (NavCompleteLabel is not null)
            NavCompleteLabel.Text = Ui("Complete Windows Update");
        if (NavMaintenanceLabel is not null)
            NavMaintenanceLabel.Text = Ui("Maintenance");
        if (NavToolsHeading is not null)
            NavToolsHeading.Text = Ui("Tools");
        if (NavThisPcLabel is not null)
            NavThisPcLabel.Text = Ui("This PC");
        if (NavSecurityLabel is not null)
            NavSecurityLabel.Text = Ui("Security Overview");
        if (NavNetworkSpeedLabel is not null)
            NavNetworkSpeedLabel.Text = Ui("Internet speedtest");
        if (NavNetworkStabilityLabel is not null)
            NavNetworkStabilityLabel.Text = Ui("Internet stability test");
        if (NavDriveHealthLabel is not null)
            NavDriveHealthLabel.Text = Ui("Hard disk status");
        if (NavFixItLabel is not null)
            NavFixItLabel.Text = Ui("Fix update issues");
        if (NavProxyLabel is not null)
            NavProxyLabel.Text = Ui("Proxy settings");
        if (NavSettingsLabel is not null)
            NavSettingsLabel.Text = Ui("Settings");
        if (NavThisPcButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavThisPcButton, NavThisPcLabel?.Text ?? Ui("This PC"));
        if (NavSecurityButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavSecurityButton, NavSecurityLabel?.Text ?? Ui("Security Overview"));
        if (NavNetworkSpeedButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavNetworkSpeedButton, NavNetworkSpeedLabel?.Text ?? Ui("Internet speedtest"));
        if (NavNetworkStabilityButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavNetworkStabilityButton, NavNetworkStabilityLabel?.Text ?? Ui("Internet stability test"));
        if (NavDriveHealthButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavDriveHealthButton, NavDriveHealthLabel?.Text ?? Ui("Hard disk status"));
        if (NavFixItButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavFixItButton, NavFixItLabel?.Text ?? Ui("Fix update issues"));
        if (NavProxyButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavProxyButton, NavProxyLabel?.Text ?? Ui("Proxy settings"));
        if (NavSettingsButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavSettingsButton, NavSettingsLabel?.Text ?? Ui("Settings"));
        if (NavCompleteButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavCompleteButton, NavCompleteLabel?.Text ?? Ui("Complete Windows Update"));
        if (NavUpdatesButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavUpdatesButton, NavUpdatesLabel?.Text ?? Ui("Updates"));
        if (NavHealthButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavHealthButton, NavHealthLabel?.Text ?? Ui("Health Check"));
        if (NavMaintenanceButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavMaintenanceButton, NavMaintenanceLabel?.Text ?? Ui("Maintenance"));
        RefreshSecurityShield();
        RefreshNavToggleChrome();
        ApplyNavCollapsed();
    }
}
