using System.Collections.Generic;
using System.Linq;
using System.Threading;
using SimpleReports.Data.Sql;
using SimpleReports.Definition;
using SimpleReports.Engine;
using Xunit;
using static SimpleReports.Data.SqlServer.Tests.SqlKit;

namespace SimpleReports.Data.SqlServer.Tests
{
    /// <summary>
    /// T-SQL-01 – generated SQL for inner and left outer joins, aliases, used columns only, unenforced unused tables left
    /// out (architecture §7.2, AD41): the SQL text, and its execution against an independent query.
    /// </summary>
    [Collection("Sql")]
    [Trait("Category", "Sql")]
    public sealed class JoinTests
    {
        private const string Invoices = @"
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

        private readonly SqlServerFixture _sql;

        public JoinTests(SqlServerFixture sql) { _sql = sql; }

        private ReportRun RunReport(string data, string[] shown, string head = "")
        {
            ReportDefinition report = Report(data, shown, head: head);
            return Run(report, _sql.Connection);
        }

        [Fact]
        public void InnerAndLeftOuterJoinsSelectOnlyTheUsedColumns()
        {
            string data = Invoices + Positions + @"
<Link from=""inv.CustNo"" to=""cu.CustNo"" type=""leftOuter""/>
<Link from=""inv.InvNo"" to=""pos.InvNo""/>";
            ReportRun run = RunReport(data, new[] { "{inv.InvNo}", "{cu.Name}", "{pos.Article}" },
                @"<Sort><By field=""{inv.InvNo}""/><By field=""{pos.PosNo}""/></Sort>");

            Assert.Equal(
                "SELECT [inv].[InvNo] AS [inv.InvNo], [cu].[Name] AS [cu.Name], [pos].[PosNo] AS [pos.PosNo], [pos].[Article] AS [pos.Article] " +
                "FROM [invoice] AS [inv] LEFT OUTER JOIN [customer] AS [cu] ON [inv].[CustNo] = [cu].[CustNo] " +
                "INNER JOIN [position] AS [pos] ON [inv].[InvNo] = [pos].[InvNo] " +
                "ORDER BY [inv].[InvNo], [pos].[PosNo]",
                SqlOf(run.Request!).Text);

            int expected = _sql.Scalar("SELECT COUNT(*) FROM invoice i LEFT JOIN customer c ON i.CustNo = c.CustNo JOIN position p ON p.InvNo = i.InvNo");
            Assert.Equal(expected, run.Rows.Count);
            // Left outer: invoices without a customer (every 13th, and customer 6 which does not exist) keep their rows.
            int withoutCustomer = _sql.Scalar("SELECT COUNT(*) FROM invoice i LEFT JOIN customer c ON i.CustNo = c.CustNo JOIN position p ON p.InvNo = i.InvNo WHERE c.CustNo IS NULL");
            Assert.True(withoutCustomer > 0);
            Assert.Equal(withoutCustomer, Values(run, "cu", "Name").Count(v => v == "null"));
            Assert.Equal(_sql.Column("SELECT TOP 5 p.Article FROM invoice i JOIN position p ON p.InvNo = i.InvNo ORDER BY i.InvNo, p.PosNo"),
                Values(run, "pos", "Article").Take(5).Select(v => v.Trim('"')).ToList());
        }

        [Fact]
        public void AnInnerJoinFiltersAndRepeatsRows()
        {
            string data = Invoices + Notes + @"
<Link from=""inv.CustNo"" to=""cu.CustNo""/>
<Link from=""cu.CustNo"" to=""nt.CustNo""/>";
            ReportRun run = RunReport(data, new[] { "{inv.InvNo}" });
            // Enforced (the default): the note table is joined although none of its fields is used.
            Assert.Contains("INNER JOIN [note] AS [nt] ON [cu].[CustNo] = [nt].[CustNo]", SqlOf(run.Request!).Text);
            Assert.Equal(_sql.Scalar("SELECT COUNT(*) FROM invoice i JOIN customer c ON i.CustNo = c.CustNo JOIN note n ON n.CustNo = c.CustNo"), run.Rows.Count);
        }

        [Fact]
        public void UnenforcedTablesWithoutUsedFieldsAreLeftOut()
        {
            // Crystal's "Not Enforced" link: note and customer contribute no field, so both are left out (customer only
            // once note, which is joined through it, is gone).
            string data = Invoices + Notes + @"
<Link from=""inv.CustNo"" to=""cu.CustNo"" enforced=""false""/>
<Link from=""cu.CustNo"" to=""nt.CustNo"" enforced=""false""/>";
            ReportRun run = RunReport(data, new[] { "{inv.InvNo}" });
            Assert.Equal("SELECT [inv].[InvNo] AS [inv.InvNo] FROM [invoice] AS [inv]", SqlOf(run.Request!).Text);
            Assert.Equal(_sql.Scalar("SELECT COUNT(*) FROM invoice"), run.Rows.Count);

            // A used field keeps its table, and every table it is joined through.
            run = RunReport(data, new[] { "{inv.InvNo}", "{nt.Text}" });
            Assert.Equal(
                "SELECT [inv].[InvNo] AS [inv.InvNo], [nt].[Text] AS [nt.Text] FROM [invoice] AS [inv] " +
                "INNER JOIN [customer] AS [cu] ON [inv].[CustNo] = [cu].[CustNo] INNER JOIN [note] AS [nt] ON [cu].[CustNo] = [nt].[CustNo]",
                SqlOf(run.Request!).Text);
            Assert.Equal(_sql.Scalar("SELECT COUNT(*) FROM invoice i JOIN customer c ON i.CustNo = c.CustNo JOIN note n ON n.CustNo = c.CustNo"), run.Rows.Count);

            // A field used only by the record selection also counts.
            run = Run(Report(data, new[] { "{inv.InvNo}" }), _sql.Connection, "{cu.Country} = 'DE'");
            Assert.Contains("INNER JOIN [customer] AS [cu]", SqlOf(run.Request!).Text);
            Assert.DoesNotContain("[note]", SqlOf(run.Request!).Text);
        }

        [Fact]
        public void LeftOuterLinkRootsAtFromTableEvenWhenToTableIsFirst()
        {
            // WP25: Crystal's Table list can put the right-hand table (customer) before the left-hand table (invoice).
            // JoinPlan must root on the left-hand side of leftOuter links so the join is not reversed, and still drop
            // unused unenforced tables (AD41).
            string customerFirst = @"
<Table name=""customer"" alias=""cu"">
  <Field name=""CustNo"" type=""number""/>
  <Field name=""Name"" type=""string""/>
</Table>
<Table name=""invoice"" alias=""inv"">
  <Field name=""InvNo"" type=""number""/>
  <Field name=""CustNo"" type=""number""/>
</Table>" + Notes + @"
<Link from=""nt.CustNo"" to=""inv.CustNo"" enforced=""false""/>
<Link from=""inv.CustNo"" to=""cu.CustNo"" type=""leftOuter""/>";
            ReportRun run = RunReport(customerFirst, new[] { "{inv.InvNo}", "{cu.Name}" });
            Assert.Equal(
                "SELECT [cu].[Name] AS [cu.Name], [inv].[InvNo] AS [inv.InvNo] " +
                "FROM [invoice] AS [inv] LEFT OUTER JOIN [customer] AS [cu] ON [inv].[CustNo] = [cu].[CustNo]",
                SqlOf(run.Request!).Text);
            Assert.Equal(_sql.Scalar("SELECT COUNT(*) FROM invoice i LEFT JOIN customer c ON i.CustNo = c.CustNo"), run.Rows.Count);
        }

        [Fact]
        public void ALinkOverTwoFieldPairsFromTwoTablesIsOneJoin()
        {
            string data = Invoices + Positions + @"
<Table name=""discount"" alias=""disc"">
  <Field name=""Article"" type=""string""/>
  <Field name=""Country"" type=""string""/>
  <Field name=""Pct"" type=""number""/>
</Table>
<Link from=""inv.CustNo"" to=""cu.CustNo""/>
<Link from=""inv.InvNo"" to=""pos.InvNo""/>
<Link from=""pos.Article"" to=""disc.Article""/>
<Link from=""cu.Country"" to=""disc.Country""/>";
            ReportRun run = RunReport(data, new[] { "{inv.InvNo}", "{pos.Article}", "{disc.Pct}" });
            Assert.EndsWith(
                "FROM [invoice] AS [inv] INNER JOIN [customer] AS [cu] ON [inv].[CustNo] = [cu].[CustNo] " +
                "INNER JOIN [position] AS [pos] ON [inv].[InvNo] = [pos].[InvNo] " +
                "INNER JOIN [discount] AS [disc] ON [pos].[Article] = [disc].[Article] AND [cu].[Country] = [disc].[Country]",
                SqlOf(run.Request!).Text);
            int expected = _sql.Scalar("SELECT COUNT(*) FROM invoice i JOIN customer c ON i.CustNo = c.CustNo JOIN position p ON p.InvNo = i.InvNo " +
                "JOIN discount d ON d.Article = p.Article AND d.Country = c.Country");
            Assert.True(expected > 0);
            Assert.Equal(expected, run.Rows.Count);
        }

        [Fact]
        public void NamesWithBlanksAndBracketsAreQuoted()
        {
            DataRequest request = Request(new[] { Table("dbo.order notes", "on", ("Id", FieldType.Number), ("Note]x", FieldType.String)) },
                sort: new[] { new SortKey(new FieldRef("on", "Id"), false) });
            Assert.Equal("SELECT [on].[Id] AS [on.Id], [on].[Note]]x] AS [on.Note]]x] FROM [dbo].[order notes] AS [on] ORDER BY [on].[Id]", SqlOf(request).Text);
            Assert.Equal(new[] { "1 \"one\"", "2 null" },
                _sql.Connection.Fetch(request, CancellationToken.None).Rows.Rows.Select(r => FilterNode.Literal(r[0]) + " " + FilterNode.Literal(r[1])));
        }

        [Fact]
        public void TheRowLimitStopsReading()
        {
            DataRequest request = Request(new[] { Table("position", "pos", ("InvNo", FieldType.Number)) }, rowLimit: 10);
            var ex = Throws(() => _sql.Connection.Fetch(request, CancellationToken.None));
            Assert.Equal("SR3010", Assert.Single(ex.Diagnostics).Code);
        }

        [Fact]
        public void AReportWithoutUsedFieldsStillCountsRows()
        {
            ReportDefinition report = Report(Invoices.Substring(0, Invoices.IndexOf("<Table name=\"customer\"", System.StringComparison.Ordinal)), new string[0]);
            ReportRun run = Run(report, _sql.Connection);
            Assert.Equal("SELECT 1 AS [sr_dummy] FROM [invoice] AS [inv]", SqlOf(run.Request!).Text);
            Assert.Equal(_sql.Scalar("SELECT COUNT(*) FROM invoice"), run.Rows.Count);
        }
    }
}
