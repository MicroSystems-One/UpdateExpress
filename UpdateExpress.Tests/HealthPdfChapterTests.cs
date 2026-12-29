using System.IO;
using UpdateExpress.Models;
using UpdateExpress.Services;
using UpdateExpress.Services.Health;
using UpdateExpress.Services.Pdf;
using UpdateExpress.Services.Security.Providers;
using Xunit;

namespace UpdateExpress.Tests;

public class HealthPdfChapterTests
{
    [Fact]
    public void Sentence_split_keeps_the_closing_summary_sentence_together()
    {
        var sentences = PdfSentenceLayout.Split(
            "Samlet status: Kontroll ikke fullført. Hva du kan gjøre nå: Søk etter Windows-oppdateringer på Oppdateringer-siden.");
        Assert.Equal(2, sentences.Count);
        Assert.Equal("Samlet status: Kontroll ikke fullført.", sentences[0]);
        Assert.Equal("Hva du kan gjøre nå: Søk etter Windows-oppdateringer på Oppdateringer-siden.", sentences[1]);
        Assert.DoesNotContain(sentences, s => s == "Søk etter");
    }

    [Fact]
    public void Pdf_generator_keeps_chapters_together_and_repeats_the_title()
    {
        string pdf = File.ReadAllText(Path.Combine(RepoRoot(), "UpdateExpress", "Services", "HealthStatusPdfReport.cs"));
        Assert.Contains("KeepTogether", pdf);
        Assert.Contains("BeginChapter", pdf);
        Assert.Contains("ChapterTitle", pdf);
        Assert.Contains("PdfSentenceLayout.Split", pdf);
        Assert.Contains("DrawSentences", pdf);
        Assert.Contains("screen.DetailChecksHeading", pdf);
        Assert.Contains("internet.Heading", pdf);
        Assert.Contains("screen.BriefHeading", pdf);
        Assert.Contains("MeasureCheckChapter", pdf);
        Assert.Contains("MeasureInternetChapter", pdf);
        Assert.Contains("FieldHeight(field)", pdf);
        Assert.Contains("field.ShowBar ? 14 : 0", pdf);
        Assert.DoesNotContain("section.Fields.Count * 14", pdf);
        Assert.DoesNotContain("DrawHealthQr", pdf);
    }

    [Fact]
    public void Norwegian_report_docs_keep_pdf_chapters_together()
    {
        string docs = File.ReadAllText(Path.Combine(RepoRoot(), "docs", "HealthReport-2.0.md"));
        Assert.Contains("repeats the chapter title", docs);
        Assert.Contains("One sentence is not split across pages", docs);
        Assert.Contains("The PDF does not print a QR code", docs);
    }

    [Fact]
    public void Standard_pdf_stays_one_page_and_extended_pdf_still_writes()
    {
        var report = HealthStatusAssessor.Build(HealthyInputs(includeInternet: true, internet: FastInternet()) with
        {
            DeviceName = "WIN11PRO-01"
        });
        string dir = Path.Combine(Path.GetTempPath(), "ue-health-pdf-chapters");
        Directory.CreateDirectory(dir);
        string standard = Path.Combine(dir, "standard.pdf");
        string extended = Path.Combine(dir, "extended.pdf");
        HealthStatusPdfReport.Write(standard, report, "no", new HealthReportOptions
        {
            Kind = HealthReportKind.Standard,
            IncludeInternetTest = true
        });
        HealthStatusPdfReport.Write(extended, report, "no", new HealthReportOptions
        {
            Kind = HealthReportKind.Extended,
            IncludeInternetTest = true
        });
        Assert.True(new FileInfo(standard).Length > 1000);
        Assert.True(new FileInfo(extended).Length > 1000);
        Assert.Equal(1, CountPages(standard));
        Assert.True(CountPages(extended) >= 2);
        Assert.DoesNotContain("UEHR1:", File.ReadAllText(standard));
        Assert.DoesNotContain("UEID1:", File.ReadAllText(extended));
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

    private static HealthStatusInputs HealthyInputs(
        bool includeInternet = false,
        NetworkInternetResult? internet = null) =>
        new(
            DeviceName: "PC",
            LocalIp: "10.0.0.2",
            WanIp: "203.0.113.1",
            Defender: new DefenderState("green", "Updated", "ok", DateTime.Now, DateTime.Now, "1.2.3"),
            FirewallProfiles: new Dictionary<string, bool?> { ["Domain"] = true, ["Private"] = true, ["Public"] = true },
            PendingUpdates: Array.Empty<UpdateExpress.Models.UpdateEntry>(),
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
            ApplicationInventoryKnown: true,
            InternetTestResult: internet,
            InternetEmployeeCount: 1,
            IncludeInternetTest: includeInternet);

    private static NetworkInternetResult FastInternet()
    {
        var samples = new[]
        {
            new NetworkStabilitySample(NetworkStabilityPhase.IdlePing, true, 12),
            new NetworkStabilitySample(NetworkStabilityPhase.DownloadLoad, true, 18),
            new NetworkStabilitySample(NetworkStabilityPhase.UploadLoad, true, 16)
        };
        return NetworkInternetTest.Compose(samples, 200, 80, 1000, 1000);
    }
}
