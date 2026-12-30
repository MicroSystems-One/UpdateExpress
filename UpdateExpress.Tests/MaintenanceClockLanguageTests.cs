using System.IO;
using System.Linq;
using System.Windows.Controls;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class MaintenanceClockLanguageTests
{
    [Fact]
    public void Language_pass_keeps_clock_integer_tags_and_set_clock_selects_saved_hours()
    {
        string code = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "MainWindow.xaml.cs"));
        Assert.Contains("ApplyContentControlLanguage(control, norwegian, _schedule.Language, content, _contentOriginals)", code);
        Assert.Contains("if (control.Tag is null)", code);
        Assert.Contains("_contentOriginals", code);
        Assert.DoesNotContain("if (control.Tag is not string original) { original = content; control.Tag = original; }", code);

        WpfTestHost.Run(() =>
        {
            AssertClockSurvivesLanguage("08:00", 8);
            AssertClockSurvivesLanguage("16:00", 16);
            AssertClockSurvivesLanguage("17:00", 17);
        });
    }

    [Fact]
    public void Language_pass_translates_interval_labels_and_restores_English_without_changing_the_integer_tag()
    {
        WpfTestHost.Run(() =>
        {
            var item = new ComboBoxItem { Content = "1 hour", Tag = 60 };
            var originals = new Dictionary<ContentControl, string>();

            MainWindow.ApplyContentControlLanguage(item, norwegian: true, "no", originals: originals);
            Assert.Equal(60, item.Tag);
            Assert.Equal("1 time", item.Content);

            MainWindow.ApplyContentControlLanguage(item, norwegian: false, "en", originals: originals);
            Assert.Equal(60, item.Tag);
            Assert.Equal("1 hour", item.Content);
        });
    }

    private static void AssertClockSurvivesLanguage(string clock, int hour)
    {
        var hourBox = new ComboBox();
        var minuteBox = new ComboBox();
        var clocks = TimeClockCombos.Attach(hourBox, minuteBox, clock);
        Assert.Equal(clock, clocks.GetClock());
        Assert.Equal(hour, SelectedHour(hourBox));

        var originals = new Dictionary<ContentControl, string>();
        foreach (ComboBoxItem item in hourBox.Items.Cast<ComboBoxItem>())
            MainWindow.ApplyContentControlLanguage(item, norwegian: true, "no", originals: originals);
        foreach (ComboBoxItem item in minuteBox.Items.Cast<ComboBoxItem>())
            MainWindow.ApplyContentControlLanguage(item, norwegian: true, "no", originals: originals);

        Assert.All(hourBox.Items.Cast<ComboBoxItem>(), item => Assert.IsType<int>(item.Tag));
        Assert.All(minuteBox.Items.Cast<ComboBoxItem>(), item => Assert.IsType<int>(item.Tag));
        Assert.Equal(hour, SelectedHour(hourBox));
        Assert.Equal(clock, clocks.GetClock());

        clocks.SetClock(clock);
        Assert.Equal(hour, SelectedHour(hourBox));
        Assert.Equal(clock, clocks.GetClock());
        Assert.NotEqual("00:00", clocks.GetClock());
    }

    private static int SelectedHour(ComboBox hourBox) =>
        hourBox.SelectedItem is ComboBoxItem item && item.Tag is int value ? value : -1;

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
