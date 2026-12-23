using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SimpleReports.Fonts
{
    /// <summary>
    /// Minimal TrueType reader (architecture §8.2): advance widths, Format 0 kerning pairs ('kern'),
    /// cmap formats 4 and 12, and the vertical metrics needed for GDI's line height at 600 dpi (AD25).
    /// Reads single fonts (TTF) and the faces of a collection (TTC). Immutable after loading, so one
    /// instance serves every thread (the metrics cache of architecture §8.2).
    /// </summary>
    internal sealed class TrueTypeFont
    {
        private const int ReferenceDpi = 600;
        private const uint TtcTag = 0x74746366; // 'ttcf'

        /// <summary>Code points below this have their advance in an array (Latin, Greek, Cyrillic); the rest is a lookup.</summary>
        private const int DirectRange = 0x500;

        private readonly ushort[] _advances;
        private readonly Dictionary<int, int> _glyphs;
        private readonly Dictionary<int, (int Ascent, int Descent)> _vdmx;
        private readonly Dictionary<uint, short> _kern;

        /// <summary>Advance per code point below <see cref="DirectRange"/>; an unmapped one is stored as -1 - advance of glyph 0.</summary>
        private readonly int[] _direct;

        /// <summary>Glyph index per code point below <see cref="DirectRange"/> (0 when unmapped).</summary>
        private readonly int[] _directGlyph;

        private TrueTypeFont(
            int unitsPerEm, short hheaAscender, short hheaDescender, short hheaLineGap, ushort winAscent, ushort winDescent,
            ushort[] advances, Dictionary<int, int> glyphs, Dictionary<int, (int, int)> vdmx, Dictionary<uint, short> kern, FontNames names)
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
            _kern = kern;
            Names = names;
            _direct = new int[DirectRange];
            _directGlyph = new int[DirectRange];
            for (int cp = 0; cp < DirectRange; cp++)
            {
                if (_glyphs.TryGetValue(cp, out int g))
                {
                    _direct[cp] = AdvanceOfGlyph(g);
                    _directGlyph[cp] = g;
                }
                else
                {
                    _direct[cp] = -1 - AdvanceOfGlyph(0);
                    _directGlyph[cp] = 0;
                }
            }
        }

        public int UnitsPerEm { get; }
        public short HheaAscender { get; }
        public short HheaDescender { get; }
        public short HheaLineGap { get; }
        public ushort WinAscent { get; }
        public ushort WinDescent { get; }
        public FontNames Names { get; }

        /// <summary>Loads a font file; <paramref name="faceIndex"/> selects the face of a collection (TTC).</summary>
        public static TrueTypeFont Load(byte[] data, int faceIndex = 0)
        {
            var tables = ReadTableDirectory(data, FaceOffset(data, faceIndex));
            int head = Table(tables, "head").Offset;
            int unitsPerEm = U16(data, head + 18);
            if (unitsPerEm == 0) throw new InvalidDataException("The font has no unit size.");

            int hhea = Table(tables, "hhea").Offset;
            short ascender = S16(data, hhea + 4);
            short descender = S16(data, hhea + 6);
            short lineGap = S16(data, hhea + 8);
            int numberOfHMetrics = U16(data, hhea + 34);
            if (numberOfHMetrics == 0) throw new InvalidDataException("The font has no glyph widths.");

            int hmtx = Table(tables, "hmtx").Offset;
            var advances = new ushort[numberOfHMetrics];
            for (int i = 0; i < numberOfHMetrics; i++) advances[i] = (ushort)U16(data, hmtx + 4 * i);

            int os2 = Table(tables, "OS/2").Offset;
            ushort winAscent = (ushort)U16(data, os2 + 74);
            ushort winDescent = (ushort)U16(data, os2 + 76);

            var glyphs = ReadCmap(data, Table(tables, "cmap").Offset);
            var vdmx = tables.TryGetValue("VDMX", out var v) ? ReadVdmx(data, v.Offset) : new Dictionary<int, (int, int)>();
            var kern = tables.TryGetValue("kern", out var k) ? ReadKern(data, k.Offset, k.Length) : new Dictionary<uint, short>();
            FontNames names = ReadNames(data, tables);

            return new TrueTypeFont(unitsPerEm, ascender, descender, lineGap, winAscent, winDescent, advances, glyphs, vdmx, kern, names);
        }

        /// <summary>
        /// Reads only the naming information of every face (one for a TTF, several for a TTC) without parsing the
        /// whole file: for font folder scans.
        /// </summary>
        public static IReadOnlyList<FontNames> ReadFaceNames(Stream stream)
        {
            byte[] header = ReadAt(stream, 0, 12);
            if (U32(header, 0) != TtcTag) return new[] { ReadNames(stream, 0) };
            int count = (int)U32(header, 8);
            if (count <= 0 || count > 1000) throw new InvalidDataException("Invalid font collection header.");
            byte[] offsets = ReadAt(stream, 12, 4 * count);
            var result = new List<FontNames>(count);
            for (int i = 0; i < count; i++) result.Add(ReadNames(stream, U32(offsets, 4 * i)));
            return result;
        }

        private static FontNames ReadNames(Stream stream, long offset)
        {
            byte[] header = ReadAt(stream, offset, 12);
            CheckVersion(U32(header, 0));
            int count = U16(header, 4);
            byte[] directory = ReadAt(stream, offset + 12, 16 * count);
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

        /// <summary>
        /// One face of a font file as a standalone TrueType font: for a TTF the file itself, for a TTC the face's
        /// tables under a table directory of their own (for renderers that take single fonts, e.g. the PDF writer).
        /// </summary>
        public static byte[] ExtractFace(byte[] data, int faceIndex)
        {
            int face = FaceOffset(data, faceIndex);
            if (U32(data, 0) != TtcTag) return data;
            int count = U16(data, face + 4);
            int position = 12 + 16 * count;
            int total = position;
            for (int i = 0; i < count; i++) total += ((int)U32(data, face + 12 + 16 * i + 12) + 3) & ~3;
            var result = new byte[total];
            Buffer.BlockCopy(data, face, result, 0, 12);
            for (int i = 0; i < count; i++)
            {
                int e = face + 12 + 16 * i, r = 12 + 16 * i;
                int offset = (int)U32(data, e + 8), length = (int)U32(data, e + 12);
                Buffer.BlockCopy(data, e, result, r, 16);
                result[r + 8] = (byte)(position >> 24);
                result[r + 9] = (byte)(position >> 16);
                result[r + 10] = (byte)(position >> 8);
                result[r + 11] = (byte)position;
                Buffer.BlockCopy(data, offset, result, position, length);
                position += (length + 3) & ~3;
            }
            return result;
        }

        /// <summary>Name ID 4, the full font name (e.g. "Liberation Sans Bold"), of a single font; Windows English first.</summary>
        public static string ReadFullName(byte[] single) => ReadName(single, 0, 4);

        /// <summary>A record of the name table; <paramref name="face"/> is the offset of the font's table directory.</summary>
        internal static string ReadName(byte[] single, int face, int id)
        {
            string? windows = null, other = null;
            Dictionary<string, (int Offset, int Length)> tables = ReadTableDirectory(single, face);
            if (tables.TryGetValue("name", out var name))
            {
                int n = name.Offset;
                int count = U16(single, n + 2);
                int strings = n + U16(single, n + 4);
                for (int i = 0; i < count; i++)
                {
                    int r = n + 6 + 12 * i;
                    int platform = U16(single, r), encoding = U16(single, r + 2), language = U16(single, r + 4), nameId = U16(single, r + 6);
                    if (nameId != id) continue;
                    int length = U16(single, r + 8), offset = U16(single, r + 10);
                    if (platform == 3 && (encoding == 1 || encoding == 0) && language == 0x409)
                        windows = Encoding.BigEndianUnicode.GetString(single, strings + offset, length);
                    else if (platform == 1 && encoding == 0 && language == 0)
                        other = other ?? Encoding.ASCII.GetString(single, strings + offset, length);
                }
            }
            return windows ?? other ?? "";
        }

        /// <summary>
        /// A copy of a single font whose full name (name ID 4, every record) is <paramref name="fullName"/>. The new name
        /// table is appended and the table directory points to it; the glyphs and every other table are unchanged.
        /// </summary>
        public static byte[] WithFullName(byte[] single, string fullName)
        {
            if (U32(single, 0) == TtcTag) throw new ArgumentException("Not a single font.", nameof(single));
            int tableCount = U16(single, 4);
            int entry = -1;
            for (int i = 0; i < tableCount; i++)
                if (Encoding.ASCII.GetString(single, 12 + 16 * i, 4) == "name") entry = 12 + 16 * i;
            if (entry < 0) throw new InvalidDataException("The font has no 'name' table.");

            int n = (int)U32(single, entry + 8);
            int count = U16(single, n + 2);
            int strings = n + U16(single, n + 4);
            var records = new List<(int Platform, int Encoding, int Language, int NameId, byte[] Text)>(count);
            for (int i = 0; i < count; i++)
            {
                int r = n + 6 + 12 * i;
                int platform = U16(single, r), encoding = U16(single, r + 2), language = U16(single, r + 4), nameId = U16(single, r + 6);
                int length = U16(single, r + 8), offset = U16(single, r + 10);
                byte[] text;
                if (nameId == 4 && (platform == 0 || platform == 3)) text = Encoding.BigEndianUnicode.GetBytes(fullName);
                else if (nameId == 4 && platform == 1) text = Encoding.ASCII.GetBytes(fullName);
                else
                {
                    text = new byte[length];
                    Buffer.BlockCopy(single, strings + offset, text, 0, length);
                }
                records.Add((platform, encoding, language, nameId, text));
            }

            var table = new MemoryStream();
            void Put16(int v)
            {
                table.WriteByte((byte)(v >> 8));
                table.WriteByte((byte)v);
            }
            Put16(0);
            Put16(count);
            Put16(6 + 12 * count);
            int at = 0;
            foreach (var record in records)
            {
                Put16(record.Platform);
                Put16(record.Encoding);
                Put16(record.Language);
                Put16(record.NameId);
                Put16(record.Text.Length);
                Put16(at);
                at += record.Text.Length;
            }
            foreach (var record in records) table.Write(record.Text, 0, record.Text.Length);
            byte[] name = table.ToArray();

            int start = (single.Length + 3) & ~3;
            var result = new byte[start + ((name.Length + 3) & ~3)];
            Buffer.BlockCopy(single, 0, result, 0, single.Length);
            Buffer.BlockCopy(name, 0, result, start, name.Length);
            uint sum = 0;
            for (int p = start; p < result.Length; p += 4) sum += U32(result, p);
            Put32(result, entry + 4, sum);
            Put32(result, entry + 8, (uint)start);
            Put32(result, entry + 12, (uint)name.Length);
            return result;
        }

        internal static void Put32(byte[] d, int p, uint v)
        {
            d[p] = (byte)(v >> 24);
            d[p + 1] = (byte)(v >> 16);
            d[p + 2] = (byte)(v >> 8);
            d[p + 3] = (byte)v;
        }

        /// <summary>Advance width of one code point in font units; unmapped code points use glyph 0.</summary>
        public int Advance(int codePoint)
        {
            if ((uint)codePoint < DirectRange)
            {
                int a = _direct[codePoint];
                return a >= 0 ? a : -1 - a;
            }
            return AdvanceOfGlyph(_glyphs.TryGetValue(codePoint, out int g) ? g : 0);
        }

        /// <summary>Glyph number of a code point, 0 (the missing-glyph box) when the font has none.</summary>
        public int Glyph(int codePoint) =>
            (uint)codePoint < DirectRange ? _directGlyph[codePoint] : (_glyphs.TryGetValue(codePoint, out int g) ? g : 0);

        /// <summary>Kerning adjustment in font units between two glyphs.</summary>
        public int KernGlyphs(int left, int right) => _kern.TryGetValue(((uint)left << 16) | (uint)right, out short value) ? value : 0;

        /// <summary>Whether the font maps the code point to a glyph; otherwise it prints the missing-glyph box.</summary>
        public bool HasGlyph(int codePoint) =>
            (uint)codePoint < DirectRange ? _direct[codePoint] >= 0 : _glyphs.ContainsKey(codePoint);

        public int AdvanceOfGlyph(int glyph) => _advances[Math.Min(glyph, _advances.Length - 1)];

        /// <summary>Kerning adjustment in font units between two adjacent code points (0 when no kern pair applies).</summary>
        public int Kern(int leftCodePoint, int rightCodePoint)
        {
            if (_kern.Count == 0) return 0;
            int left = (uint)leftCodePoint < DirectRange ? _directGlyph[leftCodePoint] : (_glyphs.TryGetValue(leftCodePoint, out int lg) ? lg : 0);
            int right = (uint)rightCodePoint < DirectRange ? _directGlyph[rightCodePoint] : (_glyphs.TryGetValue(rightCodePoint, out int rg) ? rg : 0);
            uint key = ((uint)left << 16) | (uint)right;
            return _kern.TryGetValue(key, out short val) ? val : 0;
        }

        /// <summary>Whether the font has any horizontal kerning pairs.</summary>
        public bool HasKerning => _kern.Count > 0;

        /// <summary>Width of a string in pt at the given size (unhinted advance widths plus kerning).</summary>
        public double Measure(string text, double size)
        {
            long units = 0;
            int prevCp = -1;
            for (int i = 0; i < text.Length; i++)
            {
                int cp = text[i];
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    cp = char.ConvertToUtf32(text[i], text[i + 1]);
                    i++;
                }
                if (prevCp >= 0) units += Kern(prevCp, cp);
                units += Advance(cp);
                prevCp = cp;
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

        /// <summary>Offset of a face's table directory: 0 for a single font, from the TTC header for a collection.</summary>
        internal static int FaceOffset(byte[] data, int faceIndex)
        {
            if (U32(data, 0) != TtcTag)
            {
                if (faceIndex != 0) throw new ArgumentOutOfRangeException(nameof(faceIndex), "A single font has only face 0.");
                return 0;
            }
            int count = (int)U32(data, 8);
            if (faceIndex < 0 || faceIndex >= count)
                throw new ArgumentOutOfRangeException(nameof(faceIndex), "The collection has " + count + " faces.");
            return (int)U32(data, 12 + 4 * faceIndex);
        }

        private static void CheckVersion(uint version)
        {
            if (version != 0x00010000 && version != 0x74727565) // 'true'
                throw new InvalidDataException("Not a TrueType font (CFF outlines are not supported).");
        }

        internal static Dictionary<string, (int Offset, int Length)> ReadTableDirectory(byte[] data, int face)
        {
            CheckVersion(U32(data, face));
            int count = U16(data, face + 4);
            var tables = new Dictionary<string, (int, int)>(StringComparer.Ordinal);
            for (int i = 0; i < count; i++)
            {
                int entry = face + 12 + 16 * i;
                string tag = Encoding.ASCII.GetString(data, entry, 4);
                tables[tag] = ((int)U32(data, entry + 8), (int)U32(data, entry + 12));
            }
            return tables;
        }

        internal static (int Offset, int Length) Table(Dictionary<string, (int Offset, int Length)> tables, string tag)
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
                long last = -1;
                for (uint g = 0; g < groups; g++)
                {
                    int p = format12 + 16 + (int)g * 12;
                    uint start = U32(data, p), end = U32(data, p + 4), glyph = U32(data, p + 8);
                    // The groups are in ascending order; a damaged font must not make this loop endless.
                    if (start <= last) throw new InvalidDataException("The character table of the font is damaged.");
                    last = end;
                    for (uint c = start; c <= end && c <= 0x10FFFF; c++)
                    {
                        uint number = glyph + (c - start);
                        map[(int)c] = number <= 0xFFFF ? (int)number : 0;
                    }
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

        /// <summary>TrueType 'kern' table (version 0, horizontal Format 0 subtables): glyph-pair kerning values in font units.</summary>
        private static Dictionary<uint, short> ReadKern(byte[] data, int offset, int length)
        {
            var result = new Dictionary<uint, short>();
            if (length < 4 || offset + length > data.Length) return result;
            int version = U16(data, offset);
            if (version != 0) return result;
            int nTables = U16(data, offset + 2);
            int end = offset + length;
            int pos = offset + 4;
            for (int t = 0; t < nTables; t++)
            {
                if (pos + 6 > end) break;
                int subLength = U16(data, pos + 2);
                int coverage = U16(data, pos + 4);
                if (subLength < 6 || pos + subLength > end) break;
                int subEnd = pos + subLength;
                bool horizontal = (coverage & 0x01) != 0;
                bool minimum = (coverage & 0x02) != 0;
                bool crossStream = (coverage & 0x04) != 0;
                bool @override = (coverage & 0x08) != 0;
                int format = (coverage >> 8) & 0xFF;
                if (horizontal && !minimum && !crossStream && format == 0 && pos + 14 <= subEnd)
                {
                    int nPairs = U16(data, pos + 6);
                    for (int p = 0; p < nPairs; p++)
                    {
                        int e = pos + 14 + 6 * p;
                        if (e + 6 > subEnd) break;
                        uint key = ((uint)U16(data, e) << 16) | (uint)U16(data, e + 2);
                        short val = S16(data, e + 4);
                        if (@override || !result.TryGetValue(key, out short existing))
                            result[key] = val;
                        else
                            result[key] = (short)(existing + val);
                    }
                }
                pos = subEnd;
            }
            return result;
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

        internal static int U16(byte[] d, int p) => (d[p] << 8) | d[p + 1];

        internal static short S16(byte[] d, int p) => (short)((d[p] << 8) | d[p + 1]);

        internal static uint U32(byte[] d, int p) => ((uint)d[p] << 24) | ((uint)d[p + 1] << 16) | ((uint)d[p + 2] << 8) | d[p + 3];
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
