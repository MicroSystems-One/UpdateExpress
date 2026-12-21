using System.Globalization;
using System.IO;
using System.Text;

namespace UpdateExpress.Services;

/// <summary>
/// 1–2 page A4 Helsesjekk status PDF using WinAnsi Helvetica.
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

        var pages = new List<PageBuilder> { new() };
        void EnsureSpace(float need)
        {
            var page = pages[^1];
            if (page.Y - need >= Margin + 24) return;
            pages.Add(new PageBuilder());
            DrawChrome(pages[^1], report, language, continued: true);
        }

        void DrawChrome(PageBuilder page, HealthStatusReport source, string lang, bool continued)
        {
            // Canvas background
            FillRect(page, 0, 0, PageWidth, PageHeight, Canvas);
            // Top accent bar
            FillRect(page, 0, PageHeight - 8, PageWidth, 8, Accent);

            page.Y = PageHeight - Margin - 4;
            TextAt(page, Margin, page.Y, "Helvetica-Bold", 14, Accent,
                Safe(T("Update Express") + " — " + T("Health Check status")));
            page.Y -= 18;
            TextAt(page, Margin, page.Y, "Helvetica", 9, TextMuted,
                Safe(T("Generated") + ": " + source.GeneratedAt.ToString("yyyy-MM-dd HH:mm:ss zzz")
                     + (continued ? "  (" + T("continued") + ")" : "")));
            page.Y -= 16;

            // Device identity block — first thing after the title so the machine is clear.
            FillRect(page, Margin, page.Y - 52, ContentWidth, 56, Card);
            StrokeRect(page, Margin, page.Y - 52, ContentWidth, 56, Border);
            float idY = page.Y - 14;
            TextAt(page, Margin + 10, idY, "Helvetica-Bold", 10, TextDark, Safe(T("Device name") + ": " + source.Identity.DeviceName));
            idY -= 14;
            TextAt(page, Margin + 10, idY, "Helvetica", 10, TextDark, Safe(T("Local IP") + ": " + source.Identity.LocalIp));
            idY -= 14;
            string wan = string.IsNullOrWhiteSpace(source.Identity.WanIp)
                ? T("Unavailable")
                : source.Identity.WanIp!;
            TextAt(page, Margin + 10, idY, "Helvetica", 10, TextDark, Safe(T("WAN IP") + ": " + wan));
            page.Y -= 68;

            // Overall score
            var scoreColor = source.OverallScore >= 80 ? Good
                : source.OverallScore >= 50 ? Warning
                : Critical;
            FillRect(page, Margin, page.Y - 28, ContentWidth, 32, Card);
            StrokeRect(page, Margin, page.Y - 28, ContentWidth, 32, Border);
            TextAt(page, Margin + 10, page.Y - 12, "Helvetica-Bold", 12, scoreColor,
                Safe(T("Overall score") + ": " + source.OverallScore + " / 100"));
            page.Y -= 44;
        }

        DrawChrome(pages[0], report, language, continued: false);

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

            var page = pages[^1];
            float top = page.Y;
            float boxH = blockHeight;
            FillRect(page, Margin, top - boxH, ContentWidth, boxH, Card);
            StrokeRect(page, Margin, top - boxH, ContentWidth, boxH, Border);
            // Left severity stripe
            FillRect(page, Margin, top - boxH, 4, boxH, levelColor);

            float textY = top - 14;
            TextAt(page, Margin + 12, textY, "Helvetica-Bold", 10, TextDark, Safe(title));
            TextAt(page, Margin + ContentWidth - 12 - EstimateWidth(status, 10), textY, "Helvetica-Bold", 10, levelColor, Safe(status));
            textY -= 14;
            foreach (var line in detailLines)
            {
                TextAt(page, Margin + 12, textY, "Helvetica", 9, TextMuted, Safe(line));
                textY -= 12;
            }
            foreach (var line in recLines)
            {
                TextAt(page, Margin + 12, textY, "Helvetica-Bold", 9, item.IsCritical ? Critical : Warning, Safe(line));
                textY -= 12;
            }
            page.Y = top - boxH - 8;
        }

        if (report.CriticalItems.Count > 0)
        {
            EnsureSpace(40);
            var page = pages[^1];
            TextAt(page, Margin, page.Y, "Helvetica-Bold", 11, Critical,
                Safe(T("Critical findings") + ": " + report.CriticalItems.Count));
            page.Y -= 16;
        }

        EnsureSpace(30);
        {
            var page = pages[^1];
            TextAt(page, Margin, page.Y, "Helvetica", 8, TextMuted,
                Safe(T("MicroSystems") + " | www.microsystems.one"));
        }

        WritePdf(filename, pages.Select(p => p.Content.ToString()).ToList());
    }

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
