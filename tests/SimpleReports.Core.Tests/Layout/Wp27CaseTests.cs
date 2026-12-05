using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.PageModel;
using SimpleReports.Tests;
using Xunit;
using static SimpleReports.Core.Tests.Layout.LayoutKit;

namespace SimpleReports.Core.Tests.Layout
{
    /// <summary>
    /// The WP27 Crystal cases (spikes/WP27_subreport/WP27.Layout, doc/checks/WP27_subreport_pagination.md), rebuilt as
    /// SimpleReports reports and compared line by line with Crystal's printout (tests/layout/crystal/wp27_crystal.tsv):
    /// multi-page subreport pagination with keepTogether="true" (the default) and keepTogether="false" (finding WP18-1).
    /// </summary>
    public sealed class Wp27CaseTests
    {
        private const double Tolerance = 0.5;

        private sealed class Ref
        {
            public Ref(string[] c)
            {
                Case = c[0];
                Page = int.Parse(c[1], CultureInfo.InvariantCulture);
                Kind = c[2];
                Y = double.Parse(c[3], CultureInfo.InvariantCulture);
                X = double.Parse(c[4], CultureInfo.InvariantCulture);
                Text = c[7];
            }

            public string Case { get; }
            public int Page { get; }
            public string Kind { get; }
            public double Y { get; }
            public double X { get; }
            public string Text { get; }
        }

        private static readonly Lazy<ILookup<string, Ref>> Reference = new Lazy<ILookup<string, Ref>>(() =>
            File.ReadAllLines(Path.Combine(TestPaths.Root, "tests", "layout", "crystal", "wp27_crystal.tsv"))
                .Where(l => l.Length > 0 && !l.StartsWith("#", StringComparison.Ordinal) && !l.StartsWith("case\t", StringComparison.Ordinal))
                .Select(l => new Ref(l.Split('\t'))).ToLookup(r => r.Case));

        private static string Arial(string xml) => xml.Replace("\"Liberation Sans\"", "\"Arial\"").Replace("\"Liberation Serif\"", "\"Times New Roman\"");

        private static RowSet SubRows(int count, string prefix = "S")
        {
            var fields = new[]
            {
                new RowField(new FieldRef("T", "id"), FieldType.Number),
                new RowField(new FieldRef("T", "g"), FieldType.String),
                new RowField(new FieldRef("T", "txt"), FieldType.String),
            };
            var rows = new List<Value[]>(count);
            for (int i = 1; i <= count; i++)
            {
                string text = prefix + i.ToString("D3", CultureInfo.InvariantCulture) + " Zeile " + i.ToString(CultureInfo.InvariantCulture) + " von " + count.ToString(CultureInfo.InvariantCulture);
                rows.Add(new[] { Value.FromNumber(i), Value.FromString("G1"), Value.FromString(text) });
            }
            return new RowSet(fields, rows);
        }

        private static string SubElement(int yTw, bool keepTogether) =>
            "<Subreport name=\"Sub1\" x=\"" + Pt(1000) + "\" y=\"" + Pt(yTw) + "\" w=\"" + Pt(4320) + "\" h=\"" + Pt(300) + "\" border=\"solid\""
            + (keepTogether ? "" : " keepTogether=\"false\"") + ">"
            + LayoutKit.Data
            + "<Sections>"
            + "<ReportHeader name=\"SRH\" height=\"29.25\" suppress=\"true\"/>"
            + "<PageHeader name=\"SPH\" height=\"30\" suppress=\"true\"/>"
            + Section("Details", "SD", 240, Field("S", "{T.txt}", 0, 0, 4320, 240))
            + "<ReportFooter name=\"SRF\" height=\"30\" suppress=\"true\"/>"
            + "<PageFooter name=\"SPF\" height=\"30\" suppress=\"true\"/>"
            + "</Sections></Subreport>";

        private static string NextSection() =>
            Section("Details", "N", 300, Text("N", 0, 0, 3000, 240, "NEXT-SECTION"));

        private static string ReportXml(string name, string details, bool suppressReportHeader = false) =>
            "<Report xmlns=\"urn:simplereports:v1\" name=\"" + name + "\"><Page size=\"Letter\" margins=\"18 18 18 18\"/>"
            + LayoutKit.Data
            + "<Sections>"
            + "<ReportHeader name=\"RH\" height=\"29.25\"" + (suppressReportHeader ? " suppress=\"true\"" : "") + "/>"
            + "<PageHeader name=\"PH\" height=\"30\">" + Text("PH", 0, 0, 4000, 200, "PAGEHEADER", size: 8) + "</PageHeader>"
            + details
            + "<ReportFooter name=\"RF\" height=\"30\"/>"
            + "<PageFooter name=\"PF\" height=\"30\">" + Text("PF", 0, 0, 4000, 200, "PAGEFOOTER", size: 8) + "</PageFooter>"
            + "</Sections></Report>";

        /// <summary>Every Crystal text line of the case is in our Page Model on the same page within 0.5 pt, and nothing else.</summary>
        private static void AssertLikeCrystal(string @case, string xml, RowSet subRows, double tolerance = Tolerance)
        {
            PageModelDocument model = Render(Arial(xml), Table(1), new Dictionary<string, RowSet> { ["Sub1"] = subRows }, fonts: WindowsFonts).PageModel!;
            List<Ref> reference = Reference.Value[@case].Where(r => r.Kind == "text").ToList();
            Assert.True(reference.Count > 0, "No reference for " + @case);
            var problems = new List<string>();
            int pages = reference.Max(r => r.Page);
            if (model.Pages.Count != pages) problems.Add("pages: ours " + model.Pages.Count + ", Crystal " + pages);
            var used = new HashSet<TextItem>();
            foreach (Ref r in reference)
            {
                TextItem? best = model.Pages.Count < r.Page ? null : Texts(model, r.Page)
                    .Where(t => !used.Contains(t) && t.Text.Replace(" ", "") == r.Text.Replace(" ", ""))
                    .OrderBy(t => Math.Abs(t.Baseline - r.Y) + Math.Abs(t.X - r.X)).FirstOrDefault();
                if (best == null)
                {
                    problems.Add("p" + r.Page + " '" + r.Text + "' missing");
                    continue;
                }
                used.Add(best);
                if (Math.Abs(best.Baseline - r.Y) > tolerance || Math.Abs(best.X - r.X) > tolerance)
                    problems.Add("p" + r.Page + " '" + r.Text + "' at (" + best.X + ", " + best.Baseline + "), Crystal (" + r.X + ", " + r.Y + ")");
            }
            for (int p = 1; p <= model.Pages.Count; p++)
                foreach (TextItem extra in Texts(model, p).Where(t => !used.Contains(t)))
                    problems.Add("p" + p + " '" + extra.Text + "' at " + extra.Baseline + " is not in Crystal's printout");
            Assert.True(problems.Count == 0, @case + ":\n" + string.Join("\n", problems.Take(30)));
        }

        [CrystalTheory]
        [InlineData("kt1_mid_80", 80)]
        [InlineData("kt1_mid_140", 140)]
        public void KeepTogetherSubreportMidPageTallerThanOnePageMovesAndSplits(string @case, int rows)
        {
            string details = Spacer(6000) + Section("Details", "S", 400, SubElement(0, keepTogether: true)) + NextSection();
            AssertLikeCrystal(@case, ReportXml(@case, details), SubRows(rows));
        }

        [CrystalTheory]
        [InlineData("kt1_mid_y200_80", 200, 600)]
        [InlineData("kt1_mid_y300_80", 300, 700)]
        public void KeepTogetherSubreportBelowTextMidPageTallerThanOnePage(string @case, int yTw, int secH)
        {
            string details = Spacer(6000)
                + Section("Details", "S", secH, Text("TOP", 0, 0, 3000, 180, "TOP", size: 8) + SubElement(yTw, keepTogether: true))
                + NextSection();
            AssertLikeCrystal(@case, ReportXml(@case, details), SubRows(80));
        }

        [CrystalFact]
        public void KeepTogetherSubreportAtTopOfPageOneAfterReportHeaderMovesToPageTwo()
        {
            string details = Section("Details", "S", 400, SubElement(0, keepTogether: true)) + NextSection();
            AssertLikeCrystal("kt2_top_p1_80", ReportXml("kt2_top_p1_80", details, suppressReportHeader: false), SubRows(80));
        }

        [CrystalFact]
        public void KeepTogetherSubreportAtTopOfCleanPageOneSplitsInPlace()
        {
            string details = Section("Details", "S", 400, SubElement(0, keepTogether: true)) + NextSection();
            AssertLikeCrystal("kt2_top_p1_norh_80", ReportXml("kt2_top_p1_norh_80", details, suppressReportHeader: true), SubRows(80));
        }

        [CrystalFact]
        public void KeepTogetherSubreportAtTopOfPageTwoSplitsInPlace()
        {
            string details = Section("Details", "SP", 300, Text("SP", 0, 0, 4000, 200, "SPACER", size: 8), "newPageAfter=\"true\"")
                + Section("Details", "S", 400, SubElement(0, keepTogether: true))
                + NextSection();
            AssertLikeCrystal("kt2_top_p2_80", ReportXml("kt2_top_p2_80", details), SubRows(80));
        }

        [CrystalFact]
        public void KeepTogetherSubreportFittingOnPageTwoMovesWithGap()
        {
            string details = Spacer(9000) + Section("Details", "S", 400, SubElement(0, keepTogether: true)) + NextSection();
            AssertLikeCrystal("kt3_fit_p2_35", ReportXml("kt3_fit_p2_35", details), SubRows(35));
        }

        [CrystalFact]
        public void KeepTogetherSubreportBelowTextFittingOnPageTwoMovesWithGap()
        {
            string details = Spacer(9000)
                + Section("Details", "S", 700, Text("TOP", 0, 0, 3000, 180, "TOP", size: 8) + SubElement(300, keepTogether: true))
                + NextSection();
            AssertLikeCrystal("kt3_fit_p2_y300_35", ReportXml("kt3_fit_p2_y300_35", details), SubRows(35));
        }

        [CrystalTheory]
        [InlineData("kt4_atTop_y300_57", 57)]
        [InlineData("kt4_atTop_y300_80", 80)]
        public void KeepTogetherSubreportBelowTextAtTopOfPageSplitsInPlace(string @case, int rows)
        {
            string details = Section("Details", "SP", 300, Text("SP", 0, 0, 4000, 200, "SPACER", size: 8), "newPageAfter=\"true\"")
                + Section("Details", "S", 700, Text("TOP", 0, 0, 3000, 180, "TOP", size: 8) + SubElement(300, keepTogether: true))
                + NextSection();
            AssertLikeCrystal(@case, ReportXml(@case, details), SubRows(rows));
        }

        [CrystalFact]
        public void FreeSubreportSpansThreePages()
        {
            string details = Spacer(6000) + Section("Details", "S", 400, SubElement(0, keepTogether: false)) + NextSection();
            AssertLikeCrystal("mp1_free_140", ReportXml("mp1_free_140", details), SubRows(140));
        }
    }
}
