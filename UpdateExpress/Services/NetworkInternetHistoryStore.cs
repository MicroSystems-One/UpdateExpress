using System.IO;
using System.Text.Json;

namespace UpdateExpress.Services;

/// <summary>One finished Internet test measurement kept for before/after comparison.</summary>
internal sealed class NetworkInternetHistoryEntry
{
    public DateTimeOffset At { get; set; }
    public double? DownloadMbps { get; set; }
    public double? UploadMbps { get; set; }
    public double? IdlePingMs { get; set; }
    public double? DownloadLatencyMs { get; set; }
    public double? UploadLatencyMs { get; set; }
    public double? JitterMs { get; set; }
    public double? LossPercent { get; set; }
    public int? StabilityScore { get; set; }
    public string? WanIp { get; set; }
    public string? Isp { get; set; }
    public int? EmployeeCount { get; set; }
    public int? SharedScore { get; set; }
}

/// <summary>
/// Persists the last 10 Internet test results under LocalAppData so the Internet test
/// window (and Helsesjekk page 3) can compare before/after an upgrade.
/// </summary>
internal static class NetworkInternetHistoryStore
{
    internal const int MaxEntries = 10;

    private static readonly object Gate = new();
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    /// <summary>Override path for unit tests. Null uses the default LocalAppData file.</summary>
    internal static string? PathOverride { get; set; }

    private static string FilePath =>
        PathOverride
        ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MicroSystems",
            "Update Express",
            "internet-test-history.json");

    internal static IReadOnlyList<NetworkInternetHistoryEntry> List()
    {
        lock (Gate)
            return LoadUnlocked().Entries.ToList();
    }

    /// <summary>
    /// Prepends a successful measurement and keeps only the newest <see cref="MaxEntries"/>.
    /// Returns the retained list (newest first). Disk writes are best-effort: a full disk or
    /// read-only path must not throw to callers that already have a successful measurement.
    /// </summary>
    internal static IReadOnlyList<NetworkInternetHistoryEntry> Remember(
        NetworkInternetResult result,
        string? wanIp = null,
        string? isp = null,
        int? employeeCount = null,
        int? sharedScore = null,
        DateTimeOffset? at = null)
    {
        if (result is null || !result.Succeeded)
            return List();

        var entry = FromResult(result, wanIp, isp, employeeCount, sharedScore, at ?? DateTimeOffset.Now);
        lock (Gate)
        {
            var state = LoadUnlocked();
            state.Entries.Insert(0, entry);
            state.Entries = Trim(state.Entries);
            SaveUnlocked(state);
            return state.Entries.ToList();
        }
    }

    internal static NetworkInternetHistoryEntry FromResult(
        NetworkInternetResult result,
        string? wanIp = null,
        string? isp = null,
        int? employeeCount = null,
        int? sharedScore = null,
        DateTimeOffset? at = null)
    {
        var metrics = result.Stability.Metrics;
        return new NetworkInternetHistoryEntry
        {
            At = at ?? DateTimeOffset.Now,
            DownloadMbps = result.Speed.DownloadMbps,
            UploadMbps = result.Speed.UploadMbps,
            IdlePingMs = result.Speed.IdlePingMs,
            DownloadLatencyMs = result.Speed.DownloadLatencyMs,
            UploadLatencyMs = result.Speed.UploadLatencyMs,
            JitterMs = metrics?.JitterMs,
            LossPercent = metrics?.LossPercent,
            StabilityScore = metrics?.OverallScore ?? metrics?.Score,
            WanIp = string.IsNullOrWhiteSpace(wanIp) ? null : wanIp.Trim(),
            Isp = string.IsNullOrWhiteSpace(isp) ? null : isp.Trim(),
            EmployeeCount = employeeCount,
            SharedScore = sharedScore
        };
    }

    /// <summary>Newest-first retention used by tests and Remember.</summary>
    internal static List<NetworkInternetHistoryEntry> Trim(IEnumerable<NetworkInternetHistoryEntry> entries) =>
        entries
            .OrderByDescending(e => e.At)
            .Take(MaxEntries)
            .ToList();

    internal static void Clear()
    {
        lock (Gate)
        {
            try
            {
                if (File.Exists(FilePath))
                    File.Delete(FilePath);
            }
            catch
            {
                SaveUnlocked(new HistoryState());
            }
        }
    }

    private static HistoryState LoadUnlocked()
    {
        try
        {
            if (!File.Exists(FilePath)) return new HistoryState();
            var state = JsonSerializer.Deserialize<HistoryState>(File.ReadAllText(FilePath), JsonOptions)
                        ?? new HistoryState();
            state.Entries ??= new List<NetworkInternetHistoryEntry>();
            state.Entries = Trim(state.Entries);
            return state;
        }
        catch
        {
            return new HistoryState();
        }
    }

    /// <summary>
    /// Best-effort write. Failures are swallowed so Remember/Clear never surface disk errors
    /// to the Internet test window or Helsesjekk report after a successful measurement.
    /// </summary>
    private static void SaveUnlocked(HistoryState state)
    {
        try
        {
            string? dir = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(state, JsonOptions));
        }
        catch
        {
            // Optional persistence only.
        }
    }

    private sealed class HistoryState
    {
        public List<NetworkInternetHistoryEntry> Entries { get; set; } = new();
    }
}
