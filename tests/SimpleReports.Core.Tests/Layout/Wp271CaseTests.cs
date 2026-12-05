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
    /// The WP27.1 Crystal cases (spikes/WP27_subreport/WP27.Layout, doc/checks/WP27.1_subreport_border.md), rebuilt as
    /// SimpleReports reports and compared line by line and stroke by stroke with Crystal's printout
    /// (tests/layout/crystal/wp27_1_crystal.tsv): borderless, partial-border, dashed, dotted and double-border subreports.
    /// </summary>
    public sealed class Wp271CaseTests
    {
        private const double Tolerance = 0.5;
        private const double StrokeTolerance = 0.6;
        private const int Body = 13335;

        private sealed class Ref
        {
            public Ref(string[] c)
            {
                Case = c[0];
                Page = int.Parse(c[1], CultureInfo.InvariantCulture);
                Kind = c[2];
                Y = double.Parse(c[3], CultureInfo.InvariantCulture);
                X = double.Parse(c[4], CultureInfo.InvariantCulture);
                X2 = c[5].Length == 0 ? 0 : double.Parse(c[5], CultureInfo.InvariantCulture);
                Y2 = c[6].Length == 0 ? 0 : double.Parse(c[6], CultureInfo.InvariantCulture);
                Text = c[7];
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

        private static readonly Lazy<ILookup<string, Ref>> Reference = new Lazy<ILookup<string, Ref>>(() =>
            File.ReadAllLines(Path.Combine(TestPaths.Root, "tests", "layout", "crystal", "wp27_1_crystal.tsv"))
                .Where(l => l.Length > 0 && !l.StartsWith("#", StringComparison.Ordinal) && !l.StartsWith("case\t", StringComparison.Ordinal))
                .Select(l => new Ref(l.Split('\t'))).ToLookup(r => r.Case));

        private static string Arial(string xml) => xml.Replace("\"Liberation Sans\"", "\"Arial\"").Replace("\"Liberation Serif\"", "\"Times New Roman\"");

        private static string BorderAttr(string prefix)
        {
            switch (prefix)
            {
                case "nb": return "";
                case "bd": return " border=\"solid\"";
                case "top": return " border=\"solid none none none\"";
                case "bottom": return " border=\"none none solid none\"";
                case "left": return " border=\"none none none solid\"";
                case "double": return " border=\"double\"";
                case "dash": return " border=\"dash\"";
                case "dot": return " border=\"dot\"";
                default: throw new ArgumentException(prefix);
            }
        }

        private static RowSet SubRows(int count)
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
                string text = "S" + i.ToString("D3", CultureInfo.InvariantCulture) + " Zeile " + i.ToString(CultureInfo.InvariantCulture) + " von " + count.ToString(CultureInfo.InvariantCulture);
                rows.Add(new[] { Value.FromNumber(i), Value.FromString("G1"), Value.FromString(text) });
            }
            return new RowSet(fields, rows);
        }

        private static string SubElement(string prefix, int yTw = 0, int hTw = 300, bool keepTogether = false) =>
            "<Subreport name=\"Sub1\" x=\"" + Pt(1000) + "\" y=\"" + Pt(yTw) + "\" w=\"" + Pt(4320) + "\" h=\"" + Pt(hTw) + "\""
            + BorderAttr(prefix) + (keepTogether ? "" : " keepTogether=\"false\"") + ">"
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

        private static string Straddle(int room, int heightTw, string inner) =>
            Spacer(Body - room) + Section("Details", "S", heightTw, inner) + NextSection();

        private static string ReportXml(string name, string details) =>
            "<Report xmlns=\"urn:simplereports:v1\" name=\"" + name + "\"><Page size=\"Letter\" margins=\"18 18 18 18\"/>"
            + LayoutKit.Data
            + "<Sections>"
            + "<ReportHeader name=\"RH\" height=\"29.25\"/>"
            + "<PageHeader name=\"PH\" height=\"30\">" + Text("PH", 0, 0, 4000, 200, "PAGEHEADER", size: 8) + "</PageHeader>"
            + details
            + "<ReportFooter name=\"RF\" height=\"30\"/>"
            + "<PageFooter name=\"PF\" height=\"30\">" + Text("PF", 0, 0, 4000, 200, "PAGEFOOTER", size: 8) + "</PageFooter>"
            + "</Sections></Report>";

        private static void AssertLikeCrystal(string @case, string xml, RowSet subRows)
        {
            PageModelDocument model = Render(Arial(xml), Table(1), new Dictionary<string, RowSet> { ["Sub1"] = subRows }, fonts: WindowsFonts).PageModel!;
            List<Ref> all = Reference.Value[@case].ToList();
            List<Ref> reference = all.Where(r => r.Kind == "text").ToList();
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
                if (Math.Abs(best.Baseline - r.Y) > Tolerance || Math.Abs(best.X - r.X) > Tolerance)
                    problems.Add("p" + r.Page + " '" + r.Text + "' at (" + best.X + ", " + best.Baseline + "), Crystal (" + r.X + ", " + r.Y + ")");
            }
            for (int p = 1; p <= model.Pages.Count; p++)
                foreach (TextItem extra in Texts(model, p).Where(t => !used.Contains(t)))
                    problems.Add("p" + p + " '" + extra.Text + "' at " + extra.Baseline + " is not in Crystal's printout");

            // Check border lines: Crystal prints solid/double border sides as 1-pt filled rects and dashed/dotted sides as stroked lines.
            string prefix = @case.Substring(0, @case.IndexOf('_'));
            for (int p = 1; p <= Math.Min(model.Pages.Count, pages); p++)
            {
                List<LineItem> ours = model.Pages[p - 1].Items.OfType<LineItem>().ToList();
                if (prefix == "dash" || prefix == "dot")
                {
                    int crystalStrokes = all.Count(r => r.Page == p && (r.Kind == "line" || r.Kind == "rect"));
                    if ((ours.Count > 0) != (crystalStrokes > 0))
                        problems.Add("p" + p + " strokes: ours " + ours.Count + ", Crystal " + crystalStrokes);
                    foreach (LineItem l in ours.Where(l => l.Style != prefix))
                        problems.Add("p" + p + " line style '" + l.Style + "', expected '" + prefix + "'");
                }
                else
                {
                    List<(double X1, double Y1, double X2, double Y2)> crystal = all.Where(r => r.Page == p && r.Kind == "rect")
                        .Select(r => (r.Y2 - r.Y) <= 1.2
                            ? (r.X, 0.5 * (r.Y + r.Y2), r.X2, 0.5 * (r.Y + r.Y2))
                            : (0.5 * (r.X + r.X2), r.Y, 0.5 * (r.X + r.X2), r.Y2))
                        .ToList();
                    var usedLines = new HashSet<LineItem>();
                    foreach (var c in crystal)
                    {
                        LineItem? best = ours.Where(l => !usedLines.Contains(l))
                            .OrderBy(l => SegDist(l, c)).FirstOrDefault();
                        if (best == null || SegDist(best, c) > StrokeTolerance)
                        {
                            problems.Add($"p{p} border ({c.X1:F2},{c.Y1:F2})-({c.X2:F2},{c.Y2:F2}) missing or off");
                            continue;
                        }
                        usedLines.Add(best);
                    }
                    foreach (LineItem extra in ours.Where(l => !usedLines.Contains(l)))
                        problems.Add($"p{p} extra border ({extra.X1},{extra.Y1})-({extra.X2},{extra.Y2})");
                }
            }

            Assert.True(problems.Count == 0, @case + ":\n" + string.Join("\n", problems.Take(30)));
        }

        private static double SegDist(LineItem l, (double X1, double Y1, double X2, double Y2) c) =>
            Math.Max(
                Math.Max(Math.Abs(Math.Min(l.X1, l.X2) - c.X1), Math.Abs(Math.Min(l.Y1, l.Y2) - c.Y1)),
                Math.Max(Math.Abs(Math.Max(l.X1, l.X2) - c.X2), Math.Abs(Math.Max(l.Y1, l.Y2) - c.Y2)));

        // ------------------------------------------------------------------ multi-page splits & moves across all border styles

        [CrystalTheory]
        [InlineData("nb")]
        [InlineData("top")]
        [InlineData("bottom")]
        [InlineData("left")]
        [InlineData("double")]
        [InlineData("dash")]
        [InlineData("dot")]
        public void FreeSubreportSpansThreePages(string prefix)
        {
            string @case = prefix + "_mp1_140";
            string details = Spacer(6000) + Section("Details", "S", 400, SubElement(prefix, keepTogether: false)) + NextSection();
            AssertLikeCrystal(@case, ReportXml(@case, details), SubRows(140));
        }

        [CrystalTheory]
        [InlineData("nb")]
        [InlineData("top")]
        [InlineData("bottom")]
        [InlineData("left")]
        [InlineData("double")]
        [InlineData("dash")]
        [InlineData("dot")]
        public void KeepTogetherSubreportFittingOnPageTwoMovesWithBorderSpacing(string prefix)
        {
            string @case = prefix + "_kt3_35";
            string details = Spacer(9000) + Section("Details", "S", 400, SubElement(prefix, keepTogether: true)) + NextSection();
            AssertLikeCrystal(@case, ReportXml(@case, details), SubRows(35));
        }

        [CrystalFact]
        public void BorderlessKeepTogetherSubreportMidPageSpansFourPages()
        {
            string details = Spacer(6000) + Section("Details", "S", 400, SubElement("nb", keepTogether: true)) + NextSection();
            AssertLikeCrystal("nb_kt1_140", ReportXml("nb_kt1_140", details), SubRows(140));
        }

        [CrystalTheory]
        [InlineData("nb_kt1_y100_80", 100)]
        [InlineData("nb_kt1_y200_80", 200)]
        [InlineData("nb_kt1_y300_80", 300)]
        public void BorderlessKeepTogetherSubreportBelowTextMovesFromSubreportTop(string @case, int yTw)
        {
            string details = Spacer(6000)
                + Section("Details", "S", yTw + 400, Text("TOP", 0, 0, 3000, 180, "TOP", size: 8) + SubElement("nb", yTw: yTw, keepTogether: true))
                + NextSection();
            AssertLikeCrystal(@case, ReportXml(@case, details), SubRows(80));
        }

        [CrystalFact]
        public void BorderlessKeepTogetherSubreportAtTopOfPageTwoSplitsInPlace()
        {
            string details = Section("Details", "SP", 300, Text("SP", 0, 0, 4000, 200, "SPACER", size: 8), "newPageAfter=\"true\"")
                + Section("Details", "S", 400, SubElement("nb", keepTogether: true))
                + NextSection();
            AssertLikeCrystal("nb_kt2_p2_80", ReportXml("nb_kt2_p2_80", details), SubRows(80));
        }

        [CrystalFact]
        public void BorderlessKeepTogetherSubreportBelowTextAtTopOfPageSplitsInPlace()
        {
            string details = Section("Details", "SP", 300, Text("SP", 0, 0, 4000, 200, "SPACER", size: 8), "newPageAfter=\"true\"")
                + Section("Details", "S", 700, Text("TOP", 0, 0, 3000, 180, "TOP", size: 8) + SubElement("nb", yTw: 300, keepTogether: true))
                + NextSection();
            AssertLikeCrystal("nb_kt4_80", ReportXml("nb_kt4_80", details), SubRows(80));
        }

        // ------------------------------------------------------------------ section growth & border geometry in place

        [CrystalTheory]
        [InlineData("nb_v1", "nb", 2000, false, 8)]
        [InlineData("nb_v3", "nb", 800, false, 8)]
        [InlineData("nb_v5", "nb", 800, true, 8)]
        [InlineData("nb_small", "nb", 800, false, 1)]
        [InlineData("nb_small2", "nb", 400, false, 1)]
        [InlineData("nb_tight1", "nb", 300, false, 1)]
        [InlineData("bd_small", "bd", 800, false, 1)]
        [InlineData("top_v1", "top", 2000, false, 8)]
        [InlineData("top_tight1", "top", 300, false, 1)]
        [InlineData("bottom_v1", "bottom", 2000, false, 8)]
        [InlineData("double_v1", "double", 2000, false, 8)]
        public void SubreportSectionGrowthAndDesignHeight(string @case, string prefix, int secH, bool below, int rows)
        {
            string inner = SubElement(prefix) + (below ? Text("B", 0, 500, 900, 240, "BELOW") : "");
            AssertLikeCrystal(@case, ReportXml(@case, Straddle(9000, secH, inner)), SubRows(rows));
        }

        [CrystalTheory]
        [InlineData("nb")]
        [InlineData("bd")]
        [InlineData("top")]
        [InlineData("bottom")]
        [InlineData("left")]
        [InlineData("double")]
        [InlineData("dash")]
        [InlineData("dot")]
        public void SubreportBelowSectionTopDrawsUnclippedTopBorder(string prefix)
        {
            string @case = prefix + "_y300";
            AssertLikeCrystal(@case, ReportXml(@case, Straddle(9000, 800, SubElement(prefix, yTw: 300))), SubRows(8));
        }

        // ------------------------------------------------------------------ start room (design height + bottom gap) & bottom slack

        [CrystalTheory]
        [InlineData("nb_v4_room290", "nb", 290)]
        [InlineData("nb_v4_room300", "nb", 300)]
        [InlineData("top_v4_room300", "top", 300)]
        [InlineData("bottom_v4_room320", "bottom", 320)]
        [InlineData("bottom_v4_room340", "bottom", 340)]
        [InlineData("double_v4_room360", "double", 360)]
        [InlineData("double_v4_room380", "double", 380)]
        public void SubreportStartsOnlyWhereDesignHeightPlusBottomBorderFits(string @case, string prefix, int room)
        {
            AssertLikeCrystal(@case, ReportXml(@case, Straddle(room, 800, SubElement(prefix, hTw: 300))), SubRows(8));
        }

        [CrystalTheory]
        [InlineData("nb_v7_room240", "nb", 240)]
        [InlineData("top_v7_room250", "top", 250)]
        [InlineData("left_v7_room250", "left", 250)]
        [InlineData("bottom_v7_room260", "bottom", 260)]
        [InlineData("bottom_v7_room270", "bottom", 270)]
        [InlineData("double_v7_room300", "double", 300)]
        [InlineData("double_v7_room310", "double", 310)]
        [InlineData("dash_v7_room260", "dash", 260)]
        [InlineData("dash_v7_room270", "dash", 270)]
        [InlineData("dot_v7_room260", "dot", 260)]
        [InlineData("dot_v7_room270", "dot", 270)]
        public void SubreportBottomSlackDependsOnBottomBorder(string @case, string prefix, int room)
        {
            AssertLikeCrystal(@case, ReportXml(@case, Straddle(room, 800, SubElement(prefix, hTw: 100))), SubRows(8));
        }
    }
}
