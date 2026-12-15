using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SimpleReports.Diagnostics;
using Xunit;
using static SimpleReports.Data.InMemory.Tests.Kit;

namespace SimpleReports.Data.InMemory.Tests
{
    /// <summary>
    /// The in-memory provider (spec Q41, architecture §6.4, AD44) without a database: registration, the equality of link
    /// values, the join tree, partitions, errors. The same rows as SQL Server: InMemoryParityTests (Data.SqlServer.Tests).
    /// </summary>
    public sealed class TableDataProviderTests
    {
        private static TableDataProvider Csv(params (string Name, string Text)[] tables)
        {
            var provider = new TableDataProvider();
            foreach (var (name, text) in tables) provider.RegisterCsv(name, text.Replace("|", "\n"));
            return provider;
        }

        private static readonly TableDefinition A = Table("a", "a", ("id", FieldType.Number));
        private static readonly TableDefinition B = Table("b", "b", ("id", FieldType.Number));

        /// <summary>a.k = b.k with keys of the given types; the ids of the joined rows.</summary>
        private static string Join(string a, FieldType typeA, string b, FieldType typeB, LinkType type = LinkType.Inner, ValueEquality? equality = null)
        {
            DataRequest request = Request(new[] { A, B }, new[] { Link("a.k", "b.k", type) },
                linkFields: new[] { Field("a.k", typeA), Field("b.k", typeB) }, equality: equality);
            return Ids(Csv(("a", "id,k|" + a), ("b", "id,k|" + b)), request);
        }

        // ------------------------------------------------------------------ registration

        [Fact]
        public void EveryAdapterGivesTheSameTable()
        {
            var table = new DataTable("other name");
            table.Columns.Add("Id", typeof(int));
            table.Columns.Add("Name", typeof(string));
            table.Columns.Add("Day", typeof(DateTime));
            table.Rows.Add(1, "x ", new DateTime(2026, 1, 31));
            table.Rows.Add(2, DBNull.Value, DBNull.Value);

            var sources = new Dictionary<string, Action<TableDataProvider>>
            {
                ["DataTable"] = p => p.Register("t", table),
                ["IDataReader"] = p => { using (DataTableReader r = table.CreateDataReader()) p.Register("t", r); },
                ["RowSource"] = p => p.Register("T", RowSource.FromDataTable(table)),
                ["objects"] = p => p.RegisterObjects("t", new[] { new { Id = 1, Name = (string?)"x", Day = (DateTime?)new DateTime(2026, 1, 31) }, new { Id = 2, Name = (string?)null, Day = (DateTime?)null } }),
                ["JSON"] = p => p.RegisterJson("t", "[{\"Id\":1,\"Name\":\"x\",\"Day\":\"2026-01-31\"},{\"Id\":2}]"),
                ["JSON alias.field"] = p => p.RegisterJson("t", "[{\"al.Id\":1,\"al.Name\":\"x\",\"al.Day\":\"2026-01-31\"},{\"al.Id\":2}]"),
                ["CSV"] = p => p.RegisterCsv("dbo.t", "id,NAME,day\n1,x,2026-01-31\n2,,\n"),
                ["CSV table.field"] = p => p.RegisterCsv("t", "t.Day,t.Name,t.Id\n2026-01-31,x,1\n,,2\n"),
            };
            DataRequest request = Request(new[] { Table("t", "al", ("Id", FieldType.Number), ("Name", FieldType.String), ("Day", FieldType.Date)) });
            foreach (var kv in sources)
            {
                var provider = new TableDataProvider();
                kv.Value(provider);
                Assert.Equal(kv.Key + ": 1 \"x\" #2026-01-31#; 2 null null", kv.Key + ": " + Dump(provider, request));
            }
        }

        [Fact]
        public void ADataTableIsCopiedAndRegisteringAgainReplacesIt()
        {
            var table = new DataTable();
            table.Columns.Add("id", typeof(int));
            table.Rows.Add(1);
            var provider = new TableDataProvider();
            provider.Register("a", table);
            table.Rows.Add(2);
            Assert.Equal("1", Dump(provider, Request(new[] { A })));
            provider.Register("DBO.A", table);
            Assert.Equal("1; 2", Dump(provider, Request(new[] { A })));
        }

        [Fact]
        public void ReplacementsNameAnotherRegisteredTable()
        {
            TableDataProvider provider = Csv(("a", "id|1"), ("archive.a", "id|9"));
            Assert.Equal("9", Dump(provider, Request(new[] { A }, replacements: new Dictionary<string, string> { ["A"] = "ARCHIVE.a" })));
            Assert.Equal("1", Dump(provider, Request(new[] { Table("x", "a", ("id", FieldType.Number)) }, replacements: new Dictionary<string, string> { ["x"] = "dbo.a" })));
        }

        // ------------------------------------------------------------------ equality

        [Fact]
        public void ANullNeverMatches()
        {
            Assert.Equal("1-1", Join("1,x|2,", FieldType.String, "1,x|2,", FieldType.String));
            Assert.Equal("1-1; 2-null", Join("1,x|2,", FieldType.String, "1,x|2,", FieldType.String, LinkType.LeftOuter));
            Assert.Equal("1-1", Join("1,\"\"|2,", FieldType.String, "1,\"  \"|2,", FieldType.String));   // the empty string is a value
        }

        [Fact]
        public void StringsFollowTheReportsCaseOptionAndCollation()
        {
            var german = CultureInfo.GetCultureInfo("de-DE");
            const string Left = "1,abc|2,ABC|3,Straße";
            const string Right = "1,\"abc  \"|2,Abc|3,STRASSE";
            Assert.Equal("1-1", Join(Left, FieldType.String, Right, FieldType.String));
            Assert.Equal("1-1", Join(Left, FieldType.String, Right, FieldType.String, equality: new ValueEquality(german, false)));
            Assert.Equal("1-1; 1-2; 2-1; 2-2; 3-3", Join(Left, FieldType.String, Right, FieldType.String, equality: new ValueEquality(german, true)));
        }

        [Fact]
        public void NumbersMatchByValueAcrossIntegerDecimalAndDouble()
        {
            Assert.Equal("1-1; 2-2", Join("1,1|2,0.1|3,1e300", FieldType.Number, "1,1.00|2,0.10|3,7", FieldType.Currency));
            Assert.Equal("1-1; 2-2", Join("1,1|2,0.10", FieldType.Currency, "1,1.0|2,1e-1|3,1e300", FieldType.Number));
            Assert.Equal("1-1; 2-2", Join("1,-0|2,1e300", FieldType.Number, "1,0|2,1e300", FieldType.Number));
        }

        [Fact]
        public void DatesCompareAsStored()
        {
            const string Stamps = "1,2026-01-31|2,2026-01-31T13:05:09|3,2026-01-31 13:05:09.5";
            Assert.Equal("1-1", Join("1,2026-01-31", FieldType.Date, Stamps, FieldType.DateTime));
            Assert.Equal("1-1", Join("1,2026-01-31", FieldType.Date, Stamps, FieldType.Date));   // declared date, stored date-time
            Assert.Equal("2-1; 3-1", Join(Stamps, FieldType.Date, "1,2026-01-31T13:05:09", FieldType.DateTime));   // second resolution (K10)
            Assert.Equal("1-1", Join("1,13:05:09", FieldType.Time, "1,13:05:09|2,13:05", FieldType.Time));
            Assert.Equal("1-1", Join("1,true", FieldType.Boolean, "1,1|2,0", FieldType.Boolean));

            // A date field that is both shown and joined keeps its declared type in the result.
            TableDefinition a = Table("a", "a", ("id", FieldType.Number), ("k", FieldType.Date));
            DataRequest request = Request(new[] { a, B }, new[] { Link("a.k", "b.k") }, linkFields: new[] { Field("a.k", FieldType.Date), Field("b.k", FieldType.DateTime) });
            Assert.Equal("1 #2026-01-31# 1", Dump(Csv(("a", "id,k|1,2026-01-31T13:05:09|2,2026-01-31"), ("b", "id,k|1,2026-01-31T13:05:09")), request));
        }

        [Theory]
        [InlineData(FieldType.String, FieldType.Number)]
        [InlineData(FieldType.Boolean, FieldType.Number)]
        [InlineData(FieldType.Time, FieldType.DateTime)]
        [InlineData(FieldType.Date, FieldType.String)]
        public void FieldsOfDifferentKindsDoNotJoin(FieldType a, FieldType b)
        {
            // Before anything is read: the tables are not even registered.
            DataRequest request = Request(new[] { A, B }, new[] { Link("a.k", "b.k") }, linkFields: new[] { Field("a.k", a), Field("b.k", b) });
            Diagnostic d = Assert.Single(Throws(new TableDataProvider(), request));
            Assert.Equal(DiagnosticCodes.ColumnType, d.Code);
            Assert.Contains("{a.k} → {b.k}", d.Message);

            // Not for a table that is left out (AD41).
            TableDefinition unused = Table("b", "b");
            request = Request(new[] { A, unused }, new[] { new LinkDefinition(Ref("a.k"), Ref("b.k"), LinkType.Inner, false) },
                linkFields: new[] { Field("a.k", a), Field("b.k", b) });
            Assert.Equal("1", Dump(Csv(("a", "id|1")), request));
        }

        [Fact]
        public void AValueEqualityIsConsistentWithItsHashCodes()
        {
            var ci = new ValueEquality(CultureInfo.GetCultureInfo("de-DE"), true);
            Value[] values =
            {
                Value.Null, Value.FromString("a"), Value.FromString("A "), Value.FromString(""), Value.FromNumber(0), Value.FromNumber(-0.0), Value.FromCurrency(0.00m),
                Value.FromNumber(0.1), Value.FromCurrency(0.100m), Value.FromNumber(1e300), Value.FromNumber(double.NaN), Value.FromBoolean(true), Value.FromTime(TimeSpan.Zero),
                Value.FromDate(new DateTime(2026, 1, 31)), Value.FromDateTime(new DateTime(2026, 1, 31, 8, 0, 0)), Value.FromCurrency(decimal.MaxValue),
            };
            foreach (Value x in values)
                foreach (Value y in values)
                {
                    bool equal = ci.Equals(x, y);
                    Assert.Equal(equal, ci.Equals(y, x));
                    if (equal) Assert.Equal(ci.GetHashCode(x), ci.GetHashCode(y));
                    if (x.IsNull || y.IsNull) Assert.False(equal);
                }
            Assert.True(ci.Equals(values[1], values[2]));
            Assert.True(ci.Equals(values[13], values[14]));   // Crystal's equality of a day; a join compares the stored time
        }

        // ------------------------------------------------------------------ joins

        [Fact]
        public void RowsComeInTheFirstTablesOrderThenInTheJoinedTables()
        {
            TableDataProvider provider = Csv(("a", "id,k|3,x|1,y|2,x|4,z"), ("b", "id,k|9,x|8,y|7,x"));
            DataRequest Joined(LinkType type) => Request(new[] { A, B }, new[] { Link("a.k", "b.k", type) },
                linkFields: new[] { Field("a.k", FieldType.String), Field("b.k", FieldType.String) });
            Assert.Equal("3-9; 3-7; 1-8; 2-9; 2-7", Ids(provider, Joined(LinkType.Inner)));
            Assert.Equal("3-9; 3-7; 1-8; 2-9; 2-7; 4-null", Ids(provider, Joined(LinkType.LeftOuter)));
        }

        [Fact]
        public void FieldsComeInModelOrderWhateverTheJoinOrder()
        {
            // The links join c before b.
            TableDefinition[] tables = { A, B, Table("c", "c", ("id", FieldType.Number)) };
            DataRequest request = Request(tables, new[] { Link("a.id", "c.id"), Link("c.b", "b.id", LinkType.LeftOuter) }, linkFields: new[] { Field("c.b", FieldType.Number) });
            Assert.Equal("1 7 1; 2 null 2", Dump(Csv(("a", "id|1|2|3"), ("b", "id|7"), ("c", "id,b|1,7|2,")), request));
        }

        [Fact]
        public void ATableCanBeJoinedTwice()
        {
            TableDefinition[] tables = { Table("p", "child", ("id", FieldType.Number)), Table("p", "parent", ("id", FieldType.Number)) };
            DataRequest request = Request(tables, new[] { Link("child.up", "parent.id", LinkType.LeftOuter) }, linkFields: new[] { Field("child.up", FieldType.Number) });
            Assert.Equal("1 null; 2 1; 3 1; 4 3", Dump(Csv(("p", "id,up|1,|2,1|3,1|4,3")), request));
        }

        [Fact]
        public void LeftOuterLinkRootsAtFromTableEvenWhenToTableIsFirst()
        {
            // Right-hand table B is listed first, but A --leftOuter--> B must keep all rows of A, not B.
            TableDataProvider provider = Csv(("a", "id|1|2"), ("b", "id|1|99"));
            DataRequest request = Request(new[] { B, A }, new[] { Link("a.id", "b.id", LinkType.LeftOuter) });
            Assert.Equal("1 1; null 2", Dump(provider, request));
        }

        [Fact]
        public void LinksThatAreNoTreeAreRejected()
        {
            TableDataProvider provider = Csv(("a", "id|1"), ("b", "id|1"));
            Assert.Equal(DiagnosticCodes.InvalidLinks, Assert.Single(Throws(provider, Request(new[] { A, B }))).Code);
            Assert.Equal(DiagnosticCodes.NoTables, Assert.Single(Throws(provider, Request(new TableDefinition[0]))).Code);
            // A hand-made request that does not know its link field.
            Assert.Equal(DiagnosticCodes.InvalidLinks, Assert.Single(Throws(provider, Request(new[] { A, B }, new[] { Link("a.k", "b.id") }))).Code);
        }

        [Fact]
        public void AJoinIsLinearAndTheRowLimitCountsItsResult()
        {
            var a = new StringBuilder("id|");
            for (int i = 0; i < 20000; i++) a.Append(i.ToString(CultureInfo.InvariantCulture)).Append('|');
            TableDataProvider provider = Csv(("a", a.ToString()), ("b", a.ToString()));
            Stopwatch watch = Stopwatch.StartNew();
            DataRequest request = Request(new[] { A, B }, new[] { Link("a.id", "b.id") });
            Assert.Equal(20000, provider.Fetch(request, CancellationToken.None).Rows.Rows.Count);
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), watch.Elapsed.ToString());   // 4·10⁸ comparisons otherwise

            // A large table joined to few rows is within the limit; a large result is not.
            provider.RegisterCsv("b", "id\n5\n6\n");
            Assert.Equal("5 5; 6 6", Dump(provider, Request(new[] { A, B }, new[] { Link("a.id", "b.id") }, rowLimit: 2)));
            Diagnostic d = Assert.Single(Throws(provider, Request(new[] { A, B }, new[] { Link("a.id", "b.id") }, rowLimit: 1)));
            Assert.Equal(DiagnosticCodes.RowLimit, d.Code);
        }

        [Fact]
        public void CancellationStopsAFetch()
        {
            using (var cancelled = new CancellationTokenSource())
            {
                cancelled.Cancel();
                Assert.Throws<OperationCanceledException>(() => Csv(("a", "id|1")).Fetch(Request(new[] { A }), cancelled.Token));
            }
        }

        // ------------------------------------------------------------------ subreports

        [Fact]
        public void APartitionKeepsTheRowsOfTheParentsLinkValues()
        {
            TableDataProvider provider = Csv(("a", "id,k|1,x|2,X|3,y|4,|5,x"));
            TableDefinition a = Table("a", "a", ("id", FieldType.Number), ("k", FieldType.String));
            FetchResult Fetch(ValueEquality equality, params Value[] keys) => provider.Fetch(
                Request(new[] { a }, partitionBy: new[] { Ref("a.k") }, partitionValues: keys.Select(k => new[] { k }).ToArray(), equality: equality), CancellationToken.None);
            string Rows(FetchResult r) => string.Join(" ", r.Rows.Rows.Select(x => FilterNode.Literal(x[0])));

            FetchResult result = Fetch(ValueEquality.Invariant, Value.FromString("x "), Value.Null);
            Assert.True(result.PartitionFilterApplied);
            Assert.Empty(result.AppliedFilters);
            Assert.Equal("1 5", Rows(result));
            Assert.Equal("1 2 5", Rows(Fetch(new ValueEquality(CultureInfo.InvariantCulture, true), Value.FromString("x"))));
            Assert.Equal("", Rows(Fetch(ValueEquality.Invariant)));
            Assert.True(Fetch(ValueEquality.Invariant).PartitionFilterApplied);
            Assert.Equal("", Rows(Fetch(ValueEquality.Invariant, Value.FromNumber(1))));   // another kind matches nothing
            Assert.False(provider.Fetch(Request(new[] { a }), CancellationToken.None).PartitionFilterApplied);
        }

        // ------------------------------------------------------------------ errors

        [Fact]
        public void AllMissingTablesAndColumnsAreReportedAtOnce()
        {
            TableDefinition[] tables = { Table("a", "x", ("id", FieldType.Number), ("gone", FieldType.Number)), Table("b", "y", ("id", FieldType.Number)), Table("b", "z", ("id", FieldType.Number)) };
            DataRequest request = Request(tables, new[] { Link("x.id", "y.id"), Link("x.k", "z.id") }, linkFields: new[] { Field("x.k", FieldType.Number) });
            IReadOnlyList<Diagnostic> errors = Throws(Csv(("a", "id,other|1,2")), request);
            Assert.Equal(new[]
            {
                "SR3020 The table 'a' has no column 'gone' for {x.gone}. Its columns: id, other.",
                "SR3020 The table 'a' has no column 'k' for {x.k}. Its columns: id, other.",
                "SR3020 No data is registered for table 'b'. Registered tables: a.",
            }, errors.Select(e => e.Code + " " + e.Message));
        }

        [Fact]
        public void AValueThatDoesNotConvertNamesTheTable()
        {
            Diagnostic d = Assert.Single(Throws(Csv(("a", "id|1|x")), Request(new[] { A })));
            Assert.Equal(DiagnosticCodes.DataConversion, d.Code);
            Assert.StartsWith("In table 'a': Row 2, column 'id': \"x\" is not a number", d.Message);
        }

        [Fact]
        public void AnEmptyJsonArrayIsATableWithoutRows()
        {
            var provider = new TableDataProvider();
            provider.RegisterJson("a", "[{\"id\":1}]");
            provider.RegisterJson("b", "[]");
            Assert.Equal("1 null", Dump(provider, Request(new[] { A, B }, new[] { Link("a.id", "b.id", LinkType.LeftOuter) })));
        }

        [Fact]
        public void BadArgumentsAreRejected()
        {
            var provider = new TableDataProvider();
            Assert.Throws<ArgumentException>(() => provider.RegisterCsv(" ", "a\n"));
            Assert.Throws<ArgumentNullException>(() => provider.Register("a", (RowSource)null!));
            Assert.Throws<ArgumentNullException>(() => provider.Register("a", (DataTable)null!));
            Assert.Throws<ArgumentNullException>(() => provider.Fetch(null!, CancellationToken.None));
        }

        [Fact]
        public void OneProviderServesSeveralThreads()
        {
            TableDataProvider provider = Csv(("a", "id|1|2|3"), ("b", "id|1|3"));
            DataRequest request = Request(new[] { A, B }, new[] { Link("a.id", "b.id") });
            Parallel.For(0, 200, i =>
            {
                if (i % 10 == 0) provider.RegisterCsv("t" + i.ToString(CultureInfo.InvariantCulture), "id\n1\n");
                RowSet rows = provider.Fetch(request, CancellationToken.None).Rows;
                rows.Rows[0][0] = Value.Null;   // the engine converts nulls in place: every fetch has rows of its own
            });
            Assert.Equal("1 1; 3 3", Dump(provider, request));
        }
    }
}
