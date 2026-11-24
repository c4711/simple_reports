using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.Engine;
using SimpleReports.Expressions;
using Xunit;
using static SimpleReports.Core.Tests.Data.DataKit;

namespace SimpleReports.Core.Tests.Data
{
    /// <summary>
    /// The subreport data contract (architecture §7.4, WP5) without a database: partition requests, instance slices keyed
    /// with Crystal's equality, and the unenforced-link flag of &lt;Data&gt;. The SQL side is T-SQL-06.
    /// </summary>
    public sealed class SubreportDataTests
    {
        private static readonly CrystalSemantics CaseInsensitive = new CrystalSemantics(German, caseInsensitiveStrings: true);
        private static readonly CrystalSemantics CaseSensitive = new CrystalSemantics(German, caseInsensitiveStrings: false);

        private static readonly FieldRef K = new FieldRef("t", "k");

        private static RowSet Rows(params Value[] keys) =>
            new RowSet(new[] { new RowField(K, FieldType.String), new RowField(new FieldRef("t", "n"), FieldType.Number) },
                keys.Select((k, i) => new[] { k, Value.FromNumber(i) }).ToArray());

        private static string Numbers(IReadOnlyList<Value[]> slice) => string.Join(" ", slice.Select(r => FilterNode.Literal(r[1])));

        [Fact]
        public void SlicesFollowCrystalsEquality()
        {
            RowSet rows = Rows(Value.FromString("Straße"), Value.FromString("abc"), Value.FromString("Strasse"), Value.FromString("ABC"),
                Value.Null, Value.FromString("abc  "), Value.FromString("x"));

            InstanceSlices ci = InstanceSlices.Create(rows, new[] { K }, CaseInsensitive);
            Assert.Equal("1 3 5", Numbers(ci.Slice(new[] { Value.FromString("Abc") })));
            Assert.Equal("0 2", Numbers(ci.Slice(new[] { Value.FromString("STRASSE") })));   // ß = ss (K10)
            Assert.Equal(3, ci.Count);                                                       // the null row is in no slice
            Assert.Empty(ci.Slice(new[] { Value.Null }));
            Assert.Empty(ci.Slice(new[] { Value.FromString("y") }));

            InstanceSlices cs = InstanceSlices.Create(rows, new[] { K }, CaseSensitive);
            Assert.Equal("1 5", Numbers(cs.Slice(new[] { Value.FromString("abc") })));     // trailing blanks are ignored
            Assert.Equal("3", Numbers(cs.Slice(new[] { Value.FromString("ABC") })));
        }

        [Fact]
        public void NumbersCurrencyAndDatesMatchAcrossKinds()
        {
            var fields = new[] { new RowField(K, FieldType.Number), new RowField(new FieldRef("t", "n"), FieldType.Number) };
            var rows = new RowSet(fields, new[]
            {
                new[] { Value.FromNumber(1.1), Value.FromNumber(0) },
                new[] { Value.FromCurrency(1.10m), Value.FromNumber(1) },
                new[] { Value.FromNumber(2), Value.FromNumber(2) },
            });
            InstanceSlices slices = InstanceSlices.Create(rows, new[] { K }, CaseInsensitive);
            Assert.Equal("0 1", Numbers(slices.Slice(new[] { Value.FromCurrency(1.1m) })));
            Assert.Equal("2", Numbers(slices.Slice(new[] { Value.FromCurrency(2m) })));

            // A Date key matches DateTime rows of that day (DateTime = Date compares the date part, K8).
            var dates = new RowSet(fields, new[]
            {
                new[] { Value.FromDateTime(new DateTime(2026, 1, 31, 13, 5, 9)), Value.FromNumber(0) },
                new[] { Value.FromDateTime(new DateTime(2026, 2, 1)), Value.FromNumber(1) },
            });
            Assert.Equal("0", Numbers(InstanceSlices.Create(dates, new[] { K }, CaseInsensitive).Slice(new[] { Value.FromDate(new DateTime(2026, 1, 31)) })));
        }

        [Fact]
        public void HashCodesAgreeWithEquality()
        {
            var pairs = new[]
            {
                (Value.FromString("ABC"), Value.FromString("abc")),
                (Value.FromString("Straße"), Value.FromString("Strasse")),
                (Value.FromString("é"), Value.FromString("é")),
                (Value.FromString("abc   "), Value.FromString("abc")),
                (Value.FromNumber(3), Value.FromCurrency(3.000m)),
                (Value.FromDate(new DateTime(2026, 1, 31)), Value.FromDateTime(new DateTime(2026, 1, 31, 23, 59, 59))),
            };
            foreach (var (a, b) in pairs)
            {
                Assert.True(CaseInsensitive.Equal(a, b), a + " = " + b);
                Assert.Equal(CaseInsensitive.HashCode(a), CaseInsensitive.HashCode(b));
            }
            Assert.NotEqual(CaseSensitive.HashCode(Value.FromString("ABC")), CaseSensitive.HashCode(Value.FromString("abc")));
        }

        [Fact]
        public void DistinctKeysDropNullsAndDuplicates()
        {
            var tuples = new[]
            {
                new[] { Value.FromString("a"), Value.FromNumber(1) },
                new[] { Value.FromString("A"), Value.FromNumber(1) },
                new[] { Value.FromString("a"), Value.Null },
                new[] { Value.FromString("b"), Value.FromCurrency(1m) },
                new[] { Value.FromString("b"), Value.FromNumber(1) },
            };
            Assert.Equal(new[] { "\"a\" 1", "\"b\" $1" },
                InstanceSlices.DistinctKeys(tuples, CaseInsensitive).Select(t => FilterNode.Literal(t[0]) + " " + FilterNode.Literal(t[1])));
            Assert.Equal(3, InstanceSlices.DistinctKeys(tuples, CaseSensitive).Count);
        }

        [Fact]
        public void APartitionRequestIsValidated()
        {
            var model = new DataModel(new[] { new TableDefinition("t", "t", new[] { new FieldDefinition("k", FieldType.String) }) }, Array.Empty<LinkDefinition>());
            var none = new Dictionary<string, string>();
            var request = new DataRequest(model, none, Array.Empty<FilterNode>(), Array.Empty<SimpleReports.Data.SortKey>(), 10, new[] { K }, new[] { new[] { Value.FromString("a") } });
            Assert.Equal(new[] { K }, request.PartitionBy);

            Assert.Throws<ArgumentException>(() => new DataRequest(model, none, Array.Empty<FilterNode>(), Array.Empty<SimpleReports.Data.SortKey>(), 10,
                new[] { new FieldRef("t", "other") }, Array.Empty<Value[]>()));
            Assert.Throws<ArgumentException>(() => new DataRequest(model, none, Array.Empty<FilterNode>(), Array.Empty<SimpleReports.Data.SortKey>(), 10,
                new[] { K }, new[] { new[] { Value.FromString("a"), Value.FromString("b") } }));

            // A main-report request has no partition; providers that do not partition report so.
            var main = new DataRequest(model, none, Array.Empty<FilterNode>(), Array.Empty<SimpleReports.Data.SortKey>(), 10);
            Assert.Empty(main.PartitionBy);
            Assert.Empty(main.PartitionValues);
            Assert.False(new InMemoryDataProvider(RowSource.FromCsv("t.k\na\n")).Fetch(request, System.Threading.CancellationToken.None).PartitionFilterApplied);
        }

        [Fact]
        public void LinksAreEnforcedUnlessTheyHaveEnforcedFalse()
        {
            string xml = @"<Report xmlns=""urn:simplereports:v1"" name=""r""><Page size=""A4""/>
  <Data>
    <Table name=""a""><Field name=""k"" type=""number""/></Table>
    <Table name=""b""><Field name=""k"" type=""number""/></Table>
    <Table name=""c""><Field name=""k"" type=""number""/></Table>
    <Link from=""a.k"" to=""b.k""/>
    <Link from=""a.k"" to=""c.k"" type=""leftOuter"" enforced=""false""/>
  </Data>
  <Sections><Details height=""10""/></Sections></Report>";
            var bag = new SimpleReports.Diagnostics.DiagnosticBag();
            ReportDefinition? report = ReportReader.Load(new System.IO.MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml)), "r.report.xml", bag);
            Assert.False(bag.HasErrors, string.Join("\n", bag.Items));
            Assert.Equal(new[] { true, false }, report!.Data.Links.Select(l => l.Enforced));
            Assert.Equal(LinkType.LeftOuter, report.Data.Links[1].Type);
        }
    }
}
