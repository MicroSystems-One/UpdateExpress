using System.Globalization;
using System.IO;
using System.Text;

namespace UpdateExpress.Services;

/// <summary>
/// Multi-page A4 Helsesjekk PDF using WinAnsi Helvetica.
/// Page order: PC information → Health Check status → Internet test (optional).
/// Colours match PC Assist chrome: canvas #F7F7F7, accent #005FB8, critical #C62828,
/// good #008B68, warning #B7791F, card white with light border.
/// </summary>
internal static class HealthStatusPdfReport
{
    private const float PageWidth = 595f;
    private const float PageHeight = 842f;
    private const float Margin = 40f;
    private const float ContentWidth = PageWidth - Margin * 2;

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

    private static readonly Rgb Canvas = Rgb.FromHex("F7F7F7");
    private static readonly Rgb Accent = Rgb.FromHex("005FB8");
    private static readonly Rgb TextDark = Rgb.FromHex("1C1C1C");
    private static readonly Rgb TextMuted = Rgb.FromHex("5D5D5D");
    private static readonly Rgb Critical = Rgb.FromHex("C62828");
    private static readonly Rgb Good = Rgb.FromHex("008B68");
    private static readonly Rgb Warning = Rgb.FromHex("B7791F");
    private static readonly Rgb Unknown = Rgb.FromHex("9099A6");
    private static readonly Rgb Card = Rgb.FromHex("FFFFFF");
    private static readonly Rgb Border = Rgb.FromHex("E5E5E5");

    private sealed class PageBuilder
    {
        public StringBuilder Content { get; } = new();
        public float Y { get; set; } = PageHeight - Margin;
    }

    public static void Write(string filename, HealthStatusReport report, string language)
    {
        string T(string key) => AppLanguage.ForLanguage(key, language);
        string Tf(string key, params object[] args) => AppLanguage.FormatLanguage(key, language, args);

        string FormatItem(HealthStatusItem item, string field)
        {
            string key = field switch
            {
                "status" => item.StatusKey,
                "detail" => item.DetailKey,
                "recommendation" => item.RecommendationKey ?? "",
                _ => item.TitleKey
            };
            object[]? args = field switch
            {
                "detail" => item.DetailArgs,
                "recommendation" => item.RecommendationArgs,
                _ => null
            };
            if (string.IsNullOrEmpty(key)) return "";
            return args is { Length: > 0 } ? Tf(key, args) : T(key);
        }

        string FormatRec(HealthRecommendation rec) =>
            rec.Args is { Length: > 0 } ? Tf(rec.Key, rec.Args) : T(rec.Key);

        var pages = new List<PageBuilder>();

        void NewPage()
        {
            pages.Add(new PageBuilder());
            var page = pages[^1];
            FillRect(page, 0, 0, PageWidth, PageHeight, Canvas);
            FillRect(page, 0, PageHeight - 8, PageWidth, 8, Accent);
            page.Y = PageHeight - Margin - 4;
        }

        void EnsureSpace(float need)
        {
            var page = pages[^1];
            if (page.Y - need >= Margin + 24) return;
            NewPage();
            TextAt(pages[^1], Margin, pages[^1].Y, "Helvetica", 9, TextMuted,
                Safe(T("Update Express") + " — " + T("Health Check status") + " (" + T("continued") + ")"));
            pages[^1].Y -= 18;
        }

        // —— Page 1: PC information ——
        NewPage();
        {
            var page = pages[^1];
            TextAt(page, Margin, page.Y, "Helvetica-Bold", 14, Accent, Safe(T("PC information")));
            page.Y -= 22;

            if (report.PcInfo is { } pc)
            {
                foreach (var section in pc.Sections)
                {
                    EnsureSpace(28 + section.Fields.Count * 14);
                    page = pages[^1];
                    TextAt(page, Margin, page.Y, "Helvetica-Bold", 11, TextDark, Safe(T(section.TitleKey)));
                    page.Y -= 4;
                    StrokeLine(page, Margin, page.Y, ContentWidth, Border);
                    page.Y -= 14;
                    foreach (var field in section.Fields)
                    {
                        EnsureSpace(16);
                        page = pages[^1];
                        TextAt(page, Margin, page.Y, "Helvetica", 10, TextMuted, Safe(T(field.LabelKey)));
                        TextAt(page, Margin + 200, page.Y, "Helvetica", 10, TextDark, Safe(field.Value));
                        page.Y -= 14;
                    }
                    page.Y -= 8;
                }
            }
            else
            {
                TextAt(page, Margin, page.Y, "Helvetica", 10, TextMuted,
                    Safe(T("PC information was not collected for this report.")));
                page.Y -= 16;
            }
        }

        // —— Page 2: Health Check status ——
        NewPage();
        {
            var page = pages[^1];
            TextAt(page, Margin, page.Y, "Helvetica-Bold", 14, Accent,
                Safe(T("Update Express") + " — " + T("Health Check status")));
            page.Y -= 18;
            TextAt(page, Margin, page.Y, "Helvetica", 9, TextMuted,
                Safe(T("Generated") + ": " + report.GeneratedAt.ToString("yyyy-MM-dd HH:mm:ss zzz")));
            page.Y -= 16;

            FillRect(page, Margin, page.Y - 52, ContentWidth, 56, Card);
            StrokeRect(page, Margin, page.Y - 52, ContentWidth, 56, Border);
            float idY = page.Y - 14;
            TextAt(page, Margin + 10, idY, "Helvetica-Bold", 10, TextDark,
                Safe(T("Device name") + ": " + report.Identity.DeviceName));
            idY -= 14;
            TextAt(page, Margin + 10, idY, "Helvetica", 10, TextDark,
                Safe(T("Local IP") + ": " + report.Identity.LocalIp));
            idY -= 14;
            string wan = string.IsNullOrWhiteSpace(report.Identity.WanIp)
                ? T("Unavailable")
                : report.Identity.WanIp!;
            TextAt(page, Margin + 10, idY, "Helvetica", 10, TextDark, Safe(T("WAN IP") + ": " + wan));
            page.Y -= 68;

            var scoreColor = report.OverallScore >= 80 ? Good
                : report.OverallScore >= 50 ? Warning
                : Critical;
            FillRect(page, Margin, page.Y - 28, ContentWidth, 32, Card);
            StrokeRect(page, Margin, page.Y - 28, ContentWidth, 32, Border);
            TextAt(page, Margin + 10, page.Y - 12, "Helvetica-Bold", 12, scoreColor,
                Safe(T("Overall score") + ": " + report.OverallScore + " / 100"));
            page.Y -= 44;

            foreach (var item in report.Items)
            {
                string title = FormatItem(item, "title");
                string status = FormatItem(item, "status");
                string detail = FormatItem(item, "detail");
                string recommendation = FormatItem(item, "recommendation");
                var levelColor = item.Level switch
                {
                    HealthStatusLevel.Good => Good,
                    HealthStatusLevel.Warning => Warning,
                    HealthStatusLevel.Critical => Critical,
                    _ => Unknown
                };

                var detailLines = Wrap(detail, 88).ToList();
                var recLines = string.IsNullOrWhiteSpace(recommendation)
                    ? new List<string>()
                    : Wrap(T("Recommendation") + ": " + recommendation, 88).ToList();
                float blockHeight = 36 + detailLines.Count * 12 + recLines.Count * 12;
                EnsureSpace(blockHeight + 8);

                page = pages[^1];
                float top = page.Y;
                float boxH = blockHeight;
                FillRect(page, Margin, top - boxH, ContentWidth, boxH, Card);
                StrokeRect(page, Margin, top - boxH, ContentWidth, boxH, Border);
                FillRect(page, Margin, top - boxH, 4, boxH, levelColor);

                float textY = top - 14;
                TextAt(page, Margin + 12, textY, "Helvetica-Bold", 10, TextDark, Safe(title));
                TextAt(page, Margin + ContentWidth - 12 - EstimateWidth(status, 10), textY,
                    "Helvetica-Bold", 10, levelColor, Safe(status));
                textY -= 14;
                foreach (var line in detailLines)
                {
                    TextAt(page, Margin + 12, textY, "Helvetica", 9, TextMuted, Safe(line));
                    textY -= 12;
                }
                foreach (var line in recLines)
                {
                    TextAt(page, Margin + 12, textY, "Helvetica-Bold", 9,
                        item.IsCritical ? Critical : Warning, Safe(line));
                    textY -= 12;
                }
                page.Y = top - boxH - 8;
            }

            if (report.Improvements is { Count: > 0 })
            {
                EnsureSpace(40);
                page = pages[^1];
                TextAt(page, Margin, page.Y, "Helvetica-Bold", 11, TextDark,
                    Safe(T("Recommendations to reach 100/100")));
                page.Y -= 16;
                foreach (var rec in report.Improvements)
                {
                    var lines = Wrap("• " + FormatRec(rec), 88).ToList();
                    EnsureSpace(lines.Count * 12 + 4);
                    page = pages[^1];
                    foreach (var line in lines)
                    {
                        TextAt(page, Margin, page.Y, "Helvetica", 9, TextMuted, Safe(line));
                        page.Y -= 12;
                    }
                    page.Y -= 2;
                }
            }
        }

        // —— Page 3: Internet test (optional) ——
        if (report.InternetTest is { } net)
        {
            NewPage();
            var page = pages[^1];
            TextAt(page, Margin, page.Y, "Helvetica-Bold", 14, Accent, Safe(T("Internet test")));
            page.Y -= 18;
            TextAt(page, Margin, page.Y, "Helvetica", 9, TextMuted,
                Safe(T("Users sharing this network") + ": " + net.EmployeeCount));
            page.Y -= 16;

            var netScoreColor = net.Score >= 80 ? Good : net.Score >= 50 ? Warning : Critical;
            FillRect(page, Margin, page.Y - 28, ContentWidth, 32, Card);
            StrokeRect(page, Margin, page.Y - 28, ContentWidth, 32, Border);
            TextAt(page, Margin + 10, page.Y - 12, "Helvetica-Bold", 12, netScoreColor,
                Safe(T("Internet performance score") + ": " + net.Score + " / 100 — " + T(net.StatusKey)));
            page.Y -= 44;

            TextAt(page, Margin, page.Y, "Helvetica", 10, TextDark,
                Safe(net.DetailArgs is { Length: > 0 }
                    ? Tf(net.DetailKey, net.DetailArgs)
                    : T(net.DetailKey)));
            page.Y -= 18;

            void Metric(string label, string value)
            {
                EnsureSpace(16);
                page = pages[^1];
                TextAt(page, Margin, page.Y, "Helvetica", 10, TextMuted, Safe(T(label)));
                TextAt(page, Margin + 220, page.Y, "Helvetica", 10, TextDark, Safe(value));
                page.Y -= 14;
            }

            Metric("Download", net.DownloadMbps is double d ? $"{d:0.##} Mbps" : "—");
            Metric("Upload", net.UploadMbps is double u ? $"{u:0.##} Mbps" : "—");
            Metric("Idle ping", FormatMs(net.IdlePingMs));
            Metric("Download latency", FormatMs(net.DownloadLatencyMs));
            Metric("Upload latency", FormatMs(net.UploadLatencyMs));
            Metric("Jitter", FormatMs(net.JitterMs));
            Metric("Packet loss", net.LossPercent is double loss ? $"{loss:0.#} %" : "—");
            Metric("Disconnects", net.DisconnectCount.ToString(CultureInfo.InvariantCulture));
            Metric("Spikes", net.SpikeCount.ToString(CultureInfo.InvariantCulture));
            page.Y -= 8;

            TextAt(page, Margin, page.Y, "Helvetica-Bold", 11, TextDark, Safe(T("Activity guidance")));
            page.Y -= 16;
            foreach (var activity in net.Activities)
            {
                string guidance = activity.GuidanceArgs is { Length: > 0 }
                    ? Tf(activity.GuidanceKey, activity.GuidanceArgs)
                    : T(activity.GuidanceKey);
                var lines = Wrap(T(activity.ActivityKey) + " (" + activity.Rating + "/5): " + guidance, 88).ToList();
                EnsureSpace(lines.Count * 12 + 4);
                page = pages[^1];
                foreach (var line in lines)
                {
                    TextAt(page, Margin, page.Y, "Helvetica", 9, TextMuted, Safe(line));
                    page.Y -= 12;
                }
                page.Y -= 2;
            }

            if (net.Recommendations.Count > 0)
            {
                page.Y -= 6;
                EnsureSpace(20);
                page = pages[^1];
                TextAt(page, Margin, page.Y, "Helvetica-Bold", 11, TextDark,
                    Safe(T("Recommendations to reach 100/100")));
                page.Y -= 16;
                foreach (var rec in net.Recommendations)
                {
                    var lines = Wrap("• " + FormatRec(rec), 88).ToList();
                    EnsureSpace(lines.Count * 12 + 4);
                    page = pages[^1];
                    foreach (var line in lines)
                    {
                        TextAt(page, Margin, page.Y, "Helvetica", 9, TextMuted, Safe(line));
                        page.Y -= 12;
                    }
                    page.Y -= 2;
                }
            }
        }

        EnsureSpace(30);
        {
            var page = pages[^1];
            TextAt(page, Margin, page.Y, "Helvetica", 8, TextMuted,
                Safe(T("MicroSystems") + " | www.microsystems.one"));
        }

        WritePdf(filename, pages.Select(p => p.Content.ToString()).ToList());
    }

    private static string FormatMs(double? ms) =>
        ms is double value ? $"{value:0.#} ms" : "—";

    private static void FillRect(PageBuilder page, float x, float y, float w, float h, Rgb color)
    {
        page.Content.AppendFormat(CultureInfo.InvariantCulture,
            "{0:0.###} {1:0.###} {2:0.###} rg {3:0.##} {4:0.##} {5:0.##} {6:0.##} re f\n",
            color.R, color.G, color.B, x, y, w, h);
    }

    private static void StrokeRect(PageBuilder page, float x, float y, float w, float h, Rgb color)
    {
        page.Content.AppendFormat(CultureInfo.InvariantCulture,
            "{0:0.###} {1:0.###} {2:0.###} RG 0.6 w {3:0.##} {4:0.##} {5:0.##} {6:0.##} re S\n",
            color.R, color.G, color.B, x, y, w, h);
    }

    private static void StrokeLine(PageBuilder page, float x, float y, float w, Rgb color)
    {
        page.Content.AppendFormat(CultureInfo.InvariantCulture,
            "{0:0.###} {1:0.###} {2:0.###} RG 0.5 w {3:0.##} {4:0.##} m {5:0.##} {4:0.##} l S\n",
            color.R, color.G, color.B, x, y, x + w);
    }

    private static void TextAt(PageBuilder page, float x, float y, string font, float size, Rgb color, string text)
    {
        string resource = font.Contains("Bold", StringComparison.Ordinal) ? "/F2" : "/F1";
        page.Content.AppendFormat(CultureInfo.InvariantCulture,
            "BT {0} {1:0.##} Tf {2:0.###} {3:0.###} {4:0.###} rg {5:0.##} {6:0.##} Td ({7}) Tj ET\n",
            resource, size, color.R, color.G, color.B, x, y, PdfLiteral(text));
    }

    private static float EstimateWidth(string text, float size) =>
        Math.Min(ContentWidth * 0.45f, Safe(text).Length * size * 0.5f);

    private static string Safe(string? value)
    {
        var b = new StringBuilder();
        foreach (var c in value ?? "")
        {
            if (c is '\r' or '\n' or '\t') { b.Append(' '); continue; }
            if (c < 32) continue;
            b.Append(c switch
            {
                '–' or '—' => '-',
                '‘' or '’' => '\'',
                '“' or '”' => '"',
                '•' => '-',
                '…' => '.',
                '€' => 'E',
                _ when c <= 255 => c,
                _ => '?'
            });
        }
        return b.ToString();
    }

    private static string PdfLiteral(string value) =>
        Safe(value).Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");

    private static IEnumerable<string> Wrap(string? text, int max)
    {
        var remaining = Safe(text).Trim();
        if (remaining.Length == 0) yield break;
        while (remaining.Length > max)
        {
            int breakAt = remaining.LastIndexOf(' ', max);
            if (breakAt < max / 2) breakAt = max;
            yield return remaining[..breakAt].TrimEnd();
            remaining = remaining[breakAt..].TrimStart();
        }
        if (remaining.Length > 0) yield return remaining;
    }

    private static void WritePdf(string filename, IReadOnlyList<string> pageContents)
    {
        var objects = new List<byte[]> { Array.Empty<byte>(), Array.Empty<byte>() };
        objects.Add(Encoding.ASCII.GetBytes("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"));
        objects.Add(Encoding.ASCII.GetBytes("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding /WinAnsiEncoding >>"));
        var kids = new List<int>();
        foreach (var pageContent in pageContents)
        {
            var contentBytes = Encoding.Latin1.GetBytes(pageContent);
            int pageId = objects.Count + 1;
            int streamId = pageId + 1;
            kids.Add(pageId);
            objects.Add(Encoding.ASCII.GetBytes(
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {PageWidth:0} {PageHeight:0}] /Resources << /Font << /F1 3 0 R /F2 4 0 R >> >> /Contents {streamId} 0 R >>"));
            using var buffer = new MemoryStream();
            void Put(string t) { var bytes = Encoding.ASCII.GetBytes(t); buffer.Write(bytes); }
            Put($"<< /Length {contentBytes.Length} >>\nstream\n");
            buffer.Write(contentBytes);
            Put("endstream");
            objects.Add(buffer.ToArray());
        }
        objects[0] = Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages 2 0 R >>");
        objects[1] = Encoding.ASCII.GetBytes($"<< /Type /Pages /Kids [{string.Join(' ', kids.Select(id => $"{id} 0 R"))}] /Count {kids.Count} >>");

        using var file = new FileStream(filename, FileMode.Create, FileAccess.Write, FileShare.None);
        void W(string value) { var bytes = Encoding.ASCII.GetBytes(value); file.Write(bytes); }
        W("%PDF-1.4\n");
        var offsets = new List<long>();
        for (int n = 0; n < objects.Count; n++)
        {
            offsets.Add(file.Position);
            W($"{n + 1} 0 obj\n");
            file.Write(objects[n]);
            W("\nendobj\n");
        }
        long xref = file.Position;
        W($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets) W($"{offset:0000000000} 00000 n \n");
        W($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
    }
}
