using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SimpleReports.PageModel;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.Compare.Tests
{
    /// <summary>T-CB-04: the diff against itself (K14 T1 and T2).</summary>
    public sealed class SelfTests
    {
        private static string Golden => Path.Combine(TestPaths.Root, "tests", "layout", "golden");

        public static IEnumerable<object[]> GoldenFiles() =>
            Directory.GetFiles(Golden, "*.pagemodel.json").OrderBy(f => f, StringComparer.Ordinal).Select(f => new object[] { Path.GetFileName(f) });

        [Theory]
        [MemberData(nameof(GoldenFiles))]
        public void APageModelEqualsItsOwnPdfOnEveryLevel(string name)
        {
            PageModelDocument model = PageModelJsonReader.ReadFile(Path.Combine(Golden, name), new[] { TestPaths.Fonts });
            byte[] pdf = Kit.Render(model);
            DiffReport report = DiffReport.Compare(name, "reference.pdf", pdf, name, model);
            report.ComparePixels(pdf, pdf, 72);
            Assert.True(report.Runs > 0);
            Assert.True(report.Pass, report.Summary() + "\n" + string.Join("\n", report.Text.Outcomes.Where(o => o.Result != RunResult.Pass).Select(o => o.Result + " " + o.Run.Text)));
            Assert.Equal(1, report.Level2Score);
            Assert.Equal(1, report.PixelScore);
            Assert.All(report.Text.Outcomes, o => Assert.True(Math.Abs(o.Dx) <= 0.1 && Math.Abs(o.Dy) <= 0.1, o.Run.Text + " off by " + o.Dx + "/" + o.Dy));
        }

        [Fact]
        public void InjectedErrorsAreDetectedExactly()
        {
            var kit = new Kit();
            for (int page = 1; page <= 3; page++)
                for (int row = 0; row < 30; row++)
                    kit.Both(page, 40 + 3 * (row % 4), 60 + 20 * row, "Zeile " + page + "/" + row + " Nr. " + (page * 1000 + row * 7), element: "A")
                        .Both(page, 300, 60 + 20 * row, (page * 100 + row) + "," + (10 + row) + " EUR", element: "B");
            Check(ExpectedRun.FromPageModel(kit.Model), () => kit.Pdf);
        }

        /// <summary>Crystal's printouts of K2 and K4, on the dev PC only (spikes/*/out is not in the repository).</summary>
        public static IEnumerable<object[]> CrystalPdfs() => new[]
            {
                "K2_textmetrics/out/crystal/print_line_00_0.pdf", "K2_textmetrics/out/crystal/print_line_02_1.pdf", "K2_textmetrics/out/crystal/print_wrap_00.pdf",
                "K2_textmetrics/out/crystal/print_wrap_03.pdf", "K4_pagination/out/c1_side.pdf", "K4_pagination/out/c2_sub.pdf", "K4_pagination/out/c3_tall.pdf", "K4_pagination/out/c6_stack.pdf",
            }.Where(f => File.Exists(Path.Combine(TestPaths.Root, "spikes", f))).DefaultIfEmpty("").Select(f => new object[] { f });

        [Theory]
        [MemberData(nameof(CrystalPdfs))]
        public void RunsBuiltFromACrystalPdfMatchItAndInjectedErrorsAreDetectedExactly(string file)
        {
            if (file.Length == 0) return;   // not on the dev PC
            byte[] pdf = File.ReadAllBytes(Path.Combine(TestPaths.Root, "spikes", file));
            Check(RunsOf(ReferencePdf.Read(pdf)), () => ReferencePdf.Read(pdf));
        }

        /// <summary>One run per text of a baseline (texts are separated by wide gaps).</summary>
        private static List<ExpectedRun> RunsOf(ReferencePdf pdf)
        {
            var runs = new List<ExpectedRun>();
            for (int page = 1; page <= pdf.Lines.Count; page++)
                foreach (GlyphLine line in pdf.Lines[page - 1].Where(l => l.ByX))
                    for (int i = 0; i < line.Glyphs.Count;)
                    {
                        int first = i++;
                        while (i < line.Glyphs.Count && line.Glyphs[i].X - line.Glyphs[i - 1].Right < 15) i++;
                        string text = new string(line.Glyphs.Skip(first).Take(i - first).Select(g => g.Char).ToArray());
                        runs.Add(new ExpectedRun(page, line.Glyphs[first].X, line.Y, 10, text, "section:S/elem:" + runs.Count, line.Glyphs[i - 1].Right - line.Glyphs[first].X));
                    }
            return runs;
        }

        private static void Check(IReadOnlyList<ExpectedRun> runs, Func<ReferencePdf> reference)
        {
            TextMatch self = TextMatcher.Match(runs, reference());
            Assert.Equal(runs.Count, self.Outcomes.Count(o => o.Result == RunResult.Pass));
            Assert.Equal(0, self.ExtraGlyphs);

            // Texts that occur once, so that an injected error cannot be another text in its place. A single error at a time
            // in neighbouring runs would hide nothing, but a moved run may lie on its neighbour: that is allowed here.
            var random = new Random(14);
            var expected = new Dictionary<ExpectedRun, RunResult>();
            var changed = new List<ExpectedRun>();
            HashSet<string> once = runs.GroupBy(r => r.Content).Where(g => g.Count() == 1).Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
            foreach (ExpectedRun r in runs)
            {
                double u = once.Contains(r.Content) && r.Content.Length > 3 ? random.NextDouble() : 1;
                ExpectedRun run = u < 0.2 ? With(r, dx: 1.5) : u < 0.4 ? With(r, dx: 3) : u < 0.5 ? With(r, dy: 1.5 * r.LineHeight) : u < 0.6 ? With(r, text: r.Text.Substring(0, r.Text.Length - 1) + "#") : r;
                expected.Add(run, u < 0.2 || u >= 0.6 ? RunResult.Pass : u < 0.5 ? RunResult.Moved : RunResult.Missing);
                changed.Add(run);
            }
            TextMatch match = TextMatcher.Match(changed, reference());
            List<string> wrong = match.Outcomes.Where(o => o.Result != expected[o.Run]).Select(o => o.Run.Text + ": " + o.Result + " instead of " + expected[o.Run]).ToList();
            Assert.True(wrong.Count == 0, string.Join("\n", wrong));
            Assert.All(match.Outcomes.Where(o => o.Result == RunResult.Missing), o => Assert.NotNull(o.ReferenceText));
        }

        private static ExpectedRun With(ExpectedRun r, double dx = 0, double dy = 0, string? text = null) =>
            new ExpectedRun(r.Page, r.X + dx, r.Baseline + dy, r.Size, text ?? r.Text, r.Source, r.Width);
    }
}
