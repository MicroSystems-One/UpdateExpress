using System.Runtime.InteropServices;
using UpdateExpress.Models;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class ServerUpdateRecoveryTests
{
    [Theory]
    [InlineData(true, 14393, 20348, "21H2", "Windows Server 2022, 21H2")]
    [InlineData(true, 14393, 19044, "21H2", "Windows Server, 21H2")]
    [InlineData(true, 17763, 26100, "24H2", "Windows Server 2025, 24H2")]
    [InlineData(false, 14393, 19045, "21H2", "Windows 10, 21H2")]
    [InlineData(false, 22631, 26100, "24H2", "Windows 11, 24H2")]
    public void FeatureUpdateTitle_NamesTheInstalledProduct(bool server, int currentBuild, int destBuild, string version, string expected)
    {
        string title = FeatureUpdateOfferReader.FeatureUpdateTitle(server, currentBuild, destBuild, version);
        Assert.Equal(expected, title);
        if (server)
            Assert.DoesNotContain("Windows 10", title, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ServerFeatureTitle_StaysAFeatureRowThatOpensWindowsUpdate()
    {
        var entry = new UpdateEntry
        {
            Title = FeatureUpdateOfferReader.FeatureUpdateTitle(true, 14393, 20348, "21H2"),
            Category = "Versjonsoppgradering",
            Status = "Open Windows Update to install",
            OpensWindowsUpdate = true,
            Source = FeatureUpdateOfferReader.Source
        };

        Assert.True(FeatureUpdateSelection.IsFeatureUpdateRow(entry));
        Assert.Equal("Windows Server 2022, 21H2", entry.Title);
    }

    [Fact]
    public void ReadHistoryRanges_SkipsOnlyTheRecordThatThrows()
    {
        var entries = new List<UpdateEntry>();
        int skipped = 0;
        string? code = null;

        WindowsUpdateReader.ReadHistoryRanges(0, 4, (start, count) =>
        {
            if (count > 1 || start == 2)
                throw new COMException("history", unchecked((int)0x80240FFF));
            return new[] { new UpdateEntry { Title = "row " + start, KB = "KB" + start } };
        }, entries, ref skipped, ref code);

        Assert.Equal(3, entries.Count);
        Assert.Equal(1, skipped);
        Assert.Equal("0x80240FFF", code);
        Assert.DoesNotContain(entries, entry => entry.Title == "row 2");
    }

    [Fact]
    public void ReadHistoryRanges_AllUnreadable_ReportsEverySkip()
    {
        var entries = new List<UpdateEntry>();
        int skipped = 0;
        string? code = null;

        WindowsUpdateReader.ReadHistoryRanges(0, 3, (_, _) =>
            throw new COMException("history", unchecked((int)0x80240FFF)),
            entries, ref skipped, ref code);

        Assert.Empty(entries);
        Assert.Equal(3, skipped);
        Assert.Equal("0x80240FFF", code);
        Assert.Contains("0x80240FFF", WindowsUpdateReader.HistoryUnavailableMessage(code));
    }

    [Fact]
    public void DownloadFailureMessage_Http403SaysTheInstallerWillNotStart()
    {
        string message = WindowsUpdateReader.DownloadFailureMessage(
            4,
            unchecked((int)0x80240022),
            new[] { unchecked((int)0x80244018) });

        Assert.Contains("HTTP 403", message, StringComparison.Ordinal);
        Assert.Contains("0x80244018", message, StringComparison.Ordinal);
        Assert.Contains("installasjonsprogrammet blir ikke startet", message, StringComparison.Ordinal);
        Assert.Contains("0x80240022", message, StringComparison.Ordinal);

        var info = WindowsUpdateErrorCatalog.Lookup("0x80244018");
        Assert.True(info.IsKnown);
        Assert.Contains("403", info.Summary, StringComparison.Ordinal);
        Assert.Null(info.RecommendedFix);
    }

    [Fact]
    public void DownloadFailureMessage_OtherFailureKeepsTheItemCode()
    {
        string message = WindowsUpdateReader.DownloadFailureMessage(
            4,
            unchecked((int)0x80240022),
            new[] { unchecked((int)0x80070020) });

        Assert.DoesNotContain("HTTP 403", message, StringComparison.Ordinal);
        Assert.Contains("0x80070020", message, StringComparison.Ordinal);
    }
}
