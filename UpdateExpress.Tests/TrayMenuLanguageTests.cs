using System.IO;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class TrayMenuLanguageTests
{
    [Theory]
    [InlineData("Open Update Express", "Åpne Update Express")]
    [InlineData("Check Windows updates", "Sjekk Windows-oppdateringer")]
    [InlineData("Check Update Express update", "Sjekk Update Express-oppdatering")]
    [InlineData("Monitoring: waiting for first check", "Overvåking: venter på første kontroll")]
    [InlineData("Monitoring: searching …", "Overvåking: søker …")]
    [InlineData("Last checked: {0} · {1} available", "Sist sjekket: {0} · {1} tilgjengelige")]
    [InlineData("Monitoring: search failed (see agent.log)", "Overvåking: søk feilet (se agent.log)")]
    [InlineData("Maintenance", "Vedlikehold")]
    [InlineData("Exit background agent", "Avslutt bakgrunnsagent")]
    public void Remaining_tray_menu_labels_follow_Norwegian_and_English(string english, string norwegian)
    {
        Assert.Equal(english, AppLanguage.ForLanguage(english, "en"));
        Assert.Equal(norwegian, AppLanguage.ForLanguage(english, "no"));
    }

    [Fact]
    public void Tray_context_menu_drops_settings_and_proxy_and_localizes_the_rest()
    {
        string tray = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "TrayAgent.cs"));

        Assert.DoesNotContain("ShowSettings()", tray);
        Assert.DoesNotContain("Proxy Settings", tray);
        Assert.DoesNotContain("--proxy-settings", tray);
        Assert.DoesNotContain("\"Innstillinger\"", tray);
        Assert.DoesNotContain("\"Settings\"", tray);

        Assert.Contains("Open()", tray);
        Assert.Contains("StartScan()", tray);
        Assert.Contains("StartAppUpdateCheck(automatic: false)", tray);
        Assert.Contains("Open(\"--maintenance\")", tray);
        Assert.Contains("Application.Current.Shutdown()", tray);

        Assert.Contains("menu.Opening += (_, _) => ApplyTrayMenuLanguage();", tray);
        Assert.Contains("AppLanguage.T(\"Open Update Express\")", tray);
        Assert.Contains("AppLanguage.T(\"Check Windows updates\")", tray);
        Assert.Contains("AppLanguage.T(\"Check Update Express update\")", tray);
        Assert.Contains("AppLanguage.T(\"Maintenance\")", tray);
        Assert.Contains("AppLanguage.T(\"Exit background agent\")", tray);
        Assert.Contains("AppLanguage.T(\"Monitoring: waiting for first check\")", tray);
        Assert.Contains("AppLanguage.T(\"Monitoring: searching …\")", tray);
        Assert.Contains("AppLanguage.Tf(\"Last checked: {0} · {1} available\"", tray);
        Assert.Contains("AppLanguage.T(\"Monitoring: search failed (see agent.log)\")", tray);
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
