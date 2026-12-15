using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using SimpleReports.Data;
using SimpleReports.PageModel;
using SimpleReports.Processing;
using Xunit;
using static SimpleReports.Core.Tests.Layout.LayoutKit;

namespace SimpleReports.Core.Tests.Layout
{
    /// <summary>
    /// The WP8 layout rules with the repository's Liberation fonts, so they run everywhere (the comparisons with Crystal in
    /// <see cref="CrystalCaseTests"/> need Arial): which text lands on which page.
    /// </summary>
    public sealed class LayoutRuleTests
    {
        private static PageModelDocument Model(string xml, RowSet rows, IDictionary<string, RowSet>? subreports = null) => Render(xml, rows, subreports).PageModel!;

        private static int PageOf(PageModelDocument model, string text) =>
            model.Pages.First(p => p.Items.OfType<TextItem>().Any(t => t.Text == text)).Number;

        /// <summary>The markers of spikes/WP8b_empty in a report header and two sections suppressed by Count = 0 and Count > 0.</summary>
        private static string EmptyMarkers(string prefix) =>
            Section("ReportHeader", prefix + "RH", 600, Text(prefix + "P", 0, 0, 2400, 240, prefix + "RH-PRINTED")
                + Field(prefix + "C", "'" + prefix + "RH-CNT[' & ToText(Count({T.id}), '0') & ']'", 2500, 0, 2400, 240)
                + Field(prefix + "IC", "if IsNull({@cnt}) then '" + prefix + "RH-ISNULL-CNT' else '" + prefix + "RH-NOTNULL-CNT'", 0, 300, 2400, 240)
                + Field(prefix + "IS", "if IsNull({@sum}) then '" + prefix + "RH-ISNULL-SUM' else '" + prefix + "RH-NOTNULL-SUM'", 2500, 300, 2400, 240))
            + Section("ReportHeader", prefix + "EQ", 300, "<Conditional property=\"suppress\">Count({T.id}) = 0</Conditional>"
                + Text(prefix + "EQ", 0, 0, 3000, 240, prefix + "EQ0-PRINTED"))
            + Section("ReportHeader", prefix + "GT", 300, "<Conditional property=\"suppress\">Count({T.id}) &gt; 0</Conditional>"
                + Text(prefix + "GT", 0, 0, 3000, 240, prefix + "GT0-PRINTED"));

        private const string EmptyFormulas = "<Formulas><Formula name=\"cnt\" type=\"number\">Count({T.id})</Formula>"
            + "<Formula name=\"sum\" type=\"number\">Sum({T.id})</Formula></Formulas>";

        [Fact]
        public void SummariesOverNoRowsAreNullAsInCrystal()
        {
            // WP8 follow-up, Crystal cases e01 and e04 (spikes/WP8b_empty): Count and Sum over no rows are null in the
            // report header of a report and of a subreport instance; a null suppress condition counts as false, so the
            // sections with Count = 0 and Count > 0 both print. The CNT[…] text is null as a whole and prints nothing.
            string main = "<Report xmlns=\"urn:simplereports:v1\" name=\"empty\"><Page size=\"Letter\" margins=\"18\"/>" + LayoutKit.Data + EmptyFormulas
                + "<Sections>" + EmptyMarkers("") + Section("Details", "D", 300, "") + "</Sections></Report>";
            List<string> texts = Where(Model(main, Table(0)));
            Assert.Equal(new[] { "1:RH-PRINTED", "1:RH-ISNULL-CNT", "1:RH-ISNULL-SUM", "1:EQ0-PRINTED", "1:GT0-PRINTED" }, texts);

            string sub = "<Subreport name=\"Sub1\" x=\"0\" y=\"15\" w=\"300\" h=\"15\" keepTogether=\"false\">" + LayoutKit.Data + EmptyFormulas
                + "<Sections>" + EmptyMarkers("SUB-") + "</Sections></Subreport>";
            string parent = Frame("empty-sub", Section("Details", "D", 700, Field("D", "'DETAIL ' & ToText({T.id}, '0')", 0, 0, 3000, 240) + sub));
            texts = Where(Model(parent, Table(1), new Dictionary<string, RowSet> { ["Sub1"] = Table(0) }));
            Assert.Equal(new[] { "DETAIL 1", "SUB-RH-PRINTED", "SUB-RH-ISNULL-CNT", "SUB-RH-ISNULL-SUM", "SUB-EQ0-PRINTED", "SUB-GT0-PRINTED" },
                texts.Select(t => t.Substring(2)).Where(t => t.StartsWith("DETAIL", StringComparison.Ordinal) || t.StartsWith("SUB-", StringComparison.Ordinal)));
        }

        [Fact]
        public void TheFormulaDecidesASectionFlagEvenWhenTheDesignSetsIt()
        {
            string body = Section("Details", "Da", 300, "<Conditional property=\"suppress\">{T.id} mod 2 = 0</Conditional>"
                    + Field("Da", "'A' & {T.n}", 0, 0, 3000, 240), "suppress=\"true\"")
                + Section("Details", "Db", 300, "<Conditional property=\"suppress\">// only a comment</Conditional>"
                    + Field("Db", "'B' & {T.n}", 0, 0, 3000, 240), "suppress=\"true\"");
            List<string> texts = Where(Model(Frame("f", body), Table(4)));
            Assert.Equal(new[] { "1:A1", "1:A3" }, texts.Where(t => t.Contains(":A") || t.Contains(":B")));
        }

        [Fact]
        public void ReportHeaderPagesHaveNoPageHeaderAndFooter()
        {
            string details = Section("Details", "D", 300, Field("D", "'DETAIL ' & {T.n}", 0, 0, 3000, 240));
            PageModelDocument model = Model(Frame("rh", details, reportHeader: Text("T", 0, 0, 3000, 240, "TITLE"),
                reportHeaderAttributes: "height=\"20\" newPageAfter=\"true\""), Table(2));
            Assert.Equal(new[] { "1:TITLE", "2:PAGEHEADER", "2:DETAIL 1", "2:DETAIL 2", "2:PAGEFOOTER" }, Where(model));
        }

        [Fact]
        public void KeepGroupTogetherMovesEvenAGroupTallerThanAPage()
        {
            string sections = Section("GroupHeader", "GH", 300, Field("GH", "'GH ' & {T.g}", 0, 0, 3000, 240), "group=\"G\"")
                + Section("Details", "D", 300, Field("D", "{T.txt}", 0, 0, 3000, 240))
                + Section("GroupFooter", "GF", 300, Field("GF", "'GF ' & {T.g}", 0, 0, 3000, 240), "group=\"G\"");
            PageModelDocument model = Model(Frame("g", sections, "<Groups><Group name=\"G\" on=\"{T.g}\" keepTogether=\"true\"/></Groups>"), Grouped(3, 60));
            Assert.Equal(1, PageOf(model, "GH GA"));
            Assert.Equal(2, PageOf(model, "GH GB"));   // 62 sections of 15 pt do not fit any page; the group still starts on a new one
        }

        [Fact]
        public void AreaKeepTogetherMovesAllSubsectionsOfARecord()
        {
            string body = Section("Details", "Da", 300, Field("Da", "'Ra' & {T.n}", 0, 0, 3000, 240), "areaKeepTogether=\"true\"")
                + Section("Details", "Db", 300, Field("Db", "'Rb' & {T.n}", 0, 0, 3000, 240), "areaKeepTogether=\"true\"")
                + Section("Details", "Dc", 300, Field("Dc", "'Rc' & {T.n}", 0, 0, 3000, 240), "areaKeepTogether=\"true\"");
            PageModelDocument model = Model(Frame("a", body), Table(40));
            for (int i = 1; i <= 40; i++)
            {
                string n = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                Assert.True(PageOf(model, "Ra" + n) == PageOf(model, "Rc" + n), "record " + n);
            }
        }

        [Fact]
        public void AnUnderlaySectionDoesNotMoveTheCursor()
        {
            string body = Section("Details", "U", 700, Text("U", 3000, 0, 3000, 240, "UNDER"), "underlay=\"true\"")
                + Section("Details", "D", 300, Text("D", 0, 0, 3000, 240, "OVER"));
            PageModelDocument model = Model(Frame("u", body), Table(1));
            Assert.Equal(Text(model, 1, "UNDER").Baseline, Text(model, 1, "OVER").Baseline, 2);
        }

        [Fact]
        public void AGrowingElementSplitsLineByLineUnlessItKeepsTogether()
        {
            string Body(bool keep) => Spacer(9000) + Section("Details", "Db", 400, Text("A", 0, 0, 4320, 240, Lines("A", 40), grow: true, keepTogether: keep));
            PageModelDocument split = Model(Frame("s", Body(false)), Table(1));
            Assert.Equal(1, PageOf(split, "A01 Zeile 1 von 40"));
            Assert.Equal(2, PageOf(split, "A40 Zeile 40 von 40"));
            PageModelDocument kept = Model(Frame("k", Body(true)), Table(1));
            Assert.Equal(2, PageOf(kept, "A01 Zeile 1 von 40"));
        }

        [Fact]
        public void ADuplicateValueIsPrintedAgainAtTheTopOfAContinuationPage()
        {
            string body = Section("Details", "D", 300, Field("D", "{T.g}", 0, 0, 3000, 240, attributes: "suppressIfDuplicated=\"true\""));
            PageModelDocument model = Model(Frame("d", body), Table(60));
            Assert.Equal(model.Pages.Count, model.Pages.Count(p => p.Items.OfType<TextItem>().Any(t => t.Text == "G1")));
        }

        [Fact]
        public void RotatedTextIsNotRenderedYet()
        {
            string body = Section("Details", "D", 300, Text("R", 0, 0, 3000, 240, "ROTATED", attributes: "rotation=\"90\""));
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sr-rot-" + Guid.NewGuid().ToString("N") + ".report.xml");
            System.IO.File.WriteAllText(path, Frame("r", body));
            try
            {
                var processor = new ReportProcessor(new ProcessorOptions(new[] { SimpleReports.Tests.TestPaths.Fonts }));
                RenderResult result = processor.Render(processor.Load(path), new RenderRequest(German, Now), new InMemoryDataProvider(Table(1)), System.Threading.CancellationToken.None);
                Assert.Null(result.PageModel);
                Assert.Contains(result.Diagnostics, d => d.Code == "SR1901" && d.Message.Contains("rotated text"));
            }
            finally
            {
                System.IO.File.Delete(path);
            }
        }

        [Fact]
        public void AMissingImageIsAnErrorNotAnEmptySpace()
        {
            string body = Section("Details", "D", 300, "<Image name=\"Logo\" x=\"0\" y=\"0\" w=\"20\" h=\"10\" src=\"no-such-logo.png\"/>");
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "sr-img-" + Guid.NewGuid().ToString("N") + ".report.xml");
            System.IO.File.WriteAllText(path, Frame("i", body));
            try
            {
                var processor = new ReportProcessor(new ProcessorOptions(new[] { SimpleReports.Tests.TestPaths.Fonts }));
                RenderResult result = processor.Render(processor.Load(path), new RenderRequest(German, Now), new InMemoryDataProvider(Table(1)), System.Threading.CancellationToken.None);
                Assert.Null(result.PageModel);
                Assert.Contains(result.Diagnostics, d => d.Code == "SR4011" && d.Message.Contains("no-such-logo.png"));
            }
            finally
            {
                System.IO.File.Delete(path);
            }
        }

        [Fact]
        public void T_LAY_09_FiveHundredSubreportInstances()
        {
            // One subreport instance per record, each with two rows of its own; the instances split across pages.
            string sub = "<Subreport name=\"Sub\" x=\"200\" y=\"0\" w=\"200\" h=\"12\" keepTogether=\"false\">"
                + "<SubreportLink parentField=\"{T.n}\" parameter=\"Pm-T.n\" field=\"{T.g}\"/>"
                + "<Parameters><Parameter name=\"Pm-T.n\" type=\"string\"/></Parameters>" + LayoutKit.Data
                + "<RecordSelection>{T.g} = {?Pm-T.n}</RecordSelection><Sections>"
                + Section("Details", "SD", 240, Field("S", "{T.txt}", 0, 0, 4000, 240)) + "</Sections></Subreport>";
            string body = Section("Details", "D", 300, Field("D", "'R' & {T.n}", 0, 0, 3000, 240) + sub);
            var subRows = Rows(Enumerable.Range(1, 500).SelectMany(i => new[]
            {
                (i, i.ToString(System.Globalization.CultureInfo.InvariantCulture), "first of " + i.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                (i, i.ToString(System.Globalization.CultureInfo.InvariantCulture), "second of " + i.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            }));
            var watch = Stopwatch.StartNew();
            PageModelDocument model = Model(Frame("five", body), Table(500), new Dictionary<string, RowSet> { ["Sub"] = subRows });
            watch.Stop();
            List<TextItem> texts = model.Pages.SelectMany(p => p.Items.OfType<TextItem>()).ToList();
            Assert.Equal(500, texts.Count(t => t.Text.StartsWith("first of ", StringComparison.Ordinal)));
            Assert.Equal(500, texts.Count(t => t.Text.StartsWith("second of ", StringComparison.Ordinal)));
            Assert.True(model.Pages.Count > 10, "pages: " + model.Pages.Count);
            Assert.True(watch.Elapsed.TotalSeconds < 10, "took " + watch.Elapsed);
        }

        [Fact]
        public void BorderlessKeepTogetherSubreportTallerThanThreePagesCompletesWithoutLines()
        {
            // WP27.1 regression guard: with TopGap = 0 and keepTogether="true" (the default), a multi-page subreport moves off Page 1
            // and splits cleanly across Pages 2–4 without looping (WP18-1) and without drawing any border lines.
            string sub = "<Subreport name=\"Sub1\" x=\"50\" y=\"0\" w=\"216\" h=\"15\">" + LayoutKit.Data
                + "<Sections>" + Section("Details", "SD", 240, Field("S", "{T.txt}", 0, 0, 4320, 240)) + "</Sections></Subreport>";
            string body = Spacer(6000) + Section("Details", "S", 400, sub) + Section("Details", "N", 300, Text("N", 0, 0, 3000, 240, "NEXT-SECTION"));
            PageModelDocument model = Model(Frame("nb4", body), Table(1), new Dictionary<string, RowSet> { ["Sub1"] = Table(140, "S") });
            Assert.Equal(4, model.Pages.Count);
            Assert.Equal(140, model.Pages.SelectMany(p => p.Items.OfType<TextItem>()).Count(t => t.Text.StartsWith("S", StringComparison.Ordinal) && t.Text != "SPACER"));
            Assert.Empty(model.Pages.SelectMany(p => p.Items.OfType<LineItem>()));
        }

        [Fact]
        public void SuppressIfDuplicatedResetsOnSuppressedGroupBreak()
        {
            // WP15.2-1: Crystal resets suppressIfDuplicated in Details on every group break, even when the group header is suppressed.
            string xml = Frame("dup",
                "<GroupHeader name=\"GH\" height=\"12\" group=\"G1\" suppress=\"true\"/>"
                + Section("Details", "D", 240, "<Field name=\"F\" x=\"0\" y=\"0\" w=\"120\" h=\"12\" value=\"{T.txt}\" suppressIfDuplicated=\"true\"/>"),
                head: "<Groups><Group name=\"G1\" on=\"{T.g}\"/></Groups>");
            RowSet rows = Rows(new[] { (1, "A", "SAME"), (2, "A", "SAME"), (3, "B", "SAME"), (4, "B", "SAME") });
            PageModelDocument model = Model(xml, rows);
            List<TextItem> printed = model.Pages.SelectMany(p => p.Items.OfType<TextItem>()).Where(t => t.Text == "SAME").ToList();
            Assert.Equal(2, printed.Count);
        }

        [Fact]
        public void PendingPageBreakAdvancesBeforeConditionalSuppressAndOnEmptyReportHeader()
        {
            // WP15.2-3 (part 1): a GroupFooter with newPageAfter + resetPageNumberAfter must advance PageNumber to 1
            // before the next group's conditional suppress ("PageNumber <> 1") is evaluated.
            string xml = Frame("brk",
                "<GroupHeader name=\"GH\" height=\"12\" group=\"G1\" newPageAfter=\"true\"><Conditional property=\"suppress\">PageNumber &lt;&gt; 1</Conditional>"
                + Text("Cover", 0, 0, 2000, 200, "COVER") + "</GroupHeader>"
                + Section("Details", "D", 240, Field("Row", "{T.txt}", 0, 0, 2000, 200))
                + "<GroupFooter name=\"GF\" height=\"12\" group=\"G1\" newPageAfter=\"true\" resetPageNumberAfter=\"true\"/>",
                head: "<Groups><Group name=\"G1\" on=\"{T.g}\"/></Groups>");
            RowSet rows = Rows(new[] { (1, "A", "R1"), (2, "B", "R2") });
            PageModelDocument model = Model(xml, rows);
            // Pages: 1 (Cover A), 2 (R1), 3 (Cover B), 4 (R2), 5 (ReportFooter after GF's newPageAfter).
            Assert.Equal(5, model.Pages.Count);
            Assert.Equal(2, model.Pages.SelectMany(p => p.Items.OfType<TextItem>()).Count(t => t.Text == "COVER"));

            // WP15.2-3 (part 2): ReportHeader with newPageAfter="true" on an empty report still breaks before PageHeader.
            string emptyXml = "<Report xmlns=\"urn:simplereports:v1\" name=\"emp\"><Page size=\"Letter\" margins=\"18 18 18 18\"/>" + LayoutKit.Data + "<Sections>"
                + "<ReportHeader name=\"RH\" height=\"20\" newPageAfter=\"true\">" + Text("H", 0, 0, 2000, 200, "RH") + "</ReportHeader>"
                + "<PageHeader name=\"PH\" height=\"20\">" + Text("P", 0, 0, 2000, 200, "PH") + "</PageHeader>"
                + Section("Details", "D", 240, Field("Row", "{T.txt}", 0, 0, 2000, 200))
                + "</Sections></Report>";
            PageModelDocument emptyModel = Model(emptyXml, Rows(Array.Empty<(int, string, string)>()));
            Assert.Equal(2, emptyModel.Pages.Count);
            Assert.Contains(emptyModel.Pages[0].Items.OfType<TextItem>(), t => t.Text == "RH");
            Assert.Contains(emptyModel.Pages[1].Items.OfType<TextItem>(), t => t.Text == "PH");
        }

        [Fact]
        public void MultiSubsectionRepeatOnNewPageDoesNotDuplicateUnplacedHeaderSubsections()
        {
            // WP15.3-1: When a multi-subsection GroupHeader (repeatOnNewPage="true") breaks to a new page before subsection 2
            // (whether subsection 1 was suppressed or printed on the previous page), NewPage must not repeat subsections >= nextIndex.
            // Case A: subsection 1 is conditionally suppressed for group B, and subsection 2 moves to page 2 -> subsection 2 prints once.
            string xmlSuppressed = Frame("ghrep1",
                "<GroupHeader name=\"GH1\" height=\"24\" group=\"G1\" keepTogether=\"true\" repeatOnNewPage=\"true\">"
                + "<Conditional property=\"suppress\">{T.g} = \"B\"</Conditional>"
                + Text("H1", 0, 0, 2000, 200, "SUB1") + "</GroupHeader>"
                + "<GroupHeader name=\"GH2\" height=\"20\" group=\"G1\" keepTogether=\"true\" repeatOnNewPage=\"true\">"
                + Text("H2", 0, 0, 2000, 200, "SUB2") + "</GroupHeader>"
                + Section("Details", "D", 1220, Field("Row", "{T.txt}", 0, 0, 2000, 200)),
                head: "<Groups><Group name=\"G1\" on=\"{T.g}\"/></Groups>");
            // Page 1 body is 666.75 pt (792 - 36 margins - 30 PH - 30 PF - 29.25 RH); Group A takes 24+20+610=654 pt, leaving 12.75 pt.
            var rowsA = Enumerable.Range(1, 10).Select(i => (i, "A", "A" + i)).Append((11, "B", "B1")).ToArray();
            PageModelDocument modelA = Model(xmlSuppressed, Rows(rowsA));
            Assert.Equal(2, modelA.Pages.Count);
            Assert.Equal(1, modelA.Pages[1].Items.OfType<TextItem>().Count(t => t.Text == "SUB2"));

            // Case B: subsection 1 (10 pt) prints near the bottom of page 1 (10+20+624=654 pt) and subsection 2 (20 pt) moves to page 2 -> page 2 repeats SUB1 once and prints SUB2 once.
            string xmlPrinted = Frame("ghrep2",
                "<GroupHeader name=\"GH1\" height=\"10\" group=\"G1\" keepTogether=\"true\" repeatOnNewPage=\"true\">"
                + Text("H1", 0, 0, 2000, 200, "SUB1") + "</GroupHeader>"
                + "<GroupHeader name=\"GH2\" height=\"20\" group=\"G1\" keepTogether=\"true\" repeatOnNewPage=\"true\">"
                + Text("H2", 0, 0, 2000, 200, "SUB2") + "</GroupHeader>"
                + Section("Details", "D", 1248, Field("Row", "{T.txt}", 0, 0, 2000, 200)),
                head: "<Groups><Group name=\"G1\" on=\"{T.g}\"/></Groups>");
            PageModelDocument modelB = Model(xmlPrinted, Rows(rowsA));
            Assert.Equal(2, modelB.Pages.Count);
            Assert.Equal(1, modelB.Pages[1].Items.OfType<TextItem>().Count(t => t.Text == "SUB1"));
            Assert.Equal(1, modelB.Pages[1].Items.OfType<TextItem>().Count(t => t.Text == "SUB2"));
        }

        [Fact]
        public void TabsExpandToEighteenPointStopsInFixedAndGrowingFields()
        {
            // WP25 Report B: Crystal expands \t to 0.25 in (18 pt) tab stops from the line's left edge and emits
            // separate runs without \t (no missing-glyph box in PDF/GDI).
            string xml = Frame("tabs",
                "<Details name=\"D\" height=\"30\">"
                + "<Field name=\"Grow\" x=\"10\" y=\"0\" w=\"300\" h=\"12\" value=\"{T.txt}\" canGrow=\"true\" font=\"Arial\" size=\"11pt\"/>"
                + "<Field name=\"Fixed\" x=\"10\" y=\"14\" w=\"300\" h=\"12\" value=\"{T.txt}\" font=\"Arial\" size=\"11pt\"/>"
                + "</Details>");
            PageModelDocument model = Model(xml, Rows(new[] { (1, "A", "•\tFirst\n1.\tSecond") }));
            TextItem[] grow = model.Pages[0].Items.OfType<TextItem>().Where(t => t.Source != null && t.Source.Contains("elem:Grow")).ToArray();
            Assert.Equal(new[] { "•", "First", "1.", "Second" }, grow.Select(t => t.Text).ToArray());
            Assert.All(grow, t => Assert.DoesNotContain("\t", t.Text));
            Assert.Equal(18.0, grow[1].X - grow[0].X, 2);
            Assert.Equal(18.0, grow[3].X - grow[2].X, 2);
            Assert.Equal(grow[1].X, grow[3].X, 2);

            TextItem[] fix = model.Pages[0].Items.OfType<TextItem>().Where(t => t.Source != null && t.Source.Contains("elem:Fixed")).ToArray();
            Assert.Equal(new[] { "•", "First" }, fix.Select(t => t.Text).ToArray());
            Assert.Equal(18.0, fix[1].X - fix[0].X, 2);
        }
    }
}
