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
            NavThisPcLabel, NavSecurityLabel, NavNetworkSpeedLabel, NavDriveHealthLabel,
            NavFixItLabel, NavProxyLabel, NavSettingsLabel
        })
        {
            if (label is not null)
                label.Visibility = _navCollapsed ? Visibility.Collapsed : Visibility.Visible;
        }

        foreach (var button in new Button?[]
        {
            NavUpdatesButton, NavHealthButton, NavCompleteButton, NavMaintenanceButton,
            NavThisPcButton, NavSecurityButton, NavNetworkSpeedButton, NavDriveHealthButton,
            NavFixItButton, NavProxyButton, NavSettingsButton
        })
        {
            if (button is null) continue;
            button.Padding = _navCollapsed ? new Thickness(0) : new Thickness(18, 0, 18, 0);
            button.HorizontalContentAlignment = _navCollapsed
                ? System.Windows.HorizontalAlignment.Center
                : System.Windows.HorizontalAlignment.Left;
            string name = System.Windows.Automation.AutomationProperties.GetName(button);
            button.ToolTip = _navCollapsed && !string.IsNullOrWhiteSpace(name) ? name : null;
        }

        if (NavToggleButton is not null)
        {
            NavToggleButton.HorizontalAlignment = _navCollapsed
                ? System.Windows.HorizontalAlignment.Center
                : System.Windows.HorizontalAlignment.Left;
            NavToggleButton.Width = _navCollapsed ? 40 : double.NaN;
        }

        RefreshNavToggleChrome();
    }

    private void RefreshNavToggleChrome()
    {
        bool norwegian = _schedule.Language == "no";
        string tip = _navCollapsed
            ? (norwegian ? "Åpne menyen" : "Open menu")
            : (norwegian ? "Lukk menyen" : "Collapse menu");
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
    }

    private static void ApplyNavSelection(Button? button, bool selected)
    {
        if (button is null) return;
        button.Tag = selected ? "Selected" : null;
    }

    private void RefreshShellPageChrome()
    {
        bool norwegian = _schedule.Language == "no";
        if (ShellPageTitle is not null)
        {
            ShellPageTitle.Text = _shellPage switch
            {
                "health" => norwegian ? "Helsesjekk" : "Health Check",
                "complete" => norwegian ? "Fullstendig Windows-oppdatering" : "Complete Windows Update",
                "maintenance" => norwegian ? "Vedlikehold" : "Maintenance",
                _ => norwegian ? "Oppdateringer" : "Updates"
            };
        }
        if (ShellPageSubtitle is not null)
        {
            ShellPageSubtitle.Text = _shellPage switch
            {
                "health" => norwegian
                    ? "Se Windows-, Defender- og tilkoblingsstatus for denne PC-en"
                    : "See Windows, Defender, and connectivity status for this PC",
                "complete" => norwegian
                    ? "Kjør Windows-oppdateringer til PC-en er ajour"
                    : "Run Windows updates until this PC is current",
                "maintenance" => norwegian
                    ? "Planlegg automatisk vedlikehold og varsler"
                    : "Schedule automatic maintenance and notifications",
                _ => norwegian
                    ? "Søk, installer og se gjennom Windows-, driver- og programoppdateringer"
                    : "Search, install, and review Windows, driver, and application updates"
            };
        }
        if (NavUpdatesLabel is not null)
            NavUpdatesLabel.Text = norwegian ? "Oppdateringer" : "Updates";
        if (NavHealthLabel is not null)
            NavHealthLabel.Text = norwegian ? "Helsesjekk" : "Health Check";
        if (NavCompleteLabel is not null)
            NavCompleteLabel.Text = norwegian ? "Fullstendig Windows-oppdatering" : "Complete Windows Update";
        if (NavMaintenanceLabel is not null)
            NavMaintenanceLabel.Text = norwegian ? "Vedlikehold" : "Maintenance";
        if (NavToolsHeading is not null)
            NavToolsHeading.Text = norwegian ? "Verktøy" : "Tools";
        if (NavThisPcLabel is not null)
            NavThisPcLabel.Text = norwegian ? "Denne PCen" : "This PC";
        if (NavSecurityLabel is not null)
            NavSecurityLabel.Text = norwegian ? "Sikkerhetsoversikt" : "Security Overview";
        if (NavNetworkSpeedLabel is not null)
            NavNetworkSpeedLabel.Text = norwegian ? "Internett-speedtest" : "Internet speedtest";
        if (NavDriveHealthLabel is not null)
            NavDriveHealthLabel.Text = norwegian ? "Harddisk helse" : "Harddrive health";
        if (NavFixItLabel is not null)
            NavFixItLabel.Text = "FIX IT!";
        if (NavProxyLabel is not null)
            NavProxyLabel.Text = norwegian ? "Proxy-innstillinger" : "Proxy settings";
        if (NavSettingsLabel is not null)
            NavSettingsLabel.Text = norwegian ? "Innstillinger" : "Settings";
        if (NavThisPcButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavThisPcButton, NavThisPcLabel?.Text ?? "This PC");
        if (NavSecurityButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavSecurityButton, NavSecurityLabel?.Text ?? "Security Overview");
        if (NavNetworkSpeedButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavNetworkSpeedButton, NavNetworkSpeedLabel?.Text ?? "Internet speedtest");
        if (NavDriveHealthButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavDriveHealthButton, NavDriveHealthLabel?.Text ?? "Harddrive health");
        if (NavFixItButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavFixItButton, norwegian ? "Åpne FIX IT!" : "Open FIX IT!");
        if (NavProxyButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavProxyButton, NavProxyLabel?.Text ?? "Proxy settings");
        if (NavSettingsButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavSettingsButton, NavSettingsLabel?.Text ?? "Settings");
        if (NavCompleteButton is not null)
            System.Windows.Automation.AutomationProperties.SetName(NavCompleteButton, NavCompleteLabel?.Text ?? "Complete Windows Update");
        RefreshSecurityShield();
        RefreshNavToggleChrome();
        if (_navCollapsed)
            ApplyNavCollapsed();
    }
}
