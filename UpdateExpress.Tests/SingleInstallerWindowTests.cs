using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public sealed class SingleInstallerWindowTests
{
    [Fact]
    public void Clean_install_stays_in_the_launcher_window_through_the_three_steps()
    {
        WpfTestHost.Run(() =>
        {
            var launcher = new LauncherWindow();
            Assert.False(launcher.ShowingInstallWizard);
            Assert.Equal("Windows Update Express – MicroSystems", launcher.Title);
            Assert.Equal(4, HomeButtons(launcher).Count);

            launcher.BeginCleanInstall();

            Assert.True(launcher.ShowingInstallWizard);
            Assert.NotNull(launcher.HostedInstallWizard);
            Assert.True(launcher.HostedInstallWizard!.Hosted);
            Assert.Equal(
                AppLanguage.ForLanguage("Update Express – Installation options", MaintenanceSetup.IsNorwegian() ? "no" : "en"),
                launcher.Title);
            Assert.Equal(0, launcher.HostedInstallWizard.Page);
            Assert.Contains(Texts(launcher), text => text.Contains("1", StringComparison.Ordinal));
            Assert.False(launcher.HostedInstallWizard.IsVisible);
            Assert.False(launcher.HostedInstallWizard.IsLoaded);
            Assert.DoesNotContain(
                Application.Current.Windows.OfType<InstallationOptionsWindow>(),
                window => window.Hosted);

            ClickNav(launcher, next: true);
            Assert.Equal(1, launcher.HostedInstallWizard.Page);
            ClickNav(launcher, next: true);
            Assert.Equal(2, launcher.HostedInstallWizard.Page);
            Assert.Contains(
                AppLanguage.ForLanguage("Install", MaintenanceSetup.IsNorwegian() ? "no" : "en"),
                NavButtons(launcher).Select(b => b.Content?.ToString()));

            ClickNav(launcher, next: false);
            Assert.Equal(1, launcher.HostedInstallWizard.Page);

            ClickCancel(launcher);
            Assert.False(launcher.ShowingInstallWizard);
            Assert.Equal("Windows Update Express – MicroSystems", launcher.Title);
            Assert.Equal(4, HomeButtons(launcher).Count);
        });
    }

    [Fact]
    public void Merknad_label_help_and_input_are_left_aligned_on_install_step_one()
    {
        WpfTestHost.Run(() =>
        {
            var launcher = new LauncherWindow();
            launcher.Show();
            launcher.BeginCleanInstall();
            launcher.UpdateLayout();

            var texts = Descendants<TextBlock>(launcher).ToList();
            var label = texts.First(t => t.Text == AppLanguage.ForLanguage("Tags", MaintenanceSetup.IsNorwegian() ? "no" : "en"));
            var help = texts.First(t => t.Text == AppLanguage.ForLanguage(
                "Name of the person who uses the machine, or the place where the machine stands. Optional, max 20 characters.",
                MaintenanceSetup.IsNorwegian() ? "no" : "en"));
            var input = Descendants<TextBox>(launcher).Single(b => b.MaxLength == MachineTag.MaxLength);
            var scope = texts.First(t => t.Text == AppLanguage.ForLanguage("Installation scope", MaintenanceSetup.IsNorwegian() ? "no" : "en"));

            Assert.Equal(HorizontalAlignment.Left, label.HorizontalAlignment);
            Assert.Equal(HorizontalAlignment.Left, help.HorizontalAlignment);
            Assert.Equal(TextAlignment.Left, help.TextAlignment);
            Assert.Equal(HorizontalAlignment.Left, input.HorizontalAlignment);

            var origin = scope.TranslatePoint(new System.Windows.Point(0, 0), launcher);
            Assert.Equal(origin.X, label.TranslatePoint(new System.Windows.Point(0, 0), launcher).X, 1);
            Assert.Equal(origin.X, help.TranslatePoint(new System.Windows.Point(0, 0), launcher).X, 1);
            Assert.Equal(origin.X, input.TranslatePoint(new System.Windows.Point(0, 0), launcher).X, 1);

            launcher.Close();
        });
    }

    [Fact]
    public void Standalone_install_options_can_open_page_two()
    {
        WpfTestHost.Run(() =>
        {
            var dialog = new InstallationOptionsWindow(false, serverOs: false, serverTestSwitch: false, norwegian: false);
            dialog.GoToPage(1);
            Assert.Equal(1, dialog.Page);
            dialog.GoToPage(0);
            dialog.GoToPage(1);
            Assert.Equal(1, dialog.Page);
        });
    }

    [Fact]
    public void Hosted_install_closes_the_same_window_when_maintenance_is_skipped()
    {
        WpfTestHost.Run(() =>
        {
            bool previous = InstallationManager.PreviewHostedInstallWithoutMaintenance;
            InstallationManager.PreviewHostedInstallWithoutMaintenance = true;
            try
            {
                var launcher = new LauncherWindow();
                launcher.Show();
                launcher.BeginCleanInstall();
                launcher.HostedInstallWizard!.GoToPage(2);
                foreach (var box in Descendants<CheckBox>(launcher))
                {
                    string label = box.Content?.ToString() ?? "";
                    if (label.Contains("service", StringComparison.OrdinalIgnoreCase)
                        || label.Contains("tjeneste", StringComparison.OrdinalIgnoreCase))
                        box.IsChecked = false;
                }
                ClickInstall(launcher);
                Assert.False(launcher.IsVisible);
                Assert.DoesNotContain(
                    Application.Current.Windows.OfType<InstallationOptionsWindow>(),
                    window => window.Hosted);
            }
            finally
            {
                InstallationManager.PreviewHostedInstallWithoutMaintenance = previous;
            }
        });
    }

    [Fact]
    public void Repair_run_and_uninstall_keep_their_existing_launcher_actions()
    {
        string root = RepoRoot();
        string launcher = File.ReadAllText(Path.Combine(root, "UpdateExpress", "LauncherWindow.cs"));
        string manager = File.ReadAllText(Path.Combine(root, "UpdateExpress", "Services", "InstallationManager.cs"));

        Assert.Contains("BeginCleanInstall", launcher);
        Assert.Contains("InstallationManager.InstallOrRepair(true)", launcher);
        Assert.Contains("InstallationManager.Uninstall()", launcher);
        Assert.Contains("new MainWindow().Show(); Close();", launcher);
        Assert.DoesNotContain("InstallationManager.InstallOrRepair(false)", launcher);
        Assert.Contains("keepLauncherOpenUntilFinished: true", manager);
        Assert.Contains("--hosted-finish", manager);
        Assert.Contains("--skip-pid", manager);
        Assert.Contains("WaitForExitAsync()", manager);
        Assert.Contains("wizard.Close();", launcher);
        Assert.Contains("CloseAfterInstallFinished()", launcher);
        Assert.Contains("Title = HomeTitle;", launcher);
        Assert.Contains("Windows Update Express – MicroSystems", launcher);
    }

    private static List<Button> HomeButtons(LauncherWindow launcher) =>
        Descendants<Button>(launcher).Where(b => b.MinHeight >= 112).ToList();

    private static List<Button> NavButtons(LauncherWindow launcher) =>
        Descendants<Button>(launcher).Where(b => b.Width == 90).ToList();

    private static void ClickNav(LauncherWindow launcher, bool next)
    {
        var buttons = NavButtons(launcher);
        Assert.True(buttons.Count >= 2);
        var target = next ? buttons.First(b => b.IsDefault) : buttons.First(b => !b.IsDefault && !b.IsCancel && b.IsEnabled);
        target.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static void ClickCancel(LauncherWindow launcher)
    {
        NavButtons(launcher).Single(b => b.IsCancel).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static void ClickInstall(LauncherWindow launcher)
    {
        NavButtons(launcher).Single(b => b.IsDefault).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static List<string> Texts(DependencyObject root) =>
        Descendants<TextBlock>(root).Select(t => t.Text).ToList();

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        foreach (object child in LogicalTreeHelper.GetChildren(root))
        {
            if (child is not DependencyObject element) continue;
            if (element is T match) yield return match;
            foreach (var deeper in Descendants<T>(element)) yield return deeper;
        }
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "UpdateExpress", "MainWindow.xaml")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("UpdateExpress repo root");
    }
}
