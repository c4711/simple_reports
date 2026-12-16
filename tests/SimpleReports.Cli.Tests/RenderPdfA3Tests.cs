using System;
using System.IO;
using System.Text;
using Xunit;

namespace SimpleReports.Cli.Tests
{
    /// <summary>CLI tests for <c>sr render</c> PDF/A-3b, <c>--attach</c>, and <c>--facturx</c> flags (AD47, WP28).</summary>
    public sealed class RenderPdfA3Tests : IDisposable
    {
        private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "sr-cli-pdfa3-" + Guid.NewGuid().ToString("N"));

        public RenderPdfA3Tests()
        {
            Directory.CreateDirectory(_tempDir);
        }

        public void Dispose()
        {
            try { Directory.Delete(_tempDir, true); } catch (IOException) { }
        }

        private static string RepoRoot
        {
            get
            {
                string? dir = AppContext.BaseDirectory;
                while (dir != null && !File.Exists(Path.Combine(dir, "SimpleReports.sln"))) dir = Path.GetDirectoryName(dir);
                return dir ?? throw new InvalidOperationException("Repository root not found.");
            }
        }

        [Fact]
        public void RenderWithFacturXAndExtraAttachmentProducesPdfA3b()
        {
            string report = Path.Combine(RepoRoot, "samples", "features", "01_minimal.report.xml");
            string fonts = Path.Combine(RepoRoot, "fonts");
            string xmlPath = Path.Combine(_tempDir, "invoice.xml");
            string txtPath = Path.Combine(_tempDir, "notes.txt");
            string outPdf = Path.Combine(_tempDir, "out.pdf");

            File.WriteAllText(xmlPath,
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
                "<rsm:CrossIndustryInvoice xmlns:rsm=\"urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100\" " +
                "xmlns:ram=\"urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100\">\n" +
                "  <rsm:ExchangedDocumentContext><ram:GuidelineSpecifiedDocumentContextParameter><ram:ID>urn:cen.eu:en16931:2017</ram:ID></ram:GuidelineSpecifiedDocumentContextParameter></rsm:ExchangedDocumentContext>\n" +
                "</rsm:CrossIndustryInvoice>", new UTF8Encoding(false));
            File.WriteAllText(txtPath, "Supplemental notes.", new UTF8Encoding(false));

            var output = new StringWriter();
            var error = new StringWriter();
            int code = Program.Run(new[]
            {
                "render", report,
                "--fonts", fonts,
                "--now", "2026-12-16T10:30:00",
                "--pdfa3",
                "--facturx", xmlPath,
                "--attach", txtPath,
                "--out", outPdf,
            }, output, error);

            Assert.Equal(Program.ExitOk, code);
            Assert.True(File.Exists(outPdf));
            string raw = Encoding.GetEncoding(28591).GetString(File.ReadAllBytes(outPdf));
            Assert.Contains("<pdfaid:part>3</pdfaid:part>", raw);
            Assert.Contains("<fx:ConformanceLevel>EN 16931</fx:ConformanceLevel>", raw);
            Assert.Contains("factur-x.xml", raw);
            Assert.Contains("notes.txt", raw);
        }

        [Fact]
        public void RenderWithInvalidFacturXXmlExitsWith1AndSR5053()
        {
            string report = Path.Combine(RepoRoot, "samples", "features", "01_minimal.report.xml");
            string fonts = Path.Combine(RepoRoot, "fonts");
            string badXml = Path.Combine(_tempDir, "bad.xml");
            string outPdf = Path.Combine(_tempDir, "bad.pdf");
            File.WriteAllText(badXml, "<not-valid-xml", new UTF8Encoding(false));

            var output = new StringWriter();
            var error = new StringWriter();
            int code = Program.Run(new[]
            {
                "render", report,
                "--fonts", fonts,
                "--now", "2026-12-16T10:30:00",
                "--facturx", badXml,
                "--out", outPdf,
            }, output, error);

            Assert.Equal(Program.ExitReportErrors, code);
            Assert.Contains("SR5053", output.ToString());
            Assert.False(File.Exists(outPdf));
        }

        [Fact]
        public void FacturXProfileWithoutFacturXIsUsageError()
        {
            string report = Path.Combine(RepoRoot, "samples", "features", "01_minimal.report.xml");
            var output = new StringWriter();
            var error = new StringWriter();
            int code = Program.Run(new[] { "render", report, "--facturx-profile", "EN 16931" }, output, error);
            Assert.Equal(Program.ExitUsage, code);
        }
    }
}
