using System.Globalization;
using UpdateExpress.Services;

namespace UpdateExpress.Services.Health;

/// <summary>
/// Builds the in-app health check view from the same snapshot as the Extended PDF.
/// Scores, statuses, and recommendations are read from the snapshot and not recalculated.
/// </summary>
public static class HealthScreenPresentation
{
    public sealed class Screen
    {
        public string ReportTitle { get; init; } = "";
        public string IdentityLine { get; init; } = "";
        public string OverallStatus { get; init; } = "";
        public string OverallColorHex { get; init; } = "#64748B";
        public Ring ScoreRing { get; init; } = new();
        public Ring CoverageRing { get; init; } = new();
        public Ring InternetRing { get; init; } = new();
        public string CompletedText { get; init; } = "";
        public string CountsText { get; init; } = "";
        public IReadOnlyList<CategoryRow> Categories { get; init; } = Array.Empty<CategoryRow>();
        public string RecommendationsHeading { get; init; } = "";
        public IReadOnlyList<string> Recommendations { get; init; } = Array.Empty<string>();
        public string ReadingsHeading { get; init; } = "";
        public IReadOnlyList<ReadingRow> Readings { get; init; } = Array.Empty<ReadingRow>();
        public string CompactChecksHeading { get; init; } = "";
        public IReadOnlyList<CheckRow> CompactChecks { get; init; } = Array.Empty<CheckRow>();
        public string DetailChecksHeading { get; init; } = "";
        public IReadOnlyList<CheckRow> DetailChecks { get; init; } = Array.Empty<CheckRow>();
        public string SystemHeading { get; init; } = "";
        public IReadOnlyList<Section> SystemSections { get; init; } = Array.Empty<Section>();
        public InternetBlock? Internet { get; init; }
        public string Disclaimer { get; init; } = "";
        public string BriefHeading { get; init; } = "";
        public string BriefText { get; init; } = "";
    }

    public sealed class Ring
    {
        public int? Value { get; init; }
        public string ValueText { get; init; } = "";
        public string Label { get; init; } = "";
        public string ColorHex { get; init; } = "#64748B";
    }

    public sealed class CategoryRow
    {
        public string Name { get; init; } = "";
        public string Score { get; init; } = "";
    }

    public sealed class ReadingRow
    {
        public string Name { get; init; } = "";
        public string Value { get; init; } = "";
        public string Status { get; init; } = "";
        public string StatusColorHex { get; init; } = "#64748B";
    }

    public sealed class CheckRow
    {
        public string Title { get; init; } = "";
        public string Status { get; init; } = "";
        public string Detail { get; init; } = "";
        public string StatusColorHex { get; init; } = "#64748B";
    }

    public sealed class Section
    {
        public string Title { get; init; } = "";
        public IReadOnlyList<FieldRow> Fields { get; init; } = Array.Empty<FieldRow>();
    }

    public sealed class FieldRow
    {
        public string Label { get; init; } = "";
        public string Value { get; init; } = "";
        public double BarPercent { get; init; }
        public string BarColorHex { get; init; } = "";
        public bool ShowBar => BarColorHex.Length > 0;
    }

    public sealed class InternetBlock
    {
        public string Heading { get; init; } = "";
        public string ScoreText { get; init; } = "";
        public string ScoreColorHex { get; init; } = "#64748B";
        public string StatusText { get; init; } = "";
        public string ScoreNote { get; init; } = "";
        public IReadOnlyList<FieldRow> Metrics { get; init; } = Array.Empty<FieldRow>();
        public string ActivityHeading { get; init; } = "";
        public IReadOnlyList<ActivityRow> Activities { get; init; } = Array.Empty<ActivityRow>();
        public string StabilityNote { get; init; } = "";
    }

    public sealed class ActivityRow
    {
        public string Name { get; init; } = "";
        public string Score { get; init; } = "";
        public string Grade { get; init; } = "";
        public string ColorHex { get; init; } = "#64748B";
    }

    internal static Screen Build(HealthAssessmentSnapshot snapshot, string language)
    {
        bool norwegian = language == "no";
        var culture = ReportCulture(language);
        string T(string key) => AppLanguage.ForLanguage(key, language);
        string Tf(string key, params object[] args) => AppLanguage.FormatLanguage(key, language, args);

        bool preliminary = snapshot.Score.SystemHealthScore is not null
            && snapshot.Score.CoveragePercent < HealthScorePolicy.CoverageCompletePercent;
        int? systemScore = snapshot.Score.SystemHealthScore;
        int coverage = (int)Math.Round(snapshot.Score.CoveragePercent);
        int? internetScore = snapshot.Internet?.Assessment.Score;

        string identity = snapshot.Identity.DeviceName + "  ·  " + snapshot.Identity.WindowsVersion + "  ·  " +
            FormatDate(snapshot.GeneratedAt, culture) + "  ·  " + T(snapshot.Identity.DeviceTypeKey);
        var brief = HealthBriefSummary.Build(snapshot, language);

        var recommendations = snapshot.Recommendations.Take(6)
            .Select(rec => "• " + (rec.Args is { Length: > 0 } ? Tf(rec.Key, rec.Args) : T(rec.Key)))
            .ToList();

        var readings = HealthHardwareReadings.Ids
            .Select(id => snapshot.Checks.FirstOrDefault(c => c.Id == id))
            .Where(c => c is not null)
            .Select(c =>
            {
                string value = HealthHardwareReadings.Value(snapshot, c!.Id, norwegian);
                return new ReadingRow
                {
                    Name = T(DisplayName(c)),
                    Value = value.Length == 0 ? T("Not available") : value,
                    Status = T(HealthStatusPresentation.StatusKey(c.Status)),
                    StatusColorHex = HealthStatusPresentation.ColorHex(c.Status)
                };
            })
            .ToList();

        CheckRow Row(HealthCheckResult check) => new()
        {
            Title = T(DisplayName(check)),
            Status = T(HealthStatusPresentation.StatusKey(check.Status)),
            Detail = Detail(check, snapshot, language, T, Tf),
            StatusColorHex = HealthStatusPresentation.ColorHex(check.Status)
        };

        return new Screen
        {
            ReportTitle = T("Health Report"),
            IdentityLine = identity,
            OverallStatus = T("Overall status") + ": " + T(HealthStatusPresentation.OverallKey(snapshot.Score.OverallStatus)),
            OverallColorHex = OverallColor(snapshot.Score.OverallStatus),
            ScoreRing = new Ring
            {
                Value = systemScore,
                ValueText = systemScore is int score ? score + "/100" : T("Not calculated"),
                Label = T(preliminary ? "Preliminary result" : "System Health Score"),
                ColorHex = preliminary ? "#64748B" : ScoreColor(systemScore)
            },
            CoverageRing = new Ring
            {
                Value = coverage,
                ValueText = snapshot.Score.CoveragePercent.ToString("0", culture) + " %",
                Label = T("Health Check Coverage"),
                ColorHex = ScoreColor(coverage)
            },
            InternetRing = new Ring
            {
                Value = internetScore,
                ValueText = internetScore is int inet ? inet + "/100" : T("Not checked"),
                Label = T("Internet Performance Score"),
                ColorHex = ScoreColor(internetScore)
            },
            CompletedText = T("Controls completed") + ": " + snapshot.Score.CompletedCount + " / " + snapshot.Score.RelevantCount,
            CountsText = T("Healthy") + " " + snapshot.Checks.Count(c => c.IsApplicable && c.Status == HealthCheckStatus.Healthy)
                + "    " + T("Should be followed up") + " " + snapshot.Checks.Count(c => c.IsApplicable && c.Status == HealthCheckStatus.Warning)
                + "    " + T("Requires action") + " " + snapshot.Checks.Count(c => c.IsApplicable && c.Status == HealthCheckStatus.Critical)
                + "    " + T("Not checked") + " " + snapshot.Checks.Count(c => c.IsApplicable && c.Status == HealthCheckStatus.NotChecked)
                + "    " + T("Not available") + " " + snapshot.Checks.Count(c => c.Status == HealthCheckStatus.NotAvailable),
            Categories = snapshot.Score.Categories.Select(category => new CategoryRow
            {
                Name = T(CategoryName(category.Category)),
                Score = category.Score is int cs ? cs + "/100" : T("Not calculated")
            }).ToList(),
            RecommendationsHeading = T("Most important recommendations"),
            Recommendations = recommendations,
            ReadingsHeading = T("Current readings"),
            Readings = readings,
            CompactChecksHeading = T("Control results"),
            CompactChecks = snapshot.Checks.Where(c => c.Status != HealthCheckStatus.NotApplicable).Select(Row).ToList(),
            DetailChecksHeading = T("Control results"),
            DetailChecks = snapshot.Checks.Select(Row).ToList(),
            SystemHeading = T("System, hardware, security and updates"),
            SystemSections = BuildSystem(snapshot, language, culture, T),
            Internet = snapshot.Internet is null ? null : BuildInternet(snapshot, language, culture, T),
            Disclaimer = T("The report reflects the system state at the time of the completed checks. Missing or unavailable checks are not a confirmation of a healthy status."),
            BriefHeading = brief.Heading,
            BriefText = brief.Body
        };
    }

    private static IReadOnlyList<Section> BuildSystem(
        HealthAssessmentSnapshot snapshot,
        string language,
        CultureInfo culture,
        Func<string, string> T)
    {
        var sections = new List<Section>();
        var identity = new List<FieldRow>
        {
            Field("Tags", snapshot.Identity.MachineTag),
            Field("Device name", snapshot.Identity.DeviceName),
            Field("Device type", T(snapshot.Identity.DeviceTypeKey))
        };
        if (snapshot.Identity.IsVirtual)
            identity.Add(Field("Virtualization platform", snapshot.Identity.VirtualizationPlatform));
        identity.Add(Field("Manufacturer", snapshot.Identity.Manufacturer));
        identity.Add(Field("Model", snapshot.Identity.Model));
        identity.Add(Field("Windows version", snapshot.Identity.WindowsVersion));
        identity.Add(Field("Architecture", snapshot.Identity.Architecture));
        if (snapshot.Hardware?.Uptime is TimeSpan up)
            identity.Add(Field("Uptime", FormatUptime(up, language)));
        sections.Add(new Section { Title = "", Fields = identity });

        if (snapshot.Hardware is { } hw)
        {
            var hardware = new List<FieldRow>
            {
                Field("Processor", string.IsNullOrWhiteSpace(hw.ProcessorName) ? T("Not available") : hw.ProcessorName)
            };
            if (hw.MemoryTotalBytes is long total && hw.MemoryUsedBytes is long used)
            {
                double pct = total <= 0 ? 0 : used * 100.0 / total;
                hardware.Add(Bar(
                    "Memory",
                    FormatBytes(used, culture) + " / " + FormatBytes(total, culture) + " (" + pct.ToString("0", culture) + " %)",
                    pct,
                    pct > 90 ? "#D97706" : "#0866B5"));
            }
            else hardware.Add(Field("Memory", T("Not available")));

            foreach (var disk in hw.Storage)
            {
                string free = disk.FreePercent is double fp ? fp.ToString("0.#", culture) + " %" : T("Not available");
                string value = FormatBytes(disk.TotalBytes, culture) + " · " + T("Free") + " " + free + " · " +
                    LocalValue(disk.ReportedHealth, T) + " · SMART " + LocalValue(disk.SmartSummary, T);
                if (disk.FreePercent is double freePct)
                {
                    double usedFraction = Math.Clamp(100.0 - freePct, 0, 100);
                    hardware.Add(Bar(disk.Name, value, usedFraction,
                        freePct < 10 ? "#DC2626" : freePct < 20 ? "#D97706" : "#059669", localizeLabel: false));
                }
                else hardware.Add(new FieldRow { Label = disk.Name, Value = value });
            }

            hardware.Add(Field("CPU temperature", ReadingOrUnavailable(snapshot, "hw-cpu-temp", language, T)));
            hardware.Add(Field("GPU temperature", ReadingOrUnavailable(snapshot, "hw-gpu-temp", language, T)));
            hardware.Add(Field("Fan RPM", ReadingOrUnavailable(snapshot, "hw-fan", language, T)));
            hardware.Add(Field("CPU usage", ReadingOrUnavailable(snapshot, "hw-cpu-usage", language, T)));
            hardware.Add(Field("Memory usage", ReadingOrUnavailable(snapshot, "hw-memory-usage", language, T)));
            hardware.Add(Field("Disk usage", ReadingOrUnavailable(snapshot, "hw-disk-usage", language, T)));
            hardware.Add(Field("Disk space", ReadingOrUnavailable(snapshot, "hw-disk-capacity", language, T)));
            if (hw.Battery is { Present: true } battery)
            {
                hardware.Add(Field("Battery health", battery.HealthPercent is double hp
                    ? hp.ToString("0.#", culture) + " %"
                    : T("Not available")));
            }
            sections.Add(new Section { Title = T("Hardware"), Fields = hardware });
        }

        if (snapshot.Security is { } sec)
        {
            sections.Add(new Section
            {
                Title = T("Security"),
                Fields = new[]
                {
                    Field("Antivirus", string.IsNullOrWhiteSpace(sec.AntivirusProduct) ? T("Not available") : sec.AntivirusProduct),
                    Field("Real-time protection", Flag(sec.RealTimeProtection, T)),
                    Field("Signature version", string.IsNullOrWhiteSpace(sec.SignatureVersion) ? T("Not available") : sec.SignatureVersion),
                    Field("Last updated", sec.SignatureUpdated is DateTime su ? FormatDate(su, culture) : T("Not available")),
                    Field("Defender operating mode", LocalValue(sec.DefenderMode, T)),
                    Field("Tamper Protection", Flag(sec.TamperProtection, T)),
                    Field("Cloud-delivered protection", Flag(sec.CloudProtection, T)),
                    Field("Last quick scan", sec.LastQuickScan is DateTime quick ? FormatDate(quick, culture) : T("Not available")),
                    Field("Last full scan", sec.LastFullScan is DateTime full ? FormatDate(full, culture) : T("Not available")),
                    Field("Secure Boot", Flag(sec.SecureBoot, T)),
                    Field("TPM", string.IsNullOrWhiteSpace(sec.TpmVersion) ? T("Not available") : sec.TpmVersion),
                    Field("BitLocker", string.IsNullOrWhiteSpace(sec.BitLockerStatus) ? T("Not available") : T(sec.BitLockerStatus)),
                    Field("Pending reboot", Flag(sec.PendingReboot, T)),
                    Field("Support status", T(sec.SupportStatus switch
                    {
                        "supported" => "Supported",
                        "expired" => "Support ended",
                        _ => "Not available"
                    }))
                }
            });
        }

        return sections;

        FieldRow Field(string label, string value) => new() { Label = T(label), Value = value };

        FieldRow Bar(string label, string value, double percent, string color, bool localizeLabel = true) => new()
        {
            Label = localizeLabel ? T(label) : label,
            Value = value,
            BarPercent = Math.Clamp(percent, 0, 100),
            BarColorHex = color
        };
    }

    private static InternetBlock BuildInternet(
        HealthAssessmentSnapshot snapshot,
        string language,
        CultureInfo culture,
        Func<string, string> T)
    {
        var net = snapshot.Internet!.Assessment;
        var metrics = new List<FieldRow>
        {
            Metric("Download", net.DownloadMbps is double d ? d.ToString("0.##", culture) + " Mbps" : T("Not available")),
            Metric("Upload", net.UploadMbps is double u ? u.ToString("0.##", culture) + " Mbps" : T("Not available")),
            Metric("Response time (without load)", FormatMs(net.IdlePingMs, culture, T)),
            Metric("Response time during download (under load)", FormatMs(net.DownloadLatencyMs, culture, T)),
            Metric("Response time during upload (under load)", FormatMs(net.UploadLatencyMs, culture, T)),
            Metric("Variation in response time (Jitter)", FormatMs(net.JitterMs, culture, T)),
            Metric("Packet loss", net.LossPercent is double loss ? loss.ToString("0.#", culture) + " %" : T("Not available")),
            Metric("Connection interruptions", net.DisconnectCount.ToString(culture)),
            Metric("Delay spikes (highest response time)", net.SpikeCount.ToString(culture)),
            Metric("Users sharing this network", net.EmployeeCount.ToString(culture))
        };

        if (snapshot.Internet.Network is { } info)
        {
            metrics.Add(Metric("Connection type", info.ConnectionType.Contains("Wireless", StringComparison.OrdinalIgnoreCase) ? T("Wi-Fi") : LocalValue(info.ConnectionType, T)));
            metrics.Add(Metric("Adapter", info.Adapter));
            metrics.Add(Metric("Link speed", info.LinkSpeed));
            metrics.Add(Metric("Gateway", info.Gateway));
            metrics.Add(Metric("DNS", info.Dns));
            metrics.Add(Metric("Local IP", info.LocalIp));
            metrics.Add(Metric("Public IP", info.PublicIp ?? T("Not available")));
            metrics.Add(Metric("ISP", info.Isp ?? T("Not available")));
            metrics.Add(Metric("Wi-Fi standard", string.IsNullOrWhiteSpace(info.WifiStandard) ? T("Not available") : info.WifiStandard));
            metrics.Add(Metric("Wi-Fi signal", string.IsNullOrWhiteSpace(info.WifiSignal) ? T("Not available") : info.WifiSignal));
            metrics.Add(Metric("DNS response time", info.DnsResponseMs is double dns ? dns.ToString("0", culture) + " ms" : T("Not available")));
            metrics.Add(Metric("VPN", Flag(info.Vpn, T)));
            metrics.Add(Metric("Expected speed", string.IsNullOrWhiteSpace(info.ExpectedSpeed) ? T("Not available") : info.ExpectedSpeed));
        }

        return new InternetBlock
        {
            Heading = T("Internet test"),
            ScoreText = net.Score + "/100",
            ScoreColorHex = ScoreColor(net.Score),
            StatusText = T(net.StatusKey),
            ScoreNote = T("A score below 100 is not automatically a poor connection. Judge the result against actual use."),
            Metrics = metrics,
            ActivityHeading = T("Activity assessment"),
            Activities = net.Activities.Select(activity => new ActivityRow
            {
                Name = T(activity.ActivityKey),
                Score = activity.Rating + "/5",
                Grade = T(HealthStatusPresentation.ActivityWord(activity.Rating)),
                ColorHex = HealthStatusPresentation.ActivityColorHex(activity.Rating)
            }).ToList(),
            StabilityNote = T("A short test is not documentation of long-term stability. Delay spikes: response time under load more than 40 ms above the reference before load. Connection interruption: a failed stability sample after a successful one.")
        };

        FieldRow Metric(string label, string value) => new() { Label = T(label), Value = string.IsNullOrWhiteSpace(value) ? "—" : value };
    }

    private static string Detail(
        HealthCheckResult check,
        HealthAssessmentSnapshot snapshot,
        string language,
        Func<string, string> T,
        Func<string, object[], string> Tf)
    {
        if (string.IsNullOrEmpty(check.DescriptionKey)) return "";
        object[]? args = check.DescriptionArgs;
        if (HealthHardwareReadings.IsLiveReading(check.Id))
        {
            string live = HealthHardwareReadings.Value(snapshot, check.Id, language == "no");
            if (live.Length > 0) args = new object[] { live };
        }
        if (args is { Length: > 0 })
            args = args.Select(arg => arg is string text ? FormatLifecycleDate(text, language) : arg).ToArray();
        return args is { Length: > 0 } ? Tf(check.DescriptionKey, args) : T(check.DescriptionKey);
    }

    private static string ReadingOrUnavailable(
        HealthAssessmentSnapshot snapshot, string id, string language, Func<string, string> T)
    {
        string value = HealthHardwareReadings.Value(snapshot, id, language == "no");
        return value.Length == 0 ? T("Not available") : value;
    }

    /// <summary>The Extended PDF labels the antivirus check Antivirus. The legacy Defender title is the same check.</summary>
    private static string DisplayName(HealthCheckResult check) =>
        check.DisplayNameKey == "Windows Defender" ? "Antivirus" : check.DisplayNameKey;

    private static string LocalValue(string? value, Func<string, string> T) =>
        string.IsNullOrWhiteSpace(value) ? T("Not available") : T(value);

    private static string CategoryName(HealthCheckCategory category) => category switch
    {
        HealthCheckCategory.Security => "Security and protection",
        HealthCheckCategory.WindowsUpdates => "Windows updates",
        HealthCheckCategory.Hardware => "Hardware health",
        HealthCheckCategory.ApplicationUpdates => "Application updates",
        HealthCheckCategory.DriversFirmware => "Drivers and firmware",
        _ => category.ToString()
    };

    private static string FormatLifecycleDate(string value, string language)
    {
        if (!DateTime.TryParseExact(value, "dd MMMM yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            && !DateTime.TryParseExact(value, "d MMMM yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out date))
            return value;
        return language == "no"
            ? date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)
            : date.ToString("dd MMM yyyy", CultureInfo.GetCultureInfo("en-GB"));
    }

    private static CultureInfo ReportCulture(string language) =>
        CultureInfo.GetCultureInfo(language == "no" ? "nb-NO" : "en-GB");

    private static string FormatDate(DateTime value, CultureInfo culture) =>
        culture.Name.StartsWith("nb", StringComparison.OrdinalIgnoreCase)
            ? value.ToString("dd.MM.yyyy HH:mm:ss", culture)
            : value.ToString("dd MMM yyyy HH:mm:ss", culture);

    private static string FormatUptime(TimeSpan up, string language) =>
        language == "no"
            ? $"{(int)up.TotalHours} timer og {up.Minutes} minutter"
            : $"{(int)up.TotalHours} hours and {up.Minutes} minutes";

    private static string FormatBytes(long bytes, CultureInfo culture)
    {
        double gb = bytes / (1024d * 1024d * 1024d);
        return gb >= 1024 ? (gb / 1024).ToString("0.##", culture) + " TB" : gb.ToString("0.#", culture) + " GB";
    }

    private static string FormatMs(double? ms, CultureInfo culture, Func<string, string> T) =>
        ms is double value ? value.ToString("0.#", culture) + " ms" : T("Not available");

    private static string Flag(bool? value, Func<string, string> T) =>
        value is null ? T("Not available") : value.Value ? T("On") : T("Off");

    private static string ScoreColor(int? score) =>
        score is not int value ? "#64748B" : value >= 80 ? "#059669" : value >= 60 ? "#D97706" : "#DC2626";

    private static string OverallColor(HealthOverallStatus status) => status switch
    {
        HealthOverallStatus.Optimal or HealthOverallStatus.Good => "#059669",
        HealthOverallStatus.FollowUp or HealthOverallStatus.CheckIncomplete => "#D97706",
        HealthOverallStatus.ActionRequired or HealthOverallStatus.Critical => "#DC2626",
        _ => "#64748B"
    };
}
