using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.Engine;
using SimpleReports.PageModel;
using SimpleReports.Processing;
using SimpleReports.Tests;
using Xunit;
using static SimpleReports.Core.Tests.Data.DataKit;

namespace SimpleReports.Core.Tests.Data
{
    /// <summary>T-DATA-02…08: sort, groups, summaries, running totals, record selection, row limit, parameters.</summary>
    public sealed class DataPhaseTests
    {
        // ------------------------------------------------------------------ T-DATA-02 sorting

        [Fact]
        public void GroupKeysSortBeforeTheRecordSort()
        {
            ReportDefinition report = Report(@"<Groups><Group name=""G"" on=""{t.g}""/></Groups><Sort><By field=""{t.n}"" direction=""desc""/></Sort>", Field("s", "{t.s}"));
            ReportRun run = Execute(report, Json("[{'t.g':'b','t.n':1,'t.s':'b1'},{'t.g':'a','t.n':1,'t.s':'a1'},{'t.g':'b','t.n':3,'t.s':'b3'},{'t.g':'a','t.n':2,'t.s':'a2'}]"));
            Assert.Equal(new[] { "\"a2\"", "\"a1\"", "\"b3\"", "\"b1\"" }, Column(run, "s"));
        }

        [Fact]
        public void SortIsStableOverSeveralKeysWithNullsFirst()
        {
            ReportDefinition report = Report(@"<Sort><By field=""{t.g}""/><By field=""{t.n}""/></Sort>", Field("s", "{t.s}"));
            ReportRun run = Execute(report, Json("[{'t.g':'x','t.n':2,'t.s':'1'},{'t.g':'x','t.n':1,'t.s':'2'},{'t.g':null,'t.n':5,'t.s':'3'},{'t.g':'x','t.n':2,'t.s':'4'},"
                + "{'t.g':'x','t.n':null,'t.s':'5'},{'t.g':'x','t.n':2,'t.s':'6'}]"));
            // Nulls sort first; rows with equal keys keep the order the provider returned (AD6, RK25).
            Assert.Equal(new[] { "\"3\"", "\"5\"", "\"2\"", "\"1\"", "\"4\"", "\"6\"" }, Column(run, "s"));

            report = Report(@"<Sort><By field=""{t.n}"" direction=""desc""/></Sort>", Field("s", "{t.s}"));
            run = Execute(report, Json("[{'t.n':null,'t.s':'null'},{'t.n':1,'t.s':'1'},{'t.n':2,'t.s':'2'}]"));
            Assert.Equal(new[] { "\"2\"", "\"1\"", "\"null\"" }, Column(run, "s"));
        }

        [Fact]
        public void StringsSortWithTheCultureCollation()
        {
            // K8/K9: the culture's collation (NLS), not ordinal: "a" < "ä" < "B" < "c"; ß = ss keeps the fetched order.
            ReportDefinition report = Report(@"<Sort><By field=""{t.s}""/></Sort>", Field("s", "{t.s}"));
            ReportRun run = Execute(report, Json("[{'t.s':'c'},{'t.s':'Straße'},{'t.s':'B'},{'t.s':'ä'},{'t.s':'Strasse'},{'t.s':'a'}]"));
            Assert.Equal(new[] { "\"a\"", "\"ä\"", "\"B\"", "\"c\"", "\"Straße\"", "\"Strasse\"" }, Column(run, "s"));
        }

        // ------------------------------------------------------------------ T-DATA-03 groups

        [Fact]
        public void GroupsStartOnAnyChangeAndAChangeOutsideRestartsTheInnerLevels()
        {
            ReportDefinition report = Report(@"<Groups><Group name=""G1"" on=""{t.g}""/><Group name=""G2"" on=""{t.h}""/></Groups>", Field("s", "{t.s}"));
            ReportRun run = Execute(report, Json("[{'t.g':'a','t.h':'x','t.s':'1'},{'t.g':'a','t.h':'x','t.s':'2'},{'t.g':'a','t.h':'y','t.s':'3'},{'t.g':'b','t.h':'y','t.s':'4'}]"));
            Assert.Equal(new[] { true, false, false, true }, run.Data.GroupStart[0]);
            Assert.Equal(new[] { true, false, true, true }, run.Data.GroupStart[1]);
        }

        [Fact]
        public void FiveNestedLevelsSingleRowGroupsAndNoRows()
        {
            const string groups = @"<Groups><Group name=""G1"" on=""{t.g}""/><Group name=""G2"" on=""{t.h}""/><Group name=""G3"" on=""{t.s}""/>"
                + @"<Group name=""G4"" on=""{t.n}""/><Group name=""G5"" on=""{t.m}""/></Groups>";
            ReportDefinition report = Report(groups, Field("cnt", "Count({t.m}, {t.m})"));
            ReportRun run = Execute(report, Json("[{'t.g':'a','t.h':'x','t.s':'s','t.n':1,'t.m':1},{'t.g':'a','t.h':'x','t.s':'s','t.n':1,'t.m':2},{'t.g':'a','t.h':'x','t.s':'s','t.n':2,'t.m':2}]"));
            Assert.Equal(new[] { true, false, false }, run.Data.GroupStart[0]);
            Assert.Equal(new[] { true, false, true }, run.Data.GroupStart[3]);
            Assert.Equal(new[] { true, true, true }, run.Data.GroupStart[4]);
            Assert.Equal(new[] { "1", "1", "1" }, Column(run, "cnt"));

            run = Execute(report, Empty);
            Assert.Empty(run.Rows);
            Assert.All(run.Data.GroupStart, level => Assert.Empty(level));
            Assert.Equal(-1, Assert.Single(run.Bands(), b => b.Section.Kind == SectionKind.Details).Row);   // once, without a record (WP32)
        }

        [Fact]
        public void GroupingFollowsStringEqualityAndTheCaseOption()
        {
            // K8: ß = ss always; "abc" = "ABC" only with caseInsensitiveStrings.
            const string groups = @"<Groups><Group name=""G"" on=""{t.s}""/></Groups>";
            RowSource rows = Json("[{'t.s':'Strasse'},{'t.s':'Straße'},{'t.s':'abc'},{'t.s':'ABC'}]");
            ReportRun run = Execute(Report(groups, Field("s", "{t.s}")), rows);
            Assert.Equal(new[] { "\"abc\"", "\"ABC\"", "\"Strasse\"", "\"Straße\"" }, Column(run, "s"));
            Assert.Equal(new[] { true, true, true, false }, run.Data.GroupStart[0]);

            run = Execute(Report(groups, Field("s", "{t.s}"), @"<Options caseInsensitiveStrings=""true""/>"), rows);
            Assert.Equal(new[] { true, false, true, false }, run.Data.GroupStart[0]);
        }

        // ------------------------------------------------------------------ T-DATA-04 summaries

        [Fact]
        public void ImplicitSummariesEqualDeclaredOnes()
        {
            const string head = @"<Groups><Group name=""G"" on=""{t.g}""/></Groups>"
                + @"<Summaries><Summary name=""GS"" fn=""sum"" of=""{t.n}"" scope=""G""/><Summary name=""RS"" fn=""average"" of=""{t.c}"" scope=""report""/></Summaries>";
            string fields = Field("imp", "Sum({t.n}, {t.g})") + Field("decl", "{#GS}") + Field("cnt", "Count({t.n}, {t.g})") + Field("avg", "Average({t.n}, {t.g})")
                + Field("min", "Minimum({t.n}, {t.g})") + Field("max", "Maximum({t.n}, {t.g})") + Field("tot", "Sum({t.n})") + Field("cur", "Sum({t.c}, {t.g})")
                + Field("ravg", "{#RS}") + Field("rimp", "Average({t.c})");
            ReportRun run = Execute(Report(head, fields), Json("[{'t.g':'a','t.n':1,'t.c':1.5},{'t.g':'a','t.n':null,'t.c':2},{'t.g':'a','t.n':5,'t.c':null},{'t.g':'b','t.n':-2,'t.c':0.25}]"));

            Assert.Equal(new[] { "6", "6", "6", "-2" }, Column(run, "imp"));
            Assert.Equal(Column(run, "imp"), Column(run, "decl"));
            Assert.Equal(new[] { "2", "2", "2", "1" }, Column(run, "cnt"));          // nulls are skipped
            Assert.Equal(new[] { "3", "3", "3", "-2" }, Column(run, "avg"));
            Assert.Equal(new[] { "1", "1", "1", "-2" }, Column(run, "min"));
            Assert.Equal(new[] { "5", "5", "5", "-2" }, Column(run, "max"));
            Assert.Equal(new[] { "4", "4", "4", "4" }, Column(run, "tot"));
            Assert.Equal(new[] { "$3.5", "$3.5", "$3.5", "$0.25" }, Column(run, "cur"));  // currency stays currency
            Assert.Equal(Column(run, "rimp"), Column(run, "ravg"));
            Assert.Equal("$1.25", Column(run, "ravg")[0]);
        }

        [Fact]
        public void SummariesPerInstanceOfAGroupOnAFormula()
        {
            // WP13: host reports total over a group on a formula, Sum({t.n}, {@key}).
            ReportDefinition report = Report(@"<Formulas><Formula name=""key"" type=""string"">Left({t.g}, 1)</Formula></Formulas><Groups><Group name=""G"" on=""{@Key}""/></Groups>"
                + @"<Summaries><Summary name=""GS"" fn=""sum"" of=""{t.n}"" scope=""G""/></Summaries>", Field("implicit", "Sum({t.n}, {@key})") + Field("declared", "{#GS}"));
            ReportRun run = Execute(report, Json("[{'t.g':'a1','t.n':1},{'t.g':'a2','t.n':2},{'t.g':'b1','t.n':4}]"));
            Assert.Equal(new[] { "3", "3", "4" }, Column(run, "implicit"));
            Assert.Equal(new[] { "3", "3", "4" }, Column(run, "declared"));

            report = Report(@"<Formulas><Formula name=""key"" type=""string"">Left({t.g}, 1)</Formula></Formulas><Groups><Group name=""G"" on=""{t.g}""/></Groups>", Field("f", "Sum({t.n}, {@key})"));
            Execute(report, new InMemoryDataProvider(Json("[{'t.g':'a1','t.n':1}]")), out DiagnosticBag bag);
            Assert.Contains(bag.Items, d => d.Code == "SR1106" && d.Message.Contains("{@key}"));
        }

        [Fact]
        public void GroupHeadersShowTheSameSummaryAsTheFooters()
        {
            string body = @"<Page size=""A4"" margins=""20 20 20 20""/>" + DataKit.Data + @"
  <Groups><Group name=""G"" on=""{t.g}""/></Groups>
  <Sections>
    <GroupHeader group=""G"" height=""12"">" + Field("h", "Sum({t.n}, {t.g})").Replace("/>", " format=\"0\"/>") + @"</GroupHeader>
    <Details height=""12"" suppress=""true""/>
    <GroupFooter group=""G"" height=""12"">" + Field("f", "Sum({t.n}, {t.g})").Replace("/>", " format=\"0\"/>") + @"</GroupFooter>
  </Sections>";
            PageModelDocument model = Render(body, Json("[{'t.g':'a','t.n':1},{'t.g':'a','t.n':2},{'t.g':'b','t.n':10}]"));
            Assert.Equal(new[] { "3", "3", "10", "10" }, model.Pages[0].Items.OfType<TextItem>().Select(t => t.Text));
        }

        // ------------------------------------------------------------------ T-DATA-05 running totals

        [Fact]
        public void RunningTotalsEvaluateAndReset()
        {
            const string head = @"<Groups><Group name=""G"" on=""{t.g}""/></Groups><RunningTotals>"
                + @"<RunningTotal name=""sumG"" fn=""sum"" of=""{t.n}"" reset=""group"" resetGroup=""G""/>"
                + @"<RunningTotal name=""cntBig"" fn=""count"" of=""{t.n}"" evaluate=""formula"" evaluateFormula=""{t.n} &gt; 1""/>"
                + @"<RunningTotal name=""maxH"" fn=""maximum"" of=""{t.n}"" reset=""change"" resetOn=""{t.h}""/>"
                + @"<RunningTotal name=""avgAll"" fn=""average"" of=""{t.c}""/>"
                + @"<RunningTotal name=""sumOnChange"" fn=""sum"" of=""{t.n}"" evaluate=""change"" evaluateOn=""{t.h}"" reset=""formula"" resetFormula=""{t.s} = 'r'""/>"
                + "</RunningTotals>";
            string fields = Field("sumG", "{#sumG}") + Field("cntBig", "{#cntBig}") + Field("maxH", "{#maxH}") + Field("avgAll", "{#avgAll}") + Field("soc", "{#sumOnChange}");
            ReportRun run = Execute(Report(head, fields), Json("[{'t.g':'a','t.h':'x','t.n':1,'t.c':1},{'t.g':'a','t.h':'x','t.n':3,'t.c':2},{'t.g':'a','t.h':'y','t.n':2,'t.c':3,'t.s':'r'},"
                + "{'t.g':'b','t.h':'y','t.n':5,'t.c':4},{'t.g':'b','t.h':'z','t.n':4,'t.c':5}]"));

            Assert.Equal(new[] { "1", "4", "6", "5", "9" }, Column(run, "sumG"));
            Assert.Equal(new[] { "0", "1", "2", "3", "4" }, Column(run, "cntBig"));
            Assert.Equal(new[] { "1", "3", "2", "5", "4" }, Column(run, "maxH"));
            Assert.Equal(new[] { "$1", "$1.5", "$2", "$2.5", "$3" }, Column(run, "avgAll"));
            // Evaluated on the first record and where {t.h} changes (rows 3 and 5); reset where {t.s} = 'r' (row 3) before evaluating.
            Assert.Equal(new[] { "1", "1", "2", "2", "6" }, Column(run, "soc"));
        }

        /// <summary>
        /// T-DATA-10 (WP26.2, measured on a host report in Crystal): a running total that has evaluated no record is null for
        /// sum, maximum, minimum and average, and 0 for count; with "convert other nulls to default" it is 0, also for IsNull.
        /// </summary>
        [Theory]
        [InlineData(false, new[] { "null", "0", "null", "null", "null" })]
        [InlineData(true, new[] { "0", "0", "0", "0", "0" })]
        public void RunningTotalsOverNoEvaluatedRecord(bool convertOtherNulls, string[] expected)
        {
            string[] functions = { "sum", "count", "maximum", "minimum", "average" };
            string head = "<RunningTotals>" + string.Concat(functions.Select(f =>
                "<RunningTotal name=\"" + f + "\" fn=\"" + f + "\" of=\"{t.n}\" evaluate=\"formula\" evaluateFormula=\"{t.n} &gt; 100\"/>")) + "</RunningTotals>";
            string fields = string.Concat(functions.Select(f => Field(f, "if IsNull({#" + f + "}) then 'null' else ToText({#" + f + "}, 0)")));
            ReportRun run = Execute(Report(head, fields, convertOtherNulls ? "<Options convertOtherNullsToDefault=\"true\"/>" : ""),
                Json("[{'t.n':1},{'t.n':2}]"));
            for (int i = 0; i < functions.Length; i++)
                Assert.Equal(new[] { "\"" + expected[i] + "\"", "\"" + expected[i] + "\"" }, Column(run, functions[i]));
        }

        // ------------------------------------------------------------------ T-DATA-06 record selection

        private static readonly RowSource Numbers = Json("[{'t.n':1,'t.s':'one'},{'t.n':2,'t.s':'two'},{'t.n':3,'t.s':'three'},{'t.n':null,'t.s':'null'},{'t.n':4,'t.s':'four'}]");

        [Theory]
        [InlineData(null, new[] { "\"three\"", "\"four\"" })]                                    // the report's own selection
        [InlineData("{t.n} <= 2", new[] { "\"one\"", "\"two\"" })]                               // host override (H4)
        [InlineData("", new[] { "\"one\"", "\"two\"", "\"three\"", "\"null\"", "\"four\"" })]   // empty override: no selection
        [InlineData("{t.n} > 1 and Len({t.s}) > 3", new[] { "\"three\"", "\"four\"" })]          // residual conjunct in memory
        [InlineData("IsNull({t.n}) or {t.n} = 1", new[] { "\"one\"", "\"null\"" })]
        [InlineData("{t.n} <> 2", new[] { "\"one\"", "\"three\"", "\"four\"" })]                 // a null field makes the selection null: not selected
        public void RecordSelectionIsEvaluatedInMemory(string? selection, string[] expected)
        {
            ReportDefinition report = Report(@"<RecordSelection>{t.n} &gt; 2</RecordSelection>", Field("s", "{t.s}"));
            ReportRun run = Execute(report, Numbers, selection);
            Assert.Equal(expected, Column(run, "s"));
        }

        [Fact]
        public void ConvertNullToDefaultAppliesBeforeTheSelection()
        {
            ReportDefinition report = Report("", Field("s", "{t.s}"), @"<Options convertNullToDefault=""true""/>");
            ReportRun run = Execute(report, Numbers, "{t.n} < 1");
            Assert.Equal(new[] { "\"null\"" }, Column(run, "s"));
        }

        [Theory]
        [InlineData("{t.n} > Previous({t.n})", "The record selection uses Previous/Next")]
        [InlineData("PageNumber > 1", "The record selection uses page numbers")]
        [InlineData("Sum({t.n}) > 1", "The record selection uses a summary")]
        public void DataPhaseFormulasCannotUseLaterValues(string selection, string message)
        {
            // SR2104: the record selection, group and sort keys run before summaries, running totals and pages exist.
            ReportRun? run = Execute(Report(""), new InMemoryDataProvider(Numbers), out DiagnosticBag bag, selection);
            Assert.Null(run);
            Diagnostic d = Assert.Single(bag.Items);
            Assert.Equal(DiagnosticCodes.DataPhaseFormula, d.Code);
            Assert.StartsWith(message, d.Message);

            run = Execute(Report(@"<Groups><Group name=""G"" on=""ToText(PageNumber)""/></Groups>"), new InMemoryDataProvider(Numbers), out bag);
            Assert.Null(run);
            Assert.Equal("Group 'G' uses page numbers, which are only known after the records are selected, sorted and grouped. Use data fields, parameters and functions of them.",
                Assert.Single(bag.Items).Message);
        }

        // ------------------------------------------------------------------ T-DATA-07 row limit and RowCount

        [Fact]
        public void RowLimitAndRowCount()
        {
            string body = @"<Page size=""A4"" margins=""20 20 20 20""/>" + DataKit.Data + @"<RecordSelection>{t.n} &gt; 1</RecordSelection><Sections><Details height=""12""/></Sections>";
            string path = WriteReport(body);
            try
            {
                var limited = new ReportProcessor(new ProcessorOptions(new[] { TestPaths.Fonts }, 4));
                ReportDefinition definition = limited.Load(path);
                RenderResult result = limited.CountRows(definition, new RenderRequest(German, Now), new InMemoryDataProvider(Numbers), CancellationToken.None);
                Diagnostic d = Assert.Single(result.Diagnostics);
                Assert.Equal(DiagnosticCodes.RowLimit, d.Code);
                Assert.Equal("The report reads more than 4 rows (row limit). Narrow the record selection or raise ReportEngineOptions.RowLimit.", d.Message);

                // H8: the rows after the selection, without layout.
                var processor = new ReportProcessor(new ProcessorOptions(new[] { TestPaths.Fonts }, 5));
                result = processor.CountRows(definition, new RenderRequest(German, Now), new InMemoryDataProvider(Numbers), CancellationToken.None);
                Assert.Empty(result.Diagnostics);
                Assert.Null(result.PageModel);
                Assert.Equal(3, result.RowCount);
            }
            finally
            {
                File.Delete(path);
            }
        }

        // ------------------------------------------------------------------ T-DATA-08 parameters

        [Fact]
        public void ParametersByNameAndMissingOnes()
        {
            const string parameters = @"<Parameters><Parameter name=""Min"" type=""number""/><Parameter name=""Label"" type=""string"" default=""x""/></Parameters>";
            ReportDefinition report = Report(@"<RecordSelection>{t.n} &gt;= {?Min}</RecordSelection>", Field("s", "{t.s}") + Field("l", "{?Label}"), parameters: parameters);

            ReportRun run = Execute(report, Numbers, parameters: new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) { ["min"] = 3 });
            Assert.Equal(new[] { "\"three\"", "\"four\"" }, Column(run, "s"));
            Assert.Equal(new[] { "\"x\"", "\"x\"" }, Column(run, "l"));   // the default

            Assert.Null(Execute(report, new InMemoryDataProvider(Numbers), out DiagnosticBag bag));
            Assert.Equal(new[] { DiagnosticCodes.ParameterWithoutValue }, bag.Items.Select(i => i.Code));
            Assert.Equal("Parameter 'Min' has no value and no default.", bag.Items[0].Message);

            Assert.Null(Execute(report, new InMemoryDataProvider(Numbers), out bag, parameters: new Dictionary<string, object?> { ["Min"] = "abc" }));
            Assert.Equal(DiagnosticCodes.ParameterConversion, Assert.Single(bag.Items).Code);

            Assert.Null(Execute(report, new InMemoryDataProvider(Numbers), out bag, parameters: new Dictionary<string, object?> { ["Min"] = 1, ["Max"] = 2 }));
            Assert.Equal(DiagnosticCodes.NoSuchParameter, Assert.Single(bag.Items).Code);
        }

        // ------------------------------------------------------------------ helpers

        private static string WriteReport(string body)
        {
            string path = Path.Combine(Path.GetTempPath(), "sr-data-" + Guid.NewGuid().ToString("N") + ".report.xml");
            File.WriteAllText(path, "<Report xmlns=\"urn:simplereports:v1\" name=\"t\">" + body + "</Report>");
            return path;
        }

        private static PageModelDocument Render(string body, RowSource rows)
        {
            string path = WriteReport(body);
            try
            {
                var processor = new ReportProcessor(new ProcessorOptions(new[] { TestPaths.Fonts }));
                RenderResult result = processor.Render(processor.Load(path), new RenderRequest(German, Now), new InMemoryDataProvider(rows), CancellationToken.None);
                Assert.True(result.PageModel != null, string.Join("\n", result.Diagnostics));
                return result.PageModel!;
            }
            finally
            {
                File.Delete(path);
            }
        }
    }
}
