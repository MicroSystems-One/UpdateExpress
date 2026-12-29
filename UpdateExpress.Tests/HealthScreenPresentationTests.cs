using System.IO;
using UpdateExpress.Models;
using UpdateExpress.Services;
using UpdateExpress.Services.Health;
using Xunit;

namespace UpdateExpress.Tests;

public class HealthScreenPresentationTests
{
    [Fact]
    public void Health_page_follows_extended_pdf_section_order_and_keeps_actions()
    {
        string xaml = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "MainWindow.xaml"));
        int health = xaml.IndexOf("x:Name=\"HealthStatusSection\"", StringComparison.Ordinal);
        int complete = xaml.IndexOf("x:Name=\"CompleteUpdateSection\"", StringComparison.Ordinal);
        Assert.True(health >= 0 && complete > health);
        string page = xaml[health..complete];

        Assert.Contains("x:Name=\"HealthStatusRefreshButton\"", page);
        Assert.Contains("x:Name=\"HealthStatusPdfButton\"", page);
        Assert.Contains("x:Name=\"HealthStatusPrintButton\"", page);
        Assert.Contains("x:Name=\"HealthStatusScoreRing\"", page);
        Assert.Contains("x:Name=\"HealthStatusCoverageRing\"", page);
        Assert.Contains("x:Name=\"HealthStatusInternetRing\"", page);
        Assert.Contains("x:Name=\"HealthStatusInternetHistoryPanel\"", page);
        Assert.DoesNotContain("PC information", page);
        Assert.DoesNotContain("This report is for", page);

        int report = page.IndexOf("x:Name=\"HealthStatusReportHeading\"", StringComparison.Ordinal);
        int rings = page.IndexOf("x:Name=\"HealthStatusScoreRing\"", StringComparison.Ordinal);
        int readings = page.IndexOf("x:Name=\"HealthStatusReadingsHeading\"", StringComparison.Ordinal);
        int compact = page.IndexOf("x:Name=\"HealthStatusCompactHeading\"", StringComparison.Ordinal);
        int detail = page.IndexOf("x:Name=\"HealthStatusDetailHeading\"", StringComparison.Ordinal);
        int system = page.IndexOf("x:Name=\"HealthStatusSystemHeading\"", StringComparison.Ordinal);
        int internet = page.IndexOf("x:Name=\"HealthStatusInternetHeading\"", StringComparison.Ordinal);
        int history = page.IndexOf("x:Name=\"HealthStatusInternetHistoryPanel\"", StringComparison.Ordinal);
        int disclaimer = page.IndexOf("x:Name=\"HealthStatusDisclaimerText\"", StringComparison.Ordinal);
        int brief = page.IndexOf("x:Name=\"HealthStatusBriefHeading\"", StringComparison.Ordinal);
        int recommendations = page.IndexOf("x:Name=\"HealthStatusRecommendationsList\"", StringComparison.Ordinal);
        int briefText = page.IndexOf("x:Name=\"HealthStatusBriefText\"", StringComparison.Ordinal);
        Assert.True(report < rings && rings < readings);
        Assert.True(readings < compact && compact < detail && detail < system);
        Assert.True(system < internet && internet < history);
        Assert.True(history < disclaimer && disclaimer < brief);
        Assert.True(brief < recommendations && recommendations < briefText);
        Assert.DoesNotContain("x:Name=\"HealthStatusRecommendationsHeading\"", page);
        Assert.Contains("ItemsSource=\"{Binding HealthRecommendationRows}\"", page);
        Assert.Contains("x:Name=\"HealthStatusBriefText\"", page);

        string shell = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "MainWindow.Shell.cs"));
        Assert.Contains("\"health\" => \"Health Check status\"", shell);
        Assert.Contains("Status report for Defender, firewall, updates, disks, internet, and overall score", shell);
        Assert.Contains("x:Name=\"ProductOverviewInfo\"", xaml);
        Assert.Equal("Helsesjekk status", UiStrings.Norwegian["Health Check status"]);
        Assert.Equal("Helserapport", UiStrings.Norwegian["Health Report"]);
        Assert.Equal("Viktigste anbefalinger", UiStrings.Norwegian["Most important recommendations"]);
        Assert.Equal("Gjeldende målinger", UiStrings.Norwegian["Current readings"]);
        Assert.Equal("Kontrollresultater", UiStrings.Norwegian["Control results"]);
        Assert.Equal("System, maskinvare, sikkerhet og oppdateringer",
            UiStrings.Norwegian["System, hardware, security and updates"]);
        Assert.Equal("Oppsummering/status:", UiStrings.Norwegian["Summary/status:"]);
        Assert.Equal("Summary/status:", AppLanguage.ForLanguage("Summary/status:", "en"));

        string ring = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "HealthScoreRing.cs"));
        Assert.Contains("if (fraction >= 1)", ring);
        Assert.Contains("EllipseGeometry", ring);
    }

    [Fact]
    public void Presentation_uses_snapshot_scores_and_pdf_headings_in_norwegian_and_english()
    {
        var report = HealthStatusAssessor.Build(HealthyInputs(includeInternet: true, internet: FastInternet()));
        var snapshot = report.Assessment!;
        var norwegian = HealthScreenPresentation.Build(snapshot, "no");
        var english = HealthScreenPresentation.Build(snapshot, "en");

        Assert.Equal(snapshot.Score.SystemHealthScore, report.SystemHealthScore);
        Assert.Equal("Helserapport", norwegian.ReportTitle);
        Assert.Equal("Health Report", english.ReportTitle);
        Assert.Contains("Kontroll ikke fullført", norwegian.OverallStatus);
        Assert.Contains("Check not complete", english.OverallStatus);
        Assert.Equal(snapshot.Score.SystemHealthScore + "/100", norwegian.ScoreRing.ValueText);
        Assert.Equal("Foreløpig resultat", norwegian.ScoreRing.Label);
        Assert.Equal("Preliminary result", english.ScoreRing.Label);
        Assert.EndsWith(" %", norwegian.CoverageRing.ValueText);
        Assert.Equal(snapshot.Internet!.Assessment.Score + "/100", norwegian.InternetRing.ValueText);
        Assert.Equal("Kontroller gjennomført: " + snapshot.Score.CompletedCount + " / " + snapshot.Score.RelevantCount,
            norwegian.CompletedText);
        Assert.Contains("Ikke beregnet", norwegian.Categories.Select(c => c.Score));
        Assert.True(norwegian.Recommendations.Count <= 6);
        Assert.All(norwegian.Recommendations, rec => Assert.StartsWith("• ", rec));
        Assert.Equal(HealthHardwareReadings.Ids.Length, norwegian.Readings.Count);
        Assert.DoesNotContain(norwegian.CompactChecks, c => c.Status == "Ikke relevant");
        Assert.Contains(snapshot.Checks, c => c.Id is "defender" or "sec-antivirus");
        Assert.Contains(norwegian.DetailChecks, c => c.Title == "Antivirus");
        Assert.Contains(english.DetailChecks, c => c.Title == "Antivirus");
        Assert.DoesNotContain(norwegian.DetailChecks, c => c.Title == "Windows Defender");
        Assert.DoesNotContain(english.DetailChecks, c => c.Title == "Windows Defender");
        Assert.Contains(norwegian.DetailChecks, c => !string.IsNullOrWhiteSpace(c.Detail));
        Assert.Equal("System, maskinvare, sikkerhet og oppdateringer", norwegian.SystemHeading);
        Assert.Contains(norwegian.SystemSections.SelectMany(s => s.Fields), f => f.Label == "Enhetsnavn");
        Assert.Equal("Internett-test", norwegian.Internet!.Heading);
        Assert.Equal(snapshot.Internet.Assessment.Score + "/100", norwegian.Internet.ScoreText);
        Assert.Contains(norwegian.Internet.Metrics, m => m.Label == "Nedlasting");
        Assert.Equal("Aktivitetsvurdering", norwegian.Internet.ActivityHeading);
        Assert.Contains(norwegian.Internet.Activities, a => a.Name == "Nettlesing og e-post");
        Assert.All(norwegian.Internet.Activities, a =>
        {
            Assert.Matches("^[1-5]/5$", a.Score);
            Assert.Contains(a.Grade, new[] { "Meget god", "God", "Tilfredsstillende", "Begrenset", "Dårlig" });
            Assert.Equal(HealthStatusPresentation.ActivityColorHex(int.Parse(a.Score[..1])), a.ColorHex);
            Assert.DoesNotContain(a.Score, a.Name, StringComparison.Ordinal);
            Assert.DoesNotContain(a.Grade, a.Name, StringComparison.Ordinal);
        });
        Assert.Equal("Internet test", english.Internet!.Heading);
        Assert.Equal("Activity assessment", english.Internet.ActivityHeading);
        Assert.All(english.Internet.Activities, a =>
        {
            Assert.Matches("^[1-5]/5$", a.Score);
            Assert.Contains(a.Grade, new[] { "Very good", "Good", "Satisfactory", "Limited", "Poor" });
            Assert.Equal(HealthStatusPresentation.ActivityColorHex(int.Parse(a.Score[..1])), a.ColorHex);
        });
        Assert.Equal("Oppsummering/status:", norwegian.BriefHeading);
        Assert.Equal("Summary/status:", english.BriefHeading);
        Assert.Contains("Samlet status er", norwegian.BriefText, StringComparison.Ordinal);
        Assert.Contains("Overall status is", english.BriefText, StringComparison.Ordinal);
        Assert.True(norwegian.Recommendations.Count > 0);
        Assert.Equal(norwegian.Recommendations.Count, english.Recommendations.Count);
        Assert.All(english.Recommendations, rec => Assert.StartsWith("• ", rec));
        Assert.DoesNotContain("Kortfattet", norwegian.BriefHeading);
        Assert.DoesNotContain("Brief", english.BriefHeading);

        string print = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "MainWindow.HealthStatus.cs"));
        int printDisclaimer = print.IndexOf("Line(screen.Disclaimer, \"#616161\");", StringComparison.Ordinal);
        int printHeading = print.IndexOf("Heading(screen.BriefHeading, 16);", StringComparison.Ordinal);
        int printRecommendations = print.IndexOf("foreach (var rec in screen.Recommendations)", StringComparison.Ordinal);
        int printBrief = print.IndexOf("Line(screen.BriefText);", StringComparison.Ordinal);
        Assert.True(printDisclaimer >= 0 && printHeading > printDisclaimer);
        Assert.True(printRecommendations > printHeading && printBrief > printRecommendations);
        Assert.DoesNotContain("Heading(screen.RecommendationsHeading, 14);", print);
        Assert.Equal(snapshot.Score.SystemHealthScore, report.SystemHealthScore);

        string xaml = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "MainWindow.xaml"));
        int activities = xaml.IndexOf("HealthInternetActivities", StringComparison.Ordinal);
        Assert.True(activities >= 0);
        string activityUi = xaml[activities..(activities + 1400)];
        Assert.Contains("Binding Name", activityUi);
        Assert.Contains("Binding Score", activityUi);
        Assert.Contains("Binding Grade", activityUi);
        Assert.Contains("SharedSizeGroup=\"HealthActivityScore\"", activityUi);
        Assert.Contains("SharedSizeGroup=\"HealthActivityGrade\"", activityUi);
        Assert.Contains("HorizontalAlignment=\"Right\"", activityUi);
        Assert.Contains("TextAlignment=\"Right\"", activityUi);
        Assert.Contains("Binding ColorHex", activityUi);

        string pdf = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "Services", "HealthStatusPdfReport.cs"));
        Assert.Contains("activity.ColorHex", pdf);
        Assert.Contains("gradeRight - bold.Measure(grade", pdf);
        Assert.Contains("scoreRight - bold.Measure(score", pdf);
        Assert.Contains("internet.Metrics", pdf);
        Assert.Contains("Response time (without load)", File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "Services", "Health", "HealthScreenPresentation.cs")));
        Assert.Contains("Response time during download (under load)", File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "Services", "Health", "HealthScreenPresentation.cs")));
        Assert.Contains("Response time during upload (under load)", File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "Services", "Health", "HealthScreenPresentation.cs")));
        Assert.Contains("Variation in response time (Jitter)", File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "Services", "Health", "HealthScreenPresentation.cs")));
        Assert.Contains("Connection interruptions", File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "Services", "Health", "HealthScreenPresentation.cs")));
        Assert.Contains("Delay spikes (highest response time)", File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "Services", "Health", "HealthScreenPresentation.cs")));
        Assert.DoesNotContain("Disconnected connections", pdf);
        Assert.DoesNotContain("Highest response time (Peak value)", pdf);
        Assert.DoesNotContain("Frakoblede forbindelser", pdf);
        Assert.DoesNotContain("Høyeste responstid (Toppverdi)", pdf);
        Assert.DoesNotContain("Idle latency", pdf);
        Assert.DoesNotContain("Download latency", pdf);
        Assert.DoesNotContain("Upload latency", pdf);
        Assert.DoesNotContain("Latency spikes", pdf);
        Assert.DoesNotContain("Metric(\"Jitter\"", pdf);
        Assert.DoesNotContain("Metric(\"Disconnects\"", pdf);
        Assert.DoesNotContain("Kortfattet", pdf);
        Assert.DoesNotContain("T(\"Brief\")", pdf);
        Assert.Contains("screen.BriefHeading", pdf);
        Assert.Contains("screen.Recommendations", pdf);
        Assert.Contains("TextRight(page, RightEdge, page.Y, bold, 9, Text, category.Score)", pdf);
        int readingsCall = pdf.IndexOf("DrawReadings(layout, screen, regular, bold, Ensure);", StringComparison.Ordinal);
        int compactHeading = pdf.IndexOf("screen.CompactChecksHeading", readingsCall, StringComparison.Ordinal);
        Assert.True(readingsCall >= 0 && compactHeading > readingsCall);
        Assert.Contains("DrawClosing(layout, screen, options, regular, bold, Ensure, includeBrief: true);", pdf);
    }

    [Theory]
    [InlineData(5, "#107C41")]
    [InlineData(4, "#107C41")]
    [InlineData(3, "#CA5010")]
    [InlineData(2, "#CA5010")]
    [InlineData(1, "#C42B1C")]
    public void Activity_rating_reuses_health_status_colors(int rating, string color)
    {
        Assert.Equal(color, HealthStatusPresentation.ActivityColorHex(rating));
        Assert.Equal(color, HealthStatusPresentation.ColorHex(
            rating >= 4 ? HealthCheckStatus.Healthy : rating >= 2 ? HealthCheckStatus.Warning : HealthCheckStatus.Critical));
    }

    [Fact]
    public void Presentation_does_not_replace_connectivity_with_the_internet_performance_row()
    {
        var report = HealthStatusAssessor.Build(HealthyInputs(includeInternet: true, internet: FastInternet()));
        var screen = HealthScreenPresentation.Build(report.Assessment!, "en");
        Assert.Contains(screen.DetailChecks, c => c.Title == "Internet");
        Assert.DoesNotContain(screen.DetailChecks, c => c.Title == "Internet performance");
        Assert.Contains(report.Items, i => i.Id == InternetTestAssessor.IdInternetPerformance);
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
