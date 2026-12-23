using System;
using System.Collections.Generic;
using System.IO;

namespace SimpleReports.Fonts
{
    /// <summary>
    /// One font face as a file writer needs it: glyph numbers, widths and kerning in font units, the values that describe
    /// the font, and the font file reduced to the used glyphs. The numbers are the ones layout measured with
    /// (<see cref="FontMetrics"/>). Immutable and thread-safe.
    /// </summary>
    public sealed class FontProgram
    {
        /// <summary>The tables of a subset, in the order of their tags.</summary>
        private static readonly string[] SubsetTables = { "cvt ", "fpgm", "glyf", "head", "hhea", "hmtx", "loca", "maxp", "prep" };

        /// <summary>The flag of a composite glyph's part that another one follows.</summary>
        private const int MoreParts = 0x20;

        private readonly byte[] _data;
        private readonly Dictionary<string, (int Offset, int Length)> _tables;
        private readonly TrueTypeFont _font;
        private readonly bool _longOffsets;
        private readonly int _widths;

        private FontProgram(byte[] data, int index)
        {
            _data = data;
            int face = TrueTypeFont.FaceOffset(data, index);
            _tables = TrueTypeFont.ReadTableDirectory(data, face);
            _font = TrueTypeFont.Load(data, index);
            int head = Offset("head"), hhea = Offset("hhea");
            _longOffsets = TrueTypeFont.U16(data, head + 50) != 0;
            _widths = TrueTypeFont.U16(data, hhea + 34);
            GlyphCount = TrueTypeFont.U16(data, Offset("maxp") + 4);
            XMin = TrueTypeFont.S16(data, head + 36);
            YMin = TrueTypeFont.S16(data, head + 38);
            XMax = TrueTypeFont.S16(data, head + 40);
            YMax = TrueTypeFont.S16(data, head + 42);
            int os2 = Offset("OS/2");
            CapHeight = TrueTypeFont.U16(data, os2) >= 2 ? TrueTypeFont.S16(data, os2 + 88) : _font.HheaAscender;
            StrikeoutThickness = TrueTypeFont.S16(data, os2 + 26);
            StrikeoutPosition = TrueTypeFont.S16(data, os2 + 28);
            if (_tables.TryGetValue("post", out var post))
            {
                ItalicAngle = (int)TrueTypeFont.U32(data, post.Offset + 4) / 65536.0;
                UnderlinePosition = TrueTypeFont.S16(data, post.Offset + 8);
                UnderlineThickness = TrueTypeFont.S16(data, post.Offset + 10);
            }
            string name = TrueTypeFont.ReadName(data, face, 6);
            PostScriptName = name.Length > 0 ? name : TrueTypeFont.ReadName(data, face, 4);
            CheckSubsetTables();
        }

        /// <summary>A damaged font is refused here, so that <see cref="Subset"/> cannot fail in the middle of a file.</summary>
        private void CheckSubsetTables()
        {
            foreach (string tag in SubsetTables)
            {
                if (!_tables.TryGetValue(tag, out var table))
                {
                    if (tag == "cvt " || tag == "fpgm" || tag == "prep") continue;
                    throw new InvalidDataException("The font has no '" + tag + "' table.");
                }
                int atLeast = tag == "head" ? 54 : tag == "hhea" ? 36 : tag == "maxp" ? 6 : 0;
                if (table.Offset < 0 || table.Length < atLeast || (long)table.Offset + table.Length > _data.Length) throw Damaged(tag);
            }
            if (GlyphCount == 0) throw Damaged("maxp");
            if (_tables["loca"].Offset + (GlyphCount + 1L) * (_longOffsets ? 4 : 2) > _data.Length) throw Damaged("loca");
            if (_tables["hmtx"].Offset + 2L * _widths + 2L * Math.Max(_widths, GlyphCount) > _data.Length) throw Damaged("hmtx");
            long outlines = _data.Length - _tables["glyf"].Offset;
            for (int g = 0, from = GlyphOffset(0); g < GlyphCount; g++)
            {
                int to = GlyphOffset(g + 1);
                if (from < 0 || to < from || to > outlines) throw Damaged("loca");
                if (to > from) CheckParts(from, to);
                from = to;
            }
        }

        private void CheckParts(int from, int to)
        {
            if (to - from < 2) throw Damaged("glyf");
            int glyf = _tables["glyf"].Offset;
            if (TrueTypeFont.S16(_data, glyf + from) >= 0) return;
            int p = from + 10, flags;
            do
            {
                if (p + 4 > to) throw Damaged("glyf");
                flags = TrueTypeFont.U16(_data, glyf + p);
                if (TrueTypeFont.U16(_data, glyf + p + 2) >= GlyphCount) throw new InvalidDataException("The font has a composite glyph with an unknown part.");
                p += PartLength(flags);
            }
            while ((flags & MoreParts) != 0);
        }

        private static InvalidDataException Damaged(string tag) => new InvalidDataException("The font's '" + tag + "' table is damaged.");

        /// <summary>
        /// Reads face <paramref name="index"/> of a font file's bytes (0 for a TTF; the face of a TTC). The bytes are kept,
        /// not copied, and must not change afterwards. Throws <see cref="InvalidDataException"/> when the font is damaged or has
        /// no such face.
        /// </summary>
        public static FontProgram Load(byte[] data, int index)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            try
            {
                return new FontProgram(data, index);
            }
            catch (Exception e) when (e is IndexOutOfRangeException || e is ArgumentException)
            {
                throw new InvalidDataException("The font is damaged, or it has no face " + index + ".", e);
            }
        }

        /// <summary>The PostScript name (name ID 6), e.g. "LiberationSans-Bold".</summary>
        public string PostScriptName { get; }
        public int UnitsPerEm => _font.UnitsPerEm;
        public int GlyphCount { get; }
        public int Ascender => _font.HheaAscender;
        public int Descender => _font.HheaDescender;
        public int CapHeight { get; }
        public int XMin { get; }
        public int YMin { get; }
        public int XMax { get; }
        public int YMax { get; }

        /// <summary>In degrees, negative for a font that leans to the right.</summary>
        public double ItalicAngle { get; }

        /// <summary>Upper edge of the underline above the baseline in font units (usually negative).</summary>
        public int UnderlinePosition { get; }
        public int UnderlineThickness { get; }

        /// <summary>Upper edge of the strike-through line above the baseline in font units.</summary>
        public int StrikeoutPosition { get; }
        public int StrikeoutThickness { get; }
        public bool HasKerning => _font.HasKerning;

        /// <summary>The glyph of a code point; 0, the box for a missing character, when the font has none.</summary>
        public int Glyph(int codePoint)
        {
            int glyph = _font.Glyph(codePoint);
            return glyph < GlyphCount ? glyph : 0;   // a character table may name a glyph that is not there
        }

        /// <summary>Advance width of a glyph in font units.</summary>
        public int Advance(int glyph) => _font.AdvanceOfGlyph(glyph);

        /// <summary>Kerning between two neighbouring glyphs in font units (0 when no kern pair applies).</summary>
        public int Kern(int leftGlyph, int rightGlyph) => _font.KernGlyphs(leftGlyph, rightGlyph);

        /// <summary>
        /// The font file with the used glyphs only, and the parts of composite ones. Glyph numbers stay as they are: an
        /// unused glyph is empty, and the tables end after the highest used glyph. <paramref name="usedGlyphs"/> has an
        /// entry per glyph and is not changed.
        /// </summary>
        public byte[] Subset(bool[] usedGlyphs)
        {
            if (usedGlyphs == null) throw new ArgumentNullException(nameof(usedGlyphs));
            if (usedGlyphs.Length != GlyphCount) throw new ArgumentException("One entry per glyph is needed.", nameof(usedGlyphs));
            var used = (bool[])usedGlyphs.Clone();
            used[0] = true;
            AddParts(used);

            int count = GlyphCount;
            while (!used[count - 1]) count--;
            int outlines = 0;
            for (int g = 0; g < count; g++)
                if (used[g]) outlines += Padded(GlyphOffset(g + 1) - GlyphOffset(g));
            bool longOffsets = outlines >= 0x20000;
            int widths = Math.Min(_widths, count);

            var lengths = new int[SubsetTables.Length];
            int tables = 0, total = 0;
            for (int i = 0; i < SubsetTables.Length; i++)
            {
                if (!_tables.TryGetValue(SubsetTables[i], out var table)) { lengths[i] = -1; continue; }
                switch (SubsetTables[i])
                {
                    case "glyf": lengths[i] = outlines; break;
                    case "loca": lengths[i] = (count + 1) * (longOffsets ? 4 : 2); break;
                    case "hmtx": lengths[i] = 4 * widths + 2 * (count - widths); break;
                    default: lengths[i] = table.Length; break;
                }
                tables++;
                total += Padded(lengths[i]);
            }

            int at = 12 + 16 * tables;
            var result = new byte[at + total];
            TrueTypeFont.Put32(result, 0, 0x00010000);
            int power = 1, log = 0;
            while (power * 2 <= tables) { power *= 2; log++; }
            Put16(result, 4, tables);
            Put16(result, 6, 16 * power);
            Put16(result, 8, log);
            Put16(result, 10, 16 * (tables - power));

            int entry = 12, head = 0;
            uint sum = 0;
            for (int i = 0; i < SubsetTables.Length; i++)
            {
                if (lengths[i] < 0) continue;
                string tag = SubsetTables[i];
                int source = _tables[tag].Offset;
                switch (tag)
                {
                    case "glyf":
                        for (int g = 0, p = at; g < count; g++)
                        {
                            if (!used[g]) continue;
                            int offset = GlyphOffset(g), length = GlyphOffset(g + 1) - offset;
                            Buffer.BlockCopy(_data, source + offset, result, p, length);
                            p += Padded(length);
                        }
                        break;
                    case "loca":
                        for (int g = 0, p = 0; g <= count; g++)
                        {
                            if (longOffsets) TrueTypeFont.Put32(result, at + 4 * g, (uint)p);
                            else Put16(result, at + 2 * g, p >> 1);
                            if (g < count && used[g]) p += Padded(GlyphOffset(g + 1) - GlyphOffset(g));
                        }
                        break;
                    case "hmtx":
                        for (int g = 0; g < count; g++)
                        {
                            // The last width also counts for the glyphs after it, so it stays.
                            if (g < widths) { if (used[g] || g == widths - 1) Buffer.BlockCopy(_data, source + 4 * g, result, at + 4 * g, 4); }
                            else if (used[g]) Buffer.BlockCopy(_data, source + 4 * _widths + 2 * (g - _widths), result, at + 4 * widths + 2 * (g - widths), 2);
                        }
                        break;
                    default:
                        Buffer.BlockCopy(_data, source, result, at, lengths[i]);
                        if (tag == "maxp") Put16(result, at + 4, count);
                        if (tag == "hhea") Put16(result, at + 34, widths);
                        if (tag == "head")
                        {
                            head = at;
                            TrueTypeFont.Put32(result, at + 8, 0);
                            Put16(result, at + 50, longOffsets ? 1 : 0);
                        }
                        break;
                }
                for (int c = 0; c < 4; c++) result[entry + c] = (byte)tag[c];
                uint checksum = Checksum(result, at, Padded(lengths[i]));
                sum += checksum;
                TrueTypeFont.Put32(result, entry + 4, checksum);
                TrueTypeFont.Put32(result, entry + 8, (uint)at);
                TrueTypeFont.Put32(result, entry + 12, (uint)lengths[i]);
                entry += 16;
                at += Padded(lengths[i]);
            }
            TrueTypeFont.Put32(result, head + 8, 0xB1B0AFBA - (sum + Checksum(result, 0, 12 + 16 * tables)));
            return result;
        }

        /// <summary>Marks the glyphs that composite glyphs (e.g. umlauts) are built from.</summary>
        private void AddParts(bool[] used)
        {
            int outlines = Offset("glyf");
            var open = new Stack<int>();
            for (int g = 0; g < used.Length; g++)
                if (used[g]) open.Push(g);
            while (open.Count > 0)
            {
                int g = open.Pop(), offset = GlyphOffset(g);
                if (GlyphOffset(g + 1) <= offset || TrueTypeFont.S16(_data, outlines + offset) >= 0) continue;
                int p = outlines + offset + 10, flags;
                do
                {
                    flags = TrueTypeFont.U16(_data, p);
                    int part = TrueTypeFont.U16(_data, p + 2);
                    if (!used[part]) { used[part] = true; open.Push(part); }
                    p += PartLength(flags);
                }
                while ((flags & MoreParts) != 0);
            }
        }

        private static int PartLength(int flags)
        {
            const int WordArguments = 1, OneScale = 8, TwoScales = 0x40, Matrix = 0x80;
            return 4 + ((flags & WordArguments) != 0 ? 4 : 2) + ((flags & OneScale) != 0 ? 2 : (flags & TwoScales) != 0 ? 4 : (flags & Matrix) != 0 ? 8 : 0);
        }

        private int Offset(string tag) => TrueTypeFont.Table(_tables, tag).Offset;

        private int GlyphOffset(int glyph)
        {
            int loca = _tables["loca"].Offset;
            return _longOffsets ? (int)TrueTypeFont.U32(_data, loca + 4 * glyph) : 2 * TrueTypeFont.U16(_data, loca + 2 * glyph);
        }

        private static int Padded(int length) => (length + 3) & ~3;

        private static void Put16(byte[] d, int p, int v)
        {
            d[p] = (byte)(v >> 8);
            d[p + 1] = (byte)v;
        }

        private static uint Checksum(byte[] data, int start, int length)
        {
            uint sum = 0;
#if NET
            foreach (uint word in System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(data.AsSpan(start, length)))
                sum += System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(word);
#else
            for (int p = start, end = start + length; p < end; p += 4) sum += TrueTypeFont.U32(data, p);
#endif
            return sum;
        }
    }
}
