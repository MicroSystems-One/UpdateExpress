using UpdateExpress.Models;
using UpdateExpress.Services;
using UpdateExpress.Services.Health;
using Xunit;

namespace UpdateExpress.Tests;

public class HealthStatusAssessorTests
{
    private const int Win10Build = 19045;

    [Fact]
    public void Score_AveragesOnlyScoredItems()
    {
        var items = new[]
        {
            Item(HealthStatusLevel.Good),
            Item(HealthStatusLevel.Critical),
            Item(HealthStatusLevel.Unknown)
        };

        Assert.Equal(50, HealthStatusAssessor.Score(items));
    }

    [Fact]
    public void AssessFirewall_OffProfile_IsCritical()
    {
        var item = HealthStatusAssessor.AssessFirewall(new Dictionary<string, bool?>
        {
            ["Domain"] = true,
            ["Private"] = false,
            ["Public"] = true
        });

        Assert.Equal(HealthStatusLevel.Critical, item.Level);
        Assert.Equal("Firewall off", item.StatusKey);
        Assert.True(item.IsCritical);
    }

    [Fact]
    public void AssessDefender_OrangeSignatures_IsCriticalNotUpdated()
    {
        var state = new DefenderState("orange", "Warning: 2–6 days", "details", DateTime.Now,
            SignatureLastUpdated: DateTime.Now.AddDays(-3));
        var item = HealthStatusAssessor.AssessDefender(state);
        Assert.Equal(HealthStatusLevel.Critical, item.Level);
        Assert.Equal("Antivirus not updated", item.StatusKey);
    }

    [Fact]
    public void AssessWindowsUpdates_CriticalPriority_IsCritical()
    {
        var pending = new[]
        {
            new UpdateEntry { Category = "Security Update", UpdateId = "1", Priority = "Critical", Title = "KB1" },
            new UpdateEntry { Category = "Updates", UpdateId = "2", Priority = "Important", Title = "KB2" }
        };
        var item = HealthStatusAssessor.AssessWindowsUpdates(pending, inventoryKnown: true);
        Assert.Equal(HealthStatusLevel.Critical, item.Level);
        Assert.Equal("Critical updates missing", item.StatusKey);
    }

    [Fact]
    public void AssessWindowsUpdates_EmptyKnownInventory_IsUpToDate()
    {
        var item = HealthStatusAssessor.AssessWindowsUpdates(Array.Empty<UpdateEntry>(), inventoryKnown: true);
        Assert.Equal(HealthStatusLevel.Good, item.Level);
        Assert.Equal("Up to date", item.StatusKey);
    }

    [Fact]
    public void AssessWindowsUpdates_UnknownInventory_IsNotChecked()
    {
        var item = HealthStatusAssessor.AssessWindowsUpdates(Array.Empty<UpdateEntry>(), inventoryKnown: false);
        Assert.Equal(HealthStatusLevel.Unknown, item.Level);
        Assert.Equal("Not checked", item.StatusKey);
    }

    [Fact]
    public void AssessSoftwareUpdates_EmptyKnownInventory_IsUpToDate()
    {
        var item = HealthStatusAssessor.AssessSoftwareUpdates(0, inventoryKnown: true);
        Assert.Equal(HealthStatusLevel.Good, item.Level);
        Assert.Equal("Up to date", item.StatusKey);
    }

    [Fact]
    public void AssessSoftwareUpdates_UnknownInventory_IsNotCheckedEvenWithZeroCount()
    {
        var item = HealthStatusAssessor.AssessSoftwareUpdates(0, inventoryKnown: false);
        Assert.Equal(HealthStatusLevel.Unknown, item.Level);
        Assert.Equal("Not checked", item.StatusKey);
    }

    [Fact]
    public void Build_UsesSeparateWindowsAndApplicationInventoryFlags()
    {
        var report = HealthStatusAssessor.Build(new HealthStatusInputs(
            DeviceName: "PC",
            LocalIp: "10.0.0.2",
            WanIp: null,
            Defender: new DefenderState("green", "Updated", "ok", DateTime.Now),
            FirewallProfiles: new Dictionary<string, bool?> { ["Domain"] = true, ["Private"] = true, ["Public"] = true },
            PendingUpdates: Array.Empty<UpdateEntry>(),
            ApplicationUpdateCount: 3,
            Drives: new[]
            {
                new DriveHealthInfo { DiskNumber = 0, Model = "Disk0", Level = DriveHealthLevel.Good, HealthStatus = "Healthy" }
            },
            InternetOk: true,
            InternetDetail: "ok",
            OsSupport: new WindowsSupportReader.Result("Windows 11", "24H2", "supported", "ok"),
            Windows11: null,
            WindowsInventoryKnown: false,
            ApplicationInventoryKnown: true));

        Assert.Equal("Not checked", report.Items.Single(i => i.Id == HealthStatusAssessor.IdWindowsUpdates).StatusKey);
        Assert.Equal("Not checked", report.Items.Single(i => i.Id == HealthStatusAssessor.IdDriverUpdates).StatusKey);
        Assert.Equal("Should be followed up", report.Items.Single(i => i.Id == HealthStatusAssessor.IdSoftwareUpdates).StatusKey);
        Assert.NotNull(report.Assessment);
        Assert.Equal(HealthCheckStatus.NotChecked, report.Assessment!.Checks.Single(c => c.Id == HealthStatusAssessor.IdWindowsUpdates).Status);
        Assert.Equal(HealthCheckStatus.Warning, report.Assessment.Checks.Single(c => c.Id == HealthStatusAssessor.IdSoftwareUpdates).Status);
    }

    [Fact]
    public void AssessWindows11_EligibleWin10_IsCriticalReady()
    {
        var item = HealthStatusAssessor.AssessWindows11(
            new WindowsSupportReader.Result("Windows 10", "22H2", "supported", "ok"),
            EligibleDecision(),
            osBuild: Win10Build);
        Assert.NotNull(item);
        Assert.Equal(HealthStatusLevel.Critical, item!.Level);
        Assert.Equal("Ready for Windows 11", item.StatusKey);
    }

    [Fact]
    public void AssessWindows11_ExpiredSupport_StillReportsReadyWhenEligible()
    {
        var item = HealthStatusAssessor.AssessWindows11(
            new WindowsSupportReader.Result("Windows 10", "22H2", "expired", "Support ended."),
            EligibleDecision(),
            osBuild: Win10Build);
        Assert.NotNull(item);
        Assert.Equal(HealthStatusLevel.Critical, item!.Level);
        Assert.Equal("Ready for Windows 11", item.StatusKey);
        Assert.Contains("support ended", item.DetailKey, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AssessWindows11_ExpiredSupport_StillReportsIncompatibleWhenHardwareFails()
    {
        var item = HealthStatusAssessor.AssessWindows11(
            new WindowsSupportReader.Result("Windows 10", "22H2", "expired", "Support ended."),
            IncompatibleDecision(),
            osBuild: Win10Build);
        Assert.NotNull(item);
        Assert.Equal(HealthStatusLevel.Critical, item!.Level);
        Assert.Equal("Not Windows 11 compatible", item.StatusKey);
    }

    [Fact]
    public void AssessWindows11_ExpiredSupport_WithoutDecision_IsSupportEnded()
    {
        var item = HealthStatusAssessor.AssessWindows11(
            new WindowsSupportReader.Result("Windows 10", "22H2", "expired", "Support ended."),
            decision: null,
            osBuild: Win10Build);
        Assert.NotNull(item);
        Assert.Equal("Windows support ended", item!.StatusKey);
    }

    [Fact]
    public void AssessWindows11_HardwareNotMet_IsCriticalIncompatible()
    {
        var item = HealthStatusAssessor.AssessWindows11(
            new WindowsSupportReader.Result("Windows 10", "22H2", "supported", "ok"),
            IncompatibleDecision(),
            osBuild: Win10Build);
        Assert.NotNull(item);
        Assert.Equal(HealthStatusLevel.Critical, item!.Level);
        Assert.Equal("Not Windows 11 compatible", item.StatusKey);
    }

    [Fact]
    public void AssessDisks_MixedGoodAndUnknown_IsPartiallyVerified()
    {
        var item = HealthStatusAssessor.AssessDisks(new[]
        {
            new DriveHealthInfo { DiskNumber = 0, Model = "SSD", Level = DriveHealthLevel.Good, HealthStatus = "Healthy" },
            new DriveHealthInfo { DiskNumber = 1, Model = "HDD", Level = DriveHealthLevel.Unknown, HealthStatus = "" }
        });
        Assert.Equal(HealthStatusLevel.Unknown, item.Level);
        Assert.Equal("Partially verified", item.StatusKey);
    }

    [Fact]
    public void AssessDisks_AllUnknown_IsPartiallyVerified()
    {
        var item = HealthStatusAssessor.AssessDisks(new[]
        {
            new DriveHealthInfo { DiskNumber = 0, Model = "Disk0", Level = DriveHealthLevel.Unknown }
        });
        Assert.Equal(HealthStatusLevel.Unknown, item.Level);
        Assert.Equal("Partially verified", item.StatusKey);
    }

    [Fact]
    public void Build_PutsDeviceIdentityFirst()
    {
        var report = HealthStatusAssessor.Build(new HealthStatusInputs(
            DeviceName: "OFFICE-PC",
            LocalIp: "192.168.1.10",
            WanIp: "203.0.113.5",
            Defender: new DefenderState("green", "Updated", "ok", DateTime.Now),
            FirewallProfiles: new Dictionary<string, bool?> { ["Domain"] = true, ["Private"] = true, ["Public"] = true },
            PendingUpdates: Array.Empty<UpdateEntry>(),
            ApplicationUpdateCount: 0,
            Drives: new[]
            {
                new DriveHealthInfo { DiskNumber = 0, Model = "Disk0", Level = DriveHealthLevel.Good, HealthStatus = "Healthy" }
            },
            InternetOk: true,
            InternetDetail: "ok",
            OsSupport: new WindowsSupportReader.Result("Windows 11", "24H2", "supported", "ok"),
            Windows11: null,
            WindowsInventoryKnown: true,
            ApplicationInventoryKnown: true));

        Assert.Equal("OFFICE-PC", report.Identity.DeviceName);
        Assert.Equal("192.168.1.10", report.Identity.LocalIp);
        Assert.Equal("203.0.113.5", report.Identity.WanIp);
        Assert.True(report.OverallScore >= 80);
    }

    private static Windows11Eligibility.Decision EligibleDecision() => new(new[]
    {
        new Windows11Eligibility.Requirement("Windows 10", Windows11Eligibility.Check.Met, "build 19045"),
        new Windows11Eligibility.Requirement("Processor", Windows11Eligibility.Check.Met, "ok"),
        new Windows11Eligibility.Requirement("Memory", Windows11Eligibility.Check.Met, "ok"),
        new Windows11Eligibility.Requirement("Storage", Windows11Eligibility.Check.Met, "ok"),
        new Windows11Eligibility.Requirement("Firmware", Windows11Eligibility.Check.Met, "ok"),
        new Windows11Eligibility.Requirement("TPM", Windows11Eligibility.Check.Met, "ok")
    });

    private static Windows11Eligibility.Decision IncompatibleDecision() => new(new[]
    {
        new Windows11Eligibility.Requirement("Windows 10", Windows11Eligibility.Check.Met, "build 19045"),
        new Windows11Eligibility.Requirement("Processor", Windows11Eligibility.Check.NotMet, "too old"),
        new Windows11Eligibility.Requirement("Memory", Windows11Eligibility.Check.Met, "ok"),
        new Windows11Eligibility.Requirement("Storage", Windows11Eligibility.Check.Met, "ok"),
        new Windows11Eligibility.Requirement("Firmware", Windows11Eligibility.Check.Met, "ok"),
        new Windows11Eligibility.Requirement("TPM", Windows11Eligibility.Check.NotMet, "none")
    });

    private static HealthStatusItem Item(HealthStatusLevel level) =>
        new("id", "Title", level, "Status", "Detail", null);
}
