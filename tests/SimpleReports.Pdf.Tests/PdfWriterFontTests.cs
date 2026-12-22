using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SimpleReports.Diagnostics;
using SimpleReports.Fonts;
using SimpleReports.PageModel;
using SimpleReports.Tests;
using UglyToad.PdfPig.Content;
using Xunit;
using PdfPigDocument = UglyToad.PdfPig.PdfDocument;

namespace SimpleReports.Pdf.Tests
{
    /// <summary>T-PDF-09: fonts of the own PDF writer (WP31.4). Composite and missing glyphs are in <see cref="PdfWriterTests"/>.</summary>
    public sealed class PdfWriterFontTests : IDisposable
    {
        private static readonly DateTime Now = new DateTime(2026, 12, 22, 10, 0, 0);
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "sr-writer-fonts-" + Guid.NewGuid().ToString("N"));

        public PdfWriterFontTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose() => Directory.Delete(_folder, true);

        private string Save(string name, byte[] data)
        {
            string path = Path.Combine(_folder, name);
            File.WriteAllBytes(path, data);
            return path;
        }

        private static byte[] Liberation(string name) => File.ReadAllBytes(Path.Combine(TestPaths.Fonts, name + ".ttf"));

        private static PageModelDocument Model(string text, params FontEntry[] fonts) => new PageModelDocument("fonts", fonts,
            new[] { new SimpleReports.PageModel.Page(1, 1, 595.28, 841.89, false, fonts.Select((f, i) => (PageItem)new TextItem(40, 100 + 30 * i, f.Id, 12, "#000000", text, 0, false, null, null)).ToArray()) });

        private static FontEntry Entry(string id, string path, int index = 0) => new FontEntry(id, "Probe Sans", false, false, path, index, PdfChecks.HashOf(path));

        /// <summary>Every letter of line <paramref name="line"/> sits where the font's own widths put it.</summary>
        private static void AssertWidths(PageModelDocument model, byte[] pdf, int line)
        {
            var text = (TextItem)model.Pages[0].Items[line];
            FontEntry font = model.Fonts.Single(f => f.Id == text.Font);
            double[] advances = FontMetrics.Load(font.Path, font.Index).Advances(text.Text, text.Size);
            using (PdfPigDocument document = PdfPigDocument.Open(pdf))
            {
                List<Letter> letters = document.GetPage(1).Letters.Where(l => Math.Abs(841.89 - l.StartBaseLine.Y - text.Baseline) < 0.1).ToList();
                Assert.Equal(text.Text, string.Concat(letters.Select(l => l.Value)));
                double x = text.X;
                for (int i = 0, letter = 0; i < text.Text.Length; i++)
                {
                    if (!char.IsLowSurrogate(text.Text[i])) Assert.InRange(letters[letter++].StartBaseLine.X, x - 0.02, x + 0.02);
                    x += advances[i];
                }
            }
        }

        [Fact]
        public void TwoFontsWithTheSameNameWorkInOneDocument()
        {
            // PW-F23: PDFsharp needs another name for the second one.
            string sans = Save("a.ttf", FontRenamer.Rename(Liberation("LiberationSans-Regular"), "Liberation Sans", "Probe Sans"));
            string serif = Save("b.ttf", FontRenamer.Rename(Liberation("LiberationSerif-Regular"), "Liberation Serif", "Probe Sans"));
            PageModelDocument model = Model("Wolkenkratzer mmm iii", Entry("f1", sans), Entry("f2", serif));
            byte[] pdf = PdfChecks.Render(model, Now, PdfChecks.Writer);
            AssertWidths(model, pdf, 0);
            AssertWidths(model, pdf, 1);
            Assert.Equal(new[] { "SRAAAA", "SRAAAB" }, PdfChecks.BaseFonts(pdf).Select(b => b.Substring(0, 6)));
        }

        [Fact]
        public void BothFacesOfACollectionAndOneFontUnderTwoIds()
        {
            string ttc = Save("pair.ttc", FontCollections.Build(Path.Combine(TestPaths.Fonts, "LiberationSans-Regular.ttf"), Path.Combine(TestPaths.Fonts, "LiberationSerif-Bold.ttf")));
            PageModelDocument model = Model("V\u00E4ter AVATAR \u1EA4", Entry("f1", ttc), Entry("f2", ttc, 1), Entry("f3", ttc));
            byte[] pdf = PdfChecks.Render(model, Now, PdfChecks.Writer);
            for (int line = 0; line < 3; line++) AssertWidths(model, pdf, line);
            Assert.Equal(new[] { "SRAAAA+LiberationSans", "SRAAAB+LiberationSerif-Bold" }, PdfChecks.BaseFonts(pdf));   // f3 is f1's font
        }

        [Fact]
        public void CharactersOutsideTheBasicPlaneCanBeDrawnAndCopied()
        {
            // The Liberation fonts have none, so one gets a cmap of format 12 with two of them.
            byte[] font = Liberation("LiberationSans-Regular");
            FontProgram program = FontProgram.Load(font, 0);
            string path = Save("emoji.ttf", WithCmap(font, ('a', program.Glyph('a')), (0x1D400, program.Glyph('W')), (0x1F600, program.Glyph('i'))));
            PageModelDocument model = Model("a\uD835\uDC00\uD83D\uDE00a", Entry("f1", path));
            AssertWidths(model, PdfChecks.Render(model, Now, PdfChecks.Writer), 0);
        }

        [Fact]
        public void AMissingOrChangedFontFileIsSR5012()
        {
            string path = Save("changed.ttf", Liberation("LiberationSans-Regular").Concat(new byte[] { 1, 2, 3, 4 }).ToArray());
            FontEntry entry = Entry("f1", path);
            File.WriteAllBytes(path, Liberation("LiberationSans-Regular"));
            AssertSR5012(entry);
            File.Delete(path);
            AssertSR5012(entry);
        }

        [Fact]
        public void ACachedFontNeedsNoFile()
        {
            string path = Save("cached.ttf", Liberation("LiberationSans-Regular").Concat(new byte[] { 5, 6, 7, 8 }).ToArray());
            PageModelDocument model = Model("Text", Entry("f1", path));
            byte[] first = PdfChecks.Render(model, Now, PdfChecks.Writer);
            File.Delete(path);
            Assert.Equal(first, PdfChecks.Render(model, Now, PdfChecks.Writer));
        }

        private static void AssertSR5012(FontEntry entry)
        {
            var e = Assert.Throws<ReportException>(() => PdfChecks.Render(Model("Text", entry), Now, PdfChecks.Writer));
            Diagnostic d = Assert.Single(e.Diagnostics);
            Assert.Equal("SR5012", d.Code);
            Assert.Contains(entry.Path, d.Message);
        }

        /// <summary>The font with a character map of format 12 that holds only these characters; appended, as the directory allows.</summary>
        private static byte[] WithCmap(byte[] font, params (int CodePoint, int Glyph)[] map)
        {
            var table = new List<byte>();
            void Put(int bytes, params int[] values)
            {
                foreach (int v in values)
                    for (int shift = 8 * (bytes - 1); shift >= 0; shift -= 8) table.Add((byte)(v >> shift));
            }
            Put(2, 0, 1, 3, 10);
            Put(4, 12);
            Put(2, 12, 0);
            Put(4, 16 + 12 * map.Length, 0, map.Length);
            foreach (var (codePoint, glyph) in map) Put(4, codePoint, codePoint, glyph);

            int start = (font.Length + 3) & ~3;
            var result = new byte[start + table.Count];
            Buffer.BlockCopy(font, 0, result, 0, font.Length);
            table.CopyTo(result, start);
            for (int entry = 12; ; entry += 16)
            {
                if (Encoding.ASCII.GetString(font, entry, 4) != "cmap") continue;
                table.Clear();
                Put(4, start, result.Length - start);
                table.CopyTo(result, entry + 8);
                return result;
            }
        }
    }
}
