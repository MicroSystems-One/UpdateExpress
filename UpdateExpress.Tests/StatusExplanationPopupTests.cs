using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class StatusExplanationPopupTests
{
    [Fact]
    public void Status_panel_does_not_drive_tooltip_open_state()
    {
        string panel = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "ResultsStatusPanel.xaml.cs"));
        string main = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "MainWindow.xaml.cs"));

        Assert.Contains("new Popup", panel);
        Assert.Contains("PlacementTarget = host", panel);
        Assert.Contains("PreviewMouseDown", panel);
        Assert.Contains("Key.Escape", panel);
        Assert.Contains("BeginInvoke", panel);
        Assert.DoesNotContain("tip.IsOpen", panel);
        Assert.DoesNotContain("tip.StaysOpen", panel);
        Assert.DoesNotContain(".StaysOpen = pin", panel);

        int offer = main.IndexOf("private void OfferRequiredRestart()", StringComparison.Ordinal);
        Assert.True(offer >= 0);
        string method = main.Substring(offer, 900);
        Assert.Contains("MessageBoxButton.YesNo", method);
        Assert.Contains("if (answer != MessageBoxResult.Yes) return;", method);
        Assert.DoesNotContain("Shutdown", method);
        Assert.DoesNotContain("Close()", method);

        string presentation = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "Services", "ResultsStatusPresentation.cs"));
        Assert.Contains("offersRestart: true", presentation);
        Assert.Contains("Windows reports a pending restart.", presentation);
    }

    [Fact]
    public void Click_or_focus_opens_a_popup_and_leaves_the_hover_tooltip_closed()
    {
        WpfTestHost.Run(() =>
        {
            var panel = new ResultsStatusPanel();
            var window = new Window
            {
                Content = panel,
                Width = 900,
                Height = 220,
                Left = -20000,
                Top = -20000,
                ShowInTaskbar = false,
                WindowStyle = WindowStyle.None
            };
            window.Show();
            panel.Apply(FailedMaintenanceSections(), "Update & Maintenance Status");
            window.UpdateLayout();

            var section = (FrameworkElement)panel.FindName("StatusPanelLastMaintenance")!;
            Assert.True(section.Focusable);
            var tip = Assert.IsType<ToolTip>(section.ToolTip);
            Assert.False(tip.IsOpen);

            ClickSection(section);
            window.UpdateLayout();

            var popup = ExplanationPopup(panel);
            Assert.NotNull(popup);
            Assert.True(popup!.IsOpen);
            Assert.Same(section, popup.PlacementTarget);
            Assert.False(tip.IsOpen);
            Assert.True(tip.StaysOpen);

            ClickSection(section);
            ClickSection(section);
            Assert.True(popup.IsOpen);
            Assert.False(tip.IsOpen);
            Assert.True(window.IsVisible);

            panel.Apply(HealthySections(), "Update & Maintenance Status");
            Assert.False(popup.IsOpen);

            window.Close();
        });
    }

    private static Popup? ExplanationPopup(ResultsStatusPanel panel)
    {
        var field = typeof(ResultsStatusPanel).GetField("_explanationPopup", BindingFlags.Instance | BindingFlags.NonPublic);
        return field?.GetValue(panel) as Popup;
    }

    private static void ClickSection(FrameworkElement section)
    {
        section.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
        {
            RoutedEvent = UIElement.MouseLeftButtonUpEvent,
            Source = section
        });
    }

    private static StatusSectionModel[] FailedMaintenanceSections() =>
    [
        Section("Last update check", "18:00", explain: false),
        Section("Next update check", "00:00", explain: false),
        Section("Last maintenance", "Failed", explain: true, tip: "The update failed. No further explanation is available."),
        Section("Next install window", "17:00", explain: false),
        Section("Last restart", "17:53", explain: false),
        Section("Planned restart", "Not scheduled", explain: false)
    ];

    private static StatusSectionModel[] HealthySections() =>
    [
        Section("Last update check", "18:00", explain: false),
        Section("Next update check", "00:00", explain: false),
        Section("Last maintenance", "Successful", explain: false),
        Section("Next install window", "17:00", explain: false),
        Section("Last restart", "17:53", explain: false),
        Section("Planned restart", "Not scheduled", explain: false)
    ];

    private static StatusSectionModel Section(string label, string primary, bool explain, string tip = "OK") => new()
    {
        Label = label,
        Primary = primary,
        Secondary = "",
        ToolTip = tip,
        Tone = explain ? StatusTone.Error : StatusTone.Neutral,
        Icon = explain ? StatusIconKind.ErrorCircle : StatusIconKind.Information,
        ExplainsProblem = explain
    };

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
