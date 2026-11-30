using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using SimpleReports.Data.InMemory;
using SimpleReports.Definition;
using SimpleReports.Engine;
using SimpleReports.Tests;
using Xunit;
using static SimpleReports.Data.SqlServer.Tests.SqlKit;
#if NETFRAMEWORK
using System.Data.SqlClient;
#else
using Microsoft.Data.SqlClient;
#endif

namespace SimpleReports.Data.SqlServer.Tests
{
    /// <summary>The T-SQL test tables as a folder of CSV files, read from the database itself.</summary>
    public sealed class CsvCopy : IDisposable
    {
        public CsvCopy()
        {
            Folder = Path.Combine(Path.GetTempPath(), "sr-csvparity-" + SqlServerFixture.Framework + "-" + Guid.NewGuid().ToString("N"));
            AltFolder = Path.Combine(Folder, "alt");
            Directory.CreateDirectory(AltFolder);
        }

        public string Folder { get; }

        /// <summary>The small second database of H3.</summary>
        public string AltFolder { get; }

        public void Export(SqlServerFixture sql)
        {
            if (File.Exists(Path.Combine(Folder, "invoice.csv"))) return;
            Export(sql, sql.Database, Folder);
            Export(sql, sql.AltDatabase, AltFolder);
        }

        private static void Export(SqlServerFixture sql, string database, string folder)
        {
            using (var c = new SqlConnection(sql.ConnectionString(database)))
            {
                c.Open();
                var tables = new List<(string Schema, string Name)>();
                using (var command = new SqlCommand("SELECT TABLE_SCHEMA, TABLE_NAME FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_TYPE = 'BASE TABLE'", c))
                using (SqlDataReader r = command.ExecuteReader())
                    while (r.Read()) tables.Add((r.GetString(0), r.GetString(1)));
                foreach (var (schema, name) in tables)
                    using (var command = new SqlCommand("SELECT * FROM [" + schema + "].[" + name + "]", c))
                    using (SqlDataReader r = command.ExecuteReader())
                        File.WriteAllText(Path.Combine(folder, (schema == "dbo" ? "" : schema + ".") + name + ".csv"), Csv(r), new UTF8Encoding(false));
            }
        }

        private static string Csv(SqlDataReader reader)
        {
            // The columns the type mapping knows (Q23); dbo.types also has others.
            int[] columns = Enumerable.Range(0, reader.FieldCount).Where(i => TSqlDialect.TypeMapping.Any(m => m.Value.Contains(reader.GetDataTypeName(i)))).ToArray();
            var csv = new StringBuilder();
            csv.Append(string.Join(",", columns.Select(i => Quote(reader.GetName(i))))).Append("\r\n");
            while (reader.Read())
                csv.Append(string.Join(",", columns.Select(i => reader.IsDBNull(i) ? "" : Text(reader.GetValue(i))))).Append("\r\n");
            return csv.ToString();
        }

        private static string Quote(string text) => "\"" + text.Replace("\"", "\"\"") + "\"";

        private static string Text(object value)
        {
            switch (value)
            {
                case string s: return Quote(s);
                case bool b: return b ? "true" : "false";
                case DateTime d: return d.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff", CultureInfo.InvariantCulture);
                case TimeSpan t: return t.ToString(@"hh\:mm\:ss\.fffffff", CultureInfo.InvariantCulture);
                case double d: return d.ToString("R", CultureInfo.InvariantCulture);
                case float f: return ((double)f).ToString("R", CultureInfo.InvariantCulture);
                default: return Convert.ToString(value, CultureInfo.InvariantCulture)!;
            }
        }

        public void Dispose() => Directory.Delete(Folder, true);
    }

    /// <summary>
    /// WP20 acceptance (spec Q41, architecture §6.4): the cases of T-SQL-01 (joins), T-SQL-04 (replacements) and T-SQL-06
    /// (subreports) give the same row sets from CSV files, and from registered DataTables, as from SQL Server. The CSV
    /// files are written from the test database itself. Strings join with the report's case option, which equals the
    /// database's collation (case-insensitive) with <c>caseInsensitiveStrings="true"</c>; the difference without it is
    /// pinned.
    /// </summary>
    [Collection("Sql")]
    [Trait("Category", "Sql")]
    public sealed class InMemoryParityTests : IClassFixture<CsvCopy>
    {
        private const string CaseInsensitive = @"<Options caseInsensitiveStrings=""true""/>";

        private const string Tables = @"
<Table name=""invoice"" alias=""inv"">
  <Field name=""InvNo"" type=""number""/>
  <Field name=""CustNo"" type=""number""/>
  <Field name=""InvDate"" type=""datetime""/>
  <Field name=""Total"" type=""currency""/>
  <Field name=""Ref"" type=""string""/>
</Table>
<Table name=""customer"" alias=""cu"">
  <Field name=""CustNo"" type=""number""/>
  <Field name=""Name"" type=""string""/>
  <Field name=""Country"" type=""string""/>
</Table>";

        private const string Positions = @"
<Table name=""position"" alias=""pos"">
  <Field name=""InvNo"" type=""number""/>
  <Field name=""PosNo"" type=""number""/>
  <Field name=""Article"" type=""string""/>
  <Field name=""Price"" type=""currency""/>
</Table>";

        private const string Notes = @"
<Table name=""note"" alias=""nt"">
  <Field name=""CustNo"" type=""number""/>
  <Field name=""Text"" type=""string""/>
</Table>";

        private const string Discounts = @"
<Table name=""discount"" alias=""disc"">
  <Field name=""Article"" type=""string""/>
  <Field name=""Country"" type=""string""/>
  <Field name=""Pct"" type=""number""/>
</Table>";

        private readonly SqlServerFixture _sql;
        private readonly CsvDataProvider _csv;
        private readonly CsvDataProvider _csvAlt;

        public InMemoryParityTests(SqlServerFixture sql, CsvCopy copy)
        {
            _sql = sql;
            copy.Export(sql);
            _csv = new CsvDataProvider(copy.Folder);
            _csvAlt = new CsvDataProvider(copy.AltFolder);
        }

        /// <summary>The rows after the data phase as sorted lines: the order of ties is the provider's (Q38).</summary>
        private static string Lines(ReportRun run) => Lines(new RowSet(run.Request!.Fields, run.Rows.ToList()));

        private static string Lines(RowSet rows) =>
            string.Join("\n", rows.Rows.Select(r => string.Join(" | ", r.Select(Canonical))).OrderBy(l => l, StringComparer.Ordinal));

        private int AssertSame(string data, string[] shown, string options = "", string head = "", string? selection = null, IDictionary<string, string>? replacements = null)
        {
            ReportDefinition report = Report(data, shown, options, head);
            ReportRun sql = Run(report, _sql.Connection, selection, replacements: replacements);
            ReportRun csv = Run(report, _csv, selection, replacements: replacements);
            Assert.Equal(Lines(sql), Lines(csv));
            Assert.NotEmpty(sql.Rows);
            return sql.Rows.Count;
        }

        private FetchResult AssertSame(DataRequest request)
        {
            FetchResult sql = _sql.Connection.Fetch(request, CancellationToken.None);
            FetchResult csv = _csv.Fetch(request, CancellationToken.None);
            Assert.Equal(Lines(sql.Rows), Lines(csv.Rows));
            Assert.Empty(csv.AppliedFilters);
            return csv;
        }

        // ------------------------------------------------------------------ T-SQL-01

        [Fact]
        public void InnerAndLeftOuterJoins()
        {
            string links = @"<Link from=""inv.CustNo"" to=""cu.CustNo"" type=""leftOuter""/><Link from=""inv.InvNo"" to=""pos.InvNo""/>";
            AssertSame(Tables + Positions + links, new[] { "{inv.InvNo}", "{cu.Name}", "{pos.Article}" },
                head: @"<Sort><By field=""{inv.InvNo}""/><By field=""{pos.PosNo}""/></Sort>");

            // The order is total here, so the sorted rows agree one by one.
            ReportDefinition report = Report(Tables + Positions + links, new[] { "{inv.InvNo}", "{cu.Name}", "{pos.PosNo}", "{inv.Total}", "{inv.InvDate}", "{inv.Ref}" },
                head: @"<Sort><By field=""{inv.InvNo}""/><By field=""{pos.PosNo}""/></Sort>");
            ReportRun sql = Run(report, _sql.Connection), csv = Run(report, _csv);
            Assert.Equal(Dump(new RowSet(sql.Request!.Fields, sql.Rows.ToList())), Dump(new RowSet(csv.Request!.Fields, csv.Rows.ToList())));

            // Outer joins in a chain: the positions of invoices without any, and an outer join behind an outer join.
            AssertSame(Tables + Positions + Notes + @"
<Link from=""inv.CustNo"" to=""cu.CustNo"" type=""leftOuter""/>
<Link from=""cu.CustNo"" to=""nt.CustNo"" type=""leftOuter""/>
<Link from=""inv.InvNo"" to=""pos.InvNo"" type=""leftOuter""/>", new[] { "{inv.InvNo}", "{cu.Country}", "{nt.Text}", "{pos.Price}" });

            // An inner join behind an outer join drops the rows without a customer.
            AssertSame(Tables + Notes + @"
<Link from=""inv.CustNo"" to=""cu.CustNo"" type=""leftOuter""/>
<Link from=""cu.CustNo"" to=""nt.CustNo""/>", new[] { "{inv.InvNo}", "{nt.Text}" });
        }

        [Fact]
        public void EnforcedAndUnenforcedLinks()
        {
            string enforced = Tables + Notes + @"<Link from=""inv.CustNo"" to=""cu.CustNo""/><Link from=""cu.CustNo"" to=""nt.CustNo""/>";
            string unenforced = enforced.Replace("\"/><Link", "\" enforced=\"false\"/><Link").Replace("nt.CustNo\"/>", "nt.CustNo\" enforced=\"false\"/>");
            int joined = AssertSame(enforced, new[] { "{inv.InvNo}" });
            Assert.Equal(2600, AssertSame(unenforced, new[] { "{inv.InvNo}" }));   // AD41: both tables are left out
            Assert.Equal(joined, AssertSame(unenforced, new[] { "{inv.InvNo}", "{nt.Text}" }));
            AssertSame(unenforced, new[] { "{inv.InvNo}" }, CaseInsensitive, selection: "{cu.Country} = 'DE'");
        }

        [Fact]
        public void ALinkWrittenFromTheNewTableJoinsTheSame() =>
            AssertSame(Tables + @"<Link from=""cu.CustNo"" to=""inv.CustNo"" type=""leftOuter""/>", new[] { "{inv.InvNo}", "{cu.Name}" });

        [Fact]
        public void SeveralFieldPairsFromTwoTablesAndTheCaseOption()
        {
            string data = Tables + Positions + Discounts + @"
<Link from=""inv.CustNo"" to=""cu.CustNo""/>
<Link from=""inv.InvNo"" to=""pos.InvNo""/>
<Link from=""pos.Article"" to=""disc.Article""/>
<Link from=""cu.Country"" to=""disc.Country""/>";
            string[] shown = { "{inv.InvNo}", "{pos.Article}", "{disc.Pct}" };
            int all = AssertSame(data, shown, CaseInsensitive);

            // Without the option the in-memory join is case-sensitive, the database's is not: the spec's one difference
            // (Q41: "case per the report option"). Article a1 finds no discount A1 in memory.
            ReportDefinition report = Report(data, shown);
            Assert.Equal(all, Run(report, _sql.Connection).Rows.Count);
            ReportRun csv = Run(report, _csv);
            Assert.DoesNotContain(Values(csv, "pos", "Article"), a => a.Contains("a"));
            Assert.Equal(Values(Run(report, _sql.Connection), "pos", "Article").Count(a => a.Contains("A")), csv.Rows.Count);
        }

        [Fact]
        public void NamesWithBlanksAndBracketsAndAReportWithoutFields()
        {
            AssertSame(Request(new[] { Table("dbo.order notes", "on", ("Id", FieldType.Number), ("Note]x", FieldType.String)) }));
            ReportDefinition report = Report(Tables.Substring(0, Tables.IndexOf("<Table name=\"customer\"", StringComparison.Ordinal)), new string[0]);
            Assert.Equal(2600, Run(report, _csv).Rows.Count);

            DataRequest limited = Request(new[] { Table("position", "pos", ("InvNo", FieldType.Number)) }, rowLimit: 10);
            Assert.Equal("SR3010", Assert.Single(Throws(() => _csv.Fetch(limited, CancellationToken.None)).Diagnostics).Code);
        }

        [Fact]
        public void EveryTypeReadsTheSame()
        {
            foreach (var kv in TSqlDialect.TypeMapping)
                foreach (string type in kv.Value)
                {
                    // real: the CSV text has the double nearest to the float, as the database converts it.
                    AssertSame(Request(new[] { Table("types", "ty", ("id", FieldType.Number), ("c_" + type, kv.Key)) }));
                }
        }

        [Fact]
        public void EveryTypeJoinsTheSame()
        {
            // Each column joined with itself (nulls never match), and kinds that mix: integer with float and decimal,
            // date with date-time, also where the report declares a date over a date-time column.
            var pairs = TSqlDialect.TypeMapping
                .SelectMany(kv => kv.Value.Where(t => t != "text" && t != "ntext").Select(t => (A: "c_" + t, TypeA: kv.Key, B: "c_" + t, TypeB: kv.Key)))
                .ToList();
            pairs.Add(("c_int", FieldType.Number, "c_float", FieldType.Number));
            pairs.Add(("c_decimal", FieldType.Currency, "c_float", FieldType.Number));
            pairs.Add(("id", FieldType.Number, "c_money", FieldType.Currency));
            pairs.Add(("c_date", FieldType.Date, "c_datetime2", FieldType.DateTime));
            pairs.Add(("c_date", FieldType.Date, "c_datetime2", FieldType.Date));
            foreach (var p in pairs)
                AssertSame(Request(
                    new[] { Table("types", "a", ("id", FieldType.Number), (p.A, p.TypeA)), Table("types", "b", ("id", FieldType.Number), (p.B, p.TypeB)) }
                        .Select(t => new TableDefinition(t.Name, t.Alias, t.Fields.GroupBy(f => f.Name).Select(g => g.First()).ToArray())).ToArray(),
                    new[] { new LinkDefinition(new FieldRef("a", p.A), new FieldRef("b", p.B), LinkType.LeftOuter) }));
        }

        [Fact]
        public void DateJoinsCompareTheStoredTime()
        {
            // dt is a date-time column; the report declares it as a date. The database compares the stored values, so
            // 2026-01-31 does not match 2026-01-31 13:05:09.
            foreach (FieldType type in new[] { FieldType.Date, FieldType.DateTime })
                AssertSame(Request(
                    new[] { Table("T", "a", ("id", FieldType.Number), ("dt", type)), Table("T", "b", ("id", FieldType.Number), ("dt", type)) },
                    new[] { new LinkDefinition(new FieldRef("a", "dt"), new FieldRef("b", "dt"), LinkType.Inner) }));
        }

        [Fact]
        public void StringsJoinAsTheDatabasesCollationUnderTheCaseOption()
        {
            // K10's strings: case, trailing and leading blanks, umlauts, ß/ss, composed and decomposed é, the empty string.
            string data = @"
<Table name=""T"" alias=""a""><Field name=""id"" type=""number""/><Field name=""s"" type=""string""/></Table>
<Table name=""T"" alias=""b""><Field name=""id"" type=""number""/><Field name=""s"" type=""string""/></Table>
<Link from=""a.s"" to=""b.s""/>";
            AssertSame(data, new[] { "{a.id}", "{b.id}" }, CaseInsensitive);
        }

        [Fact]
        public void RegisteredDataTablesGiveTheSameRows()
        {
            var provider = new TableDataProvider();
            foreach (string table in new[] { "invoice", "customer", "position" })
                using (var c = new SqlConnection(_sql.ConnectionString(_sql.Database)))
                using (var command = new SqlCommand("SELECT * FROM dbo." + table, c))
                {
                    c.Open();
                    using (SqlDataReader reader = command.ExecuteReader())
                    {
                        var rows = new System.Data.DataTable();
                        rows.Load(reader);
                        provider.Register(table, rows);
                    }
                }
            ReportDefinition report = Report(Tables + Positions + @"
<Link from=""inv.CustNo"" to=""cu.CustNo"" type=""leftOuter""/><Link from=""inv.InvNo"" to=""pos.InvNo""/>",
                new[] { "{inv.InvNo}", "{inv.InvDate}", "{inv.Total}", "{inv.Ref}", "{cu.Country}", "{pos.Price}" });
            Assert.Equal(Lines(Run(report, _sql.Connection)), Lines(Run(report, provider)));
        }

        // ------------------------------------------------------------------ T-SQL-04

        [Fact]
        public void ReplacementsAndTheOtherFolder()
        {
            string data = Tables.Substring(0, Tables.IndexOf("<Table name=\"customer\"", StringComparison.Ordinal));
            string[] shown = { "{inv.InvNo}", "{inv.Ref}" };
            Assert.Equal(2, AssertSame(data, shown, replacements: new Dictionary<string, string> { ["INVOICE"] = "archive.invoice" }));
            Assert.Equal(10, AssertSame(data, shown, replacements: new Dictionary<string, string> { ["invoice"] = "invoice_copy" }));
            Assert.Equal(2600, AssertSame(data, shown));
            Assert.Equal(2600, AssertSame(data.Replace("name=\"invoice\"", "name=\"bill\""), shown, replacements: new Dictionary<string, string> { ["bill"] = "dbo.invoice" }));

            // WithDatabase (H3): another folder takes the place of another database.
            ReportDefinition report = Report(data, shown);
            Assert.Equal(Lines(Run(report, _sql.Connection.WithDatabase(_sql.AltDatabase))), Lines(Run(report, _csvAlt)));
        }

        // ------------------------------------------------------------------ T-SQL-04/06: subreports

        private static DataRequest PositionsOf(IEnumerable<int> invoices, IDictionary<string, string>? replacements = null) =>
            Request(new[] { Table("position", "pos", ("InvNo", FieldType.Number), ("PosNo", FieldType.Number), ("Article", FieldType.String), ("Price", FieldType.Currency)) },
                replacements: replacements,
                partitionBy: new[] { new FieldRef("pos", "InvNo") },
                partitionValues: invoices.Select(i => new[] { Value.FromNumber(i) }).ToArray());

        [Fact]
        public void SubreportRequestsReadOnlyTheParentsLinkValues()
        {
            Assert.True(AssertSame(PositionsOf(Enumerable.Range(1, 50))).PartitionFilterApplied);
            Assert.True(AssertSame(PositionsOf(Enumerable.Range(1, 2000))).PartitionFilterApplied);
            Assert.NotEmpty(AssertSame(PositionsOf(new[] { 90001, 90002 }, new Dictionary<string, string> { ["position"] = "archive.position" })).Rows.Rows);

            // No parameter limit in memory: above 2,000 values the database reads everything, the provider still filters.
            FetchResult csv = _csv.Fetch(PositionsOf(Enumerable.Range(1, 2001)), CancellationToken.None);
            Assert.True(csv.PartitionFilterApplied);
            Assert.Equal(_sql.Scalar("SELECT COUNT(*) FROM position WHERE InvNo <= 2001"), csv.Rows.Rows.Count);

            // Two link fields; a null link value matches nothing; nothing but nulls.
            var by = new[] { new FieldRef("pos", "InvNo"), new FieldRef("pos", "PosNo") };
            TableDefinition[] tables = { Table("position", "pos", ("InvNo", FieldType.Number), ("PosNo", FieldType.Number)) };
            Assert.Equal(2, AssertSame(Request(tables, partitionBy: by, partitionValues: new[]
            {
                new[] { Value.FromNumber(5), Value.FromNumber(1) },
                new[] { Value.FromCurrency(7), Value.FromNumber(3) },
                new[] { Value.FromNumber(9), Value.Null },
            })).Rows.Rows.Count);
            Assert.Empty(AssertSame(Request(tables, partitionBy: new[] { by[0] }, partitionValues: new[] { new[] { Value.Null } })).Rows.Rows);

            // Dates: the parent's day matches only midnight, as in the database's IN.
            foreach (FieldType type in new[] { FieldType.Date, FieldType.DateTime })
                AssertSame(Request(new[] { Table("T", "t", ("id", FieldType.Number), ("dt", type)) }, partitionBy: new[] { new FieldRef("t", "dt") },
                    partitionValues: new[] { new[] { Value.FromDate(new DateTime(2026, 1, 31)) }, new[] { Value.FromDateTime(new DateTime(2026, 1, 15, 8, 0, 0)) } }));
        }

        [Theory]
        [InlineData("shared")]
        [InlineData("perInstance")]
        public void SubreportInstancesAreTheSame(string fetch)
        {
            string xml = @"<Report xmlns=""urn:simplereports:v1"" name=""sqltest""><Page size=""A4"" margins=""20 20 20 20""/>
  <Data><Table name=""invoice"" alias=""inv""><Field name=""InvNo"" type=""number""/></Table></Data>
  <RecordSelection>{inv.InvNo} &lt;= 40</RecordSelection>
  <Sort><By field=""{inv.InvNo}""/></Sort>
  <Sections><Details height=""12"">
    <Field x=""0"" y=""0"" w=""50"" h=""12"" font=""Liberation Sans"" value=""{inv.InvNo}""/>
    <Subreport name=""pos"" x=""60"" y=""0"" w=""300"" h=""12"" fetch=""" + fetch + @""">
      <SubreportLink parentField=""{inv.InvNo}"" parameter=""Pm-inv.InvNo"" field=""{pos.InvNo}""/>
      <Parameters><Parameter name=""Pm-inv.InvNo"" type=""number""/></Parameters>
      <Data><Table name=""position"" alias=""pos"">
        <Field name=""InvNo"" type=""number""/><Field name=""PosNo"" type=""number""/><Field name=""Article"" type=""string""/>
      </Table>
      <Table name=""discount"" alias=""disc""><Field name=""Article"" type=""string""/><Field name=""Pct"" type=""number""/></Table>
      <Link from=""pos.Article"" to=""disc.Article"" type=""leftOuter""/></Data>
      <RecordSelection>{pos.InvNo} = {?Pm-inv.InvNo} and {pos.Article} startswith 'A'</RecordSelection>
      <Sort><By field=""{pos.PosNo}""/><By field=""{disc.Pct}""/></Sort>
      <Sections><Details height=""12""><Field x=""0"" y=""0"" w=""100"" h=""12"" font=""Liberation Sans"" value=""{disc.Pct}""/></Details></Sections>
    </Subreport>
  </Details></Sections></Report>";
            var bag = new Diagnostics.DiagnosticBag();
            ReportDefinition? definition = ReportReader.Load(new MemoryStream(Encoding.UTF8.GetBytes(xml)), "sqltest.report.xml", bag);
            Assert.True(definition != null && !bag.HasErrors, string.Join("\n", bag.Items));

            string Instances(IDataProvider provider)
            {
                ReportRun run = Run(definition!, provider);
                return string.Join("\n", run.Bands().Select(b => string.Join(" | ", b.Subreports.Single().Records.Rows.Select(r => string.Join(" ", r.Select(Canonical))))));
            }
            Assert.Equal(Instances(_sql.Connection), Instances(_csv));
        }

        // ------------------------------------------------------------------ the sample application's data (T-BK-10 follows with WP19)

        [Fact]
        public void TheBakerySampleDataGivesTheSameRows()
        {
            string folder = Path.Combine(TestPaths.Root, "samples", "Bakery", "data");
            Load("customers", Path.Combine(folder, "customers.csv"));
            Load("payment_terms", Path.Combine(folder, "payment_terms.csv"));
            try
            {
                ReportDefinition report = Report(@"
<Table name=""customers"" alias=""c"">
  <Field name=""customer_no"" type=""number""/><Field name=""name"" type=""string""/><Field name=""street"" type=""string""/><Field name=""city"" type=""string""/>
  <Field name=""payment_term"" type=""string""/><Field name=""active"" type=""boolean""/><Field name=""note"" type=""string""/>
</Table>
<Table name=""payment_terms"" alias=""p"">
  <Field name=""code"" type=""string""/><Field name=""description"" type=""string""/><Field name=""net_days"" type=""number""/>
</Table>
<Link from=""c.payment_term"" to=""p.code"" type=""leftOuter""/>",
                    new[] { "{c.customer_no}", "{c.name}", "{c.street}", "{c.city}", "{c.active}", "{c.note}", "{p.description}", "{p.net_days}" },
                    head: @"<Sort><By field=""{c.city}""/><By field=""{c.customer_no}""/></Sort>");
                ReportRun sql = Run(report, _sql.Connection), csv = Run(report, new CsvDataProvider(folder));
                Assert.True(csv.Rows.Count >= 20);
                Assert.DoesNotContain("null", Values(csv, "p", "description"));
                Assert.Equal(Dump(new RowSet(sql.Request!.Fields, sql.Rows.ToList())), Dump(new RowSet(csv.Request!.Fields, csv.Rows.ToList())));
            }
            finally
            {
                _sql.Execute("DROP TABLE IF EXISTS dbo.customers; DROP TABLE IF EXISTS dbo.payment_terms");
            }
        }

        private void Load(string table, string file)
        {
            string[] numbers = { "customer_no", "net_days" };
            RowSource source = RowSource.FromCsv(File.ReadAllText(file, Encoding.UTF8));
            _sql.Execute("DROP TABLE IF EXISTS dbo." + table + "; CREATE TABLE dbo." + table + " ("
                + string.Join(", ", source.Columns.Select(c => c + (numbers.Contains(c) ? " int NULL" : c == "active" ? " bit NULL" : " nvarchar(200) NULL"))) + ")");
            RowSet rows = source.ReadTable(table, table, source.Columns.Select(c => new RowField(new FieldRef(table, c), FieldType.String)).ToArray(), CancellationToken.None);
            foreach (Value[] row in rows.Rows)
                _sql.Execute("INSERT dbo." + table + " VALUES (" + string.Join(", ", row.Select(v => v.IsNull ? "NULL" : "N'" + v.AsString.Replace("'", "''") + "'")) + ")");
        }
    }
}
