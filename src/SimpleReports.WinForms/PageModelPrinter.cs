using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Printing;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;
using SimpleReports.Diagnostics;
using SimpleReports.PageModel;
using SimpleReports.Pdf;

namespace SimpleReports.WinForms
{
    /// <summary>
    /// Print and preview of a Page Model (spec §6, architecture §9.2). Report errors are <see cref="ReportException"/>s:
    /// SR5001 for a printer that is not valid or a print job Windows refuses, SR5030 for a font GDI would take from
    /// another file than the Page Model's.
    /// </summary>
    public static class PageModelPrinter
    {
        /// <summary>
        /// Prints silently to the named printer (no dialog, no progress window), with the paper size and orientation of
        /// each page. <paramref name="duplex"/> prints both sides (long-edge binding); false prints one side, as the hosts do.
        /// </summary>
        public static void Print(PageModelDocument model, string printerName, int copies, bool collate, bool duplex)
        {
            Print(model, printerName, copies, collate, duplex, null);
        }

        /// <summary>As <see cref="Print(PageModelDocument, string, int, bool, bool)"/>; with a file, the printer writes into it (tests).</summary>
        internal static void Print(PageModelDocument model, string printerName, int copies, bool collate, bool duplex, string? printToFile)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            CheckPrinter(printerName);
            if (model.Pages.Count == 0) return;   // AD46: nothing is spooled
            using (PageModelPrintDocument document = CreateDocument(model, printerName, copies, collate, duplex))
            {
                if (printToFile != null)
                {
                    document.PrinterSettings.PrintToFile = true;
                    document.PrinterSettings.PrintFileName = printToFile;
                }
                Run(document);
            }
        }

        /// <summary>The document <see cref="Print(PageModelDocument, string, int, bool, bool)"/> prints (T-GDI-03).</summary>
        internal static PageModelPrintDocument CreateDocument(PageModelDocument model, string printerName, int copies, bool collate, bool duplex)
        {
            if (copies < 1 || copies > short.MaxValue) throw new ArgumentOutOfRangeException(nameof(copies), "Copies must be between 1 and 32767.");
            var document = new PageModelPrintDocument(model);
            document.PrinterSettings.PrinterName = printerName;
            document.PrinterSettings.Copies = (short)copies;
            document.PrinterSettings.Collate = collate;
            document.PrinterSettings.Duplex = duplex ? Duplex.Vertical : Duplex.Simplex;
            return document;
        }

        /// <summary>SR5001 unless <paramref name="printerName"/> names a printer Windows knows.</summary>
        public static void CheckPrinter(string printerName)
        {
            if (printerName == null) throw new ArgumentNullException(nameof(printerName));
            var settings = new PrinterSettings { PrinterName = printerName };
            if (printerName.Trim().Length == 0 || !settings.IsValid)
                throw new ReportException(new[]
                {
                    new Diagnostic(DiagnosticCodes.PrinterNotValid, DiagnosticSeverity.Error, "Printer '" + printerName + "' is not installed or not reachable.", SourceLocation.None,
                        "Use the name as Windows shows it, e.g. \\\\server\\printer for a shared printer."),
                });
        }

        /// <summary>
        /// Shows the Windows print dialog (printer, copies, page range), like the Crystal viewer's print button (AD34), and
        /// prints when the user confirms. Returns false when the user cancels.
        /// </summary>
        public static bool PrintWithDialog(PageModelDocument model, IWin32Window? owner)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            if (model.Pages.Count == 0) return false;   // AD46: no dialog for nothing to print
            bool printed = false;
            OnUiThread(owner, o =>
            {
                using (var document = new PageModelPrintDocument(model))
                {
                    document.Renderer.Verify();
                    using (var dialog = new PrintDialog { Document = document, AllowSomePages = true, AllowSelection = false, AllowCurrentPage = false, UseEXDialog = true })
                    {
                        if (dialog.ShowDialog(o) != DialogResult.OK) return;
                    }
                    Run(document);
                    printed = true;
                }
            });
            return printed;
        }

        /// <summary>
        /// Shows the modal preview (spec §6): zoom, page navigation, "Save as PDF" (the bytes <see cref="PdfRenderer"/>
        /// writes with <paramref name="pdfOptions"/>), and with <paramref name="allowPrint"/> a print button that opens the
        /// print dialog. Toolbar texts follow <paramref name="culture"/> (German or English).
        /// </summary>
        public static void ShowPreview(PageModelDocument model, PdfOptions pdfOptions, bool allowPrint, IWin32Window? owner, CultureInfo culture)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            if (pdfOptions == null) throw new ArgumentNullException(nameof(pdfOptions));
            if (culture == null) throw new ArgumentNullException(nameof(culture));
            OnUiThread(owner, o =>
            {
                using (PageModelPreviewDialog dialog = CreatePreview(model, pdfOptions, allowPrint, culture))
                    dialog.ShowDialog(o);
            });
        }

        /// <summary>
        /// The preview whose print button prints one copy, one-sided, to <paramref name="printerName"/> without a dialog. The
        /// printer is checked when the button is used.
        /// </summary>
        public static void ShowPreview(PageModelDocument model, PdfOptions pdfOptions, string printerName, IWin32Window? owner, CultureInfo culture)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            if (pdfOptions == null) throw new ArgumentNullException(nameof(pdfOptions));
            if (printerName == null) throw new ArgumentNullException(nameof(printerName));
            if (culture == null) throw new ArgumentNullException(nameof(culture));
            OnUiThread(owner, o =>
            {
                using (PageModelPreviewDialog dialog = CreatePreview(model, pdfOptions, true, culture, printerName))
                    dialog.ShowDialog(o);
            });
        }

        /// <summary>
        /// Shows the modal Fluent preview configured with <paramref name="options"/> (B6, B7): custom toolbar actions,
        /// initial zoom mode, thumbnail rail visibility, search, and optional fixed printer.
        /// </summary>
        public static void ShowPreview(PageModelDocument model, PdfOptions pdfOptions, PreviewOptions options, IWin32Window? owner, CultureInfo culture)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            if (pdfOptions == null) throw new ArgumentNullException(nameof(pdfOptions));
            if (options == null) throw new ArgumentNullException(nameof(options));
            if (culture == null) throw new ArgumentNullException(nameof(culture));
            OnUiThread(owner, o =>
            {
                using (PageModelPreviewDialog dialog = CreatePreview(model, pdfOptions, culture, options))
                    dialog.ShowDialog(o);
            });
        }

        /// <summary>The preview dialog, fonts checked (SR5030 before any window opens), not shown yet.</summary>
        internal static PageModelPreviewDialog CreatePreview(PageModelDocument model, PdfOptions pdfOptions, bool allowPrint, CultureInfo culture, string? printerName = null)
        {
            return CreatePreview(model, pdfOptions, culture, new PreviewOptions { AllowPrint = allowPrint, PrinterName = printerName });
        }

        /// <summary>The preview dialog with <paramref name="options"/>, fonts checked (SR5030 before any window opens), not shown yet.</summary>
        internal static PageModelPreviewDialog CreatePreview(PageModelDocument model, PdfOptions pdfOptions, CultureInfo culture, PreviewOptions options)
        {
            var document = new PageModelPrintDocument(model);
            try
            {
                document.Renderer.Verify();
                return new PageModelPreviewDialog(document, pdfOptions, culture, options);
            }
            catch
            {
                document.Dispose();
                throw;
            }
        }

        private static void Run(PrintDocument document)
        {
            try
            {
                document.Print();
            }
            catch (InvalidPrinterException ex)
            {
                throw PrintFailed(document, ex);
            }
            catch (Win32Exception ex)
            {
                throw PrintFailed(document, ex);
            }
        }

        private static ReportException PrintFailed(PrintDocument document, Exception ex) =>
            new ReportException(new[]
            {
                new Diagnostic(DiagnosticCodes.PrinterNotValid, DiagnosticSeverity.Error, "Printing to '" + document.PrinterSettings.PrinterName + "' failed: " + ex.Message, SourceLocation.None),
            });

        /// <summary>
        /// Runs dialog code on the calling thread when it is an STA thread (every WinForms host), otherwise on a new STA
        /// thread. Without an owner, the dialog belongs to the thread's active window (a host's form); without one (a console
        /// program, a worker thread), to an invisible topmost window, so it opens in front instead of behind (M-02).
        /// </summary>
        private static void WithOwner(IWin32Window? owner, Action<IWin32Window?> action)
        {
            if (owner != null)
            {
                action(owner);
                return;
            }
            IntPtr active = NativeMethods.GetActiveWindow();
            if (active != IntPtr.Zero)
            {
                action(new WindowHandle(active));
                return;
            }
            using (Form front = FrontOwner())
            {
                front.Show();
                front.Activate();
                action(front);
            }
        }

        /// <summary>
        /// An invisible topmost window in the middle of the screen: dialogs it owns open in front of every other window
        /// and centred on the screen.
        /// </summary>
        internal static Form FrontOwner()
        {
            Rectangle area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1024, 768);
            return new Form
            {
                FormBorderStyle = FormBorderStyle.None,
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Bounds = new Rectangle(area.X + area.Width / 2, area.Y + area.Height / 2, 1, 1),
                Opacity = 0,
                TopMost = true,
            };
        }

        private sealed class WindowHandle : IWin32Window
        {
            public WindowHandle(IntPtr handle)
            {
                Handle = handle;
            }

            public IntPtr Handle { get; }
        }

        private static void OnUiThread(IWin32Window? owner, Action<IWin32Window?> action)
        {
            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
            {
                WithOwner(owner, action);
                return;
            }
            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    WithOwner(null, action);
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error is ReportException report) throw new ReportException(report.Diagnostics);
            if (error != null) throw new InvalidOperationException(error.Message, error);
        }
    }
}
