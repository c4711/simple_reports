using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SimpleReports.Definition;
using SimpleReports.Engine;
using Xunit;
using static SimpleReports.Data.SqlServer.Tests.SqlKit;

namespace SimpleReports.Data.SqlServer.Tests
{
    /// <summary>
    /// T-SQL-03 – selection parity (AD33, K10): for each of K10's 63 selection cases and each option set, the rows the
    /// engine selects through <see cref="ReportConnection"/> (pushed WHERE in SQL Server's semantics, then the in-memory
    /// re-check) equal the rows Crystal's record selection printed on the same data (K10/selection.tsv).
    /// </summary>
    [Collection("Sql")]
    [Trait("Category", "Sql")]
    public sealed class SelectionParityTests
    {
        private const string Data = @"
<Table name=""T"" alias=""T"">
  <Field name=""id"" type=""number""/>
  <Field name=""s"" type=""string""/>
  <Field name=""n"" type=""number""/>
  <Field name=""i"" type=""number""/>
  <Field name=""c"" type=""number""/>
  <Field name=""d"" type=""datetime""/>
  <Field name=""dt"" type=""datetime""/>
  <Field name=""b"" type=""boolean""/>
</Table>";

        private static readonly Dictionary<string, string> Options = new Dictionary<string, string>
        {
            ["ci1"] = "<Options caseInsensitiveStrings=\"true\"/>",
            ["ci0"] = "",
            ["nd1"] = "<Options caseInsensitiveStrings=\"true\" convertNullToDefault=\"true\"/>",
            ["todate"] = "<Options caseInsensitiveStrings=\"true\"/>",
        };

        private readonly SqlServerFixture _sql;

        public SelectionParityTests(SqlServerFixture sql) { _sql = sql; }

        public static IEnumerable<object[]> Cases()
        {
            string path = Path.Combine(SimpleReports.Tests.TestPaths.Root, "tests", "SimpleReports.Data.SqlServer.Tests", "K10", "selection.tsv");
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                string[] c = line.Split('\t');
                yield return new object[] { c[0], c[1], c[2], c.Length > 3 ? c[3] : "", c.Length > 4 ? c[4] : null! };
            }
        }

        [Theory]
        [MemberData(nameof(Cases))]
        public void RowsEqualCrystalsRecordSelection(string optionSet, string id, string selection, string expected, string? knownDifference)
        {
            ReportDefinition report = Report(Data, new[] { "{T.id}" }, Options[optionSet]);
            ReportRun run = Run(report, _sql.Connection, selection);

            string actual = string.Join(" ", Values(run, "T", "id").Select(int.Parse).OrderBy(x => x));
            if (knownDifference != null)
            {
                // Pinned, so a change in either direction is noticed.
                Assert.True(knownDifference == actual, optionSet + " " + id + ": known difference expects the engine to select [" + knownDifference + "], it selects [" + actual + "]");
                return;
            }
            Assert.True(expected == actual, optionSet + " " + id + " " + selection + ": Crystal printed [" + expected + "], the engine [" + actual + "]");
        }

        [Fact]
        public void TheCasesArePushedAsCrystalPushesThem()
        {
            // The rows only match if the WHERE is Crystal's (K10 §2): spot-check that the expected filters are offered.
            ReportDefinition report = Report(Data, new[] { "{T.id}" }, Options["ci0"]);
            ReportRun run = Run(report, _sql.Connection, "{T.s} <> \"abc\" and Len({T.s}) > 0");
            Assert.Equal(new[] { "{T.s} <> \"abc\"" }, run.Filters.Select(f => f.ToString()));
            // Case-sensitive report on a case-insensitive database: ABC (2) and Abc (22) are lost to the database's <>,
            // although the formula accepts them, as in Crystal.
            List<string> ids = Values(run, "T", "id");
            Assert.DoesNotContain("2", ids);
            Assert.DoesNotContain("22", ids);
            Assert.Contains("4", ids);
        }
    }
}
