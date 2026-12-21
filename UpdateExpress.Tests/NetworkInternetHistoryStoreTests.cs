using System.IO;
using UpdateExpress.Services;
using Xunit;

namespace UpdateExpress.Tests;

public class NetworkInternetHistoryStoreTests : IDisposable
{
    private readonly string _tempFile;

    public NetworkInternetHistoryStoreTests()
    {
        _tempFile = Path.Combine(Path.GetTempPath(), "ue-inet-history-" + Guid.NewGuid().ToString("N") + ".json");
        NetworkInternetHistoryStore.PathOverride = _tempFile;
        NetworkInternetHistoryStore.Clear();
    }

    public void Dispose()
    {
        NetworkInternetHistoryStore.Clear();
        NetworkInternetHistoryStore.PathOverride = null;
        try { if (File.Exists(_tempFile)) File.Delete(_tempFile); } catch { /* ignore */ }
    }

    [Fact]
    public void Remember_keeps_only_last_10_newest_first()
    {
        for (int i = 0; i < 12; i++)
        {
            var result = SampleResult(50 + i);
            NetworkInternetHistoryStore.Remember(
                result,
                at: DateTimeOffset.UnixEpoch.AddMinutes(i));
        }

        var list = NetworkInternetHistoryStore.List();
        Assert.Equal(NetworkInternetHistoryStore.MaxEntries, list.Count);
        Assert.Equal(10, NetworkInternetHistoryStore.MaxEntries);
        Assert.Equal(61, list[0].DownloadMbps); // newest (i=11 → 50+11)
        Assert.Equal(52, list[^1].DownloadMbps); // oldest retained (i=2 → 50+2)
        Assert.True(list[0].At > list[^1].At);
    }

    [Fact]
    public void Trim_drops_older_entries_beyond_max()
    {
        var entries = Enumerable.Range(0, 15)
            .Select(i => new NetworkInternetHistoryEntry
            {
                At = DateTimeOffset.UnixEpoch.AddHours(i),
                DownloadMbps = i
            });

        var trimmed = NetworkInternetHistoryStore.Trim(entries);
        Assert.Equal(10, trimmed.Count);
        Assert.Equal(14, trimmed[0].DownloadMbps);
        Assert.Equal(5, trimmed[^1].DownloadMbps);
    }

    [Fact]
    public void Failed_result_is_not_persisted()
    {
        NetworkInternetHistoryStore.Remember(new NetworkInternetResult { Error = "Cancelled" });
        Assert.Empty(NetworkInternetHistoryStore.List());
    }

    [Fact]
    public void Remember_survives_write_failure_and_returns_in_memory_list()
    {
        // Parent path component is a file, so CreateDirectory/WriteAllText cannot succeed.
        string blocker = Path.Combine(Path.GetTempPath(), "ue-inet-block-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(blocker, "x");
        NetworkInternetHistoryStore.PathOverride = Path.Combine(blocker, "nested", "history.json");

        var list = NetworkInternetHistoryStore.Remember(SampleResult(42.5));

        Assert.Single(list);
        Assert.Equal(42.5, list[0].DownloadMbps);
        try { File.Delete(blocker); } catch { /* ignore */ }
    }

    [Fact]
    public void FromResult_copies_speed_and_stability_fields()
    {
        var result = SampleResult(91.28);
        var entry = NetworkInternetHistoryStore.FromResult(result, wanIp: "1.2.3.4", isp: "Lyse", employeeCount: 3, sharedScore: 72);
        Assert.Equal(91.28, entry.DownloadMbps);
        Assert.Equal("1.2.3.4", entry.WanIp);
        Assert.Equal("Lyse", entry.Isp);
        Assert.Equal(3, entry.EmployeeCount);
        Assert.Equal(72, entry.SharedScore);
    }

    private static NetworkInternetResult SampleResult(double downloadMbps)
    {
        var samples = new[]
        {
            new NetworkStabilitySample(NetworkStabilityPhase.IdlePing, true, 5),
            new NetworkStabilitySample(NetworkStabilityPhase.IdlePing, true, 6),
            new NetworkStabilitySample(NetworkStabilityPhase.DownloadLoad, true, 30),
            new NetworkStabilitySample(NetworkStabilityPhase.UploadLoad, true, 28)
        };
        return NetworkInternetTest.Compose(samples, downloadMbps, downloadMbps * 0.8, 1000, 800);
    }
}
