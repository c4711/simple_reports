using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using SimpleReports.Facade.Tests;

namespace SimpleReports.DetRunner
{
    /// <summary>
    /// Usage: <c>SimpleReports.DetRunner [culture]</c>. Sets the process's culture (default and current thread), renders
    /// every sample through the facade and prints one line per sample: name, SHA-256 of the Page Model JSON, SHA-256 of
    /// the PDF bytes.
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length > 0)
            {
                CultureInfo culture = CultureInfo.GetCultureInfo(args[0]);
                CultureInfo.DefaultThreadCurrentCulture = culture;
                CultureInfo.DefaultThreadCurrentUICulture = culture;
                Thread.CurrentThread.CurrentCulture = culture;
                Thread.CurrentThread.CurrentUICulture = culture;
            }
            Console.OutputEncoding = new UTF8Encoding(false);
            ReportEngine engine = Samples.Engine();
            foreach (string name in Samples.Names)
            {
                Report report = Samples.Load(engine, name);
                string json = report.DumpLayout();
                var pdf = new MemoryStream();
                report.RenderPdf(pdf);
                Console.WriteLine(Line(name, json, pdf.ToArray()));
            }
            return 0;
        }

        public static string Line(string name, string json, byte[] pdf) =>
            name + " " + Sha256(Encoding.UTF8.GetBytes(json)) + " " + Sha256(pdf);

        private static string Sha256(byte[] bytes)
        {
            using (SHA256 sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }
    }
}
