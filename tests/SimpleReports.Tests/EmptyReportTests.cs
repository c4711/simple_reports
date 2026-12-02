using System;
using System.Data;
using System.IO;
using System.Linq;
using System.Text;
using SimpleReports.Diagnostics;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.Facade.Tests
{
    /// <summary>T-API-07 (AD46, spec Q43): a report without pages through the facade.</summary>
    public sealed class EmptyReportTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "sr-empty-" + Guid.NewGuid().ToString("N"));

        public EmptyReportTests()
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

        private Report Load(bool suppress)
        {
            string path = Path.Combine(_folder, "e.report.xml");
            File.WriteAllText(path, "<Report xmlns=\"urn:simplereports:v1\" name=\"Empty\">" + (suppress ? "<Options suppressIfNoRecords=\"true\"/>" : "")
                + "<Data><Table name=\"items\" alias=\"t\"><Field name=\"id\" type=\"number\"/></Table></Data>"
                + "<Sections><ReportHeader height=\"20\"><Text x=\"0\" y=\"0\" w=\"100\" h=\"14\" font=\"Liberation Sans\">Head</Text></ReportHeader>"
                + "<Details height=\"14\"><Field x=\"0\" y=\"0\" w=\"100\" h=\"14\" font=\"Liberation Sans\" value=\"{t.id}\"/></Details></Sections></Report>", new UTF8Encoding(false));
            Report report = new ReportEngine(new ReportEngineOptions(new[] { TestPaths.Fonts }, false, 1000)).Load(path);
            var table = new DataTable("rows");
            table.Columns.Add("t.id", typeof(int));
            report.SetData(table);
            return report;
        }

        private string Old()
        {
            string pdf = Path.Combine(_folder, "old.pdf");
            File.WriteAllText(pdf, "an older result");
            return pdf;
        }

        [Fact]
        public void RenderPdfRaisesSR5003AndDeletesAnOlderFile()
        {
            Report report = Load(true);
            Assert.Equal(0, report.RowCount);
            string pdf = Old();
            var ex = Assert.Throws<ReportException>(() => report.RenderPdf(pdf));
            Assert.Equal("SR5003", ex.Diagnostics.Single(d => d.Severity == DiagnosticSeverity.Error).Code);
            Assert.False(File.Exists(pdf));

            var stream = new MemoryStream();
            Assert.Equal("SR5003", Assert.Throws<ReportException>(() => report.RenderPdf(stream)).Diagnostics.Single(d => d.Severity == DiagnosticSeverity.Error).Code);
            Assert.Equal(0, stream.Length);
            Assert.Contains("\"pages\": []", report.DumpLayout());
        }

        [Fact]
        public void TryRenderPdfSucceedsWithoutPagesAndWithoutAFile()
        {
            Report report = Load(true);
            string pdf = Old();
            PdfResult result = report.TryRenderPdf(pdf);
            Assert.True(result.Succeeded, result.ErrorMessage);
            Assert.Equal(0, result.PageCount);
            Assert.Equal(0, result.RowCount);
            Assert.False(File.Exists(pdf));

            var stream = new MemoryStream();
            result = report.TryRenderPdf(stream);
            Assert.True(result.Succeeded);
            Assert.Equal(0, stream.Length);

            // An older file that cannot be deleted: SR5002, not taken for this result.
            pdf = Old();
            using (new FileStream(pdf, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                result = report.TryRenderPdf(pdf);
                Assert.False(result.Succeeded);
                Assert.Equal("SR5002", result.Diagnostics.Single(d => d.Severity == DiagnosticSeverity.Error).Code);
            }
        }

        [Fact]
        public void PrintAndPreviewShowNothingToPrint()
        {
            Report report = Load(true);
            // No dialog for nothing to print; a wrong printer is still SR5001.
            report.Print();
            Assert.Equal("SR5001", Assert.Throws<ReportException>(() => report.Print("SimpleReports no such printer")).Diagnostics.Single().Code);
            using (var preview = report.CreatePreview(true))
            {
                Assert.NotNull(preview.Notice);
                Assert.False(preview.PrintButton!.Enabled);
                Assert.False(preview.SavePdfButton.Enabled);
            }
        }

        [Fact]
        public void WithoutTheOptionTheReportPrintsItsHeader()
        {
            Report report = Load(false);
            PdfResult result = report.TryRenderPdf(new MemoryStream());
            Assert.True(result.Succeeded);
            Assert.Equal(1, result.PageCount);
            using (var preview = report.CreatePreview(true)) Assert.Null(preview.Notice);
        }
    }
}
