using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace UpdateExpress.Services.Pdf;

/// <summary>
/// Embedded TrueType font for PDF Identity-H text. Inter is the primary face.
/// Missing glyphs fall back to a readable ASCII substitute instead of '?'.
/// </summary>
internal sealed class PdfUnicodeFont
{
    private readonly byte[] _bytes;
    private readonly Dictionary<int, ushort> _cmap;
    private readonly ushort[] _advances;
    private readonly int _unitsPerEm;
    private readonly short _xMin, _yMin, _xMax, _yMax;
    private readonly short _ascent, _descent;
    private readonly Dictionary<ushort, char> _used = new();

    public string BaseName { get; }
    public byte[] Bytes => _bytes;

    private PdfUnicodeFont(string baseName, byte[] bytes)
    {
        BaseName = baseName;
        _bytes = bytes;
        var tables = ReadTables(bytes);
        _unitsPerEm = ReadU16(bytes, tables["head"] + 18);
        _xMin = ReadI16(bytes, tables["head"] + 36);
        _yMin = ReadI16(bytes, tables["head"] + 38);
        _xMax = ReadI16(bytes, tables["head"] + 40);
        _yMax = ReadI16(bytes, tables["head"] + 42);
        _ascent = ReadI16(bytes, tables["hhea"] + 4);
        _descent = ReadI16(bytes, tables["hhea"] + 6);
        int glyphs = ReadU16(bytes, tables["maxp"] + 4);
        int metrics = ReadU16(bytes, tables["hhea"] + 34);
        _advances = ReadAdvances(bytes, tables["hmtx"], glyphs, metrics);
        _cmap = ReadCmap(bytes, tables["cmap"]);
        _used[0] = '\0';
    }

    public static PdfUnicodeFont Load(string resourceName, string baseName)
    {
        var assembly = typeof(PdfUnicodeFont).Assembly;
        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException("Missing embedded font " + resourceName);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return new PdfUnicodeFont(baseName, buffer.ToArray());
    }

    public static PdfUnicodeFont LoadInterRegular() =>
        Load("UpdateExpress.Assets.Fonts.Inter-Regular.ttf", "Inter-Regular");

    public static PdfUnicodeFont LoadInterBold() =>
        Load("UpdateExpress.Assets.Fonts.Inter-Bold.ttf", "Inter-Bold");

    public ushort Glyph(char c)
    {
        if (_cmap.TryGetValue(c, out ushort gid) && gid != 0)
        {
            _used[gid] = c;
            return gid;
        }

        string? fallback = Fallback(c);
        if (fallback is not null)
            return Glyph(fallback[0]);

        _used[0] = '\0';
        return 0;
    }

    public string Encode(string text)
    {
        var sb = new StringBuilder(text.Length * 4);
        foreach (char c in text)
        {
            if (GlyphAvailable(c) || Fallback(c) is null)
            {
                sb.Append(Glyph(c).ToString("X4"));
                continue;
            }

            foreach (char f in Fallback(c)!)
                sb.Append(Glyph(f).ToString("X4"));
        }
        return sb.ToString();
    }

    public float Measure(string text, float size)
    {
        float width = 0;
        foreach (char c in text)
        {
            if (GlyphAvailable(c) || Fallback(c) is null)
            {
                width += Advance(Glyph(c));
                continue;
            }

            foreach (char f in Fallback(c)!)
                width += Advance(Glyph(f));
        }
        return width * size / 1000f;
    }

    public IReadOnlyList<string> Wrap(string text, float size, float maxWidth)
    {
        var lines = new List<string>();
        string remaining = (text ?? "").Replace('\n', ' ').Trim();
        if (remaining.Length == 0) return lines;
        while (remaining.Length > 0)
        {
            if (Measure(remaining, size) <= maxWidth)
            {
                lines.Add(remaining);
                break;
            }

            int cut = remaining.Length;
            while (cut > 1 && Measure(remaining[..cut], size) > maxWidth)
                cut--;
            int space = remaining.LastIndexOf(' ', Math.Max(1, cut - 1));
            if (space >= cut / 3) cut = space;
            lines.Add(remaining[..cut].TrimEnd());
            remaining = remaining[cut..].TrimStart();
        }
        return lines;
    }

    public string WidthsArray()
    {
        int count = _advances.Length;
        var sb = new StringBuilder();
        sb.Append("[0 [");
        for (int i = 0; i < count; i++)
        {
            if (i > 0) sb.Append(' ');
            sb.Append(Advance(i).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
        }
        sb.Append("]]");
        return sb.ToString();
    }

    public string ToUnicodeCmap()
    {
        var sb = new StringBuilder();
        sb.Append("/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n");
        sb.Append("/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n");
        sb.Append("/CMapName /Adobe-Identity-UCS def\n/CMapType 2 def\n");
        sb.Append("1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n");
        var pairs = _used.Where(p => p.Key != 0).OrderBy(p => p.Key).ToList();
        sb.Append(pairs.Count).Append(" beginbfchar\n");
        foreach (var pair in pairs)
            sb.Append('<').Append(pair.Key.ToString("X4")).Append("> <").Append(((int)pair.Value).ToString("X4")).Append(">\n");
        sb.Append("endbfchar\nendcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n");
        return sb.ToString();
    }

    public int UnitsPerEm => _unitsPerEm;
    public int Ascent => Scale(_ascent);
    public int Descent => Scale(_descent);
    public int[] BBox => new[] { Scale(_xMin), Scale(_yMin), Scale(_xMax), Scale(_yMax) };

    private bool GlyphAvailable(char c) => _cmap.TryGetValue(c, out ushort gid) && gid != 0;

    private float Advance(int gid)
    {
        if (gid < 0 || gid >= _advances.Length) return 500;
        return _advances[gid] * 1000f / _unitsPerEm;
    }

    private int Scale(short value) => (int)Math.Round(value * 1000.0 / _unitsPerEm);

    private static string? Fallback(char c) => c switch
    {
        '≥' => ">=",
        '≤' => "<=",
        '–' or '—' => "-",
        '•' => "-",
        '…' => "...",
        '“' or '”' => "\"",
        '‘' or '’' => "'",
        _ => null
    };

    private static Dictionary<string, int> ReadTables(byte[] bytes)
    {
        int count = ReadU16(bytes, 4);
        var tables = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < count; i++)
        {
            int entry = 12 + i * 16;
            string tag = Encoding.ASCII.GetString(bytes, entry, 4);
            int offset = (int)ReadU32(bytes, entry + 8);
            tables[tag] = offset;
        }
        return tables;
    }

    private static ushort[] ReadAdvances(byte[] bytes, int offset, int glyphs, int metrics)
    {
        var advances = new ushort[glyphs];
        ushort last = 0;
        for (int i = 0; i < glyphs; i++)
        {
            if (i < metrics)
            {
                last = ReadU16(bytes, offset + i * 4);
                advances[i] = last;
            }
            else advances[i] = last;
        }
        return advances;
    }

    private static Dictionary<int, ushort> ReadCmap(byte[] bytes, int cmap)
    {
        int tables = ReadU16(bytes, cmap + 2);
        int chosen = -1;
        for (int i = 0; i < tables; i++)
        {
            int rec = cmap + 4 + i * 8;
            int platform = ReadU16(bytes, rec);
            int encoding = ReadU16(bytes, rec + 2);
            int offset = (int)ReadU32(bytes, rec + 4);
            if (platform == 3 && encoding == 1) chosen = cmap + offset;
            if (platform == 3 && encoding == 10) { chosen = cmap + offset; break; }
            if (chosen < 0 && platform == 0) chosen = cmap + offset;
        }
        if (chosen < 0) throw new InvalidOperationException("The Inter font has no usable cmap.");
        int format = ReadU16(bytes, chosen);
        return format switch
        {
            4 => ReadCmap4(bytes, chosen),
            12 => ReadCmap12(bytes, chosen),
            _ => throw new InvalidOperationException("Unsupported cmap format " + format)
        };
    }

    private static Dictionary<int, ushort> ReadCmap4(byte[] bytes, int offset)
    {
        var map = new Dictionary<int, ushort>();
        int segCount = ReadU16(bytes, offset + 6) / 2;
        int endCodes = offset + 14;
        int startCodes = endCodes + 2 + segCount * 2;
        int idDelta = startCodes + segCount * 2;
        int idRange = idDelta + segCount * 2;
        for (int i = 0; i < segCount; i++)
        {
            int end = ReadU16(bytes, endCodes + i * 2);
            int start = ReadU16(bytes, startCodes + i * 2);
            short delta = ReadI16(bytes, idDelta + i * 2);
            int range = ReadU16(bytes, idRange + i * 2);
            for (int c = start; c <= end && c != 0xFFFF; c++)
            {
                ushort gid;
                if (range == 0) gid = (ushort)((c + delta) & 0xFFFF);
                else
                {
                    int glyphOffset = idRange + i * 2 + range + (c - start) * 2;
                    gid = ReadU16(bytes, glyphOffset);
                    if (gid != 0) gid = (ushort)((gid + delta) & 0xFFFF);
                }
                map[c] = gid;
            }
        }
        return map;
    }

    private static Dictionary<int, ushort> ReadCmap12(byte[] bytes, int offset)
    {
        var map = new Dictionary<int, ushort>();
        int groups = (int)ReadU32(bytes, offset + 12);
        for (int i = 0; i < groups; i++)
        {
            int g = offset + 16 + i * 12;
            int start = (int)ReadU32(bytes, g);
            int end = (int)ReadU32(bytes, g + 4);
            int gid = (int)ReadU32(bytes, g + 8);
            for (int c = start; c <= end; c++)
                map[c] = (ushort)(gid + (c - start));
        }
        return map;
    }

    private static ushort ReadU16(byte[] bytes, int offset) => BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(offset, 2));
    private static short ReadI16(byte[] bytes, int offset) => BinaryPrimitives.ReadInt16BigEndian(bytes.AsSpan(offset, 2));
    private static uint ReadU32(byte[] bytes, int offset) => BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(offset, 4));
}
