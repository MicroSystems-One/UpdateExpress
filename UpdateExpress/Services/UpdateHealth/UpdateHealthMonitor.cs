using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;

namespace UpdateExpress.Services.UpdateHealth;

/// <summary>
/// Background advisory refresh. The user interface reads <see cref="Latest"/> and does not wait on the network.
/// </summary>
internal static class UpdateHealthMonitor
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private static readonly object Gate = new();
    private static int _failures;
    private static DateTimeOffset _nextAttempt = DateTimeOffset.MinValue;
    private static StoredHealth _stored = new();

    internal static UpdateHealthReport Latest { get; private set; } = UpdateHealthReport.Unavailable("Microsoft advisory data has not been checked yet.");
    internal static event Action? Changed;

    internal static string DirectoryPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MicroSystems", "Update Express");

    internal static void LoadCached()
    {
        try
        {
            string path = Path.Combine(DirectoryPath, "uhp-cache.json");
            if (!File.Exists(path)) return;
            var stored = JsonSerializer.Deserialize<StoredHealth>(File.ReadAllText(path), Json);
            if (stored is null) return;
            lock (Gate) _stored = stored;
            DiscardCachedIssueListWithoutSource();
            Publish(_stored, DateTimeOffset.Now);
        }
        catch (Exception ex)
        {
            UpdateHealthAuditLogger.Write("Cache", "Unreadable", ex.Message);
        }
    }

    internal static async Task RefreshAsync(IReadOnlyList<string> availableKbs, IReadOnlyList<string> hardwareTokens, bool force, CancellationToken cancellationToken)
    {
        EnsureLoaded();
        if (!MonitoringEnabled) return;
        var now = DateTimeOffset.Now;
        if (!force && now < _nextAttempt) return;
        _nextAttempt = now.AddMinutes(IntervalMinutes);

        var release = await new MicrosoftReleaseHealthProvider().FetchAsync(cancellationToken).ConfigureAwait(false);
        var graph = await FetchGraphAsync(cancellationToken).ConfigureAwait(false);
        var local = ReadLocalFile();
        var advisories = graph.Advisories.Concat(local.Advisories).Select(AdvisoryContentGuard.Sanitize).ToList();
        bool issueList = graph.IssueListRetrieved || local.Retrieved;
        if (!issueList) _failures = Math.Min(_failures + 1, 6);
        else _failures = 0;
        if (_failures > 0)
            _nextAttempt = DateTimeOffset.Now.Add(TimeSpan.FromMinutes(Math.Min(360, Math.Pow(2, _failures))));

        var inventory = InstalledUpdateInventoryService.Read(availableKbs, hardwareTokens);
        var source = new AdvisorySourceState
        {
            AnySourceReachable = release.Reachable || graph.Reachable,
            IssueListRetrieved = issueList,
            RetrievedAt = issueList ? DateTimeOffset.Now : _stored.RetrievedAt,
            Detail = string.Join(" ", new[] { release.Detail, graph.Detail }.Where(line => !string.IsNullOrWhiteSpace(line))),
            Sources = new[] { release.SourceName, graph.SourceName }
        };
        RememberFirstSeen(advisories, DateTimeOffset.Now);
        lock (Gate)
        {
            _stored.RetrievedAt = source.RetrievedAt;
            _stored.IssueListRetrieved = issueList;
            _stored.Advisories = advisories;
            _stored.Detail = source.Detail;
            _stored.ReleaseReachable = release.Reachable;
        }
        Save();
        var report = Publish(_stored, DateTimeOffset.Now, inventory);
        var notices = UpdateHealthNotificationService.Plan(report, _stored.Notified.ToHashSet(StringComparer.Ordinal), _stored.Snooze, DateTimeOffset.Now);
        if (notices.Count > 0)
        {
            lock (Gate)
            {
                foreach (var notice in notices)
                {
                    _stored.Notified.Add(notice.Key);
                    _stored.PendingNotices.Add(notice);
                }
            }
            Save();
            UpdateHealthAuditLogger.Write("Notify", "Queued", notices.Count + " notice(s)");
        }
        UpdateHealthAuditLogger.Write("Refresh", report.HeaderStatus, source.Detail);
    }

    internal static IReadOnlyList<HealthNotice> TakePendingNotices()
    {
        lock (Gate)
        {
            if (_stored.PendingNotices.Count == 0) return Array.Empty<HealthNotice>();
            var copy = _stored.PendingNotices.ToList();
            _stored.PendingNotices.Clear();
            Save();
            return copy;
        }
    }

    internal static void Snooze(string advisoryId, TimeSpan duration)
    {
        lock (Gate) _stored.Snooze[advisoryId] = DateTimeOffset.Now.Add(duration);
        Save();
    }

    internal static void Approve(string advisoryId)
    {
        lock (Gate) _stored.Approved.Add(advisoryId);
        Save();
        UpdateHealthAuditLogger.Write("Decision", "Approved", advisoryId);
    }

    internal static bool Allows(UpdateExpress.Models.UpdateEntry entry) =>
        UpdateHealthProtectionService.AllowsUnattended(
            entry, ReportFor(entry), Policy(), DateTimeOffset.Now, FirstSeen(), Approved());

    internal static void ApproveMatching(UpdateExpress.Models.UpdateEntry entry)
    {
        string kb = UpdateAdvisoryMatcher.NormalizeKb(entry.KB);
        foreach (var assessment in ReportFor(entry).Assessments)
        {
            if (assessment.Applicability != LocalApplicability.ConfirmedApplicable || assessment.Risk != LocalRisk.Severe)
                continue;
            if (!assessment.Advisory.AffectedKbs.Any(item => UpdateAdvisoryMatcher.NormalizeKb(item) == kb))
                continue;
            Approve(assessment.Advisory.Id);
        }
    }

    private static UpdateHealthReport ReportFor(UpdateExpress.Models.UpdateEntry entry)
    {
        EnsureLoaded();
        StoredHealth stored;
        lock (Gate) stored = _stored;
        var inventory = InstalledUpdateInventoryService.Read(new[] { entry.KB ?? "" });
        var source = new AdvisorySourceState
        {
            AnySourceReachable = stored.ReleaseReachable,
            IssueListRetrieved = stored.IssueListRetrieved,
            RetrievedAt = stored.RetrievedAt,
            Detail = stored.Detail
        };
        if (!AdvisoryIssueSourceConfigured())
        {
            source = new AdvisorySourceState
            {
                AnySourceReachable = stored.ReleaseReachable,
                IssueListRetrieved = false,
                RetrievedAt = null,
                Detail = stored.Detail
            };
        }
        return UpdateHealthProtectionService.Evaluate(
            inventory, stored.Advisories, source, DateTimeOffset.Now,
            TimeSpan.FromMinutes(Math.Clamp(stored.RefreshMinutes, 15, 1440)));
    }

    private static UpdateHealthPolicy Policy()
    {
        lock (Gate) return new UpdateHealthPolicy { RefreshInterval = TimeSpan.FromMinutes(Math.Clamp(_stored.RefreshMinutes, 15, 1440)) };
    }

    private static Dictionary<string, DateTimeOffset> FirstSeen()
    {
        lock (Gate) return new Dictionary<string, DateTimeOffset>(_stored.FirstSeen);
    }

    private static HashSet<string> Approved()
    {
        lock (Gate) return _stored.Approved.ToHashSet(StringComparer.Ordinal);
    }

    private static int _loaded;

    internal static void EnsureLoaded()
    {
        if (System.Threading.Interlocked.Exchange(ref _loaded, 1) == 0)
            LoadCached();
    }

    internal static void SetIntervalMinutes(int minutes)
    {
        lock (Gate) _stored.RefreshMinutes = Math.Clamp(minutes, 15, 1440);
        Save();
    }

    internal static bool MonitoringEnabled
    {
        get { lock (Gate) return _stored.MonitoringEnabled; }
    }

    internal static void SetMonitoringEnabled(bool enabled)
    {
        lock (Gate) _stored.MonitoringEnabled = enabled;
        Save();
    }

    internal static int IntervalMinutes
    {
        get { lock (Gate) return Math.Clamp(_stored.RefreshMinutes, 15, 1440); }
    }

    private static UpdateHealthReport Publish(StoredHealth stored, DateTimeOffset now, LocalUpdateInventory? inventory = null)
    {
        inventory ??= new LocalUpdateInventory { InventoryComplete = false };
        bool sourceConfigured = AdvisoryIssueSourceConfigured();
        var source = new AdvisorySourceState
        {
            AnySourceReachable = stored.ReleaseReachable,
            IssueListRetrieved = sourceConfigured && stored.IssueListRetrieved,
            RetrievedAt = sourceConfigured ? stored.RetrievedAt : null,
            Detail = stored.Detail
        };
        var report = UpdateHealthProtectionService.Evaluate(
            inventory, stored.Advisories, source, now, TimeSpan.FromMinutes(Math.Clamp(stored.RefreshMinutes, 15, 1440)));
        Latest = report;
        Changed?.Invoke();
        return report;
    }

    private static void RememberFirstSeen(IReadOnlyList<UpdateAdvisory> advisories, DateTimeOffset now)
    {
        lock (Gate)
        {
            foreach (var advisory in advisories)
            {
                if (advisory.Id.Length == 0) continue;
                if (!_stored.FirstSeen.ContainsKey(advisory.Id))
                    _stored.FirstSeen[advisory.Id] = now;
            }
        }
    }

    private static async Task<AdvisoryFetchResult> FetchGraphAsync(CancellationToken cancellationToken)
    {
        string path = Path.Combine(DirectoryPath, MicrosoftGraphAdvisoryProvider.TokenFileName);
        if (!File.Exists(path)) return MicrosoftGraphAdvisoryProvider.NotConfigured();
        string token;
        try { token = File.ReadAllLines(path).FirstOrDefault(line => !string.IsNullOrWhiteSpace(line))?.Trim() ?? ""; }
        catch { return MicrosoftGraphAdvisoryProvider.NotConfigured(); }
        if (token.Length == 0) return MicrosoftGraphAdvisoryProvider.NotConfigured();
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            using var request = new HttpRequestMessage(HttpMethod.Get, "https://graph.microsoft.com/beta/admin/windows/updates/knownIssues?$top=50");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return new AdvisoryFetchResult
                {
                    SourceName = "Microsoft Graph Windows Updates (beta)",
                    Reachable = false,
                    IssueListRetrieved = false,
                    Experimental = true,
                    Detail = "Graph beta returned HTTP " + (int)response.StatusCode + ". The token is not recorded."
                };
            }
            string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var advisories = MicrosoftGraphAdvisoryProvider.Parse(body);
            return new AdvisoryFetchResult
            {
                SourceName = "Microsoft Graph Windows Updates (beta)",
                Reachable = true,
                IssueListRetrieved = true,
                Experimental = true,
                Advisories = advisories,
                Detail = "Graph beta returned " + advisories.Count + " known issue record(s). Beta is not a production API."
            };
        }
        catch (Exception ex)
        {
            return new AdvisoryFetchResult
            {
                SourceName = "Microsoft Graph Windows Updates (beta)",
                Experimental = true,
                Detail = "Graph beta request failed (" + ex.GetType().Name + ")."
            };
        }
    }

    /// <summary>
    /// True when an administrator has placed a Graph token or uhp-advisories.json.
    /// Release Health reachability is not an issue list.
    /// </summary>
    internal static bool AdvisoryIssueSourceConfigured()
    {
        try
        {
            string tokenPath = Path.Combine(DirectoryPath, MicrosoftGraphAdvisoryProvider.TokenFileName);
            if (File.Exists(tokenPath))
            {
                string token = File.ReadAllLines(tokenPath).FirstOrDefault(line => !string.IsNullOrWhiteSpace(line))?.Trim() ?? "";
                if (token.Length > 0) return true;
            }
            return File.Exists(Path.Combine(DirectoryPath, "uhp-advisories.json"));
        }
        catch
        {
            return false;
        }
    }

    private static void DiscardCachedIssueListWithoutSource()
    {
        if (AdvisoryIssueSourceConfigured()) return;
        lock (Gate)
        {
            _stored.IssueListRetrieved = false;
            _stored.RetrievedAt = null;
            _stored.Advisories = new List<UpdateAdvisory>();
        }
    }

    private static (bool Retrieved, List<UpdateAdvisory> Advisories) ReadLocalFile()
    {
        try
        {
            string path = Path.Combine(DirectoryPath, "uhp-advisories.json");
            if (!File.Exists(path)) return (false, new List<UpdateAdvisory>());
            var items = JsonSerializer.Deserialize<List<UpdateAdvisory>>(File.ReadAllText(path), Json) ?? new List<UpdateAdvisory>();
            var advisories = items.Select(item => AdvisoryContentGuard.Sanitize(new UpdateAdvisory
            {
                Id = item.Id,
                Title = item.Title,
                Description = item.Description,
                SourceUrl = item.SourceUrl,
                SourceName = "Administrator file",
                PublishedAt = item.PublishedAt,
                ModifiedAt = item.ModifiedAt,
                AffectedKbs = item.AffectedKbs,
                AffectedVersions = item.AffectedVersions,
                AffectedBuilds = item.AffectedBuilds,
                HardwareConditions = item.HardwareConditions,
                SoftwareConditions = item.SoftwareConditions,
                Status = item.Status,
                MicrosoftSeverity = item.MicrosoftSeverity,
                Mitigation = item.Mitigation,
                ResolvingKb = item.ResolvingKb,
                DocumentedRemediation = item.DocumentedRemediation,
                Removal = item.Removal,
                RestartRequired = item.RestartRequired,
                Origin = InformationOrigin.AdministratorSupplied
            })).ToList();
            return (true, advisories);
        }
        catch (Exception ex)
        {
            UpdateHealthAuditLogger.Write("LocalFile", "Unreadable", ex.Message);
            return (false, new List<UpdateAdvisory>());
        }
    }

    private static void Save()
    {
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            StoredHealth copy;
            lock (Gate) copy = _stored;
            File.WriteAllText(Path.Combine(DirectoryPath, "uhp-cache.json"), JsonSerializer.Serialize(copy, Json));
            File.WriteAllText(Path.Combine(DirectoryPath, "uhp-status.json"), JsonSerializer.Serialize(new
            {
                Status = Latest.HeaderStatus,
                Applicable = Latest.ApplicableIssues,
                Potential = Latest.PotentialIssues,
                Resolutions = Latest.ResolutionsAvailable,
                LastCheck = Latest.LastSuccessfulCheck,
                Freshness = Latest.Freshness.ToString()
            }, Json));
        }
        catch (Exception ex)
        {
            UpdateHealthAuditLogger.Write("Cache", "WriteFailed", ex.Message);
        }
    }

    internal sealed class StoredHealth
    {
        public int RefreshMinutes { get; set; } = 60;
        public bool MonitoringEnabled { get; set; } = true;
        public bool IssueListRetrieved { get; set; }
        public bool ReleaseReachable { get; set; }
        public DateTimeOffset? RetrievedAt { get; set; }
        public string Detail { get; set; } = "";
        public List<UpdateAdvisory> Advisories { get; set; } = new();
        public Dictionary<string, DateTimeOffset> FirstSeen { get; set; } = new();
        public List<string> Notified { get; set; } = new();
        public List<string> Approved { get; set; } = new();
        public Dictionary<string, DateTimeOffset> Snooze { get; set; } = new();
        public List<HealthNotice> PendingNotices { get; set; } = new();
    }
}
