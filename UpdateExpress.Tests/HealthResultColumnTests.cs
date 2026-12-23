using System.IO;
using UpdateExpress.Models;
using UpdateExpress.Services;
using UpdateExpress.Services.Health;
using Xunit;

namespace UpdateExpress.Tests;

public class HealthResultColumnTests
{
    [Fact]
    public void Health_result_values_sit_in_a_right_aligned_column()
    {
        string xaml = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "MainWindow.xaml"));
        string page = HealthPage(xaml);

        string categories = TemplateAfter(page, "ItemsSource=\"{Binding HealthCategoryRows}\"");
        Assert.Contains("Binding Name", categories);
        Assert.Contains("Binding Score", categories);
        AssertLabelThenValueColumn(categories, "Binding Name", "Binding Score");
        Assert.Contains("TextAlignment=\"Right\"", ValueBlock(categories, "Binding Score"));
        Assert.Contains("HorizontalAlignment=\"Stretch\"", ValueBlock(categories, "Binding Score"));
        Assert.DoesNotContain("TextAlignment=\"Right\"", LabelBlock(categories, "Binding Name"));

        string fields = TemplateAfter(page, "ItemsSource=\"{Binding Fields}\"");
        Assert.Contains("Binding Label", fields);
        Assert.Contains("Binding Value", fields);
        AssertLabelThenValueColumn(fields, "Binding Label", "Binding Value");
        Assert.Contains("TextAlignment=\"Right\"", ValueBlock(fields, "Binding Value"));
        Assert.Contains("HorizontalAlignment=\"Stretch\"", ValueBlock(fields, "Binding Value"));
        Assert.DoesNotContain("TextAlignment=\"Right\"", LabelBlock(fields, "Binding Label"));
        Assert.Contains("<ProgressBar Height=\"6\" Maximum=\"100\" Value=\"{Binding BarPercent}\"", fields);
        Assert.Contains("Foreground=\"{Binding BarColorHex, Converter={StaticResource HexToBrush}}\"", fields);
        Assert.Contains("Binding ShowBar", fields);

        string metrics = TemplateAfter(page, "ItemsSource=\"{Binding HealthInternetMetricRows}\"");
        Assert.Contains("Binding Label", metrics);
        Assert.Contains("Binding Value", metrics);
        AssertLabelThenValueColumn(metrics, "Binding Label", "Binding Value");
        Assert.Contains("TextAlignment=\"Right\"", ValueBlock(metrics, "Binding Value"));
        Assert.Contains("HorizontalAlignment=\"Stretch\"", ValueBlock(metrics, "Binding Value"));
        Assert.DoesNotContain("TextAlignment=\"Right\"", LabelBlock(metrics, "Binding Label"));

        Assert.Contains("x:Name=\"HealthStatusCompletedText\"", page);
        Assert.Contains("x:Name=\"HealthStatusCountsText\"", page);
        Assert.Contains("x:Name=\"HealthStatusReportHeading\"", page);
        Assert.Contains("x:Name=\"ShellPageTitle\"", xaml);
        Assert.Contains("x:Name=\"ProductOverviewInfo\"", xaml);

        string readings = TemplateAfter(page, "ItemsSource=\"{Binding HealthReadingRows}\"");
        Assert.Contains("Binding Value", readings);
        Assert.DoesNotContain("TextAlignment=\"Right\"", ValueBlock(readings, "Binding Value"));
    }

    [Fact]
    public void Upper_result_columns_share_the_compact_check_right_edge()
    {
        string xaml = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "MainWindow.xaml"));
        string page = HealthPage(xaml);

        string compact = page[page.IndexOf("ItemsSource=\"{Binding HealthCompactCheckRows}\"", StringComparison.Ordinal)..];
        compact = compact[..compact.IndexOf("</ItemsControl>", StringComparison.Ordinal)];
        Assert.Contains("<DockPanel Margin=\"0,0,12,1\"", compact);
        Assert.Contains("Binding Status", compact);

        Assert.Contains("ItemsSource=\"{Binding HealthCategoryRows}\" Margin=\"0,0,12,6\"", page);
        Assert.Contains("ItemsSource=\"{Binding HealthReadingRows}\" Margin=\"0,0,12,6\"", page);

        string categories = TemplateAfter(page, "ItemsSource=\"{Binding HealthCategoryRows}\"");
        string categoryScore = ValueBlock(categories, "Binding Score");
        Assert.Contains("TextAlignment=\"Right\"", categoryScore);
        Assert.Contains("HorizontalAlignment=\"Stretch\"", categoryScore);
        Assert.DoesNotContain("TextAlignment=\"Right\"", LabelBlock(categories, "Binding Name"));

        string readings = TemplateAfter(page, "ItemsSource=\"{Binding HealthReadingRows}\"");
        string readingStatus = ValueBlock(readings, "Binding Status");
        Assert.Contains("Grid.Column=\"2\"", readingStatus);
        Assert.Contains("HorizontalAlignment=\"Right\"", readingStatus);
        Assert.Contains("Binding StatusColorHex", readingStatus);
        Assert.DoesNotContain("TextAlignment=\"Right\"", LabelBlock(readings, "Binding Name"));

        Assert.Contains("cs + \"/100\"", File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "Services", "Health", "HealthScreenPresentation.cs")));
        Assert.Equal("Ikke beregnet", AppLanguage.ForLanguage("Not calculated", "no"));
        Assert.Equal("Not calculated", AppLanguage.ForLanguage("Not calculated", "en"));
        Assert.Equal("Ikke tilgjengelig", UiStrings.Norwegian["Not available"]);
        Assert.Equal("Informasjon", UiStrings.Norwegian["Information"]);
        Assert.Equal("Tilfredsstillende", UiStrings.Norwegian["Healthy"]);
        Assert.Equal("Bør følges opp", UiStrings.Norwegian["Should be followed up"]);
        Assert.Equal("Ikke kontrollert", UiStrings.Norwegian["Not checked"]);
        Assert.Equal("Not available", AppLanguage.ForLanguage("Not available", "en"));
        Assert.Equal("Information", AppLanguage.ForLanguage("Information", "en"));
        Assert.Equal("Healthy", AppLanguage.ForLanguage("Healthy", "en"));
        Assert.Equal("Should be followed up", AppLanguage.ForLanguage("Should be followed up", "en"));
        Assert.Equal("Not checked", AppLanguage.ForLanguage("Not checked", "en"));
        Assert.Equal("Gjeldende målinger", UiStrings.Norwegian["Current readings"]);
        Assert.Equal("Current readings", AppLanguage.ForLanguage("Current readings", "en"));
        Assert.Equal("Kontrollresultater", UiStrings.Norwegian["Control results"]);
        Assert.Equal("Control results", AppLanguage.ForLanguage("Control results", "en"));
    }

    [Fact]
    public void Activity_grades_share_the_right_edge_of_the_result_column()
    {
        string xaml = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "MainWindow.xaml"));
        string page = HealthPage(xaml);

        string metrics = TemplateAfter(page, "ItemsSource=\"{Binding HealthInternetMetricRows}\"");
        string metricValue = ValueBlock(metrics, "Binding Value");
        Assert.Contains("Grid.Column=\"1\"", metricValue);
        Assert.Contains("HorizontalAlignment=\"Stretch\"", metricValue);
        Assert.Contains("TextAlignment=\"Right\"", metricValue);

        string activities = TemplateAfter(page, "ItemsSource=\"{Binding HealthInternetActivities}\"");
        Assert.Contains("Binding Name", activities);
        Assert.Contains("Binding Score", activities);
        Assert.Contains("Binding Grade", activities);
        Assert.Contains("SharedSizeGroup=\"HealthActivityScore\"", activities);
        Assert.Contains("SharedSizeGroup=\"HealthActivityGrade\"", activities);

        string name = LabelBlock(activities, "Binding Name");
        string score = ValueBlock(activities, "Binding Score");
        string grade = ValueBlock(activities, "Binding Grade");
        Assert.Contains("Grid.Column=\"0\"", name);
        Assert.DoesNotContain("TextAlignment=\"Right\"", name);
        Assert.Contains("Grid.Column=\"1\"", score);
        Assert.Contains("HorizontalAlignment=\"Right\"", score);
        Assert.Contains("Binding ColorHex", score);
        Assert.Contains("Grid.Column=\"2\"", grade);
        Assert.Contains("HorizontalAlignment=\"Stretch\"", grade);
        Assert.Contains("TextAlignment=\"Right\"", grade);
        Assert.Contains("Binding ColorHex", grade);
        Assert.DoesNotContain("MinWidth=\"124\"", grade);
        Assert.DoesNotContain("MinWidth=\"124\"", activities);

        int nameAt = activities.IndexOf("Binding Name", StringComparison.Ordinal);
        int scoreAt = activities.IndexOf("Binding Score", StringComparison.Ordinal);
        int gradeAt = activities.IndexOf("Binding Grade", StringComparison.Ordinal);
        Assert.True(nameAt >= 0 && scoreAt > nameAt && gradeAt > scoreAt);
    }

    [Fact]
    public void Result_wording_is_unchanged_in_norwegian_and_english()
    {
        var report = HealthStatusAssessor.Build(HealthyInputs(includeInternet: true, internet: FastInternet()));
        var snapshot = report.Assessment!;
        var norwegian = HealthScreenPresentation.Build(snapshot, "no");
        var english = HealthScreenPresentation.Build(snapshot, "en");

        Assert.Equal("Helsesjekk status", UiStrings.Norwegian["Health Check status"]);
        Assert.Equal("Health Check status", AppLanguage.ForLanguage("Health Check status", "en"));
        Assert.Equal("System, maskinvare, sikkerhet og oppdateringer", norwegian.SystemHeading);
        Assert.Equal("System, hardware, security and updates", english.SystemHeading);
        Assert.Equal("Internett-test", norwegian.Internet!.Heading);
        Assert.Equal("Internet test", english.Internet!.Heading);

        Assert.Contains(norwegian.Categories, c => c.Name == "Sikkerhet og beskyttelse");
        Assert.Contains(norwegian.Categories, c => c.Name == "Windows-oppdateringer");
        Assert.Contains(norwegian.Categories, c => c.Name == "Maskinvarehelse");
        Assert.Contains(norwegian.Categories, c => c.Name == "Programoppdateringer");
        Assert.Contains(norwegian.Categories, c => c.Name == "Drivere og fastvare");
        Assert.Contains(english.Categories, c => c.Name == "Security and protection");
        Assert.Contains(english.Categories, c => c.Name == "Windows updates");
        Assert.Contains(english.Categories, c => c.Name == "Hardware health");
        Assert.Contains(english.Categories, c => c.Name == "Application updates");
        Assert.Contains(english.Categories, c => c.Name == "Drivers and firmware");
        Assert.All(norwegian.Categories, c => Assert.False(string.IsNullOrWhiteSpace(c.Score)));
        Assert.All(english.Categories, c => Assert.False(string.IsNullOrWhiteSpace(c.Score)));
        Assert.StartsWith("Kontroller gjennomført:", norwegian.CompletedText);
        Assert.StartsWith("Controls completed:", english.CompletedText);
        Assert.Contains("Tilfredsstillende", norwegian.CountsText);
        Assert.Contains("Healthy", english.CountsText);

        var norwegianFields = norwegian.SystemSections.SelectMany(s => s.Fields).ToList();
        var englishFields = english.SystemSections.SelectMany(s => s.Fields).ToList();
        Assert.Contains(norwegianFields, f => f.Label == "Merknad");
        Assert.Contains(norwegianFields, f => f.Label == "Enhetsnavn");
        Assert.Contains(norwegianFields, f => f.Label == "Minne");
        Assert.Contains(englishFields, f => f.Label == "Tags");
        Assert.Contains(englishFields, f => f.Label == "Device name");
        Assert.Contains(englishFields, f => f.Label == "Memory");
        Assert.All(norwegianFields, f => Assert.False(string.IsNullOrWhiteSpace(f.Value)));
        Assert.All(englishFields, f => Assert.False(string.IsNullOrWhiteSpace(f.Value)));

        Assert.Contains(norwegian.Internet.Metrics, m => m.Label == "Nedlasting");
        Assert.Contains(norwegian.Internet.Metrics, m => m.Label == "Opplasting");
        Assert.Contains(norwegian.Internet.Metrics, m => m.Label == "Responstid (uten belastning)");
        Assert.Contains(norwegian.Internet.Metrics, m => m.Label == "Responstid ved nedlasting (under belastning)");
        Assert.Contains(norwegian.Internet.Metrics, m => m.Label == "Responstid ved opplasting (under belastning)");
        Assert.Contains(norwegian.Internet.Metrics, m => m.Label == "Variasjon i responstid (Jitter)");
        Assert.Contains(norwegian.Internet.Metrics, m => m.Label == "Tilkoblingsbrudd");
        Assert.Contains(norwegian.Internet.Metrics, m => m.Label == "Forsinkelsestopper (høyeste responstid)");
        Assert.Contains(english.Internet.Metrics, m => m.Label == "Download");
        Assert.Contains(english.Internet.Metrics, m => m.Label == "Upload");
        Assert.Contains(english.Internet.Metrics, m => m.Label == "Response time (without load)");
        Assert.Contains(english.Internet.Metrics, m => m.Label == "Response time during download (under load)");
        Assert.Contains(english.Internet.Metrics, m => m.Label == "Response time during upload (under load)");
        Assert.Contains(english.Internet.Metrics, m => m.Label == "Variation in response time (Jitter)");
        Assert.Contains(english.Internet.Metrics, m => m.Label == "Connection interruptions");
        Assert.Contains(english.Internet.Metrics, m => m.Label == "Delay spikes (highest response time)");
        Assert.DoesNotContain(norwegian.Internet.Metrics, m => m.Label is "Hvilelatens" or "Nedlastingslatens" or "Opplastingslatens" or "Latens" or "Jitter" or "Frakoblinger" or "Latenstopper" or "Hvile-ping" or "Hvilelinje" or "Frakoblede forbindelser" or "Høyeste responstid (Toppverdi)" or "Responstid i hvile");
        Assert.DoesNotContain(english.Internet.Metrics, m => m.Label is "Idle latency" or "Download latency" or "Upload latency" or "Idle ping" or "Jitter" or "Disconnects" or "Latency spikes" or "Disconnected connections" or "Highest response time (Peak value)" or "Response time at idle");
        Assert.Equal("Forventet hastighet", UiStrings.Norwegian["Expected speed"]);
        Assert.Equal("Expected speed", AppLanguage.ForLanguage("Expected speed", "en"));
        Assert.All(norwegian.Internet.Metrics, m => Assert.False(string.IsNullOrWhiteSpace(m.Value)));
        Assert.All(english.Internet.Metrics, m => Assert.False(string.IsNullOrWhiteSpace(m.Value)));
    }

    private static void AssertLabelThenValueColumn(string template, string labelBinding, string valueBinding)
    {
        Assert.Contains("<ColumnDefinition Width=", template);
        Assert.Contains("<ColumnDefinition Width=\"*\"/>", template);
        int label = template.IndexOf(labelBinding, StringComparison.Ordinal);
        int value = template.IndexOf(valueBinding, StringComparison.Ordinal);
        Assert.True(label >= 0 && value > label);
        Assert.Contains("Grid.Column=\"0\"", LabelBlock(template, labelBinding));
        Assert.Contains("Grid.Column=\"1\"", ValueBlock(template, valueBinding));
    }

    private static string LabelBlock(string template, string binding) =>
        ElementAround(template, binding);

    private static string ValueBlock(string template, string binding) =>
        ElementAround(template, binding);

    private static string ElementAround(string template, string binding)
    {
        int at = template.IndexOf(binding, StringComparison.Ordinal);
        Assert.True(at >= 0, binding);
        int start = template.LastIndexOf("<TextBlock", at, StringComparison.Ordinal);
        int end = template.IndexOf("/>", at, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start);
        return template[start..(end + 2)];
    }

    private static string TemplateAfter(string page, string marker)
    {
        int at = page.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(at >= 0, marker);
        int start = page.IndexOf("<DataTemplate>", at, StringComparison.Ordinal);
        int end = page.IndexOf("</DataTemplate>", start, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start);
        return page[start..end];
    }

    private static string HealthPage(string xaml)
    {
        int health = xaml.IndexOf("x:Name=\"HealthStatusSection\"", StringComparison.Ordinal);
        int complete = xaml.IndexOf("x:Name=\"CompleteUpdateSection\"", StringComparison.Ordinal);
        Assert.True(health >= 0 && complete > health);
        return xaml[health..complete];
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
