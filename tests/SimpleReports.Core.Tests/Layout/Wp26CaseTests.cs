using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.PageModel;
using SimpleReports.Processing;
using SimpleReports.Tests;
using Xunit;
using static SimpleReports.Core.Tests.Layout.LayoutKit;

namespace SimpleReports.Core.Tests.Layout
{
    /// <summary>
    /// The WP26.2 Crystal cases (spikes/WP26_templates/WP26.Layout, doc/checks/WP26_layout.md), rebuilt as SimpleReports
    /// reports and compared line by line with Crystal's printout (tests/layout/crystal/wp26_crystal.tsv): T-LAY-17 numbers
    /// too wide for their field, T-LAY-19 page splits (empty space below the cut, fixed texts of several lines, keep object
    /// together, lines and boxes, subreports, repeated group headers in a subreport). Arial and Times New Roman, as in WP8.
    /// </summary>
    public sealed class Wp26CaseTests
    {
        private const double Tolerance = 0.5;

        /// <summary>The body of page 1 in the frame is 13,920 tw minus the 585 tw report header.</summary>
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
            File.ReadAllLines(Path.Combine(TestPaths.Root, "tests", "layout", "crystal", "wp26_crystal.tsv"))
                .Where(l => l.Length > 0 && !l.StartsWith("#", StringComparison.Ordinal) && !l.StartsWith("case\t", StringComparison.Ordinal))
                .Select(l => new Ref(l.Split('\t'))).ToLookup(r => r.Case));

        private static string Arial(string xml) => xml.Replace("\"Liberation Sans\"", "\"Arial\"").Replace("\"Liberation Serif\"", "\"Times New Roman\"");

        /// <summary>Every Crystal text line of the case is in our Page Model on the same page within 0.5 pt, and nothing else.</summary>
        private static void AssertLikeCrystal(string @case, string xml, RowSet rows, IDictionary<string, RowSet>? subreports = null, double tolerance = Tolerance)
        {
            PageModelDocument model = Render(Arial(xml), rows, subreports, fonts: WindowsFonts).PageModel!;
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

        /// <summary>Details a is the spacer that leaves <paramref name="room"/> twips of page 1's body for the test section.</summary>
        private static string Straddle(int room, int height, string content, string attributes = "") =>
            Spacer(Body - room) + Section("Details", "S", height, content, attributes) + Section("Details", "N", 300, Text("N", 0, 0, 3000, 240, "NEXT-SECTION"));

        private static string Line(int top) => "<Line name=\"L\" x1=\"0\" y1=\"" + Pt(top) + "\" x2=\"150\" y2=\"" + Pt(top) + "\" width=\"1\"/>";

        // ------------------------------------------------------------------ T-LAY-19: empty space below the cut (s, e)

        [CrystalTheory]
        [InlineData(200, 1440)]
        [InlineData(400, 2400)]
        [InlineData(600, 1440)]
        [InlineData(800, 2400)]
        [InlineData(1000, 1440)]
        [InlineData(1400, 2400)]
        public void TheEmptyRestOfASectionContinuesOnTheNextPage(int room, int height)
        {
            // Rooms below 585 tw cut the spacer itself (the frame's report header takes 585 tw of page 1).
            string body = Spacer(13920 - room) + Section("Details", "S", height, Text("S", 0, 0, 3000, 200, "LINE", size: 8))
                + Section("Details", "N", 300, Text("N", 0, 0, 3000, 240, "NEXT-SECTION"));
            AssertLikeCrystal("s1_room" + room + "_h" + height, Frame("s1", body), Table(1));
        }

        [CrystalTheory]
        [InlineData(false, "s5_records")]
        [InlineData(true, "s5_kt")]
        public void RecordsWithEmptySpaceBelowTheirLine(bool keep, string @case)
        {
            string body = Section("Details", "D", 1500, Field("D", "{T.txt}", 0, 0, 3000, 200, size: 8), keep ? "keepTogether=\"true\"" : "");
            AssertLikeCrystal(@case, Frame("s5", body), Table(30));
        }

        [CrystalTheory]
        [InlineData("last")]
        [InlineData("lastfooter")]
        [InlineData("newpageafter")]
        [InlineData("newpagebefore")]
        [InlineData("suppressed")]
        [InlineData("reset")]
        [InlineData("tall")]
        [InlineData("keep")]
        public void TheEmptyRestTakesItsSpaceAlsoAtTheEndOrBeforeAPageBreak(string variant)
        {
            string attributes = variant == "newpageafter" ? "newPageAfter=\"true\"" : variant == "reset" ? "newPageAfter=\"true\" resetPageNumberAfter=\"true\""
                : variant == "keep" ? "keepTogether=\"true\"" : "";
            string body = Spacer(Body - 400) + Section("Details", "S", variant == "tall" ? 32000 : 1440, Text("S", 0, 0, 3000, 200, "LINE", size: 8), attributes);
            if (variant != "last" && variant != "lastfooter")
                body += Section("Details", "N", 300, Text("N", 0, 0, 3000, 240, "NEXT-SECTION"),
                    variant == "newpagebefore" ? "newPageBefore=\"true\"" : variant == "suppressed" ? "suppress=\"true\"" : "");
            string xml = Frame("e", body, reportFooter: variant == "lastfooter" ? Text("RF", 0, 0, 3000, 240, "REPORT-FOOTER") : "");
            if (variant != "lastfooter") xml = xml.Replace("<ReportFooter name=\"RF\" height=\"30\">", "<ReportFooter name=\"RF\" height=\"30\" suppress=\"true\">");
            AssertLikeCrystal("e_" + variant, xml, Table(1));
        }

        [CrystalTheory]
        [InlineData(37)]
        [InlineData(38)]
        [InlineData(39)]
        [InlineData(40)]
        [InlineData(41)]
        [InlineData(42)]
        public void ARepeatedGroupHeaderAndTheRestOfACutOne(int size)
        {
            string body = Section("GroupHeader", "GH", 700, Field("GH", "'GH ' & {T.g}", 0, 0, 3000, 240), "group=\"G\" repeatOnNewPage=\"true\"")
                + Section("Details", "D", 300, Field("D", "{T.txt}", 0, 0, 3000, 240))
                + Section("GroupFooter", "GF", 300, Field("GF", "'GF ' & {T.g}", 0, 0, 3000, 240), "group=\"G\"");
            AssertLikeCrystal("e3_header" + size, Frame("e3", body, "<Groups><Group name=\"G\" on=\"{T.g}\"/></Groups>"), Grouped(size, 5));
        }

        // ------------------------------------------------------------------ T-LAY-19: texts of several lines, keep object together (m, k)

        [CrystalTheory]
        [InlineData(2, 220)]
        [InlineData(2, 240)]
        [InlineData(2, 460)]
        [InlineData(3, 300)]
        [InlineData(3, 480)]
        [InlineData(3, 690)]
        [InlineData(5, 240)]
        [InlineData(5, 520)]
        [InlineData(5, 700)]
        public void AFixedTextIsSplitBetweenItsLines(int lines, int room)
        {
            AssertLikeCrystal("m3_" + lines + "l_room" + room, Frame("m3", Straddle(room, lines * 240, Text("S", 0, 0, 3000, lines * 240, Lines("M", lines)))), Table(1));
        }

        [CrystalTheory]
        [InlineData("beside", 300)]
        [InlineData("beside", 520)]
        [InlineData("beside", 800)]
        [InlineData("lower", 300)]
        [InlineData("lower", 520)]
        [InlineData("lower", 700)]
        [InlineData("grow", 300)]
        [InlineData("grow", 700)]
        [InlineData("field", 300)]
        [InlineData("field", 400)]
        [InlineData("cut", 300)]
        [InlineData("cut", 520)]
        [InlineData("tall", 300)]
        [InlineData("tall", 400)]
        public void ElementsBesideAndBelowASplitText(string variant, int room)
        {
            string content;
            int height = 900;
            switch (variant)
            {
                case "beside":
                    content = Text("S", 0, 0, 3000, 720, Lines("M", 3)) + Text("B", 4000, 480, 3000, 240, "BESIDE") + Text("T", 7000, 0, 3000, 240, "TOP");
                    break;
                case "lower":
                    content = Text("S", 0, 100, 3000, 720, Lines("M", 3)) + Text("B", 0, 900, 3000, 240, "BELOW");
                    height = 1200;
                    break;
                case "grow":
                    content = Text("S", 0, 0, 3000, 720, Lines("M", 3)) + Text("G", 4000, 0, 3000, 240, Lines("G", 6), grow: true);
                    break;
                case "field":
                    content = Field("S", "'aaaaaaaa bbbbbbbb cccccccc dddddddd eeeeeeee ffffffff'", 0, 0, 1500, 720);
                    break;
                case "cut":
                    content = Text("S", 0, 0, 3000, 720, Lines("M", 6));
                    break;
                default:
                    content = Text("S", 0, 0, 3000, 1100, Lines("M", 2));
                    height = 1200;
                    break;
            }
            AssertLikeCrystal("m4_" + variant + "_room" + room, Frame("m4", Straddle(room, height, content)), Table(1));
        }

        [CrystalTheory]
        [InlineData(false, 100)]
        [InlineData(false, 232)]
        [InlineData(false, 400)]
        [InlineData(true, 232)]
        [InlineData(true, 520)]
        public void KeepObjectTogetherMovesWhatFollowsTheElement(bool keep, int room)
        {
            string suffix = (keep ? "_okt" : "_free") + "_room" + room;
            AssertLikeCrystal("k1_one" + suffix, Frame("k1", Straddle(room, 300, Text("S", 0, 0, 3000, 240, "ONE", keepTogether: keep))), Table(1));
            AssertLikeCrystal("k2_beside" + suffix, Frame("k2", Straddle(room, 900, Text("S", 0, 0, 3000, 720, Lines("M", 3), keepTogether: keep)
                + Text("B", 4000, 480, 3000, 240, "BESIDE", keepTogether: keep) + Text("T", 7000, 0, 3000, 240, "TOP", keepTogether: keep))), Table(1));
            AssertLikeCrystal("k3_lower" + suffix, Frame("k3", Straddle(room, 1000, Text("T", 0, 0, 3000, 200, "TOP", size: 8, keepTogether: keep)
                + Text("S", 0, 300, 3000, 240, "MIDDLE", keepTogether: keep) + Text("B", 4000, 340, 3000, 240, "RIGHT", keepTogether: keep)
                + Text("L", 0, 700, 3000, 240, "LOW", keepTogether: keep))), Table(1));
            AssertLikeCrystal("k6_field" + suffix, Frame("k6", Straddle(room, 900, Field("F", "{T.txt}", 0, 0, 3000, 240, keepTogether: keep)
                + Field("G", "{T.txt}", 4000, 300, 3000, 240, keepTogether: keep))), Table(1));
        }

        [CrystalTheory]
        [InlineData(100)]
        [InlineData(300)]
        [InlineData(520)]
        public void LinesAndBoxesAreCutAtTheBodyBottom(int room)
        {
            string line = Straddle(room, 900, Text("T", 0, 0, 3000, 200, "TOP", size: 8)
                + "<Line name=\"V\" x1=\"200\" y1=\"0\" x2=\"200\" y2=\"45\" width=\"1\"/><Line name=\"H\" x1=\"0\" y1=\"44\" x2=\"200\" y2=\"44\" width=\"1\"/>");
            PageModelDocument model = Render(Arial(Frame("k4", line)), Table(1), fonts: WindowsFonts).PageModel!;
            AssertLikeCrystal("k4_line_free_room" + room, Frame("k4", line), Table(1));
            // The vertical line ends at the body bottom on page 1 (when the section starts there) and continues from the top.
            List<LineItem> vertical = model.Pages.SelectMany(p => p.Items.OfType<LineItem>().Where(l => l.X1 == l.X2 && l.X1 > 200)).ToList();
            Assert.Equal(room > 200 ? 2 : 1, vertical.Count);

            string box = Straddle(room, 900, Text("T", 100, 20, 3000, 200, "TOP", size: 8) + "<Box name=\"BX\" x=\"0\" y=\"0\" w=\"250\" h=\"40\" width=\"1\"/>");
            AssertLikeCrystal("k5_box_free_room" + room, Frame("k5", box), Table(1));
            PageModelDocument boxed = Render(Arial(Frame("k5", box)), Table(1), fonts: WindowsFonts).PageModel!;
            var rects = boxed.Pages.SelectMany(p => p.Items.OfType<RectItem>().Select(r => (p.Number, r.Y, Bottom: r.Y + r.H))).ToList();
            Assert.Equal(2, rects.Count);
            Assert.Equal(744, rects[0].Bottom, 1);
            Assert.Equal(48, rects[1].Y, 1);
        }

        // ------------------------------------------------------------------ T-LAY-19: subreports (u, v, g1)

        private const string SubSections =
            "<Sections><ReportHeader name=\"SRH\" height=\"29.25\" suppress=\"true\"/><PageHeader name=\"SPH\" height=\"30\" suppress=\"true\"/>"
            + "<Details name=\"SD\" height=\"12\"><Field name=\"SF\" x=\"0\" y=\"0\" w=\"216\" h=\"12\" font=\"Liberation Sans\" size=\"10\" value=\"{T.txt}\"/></Details>"
            + "<ReportFooter name=\"SRF\" height=\"30\" suppress=\"true\"/><PageFooter name=\"SPF\" height=\"30\" suppress=\"true\"/></Sections>";

        private static string Sub(int heightTw = 300) =>
            "<Subreport name=\"Sub1\" x=\"50\" y=\"0\" w=\"216\" h=\"" + Pt(heightTw) + "\" border=\"solid\" keepTogether=\"false\">" + LayoutKit.Data + SubSections + "</Subreport>";

        [CrystalTheory]
        [InlineData("u1_grow_room300")]
        [InlineData("u1_grow_room520")]
        [InlineData("u2_sub_room300")]
        [InlineData("u2_sub_room520")]
        [InlineData("u3_sub_room300")]
        [InlineData("u3_sub_room520")]
        [InlineData("u4_sub_room300")]
        [InlineData("u4_sub_room520")]
        public void GrowingTextAndSubreportsCutInASectionWithDesignSpaceBelowThem(string @case)
        {
            int room = int.Parse(@case.Substring(@case.Length - 3), CultureInfo.InvariantCulture);
            int height = @case.StartsWith("u3", StringComparison.Ordinal) ? 3600 : @case.StartsWith("u4", StringComparison.Ordinal) ? 800 : 2000;
            string content = @case.StartsWith("u1", StringComparison.Ordinal) ? Text("S", 0, 0, 3000, 240, Lines("M", 3), grow: true) : Sub();
            AssertLikeCrystal(@case, Frame("u", Straddle(room, height, content)), Table(1), new Dictionary<string, RowSet> { ["Sub1"] = Table(8, "S") });
        }

        [CrystalTheory]
        [InlineData("v1_sub", 2000, false)]
        [InlineData("v2_sub", 3600, false)]
        [InlineData("v3_sub", 800, false)]
        [InlineData("v5_sub", 800, true)]
        [InlineData("v6_sub", 3000, true)]
        [InlineData("v3_text", 800, false)]
        [InlineData("v5_text", 800, true)]
        public void ASubreportEndsItsSectionTwoPointsBelowItsLastRow(string @case, int height, bool below)
        {
            string content = (@case.EndsWith("sub", StringComparison.Ordinal) ? Sub() : Text("S", 1000, 0, 4320, 300, Lines("M", 8), grow: true))
                + (below ? Text("B", 0, 500, 900, 240, "BELOW") : "");
            AssertLikeCrystal(@case, Frame("v", Straddle(9000, height, content)), Table(1), new Dictionary<string, RowSet> { ["Sub1"] = Table(8, "S") });
        }

        [CrystalTheory]
        [InlineData(240)]
        [InlineData(330)]
        [InlineData(360)]
        [InlineData(480)]
        [InlineData(530)]
        public void ASubreportStartsWhereItsDesignHeightFits(int room)
        {
            AssertLikeCrystal("v4_room" + room, Frame("v4", Straddle(room, 800, Sub())), Table(1), new Dictionary<string, RowSet> { ["Sub1"] = Table(8, "S") });
        }

        [CrystalTheory]
        [InlineData("off")]
        [InlineData("on")]
        [InlineData("nested")]
        public void RepeatedGroupHeadersOfASubreportOverSeveralPages(string variant)
        {
            string repeat = variant == "off" ? "" : "repeatOnNewPage=\"true\"";
            string groups = "<Groups><Group name=\"G\" on=\"{T.g}\"/>" + (variant == "nested" ? "<Group name=\"H\" on=\"{T.n}\"/>" : "") + "</Groups>";
            string sections = "<Sections><ReportHeader name=\"SRH\" height=\"29.25\"/><PageHeader name=\"SPH\" height=\"30\"/>"
                + Section("GroupHeader", "GH", 300, Field("GH", "'GH ' & {T.g}", 0, 0, 3000, 240), "group=\"G\" " + repeat)
                + (variant == "nested" ? Section("GroupHeader", "HH", 300, Field("HH", "'HH ' & {T.n}", 200, 0, 3000, 240), "group=\"H\" " + repeat)
                    + Section("GroupFooter", "HF", 100, "", "group=\"H\" suppress=\"true\"") : "")
                + Section("Details", "D", 300, Field("D", "{T.txt}", 0, 0, 3000, 240))
                + Section("GroupFooter", "GF", 300, Field("GF", "'GF ' & {T.g}", 0, 0, 3000, 240), "group=\"G\"")
                + "<ReportFooter name=\"SRF\" height=\"30\"/><PageFooter name=\"SPF\" height=\"30\"/></Sections>";
            string sub = "<Subreport name=\"Sub1\" x=\"100\" y=\"0\" w=\"250\" h=\"15\" border=\"solid\" keepTogether=\"false\">" + LayoutKit.Data + groups + sections + "</Subreport>";
            string body = Spacer(9000) + Section("Details", "S", 400, sub) + Section("Details", "N", 300, Text("N", 0, 0, 3000, 240, "NEXT-SECTION"));
            // The generator's h column: "H" + (index in the group / 25).
            RowSet grouped = Grouped(5, 70, 30);
            var rows = new List<Value[]>();
            int k = 0;
            string? last = null;
            foreach (Value[] r in grouped.Rows)
            {
                if (r[1].AsString != last) k = 0;
                last = r[1].AsString;
                rows.Add(new[] { r[0], r[1], r[2], Value.FromString("H" + (k++ / 25).ToString(CultureInfo.InvariantCulture)) });
            }
            AssertLikeCrystal("g1_" + variant, Frame("g1", body), Table(1), new Dictionary<string, RowSet> { ["Sub1"] = new RowSet(grouped.Fields, rows) });
        }

        // ------------------------------------------------------------------ T-LAY-17: numbers too wide for their field (n1–n3)

        private const string NumberData = "<Data><Table name=\"T\" alias=\"T\"><Field name=\"big\" type=\"number\"/><Field name=\"neg\" type=\"number\"/>"
            + "<Field name=\"seven\" type=\"number\"/><Field name=\"int\" type=\"number\"/><Field name=\"cur\" type=\"currency\"/><Field name=\"curneg\" type=\"currency\"/>"
            + "<Field name=\"huge\" type=\"number\"/><Field name=\"neghuge\" type=\"number\"/></Table></Data>";

        private static RowSet NumberRow() => new RowSet(
            new[] { "big", "neg", "seven", "int", "cur", "curneg", "huge", "neghuge" }.Select(n => new RowField(new FieldRef("T", n),
                n.StartsWith("cur", StringComparison.Ordinal) ? FieldType.Currency : FieldType.Number)).ToArray(),
            new List<Value[]>
            {
                new[]
                {
                    Value.FromNumber(1234567.89), Value.FromNumber(-1234.5), Value.FromNumber(7), Value.FromNumber(12345), Value.FromCurrency(1234567.89m),
                    Value.FromCurrency(-1234.5m), Value.FromNumber(123456789012345), Value.FromNumber(-123456789012345),
                },
            });

        private static string NumberField(string name, string field, int x, int y, int w, int h, string font, int size, string attributes = "")
        {
            string format = field == "{T.int}" ? "#,##0" : "#,##0.00";
            return "<Field name=\"" + name + "\" x=\"" + Pt(x) + "\" y=\"" + Pt(y) + "\" w=\"" + Pt(w) + "\" h=\"" + Pt(h) + "\" font=\"" + font + "\" size=\""
                + size.ToString(CultureInfo.InvariantCulture) + "\" align=\"right\" format=\"" + format + "\" " + attributes + " value=\"" + field + "\"/>";
        }

        private static string NumberFrame(string name, string sections) =>
            "<Report xmlns=\"urn:simplereports:v1\" name=\"" + name + "\"><Page size=\"Letter\" margins=\"18 18 18 18\"/>" + NumberData + "<Sections>"
            + "<ReportHeader name=\"RH\" height=\"29.25\"/><PageHeader name=\"PH\" height=\"30\">" + Text("PH", 0, 0, 4000, 200, "PAGEHEADER", size: 8) + "</PageHeader>"
            + sections + "<ReportFooter name=\"RF\" height=\"30\"/><PageFooter name=\"PF\" height=\"30\">" + Text("PF", 0, 0, 4000, 200, "PAGEFOOTER", size: 8)
            + "</PageFooter></Sections></Report>";

        [CrystalFact]
        public void NumbersTooWideForTheirFieldPrintHashes()
        {
            // n1: from which width on a number prints; n2: how many # at which width.
            var n1 = new (string Id, string Field, string Font, int Size, double Em)[]
            {
                ("A", "{T.big}", "Arial", 10, 5.838), ("B", "{T.neg}", "Arial", 10, 4.225), ("C", "{T.seven}", "Arial", 10, 1.946),
                ("D", "{T.int}", "Arial", 10, 3.058), ("E", "{T.cur}", "Arial", 10, 5.838), ("F", "{T.curneg}", "Arial", 10, 4.225),
                ("G", "{T.big}", "Arial", 14, 5.838), ("H", "{T.neg}", "Arial", 8, 4.225), ("I", "{T.seven}", "Arial", 8, 1.946),
                ("J", "{T.big}", "Times New Roman", 12, 5.25), ("K", "{T.neg}", "Times New Roman", 12, 3.833), ("L", "{T.int}", "Times New Roman", 12, 2.75),
            };
            var sections = new System.Text.StringBuilder();
            for (int block = 0; block < n1.Length; block += 3)
            {
                var content = new System.Text.StringBuilder();
                for (int k = 0; k < 3; k++)
                {
                    var c = n1[block + k];
                    int w0 = (int)Math.Round(c.Em * c.Size * 20) - 60;
                    for (int i = 0; i < 30; i++)
                    {
                        content.Append(Text("label_" + c.Id + i, k * 3600, i * 320, 1300, 240, c.Id + " " + (w0 + i * 10).ToString(CultureInfo.InvariantCulture), size: 7));
                        content.Append(NumberField("num_" + c.Id + i, c.Field, k * 3600 + 1400, i * 320, w0 + i * 10, 300, c.Font, c.Size));
                    }
                }
                sections.Append(Section("Details", "D" + block, 9800, content.ToString(), "newPageAfter=\"true\""));
            }
            AssertLikeCrystal("n1_threshold", NumberFrame("n1", sections.ToString()), NumberRow());

            var n2 = new (string Id, string Font, int Size)[] { ("A", "Arial", 10), ("B", "Arial", 8), ("C", "Arial", 14), ("D", "Times New Roman", 12), ("E", "Arial", 9), ("F", "Courier New", 10) };
            sections.Clear();
            for (int block = 0; block < n2.Length; block += 3)
            {
                var content = new System.Text.StringBuilder();
                for (int k = 0; k < 3; k++)
                    for (int i = 0; i < 40; i++)
                    {
                        int w = 40 + i * 25;
                        content.Append(Text("label_" + n2[block + k].Id + i, k * 3600, i * 320, 900, 240, n2[block + k].Id + " " + w.ToString(CultureInfo.InvariantCulture), size: 7));
                        content.Append(NumberField("num_" + n2[block + k].Id + i, "{T.huge}", k * 3600 + 1000, i * 320, w, 300, n2[block + k].Font, n2[block + k].Size));
                    }
                sections.Append(Section("Details", "D" + block, 13000, content.ToString(), "newPageAfter=\"true\""));
            }
            // Courier New: Crystal's baseline lies 0.52 pt lower than its font file says (a printer font metric, not this rule).
            AssertLikeCrystal("n2_count", NumberFrame("n2", sections.ToString()), NumberRow(), tolerance: 0.6);
        }

        [CrystalFact]
        public void HashesIgnoreAlignmentHeightAndCanGrow()
        {
            // n3 without its string and date rows, which Crystal's driver clips (our text items keep the whole text and a clip).
            var rows = new System.Text.StringBuilder();
            int y = 0, no = 0;
            void Row(string label, string field, string attributes = "", int width = 600, int height = 240)
            {
                no++;
                if (field.Length > 0)
                {
                    rows.Append(Text("label_" + no, 0, y, 2400, 240, label, size: 8));
                    rows.Append(NumberField("num_" + no, field, 3000, y, width, height, "Arial", 10, attributes));
                }
                y += Math.Max(height, 240) + 80;
            }
            Row("default", "{T.huge}");
            Row("left", "{T.huge}", "align=\"left\"".Replace("align", "x-align"));
            Row("center", "{T.huge}");
            Row("right", "{T.huge}");
            Row("grow", "{T.huge}", "canGrow=\"true\"");
            Row("twolines", "{T.huge}", "", 600, 600);
            Row("twolines grow", "{T.huge}", "canGrow=\"true\"", 600, 600);
            Row("bracketed", "{T.neghuge}");
            Row("trailing minus", "{T.neghuge}");
            Row("formula number", "{T.huge} * 2");
            Row("string", "");
            Row("date", "");
            Row("grow left", "{T.huge}", "canGrow=\"true\"");
            Row("left 8", "{T.huge}", "", 400);
            string xml = NumberFrame("n3", Section("Details", "Da", y + 100, rows.ToString().Replace(" x-align=\"left\"", "")));
            PageModelDocument model = Render(Arial(xml), NumberRow(), fonts: WindowsFonts).PageModel!;
            foreach (Ref r in Reference.Value["n3_variants"].Where(r => r.Page == 1 && r.Y < 340 && r.X > 160 && r.Text.StartsWith("#", StringComparison.Ordinal)))
            {
                List<TextItem> found = Texts(model, 1).Where(t => t.X > 160 && Math.Abs(t.Baseline - r.Y) < 1.5).ToList();
                Assert.True(found.Count == 1, r.Text + " at " + r.Y + ": " + string.Join(", ", Texts(model, 1).Where(t => Math.Abs(t.Baseline - r.Y) < 8).Select(t => t.Text + "@" + t.X + "," + t.Baseline)));
                TextItem ours = found[0];
                Assert.Equal(r.Text, ours.Text);
                Assert.InRange(ours.X - r.X, -Tolerance, Tolerance);
            }
        }

        [Fact]
        public void AllowClippingCutsTheNumberInstead()
        {
            string xml = NumberFrame("clip", Section("Details", "D", 1000, NumberField("a", "{T.big}", 0, 0, 400, 240, "Liberation Sans", 10)
                + NumberField("b", "{T.big}", 0, 300, 400, 240, "Liberation Sans", 10, "allowClipping=\"true\"")
                + NumberField("c", "{T.seven}", 0, 600, 600, 240, "Liberation Sans", 10)));
            PageModelDocument model = Render(xml, NumberRow()).PageModel!;
            List<TextItem> texts = Texts(model, 1).Where(t => t.Text != "PAGEHEADER" && t.Text != "PAGEFOOTER").OrderBy(t => t.Baseline).ToList();
            Assert.Equal(new[] { "###", "1.234.567,89", "7,00" }, texts.Select(t => t.Text));
            Assert.Equal(18, texts[0].X, 2);
            Assert.NotNull(texts[1].Clip);
        }
    }
}

namespace SimpleReports.Core.Tests.Layout
{
    /// <summary>
    /// T-LAY-18 (WP26.2 cases p1): Crystal's named paper sizes in whole twips, measured through "Microsoft Print to PDF": A3
    /// 16838 × 23810, A4 11906 × 16838, A5 8390 × 11906; a body filled exactly fits, one twip more does not.
    /// </summary>
    public sealed class PaperSizeTests
    {
        [Theory]
        [InlineData("A3", false, 841.9, 1190.5)]
        [InlineData("A3", true, 1190.5, 841.9)]
        [InlineData("A4", false, 595.3, 841.9)]
        [InlineData("A4", true, 841.9, 595.3)]
        [InlineData("A5", false, 419.5, 595.3)]
        [InlineData("A5", true, 595.3, 419.5)]
        [InlineData("Letter", false, 612, 792)]
        [InlineData("Legal", true, 1008, 612)]
        [InlineData("FanfoldGerman", false, 612, 864)]
        [InlineData("FanfoldGermanLegal", false, 612, 936)]
        public void NamedSizesAreWholeTwips(string size, bool landscape, double width, double height)
        {
            foreach (int extra in new[] { 0, 1 })
            {
                // Ten rows that fill the body (paper minus 18 pt margins), the last one a twip taller in the second run.
                int body = (int)Math.Round(height * 20) - 720, row = body / 10;
                string rows = string.Concat(Enumerable.Range(0, 10).Select(i => LayoutKit.Section("Details", "D" + i, i == 9 ? body - 9 * row + extra : row,
                    LayoutKit.Text("R" + i, 0, 0, 3000, 240, "ROW" + i), "keepTogether=\"true\"")));
                string xml = "<Report xmlns=\"urn:simplereports:v1\" name=\"p\"><Page size=\"" + size + "\" orientation=\"" + (landscape ? "landscape" : "portrait")
                    + "\" margins=\"18 18 18 18\"/>" + LayoutKit.Data + "<Sections>" + rows + "</Sections></Report>";
                PageModelDocument model = LayoutKit.Render(xml, LayoutKit.Table(1)).PageModel!;
                Assert.Equal(width, model.Pages[0].Width, 3);
                Assert.Equal(height, model.Pages[0].Height, 3);
                Assert.Equal(extra + 1, model.Pages.Count);
            }
        }
    }
}
