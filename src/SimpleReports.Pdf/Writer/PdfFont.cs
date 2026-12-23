using System;
using System.Collections.Generic;
using SimpleReports.Fonts;

namespace SimpleReports.Pdf.Writer
{
    /// <summary>A font of the document: writes text with it, remembers the used glyphs and embeds them (PW-F11, F20, F21).</summary>
    internal sealed class PdfFont
    {
        private const int Replacement = 0xFFFD;

        private readonly FontProgram _program;
        private readonly bool[] _used;
        private readonly int[] _codePoints;
        private readonly int _number;
        private readonly double _perMille;

        /// <param name="number">Index of the font in the document; it gives the subset tag.</param>
        /// <param name="id">The font's object.</param>
        public PdfFont(FontProgram program, int number, int id)
        {
            _program = program;
            _used = new bool[program.GlyphCount];
            _codePoints = new int[program.GlyphCount];
            _number = number;
            Id = id;
            _perMille = 1000.0 / program.UnitsPerEm;
        }

        public int Id { get; }
        public FontProgram Program => _program;

        /// <summary>
        /// One show-text operation for the whole line, with kerning between the glyphs (PW-F10). Returns the width of the
        /// line in font units.
        /// </summary>
        public int Show(PdfBuffer content, string text)
        {
            int start = content.Length, previous = -1, width = 0;
            bool kerned = false, kerning = _program.HasKerning;
            content.Byte((byte)'(');
            for (int i = 0; i < text.Length; i++)
            {
                int codePoint = text[i];
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                    codePoint = char.ConvertToUtf32(text[i], text[++i]);
                int glyph = _program.Glyph(codePoint);
                if (!_used[glyph])
                {
                    _used[glyph] = true;
                    _codePoints[glyph] = glyph == 0 || (codePoint >= 0xD800 && codePoint <= 0xDFFF) ? Replacement : codePoint;
                }
                if (kerning && previous >= 0)
                {
                    int kern = _program.Kern(previous, glyph);
                    if (kern != 0)
                    {
                        kerned = true;
                        width += kern;
                        content.Byte((byte)')').Number(-kern * _perMille).Byte((byte)'(');
                    }
                }
                content.StringByte(glyph >> 8);
                content.StringByte(glyph & 0xFF);
                width += _program.Advance(glyph);
                previous = glyph;
            }
            if (!kerned)
            {
                content.Text(")Tj\n");
                return width;
            }
            // An array of strings and distances: put the bracket before the first string.
            content.Byte(0);
            Buffer.BlockCopy(content.Data, start, content.Data, start + 1, content.Length - 1 - start);
            content.Data[start] = (byte)'[';
            content.Text(")]TJ\n");
            return width;
        }

        /// <summary>Writes the font's objects, after the last page.</summary>
        public void Write(PdfFileWriter file, ContentHash hash)
        {
            int descendant = file.NewObject(), descriptor = file.NewObject(), program = file.NewObject(), toUnicode = file.NewObject();
            string name = "SR" + Letter(_number / 17576) + Letter(_number / 676) + Letter(_number / 26) + Letter(_number) + "+" + _program.PostScriptName;

            file.Begin(Id).Text("<</Type/Font/Subtype/Type0/BaseFont").Name(name).Text("/Encoding/Identity-H/DescendantFonts[").Reference(descendant)
                .Text("]/ToUnicode ").Reference(toUnicode).Text(">>");
            file.End();

            PdfBuffer font = file.Begin(descendant).Text("<</Type/Font/Subtype/CIDFontType2/BaseFont").Name(name)
                .Text("/CIDSystemInfo<</Registry(Adobe)/Ordering(Identity)/Supplement 0>>/CIDToGIDMap/Identity/FontDescriptor ").Reference(descriptor).Text("/W[");
            for (int g = 0; g < _used.Length; g++)
            {
                if (!_used[g]) continue;
                bool first = g == 0 || !_used[g - 1], last = g == _used.Length - 1 || !_used[g + 1];
                if (first) font.Integer(g).Text("[");
                font.Number(_program.Advance(g) * _perMille).Text(last ? "]" : " ");
            }
            font.Text("]>>");
            file.End();

            file.Begin(descriptor).Text("<</Type/FontDescriptor/FontName").Name(name).Text("/Flags 32/StemV 80/FontBBox[")
                .Number(Rounded(_program.XMin)).Text(" ").Number(Rounded(_program.YMin)).Text(" ").Number(Rounded(_program.XMax)).Text(" ").Number(Rounded(_program.YMax))
                .Text("]/ItalicAngle ").Number(_program.ItalicAngle).Text("/Ascent ").Number(Rounded(_program.Ascender)).Text("/Descent ").Number(Rounded(_program.Descender))
                .Text("/CapHeight ").Number(Rounded(_program.CapHeight)).Text("/FontFile2 ").Reference(program).Text(">>");
            file.End();

            byte[] subset = _program.Subset(_used);
            hash.Add(subset, subset.Length);
            file.Stream(program, "/Length1 " + subset.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), subset, subset.Length, PdfCompression.Fast);

            PdfBuffer map = ToUnicode();
            hash.Add(map.Data, map.Length);
            file.Stream(toUnicode, "", map.Data, map.Length, PdfCompression.Fast);
        }

        private PdfBuffer ToUnicode()
        {
            var map = new PdfBuffer(4096);
            map.Text("/CIDInit/ProcSet findresource begin\n12 dict begin\nbegincmap\n/CIDSystemInfo<</Registry(Adobe)/Ordering(UCS)/Supplement 0>>def\n"
                + "/CMapName/Adobe-Identity-UCS def\n/CMapType 2 def\n1 begincodespacerange\n<0000><FFFF>\nendcodespacerange\n");
            // Neighbouring glyphs mostly have neighbouring code points, so ranges keep the map short.
            var starts = new List<int>();
            for (int g = 0; g < _used.Length; g++)
                if (_used[g] && !Follows(g)) starts.Add(g);
            for (int i = 0; i < starts.Count; i++)
            {
                if (i % 100 == 0) map.Integer(Math.Min(100, starts.Count - i)).Text(" beginbfrange\n");   // the most a block may hold
                int first = starts[i], last = first;
                while (last + 1 < _used.Length && _used[last + 1] && Follows(last + 1)) last++;
                map.Text("<").Hex4(first).Text("><").Hex4(last).Text("><");
                int c = _codePoints[first];
                if (c < 0x10000) map.Hex4(c);
                else map.Hex4(0xD800 + ((c - 0x10000) >> 10)).Hex4(0xDC00 + ((c - 0x10000) & 0x3FF));
                map.Text(">\n");
                if (i % 100 == 99 || i == starts.Count - 1) map.Text("endbfrange\n");
            }
            return map.Text("endcmap\nCMapName currentdict/CMap defineresource pop\nend\nend");
        }

        /// <summary>Whether a used glyph continues the range of the one before it; only the last byte of either number may change in a range.</summary>
        private bool Follows(int g) =>
            (g & 0xFF) != 0 && _used[g - 1] && _codePoints[g] == _codePoints[g - 1] + 1 && (_codePoints[g] & 0xFF) != 0;

        private double Rounded(int units) => Math.Round(units * _perMille);

        private static char Letter(int value) => (char)('A' + value % 26);
    }
}
