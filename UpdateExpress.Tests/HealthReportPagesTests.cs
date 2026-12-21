using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class HealthReportPagesTests
{
    [Fact]
    public void Order_without_internet_is_pc_info_then_status()
    {
        var pages = HealthReportPages.Order(includeInternetTest: false);
        Assert.Equal(new[] { HealthReportPage.PcInfo, HealthReportPage.Status }, pages);
        Assert.DoesNotContain(HealthReportPage.InternetTest, pages);
    }

    [Fact]
    public void Order_with_internet_adds_page_three()
    {
        var pages = HealthReportPages.Order(includeInternetTest: true);
        Assert.Equal(
            new[] { HealthReportPage.PcInfo, HealthReportPage.Status, HealthReportPage.InternetTest },
            pages);
        Assert.Equal(1, (int)pages[0]);
        Assert.Equal(2, (int)pages[1]);
        Assert.Equal(3, (int)pages[2]);
    }

    [Fact]
    public void Report_Pages_follow_internet_inclusion()
    {
        var without = HealthStatusAssessor.Build(BaseInput(includeInternet: false));
        Assert.Equal(
            new[] { HealthReportPage.PcInfo, HealthReportPage.Status },
            without.Pages);
        Assert.False(without.IncludesInternetTest);

        var result = NetworkInternetTest.Compose(
            new[]
            {
                new NetworkStabilitySample(NetworkStabilityPhase.IdlePing, true, 10),
                new NetworkStabilitySample(NetworkStabilityPhase.DownloadLoad, true, 20),
                new NetworkStabilitySample(NetworkStabilityPhase.UploadLoad, true, 18)
            },
            100, 80, 1000, 1000);

        var with = HealthStatusAssessor.Build(BaseInput(includeInternet: true, internet: result, employees: 2));
        Assert.True(with.IncludesInternetTest);
        Assert.Equal(
            new[] { HealthReportPage.PcInfo, HealthReportPage.Status, HealthReportPage.InternetTest },
            with.Pages);
        Assert.NotNull(with.InternetTest);
        Assert.Contains(with.Items, i => i.Id == InternetTestAssessor.IdInternetPerformance);
        Assert.DoesNotContain(with.Items, i => i.Id == HealthStatusAssessor.IdInternet
            && i.StatusKey == "Connected");
    }

    [Fact]
    public void Build_improvements_when_score_under_100()
    {
        var pending = new[]
        {
            new UpdateExpress.Models.UpdateEntry
            {
                Category = "Security Update",
                UpdateId = "1",
                Priority = "Critical",
                Title = "KB1"
            }
        };
        var report = HealthStatusAssessor.Build(new HealthStatusInputs(
            DeviceName: "PC",
            LocalIp: "10.0.0.2",
            WanIp: null,
            Defender: new DefenderState("green", "Updated", "ok", DateTime.Now),
            FirewallProfiles: new Dictionary<string, bool?>
            {
                ["Domain"] = true,
                ["Private"] = true,
                ["Public"] = true
            },
            PendingUpdates: pending,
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

        Assert.True(report.OverallScore < 100);
        Assert.NotNull(report.Improvements);
        Assert.NotEmpty(report.Improvements!);
    }

    private static HealthStatusInputs BaseInput(
        bool includeInternet,
        NetworkInternetResult? internet = null,
        int employees = 1) =>
        new(
            DeviceName: "PC",
            LocalIp: "10.0.0.2",
            WanIp: "203.0.113.1",
            Defender: new DefenderState("green", "Updated", "ok", DateTime.Now),
            FirewallProfiles: new Dictionary<string, bool?>
            {
                ["Domain"] = true,
                ["Private"] = true,
                ["Public"] = true
            },
            PendingUpdates: Array.Empty<UpdateExpress.Models.UpdateEntry>(),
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
            ApplicationInventoryKnown: true,
            PcInfo: null,
            InternetTestResult: internet,
            InternetEmployeeCount: employees,
            IncludeInternetTest: includeInternet);
}
