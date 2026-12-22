using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SimpleReports.Benchmarks;
using SimpleReports.Compare;
using SimpleReports.PageModel;
using SkiaSharp;
using Xunit;
using Xunit.Abstractions;

namespace SimpleReports.PdfVisual.Tests
{
    /// <summary>T-PDF-06 and T-PDF-07: the own PDF writer (WP31) draws what the frozen PDFsharp renderer draws.</summary>
    public sealed class WriterAgainstPdfSharpTests : IDisposable
    {
        private readonly PdfScenarios _scenarios = new PdfScenarios();
        private readonly ITestOutputHelper _output;

        public WriterAgainstPdfSharpTests(ITestOutputHelper output)
        {
            _output = output;
        }

        public void Dispose() => _scenarios.Dispose();

        public static IEnumerable<object[]> Names() => VisualDocuments.Names.Select(n => new object[] { n });

        [Theory]
        [MemberData(nameof(Names))]
        public void PagesLookTheSame(string name)
        {
            PageModelDocument model = VisualDocuments.Model(name, _scenarios);
            (byte[] Reference, byte[] Ours)? pdfs = VisualDocuments.Render(name, model);
            if (pdfs == null) return;
            var problems = new List<string>();
            for (int page = 0; page < model.Pages.Count; page++)
            {
                using (SKBitmap reference = PdfRaster.Page(pdfs.Value.Reference, page, PageComparison.Dpi))
                using (SKBitmap ours = PdfRaster.Page(pdfs.Value.Ours, page, PageComparison.Dpi))
                {
                    (int outside, int worst, string where) = PageComparison.Pixels(reference, ours);
                    _output.WriteLine("page " + (page + 1) + ": worst " + worst);
                    if (outside == 0) continue;
                    string folder = Path.Combine(SimpleReports.Tests.TestPaths.Root, "TestResults", "pdf-visual");
                    Directory.CreateDirectory(folder);
                    PdfRaster.SavePng(reference, Path.Combine(folder, name + "-" + (page + 1) + "-pdfsharp.png"));
                    PdfRaster.SavePng(ours, Path.Combine(folder, name + "-" + (page + 1) + "-writer.png"));
                    problems.Add("page " + (page + 1) + ": " + outside + " pixels differ (by up to " + worst + "), first at " + where + " pt; images in " + folder);
                }
            }
            Assert.True(problems.Count == 0, string.Join("\n", problems));
        }

        [Theory]
        [MemberData(nameof(Names))]
        public void FilesSayTheSame(string name)
        {
            PageModelDocument model = VisualDocuments.Model(name, _scenarios);
            (byte[] Reference, byte[] Ours)? pdfs = VisualDocuments.Render(name, model);
            if (pdfs == null) return;
            List<string> problems = PageComparison.Contents(pdfs.Value.Reference, pdfs.Value.Ours, 0.4);
            Assert.True(problems.Count == 0, problems.Count + " differences\n" + string.Join("\n", problems.Take(20)));
        }

        // ------------------------------------------------------------------ the comparison itself

        private static readonly PageItem[] Drawn =
        {
            new RectItem(50, 50, 200, 100, "#000000", 1, "solid", "#E0E0E0", 0, null),
            new LineItem(50, 200, 250, 200, 0.5, "#808080", "solid", null),
            new LineItem(50, 220, 250, 220, 1, "#808080", "dash", null),
        };

        public static IEnumerable<object[]> Changes() => new[]
        {
            new object[] { "line missing", 1, null! },
            new object[] { "line 0.7 pt lower", 1, new LineItem(50, 200.7, 250, 200.7, 0.5, "#808080", "solid", null) },
            new object[] { "line shorter", 1, new LineItem(50, 200, 249, 200, 0.5, "#808080", "solid", null) },
            new object[] { "line solid, not dashed", 2, new LineItem(50, 220, 250, 220, 1, "#808080", "solid", null) },
            new object[] { "box without outline", 0, new RectItem(50, 50, 200, 100, null, 0, "solid", "#E0E0E0", 0, null) },
        };

        [Theory]
        [MemberData(nameof(Changes))]
        public void BothComparisonsFindAChange(string change, int index, object replacement)
        {
            PageItem[] items = Drawn.ToArray();
            if (replacement == null) items = items.Where((_, i) => i != index).ToArray();
            else items[index] = (PageItem)replacement;
            byte[] a = Write(Drawn), b = Write(items);
            using (SKBitmap x = PdfRaster.Page(a, 0, PageComparison.Dpi))
            using (SKBitmap y = PdfRaster.Page(b, 0, PageComparison.Dpi))
                Assert.True(PageComparison.Pixels(x, y).Outside > 0, change + " not seen in the pixels");
            Assert.True(PageComparison.Contents(a, b, 0.4).Count > 0, change + " not seen in the contents");
        }

        [Fact]
        public void ASlightlyDifferentColourIsFoundInTheContents()
        {
            PageItem[] items = Drawn.ToArray();
            items[0] = new RectItem(50, 50, 200, 100, "#000000", 1, "solid", "#E0E0E8", 0, null);
            Assert.Single(PageComparison.Contents(Write(Drawn), Write(items), 0.4));
        }

        private static byte[] Write(PageItem[] items)
        {
            var model = new PageModelDocument("change", new FontEntry[0], new[] { new Page(1, 1, 300, 300, false, items) });
            using (var stream = new MemoryStream())
            {
                Pdf.Writer.PageModelPdfWriter.Render(model, stream, new Pdf.PdfOptions(new DateTime(2026, 12, 22)));
                return stream.ToArray();
            }
        }
    }
}
