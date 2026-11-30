using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.PageModel;
using SimpleReports.Processing;
using SimpleReports.Tests;
using Xunit;
using static SimpleReports.Data.InMemory.Tests.Kit;

namespace SimpleReports.Data.InMemory.Tests
{
    /// <summary>The CSV folder provider (spec Q41, architecture §6.4): files, encodings, the cache, names, diagnostics, a whole report.</summary>
    public sealed class CsvDataProviderTests : IDisposable
    {
        private static readonly DateTime T0 = new DateTime(2026, 11, 30, 8, 0, 0, DateTimeKind.Utc);
        private static readonly TableDefinition T = Table("t", "al", ("id", FieldType.Number), ("s", FieldType.String));

        private readonly string _folder = Path.Combine(Path.GetTempPath(), "sr-csv-" + Guid.NewGuid().ToString("N"));
        private readonly CsvDataProvider _provider;

        public CsvDataProviderTests()
        {
            Directory.CreateDirectory(_folder);
            _provider = new CsvDataProvider(_folder);
        }

        public void Dispose() => Directory.Delete(_folder, true);

        private string Write(string name, string text, Encoding? encoding = null, DateTime? time = null)
        {
            string path = Path.Combine(_folder, name);
            File.WriteAllText(path, text, encoding ?? new UTF8Encoding(false));
            if (time != null) File.SetLastWriteTimeUtc(path, time.Value);
            return path;
        }

        private string Rows() => Dump(_provider, Request(new[] { T }));

        private Diagnostic Error(TableDefinition? table = null) => Assert.Single(Throws(_provider, Request(new[] { table ?? T })));

        [Fact]
        public void ValuesAreInvariantAndTyped()
        {
            Write("v.csv", "n,c,b,d,dt,tm,s,extra\r\n1.5,2.50,true,2026-01-31,2026-01-31T13:05:09,13:05:09,\"a \"\"quoted\"\", text\r\nline 2\",?\r\n,,,,,,,\r\n,,,,,,\"\",\r\n");
            DataRequest request = Request(new[] { Table("v", "v", ("n", FieldType.Number), ("c", FieldType.Currency), ("b", FieldType.Boolean), ("d", FieldType.Date),
                ("dt", FieldType.DateTime), ("tm", FieldType.Time), ("s", FieldType.String)) });
            IReadOnlyList<Value[]> rows = _provider.Fetch(request, CancellationToken.None).Rows.Rows;
            Assert.Equal(new[] { ValueKind.Number, ValueKind.Currency, ValueKind.Boolean, ValueKind.Date, ValueKind.DateTime, ValueKind.Time, ValueKind.String }, rows[0].Select(v => v.Kind));
            Assert.Equal("a \"quoted\", text\r\nline 2", rows[0][6].AsString);
            Assert.All(rows[1], v => Assert.True(v.IsNull));
            Assert.Equal("", rows[2][6].AsString);
            Assert.Equal(ValueKind.String, rows[2][6].Kind);
        }

        [Fact]
        public void Utf8WithAndWithoutByteOrderMark()
        {
            Write("t.csv", "id,s\n1,Müller ß €\n", new UTF8Encoding(false));
            Assert.Equal("1 \"Müller ß €\"", Rows());
            Write("t.csv", "id,s\n1,Müller ß €\n", new UTF8Encoding(true));
            Assert.Equal("1 \"Müller ß €\"", Rows());

            string path = Write("t.csv", "id,s\n1,Müller\n", Encoding.GetEncoding("iso-8859-1"));
            Diagnostic d = Error();
            Assert.Equal(DiagnosticCodes.InvalidData, d.Code);
            Assert.Contains("not UTF-8", d.Message);
            Assert.Contains(path, d.Message);
        }

        [Fact]
        public void AFileIsReadAgainWhenItsTimeOrLengthChanges()
        {
            Write("t.csv", "id,s\n1,a\n", time: T0);
            Assert.Equal("1 \"a\"", Rows());
            // Same time and length: the cached rows (as AD9).
            Write("t.csv", "id,s\n2,b\n", time: T0);
            Assert.Equal("1 \"a\"", Rows());
            Write("t.csv", "id,s\n2,b\n", time: T0.AddSeconds(1));
            Assert.Equal("2 \"b\"", Rows());
            Write("t.csv", "id,s\n33,b\n", time: T0.AddSeconds(1));
            Assert.Equal("33 \"b\"", Rows());

            // Deleted, then back.
            File.Delete(Path.Combine(_folder, "t.csv"));
            Assert.Equal(DiagnosticCodes.CsvFile, Error().Code);
            Write("t.csv", "id,s\n4,c\n");
            Assert.Equal("4 \"c\"", Rows());
        }

        [Fact]
        public void AFileThatAnotherProgramWritesCanBeRead()
        {
            string path = Write("t.csv", "id,s\n1,a\n");
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
                Assert.Equal("1 \"a\"", Rows());
            Write("t.csv", "id,s\n22,a\n");
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Diagnostic d = Error();
                Assert.Equal(DiagnosticCodes.CsvFile, d.Code);
                Assert.Contains("cannot be read: " + path, d.Message);
            }
        }

        [Fact]
        public void MissingFilesAndColumnsNameTheTableTheFileAndTheField()
        {
            Diagnostic d = Error();
            Assert.Equal(DiagnosticCodes.CsvFile, d.Code);
            Assert.Equal("The CSV file of table 't' does not exist: " + Path.Combine(_folder, "t.csv") + ".", d.Message);

            string path = Write("t.csv", "id,other\n1,2\n");
            d = Error();
            Assert.Equal(DiagnosticCodes.CsvColumn, d.Code);
            Assert.Equal("The table 't' (file " + path + ") has no column 's' for {al.s}. Its columns: id, other.", d.Message);

            Write("t.csv", "id,s\nx,\n");
            d = Error();
            Assert.Equal(DiagnosticCodes.DataConversion, d.Code);
            Assert.StartsWith("In table 't' (file " + path + "): Row 1, column 'id': \"x\" is not a number", d.Message);

            Write("t.csv", "id,s\n1\n");
            d = Error();
            Assert.Equal(DiagnosticCodes.InvalidData, d.Code);
            Assert.StartsWith("In table 't' (file " + path + "): Invalid CSV at line 2", d.Message);

            Write("t.csv", "");
            Assert.Equal(DiagnosticCodes.InvalidData, Error().Code);
            Write("t.csv", "id,s\n");
            Assert.Equal("", Rows());

            Assert.Equal(DiagnosticCodes.CsvFile, Assert.Single(Throws(new CsvDataProvider(Path.Combine(_folder, "missing")), Request(new[] { T }))).Code);
        }

        [Theory]
        [InlineData("..\\secret")]
        [InlineData("../secret")]
        [InlineData("sub/secret")]
        [InlineData("sub\\secret")]
        [InlineData("C:secret")]
        [InlineData("C:\\secret")]
        [InlineData("\\\\server\\share\\secret")]
        [InlineData("dbo...\\secret")]
        [InlineData("..")]
        [InlineData(".secret")]
        [InlineData("secret.csv:stream")]
        [InlineData("sec*")]
        [InlineData("secret\0")]
        [InlineData("CON")]
        [InlineData("nul.x")]
        [InlineData("Com1")]
        [InlineData("")]
        public void ATableNameNeverLeavesTheFolder(string name)
        {
            string inner = Path.Combine(_folder, "inner");
            Directory.CreateDirectory(Path.Combine(inner, "sub"));
            foreach (string folder in new[] { _folder, inner, Path.Combine(inner, "sub") })
                File.WriteAllText(Path.Combine(folder, folder == inner ? "ok.csv" : "secret.csv"), "id,s\n1,secret\n");
            var provider = new CsvDataProvider(inner);

            // In the report and as a replacement the host passes (H6).
            Diagnostic d = Assert.Single(Throws(provider, Request(new[] { Table(name, "al", ("id", FieldType.Number)) })));
            Assert.Equal(DiagnosticCodes.InvalidIdentifier, d.Code);
            d = Assert.Single(Throws(provider, Request(new[] { Table("ok", "al", ("id", FieldType.Number)) }, replacements: new Dictionary<string, string> { ["ok"] = name })));
            Assert.Equal(DiagnosticCodes.InvalidIdentifier, d.Code);
        }

        [Fact]
        public void SchemasBlanksAndUmlautsAreFileNames()
        {
            Write("archive.t.csv", "id,s\n9,old\n");
            Write("order notes.csv", "id,s\n1,n\n");
            Write("Kunden für Ä.csv", "id,s\n2,k\n");
            Write("t.csv", "id,s\n3,t\n");
            string Of(string name) => Dump(_provider, Request(new[] { Table(name, "al", ("id", FieldType.Number)) }));
            Assert.Equal("9", Of("archive.t"));
            Assert.Equal("1", Of("dbo.order notes"));
            Assert.Equal("2", Of("Kunden für Ä"));
            Assert.Equal("3", Of("dbo.T"));
        }

        [Fact]
        public void ARegisteredTableTakesThePlaceOfItsFile()
        {
            Write("t.csv", "id,s\n1,file\n");
            _provider.RegisterCsv("t", "id,s\n2,memory\n");
            Assert.Equal("2 \"memory\"", Rows());
            Assert.Equal(_folder, _provider.Folder);
            Assert.Throws<ArgumentException>(() => new CsvDataProvider(""));
        }

        // ------------------------------------------------------------------ a whole report

        private const string Report = @"<Report xmlns=""urn:simplereports:v1"" name=""orders""><Page size=""A4"" margins=""20 20 20 20""/>
  <Options caseInsensitiveStrings=""true""/>
  <Data>
    <Table name=""orders"" alias=""o""><Field name=""no"" type=""number""/><Field name=""customer"" type=""string""/><Field name=""day"" type=""date""/></Table>
    <Table name=""customers"" alias=""c""><Field name=""code"" type=""string""/><Field name=""name"" type=""string""/></Table>
    <Link from=""o.customer"" to=""c.code"" type=""leftOuter""/>
  </Data>
  <RecordSelection>{o.day} &gt;= Date(2026, 2, 1)</RecordSelection>
  <Sort><By field=""{o.no}""/></Sort>
  <Sections><Details height=""24"">
    <Field x=""0"" y=""0"" w=""50"" h=""12"" font=""Liberation Sans"" value=""{o.no}"" format=""0""/>
    <Field x=""60"" y=""0"" w=""100"" h=""12"" font=""Liberation Sans"" value=""{c.name}""/>
    <Subreport name=""lines"" x=""170"" y=""0"" w=""300"" h=""12"">
      <SubreportLink parentField=""{o.no}"" parameter=""no"" field=""{l.no}""/>
      <Parameters><Parameter name=""no"" type=""number""/></Parameters>
      <Data>
        <Table name=""lines"" alias=""l""><Field name=""no"" type=""number""/><Field name=""product"" type=""number""/></Table>
        <Table name=""products"" alias=""p""><Field name=""id"" type=""number""/><Field name=""text"" type=""string""/></Table>
        <Link from=""l.product"" to=""p.id""/>
      </Data>
      <RecordSelection>{l.no} = {?no}</RecordSelection>
      <Sections><Details height=""12""><Field x=""0"" y=""0"" w=""100"" h=""12"" font=""Liberation Sans"" value=""{p.text}""/></Details></Sections>
    </Subreport>
  </Details></Sections></Report>";

        [Fact]
        public void AReportWithJoinsAndASubreportRunsFromAFolder()
        {
            Write("orders.csv", "no,customer,day\n3,B,2026-03-01\n1,a,2026-01-31\n2,A,2026-02-01\n4,x,2026-04-01\n");
            Write("customers.csv", "code,name\nA,Alpha\nb,Bravo\n");
            Write("lines.csv", "no,product\n2,10\n2,11\n3,11\n1,10\n3,99\n");
            Write("products.csv", "id,text\n10,Muffin\n11,Donut\n");
            Write("archive.lines.csv", "no,product\n4,10\n");
            string file = Path.Combine(_folder, "orders.report.xml");
            File.WriteAllText(file, Report, new UTF8Encoding(false));

            var processor = new ReportProcessor(new ProcessorOptions(new[] { TestPaths.Fonts }));
            ReportDefinition definition = processor.Load(file);

            string Render(Action<RenderRequest>? setup = null)
            {
                var request = new RenderRequest(CultureInfo.GetCultureInfo("de-DE"), new DateTime(2026, 11, 30));
                setup?.Invoke(request);
                RenderResult result = processor.Render(definition, request, _provider, CancellationToken.None);
                Assert.True(result.PageModel != null, string.Join("\n", result.Diagnostics));
                return string.Join(" ", result.PageModel!.Pages.SelectMany(p => p.Items.OfType<TextItem>()).Select(t => t.Text));
            }

            Assert.Equal("2 Alpha Muffin Donut 3 Bravo Donut 4", Render());
            Assert.Equal("2 Alpha 3 Bravo 4 Muffin", Render(r => r.TableReplacements["lines"] = "archive.lines"));   // H6 reaches the subreport
            Assert.Equal("1 Alpha Muffin", Render(r => r.RecordSelection = "{c.name} = 'alpha' and {o.no} = 1"));    // H4
        }
    }
}
