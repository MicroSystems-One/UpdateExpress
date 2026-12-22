using System.IO;
using Xunit;

namespace UpdateExpress.Tests;

public class MaintenanceCardBordersTests
{
    [Fact]
    public void Vedlikehold_five_sections_have_no_outer_frame()
    {
        string xaml = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "MainWindow.xaml"));
        int start = xaml.IndexOf("x:Name=\"MaintenanceSection\"", StringComparison.Ordinal);
        int end = xaml.IndexOf("Header=\"Advanced settings\"", StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "Maintenance section markup");
        string section = xaml[start..end];

        Assert.DoesNotContain("BorderBrush=\"#E5E5E5\" BorderThickness=\"1\" CornerRadius=\"8\" Padding=\"10\"", section);

        foreach (string title in new[]
        {
            "Maintenance schedule",
            "Update policy",
            "Restart policy",
            "Update protection",
            "Notifications"
        })
        {
            int titleAt = section.IndexOf($"Text=\"{title}\"", StringComparison.Ordinal);
            Assert.True(titleAt > 0, title);
            int wrapperAt = section.LastIndexOf("<StackPanel Margin=\"0,0,0,12\">", titleAt, StringComparison.Ordinal);
            Assert.True(wrapperAt > 0, title + " wrapper");
            string between = section[wrapperAt..titleAt];
            Assert.DoesNotContain("BorderThickness", between);
            Assert.DoesNotContain("<Border", between);
        }

        Assert.Contains("Text=\"Maintenance schedule\"", section);
        Assert.Contains("x:Name=\"WindowsAutomationEnabled\"", section);
        Assert.Contains("Text=\"Update policy\"", section);
        Assert.Contains("x:Name=\"DefenderAutoEnabled\"", section);
        Assert.Contains("Text=\"Restart policy\"", section);
        Assert.Contains("x:Name=\"RebootNeverOption\"", section);
        Assert.Contains("Text=\"Update protection\"", section);
        Assert.Contains("x:Name=\"UhpMonitoringEnabled\"", section);
        Assert.Contains("Text=\"Notifications\"", section);
        Assert.Contains("x:Name=\"NotifyAvailableUpdates\"", section);
        Assert.Contains("Click=\"SaveMaintenance_Click\"", xaml);

        Assert.Contains("Border Grid.Column=\"0\" BorderBrush=\"#E5E5E5\" BorderThickness=\"1\" CornerRadius=\"8\" Padding=\"8\"", section);
        Assert.Contains("Text=\"Microsoft Defender signatures\"", section);
        Assert.Contains("Text=\"BIOS and firmware\"", section);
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
