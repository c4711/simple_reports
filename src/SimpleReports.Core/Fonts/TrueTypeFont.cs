using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SimpleReports.Fonts
{
    /// <summary>
    /// Minimal TrueType reader (architecture §8.2): advance widths (no kerning, no shaping), cmap
    /// formats 4 and 12, and the vertical metrics needed for GDI's line height at 600 dpi (AD25).
    /// </summary>
    internal sealed class TrueTypeFont
    {
        private const int ReferenceDpi = 600;

        private readonly ushort[] _advances;
        private readonly Dictionary<int, int> _glyphs;
        private readonly Dictionary<int, (int Ascent, int Descent)> _vdmx;

        private TrueTypeFont(
            int unitsPerEm, short hheaAscender, short hheaDescender, short hheaLineGap, ushort winAscent, ushort winDescent,
            ushort[] advances, Dictionary<int, int> glyphs, Dictionary<int, (int, int)> vdmx, FontNames names)
        {
            UnitsPerEm = unitsPerEm;
            HheaAscender = hheaAscender;
            HheaDescender = hheaDescender;
            HheaLineGap = hheaLineGap;
            WinAscent = winAscent;
            WinDescent = winDescent;
            _advances = advances;
            _glyphs = glyphs;
            _vdmx = vdmx;
            Names = names;
        }

        public int UnitsPerEm { get; }
        public short HheaAscender { get; }
        public short HheaDescender { get; }
        public short HheaLineGap { get; }
        public ushort WinAscent { get; }
        public ushort WinDescent { get; }
        public FontNames Names { get; }

        public static TrueTypeFont Load(byte[] data)
        {
            var tables = ReadTableDirectory(data);
            int head = Table(tables, "head").Offset;
            int unitsPerEm = U16(data, head + 18);

            int hhea = Table(tables, "hhea").Offset;
            short ascender = S16(data, hhea + 4);
            short descender = S16(data, hhea + 6);
            short lineGap = S16(data, hhea + 8);
            int numberOfHMetrics = U16(data, hhea + 34);

            int hmtx = Table(tables, "hmtx").Offset;
            var advances = new ushort[numberOfHMetrics];
            for (int i = 0; i < numberOfHMetrics; i++) advances[i] = (ushort)U16(data, hmtx + 4 * i);

            int os2 = Table(tables, "OS/2").Offset;
            ushort winAscent = (ushort)U16(data, os2 + 74);
            ushort winDescent = (ushort)U16(data, os2 + 76);

            var glyphs = ReadCmap(data, Table(tables, "cmap").Offset);
            var vdmx = tables.TryGetValue("VDMX", out var v) ? ReadVdmx(data, v.Offset) : new Dictionary<int, (int, int)>();
            FontNames names = ReadNames(data, tables);

            return new TrueTypeFont(unitsPerEm, ascender, descender, lineGap, winAscent, winDescent, advances, glyphs, vdmx, names);
        }

        /// <summary>Reads only the naming information (for font folder scans) without parsing the whole font.</summary>
        public static FontNames ReadNames(Stream stream)
        {
            byte[] header = ReadAt(stream, 0, 12);
            int count = U16(header, 4);
            byte[] directory = ReadAt(stream, 12, 16 * count);
            var tables = new Dictionary<string, (int Offset, int Length)>(StringComparer.Ordinal);
            for (int i = 0; i < count; i++)
            {
                string tag = Encoding.ASCII.GetString(directory, 16 * i, 4);
                tables[tag] = ((int)U32(directory, 16 * i + 8), (int)U32(directory, 16 * i + 12));
            }

            // Assemble a sparse buffer holding just the 'name' and 'OS/2' tables at their real offsets.
            int size = 0;
            foreach (string tag in new[] { "name", "OS/2" })
                if (tables.TryGetValue(tag, out var t)) size = Math.Max(size, t.Offset + t.Length);
            var data = new byte[size];
            foreach (string tag in new[] { "name", "OS/2" })
                if (tables.TryGetValue(tag, out var t))
                    Buffer.BlockCopy(ReadAt(stream, t.Offset, t.Length), 0, data, t.Offset, t.Length);
            return ReadNames(data, tables);
        }

        /// <summary>Advance width of one code point in font units; unmapped code points use glyph 0.</summary>
        public int Advance(int codePoint)
        {
            int glyph = _glyphs.TryGetValue(codePoint, out int g) ? g : 0;
            return _advances[Math.Min(glyph, _advances.Length - 1)];
        }

        /// <summary>Width of a string in pt at the given size (unhinted advance widths, K2).</summary>
        public double Measure(string text, double size)
        {
            long units = 0;
            for (int i = 0; i < text.Length; i++)
            {
                int cp = text[i];
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    cp = char.ConvertToUtf32(text[i], text[i + 1]);
                    i++;
                }
                units += Advance(cp);
            }
            return units * size / UnitsPerEm;
        }

        /// <summary>
        /// Ascent and line height in pt like GDI at 600 dpi (AD25): ascent and descent from VDMX for the
        /// pixel size, otherwise from winAscent/winDescent rounded up; plus GDI's external leading.
        /// </summary>
        public (double Ascent, double LineHeight) LineMetrics(double size)
        {
            int ppem = (int)Math.Round(size * ReferenceDpi / 72.0, MidpointRounding.AwayFromZero);
            int ascent, descent;
            if (_vdmx.TryGetValue(ppem, out var v))
            {
                ascent = v.Ascent;
                descent = v.Descent;
            }
            else
            {
                ascent = (int)Math.Ceiling((double)WinAscent * ppem / UnitsPerEm);
                descent = (int)Math.Ceiling((double)WinDescent * ppem / UnitsPerEm);
            }
            int hheaHeight = HheaAscender - HheaDescender + HheaLineGap;
            int externalLeading = Math.Max(0, (int)Math.Round((double)(hheaHeight - (WinAscent + WinDescent)) * ppem / UnitsPerEm, MidpointRounding.AwayFromZero));
            double toPt = 72.0 / ReferenceDpi;
            return (ascent * toPt, (ascent + descent + externalLeading) * toPt);
        }

        // ------------------------------------------------------------------ tables

        private static Dictionary<string, (int Offset, int Length)> ReadTableDirectory(byte[] data)
        {
            uint version = U32(data, 0);
            if (version != 0x00010000 && version != 0x74727565) // 'true'
                throw new InvalidDataException("Not a TrueType font (CFF outlines and collections are not supported).");
            int count = U16(data, 4);
            var tables = new Dictionary<string, (int, int)>(StringComparer.Ordinal);
            for (int i = 0; i < count; i++)
            {
                int entry = 12 + 16 * i;
                string tag = Encoding.ASCII.GetString(data, entry, 4);
                tables[tag] = ((int)U32(data, entry + 8), (int)U32(data, entry + 12));
            }
            return tables;
        }

        private static (int Offset, int Length) Table(Dictionary<string, (int Offset, int Length)> tables, string tag)
        {
            if (!tables.TryGetValue(tag, out var t)) throw new InvalidDataException("The font has no '" + tag + "' table.");
            return t;
        }

        private static Dictionary<int, int> ReadCmap(byte[] data, int cmap)
        {
            int count = U16(data, cmap + 2);
            int format4 = -1, format12 = -1;
            for (int i = 0; i < count; i++)
            {
                int platform = U16(data, cmap + 4 + 8 * i);
                int encoding = U16(data, cmap + 6 + 8 * i);
                int offset = cmap + (int)U32(data, cmap + 8 + 8 * i);
                int format = U16(data, offset);
                if (platform == 3 && encoding == 10 && format == 12) format12 = offset;
                else if (platform == 3 && (encoding == 1 || encoding == 0) && format == 4 && format4 < 0) format4 = offset;
            }

            var map = new Dictionary<int, int>();
            if (format12 >= 0)
            {
                uint groups = U32(data, format12 + 12);
                for (uint g = 0; g < groups; g++)
                {
                    int p = format12 + 16 + (int)g * 12;
                    uint start = U32(data, p), end = U32(data, p + 4), glyph = U32(data, p + 8);
                    for (uint c = start; c <= end && c <= 0x10FFFF; c++) map[(int)c] = (int)(glyph + c - start);
                }
                return map;
            }
            if (format4 < 0) throw new InvalidDataException("The font has no Unicode cmap (format 4 or 12).");

            int s = format4;
            int segX2 = U16(data, s + 6);
            int segments = segX2 / 2;
            int ends = s + 14, starts = s + 16 + segX2, deltas = s + 16 + 2 * segX2, rangeOffsets = s + 16 + 3 * segX2;
            for (int k = 0; k < segments; k++)
            {
                int end = U16(data, ends + 2 * k), start = U16(data, starts + 2 * k);
                short delta = S16(data, deltas + 2 * k);
                int rangeOffset = U16(data, rangeOffsets + 2 * k);
                for (int c = start; c <= end && c != 0xFFFF; c++)
                {
                    int glyph;
                    if (rangeOffset == 0)
                    {
                        glyph = (c + delta) & 0xFFFF;
                    }
                    else
                    {
                        int p = rangeOffsets + 2 * k + rangeOffset + 2 * (c - start);
                        glyph = U16(data, p);
                        if (glyph != 0) glyph = (glyph + delta) & 0xFFFF;
                    }
                    map[c] = glyph;
                }
            }
            return map;
        }

        /// <summary>VDMX: per pixel height, the yMax/yMin GDI uses for a 1:1 aspect ratio.</summary>
        private static Dictionary<int, (int, int)> ReadVdmx(byte[] data, int vdmx)
        {
            var result = new Dictionary<int, (int, int)>();
            int numRatios = U16(data, vdmx + 4);
            int ratios = vdmx + 6;
            int offsets = ratios + 4 * numRatios;
            for (int r = 0; r < numRatios; r++)
            {
                int x = data[ratios + 4 * r + 1], yStart = data[ratios + 4 * r + 2], yEnd = data[ratios + 4 * r + 3];
                bool matches = x == 0 || (yStart <= x && x <= yEnd);
                if (!matches) continue;
                int group = vdmx + U16(data, offsets + 2 * r);
                int recs = U16(data, group);
                for (int i = 0; i < recs; i++)
                {
                    int e = group + 4 + 6 * i;
                    int yPel = U16(data, e);
                    result[yPel] = (S16(data, e + 2), -S16(data, e + 4));
                }
                break;
            }
            return result;
        }

        private static FontNames ReadNames(byte[] data, Dictionary<string, (int Offset, int Length)> tables)
        {
            string? family = null, subfamily = null, typoFamily = null, typoSubfamily = null;
            if (tables.TryGetValue("name", out var nameTable))
            {
                int n = nameTable.Offset;
                int count = U16(data, n + 2);
                int strings = n + U16(data, n + 4);
                for (int i = 0; i < count; i++)
                {
                    int r = n + 6 + 12 * i;
                    int platform = U16(data, r), encoding = U16(data, r + 2), language = U16(data, r + 4), nameId = U16(data, r + 6);
                    int length = U16(data, r + 8), offset = U16(data, r + 10);
                    string? text = null;
                    if (platform == 3 && (encoding == 1 || encoding == 0) && language == 0x409)
                        text = Encoding.BigEndianUnicode.GetString(data, strings + offset, length);
                    else if (platform == 1 && encoding == 0 && language == 0)
                        text = Encoding.ASCII.GetString(data, strings + offset, length);
                    if (text == null) continue;
                    bool windows = platform == 3;
                    switch (nameId)
                    {
                        case 1: if (family == null || windows) family = text; break;
                        case 2: if (subfamily == null || windows) subfamily = text; break;
                        case 16: if (typoFamily == null || windows) typoFamily = text; break;
                        case 17: if (typoSubfamily == null || windows) typoSubfamily = text; break;
                    }
                }
            }

            bool bold = false, italic = false;
            if (tables.TryGetValue("OS/2", out var os2))
            {
                int fsSelection = U16(data, os2.Offset + 62);
                italic = (fsSelection & 0x01) != 0;
                bold = (fsSelection & 0x20) != 0;
            }
            return new FontNames(family ?? "", typoFamily, bold, italic);
        }

        private static byte[] ReadAt(Stream stream, long offset, int length)
        {
            var buffer = new byte[length];
            stream.Position = offset;
            int read = 0;
            while (read < length)
            {
                int n = stream.Read(buffer, read, length - read);
                if (n == 0) throw new EndOfStreamException();
                read += n;
            }
            return buffer;
        }

        private static int U16(byte[] d, int p) => (d[p] << 8) | d[p + 1];

        private static short S16(byte[] d, int p) => (short)((d[p] << 8) | d[p + 1]);

        private static uint U32(byte[] d, int p) => ((uint)d[p] << 24) | ((uint)d[p + 1] << 16) | ((uint)d[p + 2] << 8) | d[p + 3];
    }

    internal sealed class FontNames
    {
        public FontNames(string family, string? typographicFamily, bool bold, bool italic)
        {
            Family = family;
            TypographicFamily = typographicFamily;
            Bold = bold;
            Italic = italic;
        }

        /// <summary>Name ID 1 (the GDI family name, e.g. "Arial").</summary>
        public string Family { get; }

        /// <summary>Name ID 16, when present.</summary>
        public string? TypographicFamily { get; }

        public bool Bold { get; }
        public bool Italic { get; }
    }
}
