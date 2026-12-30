using System.IO;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class SetupWizardChromeTests
{
    [Fact]
    public void Setup_wizard_keeps_every_choice_and_uses_the_blue_installer_layout()
    {
        string root = RepoRoot();
        string wizard = File.ReadAllText(Path.Combine(root, "UpdateExpress", "SetupWizardWindow.cs"));

        Assert.Contains("W(\"Welcome to Update Express\")", wizard);
        Assert.Contains("W(\"Choose your language\")", wizard);
        Assert.Contains("W(\"Get started\")", wizard);
        Assert.Contains("W(\"You're all set\")", wizard);
        Assert.Contains("LanguageChip(\"English\"", wizard);
        Assert.Contains("LanguageChip(\"Norsk\"", wizard);
        Assert.Contains("ProfileRadio(\"private\"", wizard);
        Assert.Contains("ProfileRadio(\"business\"", wizard);
        Assert.Contains("ProfileRadio(\"both\"", wizard);
        Assert.Contains("ProfileRadio(MaintenanceSetup.ServerProfile, \"Server\"", wizard);
        Assert.Contains("W(\"Tags\")", wizard);
        Assert.Contains("MaxLength = MachineTag.MaxLength", wizard);
        Assert.Contains("_activeStartClock", wizard);
        Assert.Contains("_installTimeClock", wizard);
        Assert.Contains("RebootRadio(\"confirm\"", wizard);
        Assert.Contains("RebootRadio(\"outsideActiveHours\"", wizard);
        Assert.Contains("RebootRadio(\"off\"", wizard);
        Assert.Contains("Drivers automatic (ask before install; firmware manual)", wizard);
        Assert.Contains("Applications automatic (WinGet, ask before install)", wizard);
        Assert.Contains("W(\"Skip\")", wizard);
        Assert.Contains("Color.FromRgb(0, 95, 184)", wizard);
        Assert.Contains("RoundedWindowChrome.Apply(this)", wizard);
        Assert.Contains("RefreshProgress()", wizard);
        Assert.DoesNotContain("Smart Cleaning", wizard);
        Assert.DoesNotContain("Faster Boot", wizard);
        Assert.DoesNotContain("junk files", wizard);
        Assert.DoesNotContain("Start Updating", wizard);

        Assert.Equal("Velkommen til Update Express", UiStrings.Norwegian["Welcome to Update Express"]);
        Assert.Equal("Kom i gang", UiStrings.Norwegian["Get started"]);
        Assert.Equal("Fortsett", UiStrings.Norwegian["Continue"]);
        Assert.Equal("Velg språk", UiStrings.Norwegian["Choose your language"]);
        Assert.Equal("Du er klar", UiStrings.Norwegian["You're all set"]);
    }

    private static string RepoRoot()
    {
        foreach (string start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "UpdateExpress", "MainWindow.xaml")))
                    return dir.FullName;
                dir = dir.Parent;
            }
        }
        throw new DirectoryNotFoundException("UpdateExpress repo root");
    }
}
