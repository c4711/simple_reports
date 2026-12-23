using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SimpleReports.Data;
using SimpleReports.PageModel;
using SimpleReports.Tests;
using Xunit;
using static SimpleReports.Core.Tests.Layout.LayoutKit;

namespace SimpleReports.Core.Tests.Layout
{
    /// <summary>
    /// Where spanning lines and boxes end when their end section prints, is blank or is suppressed (T-LAY-23,
    /// doc/checks/WP32_span_ends.md): the sp_* cases of spikes/WP8_layout against Crystal's printout
    /// (tests/layout/crystal/wp32_crystal.tsv). Text, lines and boxes are compared: the same ones on each page, within
    /// 0.5 pt (1 pt for the box edges).
    /// </summary>
    public sealed class SpanEndCaseTests
    {
        private static readonly Lazy<ILookup<string, string[]>> Reference = new Lazy<ILookup<string, string[]>>(() =>
            File.ReadAllLines(Path.Combine(TestPaths.Root, "tests", "layout", "crystal", "wp32_crystal.tsv"))
                .Where(l => l.StartsWith("sp_", StringComparison.Ordinal)).Select(l => l.Split('\t')).ToLookup(c => c[0]));

        private static double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);

        [CrystalTheory]
        [InlineData("flow", "printed")]
        [InlineData("flow", "blank")]
        [InlineData("flow", "formula")]
        [InlineData("flow", "design")]
        [InlineData("flow", "mixed")]
        [InlineData("area", "printed")]
        [InlineData("area", "blank")]
        [InlineData("area", "formula")]
        [InlineData("area", "design")]
        [InlineData("area", "mixed")]
        [InlineData("newpage", "blank")]
        [InlineData("newpage", "formula")]
        [InlineData("newpage", "design")]
        public void SpanInTheGroupFooterEndsWhereItsEndSectionIs(string place, string state)
        {
            string bottom = place == "area" ? " printAtBottomOfPage=\"true\"" : "";
            string body = GroupStart("")
                + Footer("GFA", 300, Field("GF", "'GF ' & {T.g}", 0, 0, 3000, 240) + Span("GFB", 5), bottom)
                + Footer("GFM", 300, Text("GFM1", 0, 0, 3000, 240, "FOOTER-M"), bottom + (place == "newpage" ? " newPageAfter=\"true\"" : ""))
                + EndSection(state, bottom)
                + Footer("GFC", 300, Text("GFC1", 0, 0, 3000, 240, "FOOTER-C"), bottom);
            AssertLikeCrystal("sp_" + place + "_" + state, Frame("sp", body, Groups), Grouped(3, 4, 2));
        }

        [CrystalTheory]
        [InlineData("blank")]
        [InlineData("formula")]
        [InlineData("design")]
        public void SpanAcrossAPageBreakEndsBelowTheLastPrintedSection(string state)
        {
            string body = GroupStart(Span("GFB", 3)) + Footer("GFA", 300, Field("GF", "'GF ' & {T.g}", 0, 0, 3000, 240)) + EndSection(state, "")
                + Footer("GFC", 300, Text("GFC1", 0, 0, 3000, 240, "FOOTER-C"));
            AssertLikeCrystal("sp_break_" + state, Frame("sp", body, Groups), Grouped(5, 70));
        }

        [CrystalFact]
        public void ABottomAreaThatPrintsNothingEndsTheSpanAndDoesNotBreakThePage()
        {
            string body = GroupStart(Span("GFB", 3))
                + Footer("GFA", 300, Field("GF", "'GF ' & {T.g}", 0, 0, 3000, 240), " suppress=\"true\" printAtBottomOfPage=\"true\"")
                + EndSection("blank", " printAtBottomOfPage=\"true\"");
            AssertLikeCrystal("sp_area_empty", Frame("sp", body, Groups), Grouped(3, 4, 2));
        }

        [CrystalFact]
        public void SpanToASuppressedPageFooterEndsBelowTheContent()
        {
            string xml = Frame("sp", Section("Details", "D", 300, Field("D1", "{T.txt}", 0, 0, 3000, 240)))
                .Replace("<PageHeader name=\"PH\" height=\"30\">", "<PageHeader name=\"PH\" height=\"30\">" + Span("PF", 3))
                .Replace("<PageFooter name=\"PF\" height=\"30\">", "<PageFooter name=\"PF\" height=\"30\"><Conditional property=\"suppress\">PageNumber = 1</Conditional>");
            AssertLikeCrystal("sp_pagefooter", xml, Table(70));
        }

        private const string Groups = "<Groups><Group name=\"G\" on=\"{T.g}\"/></Groups>";

        private static string GroupStart(string headerExtra) =>
            Section("GroupHeader", "GH", 300, Field("GH1", "'GH ' & {T.g}", 0, 0, 3000, 240) + headerExtra, "group=\"G\"")
            + Section("Details", "D", 300, Field("D1", "{T.txt}", 0, 0, 3000, 240));

        private static string Footer(string name, int height, string content, string attributes = "") =>
            Section("GroupFooter", name, height, content, "group=\"G\"" + attributes);

        private static string EndSection(string state, string attributes)
        {
            string value = state == "blank" ? "''" : state == "mixed" ? "if {T.g} = 'GB' then 'FOOTER-B' else ''" : "'FOOTER-B'";
            if (state == "blank" || state == "mixed") attributes += " suppressBlank=\"true\"";
            if (state == "design") attributes += " suppress=\"true\"";
            return Footer("GFB", 360, (state == "formula" ? "<Conditional property=\"suppress\">{T.id} &gt; 0</Conditional>" : "")
                + Field("GFB1", value, 0, 0, 3000, 240), attributes);
        }

        /// <summary>The generator's line and box: they end 10 and 8 pt into the end section.</summary>
        private static string Span(string to, int y) =>
            "<Line name=\"VL\" x1=\"300\" y1=\"" + y + "\" x2=\"300\" y2=\"10\" width=\"1\" toSection=\"" + to + "\"/>"
            + "<Box name=\"BX\" x=\"350\" y=\"" + y + "\" w=\"100\" h=\"8\" width=\"1\" toSection=\"" + to + "\"/>";

        private static void AssertLikeCrystal(string @case, string xml, RowSet rows)
        {
            xml = xml.Replace("\"Liberation Sans\"", "\"Arial\"");
            PageModelDocument model = Render(xml, rows, fonts: WindowsFonts).PageModel!;
            List<string[]> reference = Reference.Value[@case].ToList();
            Assert.NotEmpty(reference);
            var problems = new List<string>();
            int pages = reference.Max(c => int.Parse(c[1], CultureInfo.InvariantCulture));
            if (model.Pages.Count != pages) problems.Add("pages: ours " + model.Pages.Count + ", Crystal " + pages);
            for (int p = 1; p <= Math.Min(pages, model.Pages.Count); p++)
            {
                List<string[]> page = reference.Where(c => c[1] == p.ToString(CultureInfo.InvariantCulture)).ToList();
                // Crystal draws the line as a thin filled rectangle and the box as four strokes: its sides are the vertical ones.
                Compare("line", p, 0.5, page.Where(c => c[2] == "rect").Select(c => (D(c[3]), D(c[6]))),
                    model.Pages[p - 1].Items.OfType<LineItem>().Select(l => (l.Y1, l.Y2)), problems);
                Compare("box", p, 1.0, page.Where(c => c[2] == "line" && c[4] == c[5] && D(c[4]) < 400).Select(c => (D(c[3]), D(c[6]))),
                    model.Pages[p - 1].Items.OfType<RectItem>().Select(r => (r.Y, r.Y + r.H)), problems);
                List<string> crystal = page.Where(c => c[2] == "text").OrderBy(c => D(c[3])).Select(c => c[7].Replace(" ", "")).ToList();
                List<TextItem> ours = Texts(model, p).OrderBy(t => t.Baseline).ToList();
                if (!crystal.SequenceEqual(ours.Select(t => t.Text.Replace(" ", ""))))
                    problems.Add("p" + p + " text: ours " + string.Join("|", ours.Select(t => t.Text)) + ", Crystal " + string.Join("|", crystal));
                else
                    Compare("text", p, 0.5, page.Where(c => c[2] == "text").Select(c => (D(c[3]), D(c[3]))), ours.Select(t => (t.Baseline, t.Baseline)), problems);
            }
            Assert.True(problems.Count == 0, @case + ":\n" + string.Join("\n", problems.Take(40)));
        }

        private static void Compare(string what, int page, double tolerance, IEnumerable<(double Y, double Y2)> crystal, IEnumerable<(double Y, double Y2)> ours, List<string> problems)
        {
            var c = crystal.OrderBy(i => i.Y).ToList();
            var o = ours.OrderBy(i => i.Y).ToList();
            if (c.Count != o.Count || c.Zip(o, (a, b) => Math.Abs(a.Y - b.Y) > tolerance || Math.Abs(a.Y2 - b.Y2) > tolerance).Any(x => x))
                problems.Add("p" + page + " " + what + ": ours " + string.Join(" ", o) + ", Crystal " + string.Join(" ", c));
        }
    }
}
