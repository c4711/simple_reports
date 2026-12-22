using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SimpleReports.Fonts;
using SimpleReports.PageModel;
using SimpleReports.Pdf.Writer;
using SimpleReports.Tests;
using UglyToad.PdfPig.Content;
using Xunit;
using PdfPigDocument = UglyToad.PdfPig.PdfDocument;

namespace SimpleReports.Pdf.Tests
{
    /// <summary>The own PDF writer (WP31, doc/pdf_writer_spec.md) on models made for it: T-PDF-01, -07, -08 and the document ID.</summary>
    public sealed class PdfWriterTests
    {
        private static readonly DateTime Now = new DateTime(2026, 12, 22, 10, 0, 0);

        private static FontEntry Font(string id, string file) => new FontEntry(id, "Liberation Sans", false, false, Path.Combine(TestPaths.Fonts, file + ".ttf"), PdfChecks.HashOf(Path.Combine(TestPaths.Fonts, file + ".ttf")));

        private static PageModelDocument Model(double width, params PageItem[] items) =>
            new PageModelDocument("writer", new[] { Font("f1", "LiberationSans-Regular"), Font("f2", "LiberationSerif-Bold"), Font("unused", "LiberationSans-Italic") },
                new[] { new SimpleReports.PageModel.Page(1, 1, width, 841.89, false, items) });

        private static TextItem Text(string text, double x = 40, double baseline = 100, string font = "f1", double size = 12, string color = "#000000") =>
            new TextItem(x, baseline, font, size, color, text, 0, false, null, null);

        private static byte[] Render(PageModelDocument model, PdfOptions? options = null) => PdfChecks.Render(model, options ?? new PdfOptions(Now), PdfChecks.Writer);

        private static string Id(byte[] pdf) => Regex.Match(PdfChecks.Latin1.GetString(pdf), @"/ID\[<([0-9A-F]{32})><\1>\]").Groups[1].Value;

        [Theory]
        [InlineData("AVATAR Tel. Wort. Yoga LT P. 11 V\u00E4ter To")]
        [InlineData("!\"#$%&'()*+,-./0123456789:;<=>?@[\\]^_`{|}~")]
        [InlineData("\u00C4\u00D6\u00DC \u00E4\u00F6\u00FC \u00DF \u20AC \u00E9\u00E8 \u01FA\u1EA4\u1EC6 \u00BD \u0416\u03A9")]
        public void EveryLetterSitsWhereTheLayoutMeasuredIt(string text)
        {
            foreach (string font in new[] { "f1", "f2" })
            {
                PageModelDocument model = Model(595.28, Text(text, font: font));
                double[] advances = FontMetrics.Load(model.Fonts.Single(f => f.Id == font).Path, 0).Advances(text, 12);
                using (PdfPigDocument pdf = PdfPigDocument.Open(Render(model)))
                {
                    IReadOnlyList<Letter> letters = pdf.GetPage(1).Letters;
                    Assert.Equal(text, string.Concat(letters.Select(l => l.Value)));
                    double x = 40;
                    for (int i = 0; i < letters.Count; i++)
                    {
                        Assert.InRange(letters[i].StartBaseLine.X, x - 0.02, x + 0.02);
                        Assert.InRange(letters[i].StartBaseLine.Y, 841.89 - 100.01, 841.89 - 99.99);
                        x += advances[i];
                    }
                }
            }
        }

        [Fact]
        public void TextAfterAMissingCharacterFollowsTheLayout()
        {
            // WP31-Q3 (a): PDFsharp makes the box too wide and shifts the rest of the line.
            const string Line = "a\u4E2D\uD83D\uDE00b";
            PageModelDocument model = Model(595.28, Text(Line));
            double[] advances = FontMetrics.Load(model.Fonts[0].Path, 0).Advances(Line, 12);
            using (PdfPigDocument pdf = PdfPigDocument.Open(Render(model)))
            {
                IReadOnlyList<Letter> letters = pdf.GetPage(1).Letters;
                Assert.Equal(new[] { "a", "\uFFFD", "\uFFFD", "b" }, letters.Select(l => l.Value));
                Assert.InRange(letters[3].StartBaseLine.X, 40 + advances.Sum() - advances[4] - 0.02, 40 + advances.Sum() - advances[4] + 0.02);
            }
        }

        [Fact]
        public void LinesOfTextAndRulesKeepTheirPlacesInAnyOrder()
        {
            var items = new List<PageItem>();
            for (int i = 0; i < 200; i++)
            {
                items.Add(Text("Line " + i, 40 + i % 7 * 33.333, 800 - i * 3.777, i % 2 == 0 ? "f1" : "f2", 8 + i % 3, i % 5 == 0 ? "#FF0000" : "#000000"));
                if (i % 10 == 0) items.Add(new LineItem(40, 30 + i, 500, 30 + i, 0.5, "#0000FF", "solid", null));
            }
            PageModelDocument model = Model(595.28, items.ToArray());
            (int count, List<string> failures) = PdfChecks.TextPositions(model, Render(model), 0.002);
            Assert.Equal(200, count);
            Assert.Empty(failures);
            using (PdfPigDocument pdf = PdfPigDocument.Open(Render(model)))
            {
                Assert.Equal(20, pdf.GetPage(1).Paths.Count);
                Assert.All(pdf.GetPage(1).Paths, p => Assert.Equal(0.5, (double)p.LineWidth, 3));
            }
        }

        [Fact]
        public void ADashIsAsLongAsItsOwnLineIsWide()
        {
            // WP31-Q5: PDFsharp keeps the pattern of the line before when only the width changes.
            PageItem Dash(double y, double width, string style) => new LineItem(40, y, 200, y, width, "#000000", style, null);
            using (PdfPigDocument pdf = PdfPigDocument.Open(Render(Model(595.28, Dash(10, 1, "dash"), Dash(20, 2, "dash"), Dash(30, 2, "dot"), Dash(40, 0.5, "dot"), Dash(50, 0.5, "solid"), Dash(60, 0, "dash")))))
            {
                string[] patterns = pdf.GetPage(1).Paths.Select(p => string.Join(" ", p.LineDashPattern!.Value.Array.Select(d => ((decimal)d).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)))).ToArray();
                Assert.Equal(new[] { "3 1", "6 2", "2", "0.5", "", "" }, patterns);
            }
        }

        [Fact]
        public void TheFileIsWellFormedAndEmbedsUsedFontsOnly()
        {
            byte[] pdf = Render(Model(595.28, Text("one"), Text("two", font: "f2")));
            string raw = PdfChecks.Latin1.GetString(pdf);
            Assert.StartsWith("%PDF-1.7\n", raw);
            Assert.Empty(PdfChecks.XrefProblems(pdf));
            Assert.Equal(5, PdfChecks.CheckStreamLengths(pdf));   // the page, and for each font its file and its ToUnicode map
            Assert.Single(Regex.Matches(raw, "startxref").Cast<Match>());
            Assert.DoesNotContain("PDFsharp", raw);
            Assert.Equal(new[] { "SRAAAA+LiberationSans", "SRAAAB+LiberationSerif-Bold" }, PdfChecks.BaseFonts(pdf));
        }

        [Fact]
        public void TitleAuthorAndDatesAreInTheInformationDictionary()
        {
            var options = new PdfOptions(Now) { Title = "\u00DCbersicht \u20AC", Author = "A (B) \\ C" };
            using (PdfPigDocument pdf = PdfPigDocument.Open(Render(Model(595.28, Text("x")), options)))
            {
                Assert.Equal("\u00DCbersicht \u20AC", pdf.Information.Title);
                Assert.Equal("A (B) \\ C", pdf.Information.Author);
                Assert.Equal("SimpleReports", pdf.Information.Producer);
                Assert.Equal("SimpleReports", pdf.Information.Creator);
                Assert.Equal("D:20261222100000", pdf.Information.CreationDate);
            }
            using (PdfPigDocument pdf = PdfPigDocument.Open(Render(Model(595.28, Text("x")))))
                Assert.Equal("writer", pdf.Information.Title);
        }

        [Fact]
        public void TheDocumentIdFollowsTheContentButNotTheDate()
        {
            // PW-F05, PW-F06. The pinned value also proves that net48 and net10.0 agree.
            PageModelDocument model = Model(595.28, Text("Total 12,50 \u20AC"));
            string id = Id(Render(model));
            Assert.Equal("CB15A3160395700BBB7C2834181292A1", id);
            Assert.Equal(id, Id(Render(model, new PdfOptions(Now.AddDays(1)))));

            var others = new[]
            {
                Id(Render(Model(595.28, Text("Total 12,51 \u20AC")))),
                Id(Render(Model(600, Text("Total 12,50 \u20AC")))),
                Id(Render(model, new PdfOptions(Now) { Title = "other" })),
                Id(Render(model, new PdfOptions(Now) { Author = "other" })),
                Id(Render(Model(595.28, Text("Total 12,50 \u20AC", font: "f2")))),
            };
            Assert.DoesNotContain(id, others);
            Assert.Equal(others.Length, others.Distinct().Count());
        }

        [Theory]
        [InlineData(0, "0")]
        [InlineData(-0.0004, "0")]
        [InlineData(0.0005, "0.001")]
        [InlineData(-0.05, "-0.05")]
        [InlineData(12.3456, "12.346")]
        [InlineData(1000, "1000")]
        [InlineData(-841.89, "-841.89")]
        [InlineData(99.9996, "100")]
        [InlineData(7.01, "7.01")]
        [InlineData(2147483.647, "2147483.647")]
        [InlineData(2147483.648, "2147483.648")]
        [InlineData(-10000000000.5, "-10000000000.5")]
        public void NumbersHaveThreeDecimalsAtMost(double value, string expected)
        {
            PdfBuffer buffer = new PdfBuffer(1).Number(value);
            Assert.Equal(expected, PdfChecks.Latin1.GetString(buffer.Data, 0, buffer.Length));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(9)]
        [InlineData(10)]
        [InlineData(999999999)]
        [InlineData(1000000000)]
        [InlineData(2147483647)]
        [InlineData(2147483648)]
        [InlineData(5000000007)]
        [InlineData(-123456789012)]
        public void WholeNumbersOfAnySize(long value)
        {
            PdfBuffer buffer = new PdfBuffer(1).Integer(value);
            Assert.Equal(value.ToString(System.Globalization.CultureInfo.InvariantCulture), PdfChecks.Latin1.GetString(buffer.Data, 0, buffer.Length));
        }

        [Fact]
        public void NumbersPdfCannotHoldAreRejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new PdfBuffer(1).Number(double.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => new PdfBuffer(1).Number(double.PositiveInfinity));
        }
    }
}
