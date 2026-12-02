using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using SimpleReports.Diagnostics;
using SimpleReports.Pdf;

namespace SimpleReports.WinForms
{
    /// <summary>
    /// The preview (spec §6, AD16 G3): the standard <see cref="PrintPreviewDialog"/> drawing every item where the printout
    /// puts it (text as smoothed glyph outlines), with a "Save as PDF" button and, when printing is allowed, a print button that opens the print dialog
    /// (the built-in one would print to the default printer without asking) or, with a printer name, prints to that printer.
    /// </summary>
    public sealed class PageModelPreviewDialog : PrintPreviewDialog
    {
        private readonly PageModelPrintDocument _document;
        private readonly PdfOptions _pdfOptions;
        private readonly bool _german;
        private readonly string? _printerName;

        internal PageModelPreviewDialog(PageModelPrintDocument document, PdfOptions pdfOptions, bool allowPrint, CultureInfo culture, string? printerName)
        {
            _document = document;
            _pdfOptions = pdfOptions;
            _printerName = printerName;
            _german = culture.TwoLetterISOLanguageName == "de";
            Document = document;
            UseAntiAlias = true;
            Text = document.DocumentName;
            ShowIcon = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            Rectangle area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1024, 768);
            Size = new Size(area.Width * 4 / 5, area.Height * 9 / 10);

            ToolStrip toolStrip = Controls.OfType<ToolStrip>().First();
            ToolStripItem builtInPrint = toolStrip.Items.Cast<ToolStripItem>().FirstOrDefault(i => i.Name == "printToolStripButton") ?? toolStrip.Items[0];
            builtInPrint.Visible = false;
            int at = toolStrip.Items.IndexOf(builtInPrint) + 1;

            if (allowPrint)
            {
                // "…" announces the print dialog; with a printer name there is none.
                string text = (_german ? "Drucken" : "Print") + (printerName == null ? "…" : "");
                PrintButton = new ToolStripButton(text, builtInPrint.Image, (s, e) => PrintNow())
                {
                    Name = "srPrint",
                    DisplayStyle = ToolStripItemDisplayStyle.ImageAndText,
                };
                toolStrip.Items.Insert(at++, PrintButton);
            }
            SavePdfButton = new ToolStripButton(_german ? "Als PDF speichern…" : "Save as PDF…", null, (s, e) => SaveAsPdfWithDialog())
            {
                Name = "srSavePdf",
                DisplayStyle = ToolStripItemDisplayStyle.Text,
            };
            toolStrip.Items.Insert(at, SavePdfButton);

            if (document.Model.Pages.Count == 0)
            {
                // AD46: a report without records that suppresses printing: a notice in place of pages, nothing to print or save.
                if (PrintButton != null) PrintButton.Enabled = false;
                SavePdfButton.Enabled = false;
                Notice = new Label
                {
                    Name = "srNoRecords",
                    Text = _german ? "Keine Datensätze: der Bericht hat keine Seiten." : "No records: the report has no pages.",
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Font = new Font(SystemFonts.MessageBoxFont ?? Control.DefaultFont, FontStyle.Regular),
                    BackColor = SystemColors.AppWorkspace,
                };
                foreach (Control c in Controls.OfType<PrintPreviewControl>()) c.Visible = false;
                Controls.Add(Notice);
                Notice.BringToFront();
                toolStrip.BringToFront();
            }
        }

        /// <summary>The notice shown in place of the pages of a report without pages (AD46); null otherwise.</summary>
        public Label? Notice { get; }

        /// <summary>The print button; null when printing is not allowed.</summary>
        public ToolStripButton? PrintButton { get; }

        /// <summary>The "Save as PDF" button.</summary>
        public ToolStripButton SavePdfButton { get; }

        /// <summary>Writes the PDF of the previewed Page Model: the same bytes <c>RenderPdf</c> writes for the request (T-GDI-04).</summary>
        public void SaveAsPdf(string path)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            using (var stream = new MemoryStream())
            {
                PdfRenderer.Render(_document.Model, stream, _pdfOptions);
                File.WriteAllBytes(path, stream.ToArray());
            }
        }

        private void SaveAsPdfWithDialog()
        {
            using (var dialog = new SaveFileDialog
            {
                Filter = (_german ? "PDF-Dateien" : "PDF files") + " (*.pdf)|*.pdf",
                DefaultExt = "pdf",
                AddExtension = true,
                OverwritePrompt = true,
                FileName = SafeFileName(_document.DocumentName) + ".pdf",
                Title = _german ? "Als PDF speichern" : "Save as PDF",
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    SaveAsPdf(dialog.FileName);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ReportException)
                {
                    MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void PrintNow()
        {
            try
            {
                if (_printerName == null) PageModelPrinter.PrintWithDialog(_document.Model, this);
                else PageModelPrinter.Print(_document.Model, _printerName, 1, false, false);
            }
            catch (ReportException ex)
            {
                MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static string SafeFileName(string name)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            string safe = new string(name.Select(c => Array.IndexOf(invalid, c) >= 0 ? '_' : c).ToArray()).Trim();
            return safe.Length == 0 ? "report" : safe;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _document.Dispose();
            base.Dispose(disposing);
        }
    }
}
