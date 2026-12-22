using System.IO;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class UpdateScanErrorCopyTests
{
    [Fact]
    public void Search_failure_dialog_uses_plain_retry_wording()
    {
        const string english = "The update search could not be completed. You can try again.";
        Assert.Equal(english, AppLanguage.ForLanguage(english, "en"));
        Assert.Equal(
            "Oppdateringssøket kunne ikke fullføres. Du kan prøve igjen.",
            AppLanguage.ForLanguage(english, "no"));
        Assert.Equal("Feil ved oppdateringssøk", AppLanguage.ForLanguage("Update scan error", "no"));
        Assert.DoesNotContain("COM object", english, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("class factory", english, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("COM object", AppLanguage.ForLanguage(english, "no"), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("class factory", AppLanguage.ForLanguage(english, "no"), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Search_failure_keeps_the_exception_in_the_activity_log()
    {
        string code = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "MainWindow.xaml.cs"));
        int scan = code.IndexOf("private async void Scan_Click(", StringComparison.Ordinal);
        int next = code.IndexOf("private async void WindowsUpdateFix_Click(", StringComparison.Ordinal);
        Assert.True(scan >= 0);
        Assert.True(next > scan);
        string method = code.Substring(scan, next - scan);
        Assert.Contains("ActivityLog.TryWrite(\"UpdateScan\", \"Failed\", new { Exception = ex.ToString() });", method);
        Assert.Contains(
            "UiPrompt.Show(this, \"The update search could not be completed. You can try again.\", \"Update scan error\", MessageBoxButton.OK, MessageBoxImage.Warning);",
            method);
        Assert.DoesNotContain(
            "UiPrompt.Show(this, ex.Message, \"Update scan error\"",
            method);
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
