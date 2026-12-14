using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using SimpleReports.PageModel;
using SimpleReports.Pdf;
using Xunit;

namespace SimpleReports.WinForms.Tests
{
    /// <summary>
    /// Tests for B6 (modern Fluent preview dialog, reusable ReportPreviewControl, customization, search, navigation,
    /// zoom, spread, thumbnails) and B7 (direct ClearType bitmap rendering at any zoom, default 100 % zoom).
    /// </summary>
    public sealed class PreviewDialogTests : IDisposable
    {
        private static readonly DateTime Now = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "sr-preview-" + Guid.NewGuid().ToString("N"));

        public PreviewDialogTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try { Directory.Delete(_folder, true); } catch (IOException) { }
        }

        [Fact]
        public void DirectClearTypeBitmapRendersSharpTextAtFractionalAndFullZoom()
        {
            // B7: direct ClearType bitmap rendering works cleanly at fractional "Auto"-like zoom (~70 %, 67 dpi)
            // and 100 % (96 dpi) with exact target dimensions and opaque 32bpp RGB surface.
            PageModelDocument model = Printing.Read("lay10_text_and_boxes.pagemodel.json");
            Page page = model.Pages[0];
            using (var renderer = new GdiPageRenderer(model))
            {
                renderer.Verify();
                foreach (double dpi in new[] { 67.0, 96.0, 144.0 })
                {
                    using (Bitmap bmp = renderer.RenderPageBitmap(page, dpi, dpi, TextDrawing.ClearType))
                    {
                        Assert.Equal(PixelFormat.Format32bppRgb, bmp.PixelFormat);
                        Assert.Equal((int)Math.Round(page.Width * dpi / 72.0, MidpointRounding.AwayFromZero), bmp.Width);
                        Assert.Equal((int)Math.Round(page.Height * dpi / 72.0, MidpointRounding.AwayFromZero), bmp.Height);
                        // Page contains rendered ink (non-white pixels)
                        Assert.True(HasNonWhitePixels(bmp), "Expected ink at " + dpi.ToString(CultureInfo.InvariantCulture) + " dpi");
                    }
                }
            }
        }

        [Fact]
        public void PageNavigationZoomSpreadAndThumbnailsWork()
        {
            // B6: multi-page navigation (First/Prev/Next/Last & GoToPage clamping), zoom presets, spread, thumbnail toggle.
            PageModelDocument model = Printing.Read("lay08_spans_and_subreport.pagemodel.json");
            Models.OnSta(() =>
            {
                using (PageModelPreviewDialog dialog = PageModelPrinter.CreatePreview(model, new PdfOptions(Now), CultureInfo.GetCultureInfo("de-DE"), new PreviewOptions()))
                {
                    ReportPreviewControl ctrl = dialog.PreviewControl;
                    Assert.Equal(model.Pages.Count, ctrl.PageCount);
                    Assert.Equal(1, ctrl.CurrentPage);
                    Assert.Equal(1.0, ctrl.ZoomFactor, 3);
                    Assert.Equal(model.Pages.Count > 1, ctrl.ThumbnailsVisible);

                    ctrl.GoToPage(model.Pages.Count);
                    Assert.Equal(model.Pages.Count, ctrl.CurrentPage);
                    ctrl.GoToPage(999);
                    Assert.Equal(model.Pages.Count, ctrl.CurrentPage);
                    ctrl.GoToPage(0);
                    Assert.Equal(1, ctrl.CurrentPage);

                    ctrl.SetZoom(1.5);
                    Assert.Equal(1.5, ctrl.ZoomFactor, 3);
                    Assert.Null(ctrl.ActiveFitMode);

                    ctrl.SetZoom(10.0);
                    Assert.Equal(4.0, ctrl.ZoomFactor, 3);
                    ctrl.SetZoom(0.05);
                    Assert.Equal(0.25, ctrl.ZoomFactor, 3);

                    ctrl.SetZoomMode(PreviewZoomMode.PageWidth);
                    Assert.Equal(PreviewZoomMode.PageWidth, ctrl.ActiveFitMode);
                    ctrl.SetZoomMode(PreviewZoomMode.WholePage);
                    Assert.Equal(PreviewZoomMode.WholePage, ctrl.ActiveFitMode);
                    ctrl.SetZoomMode(PreviewZoomMode.Zoom100);
                    Assert.Null(ctrl.ActiveFitMode);
                    Assert.Equal(1.0, ctrl.ZoomFactor, 3);

                    ctrl.TwoPageSpread = true;
                    Assert.True(ctrl.TwoPageSpread);
                    ctrl.ThumbnailsVisible = false;
                    Assert.False(ctrl.ThumbnailsVisible);
                    ctrl.ThumbnailsVisible = true;
                    Assert.True(ctrl.ThumbnailsVisible);
                }
            });
        }

        [Fact]
        public void InReportTextSearchFindsCyclesAndClearsMatches()
        {
            // B6 (#12, #14): case-insensitive text search over Page Model text items, cycling & closing.
            PageModelDocument model = Printing.Read("lay10_text_and_boxes.pagemodel.json");
            TextItem firstText = model.Pages.SelectMany(p => p.Items).OfType<TextItem>().First(t => t.Text.Trim().Length >= 3);
            string query = firstText.Text.Trim().Substring(0, 3).ToLowerInvariant();

            Models.OnSta(() =>
            {
                using (var control = new ReportPreviewControl(model, new PdfOptions(Now), CultureInfo.GetCultureInfo("de-DE")))
                {
                    Assert.False(control.SearchOpen);
                    control.OpenSearch();
                    Assert.True(control.SearchOpen);

                    int count = control.Search(query);
                    Assert.True(count >= 1);
                    Assert.Equal(count, control.SearchMatchCount);
                    Assert.Equal(1, control.ActiveSearchMatch);

                    control.FindNext();
                    Assert.Equal(count > 1 ? 2 : 1, control.ActiveSearchMatch);
                    control.FindPrevious();
                    Assert.Equal(1, control.ActiveSearchMatch);

                    control.CloseSearch();
                    Assert.False(control.SearchOpen);
                    Assert.Equal(0, control.SearchMatchCount);
                    Assert.Equal(0, control.ActiveSearchMatch);
                }
            });
        }

        [Fact]
        public void CustomHostActionsAndPreviewOptionsWork()
        {
            // B6 (#4): host-registered custom actions appear in the toolbar and receive Model + SaveAsPdf callback.
            PageModelDocument model = Printing.Read("lay10_text_and_boxes.pagemodel.json");
            string pdfFromAction = Path.Combine(_folder, "from-action.pdf");
            PageModelDocument? receivedModel = null;

            var options = new PreviewOptions
            {
                Title = "Custom Preview Title",
                AllowPrint = false,
                AllowSearch = false,
                ShowThumbnails = false,
                ShowStatusBar = false,
                ShowPageLayoutToggle = false,
                CustomActions = new[]
                {
                    new PreviewAction("Per E-Mail senden…", (sender, e) =>
                    {
                        receivedModel = e.Model;
                        e.SaveAsPdf(pdfFromAction);
                    }),
                },
            };

            Models.OnSta(() =>
            {
                using (PageModelPreviewDialog dialog = PageModelPrinter.CreatePreview(model, new PdfOptions(Now), CultureInfo.GetCultureInfo("de-DE"), options))
                {
                    Assert.Equal("Custom Preview Title", dialog.Text);
                    Assert.Null(dialog.PrintButton);
                    Assert.False(dialog.PreviewControl.ThumbnailsVisible);

                    dialog.Opacity = 0;
                    dialog.Show();
                    try
                    {
                        Button customButton = FindAllControls(dialog.PreviewControl).OfType<Button>().Single(b => b.Text == "Per E-Mail senden…");
                        customButton.PerformClick();
                    }
                    finally
                    {
                        dialog.Close();
                    }
                }
            });

            Assert.Same(model, receivedModel);
            Assert.True(File.Exists(pdfFromAction) && new FileInfo(pdfFromAction).Length > 100);
        }

        [Fact]
        public void ZoomAndPrintDropdownMenusCanBeOpenedSelectedAndClosedRepeatedly()
        {
            // Regression: disposing ContextMenuStrip synchronously inside its Closed event threw ObjectDisposedException
            // in ToolStripDropDown.ReparentToDropDownOwnerWindow() when picking a zoom preset or closing the menu.
            PageModelDocument model = Printing.Read("lay10_text_and_boxes.pagemodel.json");

            Models.OnSta(() =>
            {
                using (PageModelPreviewDialog dialog = PageModelPrinter.CreatePreview(model, new PdfOptions(Now), CultureInfo.GetCultureInfo("de-DE"), new PreviewOptions()))
                {
                    dialog.Opacity = 0;
                    dialog.Show();
                    try
                    {
                        ReportPreviewControl ctrl = dialog.PreviewControl;
                        Button zoomPresetButton = FindAllControls(ctrl).OfType<Button>().Single(b => b.Name == "srZoomPreset");
                        Button printMenuButton = FindAllControls(ctrl).OfType<Button>().Single(b => b.Name == "srPrintMenu");

                        // Open zoom menu and select "Ganze Seite" (Whole Page)
                        zoomPresetButton.PerformClick();
                        ContextMenuStrip? zoomMenu = ctrl.ZoomMenu;
                        Assert.NotNull(zoomMenu);
                        Assert.True(zoomMenu!.Visible);
                        ToolStripMenuItem wholePageItem = zoomMenu.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "Ganze Seite");
                        wholePageItem.PerformClick();
                        zoomMenu.Close(ToolStripDropDownCloseReason.ItemClicked);
                        Application.DoEvents();
                        Assert.False(zoomMenu.IsDisposed);
                        Assert.Equal(PreviewZoomMode.WholePage, ctrl.ActiveFitMode);

                        // Re-open zoom menu: "Ganze Seite" should be checked; pick "150 %"
                        zoomPresetButton.PerformClick();
                        Assert.True(wholePageItem.Checked);
                        ToolStripMenuItem zoom150Item = zoomMenu.Items.OfType<ToolStripMenuItem>().Single(i => i.Text == "150 %");
                        zoom150Item.PerformClick();
                        zoomMenu.Close(ToolStripDropDownCloseReason.ItemClicked);
                        Application.DoEvents();
                        Assert.False(zoomMenu.IsDisposed);
                        Assert.Null(ctrl.ActiveFitMode);
                        Assert.Equal(1.5, ctrl.ZoomFactor, 3);

                        // Open and close the print options menu repeatedly
                        printMenuButton.PerformClick();
                        ContextMenuStrip? printMenu = ctrl.PrintMenu;
                        Assert.NotNull(printMenu);
                        Assert.True(printMenu!.Visible);
                        printMenu.Close(ToolStripDropDownCloseReason.AppClicked);
                        Application.DoEvents();
                        Assert.False(printMenu.IsDisposed);

                        printMenuButton.PerformClick();
                        Assert.True(printMenu.Visible);
                        printMenu.Close(ToolStripDropDownCloseReason.AppClicked);
                        Application.DoEvents();
                        Assert.False(printMenu.IsDisposed);
                    }
                    finally
                    {
                        dialog.Close();
                    }
                }
            });
        }

        [Fact]
        public void ZoomedCanvasBlitsOneToOneAndShowsHorizontalScrollBarWhenWiderThanViewport()
        {
            PageModelDocument model = Printing.Read("lay10_text_and_boxes.pagemodel.json");
            Models.OnSta(() =>
            {
                using (PageModelPreviewDialog dialog = PageModelPrinter.CreatePreview(model, new PdfOptions(Now), CultureInfo.GetCultureInfo("de-DE"), new PreviewOptions()))
                {
                    dialog.Opacity = 0;
                    dialog.Size = new Size(900, 700);
                    dialog.Show();
                    try
                    {
                        ReportPreviewControl ctrl = dialog.PreviewControl;
                        PreviewCanvas canvas = FindAllControls(ctrl).OfType<PreviewCanvas>().Single();
                        HScrollBar hScroll = FindAllControls(canvas).OfType<HScrollBar>().Single();

                        // 1) At 25 % zoom on a 900 px wide window: page is ~198 px wide, centered.
                        // No horizontal scrollbar, and the backdrop to the right of the 25 % page must NOT be overwritten
                        // by a 4× upscaled bitmap (regression guard against Graphics.DrawImageUnscaled DPI scaling).
                        ctrl.SetZoom(0.25);
                        Application.DoEvents();
                        Assert.False(hScroll.Visible);

                        using (var shot = new Bitmap(canvas.Width, canvas.Height))
                        {
                            canvas.DrawToBitmap(shot, new Rectangle(0, 0, canvas.Width, canvas.Height));
                            // Sample well to the right of the centered ~198 px page (e.g. rightmost 80 px inside viewport)
                            int probeX = Math.Max(0, canvas.Width - 60);
                            int probeY = Math.Min(canvas.Height - 1, 80);
                            Color backdrop = shot.GetPixel(probeX, probeY);
                            Assert.Equal(Color.FromArgb(0xE2, 0xE5, 0xEA).ToArgb(), backdrop.ToArgb());
                        }

                        // 2) At 200 % fixed zoom on a 900 px wide window: page is ~1588 px wide > viewport width.
                        // Horizontal scrollbar must appear and allow scrolling.
                        ctrl.SetZoom(2.0);
                        Application.DoEvents();
                        Assert.True(hScroll.Visible);
                        Assert.True(hScroll.Maximum >= hScroll.LargeChange);
                    }
                    finally
                    {
                        dialog.Close();
                    }
                }
            });
        }

        private static bool HasNonWhitePixels(Bitmap bmp)
        {
            for (int y = 0; y < bmp.Height; y += 2)
            {
                for (int x = 0; x < bmp.Width; x += 2)
                {
                    Color c = bmp.GetPixel(x, y);
                    if (c.R < 245 || c.G < 245 || c.B < 245) return true;
                }
            }
            return false;
        }

        private static System.Collections.Generic.IEnumerable<Control> FindAllControls(Control root)
        {
            foreach (Control child in root.Controls)
            {
                yield return child;
                foreach (Control nested in FindAllControls(child)) yield return nested;
            }
        }
    }
}
