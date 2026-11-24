using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Xunit;
using static SimpleReports.Data.SqlServer.Tests.SqlKit;

namespace SimpleReports.Data.SqlServer.Tests
{
    /// <summary>
    /// T-SQL-08 – <c>System.Data.SqlClient</c> (net48) and <c>Microsoft.Data.SqlClient</c> (net10.0) give identical row
    /// sets. Both runs compare a canonical dump (kinds, literals and the exact bits of every double) with the same
    /// committed file, tests/sql/golden/rowsets.txt; a difference writes the actual dump next to TestResults.
    /// </summary>
    [Collection("Sql")]
    [Trait("Category", "Sql")]
    public sealed class ProviderParityTests
    {
        private readonly SqlServerFixture _sql;

        public ProviderParityTests(SqlServerFixture sql) { _sql = sql; }

        private IEnumerable<(string Name, DataRequest Request)> Requests()
        {
            var id = new FieldRef("ty", "id");
            foreach (var kv in TSqlDialect.TypeMapping.OrderBy(kv => kv.Key))
                foreach (string sqlType in kv.Value)
                    yield return ("types c_" + sqlType + " as " + kv.Key.ToString().ToLowerInvariant(),
                        Request(new[] { Table("types", "ty", ("id", FieldType.Number), ("c_" + sqlType, kv.Key)) }, sort: new[] { new SortKey(id, false) }));

            yield return ("K10 table T", Request(
                new[] { Table("T", "T", ("id", FieldType.Number), ("s", FieldType.String), ("n", FieldType.Number), ("i", FieldType.Number),
                    ("c", FieldType.Currency), ("d", FieldType.DateTime), ("dt", FieldType.Date), ("b", FieldType.Boolean)) },
                sort: new[] { new SortKey(new FieldRef("T", "id"), false) }));

            yield return ("invoices with customers and positions 1-60", Request(
                new[]
                {
                    Table("invoice", "inv", ("InvNo", FieldType.Number), ("InvDate", FieldType.DateTime), ("Total", FieldType.Currency), ("Ref", FieldType.String)),
                    Table("customer", "cu", ("Name", FieldType.String), ("Country", FieldType.String)),
                    Table("position", "pos", ("PosNo", FieldType.Number), ("Article", FieldType.String), ("Price", FieldType.Number)),
                },
                new[]
                {
                    new LinkDefinition(new FieldRef("inv", "CustNo"), new FieldRef("cu", "CustNo"), LinkType.LeftOuter),
                    new LinkDefinition(new FieldRef("inv", "InvNo"), new FieldRef("pos", "InvNo"), LinkType.LeftOuter),
                },
                filters: new FilterNode[] { new RangeFilter(new FieldRef("inv", "InvNo"), Value.FromNumber(1), Value.FromNumber(60), true, true) },
                sort: new[] { new SortKey(new FieldRef("inv", "InvNo"), false), new SortKey(new FieldRef("pos", "PosNo"), false) }));
        }

        [Fact]
        public void BothProvidersGiveTheGoldenRowSets()
        {
            var dump = new StringBuilder();
            foreach (var (name, request) in Requests())
            {
                dump.Append("== ").Append(name).Append('\n');
                dump.Append(Dump(_sql.Connection.Fetch(request, CancellationToken.None).Rows)).Append('\n');
            }
            string actual = dump.ToString();

            string golden = Path.Combine(SimpleReports.Tests.TestPaths.Root, "tests", "sql", "golden", "rowsets.txt");
            string expected = File.Exists(golden) ? File.ReadAllText(golden, Encoding.UTF8).Replace("\r\n", "\n") : "";
            if (expected != actual)
            {
                string outDir = Path.Combine(SimpleReports.Tests.TestPaths.Root, "TestResults", "sql");
                Directory.CreateDirectory(outDir);
                string file = Path.Combine(outDir, "rowsets." + SqlServerFixture.Framework + ".txt");
                File.WriteAllText(file, actual, new UTF8Encoding(false));
                Assert.Fail("The row sets differ from " + golden + " (" + SqlServerFixture.Framework + "); actual written to " + file
                    + ". If the difference is intended, review it and copy the file over the golden one.");
            }
        }
    }
}
