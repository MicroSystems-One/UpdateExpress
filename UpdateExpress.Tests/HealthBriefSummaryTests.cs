using UpdateExpress.Models;
using UpdateExpress.Services;
using UpdateExpress.Services.Health;
using Xunit;

namespace UpdateExpress.Tests;

public class HealthBriefSummaryTests
{
    [Fact]
    public void Brief_summary_uses_the_same_overall_status_in_norwegian_and_english()
    {
        var report = HealthStatusAssessor.Build(HealthyInputs(includeInternet: true, internet: FastInternet()));
        var snapshot = report.Assessment!;
        var norwegian = HealthBriefSummary.Build(snapshot, "no");
        var english = HealthBriefSummary.Build(snapshot, "en");

        Assert.Equal("Oppsummering/status:", norwegian.Heading);
        Assert.Equal("Summary/status:", english.Heading);
        Assert.Contains("Samlet status er " + AppLanguage.ForLanguage(
            HealthStatusPresentation.OverallKey(snapshot.Score.OverallStatus), "no"), norwegian.Body);
        Assert.Contains("Overall status is " + HealthStatusPresentation.OverallKey(snapshot.Score.OverallStatus), english.Body);
        Assert.Equal(snapshot.Score.SystemHealthScore, report.SystemHealthScore);
    }

    [Fact]
    public void Missing_checks_are_marked_not_checked_and_no_speed_is_invented()
    {
        var report = HealthStatusAssessor.Build(HealthyInputs(includeInternet: false));
        var snapshot = report.Assessment!;
        var english = HealthBriefSummary.Build(snapshot, "en");
        var norwegian = HealthBriefSummary.Build(snapshot, "no");

        Assert.Contains(snapshot.Checks, c => c.IsApplicable && c.Status == HealthCheckStatus.NotChecked);
        Assert.Contains("Not checked:", english.Body);
        Assert.Contains("Windows updates", english.Body);
        Assert.Contains("Ikke kontrollert:", norwegian.Body);
        Assert.Contains("Windows-oppdateringer", norwegian.Body);
        Assert.DoesNotContain("Mbps", english.Body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Mbps", norwegian.Body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Internet test", english.Body);
        Assert.Contains("Hva du kan gjøre nå:", norwegian.Body);
        Assert.Contains("What you can do next:", english.Body);
    }

    [Fact]
    public void Warning_and_critical_checks_are_named_from_the_existing_result()
    {
        var pending = new[]
        {
            new UpdateEntry { Category = "Security Update", UpdateId = "1", Priority = "Critical", Title = "KB1" }
        };
        var report = HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs() with
            {
                WindowsInventoryKnown = true,
                PendingUpdates = pending,
                Defender = new DefenderState("red", "Protection disabled", "off", DateTime.Now, DateTime.Now, "1.2.3")
            },
            CollectedExtended = true,
            DiskSpace = new[] { new HealthDiskSpaceReading("C:", 1000, 50) }
        });
        var snapshot = report.Assessment!;
        var english = HealthBriefSummary.Build(snapshot, "en");
        var norwegian = HealthBriefSummary.Build(snapshot, "no");

        Assert.Contains(snapshot.Checks, c => c.Status == HealthCheckStatus.Critical);
        Assert.Contains("Main problems:", english.Body);
        Assert.Contains("Antivirus", english.Body);
        Assert.Contains("Requires action", english.Body);
        Assert.Contains("Hovedproblemer:", norwegian.Body);
        Assert.Contains("Antivirus", norwegian.Body);
        Assert.Contains("Krever tiltak", norwegian.Body);
        Assert.DoesNotContain("100 Mbps", english.Body);
        Assert.Equal(snapshot.Score.SystemHealthScore, report.SystemHealthScore);
    }

    [Fact]
    public void Complete_healthy_fixture_does_not_treat_missing_readings_as_problems()
    {
        var report = HealthStatusAssessor.Build(new HealthAssessmentInputs
        {
            Legacy = HealthyInputs() with { WindowsInventoryKnown = true },
            CollectedExtended = true,
            VirtualMachine = new VirtualMachineInfo(false, "", "LENOVO", "test"),
            DiskSpace = new[] { new HealthDiskSpaceReading("C:", 1000, 400) },
            Battery = new HealthBatteryReading(false, null, null, null, null, null),
            Features = new HealthSecurityFeatureReading(true, true, 2, "Present", "On", true, true, true, true, true,
                "Running", "Running", new HealthPendingRebootReading(false, false, false), "None reported"),
            Hardware = new PcHardwareReader.Snapshot()
        });
        var snapshot = report.Assessment!;
        var english = HealthBriefSummary.Build(snapshot, "en");

        Assert.DoesNotContain("CPU temperature", english.Body);
        Assert.DoesNotContain("Fan RPM", english.Body);
        foreach (var missing in snapshot.Checks.Where(c => c.Status == HealthCheckStatus.NotAvailable && !c.IsApplicable))
            Assert.DoesNotContain(missing.DisplayNameKey + " (", english.Body);
        Assert.Equal(snapshot.Score.SystemHealthScore, report.SystemHealthScore);
    }

    private static HealthStatusInputs HealthyInputs(
        bool includeInternet = false,
        NetworkInternetResult? internet = null) =>
        new(
            DeviceName: "PC",
            LocalIp: "10.0.0.2",
            WanIp: "203.0.113.1",
            Defender: new DefenderState("green", "Updated", "ok", DateTime.Now, DateTime.Now, "1.2.3"),
            FirewallProfiles: new Dictionary<string, bool?> { ["Domain"] = true, ["Private"] = true, ["Public"] = true },
            PendingUpdates: Array.Empty<UpdateEntry>(),
            ApplicationUpdateCount: 0,
            Drives: new[]
            {
                new DriveHealthInfo { DiskNumber = 0, Model = "Disk0", Level = DriveHealthLevel.Good, HealthStatus = "Healthy", SmartStatusAvailable = true }
            },
            InternetOk: true,
            InternetDetail: "ok",
            OsSupport: new WindowsSupportReader.Result("Windows 11", "24H2", "supported", "ok"),
            Windows11: null,
            WindowsInventoryKnown: false,
            ApplicationInventoryKnown: true,
            InternetTestResult: internet,
            InternetEmployeeCount: 1,
            IncludeInternetTest: includeInternet);

    private static NetworkInternetResult FastInternet()
    {
        var samples = new[]
        {
            new NetworkStabilitySample(NetworkStabilityPhase.IdlePing, true, 12),
            new NetworkStabilitySample(NetworkStabilityPhase.DownloadLoad, true, 18),
            new NetworkStabilitySample(NetworkStabilityPhase.UploadLoad, true, 16)
        };
        return NetworkInternetTest.Compose(samples, 200, 80, 1000, 1000);
    }
}
