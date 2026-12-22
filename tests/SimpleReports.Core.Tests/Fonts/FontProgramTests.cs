using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SimpleReports.Fonts;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.Core.Tests.Fonts
{
    /// <summary>Font data for the PDF writer (WP31, PW-F20, PW-F21, PW-F26).</summary>
    public sealed class FontProgramTests
    {
        private static string File_(string name) => Path.Combine(TestPaths.Fonts, name + ".ttf");

        [Theory]
        [InlineData("LiberationSans-Regular", "LiberationSans")]
        [InlineData("LiberationSerif-BoldItalic", "LiberationSerif-BoldItalic")]
        public void WidthsAndKerningAreTheOnesOfTheLayout(string name, string postScriptName)
        {
            FontProgram program = FontProgram.Load(File.ReadAllBytes(File_(name)), 0);
            FontMetrics metrics = FontMetrics.Load(File_(name), 0);
            Assert.Equal(postScriptName, program.PostScriptName);
            Assert.Equal(program.HasKerning, metrics.HasKerning);
            foreach (string text in new[] { "AV", "To", "ab", "\u00C4\u0416", "\u4E2Da" })
            {
                double[] advances = metrics.Advances(text, program.UnitsPerEm);
                int left = program.Glyph(text[0]), right = program.Glyph(text[1]);
                Assert.Equal(advances[0], program.Advance(left) + program.Kern(left, right), 6);
                Assert.Equal(advances[1], program.Advance(right), 6);
            }
            Assert.Equal(0, program.Glyph(0x4E2D));
        }

        [Theory]
        [InlineData("Hello", false)]
        [InlineData("\u00C4\u1EA4", false)]   // composite glyphs
        [InlineData(null, true)]              // every glyph: offsets of four bytes
        public void ASubsetHoldsTheUsedGlyphsUnchanged(string? text, bool longOffsets)
        {
            byte[] original = File.ReadAllBytes(File_("LiberationSans-Regular"));
            FontProgram program = FontProgram.Load(File.ReadAllBytes(File_("LiberationSans-Regular")), 0);
            var used = new bool[program.GlyphCount];
            for (int g = 0; g < used.Length; g++) used[g] = text == null;
            foreach (char c in text ?? "") used[program.Glyph(c)] = true;
            int marked = used.Count(u => u);

            byte[] subset = program.Subset(used);

            Assert.Equal(marked, used.Count(u => u));   // the argument stays as it was
            Assert.Equal(subset, program.Subset(used));
            Assert.Equal(0xB1B0AFBAu, Sum(subset));
            var tables = TrueTypeFont.ReadTableDirectory(subset, 0);
            Assert.Equal(new[] { "cvt ", "fpgm", "glyf", "head", "hhea", "hmtx", "loca", "maxp", "prep" }, tables.Keys.OrderBy(k => k, StringComparer.Ordinal));
            Assert.Equal(longOffsets ? 1 : 0, TrueTypeFont.U16(subset, tables["head"].Offset + 50));

            int count = TrueTypeFont.U16(subset, tables["maxp"].Offset + 4), filled = 0;
            Assert.True(text == null ? count == program.GlyphCount : count < program.GlyphCount);
            for (int g = 0; g < count; g++)
            {
                byte[] outline = Outline(subset, g), source = Outline(original, g);
                if (used[g]) Assert.Equal(source, outline.Take(source.Length));
                if (outline.Length == 0) continue;
                filled++;
                Assert.Equal(source, outline.Take(source.Length));
                Assert.InRange(outline.Length - source.Length, 0, 3);
            }
            if (text == "Hello") Assert.Equal(5, filled);              // H, e, l, o and the box
            if (text == "\u00C4\u1EA4") Assert.True(filled > 4, "parts of the composite glyphs: " + filled);
        }

        [Fact]
        public void ASubsetNeedsAnEntryPerGlyph() =>
            Assert.Throws<ArgumentException>(() => FontProgram.Load(File.ReadAllBytes(File_("LiberationSans-Regular")), 0).Subset(new bool[3]));

        private static byte[] Outline(byte[] font, int glyph)
        {
            Dictionary<string, (int Offset, int Length)> tables = TrueTypeFont.ReadTableDirectory(font, 0);
            bool wide = TrueTypeFont.U16(font, tables["head"].Offset + 50) != 0;
            int At(int g) => wide ? (int)TrueTypeFont.U32(font, tables["loca"].Offset + 4 * g) : 2 * TrueTypeFont.U16(font, tables["loca"].Offset + 2 * g);
            return font.Skip(tables["glyf"].Offset + At(glyph)).Take(At(glyph + 1) - At(glyph)).ToArray();
        }

        private static uint Sum(byte[] data)
        {
            uint sum = 0;
            for (int p = 0; p < data.Length; p += 4) sum += TrueTypeFont.U32(data, p);
            return sum;
        }
    }
}
