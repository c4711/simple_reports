using System;
using System.IO;
using System.Text;
using System.Threading;
using SimpleReports.Data;
using SimpleReports.Diagnostics;
using SimpleReports.Pdf;
using SimpleReports.WinForms;
using Xunit;

namespace SimpleReports.Facade.Tests
{
    /// <summary>
    /// Facade PDF/A-3b &amp; Factur-X overloads (AD47, EI-P3), error handling (T-EI-03),
    /// 0-page empty report behavior with PdfOptions (AD46, EI-Q14), and preview Save as PDF parity (T-GDI-04, EI-Q10).
    /// </summary>
    public sealed class PdfA3FacadeTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "sr-pdfa3-facade-" + Guid.NewGuid().ToString("N"));

        public PdfA3FacadeTests()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try { Directory.Delete(_folder, true); } catch (IOException) { }
        }

        private static byte[] SampleFacturXXml() =>
            Encoding.UTF8.GetBytes(
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
                "<rsm:CrossIndustryInvoice " +
                "xmlns:rsm=\"urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100\" " +
                "xmlns:ram=\"urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100\">\n" +
                "  <rsm:ExchangedDocumentContext>\n" +
                "    <ram:GuidelineSpecifiedDocumentContextParameter>\n" +
                "      <ram:ID>urn:cen.eu:en16931:2017</ram:ID>\n" +
                "    </ram:GuidelineSpecifiedDocumentContextParameter>\n" +
                "  </rsm:ExchangedDocumentContext>\n" +
                "  <rsm:ExchangedDocument><ram:ID>INV-1</ram:ID><ram:TypeCode>380</ram:TypeCode></rsm:ExchangedDocument>\n" +
                "</rsm:CrossIndustryInvoice>\n");

        [Fact]
        public void NoDateTimeForFacturXStampsPreparedNowAndMatchesExplicitDate()
        {
            Report report = Samples.Load(Samples.Engine(), Samples.Spike);
            byte[] xml = SampleFacturXXml();

            string pathImplicit = Path.Combine(_folder, "implicit.pdf");
            string pathExplicit = Path.Combine(_folder, "explicit.pdf");
            report.RenderPdf(pathImplicit, PdfOptions.ForFacturX(xml));
            report.RenderPdf(pathExplicit, PdfOptions.ForFacturX(Samples.Now, xml));

            byte[] implicitBytes = File.ReadAllBytes(pathImplicit);
            byte[] explicitBytes = File.ReadAllBytes(pathExplicit);
            Assert.Equal(explicitBytes, implicitBytes);

            using (var ms = new MemoryStream())
            {
                PdfResult res = report.TryRenderPdf(ms, PdfOptions.ForFacturX(xml));
                Assert.True(res.Succeeded);
                Assert.True(res.PageCount > 0);
                Assert.Equal(explicitBytes, ms.ToArray());
            }
        }

        [Fact]
        public void InvalidPdfOptionsFailFastWithoutWritingFile()
        {
            Report report = Samples.Load(Samples.Engine(), Samples.Spike);
            string outPath = Path.Combine(_folder, "should_not_exist.pdf");

            PdfOptions bad = PdfOptions.ForFacturX(Encoding.UTF8.GetBytes("<broken>"));
            var ex = Assert.Throws<ReportException>(() => report.RenderPdf(outPath, bad));
            Assert.Contains(ex.Diagnostics, d => d.Code == DiagnosticCodes.InvalidFacturXXml);
            Assert.False(File.Exists(outPath));

            PdfResult tried = report.TryRenderPdf(outPath, bad);
            Assert.False(tried.Succeeded);
            Assert.Contains(tried.Diagnostics, d => d.Code == DiagnosticCodes.InvalidFacturXXml);
            Assert.False(File.Exists(outPath));
        }

        [Fact]
        public void ZeroPageSuppressIfNoRecordsPreservesAd46WithPdfOptions()
        {
            string reportPath = Path.Combine(_folder, "empty.report.xml");
            File.WriteAllText(reportPath,
                "<Report xmlns=\"urn:simplereports:v1\" name=\"EmptyPdfA3\" version=\"1\">\n" +
                "  <Options suppressIfNoRecords=\"true\"/>\n" +
                "  <Page size=\"A4\" orientation=\"portrait\" margins=\"15mm\"/>\n" +
                "  <Data><Table name=\"items\" alias=\"i\"><Field name=\"Name\" type=\"string\"/></Table></Data>\n" +
                "  <Sections><Details height=\"6mm\"><Field x=\"0\" y=\"0\" w=\"50mm\" h=\"5mm\" value=\"{i.Name}\"/></Details></Sections>\n" +
                "</Report>", new UTF8Encoding(false));

            Report report = Samples.Engine().Load(reportPath);
            report.Now = Samples.Now;
            report.SetData(RowSource.FromJson("[]"));

            string pdfPath = Path.Combine(_folder, "older.pdf");
            File.WriteAllText(pdfPath, "stale");

            PdfOptions options = PdfOptions.ForFacturX(SampleFacturXXml());
            var ex = Assert.Throws<ReportException>(() => report.RenderPdf(pdfPath, options));
            Assert.Contains(ex.Diagnostics, d => d.Code == DiagnosticCodes.NoPages);
            Assert.False(File.Exists(pdfPath));

            File.WriteAllText(pdfPath, "stale");
            PdfResult tried = report.TryRenderPdf(pdfPath, options);
            Assert.True(tried.Succeeded);
            Assert.Equal(0, tried.PageCount);
            Assert.False(File.Exists(pdfPath));
        }

        [Fact]
        public void PreviewOptionsPdfOptionsProducesByteIdenticalPdfA3b()
        {
            // T-GDI-04, EI-Q10
            Report report = Samples.Load(Samples.Engine(), Samples.Spike);
            PdfOptions pdfOptions = PdfOptions.ForFacturX(SampleFacturXXml());
            string expectedPath = Path.Combine(_folder, "expected.pdf");
            string previewSaved = Path.Combine(_folder, "preview.pdf");

            report.RenderPdf(expectedPath, pdfOptions);

            Exception? staError = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var previewOptions = new PreviewOptions { PdfOptions = pdfOptions };
                    using (PageModelPreviewDialog dialog = report.CreatePreview(previewOptions))
                    {
                        dialog.SaveAsPdf(previewSaved);
                    }
                }
                catch (Exception ex)
                {
                    staError = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (staError != null) throw staError;

            Assert.Equal(File.ReadAllBytes(expectedPath), File.ReadAllBytes(previewSaved));
        }
    }
}
