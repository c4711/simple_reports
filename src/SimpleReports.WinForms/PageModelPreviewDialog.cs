using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using SimpleReports.Pdf;

namespace SimpleReports.WinForms
{
    /// <summary>
    /// Modern Fluent-style modal preview dialog (B6, B7): hosts <see cref="ReportPreviewControl"/> with direct
    /// ClearType screen rendering, print split-button, "Save as PDF", page navigation, zoom presets &amp; slider,
    /// collapsible thumbnails, in-report text search, and optional host-registered actions.
    /// </summary>
    public sealed class PageModelPreviewDialog : Form
    {
        private readonly PageModelPrintDocument _document;

        internal PageModelPreviewDialog(PageModelPrintDocument document, PdfOptions pdfOptions, bool allowPrint, CultureInfo culture, string? printerName)
            : this(document, pdfOptions, culture, new PreviewOptions { AllowPrint = allowPrint, PrinterName = printerName })
        {
        }

        internal PageModelPreviewDialog(PageModelPrintDocument document, PdfOptions pdfOptions, CultureInfo culture, PreviewOptions options)
        {
            _document = document ?? throw new ArgumentNullException(nameof(document));
            PreviewOptions resolved = (options ?? new PreviewOptions()).Clone();

            Text = string.IsNullOrEmpty(resolved.Title) ? document.DocumentName : resolved.Title;
            ShowIcon = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            MinimumSize = new Size(640, 440);
            Rectangle area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1024, 768);
            Size = new Size(Math.Max(640, area.Width * 4 / 5), Math.Max(440, area.Height * 9 / 10));
            BackColor = Color.FromArgb(0xF3, 0xF3, 0xF3);
            Font = new Font("Segoe UI", 9f, FontStyle.Regular);
            KeyPreview = true;

            PreviewControl = new ReportPreviewControl(document, ownsDocument: false, pdfOptions, culture, resolved)
            {
                Dock = DockStyle.Fill,
                Name = "srPreviewControl",
            };
            Controls.Add(PreviewControl);
        }

        /// <summary>The embedded <see cref="ReportPreviewControl"/> hosting the toolbar, thumbnails, canvas, search, and status bar.</summary>
        public ReportPreviewControl PreviewControl { get; }

        /// <summary>The underlying <see cref="PageModelPrintDocument"/>.</summary>
        public PageModelPrintDocument Document => _document;

        /// <summary>The notice shown in place of the pages of a report without pages (AD46); null otherwise.</summary>
        public Label? Notice => PreviewControl.Notice;

        /// <summary>The primary print button; null when printing is not allowed.</summary>
        public Button? PrintButton => PreviewControl.PrintButton;

        /// <summary>The "Save as PDF…" button.</summary>
        public Button SavePdfButton => PreviewControl.SavePdfButton;

        /// <summary>Writes the PDF of the previewed Page Model: the same bytes <c>RenderPdf</c> writes for the request (T-GDI-04).</summary>
        public void SaveAsPdf(string path) => PreviewControl.SaveAsPdf(path);

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape && !PreviewControl.SearchOpen)
            {
                Close();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _document.Dispose();
            base.Dispose(disposing);
        }
    }
}
