using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.Linq;
using SimpleReports.PageModel;

namespace SimpleReports.WinForms
{
    /// <summary>
    /// A <see cref="PrintDocument"/> that prints a Page Model, one page per <c>PrintPage</c> event (architecture §9.2).
    /// Printing and preview share the layout of every item; the preview draws text as glyph outlines (AD16 G3). Paper size and orientation come from each page; a page range
    /// chosen in the print dialog is honoured. The fonts are checked before anything is spooled (SR5030).
    /// </summary>
    public class PageModelPrintDocument : PrintDocument
    {
        private readonly GdiPageRenderer _renderer;
        private List<Page> _pages = new List<Page>();
        private int _next;
        private PrinterSettings.PaperSizeCollection? _paperSizes;
        private string? _paperSizesPrinter;

        /// <summary>Loads the Page Model's fonts into the process (G2).</summary>
        public PageModelPrintDocument(PageModelDocument model)
        {
            _renderer = new GdiPageRenderer(model);
            DocumentName = string.IsNullOrEmpty(model.Report) ? "SimpleReports" : model.Report;
            OriginAtMargins = false;
            PrintController = new StandardPrintController();
            PrinterSettings.MinimumPage = 1;
            PrinterSettings.MaximumPage = Math.Max(1, model.Pages.Count);
            PrinterSettings.FromPage = 1;
            PrinterSettings.ToPage = Math.Max(1, model.Pages.Count);
        }

        public PageModelDocument Model => _renderer.Model;

        internal GdiPageRenderer Renderer => _renderer;

        protected override void OnBeginPrint(PrintEventArgs e)
        {
            _renderer.Verify();
            _pages = PagesToPrint();
            _next = 0;
            if (_pages.Count == 0)
            {
                e.Cancel = true;
            }
            else
            {
                // The first page's settings must be in place before the printer's device context is created.
                ApplyPageSettings(DefaultPageSettings, _pages[0]);
            }
            base.OnBeginPrint(e);
        }

        protected override void OnQueryPageSettings(QueryPageSettingsEventArgs e)
        {
            if (_next < _pages.Count) ApplyPageSettings(e.PageSettings, _pages[_next]);
            base.OnQueryPageSettings(e);
        }

        protected override void OnPrintPage(PrintPageEventArgs e)
        {
            base.OnPrintPage(e);
            Graphics g = e.Graphics ?? throw new InvalidOperationException("The print controller gave no Graphics.");
            Page page = _pages[_next++];
            // The preview draws text as outlines (AD16 G3, M-02); the printer gets real GDI text (G1).
            bool preview = PrintController?.IsPreview == true;
            _renderer.DrawPage(g, page, Device(g, preview), preview ? TextDrawing.Outlines : TextDrawing.Gdi);
            e.HasMorePages = _next < _pages.Count;
        }

        /// <summary>
        /// The device of a print or preview <see cref="Graphics"/>. A printer's origin is its printable area, so the
        /// exact physical offset is subtracted; a preview page starts at the paper corner.
        /// </summary>
        internal static DeviceSpace Device(Graphics g, bool preview)
        {
            IntPtr hdc = g.GetHdc();
            try
            {
                int dpiX = NativeMethods.GetDeviceCaps(hdc, NativeMethods.LOGPIXELSX);
                int dpiY = NativeMethods.GetDeviceCaps(hdc, NativeMethods.LOGPIXELSY);
                int offX = preview ? 0 : NativeMethods.GetDeviceCaps(hdc, NativeMethods.PHYSICALOFFSETX);
                int offY = preview ? 0 : NativeMethods.GetDeviceCaps(hdc, NativeMethods.PHYSICALOFFSETY);
                return new DeviceSpace(dpiX, dpiY, offX, offY);
            }
            finally
            {
                g.ReleaseHdc(hdc);
            }
        }

        private List<Page> PagesToPrint()
        {
            IReadOnlyList<Page> all = Model.Pages;
            if (PrinterSettings.PrintRange != PrintRange.SomePages) return all.ToList();
            int from = Math.Max(1, PrinterSettings.FromPage), to = Math.Min(all.Count, PrinterSettings.ToPage);
            return all.Where(p => p.Number >= from && p.Number <= to).ToList();
        }

        /// <summary>
        /// The page's paper: a paper size of the printer within 1 mm of the page (portrait dimensions), else a custom
        /// size; landscape when the page is wider than high. No margins (the Page Model positions from the paper corner).
        /// </summary>
        internal void ApplyPageSettings(PageSettings settings, Page page)
        {
            bool landscape = page.Landscape || page.Width > page.Height;
            int width = Hundredths(Math.Min(page.Width, page.Height));
            int height = Hundredths(Math.Max(page.Width, page.Height));
            settings.PaperSize = Paper(width, height);
            settings.Landscape = landscape;
            settings.Margins = new Margins(0, 0, 0, 0);
        }

        private PaperSize Paper(int width, int height)
        {
            const int Tolerance = 4;   // 1/100 inch: 1 mm
            try
            {
                if (_paperSizes == null || _paperSizesPrinter != PrinterSettings.PrinterName)
                {
                    _paperSizes = PrinterSettings.PaperSizes;
                    _paperSizesPrinter = PrinterSettings.PrinterName;
                }
                PaperSize? match = _paperSizes.Cast<PaperSize>()
                    .Where(p => p.Kind != PaperKind.Custom && Math.Abs(p.Width - width) <= Tolerance && Math.Abs(p.Height - height) <= Tolerance)
                    .OrderBy(p => Math.Abs(p.Width - width) + Math.Abs(p.Height - height))
                    .FirstOrDefault();
                if (match != null) return match;
            }
            catch (InvalidPrinterException)
            {
                // No paper list without a valid printer; the custom size below still describes the page.
            }
            return new PaperSize("SimpleReports " + width.ToString(System.Globalization.CultureInfo.InvariantCulture) + "x" + height.ToString(System.Globalization.CultureInfo.InvariantCulture), width, height);
        }

        private static int Hundredths(double pt) => (int)Math.Round(pt / 72.0 * 100.0, MidpointRounding.AwayFromZero);

        protected override void Dispose(bool disposing)
        {
            if (disposing) _renderer.Dispose();
            base.Dispose(disposing);
        }
    }
}
