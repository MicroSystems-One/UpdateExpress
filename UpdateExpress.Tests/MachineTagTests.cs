using System.IO;
using UpdateExpress.Models;
using UpdateExpress.Services;
using UpdateExpress.Services.Health;
using Xunit;

namespace UpdateExpress.Tests;

public class MachineTagTests
{
    [Fact]
    public void Empty_stays_empty_and_long_values_are_capped_at_20()
    {
        Assert.Equal("", MachineTag.Normalize(null));
        Assert.Equal("", MachineTag.Normalize("   "));
        Assert.Equal("Kari", MachineTag.Normalize("  Kari  "));
        Assert.Equal("Resepsjon 2. etg", MachineTag.Normalize("Resepsjon 2. etg"));
        Assert.Equal(20, MachineTag.MaxLength);
        Assert.Equal("12345678901234567890", MachineTag.Normalize("12345678901234567890XYZ"));
        Assert.Equal("—", MachineTag.Display(""));
        Assert.Equal("Kontor", MachineTag.Display("Kontor"));
        Assert.Equal("Merknad", UiStrings.Norwegian["Tags"]);
        Assert.Equal("Tags", AppLanguage.ForLanguage("Tags", "en"));
        Assert.Equal(
            "Navn på personen som bruker maskinen, eller stedet der maskinen står. Valgfritt, maks 20 tegn.",
            UiStrings.Norwegian["Name of the person who uses the machine, or the place where the machine stands. Optional, max 20 characters."]);
    }

    [Fact]
    public void Health_page_shows_tags_directly_above_device_name_in_both_languages()
    {
        var withoutTag = HealthStatusAssessor.Build(HealthyInputs());
        var report = HealthStatusAssessor.Build(HealthyInputs() with { MachineTag = "Møterom A" });
        var norwegian = HealthScreenPresentation.Build(report.Assessment!, "no");
        var english = HealthScreenPresentation.Build(report.Assessment!, "en");

        Assert.Equal("Møterom A", report.Assessment!.Identity.MachineTag);
        Assert.Equal(withoutTag.Assessment!.Score.SystemHealthScore, report.Assessment.Score.SystemHealthScore);
        Assert.Equal(withoutTag.Assessment.Score.CoveragePercent, report.Assessment.Score.CoveragePercent);

        var noFields = norwegian.SystemSections[0].Fields;
        Assert.Equal("Merknad", noFields[0].Label);
        Assert.Equal("Møterom A", noFields[0].Value);
        Assert.Equal("Enhetsnavn", noFields[1].Label);

        var enFields = english.SystemSections[0].Fields;
        Assert.Equal("Tags", enFields[0].Label);
        Assert.Equal("Møterom A", enFields[0].Value);
        Assert.Equal("Device name", enFields[1].Label);
    }

    [Fact]
    public void Empty_tag_still_shows_the_label_with_the_same_dash_as_other_identity_fields()
    {
        var report = HealthStatusAssessor.Build(HealthyInputs() with { MachineTag = "", DeviceName = "" });
        var fields = HealthScreenPresentation.Build(report.Assessment!, "en").SystemSections[0].Fields;
        Assert.Equal("Tags", fields[0].Label);
        Assert.Equal("—", fields[0].Value);
        Assert.Equal("Device name", fields[1].Label);
        Assert.Equal("—", fields[1].Value);
    }

    [Fact]
    public void Anonymized_report_hides_the_machine_tag()
    {
        var report = HealthStatusAssessor.Build(HealthyInputs() with { MachineTag = "SECRET-TAG", DeviceName = "SECRET-PC" });
        var redacted = HealthReportPrivacy.Apply(report.Assessment!, new HealthReportOptions { IncludeIdentifyingInformation = false });
        Assert.Equal("—", redacted.Identity.MachineTag);
        Assert.Equal("—", redacted.Identity.DeviceName);
    }

    [Fact]
    public void Installer_first_run_and_settings_collect_the_tag_with_a_20_character_limit()
    {
        string root = RepoRoot();
        string installer = File.ReadAllText(Path.Combine(root, "UpdateExpress", "InstallationOptionsWindow.cs"));
        string wizard = File.ReadAllText(Path.Combine(root, "UpdateExpress", "SetupWizardWindow.cs"));
        string settings = File.ReadAllText(Path.Combine(root, "UpdateExpress", "SettingsView.cs"));
        string pdf = File.ReadAllText(Path.Combine(root, "UpdateExpress", "Services", "HealthStatusPdfReport.cs"));
        string presentation = File.ReadAllText(Path.Combine(root, "UpdateExpress", "Services", "Health", "HealthScreenPresentation.cs"));

        Assert.Contains("MaxLength = MachineTag.MaxLength", installer);
        Assert.Contains("Section(\"Tags\")", installer);
        Assert.Contains("HorizontalAlignment = System.Windows.HorizontalAlignment.Left", installer);
        Assert.Contains("MaxLength = MachineTag.MaxLength", wizard);
        Assert.Contains("W(\"Tags\")", wizard);
        Assert.Contains("MaxLength = MachineTag.MaxLength", settings);
        Assert.Contains("ForLanguage(\"Tags\"", settings);
        Assert.Contains("HorizontalAlignment = System.Windows.HorizontalAlignment.Left", settings);
        Assert.Contains("Name = \"SettingsMachineTag\"", settings);
        Assert.Contains("Name of the person who uses the machine, or the place where the machine stands. Optional, max 20 characters.", settings);
        Assert.Contains("_machineTag.LostFocus += (_, _) => Apply(save: true);", settings);
        Assert.Contains("_saveTag.Click += (_, _) => Apply(save: true);", settings);
        Assert.Contains("ForLanguage(\"Save\"", settings);
        Assert.Equal("Lagre", UiStrings.Norwegian["Save"]);
        Assert.Equal("Save", AppLanguage.ForLanguage("Save", "en"));
        Assert.Contains("Field(\"Tags\", snapshot.Identity.MachineTag)", presentation);
        Assert.Contains("Row(\"Tags\", snapshot.Identity.MachineTag)", pdf);
        Assert.Contains("Line(\"Tags\", snapshot.Identity.MachineTag)", pdf);
        int tags = presentation.IndexOf("Field(\"Tags\"", StringComparison.Ordinal);
        int device = presentation.IndexOf("Field(\"Device name\"", StringComparison.Ordinal);
        Assert.True(tags >= 0 && device > tags);
    }

    [Fact]
    public void Standard_and_extended_pdfs_still_write_with_a_tag()
    {
        var report = HealthStatusAssessor.Build(HealthyInputs() with { MachineTag = "Lager 3" });
        string dir = Path.Combine(Path.GetTempPath(), "ue-machine-tag-pdf");
        Directory.CreateDirectory(dir);
        string standard = Path.Combine(dir, "standard.pdf");
        string extended = Path.Combine(dir, "extended.pdf");
        HealthStatusPdfReport.Write(standard, report, "no", new HealthReportOptions { Kind = HealthReportKind.Standard });
        HealthStatusPdfReport.Write(extended, report, "en", new HealthReportOptions { Kind = HealthReportKind.Extended });
        Assert.True(new FileInfo(standard).Length > 1000);
        Assert.True(new FileInfo(extended).Length > 1000);
        Assert.Equal(1, CountPages(standard));
        Assert.True(CountPages(extended) >= 2);
    }

    private static int CountPages(string path)
    {
        string text = File.ReadAllText(path);
        int count = 0;
        int index = 0;
        while ((index = text.IndexOf("/Type /Page ", index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += 10;
        }
        return count;
    }

    private static HealthStatusInputs HealthyInputs() =>
        new(
            DeviceName: "PC",
            LocalIp: "10.0.0.2",
            WanIp: "203.0.113.1",
            Defender: new DefenderState("green", "Updated", "ok", DateTime.Now, DateTime.Now, "1.2.3"),
            FirewallProfiles: new Dictionary<string, bool?> { ["Domain"] = true, ["Private"] = true, ["Public"] = true },
            PendingUpdates: Array.Empty<UpdateEntry>(),
            ApplicationUpdateCount: 0,
            Drives: new[]
            {
                new DriveHealthInfo { DiskNumber = 0, Model = "Disk0", Level = DriveHealthLevel.Good, HealthStatus = "Healthy", SmartStatusAvailable = true }
            },
            InternetOk: true,
            InternetDetail: "ok",
            OsSupport: new WindowsSupportReader.Result("Windows 11", "24H2", "supported", "ok"),
            Windows11: null,
            WindowsInventoryKnown: true,
            ApplicationInventoryKnown: true);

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
