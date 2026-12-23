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
    /// Which sections count as blank for "suppress blank section", and what a report or subreport without records prints
    /// (T-LAY-24, doc/checks/WP32_span_ends.md): the bl_* and em_* cases of spikes/WP8_layout against Crystal's printout
    /// (tests/layout/crystal/wp32_crystal.tsv). The same texts, lines and boxes on each page, within 0.5 pt (1 pt for lines
    /// and boxes).
    /// </summary>
    public sealed class BlankAndEmptyCaseTests
    {
        private static readonly Lazy<ILookup<string, string[]>> Reference = new Lazy<ILookup<string, string[]>>(() =>
            File.ReadAllLines(Path.Combine(TestPaths.Root, "tests", "layout", "crystal", "wp32_crystal.tsv"))
                .Where(l => l.StartsWith("bl_", StringComparison.Ordinal) || l.StartsWith("em_", StringComparison.Ordinal))
                .Select(l => l.Split('\t')).ToLookup(c => c[0]));

        private const string Hidden = "HIDDEN";
        private const string Groups = "<Groups><Group name=\"G\" on=\"{T.g}\"/></Groups>";
        private const string TwoGroups = "<Groups><Group name=\"G\" on=\"{T.g}\"/><Group name=\"G2\" on=\"{T.txt}\"/></Groups>";

        // ------------------------------------------------------------------ blank sections

        [CrystalFact]
        public void ASectionIsBlankWhenItHasFieldsTextsOrSubreportsAndNonePrints() =>
            BlankSections("bl_details", new[]
            {
                ("empty", ""), ("nullfield", Null("if {T.id} < 0 then {T.txt}")), ("emptyformula", Null("''")), ("spaces", Null("'   '")),
                ("line", Line("L1")), ("box", Box("B1")), ("lineandnull", Line("L2") + Null("''")), ("suppressedline", Line("L3", " suppress=\"true\"")),
                ("suppressedtext", Suppressed("T1")),
                ("formulasuppressedtext", Text("T2", 0, 0, 3000, 240, Hidden, inner: "<Conditional property=\"suppress\">{T.id} &gt; 0</Conditional>")),
                ("textspaces", Text("T3", 0, 0, 3000, 240, "   ")), ("emptysub", Sub("Sub1", 0, 300, SubText())),
            }, Table(0, "S"));

        [CrystalFact]
        public void TextsAndSubreportsThatShowNothingAreContentAndLinesAreNot() =>
            BlankSections("bl_details2", new[]
            {
                ("textempty", Text("T1", 0, 0, 3000, 240, "")), ("textfield", Text("T2", 0, 0, 3000, 240, " ")),
                ("subnothing", Sub("Sub1", 0, 300, SubText(" suppress=\"true\""))), ("boxandnull", Box("B2") + Null("''")),
                ("lineandhidden", Suppressed("T3") + Line("L4")), ("lineandspaces", Text("T4", 0, 0, 3000, 240, "   ") + Line("L5")),
                ("spanandnull", Null("''") + "<Line name=\"VS\" x1=\"300\" y1=\"5\" x2=\"300\" y2=\"5\" width=\"1\" toSection=\"Kend\"/>"),
                ("end", Text("T5", 0, 0, 3000, 240, "END")), ("suppressednull", Suppressed("T6") + Null("''")),
                ("lineandsub", Line("L6") + Sub("Sub2", 0, 200, SubText(" suppress=\"true\""))),
            }, Table(0, "S"));

        [CrystalFact]
        public void TheSameHoldsAtTheBottomOfThePage()
        {
            const string bottom = " printAtBottomOfPage=\"true\"";
            string body = Section("GroupHeader", "GH", 300, Field("GH1", "'GH ' & {T.g}", 0, 0, 3000, 240), "group=\"G\"")
                + Section("Details", "D", 300, Field("D1", "{T.txt}", 0, 0, 3000, 240))
                + Section("GroupFooter", "GF", 300, Field("GF1", "'GF ' & {T.g}", 0, 0, 3000, 240), "group=\"G\"" + bottom);
            foreach (var (kind, content) in new[] { ("empty", ""), ("nullfield", Null("if {T.id} < 0 then {T.txt}")), ("line", Line("L1")) })
                body += Section("GroupFooter", "K" + kind, 600, content, "group=\"G\" suppressBlank=\"true\"" + bottom)
                    + Section("GroupFooter", "M" + kind, 300, Text("T" + kind, 0, 0, 4000, 240, "AFTER-" + kind.ToUpperInvariant()), "group=\"G\"" + bottom);
            AssertLikeCrystal("bl_area", Frame("bl", body, Groups), Grouped(3, 4));
        }

        // ------------------------------------------------------------------ no records

        [CrystalTheory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        public void AReportWithoutRecordsPrintsItsSectionsOnce(int groups) =>
            AssertLikeCrystal("em_main_" + groups, EmptyMain(groups), Table(0));

        [CrystalFact]
        public void SuppressBlankAndNewPageAfterHoldWithoutRecords()
        {
            AssertLikeCrystal("em_main_blank", EmptyMain(1, " suppressBlank=\"true\"",
                Section("Details", "D2", 600, Field("ONLYNULL", "{T.txt}", 0, 0, 3000, 240), "suppressBlank=\"true\"")), Table(0));
            AssertLikeCrystal("em_main_breaks", EmptyMain(1, footerAttributes: " newPageAfter=\"true\""), Table(0));
        }

        [CrystalTheory]
        [InlineData(0, "")]
        [InlineData(1, "convertNullToDefault=\"true\"")]
        [InlineData(2, "convertNullToDefault=\"true\" convertOtherNullsToDefault=\"true\"")]
        public void FieldsStayNullWithoutRecordsWhateverTheNullOptions(int level, string options)
        {
            string xml = EmptyMain(1);
            foreach (string n in new[] { "RH", "GH", "D", "GF", "RF" })
            {
                string fields = Field(n + "1", "'" + n + "1 ' & ToText({T.id}, '0')", 5000, 0, 1000, 240)
                    + Field(n + "2", "if {T.id} = 0 then '" + n + "2 ZERO' else '" + n + "2 NOT'", 6000, 0, 1500, 240)
                    + Field(n + "3", "'" + n + "3' & {T.txt}", 7500, 0, 1000, 240)
                    + Field(n + "4", "'" + n + "4 ' & ToText(Sum({T.id}), '0')", 8500, 0, 1000, 240)
                    + Field(n + "5", "if IsNull({T.id}) then '" + n + "5'", 9500, 0, 1000, 240);
                int at = xml.IndexOf("<Text name=\"T" + (n.StartsWith("G", StringComparison.Ordinal) ? n + "0" : n) + "\"", StringComparison.Ordinal);
                xml = xml.Insert(at, fields);
            }
            AssertLikeCrystal("em_main_default" + level, xml.Replace("<Data>", "<Options " + options + "/><Data>"), Table(0));
        }

        [CrystalFact]
        public void RecordFunctionsWithoutRecords()
        {
            string[] tests = { "OnFirstRecord", "OnLastRecord", "IsNull({T.id})", "PreviousIsNull({T.id})", "NextIsNull({T.id})",
                "Count({T.id}) = 0", "Count({T.id}) > 0", "Count({T.id}, {T.g}) = 0" };
            string details = string.Concat(tests.Select((t, i) =>
                Section("Details", "Q" + i, 300, Field("QF" + i, "if " + t + " then 'T: " + t + "' else 'F: " + t + "'", 0, 0, 5000, 240))));
            AssertLikeCrystal("em_main_special", EmptyMain(1, details: details), Table(0));
        }

        [CrystalFact]
        public void ASubreportInAReportWithoutRecordsPrintsItsOwnRecords() =>
            AssertLikeCrystal("em_main_sub", EmptyMain(1, inDetails: Sub("Sub1", 5040, 300, SubText()), inFooter: Sub("Sub2", 5040, 300, SubText())),
                Table(0), Table(2, "S"));

        [CrystalTheory]
        [InlineData(0)]
        [InlineData(1)]
        public void ASubreportWithoutRecordsPrintsItsSectionsOnce(int groups)
        {
            string sections = Section("ReportHeader", "SRH", 300, Fill("SRH", "RH")) + Section("PageHeader", "SPH", 600, "")
                + Bands(groups, "S") + Section("ReportFooter", "SRF", 300, Fill("SRF", "RF")) + Section("PageFooter", "SPF", 600, "");
            string body = Section("Details", "D", 400, Field("DM", "'MAIN ' & ToText({T.id}, '0')", 0, 0, 3000, 240)
                + Sub("Sub1", 5040, 300, sections, groups == 1 ? Groups : ""));
            AssertLikeCrystal("em_sub_" + groups, Frame("em", body), Table(2), Table(0, "S"));
        }

        // ------------------------------------------------------------------ the generator's layouts

        private static string Null(string formula) => Field("F" + Math.Abs(formula.Length), formula, 0, 0, 3000, 240);

        private static string Suppressed(string name) => Text(name, 0, 0, 3000, 240, Hidden, attributes: "suppress=\"true\"");

        private static string Line(string name, string attributes = "") =>
            "<Line name=\"" + name + "\" x1=\"250\" y1=\"15\" x2=\"400\" y2=\"15\" width=\"1\"" + attributes + "/>";

        private static string Box(string name) => "<Box name=\"" + name + "\" x=\"250\" y=\"5\" w=\"150\" h=\"15\" width=\"1\"/>";

        private static string Sub(string name, int x, int height, string sections, string head = "") =>
            "<Subreport name=\"" + name + "\" x=\"" + Pt(x) + "\" y=\"0\" w=\"216\" h=\"" + Pt(height) + "\" border=\"solid\" keepTogether=\"false\">"
            + LayoutKit.Data + head + "<Sections>" + sections + "</Sections></Subreport>";

        private static string SubText(string attributes = "") => Section("Details", "SD", 240, Field("S", "{T.txt}", 0, 0, 3000, 240), attributes);

        private static void BlankSections(string @case, (string Kind, string Content)[] kinds, RowSet subreport)
        {
            string body = Section("Details", "D", 300, Text("M0", 0, 0, 3000, 240, "START"));
            foreach (var (kind, content) in kinds)
                body += Section("Details", "K" + kind, 600, content, "suppressBlank=\"true\"")
                    + Section("Details", "M" + kind, 300, Text("X" + kind, 0, 0, 4000, 240, "AFTER-" + kind.ToUpperInvariant()));
            AssertLikeCrystal(@case, Frame("bl", body), Table(1), subreport);
        }

        /// <summary>A text, a null test, the record number and a line.</summary>
        private static string Fill(string prefix, string name) =>
            Text("T" + prefix, 0, 0, 1500, 240, name + "-TEXT")
            + Field("N" + prefix, "if IsNull({T.id}) then 'NULL' else 'VALUE ' & ToText({T.id}, '0')", 1500, 0, 1000, 240)
            + Field("R" + prefix, "'REC ' & ToText(RecordNumber, '0')", 2500, 0, 1500, 240)
            + "<Line name=\"L" + prefix + "\" x1=\"0\" y1=\"14\" x2=\"200\" y2=\"14\" width=\"1\"/>";

        private static string Bands(int groups, string prefix, string attributes = "", string details = "", string footerAttributes = "",
            string inDetails = "", string inFooter = "")
        {
            string[] names = { "G", "G2" };
            string xml = "";
            for (int g = 0; g < groups; g++)
                xml += Section("GroupHeader", prefix + "GH" + g, 300, Fill(prefix + "GH" + g, "GH" + (g + 1)), "group=\"" + names[g] + "\"" + attributes);
            xml += Section("Details", prefix + "D", inDetails.Length > 0 ? 800 : 300, Fill(prefix + "D", "D") + inDetails, attributes) + details;
            for (int g = groups - 1; g >= 0; g--)
                xml += Section("GroupFooter", prefix + "GF" + g, inFooter.Length > 0 ? 800 : 300, Fill(prefix + "GF" + g, "GF" + (g + 1)) + inFooter,
                    "group=\"" + names[g] + "\"" + attributes + footerAttributes);
            return xml;
        }

        private static string EmptyMain(int groups, string attributes = "", string details = "", string footerAttributes = "", string inDetails = "", string inFooter = "") =>
            Frame("em", Bands(groups, "", attributes, details, footerAttributes, inDetails, inFooter), groups == 0 ? "" : groups == 1 ? Groups : TwoGroups,
                    Fill("RH", "RH"), Fill("RF", "RF"), reportHeaderAttributes: "height=\"15\"")
                .Replace("<PageHeader name=\"PH\" height=\"30\">", "<PageHeader name=\"PH\" height=\"30\">"
                    + Field("RPH", "'PH-REC ' & ToText(RecordNumber, '0')", 5000, 0, 1500, 240));

        // ------------------------------------------------------------------ comparison

        private static double D(string s) => double.Parse(s, CultureInfo.InvariantCulture);

        private static void AssertLikeCrystal(string @case, string xml, RowSet rows, RowSet? subreport = null)
        {
            var subreports = subreport == null ? null : new Dictionary<string, RowSet> { ["Sub1"] = subreport, ["Sub2"] = subreport };
            if (subreports != null && !xml.Contains("\"Sub2\"")) subreports.Remove("Sub2");
            PageModelDocument model = Render(xml.Replace("\"Liberation Sans\"", "\"Arial\""), rows, subreports, fonts: WindowsFonts).PageModel!;
            List<string[]> reference = Reference.Value[@case].ToList();
            Assert.NotEmpty(reference);
            var problems = new List<string>();
            int pages = reference.Max(c => int.Parse(c[1], CultureInfo.InvariantCulture));
            if (model.Pages.Count != pages) problems.Add("pages: ours " + model.Pages.Count + ", Crystal " + pages);
            for (int p = 1; p <= Math.Min(pages, model.Pages.Count); p++)
            {
                List<string[]> page = reference.Where(c => c[1] == p.ToString(CultureInfo.InvariantCulture)).ToList();
                Compare("text", p, 0.5, page.Where(c => c[2] == "text").Select(c => (c[7].Replace(" ", ""), D(c[3]), D(c[3]))),
                    Texts(model, p).Where(t => t.Text.Trim().Length > 0).Select(t => (t.Text.Replace(" ", ""), t.Baseline, t.Baseline)), problems);
                // Crystal draws a line as a thin filled rectangle below its position and the box as four strokes: its sides are the vertical ones.
                Compare("line", p, 1.01, page.Where(c => c[2] == "rect").Select(c => At(Direction(D(c[4]), D(c[5])), D(c[3]), D(c[6]))),
                    model.Pages[p - 1].Items.OfType<LineItem>().Where(l => !IsBorder(l))
                        .Select(l => At(Direction(l.X1, l.X2), l.Y1, l.Y2)), problems);
                Compare("box", p, 1.01, page.Where(c => c[2] == "line" && c[4] == c[5] && D(c[4]) < 300).Select(c => ("", D(c[3]), D(c[6]))),
                    model.Pages[p - 1].Items.OfType<RectItem>().Select(r => ("", r.Y, r.Y + r.H)), problems);
            }
            Assert.True(problems.Count == 0, @case + ":\n" + string.Join("\n", problems.Take(40)));
        }

        /// <summary>A horizontal line by its middle, a vertical one by its ends.</summary>
        private static (string, double, double) At(string direction, double y1, double y2) =>
            direction == "vertical" ? (direction, y1, y2) : (direction, (y1 + y2) / 2, (y1 + y2) / 2);

        /// <summary>The borders of the subreports; the reference does not have them either.</summary>
        private static bool IsBorder(LineItem l) => l.Source != null && l.Source.LastIndexOf("/elem:Sub", StringComparison.Ordinal) is int i && i >= 0
            && l.Source.IndexOf('/', i + 1) < 0;

        private static string Direction(double x1, double x2) => Math.Abs(x2 - x1) < 2 ? "vertical" : "horizontal";

        private static void Compare(string what, int page, double tolerance, IEnumerable<(string Key, double Y, double Y2)> crystal,
            IEnumerable<(string Key, double Y, double Y2)> ours, List<string> problems)
        {
            var c = crystal.OrderBy(i => i.Key, StringComparer.Ordinal).ThenBy(i => i.Y).ToList();
            var o = ours.OrderBy(i => i.Key, StringComparer.Ordinal).ThenBy(i => i.Y).ToList();
            if (c.Count != o.Count || c.Zip(o, (a, b) => a.Key != b.Key || Math.Abs(a.Y - b.Y) > tolerance || Math.Abs(a.Y2 - b.Y2) > tolerance).Any(x => x))
                problems.Add("p" + page + " " + what + ":\n  ours    " + string.Join(" ", o) + "\n  Crystal " + string.Join(" ", c));
        }
    }
}
