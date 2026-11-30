using System;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using System.Threading;
using SimpleReports.Diagnostics;
using SimpleReports.WinForms;
using Xunit;

namespace SimpleReports.Facade.Tests
{
    /// <summary>
    /// Print and preview through the facade (architecture §10, WP10): T-API-05 for <c>Print</c> and <c>ShowPreview</c>,
    /// T-GDI-03 (SR5001) and T-GDI-04 (the preview's "Save as PDF" writes what RenderPdf writes for the same request).
    /// The preview is created without being shown.
    /// </summary>
    public sealed class PrintPreviewApiTests : IDisposable
    {
        private const string PdfPrinter = "Microsoft Print to PDF";
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "sr-print-" + Guid.NewGuid().ToString("N"));

        public PrintPreviewApiTests()
        {
            Directory.CreateDirectory(_folder);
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

        [Fact]
        public void PrintToAnInvalidPrinterGivesSR5001BeforeTheDataIsRead()
        {
            // T-GDI-03, T-API-05: the printer is checked first; the call's diagnostics are just SR5001.
            Report report = Samples.Load(Samples.Engine(), Samples.Spike);
            report.RecordSelection = "{ord.Amout} > 1";   // would fail with SR1101 if the data phase ran
            var ex = Assert.Throws<ReportException>(() => report.Print("SimpleReports no such printer"));
            Assert.Equal("SR5001", Assert.Single(ex.Diagnostics).Code);
            Assert.Equal("SR5001", Assert.Single(report.Diagnostics).Code);
            Assert.Throws<ArgumentOutOfRangeException>(() => report.Print(PdfPrinter, 0, false, false));
        }

        [Fact]
        public void PreviewAndPrintReportTheErrorsOfTheReport()
        {
            // T-API-05: a report error stops the call before any dialog; Diagnostics holds it.
            Report report = Samples.Load(Samples.Engine(), Samples.Spike);
            report.RecordSelection = "{ord.Amout} > 1";
            Assert.Throws<ReportException>(() => report.ShowPreview(false));
            Assert.Equal("SR1101", Assert.Single(report.Diagnostics).Code);
            Assert.Throws<ReportException>(() => report.Print());
            Assert.Equal("SR1101", Assert.Single(report.Diagnostics).Code);
        }

        [Fact]
        public void ThePreviewSavesThePdfOfTheSameRequestAndKeepsItsWarnings()
        {
            // T-GDI-04, T-API-05: the spike report asks for Arial, the engine has only Liberation fonts (SR4001).
            Report report = Samples.Load(Samples.Engine(), Samples.Spike);
            var expected = new MemoryStream();
            report.RenderPdf(expected);
            string saved = Path.Combine(_folder, "saved.pdf");
            OnSta(() =>
            {
                using (PageModelPreviewDialog dialog = report.CreatePreview(true))
                {
                    Assert.Contains(report.Diagnostics, d => d.Code == "SR4001");
                    Assert.DoesNotContain(report.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
                    Assert.NotNull(dialog.PrintButton);
                    dialog.SaveAsPdf(saved);
                }
            });
            Assert.Equal(expected.ToArray(), File.ReadAllBytes(saved));
        }

        [Fact]
        public void ThePreviewOfAPrinterOpensWithoutCheckingItAndSaysThatThereIsNoDialog()
        {
            // WP19 (BK-R22): the print button prints to the named printer without a dialog, so its text has no "…"; the
            // printer is checked when the button is used. Without a name it opens the dialog.
            Report report = Samples.Load(Samples.Engine(), Samples.Spike);
            OnSta(() =>
            {
                using (PageModelPreviewDialog dialog = report.CreatePreview(true, "SimpleReports no such printer"))
                    Assert.Equal("Drucken", dialog.PrintButton!.Text);
                using (PageModelPreviewDialog dialog = report.CreatePreview(true))
                    Assert.Equal("Drucken…", dialog.PrintButton!.Text);
            });
            Assert.Throws<ArgumentNullException>(() => report.ShowPreview(null, (string)null!));
            report.RecordSelection = "{ord.Amout} > 1";
            Assert.Throws<ReportException>(() => report.ShowPreview(null, PdfPrinter));
        }

        [Fact]
        [Trait("Category", "Print")]
        public void PrintKeepsTheWarningsOfTheLayout()
        {
            // T-API-05 for Print: the job reaches the printer (here a PDF file) and Diagnostics holds the layout's warnings.
            Assert.True(PrinterSettings.InstalledPrinters.Cast<string>().Contains(PdfPrinter), PdfPrinter + " is not installed.");
            Report report = Samples.Load(Samples.Engine(), Samples.Spike);
            string file = Path.Combine(_folder, "printed.pdf");
            report.Print(PdfPrinter, 1, false, false, file);
            Assert.Contains(report.Diagnostics, d => d.Code == "SR4001");
            Assert.DoesNotContain(report.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
            for (int i = 0; i < 300 && !(File.Exists(file) && new FileInfo(file).Length > 0); i++) Thread.Sleep(100);
            Assert.True(new FileInfo(file).Length > 1000);
        }

        private static void OnSta(Action action)
        {
            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
        }
    }
}
