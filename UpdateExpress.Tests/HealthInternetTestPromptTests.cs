using System.IO;
using UpdateExpress.Models;
using UpdateExpress.Services;
using UpdateExpress.Services.Health;
using Xunit;

namespace UpdateExpress.Tests;

public class HealthInternetTestPromptTests
{
    [Fact]
    public void Health_check_always_asks_before_an_internet_test()
    {
        Assert.True(HealthInternetTestPolicy.AskBeforeHealthCheck);
        Assert.False(HealthInternetTestPolicy.ShouldRunInternetTest(askedThisCheck: false, approvedThisCheck: true));
        Assert.False(HealthInternetTestPolicy.ShouldRunInternetTest(askedThisCheck: true, approvedThisCheck: false));
        Assert.True(HealthInternetTestPolicy.ShouldRunInternetTest(askedThisCheck: true, approvedThisCheck: true));
    }

    [Fact]
    public void Returning_to_health_status_asks_instead_of_starting_the_internet_test()
    {
        string root = RepoRoot();
        string shell = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.Shell.cs"));
        string health = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.HealthStatus.cs"));

        Assert.DoesNotContain("promptForInternet: _healthStatusReport is null", shell);
        Assert.Contains("RefreshHealthStatusReportAsync(force: false)", shell);
        Assert.DoesNotContain("if (promptForInternet || _healthStatusReport is null)", health);
        Assert.Contains("if (!PromptHealthReportOptions())", health);
        Assert.Contains("HealthInternetTestPolicy.ShouldRunInternetTest", health);
        Assert.Contains("if (runInternetTest)", health);
        Assert.Contains("ShowHealthInternetLiveView()", health);
        Assert.Contains("IncludeInternetTest: runInternetTest", health);
        Assert.Contains("internetChoiceAlreadyMade: true", health);

        int prompt = health.IndexOf("if (!PromptHealthReportOptions())", StringComparison.Ordinal);
        int run = health.IndexOf("NetworkInternetTest.RunAsync", StringComparison.Ordinal);
        Assert.True(prompt >= 0 && run > prompt);
    }

    [Fact]
    public void Internet_test_prompt_is_available_in_norwegian_and_english()
    {
        const string key = "Include an Internet test in this Health Check report?";
        Assert.Equal(
            "Vil du kjøre en Internett-test som skal inngå i Helsesjekk-rapporten?",
            UiStrings.Norwegian[key]);
        Assert.Equal(key, AppLanguage.ForLanguage(key, "en"));
        Assert.Equal(
            "Vil du kjøre en Internett-test som skal inngå i Helsesjekk-rapporten?",
            AppLanguage.ForLanguage(key, "no"));
        Assert.Equal("Helsesjekk status", UiStrings.Norwegian["Health Check status"]);
        Assert.Equal("Health Check status", AppLanguage.ForLanguage("Health Check status", "en"));
        Assert.Equal("Ikke kontrollert", UiStrings.Norwegian["Not checked"]);
        Assert.Equal("Not checked", AppLanguage.ForLanguage("Not checked", "en"));
    }

    [Fact]
    public void Skipped_internet_test_is_not_checked_and_is_not_a_failed_measurement()
    {
        var skipped = HealthStatusAssessor.Build(HealthyInputs(includeInternet: false, internet: null));
        Assert.Null(skipped.InternetTest);
        Assert.False(skipped.IncludesInternetTest);
        Assert.Null(skipped.Assessment!.Internet);
        Assert.DoesNotContain(skipped.Assessment.Checks, c => c.Id == InternetTestAssessor.IdInternetPerformance);
        Assert.DoesNotContain(skipped.Items, i => i.Id == InternetTestAssessor.IdInternetPerformance);
        Assert.DoesNotContain(skipped.Items, i => i.StatusKey == "Internet test failed");
        Assert.DoesNotContain(skipped.Assessment.Checks, c => c.DisplayNameKey == "Internet test failed");

        var norwegian = HealthScreenPresentation.Build(skipped.Assessment, "no");
        var english = HealthScreenPresentation.Build(skipped.Assessment, "en");
        Assert.Null(norwegian.Internet);
        Assert.Null(english.Internet);
        Assert.Equal("Ikke kontrollert", norwegian.InternetRing.ValueText);
        Assert.Equal("Not checked", english.InternetRing.ValueText);
        Assert.Equal("Internett-ytelsesscore", norwegian.InternetRing.Label);
        Assert.Equal("Internet Performance Score", english.InternetRing.Label);
        Assert.Null(norwegian.InternetRing.Value);
        Assert.Null(english.InternetRing.Value);
        Assert.DoesNotContain(norwegian.DetailChecks, c => c.Status == "Internett-testen mislyktes");
        Assert.DoesNotContain(english.DetailChecks, c => c.Status == "Internet test failed");
    }

    private static HealthStatusInputs HealthyInputs(
        bool includeInternet,
        NetworkInternetResult? internet) =>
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
            WindowsInventoryKnown: true,
            ApplicationInventoryKnown: true,
            InternetTestResult: internet,
            InternetEmployeeCount: 1,
            IncludeInternetTest: includeInternet);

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
