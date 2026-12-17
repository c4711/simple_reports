using System;
using System.Collections.Generic;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using System.Threading;
using SimpleReports.PageModel;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.WinForms.Tests
{
    /// <summary>The golden Page Models and printing through "Microsoft Print to PDF", the 600 dpi GDI printer path of K3.</summary>
    internal static class Printing
    {
        public const string PdfPrinter = "Microsoft Print to PDF";

        public static string Golden => Path.Combine(TestPaths.Root, "tests", "layout", "golden");

        public static IEnumerable<object[]> GoldenFiles() =>
            Directory.GetFiles(Golden, "*.pagemodel.json").OrderBy(f => f, StringComparer.Ordinal).Select(f => new object[] { Path.GetFileName(f) });

        public static PageModelDocument Read(string name) => PageModelJsonReader.ReadFile(Path.Combine(Golden, name), new[] { TestPaths.Fonts });

        public static bool PdfPrinterInstalled => PrinterSettings.InstalledPrinters.Cast<string>().Contains(PdfPrinter);

        public static string TempFolder()
        {
            string folder = Path.Combine(Path.GetTempPath(), "sr-winforms-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            return folder;
        }

        private const string SpoolerMutexName = @"Local\SimpleReports.PrintToPdf";

        /// <summary>Prints through the product's print path into a PDF file and returns its bytes.</summary>
        public static byte[] PrintToPdf(PageModelDocument model, string file)
        {
            Assert.True(PdfPrinterInstalled, "The printer '" + PdfPrinter + "' is not installed (Windows feature \"Microsoft Print to PDF\").");
            byte[] bytes;
            // Serialize across net48 and net10.0-windows test host processes so concurrent PrintToFile jobs do not stall the spooler.
            using (var mutex = new Mutex(false, SpoolerMutexName))
            {
                try
                {
                    mutex.WaitOne();
                }
                catch (AbandonedMutexException)
                {
                    // Previous holder exited without releasing; we now own the mutex.
                }
                try
                {
                    PageModelPrinter.Print(model, PdfPrinter, 1, false, false, file);
                    bytes = WaitForFile(file);
                }
                finally
                {
                    mutex.ReleaseMutex();
                }
            }
            // SR_PRINT_OUT keeps a copy of every printed file for a look at the printout.
            string? keep = Environment.GetEnvironmentVariable("SR_PRINT_OUT");
            if (!string.IsNullOrEmpty(keep))
            {
                Directory.CreateDirectory(keep);
                File.WriteAllBytes(Path.Combine(keep, model.Report + ".printed.pdf"), bytes);
            }
            return bytes;
        }

        /// <summary>The spooler writes the file after the job is handed over; waits until it is complete.</summary>
        public static byte[] WaitForFile(string file)
        {
            long lastLength = -1;
            for (int i = 0; i < 600; i++)
            {
                if (File.Exists(file))
                {
                    try
                    {
                        using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
                        {
                            if (stream.Length > 0 && stream.Length == lastLength)
                            {
                                var bytes = new byte[stream.Length];
                                int read = 0;
                                while (read < bytes.Length) read += stream.Read(bytes, read, bytes.Length - read);
                                if (System.Text.Encoding.ASCII.GetString(bytes, Math.Max(0, bytes.Length - 1024), Math.Min(1024, bytes.Length)).Contains("%%EOF")) return bytes;
                            }
                            lastLength = stream.Length;
                        }
                    }
                    catch (IOException)
                    {
                        // still being written
                    }
                }
                Thread.Sleep(100);
            }
            throw new TimeoutException("The printer did not write " + file + " within 60 s.");
        }
    }
}
