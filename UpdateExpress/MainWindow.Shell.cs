using System.Windows;
using System.Windows.Controls;

namespace UpdateExpress;

public partial class MainWindow
{
    private string _shellPage = "updates";

    private void NavUpdates_Click(object sender, RoutedEventArgs e) => ShowShellPage("updates");

    private void NavHealth_Click(object sender, RoutedEventArgs e) => ShowShellPage("health");

    private void NavMaintenance_Click(object sender, RoutedEventArgs e) => ShowShellPage("maintenance");

    /// <summary>Switch the PC Assist-style left nav without removing any existing controls.</summary>
    internal void ShowShellPage(string page)
    {
        _shellPage = page is "health" or "maintenance" ? page : "updates";
        bool updates = _shellPage == "updates";
        bool health = _shellPage == "health";
        bool maintenance = _shellPage == "maintenance";

        if (HealthSection is not null)
            HealthSection.Visibility = updates || health ? Visibility.Visible : Visibility.Collapsed;
        if (ResultsSection is not null)
            ResultsSection.Visibility = updates ? Visibility.Visible : Visibility.Collapsed;
        if (CompleteUpdateSection is not null)
            CompleteUpdateSection.Visibility = updates ? Visibility.Visible : Visibility.Collapsed;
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
        if (NavMaintenanceLabel is not null)
            NavMaintenanceLabel.Text = norwegian ? "Vedlikehold" : "Maintenance";
    }
}
