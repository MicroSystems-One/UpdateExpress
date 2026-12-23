using System.IO;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class DriveHealthStatusAlignTests
{
    [Fact]
    public void Health_temperature_and_refresh_sit_on_the_disk_name_line()
    {
        string xaml = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "DriveHealthView.xaml"));

        int name = xaml.IndexOf("x:Name=\"ModelText\"", StringComparison.Ordinal);
        int actions = xaml.IndexOf("x:Name=\"DiskActionRow\"", StringComparison.Ordinal);
        int health = xaml.IndexOf("x:Name=\"HealthBadge\"", StringComparison.Ordinal);
        int temp = xaml.IndexOf("x:Name=\"TempBadge\"", StringComparison.Ordinal);
        int refresh = xaml.IndexOf("x:Name=\"RefreshButton\"", StringComparison.Ordinal);
        int size = xaml.IndexOf("x:Name=\"CapacityText\"", StringComparison.Ordinal);
        int details = xaml.IndexOf("x:Name=\"LFirmware\"", StringComparison.Ordinal);

        Assert.True(name >= 0 && actions > name && health > actions && temp > health && refresh > temp && size > refresh && details > size);

        string nameLine = xaml.Substring(name, actions - name);
        string actionRow = xaml.Substring(actions, size - actions);
        string healthBox = xaml.Substring(health, temp - health);
        string tempBox = xaml.Substring(temp, refresh - temp);
        string refreshBox = xaml.Substring(refresh, size - refresh);
        string sizeLine = xaml.Substring(size, details - size);

        Assert.Contains("Grid.Row=\"0\"", nameLine);
        Assert.Contains("Grid.Row=\"0\"", actionRow);
        Assert.Contains("HorizontalAlignment=\"Right\"", actionRow);
        Assert.Contains("Orientation=\"Horizontal\"", actionRow);

        Assert.Contains("x:Name=\"HealthLabelCaption\"", healthBox);
        Assert.Contains("x:Name=\"HealthValueText\"", healthBox);
        Assert.Contains("Background=\"#005FB8\"", healthBox);
        Assert.Contains("Orientation=\"Horizontal\"", healthBox);

        Assert.Contains("x:Name=\"TempLabelCaption\"", tempBox);
        Assert.Contains("x:Name=\"TempValueText\"", tempBox);
        Assert.Contains("Background=\"#005FB8\"", tempBox);
        Assert.Contains("Orientation=\"Horizontal\"", tempBox);

        Assert.Contains("HorizontalAlignment=\"Right\"", refreshBox);
        Assert.Contains("Height=\"27\"", refreshBox);
        Assert.Contains("MinHeight=\"27\"", refreshBox);
        Assert.Contains("MaxHeight=\"27\"", refreshBox);
        Assert.Contains("Click=\"Refresh_Click\"", refreshBox);

        Assert.Contains("Grid.Row=\"1\"", sizeLine);
        Assert.DoesNotContain("TempBadge", sizeLine);
        Assert.DoesNotContain("RefreshButton", sizeLine);
        Assert.DoesNotContain("<StackPanel Orientation=\"Horizontal\" Margin=\"0,0,0,12\">", xaml);
    }

    [Fact]
    public void Health_and_temperature_wording_stays_norwegian_and_english()
    {
        Assert.Equal("Helsestatus", UiStrings.Norwegian["Health"]);
        Assert.Equal("Temperatur", UiStrings.Norwegian["Temperature"]);
        Assert.Equal("Helsestatus", AppLanguage.ForLanguage("Health", "no"));
        Assert.Equal("Health", AppLanguage.ForLanguage("Health", "en"));
        Assert.Equal("Temperatur", AppLanguage.ForLanguage("Temperature", "no"));
        Assert.Equal("Temperature", AppLanguage.ForLanguage("Temperature", "en"));
        Assert.Equal("God", AppLanguage.ForLanguage("Good", "no"));
        Assert.Equal("Good", AppLanguage.ForLanguage("Good", "en"));
    }

    [Fact]
    public void Health_check_readings_are_unchanged()
    {
        string code = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "DriveHealthView.xaml.cs"));
        Assert.Contains("HealthValueText.Text = d.HealthPercent is int p ? $\"{healthLabel}  {p} %\" : healthLabel;", code);
        Assert.Contains("t.ToString(\"0\", CultureInfo.InvariantCulture) + \" °C\"", code);
        Assert.Contains("HealthBadge.Background = healthBrush;", code);
        Assert.Contains("TempBadge.Background = healthBrush;", code);
        Assert.Contains("DriveHealthReader.HealthColorHex(d.Level)", code);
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
