using System.IO;
using UpdateExpress.Services;
using Xunit;
using Snapshot = UpdateExpress.Services.PcHardwareReader.Snapshot;

namespace UpdateExpress.Tests;

public class YourComputerDashboardTests
{
    private const long Gb = 1L << 30;

    private static Snapshot Sample() => new()
    {
        MemoryInstalledBytes = 16 * Gb,
        MemoryVisibleBytes = 16 * Gb,
        MemoryUsedBytes = 9 * Gb + Gb / 2,
        CpuUsagePercent = 18,
        Drives = new[]
        {
            new PcHardwareReader.DriveUse("C:", 476 * Gb, 201 * Gb),
            new PcHardwareReader.DriveUse("D:", 931 * Gb, 100 * Gb)
        }
    };

    [Fact]
    public void Page_strings_exist_in_Norwegian_and_English()
    {
        Assert.Equal("Din datamaskin", UiStrings.Norwegian["Your computer"]);
        Assert.Equal("Your computer", AppLanguage.ForLanguage("Your computer", "en"));
        Assert.Equal("Enkel", UiStrings.Norwegian["Simple"]);
        Assert.Equal("Avansert", UiStrings.Norwegian["Advanced"]);
        Assert.Equal("Ledig lagring", UiStrings.Norwegian["Free storage"]);
        Assert.Equal("Åpne Harddisk status", UiStrings.Norwegian["Open Harddrive status"]);
        Assert.Equal("Siste målinger fra dette besøket", UiStrings.Norwegian["Latest readings this visit"]);
        Assert.Equal("Ikke kontrollert ennå", UiStrings.Norwegian["Not checked yet"]);
        Assert.Equal("Åpne Helsesjekk status", UiStrings.Norwegian["Open Health Check status"]);
        Assert.Equal("Ikke tilgjengelig", UiStrings.Norwegian["Not available"]);
        Assert.Equal("CPU-bruk", UiStrings.Norwegian["CPU usage"]);
        Assert.Equal("Minne", UiStrings.Norwegian["Memory"]);
        Assert.Equal("Totalscore", UiStrings.Norwegian["Overall score"]);
        Assert.Equal("Denne PCen", UiStrings.Norwegian["This PC"]);
    }

    [Fact]
    public void Formats_cpu_memory_and_free_space_from_a_snapshot()
    {
        var english = YourComputerPresentation.FromSnapshot(Sample(), norwegian: false, healthScore: 86);
        Assert.Equal("18 %", english.CpuValue);
        Assert.True(english.CpuAvailable);
        Assert.Equal(18, english.CpuPercent);
        Assert.Equal("9.5 GB used of 16 GB", english.MemoryValue);
        Assert.True(english.MemoryAvailable);
        Assert.Equal(0.59375, english.MemoryUsedRatio!.Value, 5);
        Assert.Equal("275 GB free on C:", english.StorageValue);
        Assert.True(english.StorageAvailable);
        Assert.Contains("CPU 18 %", english.StatusLine);
        Assert.Contains("Memory 9.5 GB used of 16 GB", english.StatusLine);
        Assert.Contains("275 GB free on C:", english.StatusLine);
        Assert.Equal("18 %", english.LatestCpu);
        Assert.Equal("9.5 GB used of 16 GB", english.LatestMemory);
        Assert.Equal("86", english.ScoreValue);
        Assert.True(english.ScoreAvailable);

        var norwegian = YourComputerPresentation.FromSnapshot(Sample(), norwegian: true, healthScore: null);
        Assert.Equal("18 %", norwegian.CpuValue);
        Assert.Equal("9,5 GB brukt av 16 GB", norwegian.MemoryValue);
        Assert.Equal("275 GB ledig på C:", norwegian.StorageValue);
        Assert.Contains("Minne 9,5 GB brukt av 16 GB", norwegian.StatusLine);
        Assert.Equal("Ikke kontrollert ennå", norwegian.ScoreValue);
        Assert.False(norwegian.ScoreAvailable);
        Assert.Contains("helsesjekken", norwegian.ScoreDetail);
    }

    [Fact]
    public void Missing_windows_values_are_unavailable_and_never_sample_numbers()
    {
        foreach (bool norwegian in new[] { false, true })
        {
            var dash = YourComputerPresentation.FromSnapshot(new Snapshot(), norwegian, healthScore: null);
            string none = norwegian ? "Ikke tilgjengelig" : "Not available";
            Assert.Equal(none, dash.StatusLine);
            Assert.Equal(none, dash.CpuValue);
            Assert.Equal(none, dash.MemoryValue);
            Assert.Equal(none, dash.StorageValue);
            Assert.Equal(none, dash.LatestCpu);
            Assert.Equal(none, dash.LatestMemory);
            Assert.False(dash.CpuAvailable);
            Assert.False(dash.MemoryAvailable);
            Assert.False(dash.StorageAvailable);
            Assert.Null(dash.CpuPercent);
            Assert.Null(dash.MemoryUsedRatio);
            Assert.Null(dash.StorageUsedRatio);
            Assert.DoesNotContain("18", dash.CpuValue);
            Assert.DoesNotContain("GB", dash.MemoryValue);
            Assert.DoesNotContain("GB", dash.StorageValue);
        }
    }

    [Fact]
    public void Dashboard_page_reads_live_hardware_and_stops_when_left()
    {
        string root = RepoRoot();
        string view = File.ReadAllText(Path.Combine(root, "UpdateExpress", "YourComputerView.cs"));
        string reader = File.ReadAllText(Path.Combine(root, "UpdateExpress", "Services", "PcHardwareReader.cs"));
        string shell = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.Shell.cs"));
        string xaml = File.ReadAllText(Path.Combine(root, "UpdateExpress", "MainWindow.xaml"));

        Assert.Contains("internal static Snapshot ReadLive()", reader);
        Assert.Contains("PcHardwareReader.ReadLive", view);
        Assert.Contains("StopLiveUpdates()", view);
        Assert.Contains("Unloaded += (_, _) => StopLiveUpdates();", view);
        Assert.Contains("_timer.Stop();", view);
        Assert.Contains("StartLiveTimer(generation);", view);
        Assert.Contains("if (!_live || _advanced || generation != _generation || !IsLoaded)", view);
        Assert.Contains("if (!IsLoaded || !_live || _advanced || _reading) return;", view);
        Assert.Contains("if (!IsLoaded || !_live || generation != _generation || _advanced) return;", view);
        Assert.Contains("ShowShellPage(\"yourcomputer\")", shell);
        Assert.Contains("_yourComputerView?.StopLiveUpdates();", shell);
        Assert.Contains("CreateThisPcView", shell);
        Assert.Contains("LatestHealthScore", shell);
        Assert.Contains("ShowShellPage(\"drives\")", shell);
        Assert.Contains("ShowShellPage(\"health\")", shell);
        Assert.Contains("x:Name=\"NavYourComputerButton\"", xaml);
        Assert.Contains("Click=\"NavYourComputer_Click\"", xaml);
        int homeChildren = xaml.IndexOf("x:Name=\"NavHomeGroupChildren\"", StringComparison.Ordinal);
        int yourComputer = xaml.IndexOf("x:Name=\"NavYourComputerButton\"", StringComparison.Ordinal);
        int thisPc = xaml.IndexOf("x:Name=\"NavThisPcButton\"", StringComparison.Ordinal);
        Assert.True(homeChildren >= 0 && yourComputer > homeChildren && thisPc > yourComputer);
        Assert.Contains("AutomationProperties.Name=\"Your computer\"", xaml);
        Assert.DoesNotContain("CCleaner", view);
        Assert.DoesNotContain("placeholder", view, StringComparison.OrdinalIgnoreCase);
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
