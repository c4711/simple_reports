using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SimpleReports.PageModel;
using SimpleReports.Pdf;
using SimpleReports.Tests;
using Xunit;
using Xunit.Abstractions;
using PdfPigDocument = UglyToad.PdfPig.PdfDocument;

namespace SimpleReports.WinForms.Tests
{
    /// <summary>One print job at a time: the tests share the spooler and the PDF printer.</summary>
    [CollectionDefinition("Printer", DisableParallelization = true)]
    public sealed class PrinterCollection
    {
    }

    /// <summary>
    /// T-GDI-01, T-GDI-05 and T-FONT-04 on every golden Page Model, printed through the product's print path to
    /// "Microsoft Print to PDF" (600 dpi) with the Liberation fonts, which are not installed in Windows.
    /// </summary>
    [Collection("Printer")]
    [Trait("Category", "Print")]
    public sealed class PrintTests : IDisposable
    {
        private static readonly DateTime Now = new DateTime(2026, 11, 24, 9, 0, 0);
        private readonly string _folder = Printing.TempFolder();
        private readonly ITestOutputHelper _output;

        public PrintTests(ITestOutputHelper output)
        {
            _output = output;
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
            }
        }

        public static IEnumerable<object[]> GoldenFiles() => Printing.GoldenFiles();

        [Theory]
        [MemberData(nameof(GoldenFiles))]
        public void EveryGlyphLandsWithinHalfAPointOfItsPageModelPosition(string name)
        {
            // T-GDI-01 (K3 measured 0.17 pt) and T-FONT-04: every line prints with the Page Model's text, so print and
            // PDF break lines identically (the PDF side is T-PDF-01).
            PageModelDocument model = Printing.Read(name);
            byte[] printed = Printing.PrintToPdf(model, Path.Combine(_folder, "printed.pdf"));

            GlyphChecks.Result result = GlyphChecks.Check(model, printed, 0.5);
            _output.WriteLine(name + ": " + result.Lines + " lines, " + result.Glyphs + " glyphs, max " + result.MaxDx.ToString("0.000") + " / " + result.MaxDy.ToString("0.000") + " pt");
            // A line that is not found is a failure, so every line with a visible glyph was checked.
            Assert.True(result.Failures.Count == 0, string.Join("\n", result.Failures.Take(30)));
            Assert.True(result.Glyphs > 0);
        }

        [Theory]
        [MemberData(nameof(GoldenFiles))]
        public void TextReachesThePrinterAsRealText(string name)
        {
            // T-GDI-05 (K3 finding 1): fonts and text, no images for text, and a file size like the PDF renderer's.
            PageModelDocument model = Printing.Read(name);
            byte[] printed = Printing.PrintToPdf(model, Path.Combine(_folder, "printed.pdf"));
            byte[] ours;
            using (var stream = new MemoryStream())
            {
                PdfRenderer.Render(model, stream, new PdfOptions(Now));
                ours = stream.ToArray();
            }

            // The driver embeds each font the pages use as a TrueType program (no bitmap Type 3 fonts).
            string raw = System.Text.Encoding.GetEncoding(28591).GetString(printed);
            int usedFonts = model.Fonts.Count(f => model.Pages.Any(p => p.Items.OfType<TextItem>().Any(t => t.Font == f.Id && t.Text.Trim().Length > 0)));
            Assert.True(Regex.Matches(raw, "/FontFile2").Count >= usedFonts, "embedded fonts: " + Regex.Matches(raw, "/FontFile2").Count + " for " + usedFonts + " used");
            Assert.DoesNotContain("/Type3", raw);

            using (PdfPigDocument document = PdfPigDocument.Open(printed))
            {
                foreach (SimpleReports.PageModel.Page page in model.Pages)
                {
                    var pdfPage = document.GetPage(page.Number);
                    int glyphs = page.Items.OfType<TextItem>().Sum(t => t.Text.Count(c => c != ' '));
                    int letters = pdfPage.Letters.Count(l => l.Value.Trim().Length > 0);
                    Assert.True(letters >= glyphs * 9 / 10, "page " + page.Number + ": " + letters + " letters for " + glyphs + " glyphs");
                    int images = pdfPage.GetImages().Count();
                    Assert.True(images == page.Items.OfType<ImageItem>().Count(), "page " + page.Number + ": " + images + " images for " + page.Items.OfType<ImageItem>().Count() + " image items");
                }
            }
            _output.WriteLine(name + ": printed " + printed.Length + " bytes, PDF renderer " + ours.Length + " bytes");
            Assert.True(printed.Length <= 4 * ours.Length + 200000, "printed " + printed.Length + " bytes, PDF renderer " + ours.Length);
        }

        [Theory]
        [MemberData(nameof(GoldenFiles))]
        public void ThePaperIsThePageSizeWhereThePrinterHasIt(string name)
        {
            // Paper size and orientation from the report (spec §6): A4, A4 landscape and A5 are papers of the PDF printer;
            // a custom size it does not offer falls back to the driver's choice.
            PageModelDocument model = Printing.Read(name);
            byte[] printed = Printing.PrintToPdf(model, Path.Combine(_folder, "printed.pdf"));
            var papers = new System.Drawing.Printing.PrinterSettings { PrinterName = Printing.PdfPrinter }.PaperSizes.Cast<System.Drawing.Printing.PaperSize>().ToList();
            using (PdfPigDocument document = PdfPigDocument.Open(printed))
            {
                foreach (SimpleReports.PageModel.Page page in model.Pages)
                {
                    double shortSide = Math.Min(page.Width, page.Height) / 72 * 100, longSide = Math.Max(page.Width, page.Height) / 72 * 100;
                    if (!papers.Any(p => p.Kind != System.Drawing.Printing.PaperKind.Custom && Math.Abs(p.Width - shortSide) <= 4 && Math.Abs(p.Height - longSide) <= 4)) continue;
                    var pdfPage = document.GetPage(page.Number);
                    Assert.True(Math.Abs(pdfPage.Width - page.Width) < 1.5 && Math.Abs(pdfPage.Height - page.Height) < 1.5,
                        "page " + page.Number + ": printed " + pdfPage.Width + " x " + pdfPage.Height + ", Page Model " + page.Width + " x " + page.Height);
                }
            }
        }
        [Theory]
        [InlineData("lay10_text_and_boxes.pagemodel.json", PaperKind.A4, false)]
        [InlineData("lay11_paper_landscape.pagemodel.json", PaperKind.A4, true)]
        [InlineData("lay03_growing_text.pagemodel.json", PaperKind.A5, false)]
        public void PaperAndOrientationComeFromThePage(string name, PaperKind kind, bool landscape)
        {
            PageModelDocument model = Printing.Read(name);
            using (var document = new PageModelPrintDocument(model))
            {
                document.PrinterSettings.PrinterName = Printing.PdfPrinter;
                var settings = new PageSettings(document.PrinterSettings);
                document.ApplyPageSettings(settings, model.Pages[0]);
                Assert.Equal(kind, settings.PaperSize.Kind);
                Assert.Equal(landscape, settings.Landscape);
                Assert.Equal(0, settings.Margins.Left);
            }
        }


        [Fact]
        public void ThePreviewDrawsTheSameTextRecordsAsThePrintout()
        {
            // T-GDI-07 (AD16 G3): PrintPreviewDialog's controller records the pages into metafiles through the same code.
            // Every text line is one ExtTextOutW record with the line start, the baseline and the glyph advances the
            // printer gets, in device units of the preview's reference printer (600 dpi); T-GDI-01 measured where those
            // land on paper. Rasterized as the preview control shows it, every line is visible ink at its place.
            foreach (object[] golden in Printing.GoldenFiles())
            {
                string name = (string)golden[0];
                PageModelDocument model = Printing.Read(name);
                PreviewPageInfo[] pages = PreviewCapture.Capture(model, Printing.PdfPrinter);
                Assert.Equal(model.Pages.Count, pages.Length);
                using (var renderer = new GdiPageRenderer(model))
                {
                    for (int p = 0; p < pages.Length; p++)
                    {
                        var metafile = (Metafile)pages[p].Image;
                        MetafileHeader header = metafile.GetMetafileHeader();
                        var device = new DeviceSpace(Math.Round(header.DpiX), Math.Round(header.DpiY), 0, 0);
                        Assert.Equal(600, device.DpiX);
                        List<TextItem> texts = model.Pages[p].Items.OfType<TextItem>().Where(t => t.Text.Length > 0).ToList();
                        List<PreviewCapture.TextRecord> records = PreviewCapture.TextRecords(metafile);
                        Assert.True(texts.Count == records.Count, name + " page " + (p + 1) + ": " + records.Count + " text records for " + texts.Count + " lines");
                        for (int i = 0; i < texts.Count; i++)
                        {
                            int[] dx = renderer.Advances(texts[i], device, out int x);
                            Assert.Equal(texts[i].Text, records[i].Text);
                            Assert.Equal(x, records[i].X);
                            Assert.Equal(device.Y(texts[i].Baseline), records[i].Y);
                            Assert.Equal(dx, records[i].Dx);
                        }

                        const int Dpi = 150;
                        using (Bitmap bitmap = PreviewCapture.Rasterize(pages[p], Dpi))
                        {
                            foreach (TextItem text in texts.Where(t => t.Text.Trim().Length > 0 && t.Clip == null))
                            {
                                int left = (int)(text.X * Dpi / 72), right = (int)Math.Ceiling((text.X + text.Width) * Dpi / 72);
                                int top = (int)((text.Baseline - text.Size * 0.8) * Dpi / 72), bottom = (int)Math.Ceiling((text.Baseline + text.Size * 0.25) * Dpi / 72);
                                bool ink = false;
                                for (int y = top; y <= bottom && !ink; y++)
                                    for (int x = left; x <= right && !ink; x++)
                                        ink = bitmap.GetPixel(x, y).GetBrightness() < 0.35f;
                                Assert.True(ink, name + ": no ink for '" + text.Text + "'");
                            }
                        }
                    }
                }
            }
        }
    }
}
