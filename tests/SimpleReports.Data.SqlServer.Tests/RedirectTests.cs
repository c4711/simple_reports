using System.Collections.Generic;
using System.Linq;
using System.Threading;
using SimpleReports.Definition;
using SimpleReports.Engine;
using Xunit;
using static SimpleReports.Data.SqlServer.Tests.SqlKit;

namespace SimpleReports.Data.SqlServer.Tests
{
    /// <summary>
    /// T-SQL-04 – <c>ReplaceTable</c> (H6) and <c>WithDatabase</c> (H3) on the main report and on subreport requests.
    /// Every request carries the replacements and every fetch connects to the connection's database, so both apply to
    /// each subreport fetch as to the main report (the band processor, WP7, passes the render's replacements on).
    /// </summary>
    [Collection("Sql")]
    [Trait("Category", "Sql")]
    public sealed class RedirectTests
    {
        private const string Data = @"
<Table name=""invoice"" alias=""inv"">
  <Field name=""InvNo"" type=""number""/>
  <Field name=""Ref"" type=""string""/>
</Table>";

        private readonly SqlServerFixture _sql;

        public RedirectTests(SqlServerFixture sql) { _sql = sql; }

        private static DataRequest PositionsOf(IEnumerable<int> invoices, IDictionary<string, string>? replacements = null) =>
            Request(new[] { Table("position", "pos", ("InvNo", FieldType.Number), ("Article", FieldType.String)) },
                replacements: replacements,
                partitionBy: new[] { new FieldRef("pos", "InvNo") },
                partitionValues: invoices.Select(i => new[] { Value.FromNumber(i) }).ToArray());

        [Fact]
        public void ReplaceTableSwapsATableOfTheMainReport()
        {
            ReportDefinition report = Report(Data, new[] { "{inv.InvNo}" }, head: @"<Sort><By field=""{inv.InvNo}""/></Sort>");
            var replacements = new Dictionary<string, string> { ["INVOICE"] = "archive.invoice" };   // table names compare ignoring case
            ReportRun run = Run(report, _sql.Connection, replacements: replacements);
            Assert.Contains("FROM [archive].[invoice] AS [inv]", SqlOf(run.Request!).Text);
            Assert.Equal(new[] { "90001", "90002" }, Values(run, "inv", "InvNo"));

            run = Run(report, _sql.Connection, replacements: new Dictionary<string, string> { ["invoice"] = "invoice_copy" });
            Assert.Equal(10, run.Rows.Count);

            // The definition is unchanged: the next run reads the original table.
            run = Run(report, _sql.Connection);
            Assert.Equal(_sql.Scalar("SELECT COUNT(*) FROM invoice"), run.Rows.Count);
        }

        [Fact]
        public void ReplaceTableAppliesToSubreportRequests()
        {
            DataRequest request = PositionsOf(new[] { 90001, 90002 }, new Dictionary<string, string> { ["position"] = "archive.position" });
            FetchResult result = _sql.Connection.Fetch(request, CancellationToken.None);
            Assert.True(result.PartitionFilterApplied);
            Assert.Equal(new[] { "90001 \"OLD\"", "90002 \"OLD\"" },
                result.Rows.Rows.Select(r => FilterNode.Literal(r[0]) + " " + FilterNode.Literal(r[1])).OrderBy(x => x));
        }

        [Fact]
        public void WithDatabaseRedirectsTheMainReportAndSubreports()
        {
            ReportConnection original = _sql.Connection;
            ReportConnection alt = original.WithDatabase(_sql.AltDatabase);
            Assert.Equal(_sql.AltDatabase, alt.Database);
            Assert.Equal(_sql.Database, original.Database);   // immutable: the original is unchanged
            Assert.Equal(original.Server, alt.Server);

            ReportDefinition report = Report(Data, new[] { "{inv.InvNo}", "{inv.Ref}" }, head: @"<Sort><By field=""{inv.InvNo}""/></Sort>");
            ReportRun run = Run(report, alt);
            Assert.Equal(new[] { "70001", "70002" }, Values(run, "inv", "InvNo"));
            // Table names stay unqualified; the database comes from the connection (§7.2).
            Assert.Contains("FROM [invoice] AS [inv]", SqlOf(run.Request!).Text);

            FetchResult positions = alt.Fetch(PositionsOf(new[] { 70001, 70002, 1 }), CancellationToken.None);
            Assert.Equal(new[] { "\"ALT\"" }, positions.Rows.Rows.Select(r => FilterNode.Literal(r[1])));

            Assert.Equal(_sql.Scalar("SELECT COUNT(*) FROM invoice"), Run(report, original).Rows.Count);
        }

        [Fact]
        public void WithDatabaseAndReplaceTableTogether()
        {
            // The replacement is looked up in the overriding database.
            ReportConnection alt = _sql.Connection.WithDatabase(_sql.AltDatabase);
            ReportDefinition report = Report(Data.Replace("name=\"invoice\"", "name=\"bill\""), new[] { "{inv.InvNo}" });
            ReportRun run = Run(report, alt, replacements: new Dictionary<string, string> { ["bill"] = "dbo.invoice" });
            Assert.Equal(2, run.Rows.Count);
        }
    }
}
