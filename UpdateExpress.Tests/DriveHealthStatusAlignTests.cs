using System.IO;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class DriveHealthStatusAlignTests
{
    [Fact]
    public void Health_status_sits_on_the_disk_name_line_and_temperature_on_the_size_line()
    {
        string xaml = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "DriveHealthView.xaml"));

        int name = xaml.IndexOf("x:Name=\"ModelText\"", StringComparison.Ordinal);
        int health = xaml.IndexOf("x:Name=\"HealthBadge\"", StringComparison.Ordinal);
        int size = xaml.IndexOf("x:Name=\"CapacityText\"", StringComparison.Ordinal);
        int temp = xaml.IndexOf("x:Name=\"TempBadge\"", StringComparison.Ordinal);
        int details = xaml.IndexOf("x:Name=\"LFirmware\"", StringComparison.Ordinal);

        Assert.True(name >= 0 && health > name && size > health && temp > size && details > temp);

        string nameLine = xaml.Substring(name, health - name);
        string healthBox = xaml.Substring(health, size - health);
        string sizeLine = xaml.Substring(size, temp - size);
        string tempBox = xaml.Substring(temp, details - temp);

        Assert.Contains("Grid.Row=\"0\"", nameLine);
        Assert.Contains("Grid.Row=\"0\"", healthBox);
        Assert.Contains("HorizontalAlignment=\"Right\"", healthBox);
        Assert.Contains("x:Name=\"HealthLabelCaption\"", healthBox);
        Assert.Contains("x:Name=\"HealthValueText\"", healthBox);
        Assert.Contains("Background=\"#005FB8\"", healthBox);
        Assert.Contains("Orientation=\"Horizontal\"", healthBox);

        Assert.Contains("Grid.Row=\"1\"", sizeLine);
        Assert.Contains("Grid.Row=\"1\"", tempBox);
        Assert.Contains("HorizontalAlignment=\"Right\"", tempBox);
        Assert.Contains("x:Name=\"TempLabelCaption\"", tempBox);
        Assert.Contains("x:Name=\"TempValueText\"", tempBox);
        Assert.Contains("Background=\"#005FB8\"", tempBox);
        Assert.Contains("Orientation=\"Horizontal\"", tempBox);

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
