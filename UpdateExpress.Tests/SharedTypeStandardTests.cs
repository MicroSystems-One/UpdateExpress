using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace UpdateExpress.Tests;

public class SharedTypeStandardTests
{
    private static readonly HashSet<int> AllowedSizes = [12, 14, 16, 18, 22];
    private static readonly Regex Size = new(@"FontSize\s*=\s*""?(?<n>\d+)""?", RegexOptions.Compiled);
    private static readonly string[] ForbiddenWeights = ["FontWeight=\"Medium\"", "FontWeight=\"Bold\"", "FontWeights.Medium"];

    [Fact]
    public void On_screen_sources_use_only_the_shared_sizes_and_weights()
    {
        string root = Path.Combine(RepoRoot(), "UpdateExpress");
        foreach (string file in Directory.GetFiles(root, "*.*", SearchOption.AllDirectories))
        {
            if (!file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) &&
                !file.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase))
                continue;
            string name = Path.GetFileName(file);
            if (name is "HealthStatusPdfReport.cs" or "HistoryPdfReport.cs")
                continue;

            string text = File.ReadAllText(file);
            bool print = name == "MainWindow.HealthStatus.cs";
            int lineNo = 0;
            foreach (string line in text.Split('\n'))
            {
                lineNo++;
                if (line.Contains("Segoe MDL2 Assets", StringComparison.Ordinal))
                    continue;
                if (print && (line.Contains("FontSize = size", StringComparison.Ordinal) || line.Contains("Heading(", StringComparison.Ordinal)))
                    continue;
                Match match = Size.Match(line);
                if (match.Success)
                {
                    int size = int.Parse(match.Groups["n"].Value);
                    Assert.True(AllowedSizes.Contains(size), $"{name}:{lineNo} uses size {size}");
                }
                foreach (string weight in ForbiddenWeights)
                    Assert.DoesNotContain(weight, line);
            }

            if (name != "MainWindow.xaml.cs")
                Assert.DoesNotContain("FontWeights.Bold", text);
        }

        string blink = File.ReadAllText(Path.Combine(root, "MainWindow.xaml.cs"));
        Assert.Contains("FontWeights.Bold : FontWeights.SemiBold", blink);
        string report = File.ReadAllText(Path.Combine(root, "HealthReportDialog.xaml"));
        Assert.DoesNotContain("Height=\"30\"", report);
        Assert.Contains("Height=\"27\"", report);
    }

    [Fact]
    public void Shared_tokens_name_the_on_screen_family_and_status_colors()
    {
        Assert.Equal("Segoe UI Variable Text, Segoe UI", ShellChrome.BodyFont.Source);
        Assert.Equal(12, ShellChrome.CaptionSize);
        Assert.Equal(14, ShellChrome.BodySize);
        Assert.Equal(16, ShellChrome.TitleSize);
        Assert.Equal(18, ShellChrome.SectionSize);
        Assert.Equal(22, ShellChrome.ScoreSize);
        Assert.Equal(27, ShellChrome.ActionButtonHeight);
        Assert.Equal("#107C41", ShellChrome.SuccessHex);
        Assert.Equal("#CA5010", ShellChrome.WarningHex);
        Assert.Equal("#C42B1C", ShellChrome.ErrorHex);
        Assert.Equal("#8A8A8A", ShellChrome.UnknownHex);
        Assert.Equal("#6A1B9A", PriorityGradePurple());
        Assert.Equal("#6D4C41", UpdateExpress.Models.PriorityGrade.ColorUnknown);
    }

    private static string PriorityGradePurple() => UpdateExpress.Models.PriorityGrade.ColorOptional;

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
