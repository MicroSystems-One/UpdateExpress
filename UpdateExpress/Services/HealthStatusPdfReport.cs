using System.Globalization;
using System.IO;
using System.Text;
using UpdateExpress.Services.Health;
using UpdateExpress.Services.Pdf;

namespace UpdateExpress.Services;

/// <summary>
/// Health Report 2.0 PDF. Standard is one A4 page; Extended is normally 3–4 pages.
/// Inter is embedded so Norwegian letters and symbols such as ≥, ≤ and ° stay intact.
/// </summary>
internal static class HealthStatusPdfReport
{
    private const float PageWidth = 595.27f;
    private const float PageHeight = 841.89f;
    private const float Margin = 48f; // ~17 mm
    private const float ContentWidth = PageWidth - Margin * 2;
    private const float FooterTop = 42f;

    private readonly record struct Rgb(float R, float G, float B)
    {
        internal static Rgb FromHex(string hex)
        {
            hex = hex.TrimStart('#');
            return new(
                int.Parse(hex[..2], NumberStyles.HexNumber) / 255f,
                int.Parse(hex[2..4], NumberStyles.HexNumber) / 255f,
                int.Parse(hex[4..6], NumberStyles.HexNumber) / 255f);
        }
    }

    private static readonly Rgb Blue = Rgb.FromHex("0866B5");
    private static readonly Rgb Success = Rgb.FromHex("059669");
    private static readonly Rgb Warning = Rgb.FromHex("D97706");
    private static readonly Rgb Critical = Rgb.FromHex("DC2626");
    private static readonly Rgb Neutral = Rgb.FromHex("64748B");
    private static readonly Rgb Text = Rgb.FromHex("1E293B");
    private static readonly Rgb Light = Rgb.FromHex("F1F5F9");
    private static readonly Rgb Border = Rgb.FromHex("E2E8F0");
    private static readonly Rgb Page = Rgb.FromHex("FFFFFF");
    private static readonly Rgb Card = Rgb.FromHex("FFFFFF");

    private sealed class PageBuilder
    {
        public StringBuilder Content { get; } = new();
        public float Y { get; set; } = PageHeight - Margin;
    }

    public static void Write(string filename, HealthStatusReport report, string language) =>
        Write(filename, report, language, new HealthReportOptions
        {
            Kind = HealthReportKind.Extended,
            IncludeInternetTest = report.IncludesInternetTest
        });

    public static void Write(string filename, HealthStatusReport report, string language, HealthReportOptions options)
    {
        var snapshot = report.Assessment ?? HealthAssessmentService.AssessLegacy(ToInputs(report));
        snapshot = HealthReportPrivacy.Apply(snapshot, options);
        WriteSnapshot(filename, snapshot, language, options);
    }

    internal static void WriteSnapshot(string filename, HealthAssessmentSnapshot snapshot, string language, HealthReportOptions options)
    {
        var regular = PdfUnicodeFont.LoadInterRegular();
        var bold = PdfUnicodeFont.LoadInterBold();
        var pages = new List<PageBuilder>();
        var culture = ReportCulture(language);

        string T(string key) => AppLanguage.ForLanguage(key, language);
        string Tf(string key, params object[] args) =>
            string.Format(culture, AppLanguage.ForLanguage(key, language), args);
        string F(HealthCheckResult check, string field)
        {
            string key = field switch
            {
                "status" => HealthStatusPresentation.StatusKey(check.Status),
                "detail" => check.DescriptionKey,
                "recommendation" => check.RecommendationKey ?? "",
                _ => check.DisplayNameKey
            };
            object[]? args = field == "detail" ? check.DescriptionArgs
                : field == "recommendation" ? check.RecommendationArgs
                : null;
            if (field == "detail" && HealthHardwareReadings.IsLiveReading(check.Id))
            {
                string live = HealthHardwareReadings.Value(snapshot, check.Id, language == "no");
                if (live.Length > 0) args = new object[] { live };
            }
            if (string.IsNullOrEmpty(key)) return "";
            if (args is { Length: > 0 })
                args = args.Select(arg => arg is string text ? FormatLifecycleDate(text, language) : arg).ToArray();
            return args is { Length: > 0 } ? Tf(key, args) : T(key);
        }

        void NewPage()
        {
            pages.Add(new PageBuilder());
            var page = pages[^1];
            FillRect(page, 0, 0, PageWidth, PageHeight, Page);
            FillRect(page, 0, PageHeight - 28, PageWidth, 28, Light);
            TextAt(page, Margin, PageHeight - 18, bold, 9, Blue, "UPDATEEXPRESS  |  HEALTH REPORT");
            TextAt(page, PageWidth - Margin - bold.Measure("System Health | Security | Performance", 8), PageHeight - 18,
                regular, 8, Neutral, "System Health | Security | Performance");
            page.Y = PageHeight - 44;
        }

        void Ensure(float need)
        {
            if (pages.Count == 0) NewPage();
            if (pages[^1].Y - need >= FooterTop + 16) return;
            NewPage();
        }

        NewPage();
        DrawSummary(pages, snapshot, options, language, culture, T, Tf, F, regular, bold, Ensure);

        if (options.Kind == HealthReportKind.Extended)
        {
            NewPage();
            TextAt(pages[^1], Margin, pages[^1].Y, bold, 16, Text, T("Control results"));
            pages[^1].Y -= 20;
            DrawCheckTable(pages, snapshot.Checks, T, F, regular, bold, Ensure);
            NewPage();
            DrawSystem(pages, snapshot, options, language, culture, T, F, regular, bold, Ensure);
            if (options.IncludeInternetTest && snapshot.Internet is not null)
            {
                NewPage();
                DrawInternet(pages, snapshot, language, culture, T, Tf, regular, bold, Ensure);
            }
        }

        for (int i = 0; i < pages.Count; i++)
            DrawFooter(pages[i], snapshot, language, i + 1, pages.Count, T, regular);

        WritePdf(filename, pages.Select(p => p.Content.ToString()).ToList(), regular, bold,
            HealthReportPrivacy.MetadataTitle(options, language), snapshot, options);
    }

    private static void DrawSummary(
        List<PageBuilder> pages,
        HealthAssessmentSnapshot snapshot,
        HealthReportOptions options,
        string language,
        CultureInfo culture,
        Func<string, string> T,
        Func<string, object[], string> Tf,
        Func<HealthCheckResult, string, string> F,
        PdfUnicodeFont regular,
        PdfUnicodeFont bold,
        Action<float> Ensure)
    {
        var page = pages[^1];
        TextAt(page, Margin, page.Y, bold, 22, Text, T("Health Report"));
        page.Y -= 16;
        string identityLine = snapshot.Identity.DeviceName + "  ·  " + snapshot.Identity.WindowsVersion + "  ·  " +
            FormatDate(snapshot.GeneratedAt, culture) + "  ·  " + T(snapshot.Identity.DeviceTypeKey);
        foreach (var line in regular.Wrap(identityLine, 9, ContentWidth))
        {
            TextAt(page, Margin, page.Y, regular, 9, Neutral, line);
            page.Y -= 12;
        }
        page.Y -= 2;
        if (options.Kind == HealthReportKind.Standard && options.IncludeSystemInformation)
        {
            DrawIdentityPair(pages, snapshot, T, regular, Ensure);
            page = pages[^1];
        }
        TextAt(page, Margin, page.Y, bold, 11, ColorForOverall(snapshot.Score.OverallStatus),
            T("Overall status") + ": " + T(HealthStatusPresentation.OverallKey(snapshot.Score.OverallStatus)));
        page.Y -= 22;

        float ringY = page.Y - 52;
        bool preliminary = snapshot.Score.SystemHealthScore is not null
            && snapshot.Score.CoveragePercent < HealthScorePolicy.CoverageCompletePercent;
        DrawRing(page, Margin + 70, ringY, 40, snapshot.Score.SystemHealthScore,
            T(preliminary ? "Preliminary result" : "System Health Score"),
            snapshot.Score.SystemHealthScore is int s ? s + "/100" : T("Not calculated"), regular, bold, preliminary);
        DrawRing(page, Margin + ContentWidth / 2, ringY, 40, (int)Math.Round(snapshot.Score.CoveragePercent),
            T("Health Check Coverage"),
            snapshot.Score.CoveragePercent.ToString("0", culture) + " %", regular, bold);
        int? inet = snapshot.Internet?.Assessment.Score;
        DrawRing(page, Margin + ContentWidth - 70, ringY, 40, inet, T("Internet Performance Score"),
            inet is int iv ? iv + "/100" : T("Not checked"), regular, bold);
        page.Y = ringY - 78;

        TextAt(page, Margin, page.Y, regular, 9, Text,
            T("Controls completed") + ": " + snapshot.Score.CompletedCount + " / " + snapshot.Score.RelevantCount);
        page.Y -= 13;
        TextAt(page, Margin, page.Y, regular, 9, Text,
            T("Healthy") + " " + snapshot.Checks.Count(c => c.IsApplicable && c.Status == HealthCheckStatus.Healthy)
            + "    " + T("Should be followed up") + " " + snapshot.Checks.Count(c => c.IsApplicable && c.Status == HealthCheckStatus.Warning)
            + "    " + T("Requires action") + " " + snapshot.Checks.Count(c => c.IsApplicable && c.Status == HealthCheckStatus.Critical)
            + "    " + T("Not checked") + " " + snapshot.Checks.Count(c => c.IsApplicable && c.Status == HealthCheckStatus.NotChecked)
            + "    " + T("Not available") + " " + snapshot.Checks.Count(c => c.Status == HealthCheckStatus.NotAvailable));
        page.Y -= 18;

        if (options.Kind == HealthReportKind.Standard)
        {
            foreach (var category in snapshot.Score.Categories)
            {
                Ensure(14);
                page = pages[^1];
                string score = category.Score is int cs ? cs + "/100" : T("Not calculated");
                TextAt(page, Margin, page.Y, regular, 9, Neutral, T(CategoryName(category.Category)));
                TextAt(page, Margin + 220, page.Y, bold, 9, Text, score);
                page.Y -= 13;
            }
        }
        else
        {
            foreach (var category in snapshot.Score.Categories)
            {
                Ensure(14);
                page = pages[^1];
                string score = category.Score is int cs ? cs + "/100" : T("Not calculated");
                TextAt(page, Margin, page.Y, regular, 9, Neutral, T(CategoryName(category.Category)));
                TextAt(page, Margin + 240, page.Y, bold, 9, Text, score);
                page.Y -= 13;
            }
        }

        page.Y -= 6;
        if (options.IncludeRecommendations)
        {
            Ensure(18);
            page = pages[^1];
            TextAt(page, Margin, page.Y, bold, 12, Text, T("Most important recommendations"));
            page.Y -= 14;
            foreach (var rec in snapshot.Recommendations.Take(options.Kind == HealthReportKind.Standard ? 4 : 6))
            {
                string text = rec.Args is { Length: > 0 } ? Tf(rec.Key, rec.Args) : T(rec.Key);
                foreach (var line in regular.Wrap("• " + text, 9, ContentWidth))
                {
                    Ensure(12);
                    page = pages[^1];
                    TextAt(page, Margin, page.Y, regular, 9, Text, line);
                    page.Y -= 12;
                }
            }
        }

        DrawReadings(pages, snapshot, language, T, regular, bold, Ensure);

        page.Y -= 6;
        Ensure(16);
        page = pages[^1];
        TextAt(page, Margin, page.Y, bold, 11, Text, T("Control results"));
        page.Y -= 14;
        var visible = snapshot.Checks.Where(c => c.Status != HealthCheckStatus.NotApplicable).ToList();
        for (int i = 0; i < visible.Count; i += 2)
        {
            Ensure(12);
            page = pages[^1];
            DrawCompactCheck(page, Margin, page.Y, ContentWidth / 2 - 10, visible[i], T, regular, bold);
            if (i + 1 < visible.Count)
                DrawCompactCheck(page, Margin + ContentWidth / 2 + 10, page.Y, ContentWidth / 2 - 10, visible[i + 1], T, regular, bold);
            page.Y -= 12;
        }
    }

    /// <summary>
    /// Standard PDF has no system-information table. Show Tags directly above Device name
    /// so both labels appear on the one-page report.
    /// </summary>
    private static void DrawIdentityPair(
        List<PageBuilder> pages,
        HealthAssessmentSnapshot snapshot,
        Func<string, string> T,
        PdfUnicodeFont regular,
        Action<float> Ensure)
    {
        void Line(string label, string value)
        {
            Ensure(13);
            var page = pages[^1];
            TextAt(page, Margin, page.Y, regular, 9, Neutral, T(label));
            var shown = regular.Wrap(string.IsNullOrWhiteSpace(value) ? "—" : value, 9, ContentWidth - 200);
            TextAt(page, Margin + 190, page.Y, regular, 9, Text, shown.FirstOrDefault() ?? "—");
            page.Y -= 12;
        }

        Line("Tags", snapshot.Identity.MachineTag);
        Line("Device name", snapshot.Identity.DeviceName);
        pages[^1].Y -= 4;
    }

    internal static string ReadingText(HealthCheckResult check, HealthAssessmentSnapshot snapshot, string language) =>
        HealthHardwareReadings.Value(snapshot, check.Id, language == "no");

    private static string ReadingOrUnavailable(
        HealthAssessmentSnapshot snapshot, string id, string language, Func<string, string> T)
    {
        string value = HealthHardwareReadings.Value(snapshot, id, language == "no");
        return value.Length == 0 ? T("Not available") : value;
    }

    private static void DrawReadings(
        List<PageBuilder> pages,
        HealthAssessmentSnapshot snapshot,
        string language,
        Func<string, string> T,
        PdfUnicodeFont regular,
        PdfUnicodeFont bold,
        Action<float> Ensure)
    {
        string[] ids =
        [
            "hw-cpu-temp", "hw-gpu-temp", "hw-fan", "hw-cpu-usage",
            "hw-memory-usage", "hw-disk-usage", "hw-disk-capacity"
        ];
        var readings = ids
            .Select(id => snapshot.Checks.FirstOrDefault(c => c.Id == id))
            .Where(c => c is not null)
            .Select(c => c!)
            .ToList();
        if (readings.Count == 0) return;

        Ensure(16);
        var page = pages[^1];
        TextAt(page, Margin, page.Y, bold, 11, Text, T("Current readings"));
        page.Y -= 13;
        foreach (var check in readings)
        {
            Ensure(12);
            page = pages[^1];
            string value = ReadingText(check, snapshot, language);
            TextAt(page, Margin, page.Y, regular, 8, Neutral, T(check.DisplayNameKey));
            if (value.Length > 0)
                TextAt(page, Margin + 150, page.Y, regular, 8, Text, value);
            TextAt(page, Margin + 360, page.Y, bold, 8, ColorFor(check.Status), T(HealthStatusPresentation.StatusKey(check.Status)));
            page.Y -= 11;
        }
    }

    private static void DrawCompactCheck(PageBuilder page, float x, float y, float width, HealthCheckResult check,
        Func<string, string> T, PdfUnicodeFont regular, PdfUnicodeFont bold)
    {
        string status = T(HealthStatusPresentation.StatusKey(check.Status));
        string name = T(check.DisplayNameKey);
        float statusWidth = bold.Measure(status, 7.5f);
        float nameWidth = Math.Max(36, width - statusWidth - 8);
        TextAt(page, x, y, regular, 8, Text, Truncate(regular, name, 8, nameWidth));
        TextAt(page, x + width - statusWidth, y, bold, 7.5f, ColorFor(check.Status), status);
    }

    private static string Truncate(PdfUnicodeFont font, string text, float size, float width)
    {
        if (font.Measure(text, size) <= width) return text;
        string trimmed = text;
        while (trimmed.Length > 1 && font.Measure(trimmed + "…", size) > width)
            trimmed = trimmed[..^1];
        return trimmed + "…";
    }

    private static void DrawSystem(
        List<PageBuilder> pages,
        HealthAssessmentSnapshot snapshot,
        HealthReportOptions options,
        string language,
        CultureInfo culture,
        Func<string, string> T,
        Func<HealthCheckResult, string, string> F,
        PdfUnicodeFont regular,
        PdfUnicodeFont bold,
        Action<float> Ensure)
    {
        var page = pages[^1];
        TextAt(page, Margin, page.Y, bold, 16, Text, T("System, hardware, security and updates"));
        page.Y -= 18;

        void Row(string label, string value)
        {
            Ensure(13);
            page = pages[^1];
            TextAt(page, Margin, page.Y, regular, 9, Neutral, T(label));
            var lines = regular.Wrap(value, 9, ContentWidth - 200);
            TextAt(page, Margin + 190, page.Y, regular, 9, Text, lines.FirstOrDefault() ?? "—");
            page.Y -= 12;
            foreach (var extra in lines.Skip(1))
            {
                Ensure(12);
                page = pages[^1];
                TextAt(page, Margin + 190, page.Y, regular, 9, Text, extra);
                page.Y -= 12;
            }
        }

        if (options.IncludeSystemInformation)
        {
            Row("Tags", snapshot.Identity.MachineTag);
            Row("Device name", snapshot.Identity.DeviceName);
            Row("Device type", T(snapshot.Identity.DeviceTypeKey));
            if (snapshot.Identity.IsVirtual)
                Row("Virtualization platform", snapshot.Identity.VirtualizationPlatform);
            Row("Manufacturer", snapshot.Identity.Manufacturer);
            Row("Model", snapshot.Identity.Model);
            Row("Windows version", snapshot.Identity.WindowsVersion);
            Row("Architecture", snapshot.Identity.Architecture);
            if (snapshot.Hardware?.Uptime is TimeSpan up)
                Row("Uptime", FormatUptime(up, language));
        }

        if (options.IncludeHardware && snapshot.Hardware is { } hw)
        {
            page.Y -= 6;
            Ensure(16);
            page = pages[^1];
            TextAt(page, Margin, page.Y, bold, 12, Text, T("Hardware"));
            page.Y -= 14;
            Row("Processor", string.IsNullOrWhiteSpace(hw.ProcessorName) ? T("Not available") : hw.ProcessorName);
            if (hw.MemoryTotalBytes is long total && hw.MemoryUsedBytes is long used)
            {
                double pct = total <= 0 ? 0 : used * 100.0 / total;
                Row("Memory", FormatBytes(used, culture) + " / " + FormatBytes(total, culture) + " (" + pct.ToString("0", culture) + " %)");
                DrawBar(pages[^1], Margin, pages[^1].Y - 4, ContentWidth, 7, pct / 100.0, pct > 90 ? Warning : Blue);
                pages[^1].Y -= 16;
            }
            else Row("Memory", T("Not available"));

            foreach (var disk in hw.Storage)
            {
                string free = disk.FreePercent is double fp ? fp.ToString("0.#", culture) + " %" : T("Not available");
                Row(disk.Name, FormatBytes(disk.TotalBytes, culture) + " · " + T("Free") + " " + free + " · " +
                    LocalValue(disk.ReportedHealth, T) +
                    " · SMART " + LocalValue(disk.SmartSummary, T));
                if (disk.FreePercent is double freePct)
                {
                    double usedFraction = Math.Clamp((100.0 - freePct) / 100.0, 0, 1);
                    DrawBar(pages[^1], Margin, pages[^1].Y - 4, ContentWidth, 7, usedFraction,
                        freePct < 10 ? Critical : freePct < 20 ? Warning : Success);
                    pages[^1].Y -= 16;
                }
            }

            Row("CPU temperature", ReadingOrUnavailable(snapshot, "hw-cpu-temp", language, T));
            Row("GPU temperature", ReadingOrUnavailable(snapshot, "hw-gpu-temp", language, T));
            Row("Fan RPM", ReadingOrUnavailable(snapshot, "hw-fan", language, T));
            Row("CPU usage", ReadingOrUnavailable(snapshot, "hw-cpu-usage", language, T));
            Row("Memory usage", ReadingOrUnavailable(snapshot, "hw-memory-usage", language, T));
            Row("Disk usage", ReadingOrUnavailable(snapshot, "hw-disk-usage", language, T));
            Row("Disk space", ReadingOrUnavailable(snapshot, "hw-disk-capacity", language, T));

            if (hw.Battery is { Present: true } battery)
            {
                Row("Battery health", battery.HealthPercent is double hp
                    ? hp.ToString("0.#", culture) + " %"
                    : T("Not available"));
            }
        }

        if (options.IncludeSecurity && snapshot.Security is { } sec)
        {
            page.Y -= 6;
            Ensure(16);
            page = pages[^1];
            TextAt(page, Margin, page.Y, bold, 12, Text, T("Security"));
            page.Y -= 14;
            Row("Antivirus", string.IsNullOrWhiteSpace(sec.AntivirusProduct) ? T("Not available") : sec.AntivirusProduct);
            Row("Real-time protection", Flag(sec.RealTimeProtection, T));
            Row("Signature version", string.IsNullOrWhiteSpace(sec.SignatureVersion) ? T("Not available") : sec.SignatureVersion);
            Row("Last updated", sec.SignatureUpdated is DateTime su ? FormatDate(su, culture) : T("Not available"));
            Row("Defender operating mode", LocalValue(sec.DefenderMode, T));
            Row("Tamper Protection", Flag(sec.TamperProtection, T));
            Row("Cloud-delivered protection", Flag(sec.CloudProtection, T));
            Row("Last quick scan", sec.LastQuickScan is DateTime quick ? FormatDate(quick, culture) : T("Not available"));
            Row("Last full scan", sec.LastFullScan is DateTime full ? FormatDate(full, culture) : T("Not available"));
            Row("Secure Boot", Flag(sec.SecureBoot, T));
            Row("TPM", string.IsNullOrWhiteSpace(sec.TpmVersion) ? T("Not available") : sec.TpmVersion);
            Row("BitLocker", string.IsNullOrWhiteSpace(sec.BitLockerStatus) ? T("Not available") : T(sec.BitLockerStatus));
            Row("Pending reboot", Flag(sec.PendingReboot, T));
            Row("Support status", T(sec.SupportStatus switch
            {
                "supported" => "Supported",
                "expired" => "Support ended",
                _ => "Not available"
            }));
        }
    }

    private static void DrawInternet(
        List<PageBuilder> pages,
        HealthAssessmentSnapshot snapshot,
        string language,
        CultureInfo culture,
        Func<string, string> T,
        Func<string, object[], string> Tf,
        PdfUnicodeFont regular,
        PdfUnicodeFont bold,
        Action<float> Ensure)
    {
        var net = snapshot.Internet!.Assessment;
        var page = pages[^1];
        TextAt(page, Margin, page.Y, bold, 16, Text, T("Internet test"));
        page.Y -= 36;
        TextAt(page, Margin, page.Y, bold, 32, ColorForScore(net.Score), net.Score + "/100");
        page.Y -= 22;
        TextAt(page, Margin, page.Y, regular, 10, Neutral, T(net.StatusKey));
        page.Y -= 14;
        TextAt(page, Margin, page.Y, regular, 9, Neutral,
            T("A score below 100 is not automatically a poor connection. Judge the result against actual use."));
        page.Y -= 16;

        void Metric(string label, string value)
        {
            Ensure(13);
            page = pages[^1];
            TextAt(page, Margin, page.Y, regular, 9, Neutral, T(label));
            TextAt(page, Margin + 200, page.Y, regular, 9, Text, value);
            page.Y -= 12;
        }

        Metric("Download", net.DownloadMbps is double d ? d.ToString("0.##", culture) + " Mbps" : T("Not available"));
        Metric("Upload", net.UploadMbps is double u ? u.ToString("0.##", culture) + " Mbps" : T("Not available"));
        Metric("Response time (without load)", FormatMs(net.IdlePingMs, culture, T));
        Metric("Response time during download (under load)", FormatMs(net.DownloadLatencyMs, culture, T));
        Metric("Response time during upload (under load)", FormatMs(net.UploadLatencyMs, culture, T));
        Metric("Variation in response time (Jitter)", FormatMs(net.JitterMs, culture, T));
        Metric("Packet loss", net.LossPercent is double loss ? loss.ToString("0.#", culture) + " %" : T("Not available"));
        Metric("Connection interruptions", net.DisconnectCount.ToString(culture));
        Metric("Delay spikes (highest response time)", net.SpikeCount.ToString(culture));
        Metric("Users sharing this network", net.EmployeeCount.ToString(culture));

        if (snapshot.Internet.Network is { } info)
        {
            page.Y -= 6;
            Metric("Connection type", info.ConnectionType.Contains("Wireless", StringComparison.OrdinalIgnoreCase) ? T("Wi-Fi") : LocalValue(info.ConnectionType, T));
            Metric("Adapter", info.Adapter);
            Metric("Link speed", info.LinkSpeed);
            Metric("Gateway", info.Gateway);
            Metric("DNS", info.Dns);
            Metric("Local IP", info.LocalIp);
            Metric("Public IP", info.PublicIp ?? T("Not available"));
            Metric("ISP", info.Isp ?? T("Not available"));
            Metric("Wi-Fi standard", string.IsNullOrWhiteSpace(info.WifiStandard) ? T("Not available") : info.WifiStandard);
            Metric("Wi-Fi signal", string.IsNullOrWhiteSpace(info.WifiSignal) ? T("Not available") : info.WifiSignal);
            Metric("DNS response time", info.DnsResponseMs is double dns ? dns.ToString("0", culture) + " ms" : T("Not available"));
            Metric("VPN", Flag(info.Vpn, T));
            Metric("Expected speed", string.IsNullOrWhiteSpace(info.ExpectedSpeed) ? T("Not available") : info.ExpectedSpeed);
        }

        page.Y -= 8;
        Ensure(16);
        page = pages[^1];
        TextAt(page, Margin, page.Y, bold, 12, Text, T("Activity assessment"));
        page.Y -= 14;
        float gradeWidth = new[] { "Very good", "Good", "Satisfactory", "Limited", "Poor" }
            .Max(word => bold.Measure(T(word), 9));
        float scoreWidth = bold.Measure("5/5", 9);
        float gradeRight = Margin + ContentWidth;
        float scoreRight = gradeRight - gradeWidth - 16;
        foreach (var activity in net.Activities)
        {
            Ensure(12);
            page = pages[^1];
            string name = T(activity.ActivityKey);
            string score = activity.Rating + "/5";
            string grade = T(HealthStatusPresentation.ActivityWord(activity.Rating));
            var color = Rgb.FromHex(HealthStatusPresentation.ActivityColorHex(activity.Rating));
            TextAt(page, Margin, page.Y, regular, 9, Text,
                Truncate(regular, name, 9, scoreRight - scoreWidth - 16 - Margin));
            TextAt(page, scoreRight - bold.Measure(score, 9), page.Y, bold, 9, color, score);
            TextAt(page, gradeRight - bold.Measure(grade, 9), page.Y, bold, 9, color, grade);
            page.Y -= 12;
        }

        page.Y -= 6;
        foreach (var line in regular.Wrap(T("A short test is not documentation of long-term stability. Delay spikes: response time under load more than 40 ms above the reference before load. Connection interruption: a failed stability sample after a successful one."), 8, ContentWidth))
        {
            Ensure(11);
            TextAt(pages[^1], Margin, pages[^1].Y, regular, 8, Neutral, line);
            pages[^1].Y -= 11;
        }
    }

    private static string LocalValue(string? value, Func<string, string> T)
    {
        if (string.IsNullOrWhiteSpace(value)) return T("Not available");
        string translated = T(value);
        return translated;
    }

    private static void DrawCheckTable(
        List<PageBuilder> pages,
        IReadOnlyList<HealthCheckResult> checks,
        Func<string, string> T,
        Func<HealthCheckResult, string, string> F,
        PdfUnicodeFont regular,
        PdfUnicodeFont bold,
        Action<float> Ensure)
    {
        foreach (var check in checks)
        {
            var detail = regular.Wrap(F(check, "detail"), 8, ContentWidth - 150);
            float height = 11 + Math.Max(1, Math.Min(2, detail.Count)) * 8;
            Ensure(height + 1);
            var page = pages[^1];
            float top = page.Y;
            FillRect(page, Margin, top - height, ContentWidth, height, Light);
            FillRect(page, Margin, top - height, 3, height, ColorFor(check.Status));
            TextAt(page, Margin + 8, top - 9, bold, 8.5f, Text, Truncate(bold, T(check.DisplayNameKey), 8.5f, ContentWidth - 160));
            string status = T(HealthStatusPresentation.StatusKey(check.Status));
            TextAt(page, Margin + ContentWidth - 8 - bold.Measure(status, 8.5f), top - 9, bold, 8.5f, ColorFor(check.Status), status);
            float y = top - 17;
            foreach (var line in detail.Take(2))
            {
                TextAt(page, Margin + 8, y, regular, 8, Neutral, line);
                y -= 8;
            }
            page.Y = top - height - 1;
        }
    }

    private static void DrawFooter(
        PageBuilder page,
        HealthAssessmentSnapshot snapshot,
        string language,
        int number,
        int total,
        Func<string, string> T,
        PdfUnicodeFont regular)
    {
        StrokeLine(page, Margin, FooterTop + 18, ContentWidth, Border);
        TextAt(page, Margin, FooterTop + 8, regular, 8, Neutral, "MicroSystems  |  www.microsystems.one");
        string meta = snapshot.GeneratedAt.ToString(
            language == "no" ? "dd.MM.yyyy HH:mm:ss" : "dd MMM yyyy HH:mm:ss",
            ReportCulture(language))
            + "  ·  UpdateExpress " + snapshot.AppVersion
            + "  ·  " + snapshot.ReportId
            + "  ·  " + T("Page") + " " + number + " " + T("of") + " " + total;
        TextAt(page, Margin, FooterTop - 4, regular, 7.5f, Neutral, meta);
        var note = regular.Wrap(T("The report reflects the system state at the time of the completed checks. Missing or unavailable checks are not a confirmation of a healthy status."), 7, ContentWidth);
        float y = FooterTop - 14;
        foreach (var line in note.Take(2))
        {
            TextAt(page, Margin, y, regular, 7, Neutral, line);
            y -= 9;
        }
    }

    private static void DrawRing(PageBuilder page, float cx, float cy, float radius, int? value, string label, string valueText,
        PdfUnicodeFont regular, PdfUnicodeFont bold, bool muted = false)
    {
        Circle(page, cx, cy, radius, Border, 6);
        if (value is int v)
            Arc(page, cx, cy, radius, v / 100f, muted ? Neutral : ColorForScore(v), 6);
        float tw = bold.Measure(valueText, 11);
        TextAt(page, cx - tw / 2, cy - 3, bold, 11, Text, valueText);
        float lw = regular.Measure(label, 8);
        TextAt(page, cx - lw / 2, cy - radius - 14, regular, 8, Neutral, label);
    }

    private static void DrawBar(PageBuilder page, float x, float y, float w, float h, double fraction, Rgb color)
    {
        FillRect(page, x, y, w, h, Light);
        FillRect(page, x, y, (float)(w * Math.Clamp(fraction, 0, 1)), h, color);
    }

    private static void Circle(PageBuilder page, float cx, float cy, float r, Rgb color, float width)
    {
        page.Content.AppendFormat(CultureInfo.InvariantCulture,
            "{0:0.###} {1:0.###} {2:0.###} RG {3:0.##} w ", color.R, color.G, color.B, width);
        BezierCircle(page, cx, cy, r);
        page.Content.Append("S\n");
    }

    private static void Arc(PageBuilder page, float cx, float cy, float r, float fraction, Rgb color, float width)
    {
        fraction = Math.Clamp(fraction, 0, 1);
        if (fraction <= 0) return;
        page.Content.AppendFormat(CultureInfo.InvariantCulture,
            "{0:0.###} {1:0.###} {2:0.###} RG {3:0.##} w 1 J ", color.R, color.G, color.B, width);
        int steps = Math.Max(8, (int)(48 * fraction));
        double start = Math.PI / 2;
        double sweep = -2 * Math.PI * fraction;
        for (int i = 0; i <= steps; i++)
        {
            double a = start + sweep * i / steps;
            float x = cx + (float)(Math.Cos(a) * r);
            float y = cy + (float)(Math.Sin(a) * r);
            page.Content.AppendFormat(CultureInfo.InvariantCulture, "{0:0.##} {1:0.##} {2}\n", x, y, i == 0 ? "m" : "l");
        }
        page.Content.Append("S\n");
    }

    private static void BezierCircle(PageBuilder page, float cx, float cy, float r)
    {
        const float k = 0.5522847498f;
        float c = r * k;
        page.Content.AppendFormat(CultureInfo.InvariantCulture,
            "{0:0.##} {1:0.##} m {2:0.##} {3:0.##} {4:0.##} {5:0.##} {6:0.##} {7:0.##} c {8:0.##} {9:0.##} {10:0.##} {11:0.##} {12:0.##} {13:0.##} c {14:0.##} {15:0.##} {16:0.##} {17:0.##} {18:0.##} {19:0.##} c {20:0.##} {21:0.##} {22:0.##} {23:0.##} {24:0.##} {25:0.##} c\n",
            cx + r, cy,
            cx + r, cy + c, cx + c, cy + r, cx, cy + r,
            cx - c, cy + r, cx - r, cy + c, cx - r, cy,
            cx - r, cy - c, cx - c, cy - r, cx, cy - r,
            cx + c, cy - r, cx + r, cy - c, cx + r, cy);
    }

    private static void FillRect(PageBuilder page, float x, float y, float w, float h, Rgb color) =>
        page.Content.AppendFormat(CultureInfo.InvariantCulture,
            "{0:0.###} {1:0.###} {2:0.###} rg {3:0.##} {4:0.##} {5:0.##} {6:0.##} re f\n",
            color.R, color.G, color.B, x, y, w, h);

    private static void StrokeLine(PageBuilder page, float x, float y, float w, Rgb color) =>
        page.Content.AppendFormat(CultureInfo.InvariantCulture,
            "{0:0.###} {1:0.###} {2:0.###} RG 0.6 w {3:0.##} {4:0.##} m {5:0.##} {4:0.##} l S\n",
            color.R, color.G, color.B, x, y, x + w);

    private static void TextAt(PageBuilder page, float x, float y, PdfUnicodeFont font, float size, Rgb color, string text)
    {
        string resource = font.BaseName.Contains("Bold", StringComparison.Ordinal) ? "/F2" : "/F1";
        page.Content.AppendFormat(CultureInfo.InvariantCulture,
            "BT {0} {1:0.##} Tf {2:0.###} {3:0.###} {4:0.###} rg {5:0.##} {6:0.##} Td <{7}> Tj ET\n",
            resource, size, color.R, color.G, color.B, x, y, font.Encode(text ?? ""));
    }

    private static void WritePdf(
        string filename,
        IReadOnlyList<string> pageContents,
        PdfUnicodeFont regular,
        PdfUnicodeFont bold,
        string title,
        HealthAssessmentSnapshot snapshot,
        HealthReportOptions options)
    {
        var objects = new List<byte[]> { Array.Empty<byte>() };
        int Add(byte[] data) { objects.Add(data); return objects.Count; }
        int AddText(string text) => Add(Encoding.ASCII.GetBytes(text));

        int regularFile = Add(Stream(regular.Bytes));
        int boldFile = Add(Stream(bold.Bytes));
        int regularDesc = AddText(Descriptor(regular, regularFile));
        int boldDesc = AddText(Descriptor(bold, boldFile));
        int regularCid = AddText(Cid(regular, regularDesc));
        int boldCid = AddText(Cid(bold, boldDesc));
        int regularUni = Add(Stream(Encoding.ASCII.GetBytes(regular.ToUnicodeCmap())));
        int boldUni = Add(Stream(Encoding.ASCII.GetBytes(bold.ToUnicodeCmap())));
        int font1 = AddText($"<< /Type /Font /Subtype /Type0 /BaseFont /{regular.BaseName} /Encoding /Identity-H /DescendantFonts [{regularCid} 0 R] /ToUnicode {regularUni} 0 R >>");
        int font2 = AddText($"<< /Type /Font /Subtype /Type0 /BaseFont /{bold.BaseName} /Encoding /Identity-H /DescendantFonts [{boldCid} 0 R] /ToUnicode {boldUni} 0 R >>");

        var kids = new List<int>();
        int pagesId = 0;
        foreach (var pageContent in pageContents)
        {
            var contentBytes = Encoding.ASCII.GetBytes(pageContent);
            int streamId = Add(Stream(contentBytes));
            int pageId = AddText("PAGE_PLACEHOLDER");
            kids.Add(pageId);
            objects[pageId - 1] = Encoding.ASCII.GetBytes(
                string.Format(CultureInfo.InvariantCulture,
                    "<< /Type /Page /Parent PAGES_PLACEHOLDER /MediaBox [0 0 {0:0.##} {1:0.##}] /Resources << /Font << /F1 {2} 0 R /F2 {3} 0 R >> >> /Contents {4} 0 R >>",
                    PageWidth, PageHeight, font1, font2, streamId));
        }

        pagesId = AddText($"<< /Type /Pages /Kids [{string.Join(' ', kids.Select(id => $"{id} 0 R"))}] /Count {kids.Count} >>");
        for (int i = 0; i < objects.Count; i++)
        {
            string text = Encoding.ASCII.GetString(objects[i]);
            if (text.Contains("PAGES_PLACEHOLDER", StringComparison.Ordinal))
                objects[i] = Encoding.ASCII.GetBytes(text.Replace("PAGES_PLACEHOLDER", pagesId + " 0 R"));
        }

        string author = options.IncludeIdentifyingInformation ? "MicroSystems" : "MicroSystems";
        int info = AddText($"<< /Title ({Escape(title)}) /Author ({Escape(author)}) /Creator (UpdateExpress Health Report 2.0) /Producer (UpdateExpress) >>");
        int catalog = AddText($"<< /Type /Catalog /Pages {pagesId} 0 R >>");

        using var file = new FileStream(filename, FileMode.Create, FileAccess.Write, FileShare.None);
        void W(string value) { var bytes = Encoding.ASCII.GetBytes(value); file.Write(bytes); }
        W("%PDF-1.4\n");
        var offsets = new List<long> { 0 };
        for (int n = 0; n < objects.Count; n++)
        {
            offsets.Add(file.Position);
            W($"{n + 1} 0 obj\n");
            file.Write(objects[n]);
            W("\nendobj\n");
        }
        long xref = file.Position;
        W($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        for (int i = 1; i < offsets.Count; i++) W($"{offsets[i]:0000000000} 00000 n \n");
        W($"trailer\n<< /Size {objects.Count + 1} /Root {catalog} 0 R /Info {info} 0 R >>\nstartxref\n{xref}\n%%EOF\n");
    }

    private static byte[] Stream(byte[] content)
    {
        using var buffer = new MemoryStream();
        var header = Encoding.ASCII.GetBytes($"<< /Length {content.Length} >>\nstream\n");
        buffer.Write(header);
        buffer.Write(content);
        buffer.Write(Encoding.ASCII.GetBytes("\nendstream"));
        return buffer.ToArray();
    }

    private static string Descriptor(PdfUnicodeFont font, int fileId) =>
        string.Format(CultureInfo.InvariantCulture,
            "<< /Type /FontDescriptor /FontName /{0} /Flags 32 /FontBBox [{1}] /ItalicAngle 0 /Ascent {2} /Descent {3} /CapHeight {2} /StemV 80 /FontFile2 {4} 0 R >>",
            font.BaseName, string.Join(' ', font.BBox.Select(n => n.ToString(CultureInfo.InvariantCulture))), font.Ascent, font.Descent, fileId);

    private static string Cid(PdfUnicodeFont font, int descId) =>
        $"<< /Type /Font /Subtype /CIDFontType2 /BaseFont /{font.BaseName} /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> /FontDescriptor {descId} 0 R /DW 500 /W {font.WidthsArray()} /CIDToGIDMap /Identity >>";

    private static string Escape(string value) => value.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");

    private static Rgb ColorFor(HealthCheckStatus status) => Rgb.FromHex(HealthStatusPresentation.ColorHex(status));
    private static Rgb ColorForScore(int score) => score >= 80 ? Success : score >= 60 ? Warning : Critical;
    private static Rgb ColorForOverall(HealthOverallStatus status) => status switch
    {
        HealthOverallStatus.Optimal or HealthOverallStatus.Good => Success,
        HealthOverallStatus.FollowUp or HealthOverallStatus.CheckIncomplete => Warning,
        HealthOverallStatus.ActionRequired or HealthOverallStatus.Critical => Critical,
        _ => Neutral
    };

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
        return language == "no" ? date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) : date.ToString("dd MMM yyyy", CultureInfo.GetCultureInfo("en-GB"));
    }

    private static CultureInfo ReportCulture(string language) =>
        CultureInfo.GetCultureInfo(language == "no" ? "nb-NO" : "en-GB");

    private static string FormatDate(DateTime value, CultureInfo culture) =>
        culture.Name.StartsWith("nb", StringComparison.OrdinalIgnoreCase)
            ? value.ToString("dd.MM.yyyy HH:mm:ss", culture)
            : value.ToString("dd MMM yyyy HH:mm:ss", culture);

    private static string FormatUptime(TimeSpan up, string language)
    {
        if (language == "no")
            return $"{(int)up.TotalHours} timer og {up.Minutes} minutter";
        return $"{(int)up.TotalHours} hours and {up.Minutes} minutes";
    }

    private static string FormatBytes(long bytes, CultureInfo culture)
    {
        double gb = bytes / (1024d * 1024d * 1024d);
        return gb >= 1024 ? (gb / 1024).ToString("0.##", culture) + " TB" : gb.ToString("0.#", culture) + " GB";
    }

    private static string FormatMs(double? ms, CultureInfo culture, Func<string, string> T) =>
        ms is double value ? value.ToString("0.#", culture) + " ms" : T("Not available");

    private static string Flag(bool? value, Func<string, string> T) =>
        value is null ? T("Not available") : value.Value ? T("On") : T("Off");

    private static HealthStatusInputs ToInputs(HealthStatusReport report) =>
        new("—", "—", null, null, new Dictionary<string, bool?>(), Array.Empty<UpdateExpress.Models.UpdateEntry>(),
            0, Array.Empty<DriveHealthInfo>(), null, null,
            new WindowsSupportReader.Result(report.PcInfo?.WindowsVersion ?? "", "", "unknown", ""),
            null, false, false, report.PcInfo, null, null, report.IncludesInternetTest,
            report.Identity.MachineTag);
}
