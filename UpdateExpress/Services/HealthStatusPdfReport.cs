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

    private static readonly Rgb Blue = Rgb.FromHex("005FB8");
    private static readonly Rgb Success = Rgb.FromHex("107C41");
    private static readonly Rgb Warning = Rgb.FromHex("CA5010");
    private static readonly Rgb Critical = Rgb.FromHex("C42B1C");
    private static readonly Rgb Neutral = Rgb.FromHex("616161");
    private static readonly Rgb Text = Rgb.FromHex("242424");
    private static readonly Rgb Light = Rgb.FromHex("F1F5F9");
    private static readonly Rgb Border = Rgb.FromHex("E2E8F0");
    private static readonly Rgb Page = Rgb.FromHex("FFFFFF");
    private static readonly Rgb Card = Rgb.FromHex("FFFFFF");
    private static readonly Rgb Unknown = Rgb.FromHex("8A8A8A");
    private const float RightEdge = PageWidth - Margin;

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

        var screen = HealthScreenPresentation.Build(snapshot, language);

        NewPage();
        DrawSummary(pages, snapshot, screen, options, language, culture, T, Tf, F, regular, bold, Ensure);

        if (options.Kind == HealthReportKind.Extended)
        {
            pages[^1].Y -= 10;
            Ensure(22);
            TextAt(pages[^1], Margin, pages[^1].Y, bold, 16, Text, screen.DetailChecksHeading);
            pages[^1].Y -= 20;
            DrawCheckTable(pages, screen.DetailChecks, regular, bold, Ensure);
            pages[^1].Y -= 10;
            Ensure(22);
            DrawSystem(pages, snapshot, screen, options, language, culture, T, F, regular, bold, Ensure);
            if (options.IncludeInternetTest && snapshot.Internet is not null && screen.Internet is not null)
            {
                pages[^1].Y -= 10;
                Ensure(22);
                DrawInternet(pages, snapshot, screen.Internet, language, culture, T, Tf, regular, bold, Ensure);
            }
            DrawHistory(pages, language, culture, T, regular, bold, Ensure);
            DrawClosing(pages, screen, options, regular, bold, Ensure, includeBrief: true);
        }
        else
        {
            DrawClosing(pages, screen, options, regular, bold, Ensure, includeBrief: false);
        }

        for (int i = 0; i < pages.Count; i++)
            DrawFooter(pages[i], snapshot, language, i + 1, pages.Count, T, regular);

        WritePdf(filename, pages.Select(p => p.Content.ToString()).ToList(), regular, bold,
            HealthReportPrivacy.MetadataTitle(options, language), snapshot, options);
    }

    private static void DrawSummary(
        List<PageBuilder> pages,
        HealthAssessmentSnapshot snapshot,
        HealthScreenPresentation.Screen screen,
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
        const float qrSize = 88f;
        float qrTop = page.Y + 10f;
        DrawHealthQr(page, RightEdge - qrSize, qrTop - qrSize, qrSize, snapshot, options);
        float headerWidth = ContentWidth - qrSize - 10f;
        TextAt(page, Margin, page.Y, bold, 22, Text, screen.ReportTitle);
        page.Y -= 16;
        foreach (var line in regular.Wrap(screen.IdentityLine, 9, headerWidth))
        {
            TextAt(page, Margin, page.Y, regular, 9, Neutral, line);
            page.Y -= 12;
        }
        page.Y -= 2;
        if (options.Kind == HealthReportKind.Standard && options.IncludeSystemInformation)
        {
            DrawIdentityPair(pages, snapshot, T, regular, Ensure, RightEdge - qrSize - 8f);
            page = pages[^1];
        }
        TextAt(page, Margin, page.Y, bold, 11, Rgb.FromHex(screen.OverallColorHex), screen.OverallStatus);
        page.Y -= 22;
        float qrBottom = qrTop - qrSize;
        if (page.Y > qrBottom - 6f)
            page.Y = qrBottom - 6f;

        float ringY = page.Y - 52;
        DrawRing(page, Margin + 70, ringY, 40, screen.ScoreRing.Value, screen.ScoreRing.Label,
            screen.ScoreRing.ValueText, regular, bold, Rgb.FromHex(screen.ScoreRing.ColorHex));
        DrawRing(page, Margin + ContentWidth / 2, ringY, 40, screen.CoverageRing.Value, screen.CoverageRing.Label,
            screen.CoverageRing.ValueText, regular, bold, Rgb.FromHex(screen.CoverageRing.ColorHex));
        DrawRing(page, Margin + ContentWidth - 70, ringY, 40, screen.InternetRing.Value, screen.InternetRing.Label,
            screen.InternetRing.ValueText, regular, bold, Rgb.FromHex(screen.InternetRing.ColorHex));
        page.Y = ringY - 78;

        TextAt(page, Margin, page.Y, regular, 9, Text, screen.CompletedText);
        page.Y -= 13;
        foreach (var line in regular.Wrap(screen.CountsText, 9, ContentWidth))
        {
            TextAt(page, Margin, page.Y, regular, 9, Text, line);
            page.Y -= 12;
        }
        page.Y -= 6;

        foreach (var category in screen.Categories)
        {
            Ensure(14);
            page = pages[^1];
            TextAt(page, Margin, page.Y, regular, 9, Neutral, category.Name);
            TextRight(page, RightEdge, page.Y, bold, 9, Text, category.Score);
            page.Y -= 13;
        }

        DrawReadings(pages, screen, regular, bold, Ensure);

        page.Y -= 6;
        Ensure(16);
        page = pages[^1];
        TextAt(page, Margin, page.Y, bold, 12, Text, screen.CompactChecksHeading);
        page.Y -= 14;
        float columnWidth = ContentWidth / 2 - 10;
        for (int i = 0; i < screen.CompactChecks.Count; i += 2)
        {
            Ensure(13);
            page = pages[^1];
            DrawCompactCheck(page, Margin, page.Y, columnWidth, screen.CompactChecks[i], regular, bold);
            if (i + 1 < screen.CompactChecks.Count)
                DrawCompactCheck(page, Margin + ContentWidth / 2 + 10, page.Y, columnWidth, screen.CompactChecks[i + 1], regular, bold);
            page.Y -= 13;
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
        Action<float> Ensure,
        float rightEdge = RightEdge)
    {
        void Line(string label, string value)
        {
            Ensure(13);
            var page = pages[^1];
            TextAt(page, Margin, page.Y, regular, 9, Neutral, T(label));
            float valueWidth = Math.Max(80f, rightEdge - Margin - 200f);
            var shown = regular.Wrap(string.IsNullOrWhiteSpace(value) ? "—" : value, 9, valueWidth);
            TextRight(page, rightEdge, page.Y, regular, 9, Text, shown.FirstOrDefault() ?? "—");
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
        HealthScreenPresentation.Screen screen,
        PdfUnicodeFont regular,
        PdfUnicodeFont bold,
        Action<float> Ensure)
    {
        if (screen.Readings.Count == 0) return;

        Ensure(16);
        var page = pages[^1];
        TextAt(page, Margin, page.Y, bold, 12, Text, screen.ReadingsHeading);
        page.Y -= 14;
        const float nameWidth = 150f;
        const float statusWidth = 118f;
        float valueX = Margin + nameWidth;
        float valueWidth = ContentWidth - nameWidth - statusWidth - 8;
        foreach (var reading in screen.Readings)
        {
            Ensure(13);
            page = pages[^1];
            TextAt(page, Margin, page.Y, regular, 9, Neutral, Truncate(regular, reading.Name, 9, nameWidth - 6));
            TextAt(page, valueX, page.Y, regular, 9, Text, Truncate(regular, reading.Value, 9, valueWidth));
            TextRight(page, RightEdge, page.Y, bold, 9, Rgb.FromHex(reading.StatusColorHex), reading.Status);
            page.Y -= 12;
        }
    }

    private static void DrawCompactCheck(PageBuilder page, float x, float y, float width,
        HealthScreenPresentation.CheckRow check, PdfUnicodeFont regular, PdfUnicodeFont bold)
    {
        float statusWidth = bold.Measure(check.Status, 8);
        float nameWidth = Math.Max(36, width - statusWidth - 8);
        TextAt(page, x, y, regular, 8, Text, Truncate(regular, check.Title, 8, nameWidth));
        TextRight(page, x + width, y, bold, 8, Rgb.FromHex(check.StatusColorHex), check.Status);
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
        HealthScreenPresentation.Screen screen,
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
        TextAt(page, Margin, page.Y, bold, 16, Text, screen.SystemHeading);
        page.Y -= 18;

        const float labelWidth = 190f;
        void Row(string label, string value)
        {
            Ensure(13);
            page = pages[^1];
            string shownLabel = T(label);
            TextAt(page, Margin, page.Y, regular, 9, Neutral, Truncate(regular, shownLabel, 9, labelWidth - 8));
            var lines = regular.Wrap(string.IsNullOrWhiteSpace(value) ? "—" : value, 9, ContentWidth - labelWidth);
            TextRight(page, RightEdge, page.Y, regular, 9, Text, lines.FirstOrDefault() ?? "—");
            page.Y -= 12;
            foreach (var extra in lines.Skip(1))
            {
                Ensure(12);
                page = pages[^1];
                TextRight(page, RightEdge, page.Y, regular, 9, Text, extra);
                page.Y -= 12;
            }
        }

        void DrawField(HealthScreenPresentation.FieldRow field)
        {
            Ensure(13);
            page = pages[^1];
            TextAt(page, Margin, page.Y, regular, 9, Neutral, Truncate(regular, field.Label, 9, labelWidth - 8));
            var lines = regular.Wrap(string.IsNullOrWhiteSpace(field.Value) ? "—" : field.Value, 9, ContentWidth - labelWidth);
            TextRight(page, RightEdge, page.Y, regular, 9, Text, lines.FirstOrDefault() ?? "—");
            page.Y -= 12;
            foreach (var extra in lines.Skip(1))
            {
                Ensure(12);
                page = pages[^1];
                TextRight(page, RightEdge, page.Y, regular, 9, Text, extra);
                page.Y -= 12;
            }
            if (field.ShowBar)
            {
                pages[^1].Y -= 2;
                DrawBar(pages[^1], Margin, pages[^1].Y - 4, ContentWidth, 6, field.BarPercent / 100.0, Rgb.FromHex(field.BarColorHex));
                pages[^1].Y -= 12;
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

        foreach (var section in screen.SystemSections)
        {
            if (string.IsNullOrWhiteSpace(section.Title))
                continue;
            page.Y -= 6;
            Ensure(16);
            page = pages[^1];
            TextAt(page, Margin, page.Y, bold, 12, Text, section.Title);
            page.Y -= 14;
            foreach (var field in section.Fields)
                DrawField(field);
        }
    }

    private static void DrawInternet(
        List<PageBuilder> pages,
        HealthAssessmentSnapshot snapshot,
        HealthScreenPresentation.InternetBlock internet,
        string language,
        CultureInfo culture,
        Func<string, string> T,
        Func<string, object[], string> Tf,
        PdfUnicodeFont regular,
        PdfUnicodeFont bold,
        Action<float> Ensure)
    {
        var page = pages[^1];
        TextAt(page, Margin, page.Y, bold, 16, Text, internet.Heading);
        page.Y -= 28;
        TextAt(page, Margin, page.Y, bold, 22, Rgb.FromHex(internet.ScoreColorHex), internet.ScoreText);
        page.Y -= 18;
        TextAt(page, Margin, page.Y, regular, 10, Neutral, internet.StatusText);
        page.Y -= 14;
        foreach (var line in regular.Wrap(internet.ScoreNote, 9, ContentWidth))
        {
            TextAt(page, Margin, page.Y, regular, 9, Neutral, line);
            page.Y -= 12;
        }
        page.Y -= 4;

        const float labelWidth = 230f;
        foreach (var metric in internet.Metrics)
        {
            Ensure(16);
            page = pages[^1];
            TextAt(page, Margin, page.Y, regular, 9, Neutral, Truncate(regular, metric.Label, 9, labelWidth - 8));
            var lines = regular.Wrap(metric.Value, 11, ContentWidth - labelWidth);
            TextRight(page, RightEdge, page.Y, regular, 11, Text, lines.FirstOrDefault() ?? "—");
            page.Y -= 14;
            foreach (var extra in lines.Skip(1))
            {
                Ensure(13);
                page = pages[^1];
                TextRight(page, RightEdge, page.Y, regular, 11, Text, extra);
                page.Y -= 13;
            }
        }

        page.Y -= 8;
        Ensure(16);
        page = pages[^1];
        TextAt(page, Margin, page.Y, bold, 12, Text, internet.ActivityHeading);
        page.Y -= 14;
        float gradeWidth = internet.Activities.Count == 0
            ? 48
            : internet.Activities.Max(activity => bold.Measure(activity.Grade, 9));
        float scoreWidth = bold.Measure("5/5", 11);
        float gradeRight = Margin + ContentWidth;
        float scoreRight = gradeRight - gradeWidth - 16;
        foreach (var activity in internet.Activities)
        {
            Ensure(13);
            page = pages[^1];
            string score = activity.Score;
            string grade = activity.Grade;
            var color = Rgb.FromHex(activity.ColorHex);
            TextAt(page, Margin, page.Y, regular, 9, Text,
                Truncate(regular, activity.Name, 9, scoreRight - scoreWidth - 16 - Margin));
            TextAt(page, scoreRight - bold.Measure(score, 11), page.Y, bold, 11, color, score);
            TextAt(page, gradeRight - bold.Measure(grade, 9), page.Y, bold, 9, color, grade);
            page.Y -= 13;
        }

        page.Y -= 6;
        foreach (var line in regular.Wrap(internet.StabilityNote, 8, ContentWidth))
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
        IReadOnlyList<HealthScreenPresentation.CheckRow> checks,
        PdfUnicodeFont regular,
        PdfUnicodeFont bold,
        Action<float> Ensure)
    {
        foreach (var check in checks)
        {
            var detail = string.IsNullOrWhiteSpace(check.Detail)
                ? new List<string>()
                : regular.Wrap(check.Detail, 8, ContentWidth - 24);
            int detailLines = detail.Count;
            float height = 16 + Math.Max(0, detailLines) * 10;
            Ensure(height + 2);
            var page = pages[^1];
            float top = page.Y;
            var color = Rgb.FromHex(check.StatusColorHex);
            FillRect(page, Margin, top - height, ContentWidth, height, Light);
            FillRect(page, Margin, top - height, 3, height, color);
            TextAt(page, Margin + 8, top - 12, bold, 9, Text, Truncate(bold, check.Title, 9, ContentWidth - 160));
            TextRight(page, RightEdge - 8, top - 12, bold, 9, color, check.Status);
            float y = top - 23;
            foreach (var line in detail)
            {
                TextAt(page, Margin + 8, y, regular, 8, Neutral, line);
                y -= 10;
            }
            page.Y = top - height - 2;
        }
    }

    private static void DrawHistory(
        List<PageBuilder> pages,
        string language,
        CultureInfo culture,
        Func<string, string> T,
        PdfUnicodeFont regular,
        PdfUnicodeFont bold,
        Action<float> Ensure)
    {
        IReadOnlyList<NetworkInternetHistoryEntry> entries;
        try { entries = NetworkInternetHistoryStore.List(); }
        catch { return; }
        if (entries.Count == 0) return;

        Ensure(28);
        var page = pages[^1];
        page.Y -= 8;
        TextAt(page, Margin, page.Y, bold, 12, Text, T("Last 5 measurements"));
        page.Y -= 14;

        float[] columns = [Margin, Margin + 118, Margin + 198, Margin + 278, RightEdge];
        TextAt(page, columns[0], page.Y, bold, 8, Neutral, T("When"));
        TextAt(page, columns[1], page.Y, bold, 8, Neutral, T("Download"));
        TextAt(page, columns[2], page.Y, bold, 8, Neutral, T("Upload"));
        TextAt(page, columns[3], page.Y, bold, 8, Neutral, Truncate(bold, T("Response time (without load)"), 8, RightEdge - 42 - columns[3]));
        TextRight(page, columns[4], page.Y, bold, 8, Neutral, T("Score"));
        page.Y -= 13;

        foreach (var entry in entries)
        {
            Ensure(13);
            page = pages[^1];
            string when = entry.At.ToLocalTime().ToString("yyyy-MM-dd HH:mm", culture);
            string down = entry.DownloadMbps is double downHist ? downHist.ToString("0.##", culture) : "—";
            string up = entry.UploadMbps is double upHist ? upHist.ToString("0.##", culture) : "—";
            string ping = entry.IdlePingMs is double pingMs ? pingMs.ToString("0.#", culture) + " ms" : "—";
            string score = entry.SharedScore?.ToString(CultureInfo.InvariantCulture)
                ?? entry.StabilityScore?.ToString(CultureInfo.InvariantCulture)
                ?? "—";
            TextAt(page, columns[0], page.Y, regular, 9, Neutral, when);
            TextAt(page, columns[1], page.Y, regular, 9, Text, down);
            TextAt(page, columns[2], page.Y, regular, 9, Text, up);
            TextAt(page, columns[3], page.Y, regular, 9, Text, ping);
            TextRight(page, columns[4], page.Y, bold, 9, Text, score);
            page.Y -= 12;
        }
    }

    private static void DrawClosing(
        List<PageBuilder> pages,
        HealthScreenPresentation.Screen screen,
        HealthReportOptions options,
        PdfUnicodeFont regular,
        PdfUnicodeFont bold,
        Action<float> Ensure,
        bool includeBrief)
    {
        Ensure(16);
        pages[^1].Y -= 8;
        if (includeBrief)
        {
            foreach (var line in regular.Wrap(screen.Disclaimer, 8, ContentWidth))
            {
                Ensure(11);
                TextAt(pages[^1], Margin, pages[^1].Y, regular, 8, Neutral, line);
                pages[^1].Y -= 11;
            }
            pages[^1].Y -= 8;
        }

        Ensure(16);
        TextAt(pages[^1], Margin, pages[^1].Y, bold, 12, Text, screen.BriefHeading);
        pages[^1].Y -= 14;
        if (options.IncludeRecommendations)
        {
            foreach (var rec in screen.Recommendations.Take(options.Kind == HealthReportKind.Standard ? 4 : 6))
            {
                foreach (var line in regular.Wrap(rec, 9, ContentWidth))
                {
                    Ensure(12);
                    TextAt(pages[^1], Margin, pages[^1].Y, regular, 9, Text, line);
                    pages[^1].Y -= 12;
                }
            }
        }
        if (!includeBrief) return;
        foreach (var line in regular.Wrap(screen.BriefText, 9, ContentWidth))
        {
            Ensure(12);
            TextAt(pages[^1], Margin, pages[^1].Y, regular, 9, Text, line);
            pages[^1].Y -= 12;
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
        PdfUnicodeFont regular, PdfUnicodeFont bold, Rgb color)
    {
        Circle(page, cx, cy, radius, Border, 6);
        if (value is int v)
            Arc(page, cx, cy, radius, v / 100f, color, 6);
        float valueSize = regular.Measure(valueText, 11) > radius * 1.6f ? 8 : 11;
        float tw = bold.Measure(valueText, valueSize);
        TextAt(page, cx - tw / 2, cy - 3, bold, valueSize, Text, valueText);
        float lw = regular.Measure(label, 8);
        if (lw > radius * 2.4f)
        {
            var lines = regular.Wrap(label, 8, radius * 2.4f);
            float ly = cy - radius - 14;
            foreach (var line in lines.Take(2))
            {
                float lineWidth = regular.Measure(line, 8);
                TextAt(page, cx - lineWidth / 2, ly, regular, 8, Neutral, line);
                ly -= 10;
            }
        }
        else
            TextAt(page, cx - lw / 2, cy - radius - 14, regular, 8, Neutral, label);
    }

    private static void TextRight(PageBuilder page, float right, float y, PdfUnicodeFont font, float size, Rgb color, string text) =>
        TextAt(page, right - font.Measure(text ?? "", size), y, font, size, color, text ?? "");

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

    private static void DrawHealthQr(
        PageBuilder page,
        float x,
        float y,
        float size,
        HealthAssessmentSnapshot snapshot,
        HealthReportOptions options)
    {
        string payload = HealthQrPayload.Build(snapshot, options.IncludeIdentifyingInformation);
        var modules = HealthQrCode.Modules(payload);
        int count = modules.GetLength(0);
        float module = size / count;
        FillRect(page, x, y, size, size, Page);
        for (int row = 0; row < count; row++)
        {
            for (int col = 0; col < count; col++)
            {
                if (!modules[row, col]) continue;
                float mx = x + col * module;
                float my = y + (count - 1 - row) * module;
                FillRect(page, mx, my, module, module, Text);
            }
        }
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
