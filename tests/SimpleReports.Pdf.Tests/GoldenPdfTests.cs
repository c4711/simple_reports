using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SimpleReports.PageModel;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.Pdf.Tests
{
    /// <summary>
    /// T-PDF-01, -02 and -05 on every golden Page Model (tests/layout/golden), read back with the Page Model reader and
    /// drawn without the report or its data: the PDF writer depends on the Page Model only.
    /// </summary>
    public sealed class GoldenPdfTests
    {
        private static readonly DateTime Now = new DateTime(2026, 11, 24, 9, 0, 0);

        private static string Golden => Path.Combine(TestPaths.Root, "tests", "layout", "golden");

        public static IEnumerable<object[]> GoldenFiles() =>
            Directory.GetFiles(Golden, "*.pagemodel.json").OrderBy(f => f, StringComparer.Ordinal)
                .SelectMany(f => new[] { new object[] { Path.GetFileName(f), PdfChecks.Product }, new object[] { Path.GetFileName(f), PdfChecks.Writer } });

        private static PageModelDocument Read(string name) => PageModelJsonReader.ReadFile(Path.Combine(Golden, name), new[] { TestPaths.Fonts });

        [Theory]
        [MemberData(nameof(GoldenFiles))]
        public void TextLinesSitAtTheirPageModelPositions(string name, string renderer)
        {
            // T-PDF-01.
            PageModelDocument model = Read(name);
            if (PdfChecks.IsGap(renderer, name, model, Now)) return;
            (int checkedLines, List<string> failures) = PdfChecks.TextPositions(model, PdfChecks.Render(model, Now, renderer));
            Assert.True(checkedLines == model.Pages.Sum(p => p.Items.OfType<TextItem>().Count(t => t.Text.Trim().Length > 0)) && checkedLines > 0);
            Assert.True(failures.Count == 0, string.Join("\n", failures.Take(20)));
        }

        [Theory]
        [MemberData(nameof(GoldenFiles))]
        public void FontsAreEmbeddedAsSubsetsOfTheLiberationFiles(string name, string renderer)
        {
            // T-PDF-02: every font is a subset (tag SRxxxx+) of a file from /fonts, and only those (no Microsoft fonts).
            PageModelDocument model = Read(name);
            if (PdfChecks.IsGap(renderer, name, model, Now)) return;
            byte[] pdf = PdfChecks.Render(model, Now, renderer);
            string raw = PdfChecks.Latin1.GetString(pdf);

            List<string> baseFonts = PdfChecks.BaseFonts(pdf);
            Assert.NotEmpty(baseFonts);
            Assert.All(baseFonts, b => Assert.Matches("^SR[A-Z]{4}\\+Liberation(#20)?(Sans|Serif)", b));
            List<Match> files = Regex.Matches(raw, @"/FontFile2\s+(\d+)\s+0\s+R").Cast<Match>().ToList();
            int usedFonts = model.Fonts.Count(f => model.Pages.Any(p => p.Items.OfType<TextItem>().Any(t => t.Font == f.Id)));
            Assert.Equal(usedFonts, files.Count);

            // Subset: each embedded program is smaller than the smallest font file used.
            long smallest = model.Fonts.Min(f => new FileInfo(f.Path).Length);
            foreach (Match file in files)
            {
                Match length1 = Regex.Match(raw, "(?<![0-9])" + file.Groups[1].Value + @" 0 obj\s*<<[^>]*?/Length1\s+(\d+)");
                Assert.True(length1.Success, "FontFile2 object " + file.Groups[1].Value + " without /Length1");
                Assert.True(long.Parse(length1.Groups[1].Value, CultureInfo.InvariantCulture) < smallest / 2, "font program not subset: " + length1.Groups[1].Value + " bytes");
            }
        }

        [Theory]
        [MemberData(nameof(GoldenFiles))]
        public void TheCrossReferenceTableIsValid(string name, string renderer)
        {
            // T-PDF-05: the post-save layer's replacements keep every offset.
            PageModelDocument model = Read(name);
            if (PdfChecks.IsGap(renderer, name, model, Now)) return;
            byte[] pdf = PdfChecks.Render(model, Now, renderer);
            List<string> problems = PdfChecks.XrefProblems(pdf);
            Assert.True(problems.Count == 0, string.Join("\n", problems));
            string raw = PdfChecks.Latin1.GetString(pdf);
            Assert.DoesNotMatch(@"/[A-Z]{6}\+", Regex.Replace(raw, @"/SR[A-Z]{4}\+", ""));
            Assert.DoesNotContain("Created with PDFsharp", raw);   // the trailer comment names the runtime (AD23)
        }

        [Theory]
        [MemberData(nameof(GoldenFiles))]
        public void ReadAndRenderedTwiceGivesTheSameBytes(string name, string renderer)
        {
            // T-DET-01 for the reader path: a Page Model read from JSON gives the same PDF each time.
            if (PdfChecks.IsGap(renderer, name, Read(name), Now)) return;
            Assert.Equal(PdfChecks.Render(Read(name), Now, renderer), PdfChecks.Render(Read(name), Now, renderer));
        }
    }
}
