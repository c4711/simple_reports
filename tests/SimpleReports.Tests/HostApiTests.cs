using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using SimpleReports.Data;
using SimpleReports.Diagnostics;
using SimpleReports.Processing;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.Facade.Tests
{
    /// <summary>The host API (architecture §10, test plan §4.7): T-API-02, -04, -05, SetData, SetSubreportData, shared data.</summary>
    public sealed class HostApiTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "sr-facade-" + Guid.NewGuid().ToString("N"));

        public HostApiTests()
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

        /// <summary>A one-table report: table "items" as alias "t", one details line per row, a value formula 100 / id.</summary>
        private static string Small(string name = "Small", string extraDetails = "") =>
            "<Report xmlns=\"urn:simplereports:v1\" name=\"" + name + "\"><Page size=\"A4\" margins=\"36 36 36 36\"/>"
            + "<Parameters><Parameter name=\"Min\" type=\"number\" default=\"0\"/></Parameters>"
            + "<Data><Table name=\"items\" alias=\"t\"><Field name=\"id\" type=\"number\"/><Field name=\"txt\" type=\"string\"/></Table></Data>"
            + "<RecordSelection>{t.id} &gt;= {?Min}</RecordSelection>"
            + "<Sections><Details height=\"14\">"
            + "<Field x=\"0\" y=\"0\" w=\"100\" h=\"12\" font=\"Liberation Sans\" size=\"9\" value=\"{t.txt}\"/>"
            + "<Field x=\"120\" y=\"0\" w=\"100\" h=\"12\" font=\"Liberation Sans\" size=\"9\" value=\"100 / {t.id}\"/>"
            + extraDetails
            + "</Details></Sections></Report>";

        private string Write(string xml, string file = "small.report.xml")
        {
            string path = Path.Combine(_folder, file);
            File.WriteAllText(path, xml, new UTF8Encoding(false));
            return path;
        }

        private static DataTable Items(params int[] ids)
        {
            var table = new DataTable("rows");
            table.Columns.Add("t.id", typeof(int));
            table.Columns.Add("t.txt", typeof(string));
            foreach (int id in ids) table.Rows.Add(id, "item " + id);
            return table;
        }

        private static ReportEngine Engine(int cacheSize = 64) => new ReportEngine(new ReportEngineOptions(new[] { TestPaths.Fonts }, false, 1000, cacheSize));

        // ------------------------------------------------------------------ T-API-02

        [Fact]
        public void ReportExceptionCarriesAllDiagnostics()
        {
            Report report = Engine().Load(Write(Small()));
            report.SetData(Items(1, 2));
            report.RecordSelection = "{t.idd} > 1 and {t.txtt} <> ''";

            var ex = Assert.Throws<ReportException>(() => report.RenderPdf(new MemoryStream()));

            Assert.Equal(new[] { "SR1101", "SR1101" }, ex.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Code).ToArray());
            Assert.Equal(ex.Diagnostics.Count, report.Diagnostics.Length);
            Assert.Contains("{t.idd}", ex.Message);
        }

        [Fact]
        public void TryRenderPdfNeverThrowsForReportErrors()
        {
            ReportEngine engine = Engine();

            // A formula runtime error (division by zero).
            Report report = engine.Load(Write(Small()));
            report.SetData(Items(1, 0, 2));
            PdfResult result = report.TryRenderPdf(Path.Combine(_folder, "a.pdf"));
            Assert.False(result.Succeeded);
            Assert.Contains(result.Diagnostics, d => d.Code == "SR2501");
            Assert.Equal(0, result.PageCount);
            Assert.False(File.Exists(Path.Combine(_folder, "a.pdf")));
            Assert.NotNull(result.ErrorMessage);

            // Host data without a column the report uses.
            var table = new DataTable("rows");
            table.Columns.Add("t.id", typeof(int));
            table.Rows.Add(1);
            report.SetData(table);
            result = report.TryRenderPdf(new MemoryStream());
            Assert.False(result.Succeeded);
            Assert.Contains(result.Diagnostics, d => d.Code == "SR3020");

            // The row limit.
            Report limited = new ReportEngine(new ReportEngineOptions(new[] { TestPaths.Fonts }, false, 2)).Load(Write(Small()));
            limited.SetData(Items(1, 2, 3));
            result = limited.TryRenderPdf(new MemoryStream());
            Assert.False(result.Succeeded);
            Assert.Contains(result.Diagnostics, d => d.Code == "SR3010");

            // An output file that cannot be written.
            report.SetData(Items(1, 2));
            result = report.TryRenderPdf(Path.Combine(_folder, "no such folder", "b.pdf"));
            Assert.False(result.Succeeded);
            Assert.Equal("SR5002", result.Diagnostics.Single(d => d.Severity == DiagnosticSeverity.Error).Code);
            Assert.Equal(2, result.RowCount);

            // And it works.
            result = report.TryRenderPdf(Path.Combine(_folder, "c.pdf"));
            Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics.Select(d => d.ToString())));
            Assert.Equal(1, result.PageCount);
            Assert.Equal(2, result.RowCount);
            Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(File.ReadAllBytes(Path.Combine(_folder, "c.pdf")), 0, 5));
        }

        [Fact]
        public void AnEngineWithoutProviderNeedsHostData()
        {
            Report report = Engine().Load(Write(Small()));

            var ex = Assert.Throws<ReportException>(() => report.RowCount);
            Assert.Equal("SR3004", ex.Diagnostics.Single().Code);
            Assert.Contains("SetData", ex.Diagnostics.Single().Message);

            // A subreport without rows names itself, and never reads the main report's host rows.
            Report golden = Engine().Load(Samples.PathOf("lay08_spans_and_subreport"));
            golden.SetData(RowSource.FromJson(File.ReadAllText(Path.Combine(Samples.GoldenFolder, "lay08_spans_and_subreport.data.json"))));
            PdfResult result = golden.TryRenderPdf(new MemoryStream());
            Assert.False(result.Succeeded);
            Diagnostic error = result.Diagnostics.Single(d => d.Severity == DiagnosticSeverity.Error);
            Assert.Equal("SR3004", error.Code);
            Assert.Contains("Subreport 'Notes'", error.Message);
        }

        // ------------------------------------------------------------------ data

        [Fact]
        public void SetDataAcceptsPlainColumnsWhenTheTableIsNamedLikeTheAlias()
        {
            // AD34: as Crystal's SetDataSource with a DataTable named like the table alias.
            var table = new DataTable("t");
            table.Columns.Add("id", typeof(int));
            table.Columns.Add("txt", typeof(string));
            table.Rows.Add(5, "five");
            table.Rows.Add(7, "seven");
            Report report = Engine().Load(Write(Small()));
            report.SetData(table);

            Assert.Equal(2, report.RowCount);
            Assert.Contains("\"seven\"", report.DumpLayout());
        }

        [Fact]
        public void SetSubreportDataChecksTheName()
        {
            Report report = Engine().Load(Samples.PathOf("lay08_spans_and_subreport"));
            var ex = Assert.Throws<ArgumentException>(() => report.SetSubreportData("Nots", RowSource.FromJson("[]")));
            Assert.Contains("Notes", ex.Message);
            report.SetSubreportData("notes", RowSource.FromJson("[]"));
            Assert.Throws<ArgumentException>(() => report.SetParameter("Nope", 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => report.SetParameter(5, 1));
            Assert.Throws<ArgumentException>(() => report.ReplaceTable("nope", "x"));
        }

        [Fact]
        public void RowCountAndRenderShareTheDataUntilTheRequestChanges()
        {
            var provider = new CountingProvider(Items(1, 2, 3, 4));
            Report report = new ReportEngine(provider, new ReportEngineOptions(new[] { TestPaths.Fonts }, false, 1000)).Load(Write(Small()));
            report.Now = Samples.Now;

            Assert.Equal(4, report.RowCount);
            Assert.Equal(4, report.RowCount);
            report.RenderPdf(new MemoryStream());
            report.DumpLayout();
            Assert.Equal(1, provider.Fetches);

            // Each change reads again (H8, architecture §10).
            report.SetParameter(0, 3);
            Assert.Equal(2, report.RowCount);
            Assert.Equal(2, provider.Fetches);
            report.RecordSelection = "";
            Assert.Equal(4, report.RowCount);
            report.ReplaceTable("items", "items_copy");
            Assert.Equal(4, report.RowCount);
            Assert.Equal("items_copy", provider.LastRequest!.TableReplacements["items"]);
            report.Culture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
            report.RenderPdf(new MemoryStream());
            Assert.Equal(5, provider.Fetches);
        }

        [Fact]
        public void TheSameRequestRendersTheSameBytesTwice()
        {
            Report report = Samples.Load(Samples.Engine(), "lay08_spans_and_subreport");
            var first = new MemoryStream();
            var second = new MemoryStream();
            report.RenderPdf(first);
            report.RenderPdf(second);
            Assert.Equal(first.ToArray(), second.ToArray());
        }

        // ------------------------------------------------------------------ T-API-04

        [Fact]
        public void UnchangedFilesAreNotParsedAgainAndChangedFilesAre()
        {
            ProcessorOptions options = new ProcessorOptions(new[] { TestPaths.Fonts });
            var processor = new ReportProcessor(options);
            string path = Write(Small("Before"));

            var first = processor.Load(path);
            Assert.Same(first, processor.Load(path));
            Assert.Same(first, processor.Load(Path.Combine(_folder, ".", "small.report.xml")));

            File.WriteAllText(path, Small("After"), new UTF8Encoding(false));
            File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddSeconds(2));
            var second = processor.Load(path);
            Assert.NotSame(first, second);
            Assert.Equal("After", second.Name);
            Assert.Same(second, processor.Load(path));

            // The same length and an older time (a copy that keeps its time) is a change too.
            File.WriteAllText(path, Small("Befor2"), new UTF8Encoding(false));
            File.SetLastWriteTimeUtc(path, File.GetLastWriteTimeUtc(path).AddDays(-1));
            Assert.Equal("Befor2", processor.Load(path).Name);
        }

        [Fact]
        public void TheCacheKeepsTheMostRecentlyUsedFiles()
        {
            var processor = new ReportProcessor(new ProcessorOptions(new[] { TestPaths.Fonts }, 1000, 2));
            string a = Write(Small("A"), "a.report.xml");
            string b = Write(Small("B"), "b.report.xml");
            string c = Write(Small("C"), "c.report.xml");

            var da = processor.Load(a);
            var db = processor.Load(b);
            Assert.Same(da, processor.Load(a));
            processor.Load(c); // b is the least recently used
            Assert.Same(da, processor.Load(a));
            Assert.NotSame(db, processor.Load(b));

            var none = new ReportProcessor(new ProcessorOptions(new[] { TestPaths.Fonts }, 1000, 0));
            Assert.NotSame(none.Load(a), none.Load(a));
        }

        [Fact]
        public void TheEngineLoadsThroughTheCache()
        {
            ReportEngine engine = Engine();
            string path = Write(Small());
            Report one = engine.Load(path);
            Report two = engine.Load(path);
            one.SetData(Items(1));
            two.SetData(Items(1, 2));
            Assert.Equal(1, one.RowCount);
            Assert.Equal(2, two.RowCount);

            // A broken file raises ReportException on Load; Validate reports it without throwing.
            string broken = Write("<Report xmlns=\"urn:simplereports:v1\" name=\"X\"><Nope/></Report>", "broken.report.xml");
            Assert.Throws<ReportException>(() => engine.Load(broken));
            Assert.False(engine.Validate(broken).IsValid);
            Assert.True(engine.Validate(path).IsValid);
        }

        // ------------------------------------------------------------------ T-API-05

        [Fact]
        public void DiagnosticsHoldTheLastCall()
        {
            // The spike report asks for Arial; only Liberation fonts are given: SR4001 at layout.
            Report report = Samples.Load(Samples.Engine(), Samples.Spike);
            Assert.Empty(report.Diagnostics);

            Assert.Equal(150, report.RowCount);
            Assert.DoesNotContain(report.Diagnostics, d => d.Code == "SR4001");

            report.RenderPdf(new MemoryStream());
            Assert.Contains(report.Diagnostics, d => d.Code == "SR4001");
            Assert.DoesNotContain(report.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);

            PdfResult result = report.TryRenderPdf(new MemoryStream());
            Assert.Equal(report.Diagnostics, result.Diagnostics);

            // RowCount replaces them, also when it fails.
            report.RecordSelection = "{ord.Amout} > 1";
            Assert.Throws<ReportException>(() => report.RowCount);
            Assert.Equal("SR1101", Assert.Single(report.Diagnostics).Code);
            Assert.Equal(0, report.TryRenderPdf(new MemoryStream()).RowCount);
        }

        [Fact]
        public void LoadWarningsAreTheFirstDiagnostics()
        {
            string overlap = "<Field x=\"50\" y=\"0\" w=\"100\" h=\"12\" font=\"Liberation Sans\" size=\"9\" value=\"{t.txt}\"/>";
            Report report = Engine().Load(Write(Small(extraDetails: overlap)));
            Assert.Contains(report.Diagnostics, d => d.Code == "SR1202" && d.Severity == DiagnosticSeverity.Warning);
        }

        /// <summary>Host rows behind the engine's provider, counting the fetches.</summary>
        private sealed class CountingProvider : IDataProvider
        {
            private readonly RowSource _rows;

            public CountingProvider(DataTable table)
            {
                _rows = RowSource.FromDataTable(table);
            }

            public int Fetches { get; private set; }
            public DataRequest? LastRequest { get; private set; }

            public FetchResult Fetch(DataRequest request, CancellationToken cancellationToken)
            {
                Fetches++;
                LastRequest = request;
                return new FetchResult(_rows.ToRowSet(request.Fields, request.RowLimit, cancellationToken), Array.Empty<int>());
            }
        }
    }
}
