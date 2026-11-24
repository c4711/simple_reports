using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using SimpleReports.Data.Sql;
using SimpleReports.Engine;
using SimpleReports.Expressions;
using Xunit;
using static SimpleReports.Data.SqlServer.Tests.SqlKit;

namespace SimpleReports.Data.SqlServer.Tests
{
    /// <summary>
    /// T-SQL-06 – subreport fetch (Q24, architecture §7.4): one query for all instances with <c>IN</c> over ≤ 2,000 link
    /// values, no link predicate above that, one query per instance as the <c>perInstance</c> fallback; the instance slices
    /// equal what a query per instance returns.
    /// </summary>
    [Collection("Sql")]
    [Trait("Category", "Sql")]
    public sealed class SubreportFetchTests
    {
        private static readonly FieldRef InvNo = new FieldRef("pos", "InvNo");
        private static readonly CrystalSemantics CaseInsensitive = new CrystalSemantics(CultureInfo.GetCultureInfo("de-DE"), caseInsensitiveStrings: true);
        private static readonly CrystalSemantics CaseSensitive = new CrystalSemantics(CultureInfo.GetCultureInfo("de-DE"), caseInsensitiveStrings: false);

        private readonly SqlServerFixture _sql;

        public SubreportFetchTests(SqlServerFixture sql) { _sql = sql; }

        private static TableDefinition Positions =>
            Table("position", "pos", ("InvNo", FieldType.Number), ("PosNo", FieldType.Number), ("Article", FieldType.String), ("Price", FieldType.Currency));

        private static DataRequest PositionsOf(IEnumerable<int> invoices, IReadOnlyList<FilterNode>? filters = null) =>
            Request(new[] { Positions }, filters: filters,
                sort: new[] { new SortKey(InvNo, false), new SortKey(new FieldRef("pos", "PosNo"), false) },
                partitionBy: new[] { InvNo },
                partitionValues: invoices.Select(i => new[] { Value.FromNumber(i) }).ToArray());

        private FetchResult Fetch(DataRequest request) => _sql.Connection.Fetch(request, CancellationToken.None);

        /// <summary>One query per instance (<c>fetch="perInstance"</c>): a request with one link tuple.</summary>
        private string PerInstance(int invoice) => Dump(Fetch(PositionsOf(new[] { invoice })).Rows);

        private static string Slice(InstanceSlices slices, int invoice, IReadOnlyList<RowField> fields) =>
            Dump(new RowSet(fields, slices.Slice(new[] { Value.FromNumber(invoice) })));

        [Fact]
        public void OneQueryReadsAllInstancesWithAnInList()
        {
            int[] invoices = Enumerable.Range(1, 50).ToArray();
            DataRequest request = PositionsOf(invoices);
            Assert.Contains("WHERE [pos].[InvNo] IN (@p1, @p2, ", SqlOf(request).Text);
            Assert.EndsWith("@p50) ORDER BY [pos].[InvNo], [pos].[PosNo]", SqlOf(request).Text);

            FetchResult result = Fetch(request);
            Assert.True(result.PartitionFilterApplied);
            Assert.Equal(_sql.Scalar("SELECT COUNT(*) FROM position WHERE InvNo BETWEEN 1 AND 50"), result.Rows.Rows.Count);

            InstanceSlices slices = InstanceSlices.Create(result.Rows, new[] { InvNo }, CaseInsensitive);
            Assert.Equal(invoices.Count(i => i % 4 != 0), slices.Count);   // every 4th invoice has no positions
            foreach (int invoice in invoices)
                Assert.Equal(PerInstance(invoice), Slice(slices, invoice, result.Rows.Fields));
            Assert.Empty(slices.Slice(new[] { Value.FromNumber(4) }));
            Assert.Empty(slices.Slice(new[] { Value.Null }));
        }

        [Fact]
        public void TwoThousandValuesAreTheLimitOfTheInList()
        {
            FetchResult result = Fetch(PositionsOf(Enumerable.Range(1, 2000)));
            Assert.True(result.PartitionFilterApplied);
            Assert.Equal(_sql.Scalar("SELECT COUNT(*) FROM position WHERE InvNo <= 2000"), result.Rows.Rows.Count);

            // Above the limit: no link predicate, all rows; the slices are still right.
            DataRequest request = PositionsOf(Enumerable.Range(1, 2001));
            Assert.DoesNotContain("WHERE", SqlOf(request).Text);
            result = Fetch(request);
            Assert.False(result.PartitionFilterApplied);
            Assert.Equal(_sql.Scalar("SELECT COUNT(*) FROM position"), result.Rows.Rows.Count);
            InstanceSlices slices = InstanceSlices.Create(result.Rows, new[] { InvNo }, CaseInsensitive);
            foreach (int invoice in new[] { 1, 2, 3, 97, 1999, 2001, 2599 })
                Assert.Equal(PerInstance(invoice), Slice(slices, invoice, result.Rows.Fields));
        }

        [Fact]
        public void FiltersAndTheInListShareTheParameters()
        {
            var filter = new CompareFilter(new FieldRef("pos", "Price"), CompareOp.Greater, Value.FromCurrency(50m));
            DataRequest request = PositionsOf(Enumerable.Range(1, 1999), new[] { filter });
            SqlQuery query = SqlOf(request);
            Assert.True(query.PartitionFilterApplied);
            Assert.Equal(new[] { 0 }, query.AppliedFilters);
            Assert.Equal(2000, query.Parameters.Count);

            // One more value does not fit: the filter stays, the link predicate goes.
            query = SqlOf(PositionsOf(Enumerable.Range(1, 2000), new[] { filter }));
            Assert.False(query.PartitionFilterApplied);
            Assert.Equal(new[] { 0 }, query.AppliedFilters);
            Assert.Contains("WHERE [pos].[Price] > @p1 ORDER BY", query.Text);
        }

        [Fact]
        public void SeveralLinkFieldsAndNulls()
        {
            var by = new[] { InvNo, new FieldRef("pos", "PosNo") };
            var tuples = new[]
            {
                new[] { Value.FromNumber(5), Value.FromNumber(1) },
                new[] { Value.FromNumber(7), Value.FromNumber(3) },
                new[] { Value.FromNumber(9), Value.Null },   // a null link value matches no row
            };
            DataRequest request = Request(new[] { Positions }, partitionBy: by, partitionValues: tuples);
            Assert.Contains("WHERE (([pos].[InvNo] = @p1 AND [pos].[PosNo] = @p2) OR ([pos].[InvNo] = @p3 AND [pos].[PosNo] = @p4))", SqlOf(request).Text);
            FetchResult result = Fetch(request);
            Assert.True(result.PartitionFilterApplied);
            Assert.Equal(new[] { "5 1", "7 3" }, result.Rows.Rows.Select(r => FilterNode.Literal(r[0]) + " " + FilterNode.Literal(r[1])).OrderBy(x => x));

            // Only null tuples: nothing to read.
            request = Request(new[] { Positions }, partitionBy: new[] { InvNo }, partitionValues: new[] { new[] { Value.Null } });
            Assert.Contains("WHERE 1 = 0", SqlOf(request).Text);
            Assert.Empty(Fetch(request).Rows.Rows);
        }

        [Fact]
        public void StringLinksSliceWithTheReportsCaseOption()
        {
            // SQL Server's case-insensitive IN returns A1 and a1; the slices follow the subreport's case option (K10).
            var article = new FieldRef("pos", "Article");
            DataRequest request = Request(new[] { Positions }, partitionBy: new[] { article }, partitionValues: new[] { new[] { Value.FromString("a1") } });
            FetchResult result = Fetch(request);
            int all = _sql.Scalar("SELECT COUNT(*) FROM position WHERE Article = N'a1'");
            int lower = _sql.Scalar("SELECT COUNT(*) FROM position WHERE Article COLLATE Latin1_General_CS_AS = N'a1'");
            Assert.True(lower > 0 && all > lower);
            Assert.Equal(all, result.Rows.Rows.Count);

            Assert.Equal(all, InstanceSlices.Create(result.Rows, new[] { article }, CaseInsensitive).Slice(new[] { Value.FromString("a1") }).Count);
            Assert.Equal(lower, InstanceSlices.Create(result.Rows, new[] { article }, CaseSensitive).Slice(new[] { Value.FromString("a1") }).Count);
        }

        /// <summary>A main report over invoices 1..40 with a subreport over their positions (WP7: the band processor's requests).</summary>
        private static Definition.ReportDefinition InvoicesWithPositions(string fetch)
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
      </Table></Data>
      <RecordSelection>{pos.InvNo} = {?Pm-inv.InvNo} and {pos.Article} startswith 'A'</RecordSelection>
      <Sort><By field=""{pos.PosNo}""/></Sort>
      <Sections><Details height=""12""><Field x=""0"" y=""0"" w=""100"" h=""12"" font=""Liberation Sans"" value=""{pos.Article}""/></Details></Sections>
    </Subreport>
  </Details></Sections></Report>";
            var bag = new Diagnostics.DiagnosticBag();
            Definition.ReportDefinition? definition = Definition.ReportReader.Load(new System.IO.MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml)), "sqltest.report.xml", bag);
            Assert.True(definition != null && !bag.HasErrors, string.Join("\n", bag.Items));
            return definition!;
        }

        private static string Instances(List<SectionInstance> bands) =>
            string.Join(" | ", bands.Select(b => string.Join(",", b.Subreports.Single().Records.Rows.Select(r => FilterNode.Literal(r[1]) + FilterNode.Literal(r[2])))));

        [Fact]
        public void TheBandProcessorReadsAllInstancesWithOneQuery()
        {
            ReportRun shared = Run(InvoicesWithPositions("shared"), _sql.Connection);
            List<SectionInstance> bands = shared.Bands();
            var (name, request, result) = Assert.Single(shared.SubreportFetches);
            Assert.Equal("pos", name);
            Assert.True(result.PartitionFilterApplied);
            Assert.Equal(40, request.PartitionValues.Count);
            // The rest of the selection is pushed; Crystal's StartsWith is case-sensitive only in memory (K10).
            Assert.Contains("[pos].[Article] LIKE", SqlOf(request).Text);
            Assert.Equal(40, bands.Count);

            // The same instances as one query per instance.
            ReportRun perInstance = Run(InvoicesWithPositions("perInstance"), _sql.Connection);
            List<SectionInstance> separate = perInstance.Bands();
            Assert.Equal(40, perInstance.SubreportFetches.Count);
            Assert.Equal(Instances(separate), Instances(bands));
            Assert.Equal(_sql.Scalar("SELECT COUNT(*) FROM position WHERE InvNo <= 40 AND Article COLLATE Latin1_General_CS_AS LIKE N'A%'"),
                bands.Sum(b => b.Subreports.Single().Records.Rows.Count));
        }

        [Fact]
        public void SlicesAreIsolatedLists()
        {
            FetchResult result = Fetch(PositionsOf(new[] { 6, 7 }));
            InstanceSlices slices = InstanceSlices.Create(result.Rows, new[] { InvNo }, CaseInsensitive);
            IReadOnlyList<Value[]> six = slices.Slice(new[] { Value.FromNumber(6) });
            IReadOnlyList<Value[]> seven = slices.Slice(new[] { Value.FromNumber(7) });
            // Each instance sees only its own rows: the first row of 7 has no predecessor in its slice (spec §3.7).
            Assert.Equal(new[] { "1", "2" }, six.Select(r => FilterNode.Literal(r[1])));
            Assert.Equal(new[] { "1", "2", "3" }, seven.Select(r => FilterNode.Literal(r[1])));
            Assert.NotSame(six, seven);
        }
    }
}
