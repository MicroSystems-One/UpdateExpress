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

    [Fact]
    public void MaintenanceHelp_ReturnsNorwegianAndEnglishCopy()
    {
        Assert.True(MaintenanceHelp.TryGet("activeHours", norwegian: true, out string titleNo, out string bodyNo));
        Assert.Equal("Aktiv arbeidstid", titleNo);
        Assert.Contains("15-minutters", bodyNo, StringComparison.Ordinal);
        Assert.Contains("Eksempel:", bodyNo, StringComparison.Ordinal);
        Assert.Contains("08:00–16:00", bodyNo, StringComparison.Ordinal);
        Assert.True(MaintenanceHelp.TryGet("uhp", norwegian: false, out string titleEn, out string bodyEn));
        Assert.Equal("Enable advisory monitoring", titleEn);
        Assert.Contains("honestly", bodyEn, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Example:", bodyEn, StringComparison.Ordinal);
        Assert.False(MaintenanceHelp.TryGet("missing-key", norwegian: true, out _, out _));
    }

    [Fact]
    public void ClockTyping_InsertsColon_AndKeepsTtMmWidth()
    {
        Assert.Equal("", MaintenancePresentation.FormatClockTyping(""));
        Assert.Equal("17", MaintenancePresentation.FormatClockTyping("17"));
        Assert.Equal("17:3", MaintenancePresentation.FormatClockTyping("173"));
        Assert.Equal("17:30", MaintenancePresentation.FormatClockTyping("1730"));
        Assert.Equal("17:30", MaintenancePresentation.FormatClockTyping("17:30"));
        Assert.Equal("08:00", MaintenancePresentation.FormatClockTyping("0800"));
        Assert.True(MaintenancePresentation.TryParseClock("1730", out int hour, out int minute));
        Assert.Equal(17, hour);
        Assert.Equal(30, minute);
        Assert.True(MaintenancePresentation.TryParseClock("8", out hour, out minute));
        Assert.Equal((8, 0), (hour, minute));
        Assert.Equal("08:00", MaintenancePresentation.FormatClock(8));
        Assert.Equal(2, MaintenancePresentation.CountDigitsBefore("17:30", 3));
        Assert.Equal(2, MaintenancePresentation.CaretAfterDigitCount("17:30", 2));
        Assert.Equal(4, MaintenancePresentation.CaretAfterDigitCount("17:30", 3));
    }

    [Fact]
    public void ActiveHours_PackKeepsLegacyHour_AndQuarterMinutesUseMinutesFromMidnight()
    {
        Assert.Equal(8, MaintenancePresentation.PackActiveStored(8, 0));
        Assert.Equal(8 * 60 + 15, MaintenancePresentation.PackActiveStored(8, 15));
        Assert.Equal(15 + 24, MaintenancePresentation.PackActiveStored(0, 15));
        Assert.Equal("00:15", MaintenancePresentation.FormatActiveStored(MaintenancePresentation.PackActiveStored(0, 15)));
        Assert.Equal("15:00", MaintenancePresentation.FormatActiveStored(15));
        Assert.Equal(15, MaintenancePresentation.SnapQuarterMinute(14));
        Assert.Equal(15, MaintenancePresentation.SnapQuarterMinute(20));
        Assert.Equal("08:15", MaintenancePresentation.FormatActiveStored(8 * 60 + 15));
        Assert.Equal("08:00", MaintenancePresentation.FormatActiveStored(8));
        Assert.True(MaintenancePresentation.InstallsDuringActiveHours(8, 15, 8, 16));
        Assert.False(MaintenancePresentation.InstallsDuringActiveHours(8, 0, 8 * 60 + 15, 16));
        Assert.True(MaintenancePresentation.InstallsDuringActiveHours(0, 15, MaintenancePresentation.PackActiveStored(0, 15), 8));
        Assert.Equal("17:15", MaintenancePresentation.NormalizeQuarterClock("17:14", "18:00"));

        var policy = new UpdatePolicy();
        policy.WindowsAutomation.AutoReboot.ActiveHoursStart = MaintenancePresentation.PackActiveStored(8, 15);
        policy.WindowsAutomation.AutoReboot.ActiveHoursEnd = MaintenancePresentation.PackActiveStored(16, 45);
        policy.InstallTime = "17:15";
        Assert.Contains("08:15–16:45", MaintenanceSetup.SummaryText(policy, norwegian: false), StringComparison.Ordinal);
    }
}
