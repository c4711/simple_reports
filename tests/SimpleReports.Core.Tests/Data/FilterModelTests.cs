using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.Engine;
using Xunit;
using static SimpleReports.Core.Tests.Data.DataKit;

namespace SimpleReports.Core.Tests.Data
{
    /// <summary>T-DATA-09: the filter model Core offers to providers (AD13) and the in-memory re-check (AD33, K10).</summary>
    public sealed class FilterModelTests
    {
        private const string Head = @"<Formulas><Formula name=""f"" type=""number"">{t.n}</Formula></Formulas>";
        private const string Parameters = @"<Parameters><Parameter name=""p"" type=""number"" default=""3""/><Parameter name=""e"" type=""number""/></Parameters>";

        private static readonly ReportDefinition Definition = Report(Head, parameters: Parameters);

        private static IReadOnlyList<string> Offered(string selection)
        {
            var provider = new CapturingProvider(Empty);
            ReportRun? run = Execute(Definition, provider, out DiagnosticBag bag, selection, new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) { ["e"] = null });
            Assert.True(run != null, string.Join("\n", bag.Items));
            return provider.Request!.Filters.Select(f => f.ToString()).ToList();
        }

        [Theory]
        [InlineData("{t.n} = 5 and {t.s} = 'a'", "{t.n} = 5", "{t.s} = \"a\"")]
        [InlineData("5 < {t.n}", "{t.n} > 5")]
        [InlineData("{t.n} = {?p}", "{t.n} = 3")]
        [InlineData("{t.n} > 2 * {?p} + 1", "{t.n} > 7")]
        [InlineData("{t.c} >= 10.5", "{t.c} >= 10.5")]
        [InlineData("{t.n} in [1, 2, 3]", "{t.n} in [1, 2, 3]")]
        [InlineData("{t.n} in 1 to 5", "{t.n} in 1 to 5")]
        [InlineData("{t.n} in 1 _to_ 5", "{t.n} in 1 _to_ 5")]
        [InlineData("{t.n} in [1, 5 to 7]", "{t.n} = 1 or {t.n} in 5 to 7")]
        [InlineData("{t.s} startswith 'ab'", "{t.s} startswith \"ab\"")]
        [InlineData("{t.s} like 'a*b?'", "{t.s} like \"a*b?\"")]
        [InlineData("IsNull({t.s})", "IsNull({t.s})")]
        [InlineData("not IsNull({t.s}) and {t.b}", "not (IsNull({t.s}))", "{t.b} = true")]
        [InlineData("not {t.b}", "not ({t.b} = true)")]
        [InlineData("{t.b} = false", "{t.b} = false")]
        [InlineData("not ({t.n} > 0)", "not ({t.n} > 0)")]
        [InlineData("({t.n} = 1 or {t.n} = 2) or {t.s} = 'x'", "{t.n} = 1 or {t.n} = 2 or {t.s} = \"x\"")]
        [InlineData("{t.n} = 1 and ({t.s} = 'x' or {t.g} = 'y')", "{t.n} = 1", "{t.s} = \"x\" or {t.g} = \"y\"")]
        [InlineData("{t.n} > 1 and Len({t.s}) > 2", "{t.n} > 1")]
        public void OffersWhatCrystalPushes(string selection, params string[] expected)
        {
            Assert.Equal(expected, Offered(selection));
        }

        [Theory]
        // K10: a Date is a day range, a DateTime a one-second range; constants such as Date(…) and CurrentDate are evaluated.
        [InlineData("{t.d} = #2026-01-31#", "{t.d} in #2026-01-31 00:00:00# to_ #2026-02-01 00:00:00#")]
        [InlineData("{t.d} <> #2026-01-31 13:00:00#", "{t.d} < #2026-01-31 00:00:00# or {t.d} >= #2026-02-01 00:00:00#")]
        [InlineData("{t.d} <= Date(2026, 1, 31)", "{t.d} < #2026-02-01 00:00:00#")]
        [InlineData("{t.d} < CurrentDate", "{t.d} < #2026-11-23 00:00:00#")]
        [InlineData("{t.dt} = #2026-01-31 10:00:00#", "{t.dt} in #2026-01-31 10:00:00# to_ #2026-01-31 10:00:01#")]
        [InlineData("{t.dt} > #2026-01-31 10:00:00#", "{t.dt} >= #2026-01-31 10:00:01#")]
        [InlineData("{t.dt} >= Date(2026, 1, 31)", "{t.dt} >= #2026-01-31 00:00:00#")]
        [InlineData("{t.dt} <= Date(2026, 1, 31)", "{t.dt} < #2026-02-01 00:00:00#")]
        [InlineData("{t.d} in Date(2026, 1, 1) to Date(2026, 1, 31)", "{t.d} in #2026-01-01 00:00:00# to_ #2026-02-01 00:00:00#")]
        [InlineData("{t.d} in Date(2026, 1, 1) _to_ Date(2026, 1, 31)", "{t.d} in #2026-01-02 00:00:00# to_ #2026-01-31 00:00:00#")]
        [InlineData("{t.dt} in [#2026-01-31 10:00:00#, Date(2026, 2, 1)]",
            "{t.dt} in #2026-01-31 10:00:00# to_ #2026-01-31 10:00:01# or {t.dt} in #2026-02-01 00:00:00# to_ #2026-02-02 00:00:00#")]
        public void DatesBecomeRanges(string selection, string expected)
        {
            Assert.Equal(new[] { expected }, Offered(selection));
        }

        [Theory]
        [InlineData("Trim({t.s}) = 'a'")]                       // function on the field
        [InlineData("{t.n} * 2 > 3")]                           // arithmetic on the field
        [InlineData("{@f} = 1")]                                // formula
        [InlineData("{t.n} = {t.m}")]                           // field against field
        [InlineData("{t.s} in 'abc'")]                          // substring test
        [InlineData("if {t.b} then {t.n} > 1 else true")]
        [InlineData("{t.n} > 1 or Len({t.s}) > 2")]            // or with a part that is not offered
        [InlineData("{t.n} = {?e}")]                            // null parameter
        [InlineData("RecordNumber > 1")]
        public void OffersNothingElse(string selection)
        {
            Assert.Empty(Offered(selection));
        }

        // ------------------------------------------------------------------ the re-check (AD33)

        private static readonly RowSource Rows = Json("["
            + "{'t.g':'x','t.s':'abc','t.n':1,'t.c':1.5,'t.b':true,'t.d':'2026-01-31','t.dt':'2026-01-31T10:00:00'},"
            + "{'t.g':'y','t.s':'ABC','t.n':2,'t.c':10.5,'t.b':false,'t.d':'2026-02-01','t.dt':'2026-01-31T10:00:00.400'},"
            + "{'t.g':'x','t.s':'abd','t.n':5,'t.c':null,'t.b':null,'t.d':'2026-01-30','t.dt':'2026-02-01T00:00:00'},"
            + "{'t.g':null,'t.s':null,'t.n':null,'t.c':20,'t.b':true,'t.d':null,'t.dt':null},"
            + "{'t.g':'y','t.s':'a%b','t.n':7,'t.c':0,'t.b':false,'t.d':'2026-01-31','t.dt':'2026-01-31T23:59:59'},"
            + "{'t.g':'z','t.s':'Straße','t.n':6,'t.c':5,'t.b':true,'t.d':'2026-12-31','t.dt':'2025-12-31T12:00:00'}]");

        public static IEnumerable<object[]> Selections() => new[]
        {
            "{t.n} = 5 and {t.s} = 'abd'", "{t.n} in [1, 5 to 7]", "{t.s} startswith 'ab'", "{t.s} like 'a?c'", "{t.s} like '*%*'",
            "IsNull({t.s}) or {t.b}", "not {t.b}", "not ({t.n} > 1)", "{t.c} >= 10.5", "{t.d} = #2026-01-31#", "{t.d} <> Date(2026, 1, 31)",
            "{t.dt} = #2026-01-31 10:00:00#", "{t.dt} <= Date(2026, 1, 31)", "{t.d} in Date(2026, 1, 1) _to_ Date(2026, 1, 31)",
            "{t.n} > 1 and Len({t.s}) > 3", "{t.s} = 'Strasse'", "{t.n} <> 2", "{t.g} in ['x', 'z'] and not IsNull({t.n})",
        }.Select(s => new object[] { s });

        [Theory]
        [MemberData(nameof(Selections))]
        public void APushingProviderAndOneThatPushesNothingGiveTheSameRows(string selection)
        {
            // A provider that applies every filter with the formula's own semantics returns more or the same rows; the in-memory
            // check reduces both to the formula's rows. Every filter here must be one the provider can apply.
            var pushing = new FilteringProvider(Rows, CultureInfo.GetCultureInfo("de-DE").CompareInfo, CompareOptions.None);
            ReportRun? run = Execute(Report(Head, Field("s", "{t.n}"), parameters: Parameters), pushing, out DiagnosticBag bag, selection, new Dictionary<string, object?> { ["e"] = null });
            Assert.True(run != null, string.Join("\n", bag.Items));
            Assert.True(pushing.Applied > 0, "nothing was pushed for " + selection);
            Assert.True(pushing.Returned < 6 || selection.Contains("Len"), "the filter removed nothing for " + selection);

            ReportRun plain = Execute(Report(Head, Field("s", "{t.n}"), parameters: Parameters), Rows, selection, new Dictionary<string, object?> { ["e"] = null });
            Assert.Equal(Column(plain, "s"), Column(run!, "s"));
        }

        [Fact]
        public void TheDatabaseSemanticsOfPushedFiltersShowAsInCrystal()
        {
            // K10 §2: a case-sensitive report on a case-insensitive database loses "ABC" under <>, because the database's
            // WHERE drops it before the formula sees it. The engine reproduces that (AD33); the plain provider does not push.
            const string selection = "{t.s} <> 'abc'";
            var database = new FilteringProvider(Rows, CultureInfo.InvariantCulture.CompareInfo, CompareOptions.IgnoreCase);
            ReportRun? run = Execute(Report(Head, Field("s", "{t.s}"), parameters: Parameters), database, out DiagnosticBag bag, selection, new Dictionary<string, object?> { ["e"] = null });
            Assert.True(run != null, string.Join("\n", bag.Items));
            Assert.Equal(new[] { "\"abd\"", "\"a%b\"", "\"Straße\"" }, Column(run!, "s"));

            ReportRun plain = Execute(Report(Head, Field("s", "{t.s}"), parameters: Parameters), Rows, selection, new Dictionary<string, object?> { ["e"] = null });
            Assert.Equal(new[] { "\"ABC\"", "\"abd\"", "\"a%b\"", "\"Straße\"" }, Column(plain, "s"));
        }

        /// <summary>A provider that applies the offered filters in memory with SQL's three-valued logic and a given string comparison.</summary>
        private sealed class FilteringProvider : IDataProvider
        {
            private readonly InMemoryDataProvider _inner;
            private readonly CompareInfo _compare;
            private readonly CompareOptions _options;

            public FilteringProvider(RowSource rows, CompareInfo compare, CompareOptions options)
            {
                _inner = new InMemoryDataProvider(rows);
                _compare = compare;
                _options = options;
            }

            public int Applied { get; private set; }
            public int Returned { get; private set; }

            public FetchResult Fetch(DataRequest request, CancellationToken cancellationToken)
            {
                RowSet all = _inner.Fetch(request, cancellationToken).Rows;
                Applied = request.Filters.Count;
                List<Value[]> rows = all.Rows.Where(r => request.Filters.All(f => Evaluate(f, r, all) == true)).ToList();
                Returned = rows.Count;
                return new FetchResult(new RowSet(all.Fields, rows), Enumerable.Range(0, request.Filters.Count).ToArray());
            }

            private bool? Evaluate(FilterNode filter, Value[] row, RowSet set)
            {
                switch (filter)
                {
                    case AndFilter and:
                        {
                            var parts = and.Operands.Select(o => Evaluate(o, row, set)).ToList();
                            return parts.Any(p => p == false) ? false : parts.Any(p => p == null) ? (bool?)null : true;
                        }
                    case OrFilter or:
                        {
                            var parts = or.Operands.Select(o => Evaluate(o, row, set)).ToList();
                            return parts.Any(p => p == true) ? true : parts.Any(p => p == null) ? (bool?)null : false;
                        }
                    case NotFilter not:
                        return !Evaluate(not.Operand, row, set);
                    case IsNullFilter isNull:
                        return row[set.IndexOf(isNull.Field)].IsNull;
                }

                Value v = row[set.IndexOf(Field(filter))];
                if (v.IsNull) return null;
                switch (filter)
                {
                    case CompareFilter c:
                        {
                            int r = Compare(v, c.Value);
                            switch (c.Op)
                            {
                                case CompareOp.Equal: return r == 0;
                                case CompareOp.NotEqual: return r != 0;
                                case CompareOp.Less: return r < 0;
                                case CompareOp.LessOrEqual: return r <= 0;
                                case CompareOp.Greater: return r > 0;
                                default: return r >= 0;
                            }
                        }
                    case InFilter i:
                        return i.Values.Any(x => Compare(v, x) == 0);
                    case RangeFilter range:
                        {
                            int low = Compare(v, range.Low), high = Compare(v, range.High);
                            return (range.LowInclusive ? low >= 0 : low > 0) && (range.HighInclusive ? high <= 0 : high < 0);
                        }
                    case StartsWithFilter s:
                        return _compare.IsPrefix(v.AsString, s.Prefix, _options);
                    case LikeFilter like:
                        {
                            string pattern = "^" + string.Concat(like.Pattern.Select(ch => ch == '*' ? ".*" : ch == '?' ? "." : Regex.Escape(ch.ToString()))) + "$";
                            return Regex.IsMatch(v.AsString, pattern, (_options & CompareOptions.IgnoreCase) != 0 ? RegexOptions.IgnoreCase : RegexOptions.None);
                        }
                    default:
                        throw new InvalidOperationException(filter.GetType().Name);
                }
            }

            private static FieldRef Field(FilterNode filter)
            {
                switch (filter)
                {
                    case CompareFilter c: return c.Field;
                    case InFilter i: return i.Field;
                    case RangeFilter r: return r.Field;
                    case StartsWithFilter s: return s.Field;
                    case LikeFilter l: return l.Field;
                    default: throw new InvalidOperationException(filter.GetType().Name);
                }
            }

            private int Compare(Value a, Value b)
            {
                if (a.Kind == ValueKind.String) return _compare.Compare(a.AsString, b.AsString, _options);
                if (a.IsNumeric) return a.AsCurrency.CompareTo(b.AsCurrency);
                if (a.Kind == ValueKind.Boolean) return a.AsBoolean.CompareTo(b.AsBoolean);
                return a.AsDateTime.CompareTo(b.AsDateTime);
            }
        }
    }
}
