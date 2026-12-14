using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Printing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using SimpleReports.Diagnostics;
using SimpleReports.PageModel;
using SimpleReports.Pdf;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.WinForms.Tests
{
    /// <summary>The print and preview renderer without a printer: T-GDI-02, -03, -04, -06 (architecture §9.2, AD16).</summary>
    public sealed class RendererTests : IDisposable
    {
        private static readonly DateTime Now = new DateTime(2026, 11, 24, 9, 0, 0);
        private readonly string _folder = Printing.TempFolder();

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
                // A font file loaded into the process stays open until the process ends (G2).
            }
        }

        // ------------------------------------------------------------------ G1: advances

        [Theory]
        [MemberData(nameof(Golden))]
        public void GlyphAdvancesAddUpToTheLineWidthWithinHalfAPixel(string name)
        {
            // G1: every glyph starts at the device pixel nearest to its exact position, so the line ends within half a
            // pixel of x + width at any resolution.
            PageModelDocument model = Printing.Read(name);
            using (var renderer = new GdiPageRenderer(model))
            {
                foreach (double dpi in new[] { 96.0, 300.0, 600.0 })
                {
                    var device = new DeviceSpace(dpi, dpi, 0, 0);
                    foreach (TextItem text in model.Pages.SelectMany(p => p.Items.OfType<TextItem>()).Where(t => t.Text.Length > 0))
                    {
                        int[] dx = renderer.Advances(text, device, out int x);
                        Assert.Equal(text.Text.Length, dx.Length);
                        double end = (x + dx.Sum()) * 72.0 / dpi;
                        Assert.True(Math.Abs(end - (text.X + text.Width)) <= 0.5 * 72.0 / dpi + 0.011,
                            "'" + text.Text + "' at " + dpi + " dpi ends at " + end + ", Page Model " + (text.X + text.Width));
                    }
                }
            }
        }

        public static IEnumerable<object[]> Golden() => Printing.GoldenFiles();

        // ------------------------------------------------------------------ T-GDI-02

        [Theory]
        [InlineData("lay10_text_and_boxes.pagemodel.json", 40, 25)]
        [InlineData("lay12_images.pagemodel.json", 17, 33)]
        public void WithHardMarginsEveryObjectLandsAtItsReportPosition(string name, int marginX, int marginY)
        {
            // T-GDI-02: a printer whose origin is the printable area, (marginX, marginY) device pixels from the paper corner.
            // The page drawn with that offset must be the page without it, moved by exactly the offset: text (GDI) and
            // lines, boxes and images (GDI+) alike, so every object lands at its position on the paper.
            PageModelDocument model = Printing.Read(name);
            const int Dpi = 150;
            using (var renderer = new GdiPageRenderer(model))
            using (Bitmap paper = Draw(renderer, model.Pages[0], Dpi, 0, 0))
            using (Bitmap printable = Draw(renderer, model.Pages[0], Dpi, marginX, marginY))
            {
                byte[] a = Pixels(paper), b = Pixels(printable);
                int stride = paper.Width * 3, ink = 0, different = 0;
                for (int y = 0; y < paper.Height - marginY; y++)
                {
                    for (int x = 0; x < (paper.Width - marginX) * 3; x++)
                    {
                        byte expected = a[(y + marginY) * stride + x + marginX * 3];
                        if (expected < 128) ink++;
                        if (b[y * stride + x] != expected) different++;
                    }
                }
                Assert.True(ink > 1000, "ink: " + ink);
                Assert.Equal(0, different);
            }
        }

        [Fact]
        public void BoxesAndTextSitAtTheirPositionsOnAPage()
        {
            // T-GDI-02 without an offset: a filled box and a text line where the Page Model puts them, at 300 dpi.
            FontEntry font = Models.LiberationSans();
            PageModelDocument model = Models.OnePage(new[] { font },
                new RectItem(72, 72, 144, 36, null, 0, "solid", "#000000", 0, null),
                Models.Text("f1", 72, 200, 24, "IIII", 4 * 24 * 0.2778));
            const int Dpi = 300;
            using (var renderer = new GdiPageRenderer(model))
            using (Bitmap bitmap = Draw(renderer, model.Pages[0], Dpi, 0, 0))
            {
                // The box covers device pixels 300…899 × 300…449.
                Assert.True(Dark(bitmap, 300, 300) && Dark(bitmap, 899, 449) && !Dark(bitmap, 299, 300) && !Dark(bitmap, 300, 451) && !Dark(bitmap, 901, 449));
                // The stems of 'I' stand on the baseline (y = 200 pt = 833 px) and start after the side bearing.
                int baseline = 833;
                Assert.True(Dark(bitmap, 309, baseline - 2) || Dark(bitmap, 310, baseline - 2) || Dark(bitmap, 311, baseline - 2));
                Assert.True(Enumerable.Range(280, 80).All(x => !Dark(bitmap, x, baseline + 2)), "nothing below the baseline");
            }
        }

        [Fact]
        public void ClearTypePreviewBitmapBlendsAgainstWhiteAndScalesGraphicsAtZoomDpi()
        {
            // Regression test: Graphics.FromImage(bitmap).GetHdc() initializes a near-black color-key surface
            // (0x000C0B0D), turning ClearType fringes solid black ("fake bold"). Rendering via a real GDI DIB
            // section preserves smooth ClearType blending against white and scales GDI+ graphics to zoom DPI.
            FontEntry font = Models.LiberationSans();
            PageModelDocument model = Models.OnePage(new[] { font },
                new RectItem(72, 72, 144, 36, null, 0, "solid", "#000000", 0, null),
                Models.Text("f1", 72, 160, 10, "SimpleReports Preview 1234567890", 180));
            const double ZoomDpi = 144.0; // 150% of 96 dpi
            using (var renderer = new GdiPageRenderer(model))
            using (Bitmap bitmap = renderer.RenderPageBitmap(model.Pages[0], ZoomDpi, ZoomDpi, TextDrawing.ClearType))
            {
                // Box at 144 dpi (2 px/pt): covers pixels 144..431 x 144..215.
                Assert.True(Dark(bitmap, 144, 144) && Dark(bitmap, 431, 215)
                    && !Dark(bitmap, 143, 144) && !Dark(bitmap, 144, 217) && !Dark(bitmap, 433, 215));

                // Inspect text band around baseline y = 160 pt = 320 px: must contain both dark ink and
                // intermediate anti-aliased / ClearType subpixel pixels (not 1-bit near-black blobs).
                int inkPixels = 0;
                int intermediatePixels = 0;
                for (int y = 295; y <= 330; y++)
                {
                    for (int x = 140; x <= 420; x++)
                    {
                        Color c = bitmap.GetPixel(x, y);
                        if (c.R == 255 && c.G == 255 && c.B == 255) continue;
                        inkPixels++;
                        bool hasIntermediate = (c.R > 32 && c.R < 224) || (c.G > 32 && c.G < 224) || (c.B > 32 && c.B < 224);
                        if (hasIntermediate) intermediatePixels++;
                    }
                }
                Assert.True(inkPixels > 100, "expected rendered text ink, got " + inkPixels);
                Assert.True(intermediatePixels * 4 >= inkPixels,
                    "expected anti-aliased/ClearType edge pixels, got " + intermediatePixels + " of " + inkPixels + " non-white pixels");
            }
        }

        private static Bitmap Draw(GdiPageRenderer renderer, PageModel.Page page, int dpi, int offsetX, int offsetY)
        {
            var bitmap = new Bitmap((int)(page.Width * dpi / 72), (int)(page.Height * dpi / 72), PixelFormat.Format24bppRgb);
            bitmap.SetResolution(dpi, dpi);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.White);
                renderer.DrawPage(g, page, new DeviceSpace(dpi, dpi, offsetX, offsetY));
            }
            return bitmap;
        }

        private static byte[] Pixels(Bitmap bitmap)
        {
            BitmapData data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try
            {
                int row = bitmap.Width * 3;
                var bytes = new byte[row * bitmap.Height];
                for (int y = 0; y < bitmap.Height; y++) Marshal.Copy(data.Scan0 + y * data.Stride, bytes, y * row, row);
                return bytes;
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
        }

        private static bool Dark(Bitmap bitmap, int x, int y) => bitmap.GetPixel(x, y).GetBrightness() < 0.5f;

        // ------------------------------------------------------------------ T-GDI-03

        [Fact]
        public void AnInvalidPrinterGivesSR5001()
        {
            PageModelDocument model = Printing.Read("lay10_text_and_boxes.pagemodel.json");
            var ex = Assert.Throws<ReportException>(() => PageModelPrinter.Print(model, "SimpleReports no such printer", 1, false, false));
            Assert.Equal(DiagnosticCodes.PrinterNotValid, Assert.Single(ex.Diagnostics).Code);
            Assert.Contains("SimpleReports no such printer", ex.Message);
            Assert.Equal(DiagnosticCodes.PrinterNotValid, Assert.Throws<ReportException>(() => PageModelPrinter.CheckPrinter(" ")).Diagnostics[0].Code);
        }

        [Fact]
        public void CopiesCollationAndDuplexAreSetOnThePrinterSettings()
        {
            PageModelDocument model = Printing.Read("lay10_text_and_boxes.pagemodel.json");
            using (PageModelPrintDocument document = PageModelPrinter.CreateDocument(model, "any printer", 3, true, true))
            {
                Assert.Equal("any printer", document.PrinterSettings.PrinterName);
                Assert.Equal(3, document.PrinterSettings.Copies);
                Assert.True(document.PrinterSettings.Collate);
                Assert.Equal(Duplex.Vertical, document.PrinterSettings.Duplex);
                Assert.IsType<StandardPrintController>(document.PrintController);   // no progress window
                Assert.Equal("lay10_text_and_boxes", document.DocumentName);
            }
            using (PageModelPrintDocument document = PageModelPrinter.CreateDocument(model, "any printer", 1, false, false))
            {
                Assert.Equal(1, document.PrinterSettings.Copies);
                Assert.False(document.PrinterSettings.Collate);
                Assert.Equal(Duplex.Simplex, document.PrinterSettings.Duplex);   // as the hosts print today
            }
            Assert.Throws<ArgumentOutOfRangeException>(() => PageModelPrinter.CreateDocument(model, "any printer", 0, false, false));
        }

        [Fact]
        public void APaperThePrinterDoesNotHaveIsACustomSize()
        {
            PageModelDocument model = Printing.Read("lay11_paper_custom.pagemodel.json");
            PageModel.Page page = model.Pages[0];
            using (var document = new PageModelPrintDocument(model))
            {
                document.PrinterSettings.PrinterName = "SimpleReports no such printer";
                var settings = new PageSettings();
                document.ApplyPageSettings(settings, page);
                Assert.Equal((int)Math.Round(Math.Min(page.Width, page.Height) / 72 * 100), settings.PaperSize.Width);
                Assert.Equal((int)Math.Round(Math.Max(page.Width, page.Height) / 72 * 100), settings.PaperSize.Height);
            }
        }

        // ------------------------------------------------------------------ T-GDI-04, preview dialog

        [Fact]
        public void SaveAsPdfWritesTheBytesOfThePdfRenderer()
        {
            // T-GDI-04 on the Page Model (the facade test compares with RenderPdf for the same request).
            PageModelDocument model = Printing.Read("lay08_spans_and_subreport.pagemodel.json");
            string file = Path.Combine(_folder, "saved.pdf");
            Models.OnSta(() =>
            {
                using (PageModelPreviewDialog dialog = PageModelPrinter.CreatePreview(model, new PdfOptions(Now), true, CultureInfo.GetCultureInfo("de-DE")))
                    dialog.SaveAsPdf(file);
            });
            byte[] expected;
            using (var stream = new MemoryStream())
            {
                PdfRenderer.Render(model, stream, new PdfOptions(Now));
                expected = stream.ToArray();
            }
            Assert.Equal(expected, File.ReadAllBytes(file));
        }

        [Fact]
        public void ThePreviewHasSaveAsPdfAndAPrintButtonOnlyWhenPrintingIsAllowed()
        {
            PageModelDocument model = Printing.Read("lay10_text_and_boxes.pagemodel.json");
            Models.OnSta(() =>
            {
                using (PageModelPreviewDialog dialog = PageModelPrinter.CreatePreview(model, new PdfOptions(Now), true, CultureInfo.GetCultureInfo("de-DE")))
                {
                    Assert.NotNull(dialog.PrintButton);
                    Assert.Equal("Drucken…", dialog.PrintButton!.Text);
                    Assert.Equal("Als PDF speichern…", dialog.SavePdfButton.Text);
                    Assert.Equal("lay10_text_and_boxes", dialog.Text);
                    Assert.Same(model, dialog.Document.Model);
                    Assert.NotNull(dialog.PreviewControl);
                    Assert.Equal(1.0, dialog.PreviewControl.ZoomFactor, 3);
                }
                using (PageModelPreviewDialog dialog = PageModelPrinter.CreatePreview(model, new PdfOptions(Now), false, CultureInfo.GetCultureInfo("en-US")))
                {
                    Assert.Null(dialog.PrintButton);
                    Assert.Equal("Save as PDF…", dialog.SavePdfButton.Text);
                }
            });
        }

        [Fact]
        public void WithoutAnOwnerTheDialogsBelongToAnInvisibleTopmostWindow()
        {
            // M-02: called from a console program, the print dialog opened behind the console. Without an owner and without
            // an active window, dialogs get an invisible topmost owner in the middle of the screen, so they open in front.
            Models.OnSta(() =>
            {
                using (System.Windows.Forms.Form owner = PageModelPrinter.FrontOwner())
                {
                    Assert.True(owner.TopMost);
                    Assert.False(owner.ShowInTaskbar);
                    Assert.Equal(0, owner.Opacity);
                    Assert.Equal(new Size(1, 1), owner.Size);
                    Assert.True(System.Windows.Forms.Screen.PrimaryScreen!.WorkingArea.Contains(owner.Location));
                }
            });
        }

        // ------------------------------------------------------------------ T-GDI-06

        [Fact]
        public void AFontOfTheSameNameFromAnotherFileGivesSR5030()
        {
            // T-GDI-06: two different files with the face name "Probe Gdi" (Liberation Sans and Serif, renamed) are both
            // loaded into the process. GDI selects one of them by name, so the Page Model of the other one must fail.
            FontEntry sans = Renamed("sans", "LiberationSans-Regular.ttf", "Liberation Sans");
            FontEntry serif = Renamed("serif", "LiberationSerif-Regular.ttf", "Liberation Serif");
            PageModelDocument a = Models.OnePage(new[] { sans }, Models.Text("f1", 72, 100, 12, "Wolkenkratzer", 80));
            PageModelDocument b = Models.OnePage(new[] { serif }, Models.Text("f1", 72, 100, 12, "Wolkenkratzer", 80));
            using (var first = new GdiPageRenderer(a))
            using (var second = new GdiPageRenderer(b))
            {
                var failures = new List<ReportException>();
                foreach (GdiPageRenderer renderer in new[] { first, second })
                {
                    try
                    {
                        renderer.Verify();
                    }
                    catch (ReportException ex)
                    {
                        failures.Add(ex);
                    }
                }
                ReportException failure = Assert.Single(failures);
                Diagnostic diagnostic = Assert.Single(failure.Diagnostics);
                Assert.Equal(DiagnosticCodes.PrinterFontMismatch, diagnostic.Code);
                Assert.Contains("Probe Gdi", diagnostic.Message);
                Assert.NotNull(diagnostic.Suggestion);
            }
        }

        [Fact]
        public void AFontFileIsLoadedIntoTheProcessOnce()
        {
            // T-GDI-06: a file registered twice, or the same bytes under another path, are not added again.
            string copy = Path.Combine(_folder, "copy.ttf");
            File.Copy(Path.Combine(TestPaths.Fonts, "LiberationSans-Italic.ttf"), copy);
            var font = new FontEntry("f1", "Liberation Sans", false, true, Path.Combine(TestPaths.Fonts, "LiberationSans-Italic.ttf"), Models.Hash(copy));
            var same = new FontEntry("f1", "Liberation Sans", false, true, copy, Models.Hash(copy));
            GdiFonts.Register(font);
            int count = GdiFonts.Count;
            GdiFonts.Register(font);
            GdiFonts.Register(same);
            Assert.Equal(count, GdiFonts.Count);
            Assert.Empty(GdiFonts.Verify(new[] { font, same }));
        }

        [Fact]
        public void TheLiberationFontsAreDrawnFromTheirOwnFilesAlthoughTheyAreNotInstalled()
        {
            // G2: the golden Page Models' fonts verify, i.e. GDI selects exactly the Page Model's files.
            foreach (object[] name in Printing.GoldenFiles())
                using (var renderer = new GdiPageRenderer(Printing.Read((string)name[0])))
                    renderer.Verify();
        }

        private FontEntry Renamed(string folder, string file, string family)
        {
            string dir = Path.Combine(_folder, folder);
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "ProbeGdi-Regular.ttf");
            File.WriteAllBytes(path, FontRenamer.Rename(File.ReadAllBytes(Path.Combine(TestPaths.Fonts, file)), family, "Probe Gdi"));
            return Models.Font("f1", "Probe Gdi", path);
        }
    }
}
