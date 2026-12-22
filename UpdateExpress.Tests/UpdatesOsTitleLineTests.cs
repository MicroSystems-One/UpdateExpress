using System.IO;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class UpdatesOsTitleLineTests
{
    [Fact]
    public void Health_check_strip_is_removed_from_the_app()
    {
        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        string shell = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.Shell.cs"));

        Assert.DoesNotContain("Windows Update Status – Health Check", xaml);
        Assert.DoesNotContain("Windows Update-status – helsesjekk", xaml);
        Assert.Contains("x:Name=\"HealthSection\" Grid.Row=\"0\" Visibility=\"Collapsed\"", xaml);
        Assert.Contains("HealthSection.Visibility = Visibility.Collapsed;", shell);
        Assert.DoesNotContain("HealthSection.Visibility = updates ? Visibility.Visible : Visibility.Collapsed;", shell);
    }

    [Fact]
    public void Updates_title_row_shows_the_page_title_one_info_icon_and_the_live_os_caption()
    {
        string root = RepoRoot();
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));
        string code = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml.cs"));
        string shell = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.Shell.cs"));

        int title = xaml.IndexOf("x:Name=\"ShellPageTitle\"", StringComparison.Ordinal);
        int info = xaml.IndexOf("x:Name=\"ProductOverviewInfo\"", StringComparison.Ordinal);
        int line = xaml.IndexOf("x:Name=\"OperatingSystemTitleLine\"", StringComparison.Ordinal);
        int caption = xaml.IndexOf("x:Name=\"OperatingSystemCaption\"", StringComparison.Ordinal);
        int os = xaml.IndexOf("x:Name=\"OsVersionLabel\"", StringComparison.Ordinal);
        int subtitle = xaml.IndexOf("x:Name=\"ShellPageSubtitle\"", StringComparison.Ordinal);
        Assert.True(title >= 0 && info > title && line > info && caption > line && os > caption && subtitle > os);

        string titleRow = xaml.Substring(title, subtitle - title);
        Assert.Contains("x:Name=\"ProductOverviewInfo\"", titleRow);
        Assert.Contains("Your operating system: ", titleRow);
        Assert.DoesNotContain("x:Name=\"OsSupportIcon\"", titleRow);
        Assert.Equal(1, CountOccurrences(titleRow, "Assets/InfoIcon.png"));

        int support = titleRow.IndexOf("x:Name=\"OsSupportInfo\"", StringComparison.Ordinal);
        Assert.True(support > titleRow.IndexOf("x:Name=\"ProductOverviewInfo\"", StringComparison.Ordinal));
        string supportButton = titleRow.Substring(support);
        Assert.Contains("Click=\"OsSupportInfo_Click\"", supportButton);
        Assert.Contains("Focusable=\"True\"", supportButton);
        Assert.Contains("IsTabStop=\"True\"", supportButton);
        Assert.Contains("AutomationProperties.Name=\"Windows support details\"", supportButton);
        Assert.DoesNotContain("Assets/InfoIcon.png", supportButton);
        Assert.DoesNotContain("Visibility=\"Collapsed\"", supportButton);
        Assert.DoesNotContain("MouseLeftButtonUp=\"OsVersionLabel_Click\"", xaml);
        Assert.Contains("private void OsSupportInfo_Click(object sender, RoutedEventArgs e)", code);
        Assert.DoesNotContain("OsVersionLabel_Click", code);

        Assert.Contains("OsVersionLabel.Text = info.Name;", code);
        Assert.DoesNotContain("Windows 11 Pro 26H2", xaml);
        Assert.DoesNotContain("Windows 11 Pro 26H2", code);
        Assert.Contains("OperatingSystemTitleLine.Visibility = updatesPage ? Visibility.Visible : Visibility.Collapsed;", shell);
        Assert.Contains("OperatingSystemCaption.Text = Ui(UpdatesOsTitleLine.CaptionKey);", shell);
        Assert.Contains("Text=\"Search, install, and review Windows, driver, and application updates\"", xaml);
        Assert.Contains("AppSubtitle.Visibility = updatesPage || IsToolPage(_shellPage) || _shellPage == \"health\"", shell);
    }

    [Theory]
    [InlineData("no", "Oppdateringer", "Ditt operativsystem: ", "Windows 11 Pro 26H2",
        "Oppdateringer Ditt operativsystem: Windows 11 Pro 26H2")]
    [InlineData("en", "Updates", "Your operating system: ", "Windows 11 Pro 25H2",
        "Updates Your operating system: Windows 11 Pro 25H2")]
    public void Title_row_text_uses_the_live_os_name_in_both_languages(
        string language, string pageTitle, string caption, string osName, string expected)
    {
        Assert.Equal(caption, UpdatesOsTitleLine.Caption(language));
        Assert.Equal(expected, UpdatesOsTitleLine.Format(pageTitle, osName, language));
        Assert.Equal("Ditt operativsystem: ", UiStrings.Norwegian[UpdatesOsTitleLine.CaptionKey]);
        Assert.Equal("Oppdateringer", UiStrings.Norwegian["Updates"]);
        Assert.Equal("Søk, installer og se gjennom Windows-, driver- og programoppdateringer",
            UiStrings.Norwegian["Search, install, and review Windows, driver, and application updates"]);
    }

    private static int CountOccurrences(string text, string value)
    {
        int count = 0;
        int index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }
        return count;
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
