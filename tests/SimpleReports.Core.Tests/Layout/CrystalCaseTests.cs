using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SimpleReports.Data;
using SimpleReports.PageModel;
using SimpleReports.Processing;
using SimpleReports.Tests;
using Xunit;
using static SimpleReports.Core.Tests.Layout.LayoutKit;

namespace SimpleReports.Core.Tests.Layout
{
    /// <summary>
    /// The WP8 layout rules against Crystal (test plan T-LAY-04, -05, -06, -07, -08, -09, -13, -15, -16): every case of
    /// spikes/WP8_layout is built here as a SimpleReports report and its text compared line by line with Crystal's
    /// printout (tests/layout/crystal/wp8_crystal.tsv): same page, baseline and x within 0.5 pt. Our fonts are the
    /// metric-compatible Liberation fonts; Crystal used Arial and Times New Roman.
    /// </summary>
    public sealed class CrystalCaseTests
    {
        private const double Tolerance = 0.5;

        private static readonly Lazy<List<Ref>> Reference = new Lazy<List<Ref>>(() =>
            File.ReadAllLines(Path.Combine(TestPaths.Root, "tests", "layout", "crystal", "wp8_crystal.tsv"))
                .Where(l => l.Length > 0 && !l.StartsWith("#", StringComparison.Ordinal) && !l.StartsWith("case\t", StringComparison.Ordinal))
                .Select(l => l.Split('\t'))
                .Select(c => new Ref(c[0], int.Parse(c[1], CultureInfo.InvariantCulture), c[2], D(c[3]), D(c[4]), c[5].Length == 0 ? 0 : D(c[5]),
                    c[6].Length == 0 ? 0 : D(c[6]), c[7]))
                .ToList());

        private static double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);

        private sealed class Ref
        {
            public Ref(string @case, int page, string kind, double y, double x, double x2, double y2, string text)
            {
                Case = @case;
                Page = page;
                Kind = kind;
                Y = y;
                X = x;
                X2 = x2;
                Y2 = y2;
                Text = text;
            }

            public string Case { get; }
            public int Page { get; }
            public string Kind { get; }
            public double Y { get; }
            public double X { get; }
            public double X2 { get; }
            public double Y2 { get; }
            public string Text { get; }
        }

        /// <summary>Every Crystal text line of the case is in our Page Model on the same page, at the same place.</summary>
        private static PageModelDocument AssertLikeCrystal(string @case, string xml, RowSet rows, IDictionary<string, RowSet>? subreports = null,
            double tolerance = Tolerance)
        {
            PageModelDocument model = Render(Arial(xml), rows, subreports, fonts: WindowsFonts).PageModel!;
            List<Ref> reference = Reference.Value.Where(r => r.Case == @case && r.Kind == "text").ToList();
            Assert.NotEmpty(reference);
            var problems = new List<string>();
            int crystalPages = reference.Max(r => r.Page);
            if (model.Pages.Count != crystalPages) problems.Add("pages: ours " + model.Pages.Count + ", Crystal " + crystalPages);
            var used = new HashSet<TextItem>();
            foreach (Ref r in reference)
            {
                List<TextItem> candidates = model.Pages.Count >= r.Page
                    ? Texts(model, r.Page).Where(t => !used.Contains(t) && Squash(t.Text) == Squash(r.Text)).ToList()
                    : new List<TextItem>();
                TextItem? best = candidates.OrderBy(t => Math.Abs(t.Baseline - r.Y) + Math.Abs(t.X - r.X)).FirstOrDefault();
                if (best == null)
                {
                    string elsewhere = string.Join(",", model.Pages.Where(p => p.Items.OfType<TextItem>().Any(t => Squash(t.Text) == Squash(r.Text))).Select(p => p.Number));
                    problems.Add("p" + r.Page + " '" + r.Text + "' missing" + (elsewhere.Length > 0 ? " (ours on page " + elsewhere + ")" : ""));
                    continue;
                }
                used.Add(best);
                if (Math.Abs(best.Baseline - r.Y) > tolerance || Math.Abs(best.X - r.X) > tolerance)
                    problems.Add("p" + r.Page + " '" + r.Text + "' at (" + best.X + ", " + best.Baseline + "), Crystal (" + r.X + ", " + r.Y + ")");
            }
            for (int p = 1; p <= model.Pages.Count; p++)
                foreach (TextItem extra in Texts(model, p).Where(t => !used.Contains(t)))
                    problems.Add("p" + p + " '" + extra.Text + "' at " + extra.Baseline + " is not in Crystal's printout");
            Assert.True(problems.Count == 0, @case + ":\n" + string.Join("\n", problems.Take(40)));
            return model;
        }

        private static string Squash(string s) => s.Replace(" ", "");

        /// <summary>The report with Crystal's fonts.</summary>
        private static string Arial(string xml) => xml.Replace("\"Liberation Sans\"", "\"Arial\"").Replace("\"Liberation Serif\"", "\"Times New Roman\"");

        // ------------------------------------------------------------------ K4 cases (T-LAY-13, T-LAY-15)

        [CrystalFact]
        public void NextSectionStartsAfterTheTallestContinuationOfASplitGrowingElement()
        {
            // w01: A splits after 19 lines; FIXED-TOP stays on page 1; NEXT-SECTION follows A40 directly on page 2.
            string body = Spacer(9000)
                + Section("Details", "Db", 400, Text("A", 0, 0, 4320, 240, Lines("A", 40), grow: true) + Text("FB", 5040, 0, 2000, 240, "FIXED-TOP"))
                + Section("Details", "Dc", 300, Text("N", 0, 0, 4320, 240, "NEXT-SECTION"));
            AssertLikeCrystal("w01_next_after_growing", Frame("w01", body), Table(1));
        }

        /// <summary>The K4 cases (doc/checks/K4_pagination.md): Details a is a spacer, Details b the test section.</summary>
        [CrystalTheory]
        [InlineData("d1_single")]
        [InlineData("d2_side")]
        [InlineData("d3_side_okt")]
        [InlineData("d4_side_kt")]
        [InlineData("d6_tall")]
        [InlineData("d7_tall_kt")]
        [InlineData("d8_keep_fits")]
        [InlineData("d9_below")]
        [InlineData("d10_stack")]
        public void K4Cases(string @case)
        {
            bool kt = @case.Contains("_kt") || @case == "d8_keep_fits", okt = @case.Contains("okt");
            string a40 = Text("A", 0, 0, 4320, 240, Lines("A", 40), grow: true, keepTogether: okt);
            string b30 = Text("B", 5040, 70, 4320, 290, Lines("B", 30), grow: true, keepTogether: okt, size: 12, font: "Liberation Serif");
            string tall = string.Concat(Enumerable.Range(0, 20).Select(k =>
                Text("M" + k.ToString("D2", CultureInfo.InvariantCulture), 0, k * 1000, 4320, 240,
                    "M" + k.ToString("D2", CultureInfo.InvariantCulture) + " fixed at " + (k * 1000).ToString(CultureInfo.InvariantCulture) + " tw")));
            (int spacer, int height, string content) = @case switch
            {
                "d1_single" => (9000, 400, a40),
                "d6_tall" or "d7_tall_kt" => (2000, 20200, tall),
                "d8_keep_fits" => (9000, 400, Text("A", 0, 0, 4320, 240, Lines("A", 25), grow: true)),
                "d9_below" => (9000, 900, a40 + Text("F", 0, 600, 4320, 240, "FIXED-BELOW") + Text("G", 5040, 600, 4320, 240, "FIXED-RIGHT")),
                "d10_stack" => (9000, 700, Text("A", 0, 0, 4320, 240, Lines("A", 30), grow: true) + Text("C", 0, 400, 4320, 240, Lines("C", 30), grow: true)),
                _ => (9000, 400, a40 + b30),
            };
            string body = Spacer(spacer) + Section("Details", "Db", height, content, kt ? "keepTogether=\"true\"" : "");
            // RK22: Crystal's line pitch for Times New Roman 12 pt is about 0.035 pt larger than AD25's; after the 30 lines of
            // B that start together on page 2 in d3, the difference adds up to 1.06 pt.
            AssertLikeCrystal("k4_" + @case, Frame(@case, body), Table(1), tolerance: @case == "d3_side_okt" ? 1.1 : Tolerance);
        }

        [CrystalFact]
        public void AFixedElementStraddlingTheCutMovesTheWholeSection()
        {
            string body = Spacer(13220)
                + Section("Details", "Db", 1400, Text("S0", 0, 0, 3000, 240, "STRADDLE-TOP") + Text("S1", 0, 600, 3000, 240, "STRADDLE-MID")
                    + Text("S2", 0, 1100, 3000, 240, "STRADDLE-LOW"))
                + Section("Details", "Dc", 300, Text("N", 0, 0, 3000, 240, "NEXT-SECTION"));
            AssertLikeCrystal("w02_fixed_straddle", Frame("w02", body), Table(1));
        }

        [CrystalFact]
        public void ASectionTallerThanAPageIsCutAndContinuesWithItsOffsetFromTheCut()
        {
            string fixedTexts = string.Concat(Enumerable.Range(0, 20).Select(k =>
                Text("M" + k.ToString("D2", CultureInfo.InvariantCulture), 0, k * 1000, 4320, 240,
                    "M" + k.ToString("D2", CultureInfo.InvariantCulture) + " fixed at " + (k * 1000).ToString(CultureInfo.InvariantCulture) + " tw")));
            string body = Spacer(2000) + Section("Details", "Db", 20200, fixedTexts + Text("MX", 5040, 11800, 3000, 240, "MX straddles at 11800 tw"));
            AssertLikeCrystal("w02b_tall_straddle", Frame("w02b", body), Table(1));
        }

        [CrystalFact]
        public void AKeepTogetherElementTallerThanAPageMovesThenSplitsWithSR4030()
        {
            string body = Spacer(9000)
                + Section("Details", "Db", 400, Text("A", 0, 0, 4320, 240, Lines("A", 80), grow: true, keepTogether: true))
                + Section("Details", "Dc", 300, Text("N", 0, 0, 3000, 240, "NEXT-SECTION"));
            AssertLikeCrystal("w03_okt_taller", Frame("w03", body), Table(1));
            RenderResult result = Render(Arial(Frame("w03", body)), Table(1), fonts: WindowsFonts);
            Assert.Contains(result.Diagnostics, d => d.Code == "SR4030");
        }

        [CrystalFact]
        public void PagesFilledByTheReportHeaderHaveNoPageHeaderOrFooter()
        {
            string details = Section("Details", "D", 300, Field("D", "'DETAIL ' & {T.n}", 0, 0, 3000, 240));
            AssertLikeCrystal("w04_rh_pages", Frame("w04", details, reportHeader: Text("A", 0, 0, 4320, 240, Lines("A", 80), grow: true),
                reportHeaderAttributes: "height=\"20\""), Table(2));
            AssertLikeCrystal("w04b_rh_newpage", Frame("w04b", details, reportHeader: Text("T", 0, 0, 4320, 240, "TITLE-PAGE"),
                reportHeaderAttributes: "height=\"20\" newPageAfter=\"true\""), Table(2));
        }

        [CrystalFact]
        public void ASubreportSplitsLikeAGrowingElementAndContinuesAGapLower()
        {
            string sub = "<Subreport name=\"Sub1\" x=\"252\" y=\"0\" w=\"216\" h=\"15\" border=\"solid\" keepTogether=\"false\">" + LayoutKit.Data
                + "<Sections>"
                + Section("ReportHeader", "SRH", 240, Text("SRH", 0, 0, 3000, 240, "SUB-RH"))
                + Section("PageHeader", "SPH", 600, "")
                + Section("Details", "SD", 240, Field("S", "{T.txt}", 0, 0, 4320, 240))
                + Section("ReportFooter", "SRF", 600, "")
                + Section("PageFooter", "SPF", 600, "")
                + "</Sections></Subreport>";
            string body = Spacer(9000)
                + Section("Details", "Db", 400, Text("A", 0, 0, 4320, 240, Lines("A", 40), grow: true) + sub)
                + Section("Details", "Dc", 300, Text("N", 0, 0, 3000, 240, "NEXT-SECTION"));
            AssertLikeCrystal("w05_sub_offset", Frame("w05", body), Table(1), new Dictionary<string, RowSet> { ["Sub1"] = Table(50, "S") });
        }

        // ------------------------------------------------------------------ AD31 (T-LAY-04, T-LAY-05)

        [CrystalTheory]
        [InlineData(false, "w06a_area_free")]
        [InlineData(true, "w06b_area_kt")]
        public void AreaKeepTogetherMovesTheSubsectionsOfOneRecordTogether(bool keep, string @case)
        {
            string a = keep ? "areaKeepTogether=\"true\"" : "";
            string body = Section("Details", "Da", 300, Field("Da", "'Ra' & {T.n}", 0, 0, 3000, 240), a)
                + Section("Details", "Db", 300, Field("Db", "'Rb' & {T.n}", 0, 0, 3000, 240), a)
                + Section("Details", "Dc", 300, Field("Dc", "'Rc' & {T.n}", 0, 0, 3000, 240), a);
            AssertLikeCrystal(@case, Frame("w06", body), Table(40));
        }

        private static string GroupSections(string headerAttributes = "", string footerAttributes = "", string headerExtra = "") =>
            Section("GroupHeader", "GH", 300, Field("GH", "'GH ' & {T.g}", 0, 0, 3000, 240) + headerExtra, "group=\"G\" " + headerAttributes)
            + Section("Details", "D", 300, Field("D", "{T.txt}", 0, 0, 3000, 240))
            + Section("GroupFooter", "GF", 300, Field("GF", "'GF ' & {T.g}", 0, 0, 3000, 240), "group=\"G\" " + footerAttributes);

        private static string Groups(string attributes = "") => "<Groups><Group name=\"G\" on=\"{T.g}\" " + attributes + "/></Groups>";

        [CrystalFact]
        public void KeepGroupTogetherStartsAGroupThatDoesNotFitOnANewPageEvenWhenItIsTallerThanAPage()
        {
            AssertLikeCrystal("w07_group_kt", Frame("w07", GroupSections(), Groups("keepTogether=\"true\"")), Grouped(3, 20, 12, 5, 60, 4));
        }

        [CrystalFact]
        public void PrintAtBottomOfPagePlacesTheFooterAtTheBodyBottomAndBreaksThePage()
        {
            AssertLikeCrystal("w08_print_bottom", Frame("w08", GroupSections(footerAttributes: "printAtBottomOfPage=\"true\""), Groups(),
                reportFooter: Text("RF", 0, 0, 3000, 240, "REPORT-FOOTER")), Grouped(3, 50, 5));
        }

        [CrystalFact]
        public void RepeatedGroupHeaderOnTheNextPage()
        {
            AssertLikeCrystal("w15_repeat_header", Frame("w15", GroupSections(headerAttributes: "repeatOnNewPage=\"true\""), Groups()), Grouped(5, 70));
        }

        // ------------------------------------------------------------------ section properties (architecture §8.1 open question)

        [CrystalFact]
        public void AFormulaReplacesTheDesignValueOfASectionOrElementPropertyAndAnEmptyFormulaCountsAsNone()
        {
            string body =
                Section("Details", "Da", 300, "<Conditional property=\"suppress\">{T.id} mod 2 = 0</Conditional>"
                    + Field("Da", "'SUPP-DESIGN-ON ' & {T.n}", 0, 0, 4000, 240), "suppress=\"true\"")
                + Section("Details", "Db", 300, "<Conditional property=\"newPageAfter\">{T.id} = 3</Conditional>"
                    + Field("Db", "'NPA-DESIGN-ON ' & {T.n}", 0, 0, 4000, 240), "newPageAfter=\"true\"")
                + Section("Details", "Dc", 300, "<Conditional property=\"suppress\">{T.id} = 5</Conditional>"
                    + Field("Dc", "'SUPP-DESIGN-OFF ' & {T.n}", 0, 0, 4000, 240)
                    + Text("OBJ", 5000, 0, 3000, 240, "OBJ-DESIGN-ON", attributes: "suppress=\"true\"",
                        inner: "<Conditional property=\"suppress\">{T.id} = 2</Conditional>"))
                + Section("Details", "Dd", 300, "<Conditional property=\"suppress\">// nothing</Conditional>"
                    + Field("Dd", "'NPB-COMMENT ' & {T.n}", 0, 0, 4000, 240), "suppress=\"true\"");
            AssertLikeCrystal("w09_design_vs_formula", Frame("w09", body), Table(8));
        }

        // ------------------------------------------------------------------ underlay, page numbers, page count (T-LAY-06, T-LAY-07)

        [CrystalFact]
        public void AnUnderlaySectionLiesUnderTheFollowingSections()
        {
            string body = Section("GroupHeader", "GH", 700, Field("G", "'UNDER ' & {T.g}", 3000, 0, 3000, 240)
                    + Text("G2", 3000, 400, 3000, 240, "UNDER-LOW"), "group=\"G\" underlay=\"true\"")
                + Section("Details", "D", 300, Field("D", "'DETAIL ' & {T.n}", 0, 0, 3000, 240))
                + Section("GroupFooter", "GF", 300, Text("GF", 0, 0, 3000, 240, "GROUP-FOOTER"), "group=\"G\"");
            AssertLikeCrystal("w10_underlay", Frame("w10", body, Groups()), Grouped(3, 4));
        }

        [CrystalFact]
        public void PageNumberResetGivesEachSegmentItsOwnPageNofM()
        {
            string pf = Field("PG", "'PAGE ' & ToText(PageNumber, 0) & ' OF ' & ToText(TotalPageCount, 0)", 4500, 0, 3000, 240);
            AssertLikeCrystal("w13_page_reset", Frame("w13", GroupSections(footerAttributes: "newPageAfter=\"true\" resetPageNumberAfter=\"true\""), Groups(),
                pageFooter: pf), Grouped(70, 10, 100));
        }

        [CrystalFact]
        public void ASuppressFormulaOnTotalPageCountGetsFurtherLayoutPasses()
        {
            string body = Section("Details", "Da", 300, Field("D", "'DETAIL ' & {T.n}", 0, 0, 3000, 240))
                + Section("Details", "Db", 300, "<Conditional property=\"suppress\">TotalPageCount &gt; 1</Conditional>"
                    + Text("B", 0, 0, 3000, 240, "ONLY-IF-ONE-PAGE"));
            AssertLikeCrystal("w14_tpc_suppress", Frame("w14", body), Table(70));
            Assert.DoesNotContain(Render(Arial(Frame("w14", body)), Table(70), fonts: WindowsFonts).Diagnostics, d => d.Code == "SR4020");
        }

        [Fact]
        public void APageCountThatNeverSettlesGivesSR4020AfterThreePasses()
        {
            // Shown only when the report has one page; showing it makes two pages.
            string body = Section("Details", "Da", 300, Field("D", "'DETAIL ' & {T.n}", 0, 0, 3000, 240))
                + Section("Details", "Db", 13600, "<Conditional property=\"suppress\">TotalPageCount &lt;&gt; 1</Conditional>"
                    + Text("B", 0, 13300, 3000, 240, "TALL-IF-ONE-PAGE"));
            RenderResult result = Render(Frame("loop", body), Table(1));
            Assert.True(result.Diagnostics.Any(d => d.Code == "SR4020"), string.Join(" | ", Where(result.PageModel!)));
        }

        // ------------------------------------------------------------------ spanning lines and boxes (T-LAY-08)

        [CrystalFact]
        public void LinesAndBoxesSpanToTheirEndSectionAcrossPageBreaks()
        {
            string spans = "<Line name=\"VL\" x1=\"300\" y1=\"3\" x2=\"300\" y2=\"6\" width=\"1\" toSection=\"GF\"/>"
                + "<Box name=\"BX\" x=\"350\" y=\"3\" w=\"100\" h=\"10\" width=\"1\" toSection=\"GF\"/>";
            PageModelDocument model = AssertLikeCrystal("w11_span", Frame("w11", GroupSections(headerExtra: spans), Groups()), Grouped(5, 70));
            List<Ref> crystal = Reference.Value.Where(r => r.Case == "w11_span" && r.Kind == "rect" && r.X < 320).ToList();
            // Crystal draws the vertical line as a thin filled rectangle: one per group on page 1, the continuation on page 2.
            Assert.Equal(3, crystal.Count);
            var ours = model.Pages.SelectMany(p => p.Items.OfType<LineItem>().Where(l => l.Source!.EndsWith("VL", StringComparison.Ordinal))
                .Select(l => (Page: p.Number, l.Y1, l.Y2))).OrderBy(l => l.Page).ThenBy(l => l.Y1).ToList();
            Assert.Equal(crystal.Select(r => r.Page), ours.Select(o => o.Page));
            for (int i = 0; i < crystal.Count; i++)
            {
                Assert.InRange(ours[i].Y1 - crystal[i].Y, -Tolerance, Tolerance);
                Assert.InRange(ours[i].Y2 - crystal[i].Y2, -Tolerance, Tolerance);
            }
            // The box is closed on every page it covers (w11): three rectangles, the middle one ending at the body bottom.
            var boxes = model.Pages.SelectMany(p => p.Items.OfType<RectItem>().Select(r => (Page: p.Number, r.Y, Bottom: r.Y + r.H)))
                .OrderBy(b => b.Page).ThenBy(b => b.Y).ToList();
            Assert.Equal(new[] { 1, 1, 2 }, boxes.Select(b => b.Page));
            Assert.Equal(744, boxes[1].Bottom, 1);
            Assert.Equal(48, boxes[2].Y, 1);
            List<Ref> boxBottoms = Reference.Value.Where(r => r.Case == "w11_span" && r.Kind == "line" && r.Y == r.Y2 && r.X > r.X2).ToList();
            Assert.Equal(boxBottoms.Select(r => r.Y), boxes.Select(b => b.Bottom), new Within(1.0));
        }

        private sealed class Within : IEqualityComparer<double>
        {
            private readonly double _tolerance;

            public Within(double tolerance) { _tolerance = tolerance; }

            public bool Equals(double x, double y) => Math.Abs(x - y) <= _tolerance;

            public int GetHashCode(double obj) => 0;
        }
    }
}
