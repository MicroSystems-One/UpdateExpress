using UpdateExpress.Models;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class HealthStatusAssessorTests
{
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
    public void AssessWindows11_EligibleWin10_IsCriticalReady()
    {
        var requirements = new[]
        {
            new Windows11Eligibility.Requirement("Windows 10", Windows11Eligibility.Check.Met, "build 19045"),
            new Windows11Eligibility.Requirement("Processor", Windows11Eligibility.Check.Met, "ok"),
            new Windows11Eligibility.Requirement("Memory", Windows11Eligibility.Check.Met, "ok"),
            new Windows11Eligibility.Requirement("Storage", Windows11Eligibility.Check.Met, "ok"),
            new Windows11Eligibility.Requirement("Firmware", Windows11Eligibility.Check.Met, "ok"),
            new Windows11Eligibility.Requirement("TPM", Windows11Eligibility.Check.Met, "ok")
        };
        var decision = new Windows11Eligibility.Decision(requirements);
        // Only meaningful when the host is still Windows 10; skip assertion on Win11 CI images.
        if (Environment.OSVersion.Version.Build >= Windows11Eligibility.FirstWindows11Build)
            return;

        var item = HealthStatusAssessor.AssessWindows11(
            new WindowsSupportReader.Result("Windows 10", "22H2", "supported", "ok"),
            decision);
        Assert.NotNull(item);
        Assert.Equal(HealthStatusLevel.Critical, item!.Level);
        Assert.Equal("Ready for Windows 11", item.StatusKey);
    }

    [Fact]
    public void AssessWindows11_HardwareNotMet_IsCriticalIncompatible()
    {
        if (Environment.OSVersion.Version.Build >= Windows11Eligibility.FirstWindows11Build)
            return;

        var requirements = new[]
        {
            new Windows11Eligibility.Requirement("Windows 10", Windows11Eligibility.Check.Met, "build 19045"),
            new Windows11Eligibility.Requirement("Processor", Windows11Eligibility.Check.NotMet, "too old"),
            new Windows11Eligibility.Requirement("Memory", Windows11Eligibility.Check.Met, "ok"),
            new Windows11Eligibility.Requirement("Storage", Windows11Eligibility.Check.Met, "ok"),
            new Windows11Eligibility.Requirement("Firmware", Windows11Eligibility.Check.Met, "ok"),
            new Windows11Eligibility.Requirement("TPM", Windows11Eligibility.Check.NotMet, "none")
        };
        var item = HealthStatusAssessor.AssessWindows11(
            new WindowsSupportReader.Result("Windows 10", "22H2", "supported", "ok"),
            new Windows11Eligibility.Decision(requirements));
        Assert.NotNull(item);
        Assert.Equal(HealthStatusLevel.Critical, item!.Level);
        Assert.Equal("Not Windows 11 compatible", item.StatusKey);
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
            UpdatesInventoryKnown: true));

        Assert.Equal("OFFICE-PC", report.Identity.DeviceName);
        Assert.Equal("192.168.1.10", report.Identity.LocalIp);
        Assert.Equal("203.0.113.5", report.Identity.WanIp);
        Assert.True(report.OverallScore >= 80);
    }

    private static HealthStatusItem Item(HealthStatusLevel level) =>
        new("id", "Title", level, "Status", "Detail", null);
}
