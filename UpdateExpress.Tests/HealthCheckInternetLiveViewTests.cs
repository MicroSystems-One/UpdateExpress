using System.IO;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class HealthCheckInternetLiveViewTests
{
    [Fact]
    public void Health_check_hosts_the_dedicated_internet_test_live_view()
    {
        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        string health = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.HealthStatus.cs"));
        string internet = File.ReadAllText(Path.Combine(root, "UpdateExpress", "NetworkInternetView.xaml.cs"));
        string shell = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.Shell.cs"));

        int section = xaml.IndexOf("x:Name=\"HealthStatusSection\"", StringComparison.Ordinal);
        int complete = xaml.IndexOf("x:Name=\"CompleteUpdateSection\"", StringComparison.Ordinal);
        Assert.True(section >= 0 && complete > section);
        string page = xaml[section..complete];

        Assert.Contains("x:Name=\"HealthStatusInternetLiveHost\"", page);
        Assert.Contains("x:Name=\"HealthStatusRefreshButton\"", page);
        Assert.Contains("x:Name=\"HealthStatusPdfButton\"", page);
        Assert.Contains("x:Name=\"HealthStatusPrintButton\"", page);
        Assert.DoesNotContain("Internet test: {0}%", health);
        Assert.Contains("ShowHealthInternetLiveView()", health);
        Assert.Contains("new NetworkInternetView(this)", health);
        Assert.Contains("BeginHostedLiveDisplay()", health);
        Assert.Contains("ApplyHostedLiveProgress(p)", health);
        Assert.Contains("HideHealthInternetLiveView()", health);
        Assert.Contains("NetworkInternetTest.RunAsync(progress, token)", health);
        Assert.Contains("IncludeInternetTest: runInternetTest", health);
        Assert.Contains("BuildHealthStatusFlowDocument", health);

        Assert.Contains("internal void BeginHostedLiveDisplay()", internet);
        Assert.Contains("internal void ApplyHostedLiveProgress(NetworkInternetProgress progress)", internet);
        Assert.Contains("internal void EndHostedLiveDisplay()", internet);
        Assert.Contains("if (_run is not null || _hostedByHealthCheck) return;", internet);
        Assert.Contains("new NetworkInternetView(this)", shell);
    }

    [Fact]
    public void Hosted_live_view_keeps_norwegian_and_english_measurement_labels()
    {
        Assert.Equal("Tester internettilkoblingen", UiStrings.Norwegian["Testing the internet connection"]);
        Assert.Equal("Testing the internet connection", AppLanguage.ForLanguage("Testing the internet connection", "en"));
        Assert.Equal("Tester internettilkoblingen", AppLanguage.ForLanguage("Testing the internet connection", "no"));
        Assert.Equal("Måler…", UiStrings.Norwegian["Measuring…"]);
        Assert.Equal("Measuring…", AppLanguage.ForLanguage("Measuring…", "en"));
        Assert.Contains("Variasjon i responstid", UiStrings.Norwegian["Variation in response time\n(Jitter)"]);
        Assert.Equal("Packet loss", AppLanguage.ForLanguage("Packet loss", "en"));
        Assert.Equal("Pakketap", AppLanguage.ForLanguage("Packet loss", "no"));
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
