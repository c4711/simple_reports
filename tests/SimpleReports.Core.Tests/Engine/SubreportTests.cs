using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.Engine;
using SimpleReports.PageModel;
using SimpleReports.Processing;
using Xunit;
using static SimpleReports.Core.Tests.Engine.EngineKit;

namespace SimpleReports.Core.Tests.Engine
{
    /// <summary>
    /// Subreport instances (spec §3.7, architecture §7.4, WP7): the requests built from the parent's rows, the slices,
    /// isolation of <c>Previous</c>/<c>Next</c>, record numbers and running totals per instance (T-FX-PN, T-DATA-05), and
    /// the in-place layout.
    /// </summary>
    public sealed class SubreportTests
    {
        private const string Fields = @"<Details name=""SD"" height=""12"">"
            + "<Field name=\"art\" x=\"0\" y=\"0\" w=\"20\" h=\"12\" font=\"Liberation Sans\" value=\"{p.art}\"/>"
            + "<Field name=\"prev\" x=\"20\" y=\"0\" w=\"20\" h=\"12\" font=\"Liberation Sans\" value=\"Previous({p.art})\"/>"
            + "<Field name=\"next\" x=\"40\" y=\"0\" w=\"20\" h=\"12\" font=\"Liberation Sans\" value=\"Next({p.art})\"/>"
            + "<Field name=\"rec\" x=\"60\" y=\"0\" w=\"20\" h=\"12\" font=\"Liberation Sans\" value=\"RecordNumber\" format=\"0\"/>"
            + "<Field name=\"rt\" x=\"80\" y=\"0\" w=\"20\" h=\"12\" font=\"Liberation Sans\" value=\"{#qty}\" format=\"0\"/>"
            + "<Field name=\"param\" x=\"100\" y=\"0\" w=\"20\" h=\"12\" font=\"Liberation Sans\" value=\"{?Pm-o.id}\" format=\"0\"/>"
            + "<Field name=\"first\" x=\"120\" y=\"0\" w=\"20\" h=\"12\" font=\"Liberation Sans\" value=\"OnFirstRecord\"/>"
            + "</Details>";

        private const string RunningTotal = @"<RunningTotals><RunningTotal name=""qty"" fn=""sum"" of=""{p.qty}""/></RunningTotals>";

        private static string MainWith(string subreport, string head = "") =>
            Report(head, @"<Details name=""D"" height=""12"">" + Field("id", "{o.id}", w: 40, extra: "format=\"0\"") + subreport + "</Details>");

        private static string Tuples(DataRequest request) =>
            string.Join(" ", request.PartitionValues.Select(t => string.Join(",", t.Select(FilterNode.Literal))));

        // ------------------------------------------------------------------ data

        [Fact]
        public void OneSharedFetchReadsTheRowsOfAllInstances()
        {
            var provider = new Provider(Orders, Positions);
            string xml = MainWith(Subreport(Fields, RunningTotal, selection: "{p.order} = {?Pm-o.id} and {p.qty} < 9"));
            ReportRun run = Run(xml, provider, out List<SectionInstance> bands);

            Assert.Equal(2, provider.Requests.Count);
            DataRequest sub = provider.Requests[1];
            Assert.Equal(new[] { new FieldRef("p", "order") }, sub.PartitionBy);
            Assert.Equal("1 2 3 4 5", Tuples(sub));
            // The link conjunct changes per instance: the partition stands for it. The rest of the selection is offered.
            Assert.Equal(new[] { "{p.qty} < 9" }, sub.Filters.Select(f => f.ToString()));
            Assert.Equal("pos", Assert.Single(run.SubreportFetches).Subreport);

            Assert.Equal(new[] { "x", "y", "z", "null", "u", "v", "w", "null" }, Values(bands, "art"));   // an instance without rows prints once (WP32)
            Assert.Equal(new[] { "1", "1", "1", "2", "3", "4", "4", "5" }, Values(bands, "param"));
        }

        [Fact]
        public void PreviousNextRecordNumbersAndRunningTotalsSeeOnlyTheirInstance()
        {
            ReportRun run = Run(MainWith(Subreport(Fields, RunningTotal)), new Provider(Orders, Positions), out List<SectionInstance> bands);

            // Instances: order 1 (x y z), order 3 (u), order 4 (v w); orders 2 and 5 have no rows
            // and print their details once, as record 1 with nulls (WP32).
            Assert.Equal(new[] { "null", "x", "y", "null", "null", "null", "v", "null" }, Values(bands, "prev"));
            Assert.Equal(new[] { "y", "z", "null", "null", "null", "w", "null", "null" }, Values(bands, "next"));
            Assert.Equal(new[] { "1", "2", "3", "1", "1", "1", "2", "1" }, Values(bands, "rec"));
            Assert.Equal(new[] { "Wahr", "Falsch", "Falsch", "Wahr", "Wahr", "Wahr", "Falsch", "Wahr" }, Values(bands, "first"));
            Assert.Equal(new[] { "1", "3", "6", "null", "4", "5", "11", "null" }, Values(bands, "rt"));   // T-DATA-05: restart per instance

            // Each parent record has its own instance; the parent's own Previous/Next are not affected.
            Assert.Equal(new[] { 3, 0, 1, 2, 0 }, bands.Select(b => b.Subreports.Single().Records.Rows.Count));
            Assert.Equal(5, run.Rows.Count);
        }

        [Fact]
        public void PerInstanceFetchSendsOneRequestPerInstance()
        {
            var provider = new Provider(Orders, Positions);
            Run(MainWith(Subreport(Fields, RunningTotal, attributes: "fetch=\"perInstance\"")), provider, out List<SectionInstance> bands);

            Assert.Equal(6, provider.Requests.Count);
            Assert.Equal(new[] { "1", "2", "3", "4", "5" }, provider.Requests.Skip(1).Select(Tuples));
            Assert.Equal(new[] { "x", "y", "z", "null", "u", "v", "w", "null" }, Values(bands, "art"));   // an instance without rows prints once (WP32)
            Assert.Equal(new[] { "1", "3", "6", "null", "4", "5", "11", "null" }, Values(bands, "rt"));
        }

        [Fact]
        public void InstancesWithTheSameLinkValuesRunOnce()
        {
            string orders = "[{'o.id':1,'o.cust':'A'},{'o.id':1,'o.cust':'B'},{'o.id':null,'o.cust':'C'}]";
            var provider = new Provider(orders, Positions);
            Run(MainWith(Subreport(Fields, RunningTotal)), provider, out List<SectionInstance> bands);

            Assert.Same(bands[0].Subreports[0], bands[1].Subreports[0]);
            Assert.Equal("1", Tuples(provider.Requests[1]));          // null link values are not sent
            Assert.Empty(bands[2].Subreports[0].Records.Rows);         // and match no row
            Assert.Equal(new[] { "x", "y", "z", "x", "y", "z", "null" }, Values(bands, "art"));
        }

        [Fact]
        public void LinkValuesAreComparedAsTheReportCompares()
        {
            // A case-insensitive report: "A" and "a" read the same slice, but each instance gets its own parameter value.
            string sub = @"<Subreport name=""pos"" x=""100"" y=""0"" w=""300"" h=""12"">
        <SubreportLink parentField=""{o.cust}"" parameter=""Pm-o.cust"" field=""{p.art}""/>
        <Parameters><Parameter name=""Pm-o.cust"" type=""string""/></Parameters>" + PositionsData + @"
        <RecordSelection>{p.art} = {?Pm-o.cust}</RecordSelection>
        <Sections><Details name=""SD"" height=""12"">
          <Field name=""v"" x=""0"" y=""0"" w=""100"" h=""12"" font=""Liberation Sans"" value=""{p.art} &amp; '/' &amp; {?Pm-o.cust}""/>
        </Details></Sections></Subreport>";
            string xml = "<Report xmlns=\"urn:simplereports:v1\" name=\"r\"><Page size=\"A4\" margins=\"20 20 20 20\"/><Options caseInsensitiveStrings=\"true\"/>"
                + OrdersData + "<Sections><Details name=\"D\" height=\"12\">" + sub + "</Details></Sections></Report>";
            var provider = new Provider("[{'o.id':1,'o.cust':'X'},{'o.id':2,'o.cust':'x'},{'o.id':3,'o.cust':'z'}]",
                "[{'p.order':1,'p.art':'x','p.qty':1},{'p.order':2,'p.art':'z','p.qty':1}]");
            Run(xml, provider, out List<SectionInstance> bands);

            Assert.Equal("\"X\" \"z\"", Tuples(provider.Requests[1]));   // distinct under the report's comparison
            Assert.Equal(new[] { "x/X", "x/x", "z/z" }, Values(bands, "v"));
        }

        [Fact]
        public void SubreportDataCanComeFromItsOwnProvider()
        {
            string xml = MainWith(Subreport(Fields, RunningTotal));
            var subreports = new Dictionary<string, IDataProvider> { ["POS"] = new InMemoryDataProvider(Json(Positions)) };
            PageModelDocument model = Render(xml, new InMemoryDataProvider(Json(Orders)), subreports);
            Assert.Contains("z", Texts(model, 1));
        }

        [Fact]
        public void SubreportParametersAreSetOnlyByLinks()
        {
            // A host parameter of the same name does not reach the subreport, and an unlinked parameter needs a default.
            string sub = Subreport(Fields, RunningTotal).Replace("<Parameter name=\"Pm-o.id\" type=\"number\"/>",
                "<Parameter name=\"Pm-o.id\" type=\"number\"/><Parameter name=\"free\" type=\"string\"/>");
            RenderResult result = TryRender(MainWith(sub), new Provider(Orders, Positions));
            Assert.Null(result.PageModel);
            Diagnostic error = Assert.Single(result.Diagnostics, d => d.Code == DiagnosticCodes.ParameterWithoutValue);
            Assert.Contains("'free'", error.Message);
            Assert.Contains("SubreportLink", error.Message);
        }

        // ------------------------------------------------------------------ layout

        [Fact]
        public void AnInstanceIsLaidOutInsideItsBoxAndGrowsItsSection()
        {
            string sections = @"<ReportHeader name=""SRH"" height=""12""><Text x=""0"" y=""0"" w=""60"" h=""12"" font=""Liberation Sans"">head</Text></ReportHeader>
          <PageHeader name=""SPH"" height=""12""><Text x=""0"" y=""0"" w=""60"" h=""12"" font=""Liberation Sans"">page head</Text></PageHeader>
          <Details name=""SD"" height=""12""><Field name=""art"" x=""10"" y=""0"" w=""20"" h=""12"" font=""Liberation Sans"" value=""{p.art}""/></Details>
          <PageFooter name=""SPF"" height=""12""><Text x=""0"" y=""0"" w=""60"" h=""12"" font=""Liberation Sans"">page foot</Text></PageFooter>";
            string xml = Report("", @"<Details name=""D"" height=""20"">" + Field("id", "{o.id}", w: 40, extra: "format=\"0\"")
                + Subreport(sections, x: 100, y: 4, h: 12, attributes: "suppressBlank=\"true\"") + "</Details>");
            PageModelDocument model = Render(xml, new Provider("[{'o.id':1},{'o.id':2},{'o.id':4}]", Positions));

            // Order 1: head, the page header once after it, three details, the page footer once at the end.
            Assert.Equal(new[] { "1", "head", "page head", "x", "y", "z", "page foot", "2", "4", "head", "page head", "v", "w", "page foot" }, Texts(model, 1));
            TextItem id1 = Text(model, 1, "1"), head = model.Pages[0].Items.OfType<TextItem>().First(t => t.Text == "head");
            Assert.Equal(id1.Baseline + 4, head.Baseline, 3);                                   // the box's y
            Assert.Equal(20 + 100, head.X, 3);                                                  // the margin plus the box's x
            Assert.Equal(head.X + 10, Text(model, 1, "x").X, 3);
            Assert.Equal(head.Baseline + 24, Text(model, 1, "x").Baseline, 3);

            // A borderless subreport (the default) grows like a growing text: the section ends right at its content (6 sections of 12 pt from y = 4),
            // and the space below its box in the design is not kept (Crystal cases WP26.2 v1 to v6, WP27.1 nb_v3).
            Assert.Equal(id1.Baseline + 76, Text(model, 1, "2").Baseline, 3);
            // Order 2 has no rows: with suppressBlank its instance prints nothing and the section keeps its height.
            Assert.Equal(Text(model, 1, "2").Baseline + 20, Text(model, 1, "4").Baseline, 3);

            // With border="solid", Crystal adds 2 pt below the subreport and draws the border lines around each fragment (WP27.1).
            string bordered = Report("", @"<Details name=""D"" height=""20"">" + Field("id", "{o.id}", w: 40, extra: "format=\"0\"")
                + Subreport(sections, x: 100, y: 4, h: 12, attributes: "suppressBlank=\"true\" border=\"solid\"") + "</Details>");
            PageModelDocument borderedModel = Render(bordered, new Provider("[{'o.id':1},{'o.id':2},{'o.id':4}]", Positions));
            Assert.Equal(Text(borderedModel, 1, "1").Baseline + 78, Text(borderedModel, 1, "2").Baseline, 3);
            Assert.Equal(8, borderedModel.Pages[0].Items.OfType<LineItem>().Count());
        }

        [Fact]
        public void ABlankInstanceWithoutSuppressBlankPrintsItsHeaderAndFooter()
        {
            string sections = @"<ReportHeader name=""SRH"" height=""12""><Conditional property=""suppress"">Count({p.art}) > 0</Conditional>
            <Text x=""0"" y=""0"" w=""60"" h=""12"" font=""Liberation Sans"">none</Text></ReportHeader>"
                + @"<Details name=""SD"" height=""12""><Field name=""art"" x=""0"" y=""0"" w=""20"" h=""12"" font=""Liberation Sans"" value=""{p.art}""/></Details>";
            PageModelDocument model = Render(MainWith(Subreport(sections)), new Provider("[{'o.id':2},{'o.id':3}]", Positions));
            Assert.Equal(new[] { "2", "none", "3", "u" }, Texts(model, 1));
        }

        [Fact]
        public void SubreportsRenderWithoutCapabilityWarnings()
        {
            // WP8 splits subreports across pages (AD19 rule 1): nothing about them is ignored any more.
            RenderResult result = TryRender(MainWith(Subreport(Fields, RunningTotal)), new Provider(Orders, Positions));
            Assert.NotNull(result.PageModel);
            Assert.DoesNotContain(result.Diagnostics, d => d.Code == DiagnosticCodes.NotSupportedYet || d.Code == DiagnosticCodes.IgnoredYet);
        }

        // ------------------------------------------------------------------ definition

        [Fact]
        public void ASubreportInsideASubreportIsRejected()
        {
            string inner = Subreport(Fields, name: "inner").Replace("{o.id}", "{p.order}");
            string xml = MainWith(Subreport(@"<Details name=""SD"" height=""12"">" + inner + "</Details>"));
            var bag = new DiagnosticBag();
            ReportReader.Load(new MemoryStream(Encoding.UTF8.GetBytes(xml)), "r.report.xml", bag);
            Diagnostic error = Assert.Single(bag.Items, d => d.Code == DiagnosticCodes.NestedSubreport);
            Assert.Contains("'inner'", error.Message);
        }

        [Fact]
        public void ValidationChecksTheSubreportsFormulasWithItsLinkParameters()
        {
            string sub = Subreport(Fields + "<ReportFooter height=\"12\">" + "<Field x=\"0\" y=\"0\" w=\"20\" h=\"12\" font=\"Liberation Sans\" value=\"{?Pm-o.id} + 'a'\"/></ReportFooter>", RunningTotal);
            ValidationResult result = Validate(MainWith(sub));
            Assert.Contains(result.Diagnostics, d => d.Code == DiagnosticCodes.TypeMismatch);
            Assert.DoesNotContain(result.Diagnostics, d => d.Code == DiagnosticCodes.UnknownParameter);

            Assert.True(Validate(MainWith(Subreport(Fields, RunningTotal))).IsValid);
        }
    }
}
