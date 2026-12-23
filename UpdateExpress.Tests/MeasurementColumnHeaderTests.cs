using System.IO;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class MeasurementColumnHeaderTests
{
    [Fact]
    public void Health_status_measurement_list_has_named_column_headers()
    {
        string xaml = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "MainWindow.xaml"));
        int history = xaml.IndexOf("x:Name=\"HealthStatusInternetHistoryPanel\"", StringComparison.Ordinal);
        int disclaimer = xaml.IndexOf("x:Name=\"HealthStatusDisclaimerText\"", StringComparison.Ordinal);
        Assert.True(history >= 0 && disclaimer > history);
        string panel = xaml[history..disclaimer];

        Assert.Contains("x:Name=\"HealthStatusInternetHistoryHeading\"", panel);
        Assert.Contains("x:Name=\"HealthStatusInternetHistoryWhenHeader\"", panel);
        Assert.Contains("x:Name=\"HealthStatusInternetHistoryDownHeader\"", panel);
        Assert.Contains("x:Name=\"HealthStatusInternetHistoryUpHeader\"", panel);
        Assert.Contains("x:Name=\"HealthStatusInternetHistoryPingHeader\"", panel);
        Assert.Contains("x:Name=\"HealthStatusInternetHistoryScoreHeader\"", panel);
        Assert.Contains("Text=\"When\"", HeaderBlock(panel, "HealthStatusInternetHistoryWhenHeader"));
        Assert.Contains("Text=\"Download\"", HeaderBlock(panel, "HealthStatusInternetHistoryDownHeader"));
        Assert.Contains("Text=\"Upload\"", HeaderBlock(panel, "HealthStatusInternetHistoryUpHeader"));
        Assert.Contains("Text=\"Response time (without load)\"", HeaderBlock(panel, "HealthStatusInternetHistoryPingHeader"));
        Assert.Contains("Text=\"Score\"", HeaderBlock(panel, "HealthStatusInternetHistoryScoreHeader"));
        Assert.Contains("Grid.Column=\"0\"", HeaderBlock(panel, "HealthStatusInternetHistoryWhenHeader"));
        Assert.Contains("Grid.Column=\"1\"", HeaderBlock(panel, "HealthStatusInternetHistoryDownHeader"));
        Assert.Contains("Grid.Column=\"2\"", HeaderBlock(panel, "HealthStatusInternetHistoryUpHeader"));
        Assert.Contains("Grid.Column=\"3\"", HeaderBlock(panel, "HealthStatusInternetHistoryPingHeader"));
        Assert.Contains("Grid.Column=\"4\"", HeaderBlock(panel, "HealthStatusInternetHistoryScoreHeader"));
        Assert.Contains("HorizontalAlignment=\"Right\"", HeaderBlock(panel, "HealthStatusInternetHistoryScoreHeader"));

        int when = panel.IndexOf("HealthStatusInternetHistoryWhenHeader", StringComparison.Ordinal);
        int rows = panel.IndexOf("ItemsSource=\"{Binding HealthInternetHistoryRows}\"", StringComparison.Ordinal);
        Assert.True(when >= 0 && rows > when);

        Assert.Contains("Text=\"{Binding When}\"", panel);
        Assert.Contains("Text=\"{Binding Download}\"", panel);
        Assert.Contains("Text=\"{Binding Upload}\"", panel);
        Assert.Contains("Text=\"{Binding IdlePing}\"", panel);
        Assert.Contains("Text=\"{Binding Score}\"", panel);
        Assert.Contains("<ColumnDefinition Width=\"140\"/>", panel);
        Assert.Contains("<ColumnDefinition Width=\"60\"/>", panel);
    }

    [Fact]
    public void Internet_test_measurement_list_keeps_named_column_headers()
    {
        string xaml = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "NetworkInternetView.xaml"));
        Assert.Contains("x:Name=\"HistoryHeading\" Text=\"Last 10 measurements\"", xaml);
        Assert.Contains("x:Name=\"HistoryWhenHeader\" Grid.Column=\"0\" Text=\"When\"", xaml);
        Assert.Contains("x:Name=\"HistoryDownHeader\" Grid.Column=\"1\" Text=\"Download\"", xaml);
        Assert.Contains("x:Name=\"HistoryUpHeader\" Grid.Column=\"2\" Text=\"Upload\"", xaml);
        Assert.Contains("x:Name=\"HistoryPingHeader\" Grid.Column=\"3\" Text=\"Response time (without load)\"", xaml);
        Assert.Contains("x:Name=\"HistoryScoreHeader\" Grid.Column=\"4\" Text=\"Score\"", xaml);
    }

    [Fact]
    public void Measurement_column_headers_are_present_in_norwegian_and_english()
    {
        Assert.Equal("When", AppLanguage.ForLanguage("When", "en"));
        Assert.Equal("Download", AppLanguage.ForLanguage("Download", "en"));
        Assert.Equal("Upload", AppLanguage.ForLanguage("Upload", "en"));
        Assert.Equal("Response time (without load)", AppLanguage.ForLanguage("Response time (without load)", "en"));
        Assert.Equal("Score", AppLanguage.ForLanguage("Score", "en"));
        Assert.Equal("Last 10 measurements", AppLanguage.ForLanguage("Last 10 measurements", "en"));

        Assert.Equal("Når", AppLanguage.ForLanguage("When", "no"));
        Assert.Equal("Nedlasting", AppLanguage.ForLanguage("Download", "no"));
        Assert.Equal("Opplasting", AppLanguage.ForLanguage("Upload", "no"));
        Assert.Equal("Responstid (uten belastning)", AppLanguage.ForLanguage("Response time (without load)", "no"));
        Assert.Equal("Poeng", AppLanguage.ForLanguage("Score", "no"));
        Assert.Equal("Siste 10 målinger", AppLanguage.ForLanguage("Last 10 measurements", "no"));

        Assert.Equal("Når", UiStrings.Norwegian["When"]);
        Assert.Equal("Nedlasting", UiStrings.Norwegian["Download"]);
        Assert.Equal("Opplasting", UiStrings.Norwegian["Upload"]);
        Assert.Equal("Responstid (uten belastning)", UiStrings.Norwegian["Response time (without load)"]);
        Assert.Equal("Poeng", UiStrings.Norwegian["Score"]);
    }

    [Fact]
    public void Health_status_and_print_apply_measurement_headers_without_changing_row_values()
    {
        string health = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "MainWindow.HealthStatus.cs"));
        Assert.Contains("HealthStatusInternetHistoryWhenHeader.Text = Ui(\"When\")", health);
        Assert.Contains("HealthStatusInternetHistoryDownHeader.Text = Ui(\"Download\")", health);
        Assert.Contains("HealthStatusInternetHistoryUpHeader.Text = Ui(\"Upload\")", health);
        Assert.Contains("HealthStatusInternetHistoryPingHeader.Text = Ui(\"Response time (without load)\")", health);
        Assert.Contains("HealthStatusInternetHistoryScoreHeader.Text = Ui(\"Score\")", health);
        Assert.Contains("ApplyInternetHistoryHeaders();", health);
        Assert.Contains(
            "Line(Ui(\"When\") + \"    \" + Ui(\"Download\") + \"    \" + Ui(\"Upload\") + \"    \" + Ui(\"Response time (without load)\") + \"    \" + Ui(\"Score\"), bold: true);",
            health);
        Assert.Contains("When = entry.At.ToLocalTime().ToString(\"yyyy-MM-dd HH:mm\")", health);
        Assert.Contains("downHist.ToString(\"0.##\", CultureInfo.CurrentCulture)", health);
        Assert.Contains("upHist.ToString(\"0.##\", CultureInfo.CurrentCulture)", health);
        Assert.Contains("ping.ToString(\"0.#\", CultureInfo.CurrentCulture) + \" ms\"", health);
        Assert.Contains("entry.SharedScore?.ToString(CultureInfo.InvariantCulture)", health);
        Assert.Contains(
            "Line(row.When + \"    \" + row.Download + \"    \" + row.Upload + \"    \" + row.IdlePing + \"    \" + row.Score);",
            health);

        string internet = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "NetworkInternetView.xaml.cs"));
        Assert.Contains("HistoryWhenHeader.Text = T(\"When\")", internet);
        Assert.Contains("HistoryDownHeader.Text = T(\"Download\")", internet);
        Assert.Contains("HistoryUpHeader.Text = T(\"Upload\")", internet);
        Assert.Contains("HistoryPingHeader.Text = T(\"Response time (without load)\")", internet);
        Assert.Contains("HistoryScoreHeader.Text = T(\"Score\")", internet);
        Assert.Contains("entry.At.ToLocalTime().ToString(\"yyyy-MM-dd HH:mm\", CultureInfo.CurrentCulture)", internet);
        Assert.Contains("d.ToString(\"0.##\", CultureInfo.CurrentCulture)", internet);
        Assert.Contains("u.ToString(\"0.##\", CultureInfo.CurrentCulture)", internet);
        Assert.Contains("FormatMs(entry.IdlePingMs)", internet);
        Assert.Contains("(entry.SharedScore ?? entry.StabilityScore)?.ToString(CultureInfo.InvariantCulture)", internet);
    }

    private static string HeaderBlock(string panel, string name)
    {
        int at = panel.IndexOf("x:Name=\"" + name + "\"", StringComparison.Ordinal);
        Assert.True(at >= 0, name);
        int start = panel.LastIndexOf("<TextBlock", at, StringComparison.Ordinal);
        int end = panel.IndexOf("/>", at, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start);
        return panel[start..(end + 2)];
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
