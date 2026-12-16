using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class MaintenancePresentationTests
{
    [Fact]
    public void InstallTimeInsideWorkingHours_RequiresAnExplicitPermission()
    {
        Assert.True(MaintenancePresentation.InstallsDuringActiveHours(12, 8, 17));
        Assert.False(MaintenancePresentation.InstallsDuringActiveHours(18, 8, 17));
        Assert.False(MaintenancePresentation.InstallsDuringActiveHours(2, 7, 19));
        Assert.False(MaintenancePresentation.InstallsDuringActiveHours(12, 8, 8));
    }

    [Fact]
    public void CustomInterval_KeepsItsOwnLabel()
    {
        Assert.Equal("1 hour", MaintenancePresentation.IntervalLabel(60, norwegian: false));
        Assert.Equal("90 minutes", MaintenancePresentation.IntervalLabel(90, norwegian: false));
        Assert.DoesNotContain(MaintenancePresentation.ForMinimum(1440), choice => choice.Minutes < 1440);
    }

    [Fact]
    public void HealthcareProfile_DoesNotEnableAutomaticRestart_OrSave()
    {
        var current = new UpdatePolicy();
        current.Normalize();
        current.AutomaticDrivers = true;
        current.WindowsAutomation.AutoReboot.Enabled = true;
        current.WindowsAutomation.AutoReboot.Mode = "outsideActiveHours";
        var draft = MaintenancePresentation.ProposeProfile(current, "healthcare");
        Assert.False(draft.WindowsAutomation.AutoReboot.Enabled);
        Assert.Equal("confirm", draft.WindowsAutomation.AutoReboot.Mode);
        Assert.False(draft.AutomaticDrivers);
        Assert.False(draft.AutomaticApplications);
        Assert.False(draft.AutomaticFirmware);
        Assert.Equal("02:00", draft.InstallTime);
        Assert.True(current.WindowsAutomation.AutoReboot.Enabled);
        Assert.Contains("not saved", string.Join(" ", MaintenancePresentation.DescribeChanges(current, draft, norwegian: false)), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BusinessProfile_KeepsAskBeforeRestart()
    {
        var draft = MaintenancePresentation.ProposeProfile(new UpdatePolicy(), "business");
        Assert.True(draft.WindowsAutomation.AutoReboot.Enabled);
        Assert.Equal("confirm", draft.WindowsAutomation.AutoReboot.Mode);
        Assert.Equal("18:00", draft.InstallTime);
        Assert.False(MaintenancePresentation.InstallsDuringActiveHours(18, 8, 17));
    }

    [Fact]
    public void NotificationFlags_DefaultOn_SoOlderFilesKeepNotices()
    {
        var schedule = new ReminderSchedule();
        Assert.True(schedule.NotifyAvailableUpdates);
        Assert.True(schedule.NotifyRestartRequired);
        Assert.True(schedule.NotifyKnownIssues);
        Assert.True(schedule.NotifyRemediation);
        Assert.True(schedule.NotifyInstallFailures);
        Assert.True(schedule.NotifyAgentFailures);
    }
}
