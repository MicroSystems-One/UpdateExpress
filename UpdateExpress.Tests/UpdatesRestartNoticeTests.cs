using System.IO;
using UpdateExpress;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class UpdatesRestartNoticeTests
{
    [Fact]
    public void Left_restart_banner_is_removed_from_the_updates_page()
    {
        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        string code = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml.cs"));
        string strings = File.ReadAllText(Path.Combine(root, "UpdateExpress", "Services", "UiStrings.cs"));

        Assert.DoesNotContain("x:Name=\"RebootNeededBanner\"", xaml);
        Assert.DoesNotContain("RebootNeededBanner.", code);
        Assert.DoesNotContain("RebootNeededBanner_Click", code);
        Assert.DoesNotContain("Click here to reboot", xaml);
        Assert.DoesNotContain("Click here to reboot", code);
        Assert.DoesNotContain("Klikk her for å starte på nytt", xaml);
        Assert.DoesNotContain("Klikk her for å starte på nytt", code);
        Assert.DoesNotContain("Click here to reboot", strings);
        Assert.DoesNotContain("Klikk her for å starte på nytt", strings);
        Assert.Contains("x:Name=\"LongUptimeHint\"", xaml);
        Assert.Contains("x:Name=\"PatchConflictBanner\"", xaml);
        Assert.Contains("RefreshRebootNeededBanner", code);
        Assert.Contains("RebootPendingReader.IsRebootPending()", code);
        Assert.Contains("PromoteOemDownloads", code);
    }

    [Fact]
    public void Right_status_still_shows_planned_restart_and_offers_the_same_restart_prompt()
    {
        string root = RepoRoot();
        string code = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml.cs"));
        string panel = File.ReadAllText(Path.Combine(root, "UpdateExpress", "ResultsStatusPanel.xaml"));
        string presentation = File.ReadAllText(Path.Combine(root, "UpdateExpress", "Services", "ResultsStatusPresentation.cs"));

        Assert.Contains("x:Name=\"StatusPanelPlannedRestartPrimary\"", panel);
        Assert.Contains("t(\"Restart required\")", presentation);
        Assert.Contains("offersRestart: true", presentation);
        Assert.Contains("ResultsStatusPanel.RestartRequiredRequested += (_, _) => OfferRequiredRestart();", code);
        Assert.Contains("private void OfferRequiredRestart()", code);
        Assert.Contains("RebootCoordinator.RestartNow(", code);
        Assert.Equal("Omstart kreves", UiStrings.Norwegian["Restart required"]);
        Assert.Equal("Planlagt omstart", UiStrings.Norwegian["Planned restart"]);
        Assert.Equal("Restart required", AppLanguage.ForLanguage("Restart required", "en"));
        Assert.Equal("Omstart kreves", AppLanguage.ForLanguage("Restart required", "no"));
        Assert.Equal("Planned restart", AppLanguage.ForLanguage("Planned restart", "en"));
        Assert.Equal("Planlagt omstart", AppLanguage.ForLanguage("Planned restart", "no"));

        var required = ResultsStatusPresentation.PlannedRestart(
            new ResultsStatusSnapshot
            {
                Now = new DateTime(2026, 12, 21, 15, 18, 0),
                BootedAt = new DateTime(2026, 12, 21, 14, 18, 0),
                WindowsRebootPending = true,
                Schedule = new ReminderSchedule { Language = "en", DateFormat = "dmy", Use24HourClock = true }
            },
            key => key,
            (key, args) => string.Format(key, args));
        Assert.Equal("Restart required", required.Primary);
        Assert.Equal("Planned restart", required.Label);
        Assert.True(required.OffersRestart);

        var requiredNo = ResultsStatusPresentation.PlannedRestart(
            new ResultsStatusSnapshot
            {
                Now = new DateTime(2026, 12, 21, 15, 18, 0),
                BootedAt = new DateTime(2026, 12, 21, 14, 18, 0),
                WindowsRebootPending = true,
                Schedule = new ReminderSchedule { Language = "no", DateFormat = "dmy", Use24HourClock = true }
            },
            key => AppLanguage.ForLanguage(key, "no"),
            (key, args) => AppLanguage.FormatLanguage(key, "no", args));
        Assert.Equal("Omstart kreves", requiredNo.Primary);
        Assert.Equal("Planlagt omstart", requiredNo.Label);
        Assert.True(requiredNo.OffersRestart);
    }

    [Fact]
    public void Restart_required_primary_text_pulses_slowly_and_subtly()
    {
        string panel = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "ResultsStatusPanel.xaml.cs"));

        Assert.Equal(2.8, ResultsStatusPanel.RestartRequiredPulseSeconds);
        Assert.Equal(0.78, ResultsStatusPanel.RestartRequiredPulseMinOpacity);
        Assert.True(ResultsStatusPanel.RestartRequiredPulseSeconds >= 2.0);
        Assert.True(ResultsStatusPanel.RestartRequiredPulseMinOpacity >= 0.7);
        Assert.Contains("SetRestartRequiredPulse(sections[5].OffersRestart);", panel);
        Assert.Contains("StatusPanelPlannedRestartPrimary.BeginAnimation(UIElement.OpacityProperty, RestartRequiredPulse);", panel);
        Assert.DoesNotContain("StatusPanelPlannedRestartLabel.BeginAnimation", panel);
        Assert.Contains("AutoReverse = true", panel);
        Assert.Contains("RepeatBehavior.Forever", panel);
        Assert.Contains("SineEase", panel);
        Assert.Contains("ClientAreaAnimation", panel);
        Assert.DoesNotContain("From = 1.0,\n            To = 0.45", panel);
        Assert.Contains("<Version>0.7.3.14</Version>", File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "UpdateExpress.csproj")));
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
