using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using SimpleReports.PageModel;
using SimpleReports.Tests;
using SkiaSharp;
using Xunit;

namespace SimpleReports.Compare.Tests
{
    /// <summary>The report of a comparison (verdicts, JSON, HTML, summary) and level 3.</summary>
    public sealed class ReportTests
    {
        private static PageModelDocument Golden(string name) =>
            PageModelJsonReader.ReadFile(Path.Combine(TestPaths.Root, "tests", "layout", "golden", name + ".pagemodel.json"), new[] { TestPaths.Fonts });

        /// <summary>The model with one text changed and all others moved by <paramref name="dx"/>.</summary>
        private static PageModelDocument Changed(PageModelDocument m, string? text, string? to, double dx = 0, int pages = int.MaxValue) =>
            new PageModelDocument(m.Version, m.Report, m.Fonts, m.Images, m.Pages.Take(pages).Select(p => new Page(p.Number, p.LogicalNumber, p.Width, p.Height, p.Landscape,
                p.Items.Select(i => i is TextItem t ? new TextItem(t.X + dx, t.Baseline, t.Font, t.Size, t.Color, t.Text == text ? to! : t.Text, t.Width, t.Underline, t.Strike, t.Clip, t.Source) : i).ToList()))
                .ToList());

        private static DiffReport Compare(PageModelDocument reference, PageModelDocument ours) => DiffReport.Compare("r", "r.pdf", Kit.Render(reference), "r.pagemodel.json", ours);

        [Fact]
        public void APageCountMismatchFailsLevel1()
        {
            PageModelDocument model = Golden("lay08_spans_and_subreport");
            Assert.True(model.Pages.Count > 1);
            DiffReport report = Compare(model, Changed(model, null, null, pages: model.Pages.Count - 1));
            Assert.False(report.Level1Pass);
            Assert.True(report.Level2Pass);
            Assert.False(report.Pass);
        }

        [Fact]
        public void AWrongValueFailsTheContentOnly()
        {
            // The position tolerance must never hide a wrong value (test plan §5).
            PageModelDocument model = Golden("lay08_spans_and_subreport");
            DiffReport report = Compare(Changed(model, "Spans and subreports", "Spans and Subreports"), model);
            Assert.True(report.Level1Pass && report.Level2Pass, report.Summary());
            Assert.False(report.ContentPass);
            Assert.Equal(model.Pages.Count, report.Count(RunResult.Missing));   // the page header
            Assert.All(report.Text.Outcomes.Where(o => o.Result == RunResult.Missing), o => Assert.Equal("Spans and Subreports", o.ReferenceText));
            Assert.False(report.Pass);
        }

        [Fact]
        public void ShiftedTextFailsLevel2Only()
        {
            PageModelDocument model = Golden("lay08_spans_and_subreport");
            DiffReport report = Compare(model, Changed(model, null, null, dx: 3));
            Assert.True(report.Level1Pass && report.ContentPass, report.Summary());
            Assert.Equal(0, report.Level2Score);
            Assert.True(Compare(model, Changed(model, null, null, dx: 1.5)).Pass);
        }

        /// <summary>The model with every line and box changed by <paramref name="change"/>; null leaves the item out.</summary>
        private static PageModelDocument WithStrokes(PageModelDocument m, Func<PageItem, PageItem?> change) =>
            new PageModelDocument(m.Version, m.Report, m.Fonts, m.Images, m.Pages.Select(p => new Page(p.Number, p.LogicalNumber, p.Width, p.Height, p.Landscape,
                p.Items.Select(i => i is LineItem || i is RectItem ? change(i) : i).Where(i => i != null).Select(i => i!).ToList())).ToList());

        private static LineItem Line(LineItem l, double dx = 0, double longer = 0) =>
            new LineItem(l.X1 + dx, l.Y1, l.X2 + dx, l.Y2 + longer, l.Width, l.Color, l.Style, l.Source);

        [Fact]
        public void ALineThatIsTooLongMissingOrMovedFailsTheLinesOnly()
        {
            // T-CB-04 (WP32): text levels do not see a line drawn too far.
            PageModelDocument model = Golden("lay08_spans_and_subreport");
            bool Vertical(PageItem i) => i is LineItem l && l.X1 == l.X2;
            Assert.Contains(model.Pages.SelectMany(p => p.Items), Vertical);

            DiffReport longer = Compare(model, WithStrokes(model, i => Vertical(i) ? Line((LineItem)i, longer: 20) : i));
            Assert.True(longer.Level1Pass && longer.Level2Pass && longer.ContentPass, longer.Summary());
            Assert.False(longer.LinesPass || longer.Pass);
            Assert.All(longer.Lines, d => Assert.True(d.Ours && d.Part.Vertical && Math.Abs(d.Part.To - d.Part.From - 20) < 0.5, d.ToString()));

            DiffReport missing = Compare(model, WithStrokes(model, i => Vertical(i) ? null : i));
            Assert.False(missing.LinesPass);
            Assert.All(missing.Lines, d => Assert.False(d.Ours));

            DiffReport moved = Compare(model, WithStrokes(model, i => Vertical(i) ? Line((LineItem)i, dx: 5) : i));
            Assert.Contains(moved.Lines, d => d.Ours);
            Assert.Contains(moved.Lines, d => !d.Ours);
            Assert.True(Compare(model, WithStrokes(model, i => Vertical(i) ? Line((LineItem)i, dx: 1.5) : i)).Pass);
        }

        [Fact]
        public void TheJsonReportHasTheFigures()
        {
            PageModelDocument model = Golden("lay08_spans_and_subreport");
            DiffReport report = Compare(Changed(model, "Spans and subreports", "Spans and Subreports"), model);
            report.ComparePixels(Kit.Render(model), Kit.Render(model), 50);
            using JsonDocument json = JsonDocument.Parse(DiffOutput.Json(report));
            JsonElement root = json.RootElement;
            Assert.False(root.GetProperty("pass").GetBoolean());
            Assert.True(root.GetProperty("level1").GetProperty("pass").GetBoolean());
            Assert.Equal(report.Runs, root.GetProperty("level2").GetProperty("runs").GetInt32());
            Assert.Equal(model.Pages.Count, root.GetProperty("content").GetProperty("missing").GetInt32());
            Assert.Equal(1, root.GetProperty("level3").GetProperty("score").GetDouble());
            JsonElement difference = root.GetProperty("level2").GetProperty("differences").EnumerateArray().First();
            Assert.Equal(("missing", "Spans and subreports", "Spans and Subreports"),
                (difference.GetProperty("result").GetString(), difference.GetProperty("text").GetString(), difference.GetProperty("referenceText").GetString()));
        }

        [Fact]
        public void TheHtmlReportIsSelfContainedAndEncodesTexts()
        {
            PageModelDocument model = Golden("lay08_spans_and_subreport");
            PageModelDocument changed = Changed(model, "Spans and subreports", "<script>&");
            DiffReport report = Compare(model, changed);
            report.ComparePixels(Kit.Render(model), Kit.Render(changed), 50);
            string html = DiffOutput.Html(report);
            Assert.DoesNotContain("<script", html);
            Assert.Contains("&lt;script&gt;&amp;", html);
            Assert.DoesNotContain("http", html);
            Assert.Contains("src=\"data:image/png;base64,", html);
            Assert.Contains("FAIL", html);
        }

        [Fact]
        public void TheSummaryListsEveryReport()
        {
            PageModelDocument model = Golden("lay08_spans_and_subreport");
            var entries = new List<BatchEntry> { new BatchEntry("a/x 1", Compare(model, model), "a\\x 1\\ours.diff.html", null), new BatchEntry("b", null, null, "crystal.pdf is missing.") };
            string html = DiffOutput.SummaryHtml("Summary", entries);
            Assert.Contains("href=\"a/x%201/ours.diff.html\"", html);
            Assert.Contains("1 of 2 pass.", html);
            string[] lines = DiffOutput.SummaryTsv(entries).TrimEnd('\n').Split('\n');
            Assert.Equal(3, lines.Length);
            Assert.All(lines, l => Assert.Equal(lines[0].Count(c => c == '\t'), l.Count(c => c == '\t')));
            Assert.StartsWith("a/x 1\tPASS\t", lines[1]);
            Assert.StartsWith("b\tERROR\t", lines[2]);
        }

        [Fact]
        public void AFileThatIsNoPdfIsAnInvalidReference()
        {
            Assert.Throws<InvalidReferenceException>(() => ReferencePdf.Read(new byte[] { 1, 2, 3 }));
            Assert.Throws<InvalidReferenceException>(() => ReferencePdf.Read(Kit.Render(Golden("lay12_images")).Take(400).ToArray()));
        }

        // ------------------------------------------------------------------ level 3

        private static SKBitmap Bitmap(int width, int height, params (int X, int Y)[] black)
        {
            var bitmap = new SKBitmap(width, height);
            bitmap.Erase(SKColors.White);
            foreach ((int x, int y) in black) bitmap.SetPixel(x, y, SKColors.Black);
            return bitmap;
        }

        [Fact]
        public void PixelsOnePixelAwayAgreeTwoPixelsAwayDiffer()
        {
            using (SKBitmap a = Bitmap(20, 20, (5, 5)), near = Bitmap(20, 20, (6, 5)), far = Bitmap(20, 20, (8, 5)), empty = Bitmap(20, 20))
            using (PixelDiff same = PixelDiff.Compare(a, a), one = PixelDiff.Compare(a, near), three = PixelDiff.Compare(a, far), none = PixelDiff.Compare(empty, empty))
            {
                Assert.Equal(1, same.Score);
                Assert.Equal(1, one.Score);
                Assert.Equal(0, three.Score);
                Assert.Equal(1, none.Score);
                SKColor reference = three.Image.GetPixel(5, 5), ours = three.Image.GetPixel(8, 5);
                Assert.True(reference.Red > 200 && reference.Blue < 80, "reference only: " + reference);
                Assert.True(ours.Blue > 200 && ours.Red < 80, "ours only: " + ours);
            }
        }

        [Fact]
        public void PagesOfDifferentSizeAreComparedOnTheLargerOne()
        {
            using (SKBitmap a = Bitmap(20, 20, (5, 5)), b = Bitmap(22, 21, (5, 5)))
            using (PixelDiff diff = PixelDiff.Compare(a, b))
            {
                Assert.Equal((22, 21), (diff.Image.Width, diff.Image.Height));
                Assert.Equal(1, diff.Score);
            }
        }

        // ------------------------------------------------------------------ T-PDF-03

        /// <summary>
        /// T-PDF-03: pages of golden reports as PDFium draws them: lines, boxes, colors, images, text. After an intended
        /// change set SR_UPDATE_GOLDEN=1 and look at the images.
        /// </summary>
        [Theory]
        [InlineData("lay08_spans_and_subreport", 1)]
        [InlineData("lay10_text_and_boxes", 1)]
        [InlineData("lay12_images", 1)]
        public void PagesLookLikeTheirPngGoldens(string name, int page)
        {
            string file = Path.Combine(TestPaths.Root, "tests", "layout", "golden", name + "-" + page + ".png");
            using (SKBitmap drawn = PdfRaster.Page(Kit.Render(Golden(name)), page - 1, 72))
            {
                if (Environment.GetEnvironmentVariable("SR_UPDATE_GOLDEN") == "1") PdfRaster.SavePng(drawn, file);
                Assert.True(File.Exists(file), "No golden image " + file + "; write it with SR_UPDATE_GOLDEN=1 and look at it.");
                using (SKBitmap golden = SKBitmap.Decode(file))
                {
                    Assert.Equal((golden.Width, golden.Height), (drawn.Width, drawn.Height));
                    int differing = golden.Pixels.Zip(drawn.Pixels).Count(p => Math.Abs(p.First.Red - p.Second.Red) > 16 || Math.Abs(p.First.Green - p.Second.Green) > 16 || Math.Abs(p.First.Blue - p.Second.Blue) > 16);
                    Assert.True(differing == 0, differing + " pixels differ from " + file);
                }
            }
        }
    }
}
