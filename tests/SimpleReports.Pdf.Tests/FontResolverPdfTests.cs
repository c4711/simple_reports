using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PdfSharp.Fonts;
using SimpleReports.Data;
using SimpleReports.Diagnostics;
using SimpleReports.PageModel;
using SimpleReports.Processing;
using SimpleReports.Tests;
using UglyToad.PdfPig.Content;
using Xunit;
using PdfPigDocument = UglyToad.PdfPig.PdfDocument;

namespace SimpleReports.Pdf.Tests
{
    /// <summary>
    /// T-PDF-04, the content-addressed font resolver (AD15): two engines whose font folders hold two different fonts
    /// under one family name render in parallel in one process, and each PDF carries its own folder's font.
    /// </summary>
    public sealed class FontResolverPdfTests : IDisposable
    {
        private static readonly DateTime Now = new DateTime(2026, 11, 25, 8, 0, 0);
        private readonly string _root = Path.Combine(Path.GetTempPath(), "sr-resolver-" + Guid.NewGuid().ToString("N"));

        public FontResolverPdfTests()
        {
            Directory.CreateDirectory(_root);
        }

        public void Dispose()
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, true);
        }

        /// <summary>A font folder with one font: <paramref name="source"/> from /fonts, renamed to family "Probe Sans".</summary>
        private string Folder(string name, string source)
        {
            string folder = Path.Combine(_root, name);
            Directory.CreateDirectory(folder);
            byte[] font = File.ReadAllBytes(Path.Combine(TestPaths.Fonts, source));
            string family = source.StartsWith("LiberationSans", StringComparison.Ordinal) ? "Liberation Sans" : "Liberation Serif";
            File.WriteAllBytes(Path.Combine(folder, "ProbeSans-Regular.ttf"), FontRenamer.Rename(font, family, "Probe Sans"));
            return folder;
        }

        private string Report()
        {
            string path = Path.Combine(_root, "probe.report.xml");
            File.WriteAllText(path,
                "<Report xmlns=\"urn:simplereports:v1\" name=\"probe\">\n"
                + "  <Sections>\n    <ReportHeader name=\"RH\" height=\"60\">\n"
                + "      <Text name=\"A\" x=\"0\" y=\"0\" w=\"400\" h=\"16\" font=\"Probe Sans\" size=\"12\">Wolkenkratzer am Mittwoch, 1.234,56 EUR</Text>\n"
                + "      <Text name=\"B\" x=\"0\" y=\"20\" w=\"400\" h=\"16\" font=\"Probe Sans\" size=\"12\">mmmm iiii WWWW llll</Text>\n"
                + "    </ReportHeader>\n  </Sections>\n</Report>\n");
            return path;
        }

        private static (PageModelDocument Model, byte[] Pdf) Render(ReportProcessor processor, string report, string renderer = PdfChecks.Product)
        {
            RenderResult result = processor.Render(processor.Load(report), new RenderRequest(CultureInfo.GetCultureInfo("de-DE"), Now),
                new NoRows(), CancellationToken.None);
            Assert.True(result.PageModel != null, string.Join("\n", result.Diagnostics));
            return (result.PageModel!, PdfChecks.Render(result.PageModel!, Now, renderer));
        }

        private sealed class NoRows : IDataProvider
        {
            public FetchResult Fetch(DataRequest request, CancellationToken cancellationToken) =>
                new FetchResult(new RowSet(request.Fields, new List<Value[]>()), Array.Empty<int>());
        }

        /// <summary>The letters' advance widths come from the embedded font: they add up to the Page Model's width of each line.</summary>
        private static void AssertEmbeddedFontMatches(PageModelDocument model, byte[] pdf)
        {
            using (PdfPigDocument document = PdfPigDocument.Open(pdf))
            {
                UglyToad.PdfPig.Content.Page page = document.GetPage(1);
                foreach (TextItem text in model.Pages[0].Items.OfType<TextItem>())
                {
                    List<Letter> letters = PdfChecks.LettersOf(page, text);
                    Assert.NotEmpty(letters);
                    double width = letters.Last().EndBaseLine.X - letters.First().StartBaseLine.X;
                    // The PDF's widths are whole thousandths of an em per glyph; the other font is off by 10 pt and more.
                    Assert.True(Math.Abs(width - text.Width) < 0.5, "'" + text.Text + "': " + width + " in the PDF, " + text.Width + " in the Page Model");
                }
            }
        }

        [Theory]
        [InlineData(PdfChecks.Product)]
        [InlineData(PdfChecks.Writer)]
        public void TwoEnginesWithDifferentFontFoldersRenderInParallelWithTheirOwnFonts(string renderer)
        {
            string report = Report();
            var sans = new ReportProcessor(new ProcessorOptions(new[] { Folder("sans", "LiberationSans-Regular.ttf") }));
            var serif = new ReportProcessor(new ProcessorOptions(new[] { Folder("serif", "LiberationSerif-Regular.ttf") }));

            // The two fonts lay the same text out differently, so a PDF drawn with the other engine's font would not fit.
            (PageModelDocument sansModel, byte[] sansPdf) = Render(sans, report, renderer);
            (PageModelDocument serifModel, byte[] serifPdf) = Render(serif, report, renderer);
            Assert.NotEqual(sansModel.Pages[0].Items.OfType<TextItem>().First().Width, serifModel.Pages[0].Items.OfType<TextItem>().First().Width);
            AssertEmbeddedFontMatches(sansModel, sansPdf);
            AssertEmbeddedFontMatches(serifModel, serifPdf);

            var failures = new List<string>();
            Parallel.For(0, 40, new ParallelOptions { MaxDegreeOfParallelism = 8 }, i =>
            {
                ReportProcessor processor = i % 2 == 0 ? sans : serif;
                byte[] expected = i % 2 == 0 ? sansPdf : serifPdf;
                if (!Render(processor, report, renderer).Pdf.SequenceEqual(expected))
                    lock (failures) failures.Add("render " + i + " (" + (i % 2 == 0 ? "sans" : "serif") + ") differs");
            });
            Assert.True(failures.Count == 0, string.Join("\n", failures));
        }

        [Fact]
        public void TheSecondFontWithAFullNameInUseGetsItsOwnName()
        {
            // PDFsharp tells fonts apart by full name: the second one is registered as "Probe Sans <8 hex digits>".
            string report = Report();
            var first = new ReportProcessor(new ProcessorOptions(new[] { Folder("first", "LiberationSans-Regular.ttf") }));
            var second = new ReportProcessor(new ProcessorOptions(new[] { Folder("second", "LiberationSerif-Regular.ttf") }));
            List<string> a = PdfChecks.BaseFonts(Render(first, report).Pdf);
            List<string> b = PdfChecks.BaseFonts(Render(second, report).Pdf);
            Assert.Single(a);
            Assert.Single(b);
            Assert.NotEqual(a[0].Substring(7), b[0].Substring(7));
            Assert.All(a.Concat(b), name => Assert.Contains("Probe#20Sans", name));
        }
    }

    /// <summary>
    /// T-PDF-04, second part: a foreign PDFsharp font resolver gives SR5020. It changes PDFsharp's process-wide settings,
    /// so it runs alone, after the parallel tests.
    /// </summary>
    [Collection(ForeignResolverCollection.Name)]
    public sealed class ForeignFontResolverTests
    {
        private sealed class OtherResolver : IFontResolver
        {
            public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic) => null;

            public byte[]? GetFont(string faceName) => null;
        }

        private static PageModelDocument Model()
        {
            var fonts = new[] { new FontEntry("f1", "Liberation Sans", false, false, Path.Combine(TestPaths.Fonts, "LiberationSans-Regular.ttf"), "sha256:x") };
            var items = new PageItem[] { new TextItem(50, 100, "f1", 12, "#000000", "Text", 25, false, null, null) };
            return new PageModelDocument("foreign", fonts, new[] { new SimpleReports.PageModel.Page(1, 1, 595.28, 841.89, false, items) });
        }

        [Fact]
        public void AForeignResolverIsSR5020()
        {
            try
            {
                GlobalFontSettings.ResetFontManagement();
                GlobalFontSettings.FontResolver = new OtherResolver();
                var ex = Assert.Throws<ReportException>(() => PdfChecks.Render(Model(), new DateTime(2026, 11, 25)));
                Diagnostic d = Assert.Single(ex.Diagnostics);
                Assert.Equal("SR5020", d.Code);
                Assert.Contains(typeof(OtherResolver).FullName!, d.Message);
            }
            finally
            {
                GlobalFontSettings.ResetFontManagement();
            }
            // Without the foreign resolver, SimpleReports installs its own again.
            Assert.NotEmpty(PdfChecks.Render(Model(), new DateTime(2026, 11, 25)));
        }
    }

    [CollectionDefinition(Name, DisableParallelization = true)]
    public sealed class ForeignResolverCollection
    {
        public const string Name = "PDFsharp global font settings";
    }
}
