// Throw-away generator of the WP26.2 reference cases (implementation plan 4.1), built on the WP8 generator: synthetic reports
// built through in-process RAS from SAP's blank item template, printed through Crystal's print path to
// "Microsoft Print to PDF" (AD27).
// Usage: WP26.Layout <blank.rpt> <outDir> [case or prefix* ...]
using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using System.Text;
using CrystalDecisions.ReportAppServer.ClientDoc;
using CrystalDecisions.ReportAppServer.Controllers;
using CrystalDecisions.ReportAppServer.DataDefModel;
using CrystalDecisions.ReportAppServer.DataSetConversion;
using CrystalDecisions.ReportAppServer.ReportDefModel;
using RasFont = CrystalDecisions.ReportAppServer.ReportDefModel.Font;
using ReportDocument = CrystalDecisions.CrystalReports.Engine.ReportDocument;
using Section = CrystalDecisions.ReportAppServer.ReportDefModel.Section;
using TextObject = CrystalDecisions.ReportAppServer.ReportDefModel.TextObject;
using FieldObject = CrystalDecisions.ReportAppServer.ReportDefModel.FieldObject;
using LineObject = CrystalDecisions.ReportAppServer.ReportDefModel.LineObject;
using BoxObject = CrystalDecisions.ReportAppServer.ReportDefModel.BoxObject;
using SectionFormat = CrystalDecisions.ReportAppServer.ReportDefModel.SectionFormat;
using DataSet = System.Data.DataSet;
using F = CrystalDecisions.ReportAppServer.ReportDefModel.CrSectionAreaFormatConditionFormulaTypeEnum;

static class Program
{
    static string _blank, _out;
    static readonly StringBuilder Log = new StringBuilder();

    /// <summary>One case being built.</summary>
    sealed class Ctx
    {
        public ReportDocument Doc;
        public ISCDReportClientDocument Rcd;
        public ReportDefController2 Rdc;
        public ReportDefinition Def => Rcd.ReportDefinition;
        public DataSet Data;
        public Dictionary<string, DataSet> SubData = new Dictionary<string, DataSet>();

        public Section Detail(int i) => Def.DetailArea.Sections[i];
        public Section GroupHeader(int g = 0, int i = 0) => Def.GroupHeaderArea[g].Sections[i];
        public Section GroupFooter(int g = 0, int i = 0) => Def.GroupFooterArea[g].Sections[i];
    }

    static int Main(string[] a)
    {
        _blank = a[0]; _out = a[1];
        Directory.CreateDirectory(_out);
        var only = new HashSet<string>(a.Skip(2));
        if (only.Contains("heights"))
        {
            var d = new ReportDocument();
            d.Load(_blank);
            foreach (CrystalDecisions.CrystalReports.Engine.Section s in d.ReportDefinition.Sections) Console.WriteLine(s.Name + "	" + s.Height + " tw	" + s.Height / 20.0 + " pt");
            d.Close();
            return 0;
        }
        foreach (var c in Cases())
        {
            if (only.Count > 0 && !only.Any(o => o == c.Key || (o.EndsWith("*") && c.Key.StartsWith(o.TrimEnd('*'))))) continue;
            try { c.Value(); }
            catch (Exception ex) { Console.WriteLine(c.Key + " FAILED: " + ex.Message); Log.AppendLine(c.Key + "\tFAILED\t" + ex.Message); }
        }
        File.AppendAllText(Path.Combine(_out, "log.tsv"), Log.ToString(), new UTF8Encoding(false));
        return 0;
    }

    static IEnumerable<KeyValuePair<string, Action>> Cases()
    {
        KeyValuePair<string, Action> C(string name, Action action) => new KeyValuePair<string, Action>(name, action);

        // n1: from which width on does a number print? Widths in steps of 0.5 pt around the text width.
        yield return C("n1_threshold", () => Build("n1_threshold", Numbers(), x =>
        {
            var columns = new (string Id, string Field, string Font, int Size, double Em)[]
            {
                ("A", "{T.big}", "Arial", 10, 5.838), ("B", "{T.neg}", "Arial", 10, 4.225), ("C", "{T.seven}", "Arial", 10, 1.946),
                ("D", "{T.int}", "Arial", 10, 3.058), ("E", "{T.cur}", "Arial", 10, 5.838), ("F", "{T.curneg}", "Arial", 10, 4.225),
                ("G", "{T.big}", "Arial", 14, 5.838), ("H", "{T.neg}", "Arial", 8, 4.225), ("I", "{T.seven}", "Arial", 8, 1.946),
                ("J", "{T.big}", "Times New Roman", 12, 5.25), ("K", "{T.neg}", "Times New Roman", 12, 3.833), ("L", "{T.int}", "Times New Roman", 12, 2.75),
            };
            for (int block = 0; block < columns.Length; block += 3)
            {
                var s = block == 0 ? x.Detail(0) : AddDetail(x);
                for (int k = 0; k < 3; k++)
                {
                    var c = columns[block + k];
                    int w0 = (int)Math.Round(c.Em * c.Size * 20) - 60;
                    for (int i = 0; i < 30; i++)
                    {
                        Text(x, s, "label_" + c.Id + i, k * 3600, i * 320, 1300, 240, new[] { c.Id + " " + (w0 + i * 10) }, size: 7);
                        Number(x, s, "num_" + c.Id + i, c.Field, k * 3600 + 1400, i * 320, w0 + i * 10, 300, c.Font, c.Size);
                    }
                }
                Height(x, s, 9800);
                SectionFlags(x, s, f => f.EnableNewPageAfter = true);
            }
        }));

        // n2: how many '#' at which width.
        yield return C("n2_count", () => Build("n2_count", Numbers(), x =>
        {
            var columns = new (string Id, string Font, int Size)[]
            {
                ("A", "Arial", 10), ("B", "Arial", 8), ("C", "Arial", 14), ("D", "Times New Roman", 12), ("E", "Arial", 9), ("F", "Courier New", 10),
            };
            for (int block = 0; block < columns.Length; block += 3)
            {
                var s = block == 0 ? x.Detail(0) : AddDetail(x);
                for (int k = 0; k < 3; k++)
                    for (int i = 0; i < 40; i++)
                    {
                        int w = 40 + i * 25;
                        Text(x, s, "label_" + columns[block + k].Id + i, k * 3600, i * 320, 900, 240, new[] { columns[block + k].Id + " " + w }, size: 7);
                        Number(x, s, "num_" + columns[block + k].Id + i, "{T.huge}", k * 3600 + 1000, i * 320, w, 300, columns[block + k].Font, columns[block + k].Size);
                    }
                Height(x, s, 13000);
                SectionFlags(x, s, f => f.EnableNewPageAfter = true);
            }
        }));

        // n3: variants in a field 30 pt wide: alignment, can grow, two lines high, currency symbol, brackets, other sources, strings, dates.
        yield return C("n3_variants", () => Build("n3_variants", Numbers(), x =>
        {
            var s = x.Detail(0);
            int y = 0, rowNo = 0;
            void Row(string label, string field, Action<FieldObject> set = null, int width = 600, int height = 240)
            {
                Text(x, s, "label_" + (++rowNo), 0, y, 2400, 240, new[] { label }, size: 8);
                Number(x, s, "num_" + rowNo, field, 3000, y, width, height, "Arial", 10, set);
                y += Math.Max(height, 240) + 80;
            }
            Row("default", "{T.huge}");
            Row("left", "{T.huge}", f => f.Format.HorizontalAlignment = CrAlignmentEnum.crAlignmentLeft);
            Row("center", "{T.huge}", f => f.Format.HorizontalAlignment = CrAlignmentEnum.crAlignmentHorizontalCenter);
            Row("right", "{T.huge}", f => f.Format.HorizontalAlignment = CrAlignmentEnum.crAlignmentRight);
            Row("grow", "{T.huge}", f => f.Format.EnableCanGrow = true);
            Row("twolines", "{T.huge}", null, 600, 600);
            Row("twolines grow", "{T.huge}", f => f.Format.EnableCanGrow = true, 600, 600);
            Row("bracketed", "{T.neghuge}", f => f.FieldFormat.NumericFormat.NegativeFormat = CrNegativeTypeEnum.crNegativeTypeBracketed);
            Row("trailing minus", "{T.neghuge}", f => f.FieldFormat.NumericFormat.NegativeFormat = CrNegativeTypeEnum.crNegativeTypeTrailingMinus);
            Row("formula number", "@{T.huge} * 2");
            Row("string", "{T.txt}");
            Row("date", "{T.day}");
            Row("grow left", "{T.huge}", f => { f.Format.EnableCanGrow = true; f.Format.HorizontalAlignment = CrAlignmentEnum.crAlignmentLeft; });
            Row("left 8", "{T.huge}", f => f.Format.HorizontalAlignment = CrAlignmentEnum.crAlignmentLeft, 400);
            Height(x, s, y + 100);
            var b = AddDetail(x);
            y = 0;
            s = b;
            for (int w = 380; w <= 560; w += 10) Row("left seven " + w, "{T.seven}", f => f.Format.HorizontalAlignment = CrAlignmentEnum.crAlignmentLeft, w);
            for (int w = 380; w <= 560; w += 10) Row("center seven " + w, "{T.seven}", f => f.Format.HorizontalAlignment = CrAlignmentEnum.crAlignmentHorizontalCenter, w);
            Height(x, s, y + 100);
        }));

        // s1: the section of WP6 t01: one line above the cut, empty space below it. Height, room and position of the element vary.
        foreach (int room in new[] { 200, 300, 400, 600, 800, 1000, 1200, 1400 })
            foreach (int height in new[] { 1440, 2400 })
            {
                int rm = room, h = height;
                string name = "s1_room" + room + "_h" + height;
                yield return C(name, () => Build(name, Table(1), x => Straddle(x, rm, h, s => Text(x, s, "S", 0, 0, 3000, 200, new[] { "LINE" }, size: 8))));
            }
        // s2: the same with a page footer of another height (600 tw in the others).
        foreach (int footer in new[] { 300, 1200 })
        {
            int ft = footer;
            string name = "s2_footer" + footer;
            yield return C(name, () => Build(name, Table(1), x =>
            {
                Height(x, x.Def.PageFooterArea.Sections[0], ft);
                Straddle(x, 400, 2400, s => Text(x, s, "S", 0, 0, 3000, 200, new[] { "LINE" }, size: 8), 13920 + 600 - ft);
            }));
        }
        // s4: as s1 with a growing element, a field, a second element in the space below the cut, nothing at all, a line.
        yield return C("s4_grow", () => Build("s4_grow", Table(1), x => Straddle(x, 400, 2400, s => Text(x, s, "S", 0, 0, 3000, 200, new[] { "LINE" }, size: 8, grow: true))));
        yield return C("s4_field", () => Build("s4_field", Table(1), x => Straddle(x, 400, 2400, s => Field(x, s, "S", "{T.txt}", 0, 0, 3000, 200, size: 8))));
        yield return C("s4_two", () => Build("s4_two", Table(1), x => Straddle(x, 400, 2400, s =>
        {
            Text(x, s, "S", 0, 0, 3000, 200, new[] { "LINE" }, size: 8);
            Text(x, s, "S2", 0, 1500, 3000, 200, new[] { "BELOW" }, size: 8);
        })));
        yield return C("s4_empty", () => Build("s4_empty", Table(1), x => Straddle(x, 400, 2400, s => { })));
        yield return C("s4_line", () => Build("s4_line", Table(1), x => Straddle(x, 400, 2400, s =>
            x.Rdc.ReportObjectController.Add(new LineObject { Name = "L", Left = 0, Right = 3000, Top = 100, Bottom = 100, LineThickness = 20, LineStyle = CrLineStyleEnum.crLineStyleSingle, SectionName = s.Name, EndSectionName = s.Name }, s, -1))));
        // s5: many records of such a section: how the space adds up.
        foreach (bool kt in new[] { false, true })
        {
            bool k = kt;
            string name = kt ? "s5_kt" : "s5_records";
            yield return C(name, () => Build(name, Table(30), x =>
            {
                Field(x, x.Detail(0), "D", "{T.txt}", 0, 0, 3000, 200, size: 8);
                Height(x, x.Detail(0), 1500);
                SectionFlags(x, x.Detail(0), f => f.EnableKeepTogether = k);
            }));
        }

        // m1: fixed multi-line objects straddling the cut: line counts, keep object together, room.
        foreach (bool okt in new[] { false, true })
            foreach (int lines in new[] { 1, 2, 3, 5 })
                foreach (int room in new[] { 150, 260, 400, 520, 700, 900 })
                {
                    bool k = okt; int n = lines, rm = room;
                    string name = "m1_" + (okt ? "okt" : "free") + "_" + lines + "l_room" + room;
                    yield return C(name, () => Build(name, Table(1), x => Straddle(x, rm, n * 240 + 100, s => Text(x, s, "S", 0, 0, 3000, n * 240, Lines("M", n), okt: k))));
                }
        // m2: a wrapped field, fixed, three lines high; with a one-line neighbour; element below the top; a box taller than its text.
        foreach (int room in new[] { 400, 520, 700 })
        {
            int rm = room;
            yield return C("m2_field_room" + room, () => Build("m2_field_room" + rm, Table(1), x => Straddle(x, rm, 900, s =>
                Field(x, s, "S", "\"aaaaaaaa bbbbbbbb cccccccc dddddddd eeeeeeee ffffffff\"", 0, 0, 1500, 720))));
            yield return C("m2_beside_room" + room, () => Build("m2_beside_room" + rm, Table(1), x => Straddle(x, rm, 900, s =>
            {
                Text(x, s, "S", 0, 0, 3000, 720, Lines("M", 3));
                Text(x, s, "B", 4000, 480, 3000, 240, new[] { "BESIDE" });
                Text(x, s, "T", 7000, 0, 3000, 240, new[] { "TOP" });
            })));
            yield return C("m2_lower_room" + room, () => Build("m2_lower_room" + rm, Table(1), x => Straddle(x, rm, 1200, s => Text(x, s, "S", 0, 300, 3000, 720, Lines("M", 3)))));
            yield return C("m2_tall_room" + room, () => Build("m2_tall_room" + rm, Table(1), x => Straddle(x, rm, 1200, s => Text(x, s, "S", 0, 0, 3000, 1100, Lines("M", 2)))));
        }

        // m3: fixed objects straddling the cut with the section as high as the object; the room is exact (page 1 also has the 585 tw report header).
        foreach (int lines in new[] { 2, 3, 5 })
            foreach (int room in new[] { 220, 240, 300, 400, 440, 460, 480, 520, 640, 690, 700 })
            {
                int n = lines, rm = room;
                yield return C("m3_" + lines + "l_room" + room, () => Build("m3_" + n + "l_room" + rm, Table(1), x => Straddle(x, rm, n * 240, s => Text(x, s, "S", 0, 0, 3000, n * 240, Lines("M", n)), 13335)));
            }
        foreach (int room in new[] { 300, 400, 520, 700, 800 })
        {
            int rm = room;
            yield return C("m4_field_room" + room, () => Build("m4_field_room" + rm, Table(1), x => Straddle(x, rm, 900, s =>
                Field(x, s, "S", "\"aaaaaaaa bbbbbbbb cccccccc dddddddd eeeeeeee ffffffff\"", 0, 0, 1500, 720), 13335)));
            yield return C("m4_beside_room" + room, () => Build("m4_beside_room" + rm, Table(1), x => Straddle(x, rm, 900, s =>
            {
                Text(x, s, "S", 0, 0, 3000, 720, Lines("M", 3));
                Text(x, s, "B", 4000, 480, 3000, 240, new[] { "BESIDE" });
                Text(x, s, "T", 7000, 0, 3000, 240, new[] { "TOP" });
            }, 13335)));
            yield return C("m4_lower_room" + room, () => Build("m4_lower_room" + rm, Table(1), x => Straddle(x, rm, 1200, s =>
            {
                Text(x, s, "S", 0, 100, 3000, 720, Lines("M", 3));
                Text(x, s, "B", 0, 900, 3000, 240, new[] { "BELOW" });
            }, 13335)));
            yield return C("m4_tall_room" + room, () => Build("m4_tall_room" + rm, Table(1), x => Straddle(x, rm, 1200, s => Text(x, s, "S", 0, 0, 3000, 1100, Lines("M", 2)), 13335)));
            yield return C("m4_cut_room" + room, () => Build("m4_cut_room" + rm, Table(1), x => Straddle(x, rm, 900, s => Text(x, s, "S", 0, 0, 3000, 720, Lines("M", 6)), 13335)));
            yield return C("m4_grow_room" + room, () => Build("m4_grow_room" + rm, Table(1), x => Straddle(x, rm, 900, s =>
            {
                Text(x, s, "S", 0, 0, 3000, 720, Lines("M", 3));
                Text(x, s, "G", 4000, 0, 3000, 240, Lines("G", 6), grow: true);
            }, 13335)));
        }

        // e: empty space below the cut at the end of the report, before a page break, before a suppressed section, in a tall section.
        foreach (string variant in new[] { "last", "newpageafter", "newpagebefore", "suppressed", "reset", "tall", "lastfooter", "keep" })
        {
            string v = variant;
            yield return C("e_" + variant, () => Build("e_" + v, Table(1), x =>
            {
                Spacer(x, x.Detail(0), 13335 - 400);
                var s = AddDetail(x);
                Text(x, s, "S", 0, 0, 3000, 200, new[] { "LINE" }, size: 8);
                Height(x, s, v == "tall" ? 32000 : 1440);
                if (v == "newpageafter" || v == "reset") SectionFlags(x, s, f => { f.EnableNewPageAfter = true; f.EnableResetPageNumberAfter = v == "reset"; });
                if (v == "keep") SectionFlags(x, s, f => f.EnableKeepTogether = true);
                if (v != "last" && v != "lastfooter")
                {
                    var n = AddDetail(x);
                    Text(x, n, "N", 0, 0, 3000, 240, new[] { "NEXT-SECTION" });
                    Height(x, n, 300);
                    if (v == "newpagebefore") SectionFlags(x, n, f => f.EnableNewPageBefore = true);
                    if (v == "suppressed") SectionFlags(x, n, f => f.EnableSuppress = true);
                }
                var rf = x.Def.ReportFooterArea.Sections[0];
                if (v == "lastfooter") Text(x, rf, "RF", 0, 0, 3000, 240, new[] { "REPORT-FOOTER" });
                else SectionFlags(x, rf, f => f.EnableSuppress = true);
            }));
        }
        // e2: the report footer itself has the empty space; a group footer has it.
        yield return C("e2_footer", () => Build("e2_footer", Table(1), x =>
        {
            Spacer(x, x.Detail(0), 13335 - 400);
            var rf = x.Def.ReportFooterArea.Sections[0];
            Text(x, rf, "RF", 0, 0, 3000, 240, new[] { "REPORT-FOOTER" });
            Height(x, rf, 1440);
            SectionFlags(x, rf, f => f.EnableKeepTogether = false);
        }));
        yield return C("e2_header", () => Build("e2_header", Grouped(52, 5), x =>
        {
            Group(x);
            GroupLayout(x);
            Height(x, x.GroupHeader(), 600);
            Height(x, x.GroupFooter(), 600);
            var area = x.Def.GroupHeaderArea[0];
            var gf = (GroupAreaFormat)area.Format.Clone(true);
            gf.EnableRepeatGroupHeader = true;
            x.Rdc.ReportAreaController.SetProperty(area, CrReportAreaPropertyEnum.crReportAreaPropertyFormat, gf);
        }));
        for (int size = 37; size <= 42; size++)
        {
            int n = size;
            yield return C("e3_header" + size, () => Build("e3_header" + n, Grouped(n, 5), x =>
            {
                Group(x);
                GroupLayout(x);
                Height(x, x.GroupHeader(), 700);
                var area = x.Def.GroupHeaderArea[0];
                var gf = (GroupAreaFormat)area.Format.Clone(true);
                gf.EnableRepeatGroupHeader = true;
                x.Rdc.ReportAreaController.SetProperty(area, CrReportAreaPropertyEnum.crReportAreaPropertyFormat, gf);
            }));
        }

        // k: "keep object together" (the designer's default) on elements next to others; lines and boxes crossing the cut.
        foreach (bool okt in new[] { false, true })
            foreach (int room in new[] { 100, 232, 300, 400, 520 })
            {
                bool k = okt; int rm = room;
                string suffix = (okt ? "_okt" : "_free") + "_room" + room;
                yield return C("k1_one" + suffix, () => Build("k1_one" + suffix, Table(1), x => Straddle(x, rm, 300, s => Text(x, s, "S", 0, 0, 3000, 240, new[] { "ONE" }, okt: k), 13335)));
                yield return C("k2_beside" + suffix, () => Build("k2_beside" + suffix, Table(1), x => Straddle(x, rm, 900, s =>
                {
                    Text(x, s, "S", 0, 0, 3000, 720, Lines("M", 3), okt: k);
                    Text(x, s, "B", 4000, 480, 3000, 240, new[] { "BESIDE" }, okt: k);
                    Text(x, s, "T", 7000, 0, 3000, 240, new[] { "TOP" }, okt: k);
                }, 13335)));
                yield return C("k3_lower" + suffix, () => Build("k3_lower" + suffix, Table(1), x => Straddle(x, rm, 1000, s =>
                {
                    Text(x, s, "T", 0, 0, 3000, 200, new[] { "TOP" }, size: 8, okt: k);
                    Text(x, s, "S", 0, 300, 3000, 240, new[] { "MIDDLE" }, okt: k);
                    Text(x, s, "B", 4000, 340, 3000, 240, new[] { "RIGHT" }, okt: k);
                    Text(x, s, "L", 0, 700, 3000, 240, new[] { "LOW" }, okt: k);
                }, 13335)));
                yield return C("k4_line" + suffix, () => Build("k4_line" + suffix, Table(1), x => Straddle(x, rm, 900, s =>
                {
                    Text(x, s, "T", 0, 0, 3000, 200, new[] { "TOP" }, size: 8, okt: k);
                    x.Rdc.ReportObjectController.Add(new LineObject { Name = "V", Left = 4000, Right = 4000, Top = 0, Bottom = 900, LineThickness = 20, LineStyle = CrLineStyleEnum.crLineStyleSingle, SectionName = s.Name, EndSectionName = s.Name }, s, -1);
                    x.Rdc.ReportObjectController.Add(new LineObject { Name = "H", Left = 0, Right = 4000, Top = 880, Bottom = 880, LineThickness = 20, LineStyle = CrLineStyleEnum.crLineStyleSingle, SectionName = s.Name, EndSectionName = s.Name }, s, -1);
                }, 13335)));
                yield return C("k5_box" + suffix, () => Build("k5_box" + suffix, Table(1), x => Straddle(x, rm, 900, s =>
                {
                    Text(x, s, "T", 100, 20, 3000, 200, new[] { "TOP" }, size: 8, okt: k);
                    x.Rdc.ReportObjectController.Add(new BoxObject { Name = "BX", Left = 0, Right = 5000, Top = 0, Bottom = 800, LineThickness = 20, LineStyle = CrLineStyleEnum.crLineStyleSingle, SectionName = s.Name, EndSectionName = s.Name }, s, -1);
                }, 13335)));
                yield return C("k6_field" + suffix, () => Build("k6_field" + suffix, Table(1), x => Straddle(x, rm, 900, s =>
                {
                    Field(x, s, "F", "{T.txt}", 0, 0, 3000, 240, okt: k);
                    Field(x, s, "G", "{T.txt}", 4000, 300, 3000, 240, okt: k);
                }, 13335)));
            }

        // u: growing text and subreports split in a section with design space below them.
        foreach (int room in new[] { 300, 520 })
        {
            int rm = room;
            yield return C("u1_grow_room" + room, () => Build("u1_grow_room" + rm, Table(1), x => Straddle(x, rm, 2000, s => Text(x, s, "S", 0, 0, 3000, 240, Lines("M", 3), grow: true), 13335)));
            yield return C("u2_sub_room" + room, () =>
            {
                string subPath = Path.Combine(_out, "u2_sub.rpt");
                DataSet data = Table(8, "S");
                BuildSub(subPath, data, x =>
                {
                    Field(x, x.Detail(0), "S", "{T.txt}", 0, 0, 4320, 240);
                    Height(x, x.Detail(0), 240);
                    foreach (var h in new[] { x.Def.ReportHeaderArea.Sections[0], x.Def.PageHeaderArea.Sections[0], x.Def.PageFooterArea.Sections[0], x.Def.ReportFooterArea.Sections[0] }) SectionFlags(x, h, f => f.EnableSuppress = true);
                });
                Build("u2_sub_room" + rm, Table(1), x =>
                {
                    Straddle(x, rm, 2000, s => Subreport(x, s, "Sub1", subPath, 1000, 0, 4320, 300, okt: false), 13335);
                    x.SubData["Sub1"] = data;
                });
            });
            yield return C("u3_sub_room" + room, () => Build("u3_sub_room" + rm, Table(1), x =>
            {
                Straddle(x, rm, 3600, s => Subreport(x, s, "Sub1", Path.Combine(_out, "u2_sub.rpt"), 1000, 0, 4320, 300, okt: false), 13335);
                x.SubData["Sub1"] = Table(8, "S");
            }));
            yield return C("u4_sub_room" + room, () => Build("u4_sub_room" + rm, Table(1), x =>
            {
                Straddle(x, rm, 800, s => Subreport(x, s, "Sub1", Path.Combine(_out, "u2_sub.rpt"), 1000, 0, 4320, 300, okt: false), 13335);
                x.SubData["Sub1"] = Table(8, "S");
            }));
        }

        // v: subreports that fit the page, with design space and elements below them; v4: how much room the first row needs.
        foreach (var (id, height, below) in new[] { ("v1", 2000, false), ("v2", 3600, false), ("v3", 800, false), ("v5", 800, true), ("v6", 3000, true) })
            foreach (bool isSub in new[] { true, false })
            {
                int h = height; bool b = below, u = isSub; string name = id + (isSub ? "_sub" : "_text");
                yield return C(name, () => Build(name, Table(1), x =>
                {
                    Straddle(x, 9000, h, s =>
                    {
                        if (u) Subreport(x, s, "Sub1", Path.Combine(_out, "u2_sub.rpt"), 1000, 0, 4320, 300, okt: false);
                        else Text(x, s, "S", 1000, 0, 4320, 300, Lines("M", 8), grow: true);
                        if (b) Text(x, s, "B", 0, 500, 900, 240, new[] { "BELOW" });
                    }, 13335);
                    if (u) x.SubData["Sub1"] = Table(8, "S");
                }));
            }
        foreach (int room in new[] { 240, 270, 280, 290, 310, 320, 330, 360, 400, 480, 520, 530 })
        {
            int rm = room;
            yield return C("v4_room" + room, () => Build("v4_room" + rm, Table(1), x =>
            {
                Straddle(x, rm, 800, s => Subreport(x, s, "Sub1", Path.Combine(_out, "u2_sub.rpt"), 1000, 0, 4320, 300, okt: false), 13335);
                x.SubData["Sub1"] = Table(8, "S");
            }));
            yield return C("v7_room" + room, () => Build("v7_room" + rm, Table(1), x =>
            {
                Straddle(x, rm, 800, s => Subreport(x, s, "Sub1", Path.Combine(_out, "u2_sub.rpt"), 1000, 0, 4320, 100, okt: false), 13335);
                x.SubData["Sub1"] = Table(8, "S");
            }));
        }

        // e4: e3_header39 with a line in the header above the cut, with keepTogether details, with both, with a field low in the header.
        foreach (string variant in new[] { "line", "kt", "linekt", "field", "plain", "boxline" })
        {
            string v = variant;
            yield return C("e4_" + variant, () => Build("e4_" + v, Grouped(39, 5), x =>
            {
                Group(x);
                GroupLayout(x);
                Height(x, x.GroupHeader(), 700);
                var area = x.Def.GroupHeaderArea[0];
                var gf = (GroupAreaFormat)area.Format.Clone(true);
                gf.EnableRepeatGroupHeader = true;
                x.Rdc.ReportAreaController.SetProperty(area, CrReportAreaPropertyEnum.crReportAreaPropertyFormat, gf);
                var gh = x.GroupHeader();
                if (v.Contains("line")) x.Rdc.ReportObjectController.Add(new LineObject { Name = "L", Left = 0, Right = 6000, Top = 360, Bottom = 360, LineThickness = 10, LineStyle = CrLineStyleEnum.crLineStyleSingle, SectionName = gh.Name, EndSectionName = gh.Name }, gh, -1);
                if (v.Contains("kt")) SectionFlags(x, x.Detail(0), f => f.EnableKeepTogether = true);
                if (v == "field") Field(x, gh, "GL", "{T.g}", 4000, 360, 2000, 240);
            }));
        }

        // e5: the rest with no bottom margin and a page footer of 11 pt (the geometry of S3 R4), rests of 3.25 and 9.2 pt.
        foreach (int margin in new[] { 0, 360 })
            foreach (int rest in new[] { 65, 184 })
            {
                int m = margin, r = rest;
                string name = "e5_margin" + margin + "_rest" + rest;
                yield return C(name, () => Build(name, Table(1), x =>
                {
                    var po = (PrintOptions)x.Rcd.PrintOutputController.GetPrintOptions().Clone(true);
                    po.PageMargins.Bottom = m;
                    x.Rcd.PrintOutputController.ModifyPrintOptions(po);
                    Height(x, x.Def.PageFooterArea.Sections[0], 220);
                    int body = x.Rcd.PrintOutputController.GetPrintOptions().PageContentHeight - 585 - 600 - 220;
                    Spacer(x, x.Detail(0), body - 472 + r);
                    var s = AddDetail(x);
                    Text(x, s, "S", 0, 0, 3000, 240, new[] { "LINE" });
                    Height(x, s, 472);
                    var n = AddDetail(x);
                    Text(x, n, "N", 0, 0, 3000, 240, new[] { "NEXT-SECTION" });
                    Height(x, n, 300);
                }));
            }

        // g1: a subreport with a group over several pages, group header repeated or not; two group levels.
        foreach (string variant in new[] { "off", "on", "nested" })
        {
            string v = variant;
            yield return C("g1_" + variant, () =>
            {
                string subPath = Path.Combine(_out, "g1_sub_" + v + ".rpt");
                DataSet data = Grouped(5, 70, 30);
                BuildSub(subPath, data, x =>
                {
                    Group(x);
                    if (v == "nested") Group(x, "h");
                    Field(x, x.GroupHeader(), "GH", "\"GH \" & {T.g}", 0, 0, 3000, 240);
                    Height(x, x.GroupHeader(), 300);
                    Field(x, x.Detail(0), "D", "{T.txt}", 0, 0, 3000, 240);
                    Height(x, x.Detail(0), 300);
                    Field(x, x.GroupFooter(), "GF", "\"GF \" & {T.g}", 0, 0, 3000, 240);
                    Height(x, x.GroupFooter(), 300);
                    foreach (var s in new[] { x.GroupHeader(), x.Detail(0), x.GroupFooter() }) SectionFlags(x, s, f => f.EnableKeepTogether = false);
                    if (v == "nested")
                    {
                        Field(x, x.GroupHeader(1), "GH2", "\"HH \" & {T.h}", 200, 0, 3000, 240);
                        Height(x, x.GroupHeader(1), 300);
                        SectionFlags(x, x.GroupHeader(1), f => f.EnableKeepTogether = false);
                        SectionFlags(x, x.GroupFooter(1), f => { f.EnableKeepTogether = false; f.EnableSuppress = true; });
                    }
                    if (v != "off")
                        for (int g = 0; g < (v == "nested" ? 2 : 1); g++)
                        {
                            var area = x.Def.GroupHeaderArea[g];
                            var gf = (GroupAreaFormat)area.Format.Clone(true);
                            gf.EnableRepeatGroupHeader = true;
                            x.Rdc.ReportAreaController.SetProperty(area, CrReportAreaPropertyEnum.crReportAreaPropertyFormat, gf);
                        }
                });
                Build("g1_" + v, Table(1), x =>
                {
                    Spacer(x, x.Detail(0), 9000);
                    var s = AddDetail(x);
                    Subreport(x, s, "Sub1", subPath, 2000, 0, 5000, 300, okt: false);
                    Height(x, s, 400);
                    var n = AddDetail(x);
                    Text(x, n, "N", 0, 0, 3000, 240, new[] { "NEXT-SECTION" });
                    Height(x, n, 300);
                    x.SubData["Sub1"] = data;
                });
            });
        }

        // r1: running totals over zero evaluated records, every function, shown as a field and through IsNull.
        foreach (int rows in new[] { 4, 0 })
        {
            int n = rows;
            yield return C("r1_running_" + rows, () => Build("r1_running_" + n, Running(n), x =>
            {
                Group(x);
                Text(x, x.Def.ReportHeaderArea.Sections[0], "RH", 0, 0, 1000, 240, new[] { "RH" });
                int k = 0;
                foreach (var op in new[] { CrSummaryOperationEnum.crSummaryOperationSum, CrSummaryOperationEnum.crSummaryOperationCount, CrSummaryOperationEnum.crSummaryOperationMaximum,
                    CrSummaryOperationEnum.crSummaryOperationMinimum, CrSummaryOperationEnum.crSummaryOperationAverage })
                {
                    string rt = "rt" + k;
                    var field = ((ISCRTable)x.Rcd.Database.Tables[0]).DataFields.Cast<ISCRField>().First(f => f.Name == "v");
                    string mode = Environment.GetEnvironmentVariable("RT") ?? "";
                    if (mode.Contains("1") && k > 0) break;
                    var field2 = ((ISCRTable)x.Rcd.Database.Tables[0]).DataFields.Cast<ISCRField>().First(f => f.Name == "use");
                    var total = new RunningTotalField { Name = rt, Type = CrFieldValueTypeEnum.crFieldValueTypeNumberField, SummarizedField = (ISCRField)field, Operation = op };
                    total.ResetConditionType = CrRunningTotalConditionEnum.crRunningTotalConditionNoCondition;
                    total.EvaluateConditionType = CrRunningTotalConditionEnum.crRunningTotalConditionNoCondition;
                    if (mode.Contains("f")) { total.EvaluateConditionType = CrRunningTotalConditionEnum.crRunningTotalConditionOnFormula; total.EvaluateCondition = new FormulaField { Name = "ev" + k, Text = "{T.use} = 1", Syntax = CrFormulaSyntaxEnum.crFormulaSyntaxCrystal, Type = CrFieldValueTypeEnum.crFieldValueTypeBooleanField }; }
                    if (mode.Contains("s")) { total.EvaluateConditionType = CrRunningTotalConditionEnum.crRunningTotalConditionOnFormula; total.EvaluateCondition = "{T.use} = 1"; }
                    if (mode.Contains("c")) { total.EvaluateConditionType = CrRunningTotalConditionEnum.crRunningTotalConditionOnChangeOfField; total.EvaluateCondition = field2; }
                    if (mode.Contains("n")) { total.EvaluateConditionType = CrRunningTotalConditionEnum.crRunningTotalConditionOnFormula; total.EvaluateCondition = new ConditionFormula { Text = "{T.use} = 1", Syntax = CrFormulaSyntaxEnum.crFormulaSyntaxCrystal }; }
                    x.Rcd.DataDefController.RunningTotalFieldController.Add(total);
                    if (mode.Contains("x")) { k++; continue; }
if (!mode.Contains("q")) Formula(x, "n" + k, "if IsNull({#" + rt + "}) then \"[" + op.ToString().Replace("crSummaryOperation", "") + " null]\" else \"[" + op.ToString().Replace("crSummaryOperation", "") + " \" & ToText({#" + rt + "}, 2) & \"]\"");
                    foreach (var s in new[] { x.Def.ReportHeaderArea.Sections[0], x.Detail(0), x.GroupFooter(), x.Def.ReportFooterArea.Sections[0] })
                    {
                        string unique = s.Name + "_" + k;
                        if (!mode.Contains("p")) Number(x, s, "num_" + unique, "{#" + rt + "}", k * 1700, 300, 800, 240, "Arial", 8);
                        if (!mode.Contains("q")) Field(x, s, "isnull_" + unique, "{@n" + k + "}", k * 1700, 600, 1650, 200, size: 7);
                    }
                    k++;
                }
                Field(x, x.Detail(0), "detail", "\"D \" & {T.txt}", 0, 0, 3000, 240);
                foreach (var s in new[] { x.Def.ReportHeaderArea.Sections[0], x.Detail(0), x.GroupFooter(), x.Def.ReportFooterArea.Sections[0] }) Height(x, s, 900);
                Text(x, x.GroupFooter(), "GF", 0, 0, 1000, 240, new[] { "GF" });
                Text(x, x.Def.ReportFooterArea.Sections[0], "RF", 0, 0, 1000, 240, new[] { "RF" });
            }));
        }

        // a1: "Arial (W1)" next to Arial and Microsoft Sans Serif.
        yield return C("a1_arial_w1", () => Build("a1_arial_w1", Table(1), x =>
        {
            int y = 0;
            foreach (string font in new[] { "Arial (W1)", "Arial", "Microsoft Sans Serif" })
                foreach (int size in new[] { 8, 10, 12, 18 })
                {
                    Text(x, x.Detail(0), "L" + y, 0, y, 7400, size * 28, new[] { font + " " + size + " Rechnung 4711 WAVE" }, font: font, size: size);
                    Field(x, x.Detail(0), "F" + y, "\"Feld 1234567890 ilWM\"", 7500, y, 3500, size * 28, font: font, size: size);
                    y += size * 28 + 40;
                }
            Height(x, x.Detail(0), y + 100);
        }));

        // p1: paper sizes. The body is filled exactly (and one twip too much) by rows.
        foreach (string paper in new[] { "PaperA3", "PaperA4", "PaperA5", "PaperLetter", "PaperLegal", "PaperFanfoldStdGerman", "PaperFanfoldLegalGerman" })
            foreach (bool landscape in new[] { false, true })
            {
                string p = paper; bool l = landscape;
                yield return C("p1_" + paper + (landscape ? "_landscape" : ""), () => Paper(p, l));
            }
    }

    static void Paper(string paper, bool landscape)
    {
        string name = "p1_" + paper + (landscape ? "_landscape" : "");
        foreach (int extra in new[] { -1, 0, 1, 2 })
        {
            var doc = new ReportDocument();
            doc.Load(_blank);
            var x = new Ctx { Doc = doc, Rcd = doc.ReportClientDocument, Rdc = doc.ReportClientDocument.ReportDefController, Data = Table(1) };
            var po = (PrintOptions)x.Rcd.PrintOutputController.GetPrintOptions().Clone(true);
            po.DissociatePageSizeAndPrinterPaperSize = false;
            po.PrinterName = "Microsoft Print to PDF";
            po.PaperSize = (CrPaperSizeEnum)Enum.Parse(typeof(CrPaperSizeEnum), "cr" + paper.Replace("Paper", "PaperSizePaper"));
            po.PaperOrientation = landscape ? CrPaperOrientationEnum.crPaperOrientationLandscape : CrPaperOrientationEnum.crPaperOrientationPortrait;
            po.PageMargins.Left = po.PageMargins.Right = po.PageMargins.Top = po.PageMargins.Bottom = 360;
            x.Rcd.PrintOutputController.ModifyPrintOptions(po);
            var now = x.Rcd.PrintOutputController.GetPrintOptions();
            int width = now.PageContentWidth + 720, height = now.PageContentHeight + 720;
            Console.Write($"stored {now.PaperSize} {now.PaperOrientation} ");
            (int pw, int ph) = paper == "PaperA3" ? (16838, 23811) : paper == "PaperA4" ? (11906, 16838) : paper == "PaperA5" ? (8391, 11906) : paper == "PaperLetter" ? (12240, 15840)
                : paper == "PaperLegal" ? (12240, 20160) : paper == "PaperFanfoldStdGerman" ? (12240, 17280) : (12240, 18720);
            int wanted = landscape ? pw : ph;
            x.Rcd.DatabaseController.AddDataSource(DataSetConverter.Convert(x.Data));
            foreach (var s in new[] { x.Def.PageHeaderArea.Sections[0], x.Def.PageFooterArea.Sections[0], x.Def.ReportHeaderArea.Sections[0], x.Def.ReportFooterArea.Sections[0] })
            {
                Height(x, s, 0);
                SectionFlags(x, s, f => f.EnableSuppress = true);
            }
            int body = wanted - 720, rows = 10;
            Section d = x.Detail(0);
            for (int i = 0; i < rows; i++)
            {
                if (i > 0) d = AddDetail(x);
                Text(x, d, "R" + i, 0, 0, 3000, 240, new[] { "ROW" + i });
                int h = body / rows;
                if (i == rows - 1) h = body - h * (rows - 1) + extra;
                Height(x, d, h);
                SectionFlags(x, d, f => f.EnableKeepTogether = true);
            }
            string path = Path.Combine(_out, name + "_" + (extra + 1) + ".rpt");
            doc.SaveAs(path);
            doc.Close();
            var print = new ReportDocument();
            print.Load(path);
            print.SetDataSource(x.Data);
            Console.Write($"loaded {print.PrintOptions.PageContentWidth + 720}x{print.PrintOptions.PageContentHeight + 720} [{print.PrintOptions.PrinterName}|{print.PrintOptions.NoPrinter}] ");
            print.PrintOptions.PrinterName = "Microsoft Print to PDF";
            Console.Write($"printer {print.PrintOptions.PageContentWidth + 720}x{print.PrintOptions.PageContentHeight + 720} ");
            print.PrintOptions.PaperOrientation = landscape ? CrystalDecisions.Shared.PaperOrientation.Landscape : CrystalDecisions.Shared.PaperOrientation.Portrait;
            print.PrintOptions.PaperSize = (CrystalDecisions.Shared.PaperSize)Enum.Parse(typeof(CrystalDecisions.Shared.PaperSize), paper);
            Console.Write($"set {print.PrintOptions.PageContentWidth + 720}x{print.PrintOptions.PageContentHeight + 720} ");
            var ps = new PrinterSettings { PrinterName = "Microsoft Print to PDF", PrintToFile = true, PrintFileName = Path.ChangeExtension(Path.GetFullPath(path), ".pdf") };
            print.PrintToPrinter(ps, new PageSettings(ps), false);
            int pages = print.FormatEngine.GetLastPageNumber(new CrystalDecisions.Shared.ReportPageRequestContext());
            print.Close();
            Console.WriteLine($"{name} extra={extra}: {width} x {height} tw, {pages} pages");
        }
    }

    static void Straddle(Ctx x, int room, int height, Action<Section> fill, int body = 13920)
    {
        Spacer(x, x.Detail(0), body - room);
        var s = AddDetail(x);
        fill(s);
        Height(x, s, height);
        var n = AddDetail(x);
        Text(x, n, "N", 0, 0, 3000, 240, new[] { "NEXT-SECTION" });
        Height(x, n, 300);
    }

    static DataSet Numbers()
    {
        var ds = new DataSet("WP26");
        var t = ds.Tables.Add("T");
        t.Columns.Add("big", typeof(double)); t.Columns.Add("neg", typeof(double)); t.Columns.Add("seven", typeof(double)); t.Columns.Add("int", typeof(int));
        t.Columns.Add("cur", typeof(decimal)); t.Columns.Add("curneg", typeof(decimal)); t.Columns.Add("huge", typeof(double)); t.Columns.Add("neghuge", typeof(double));
        t.Columns.Add("txt", typeof(string)); t.Columns.Add("day", typeof(DateTime));
        t.Rows.Add(1234567.89, -1234.5, 7.0, 12345, 1234567.89m, -1234.5m, 123456789012345.0, -123456789012345.0, "a long text without any number", new DateTime(2026, 12, 24));
        return ds;
    }

    static DataSet Running(int rows)
    {
        var ds = new DataSet("WP26");
        var t = ds.Tables.Add("T");
        t.Columns.Add("id", typeof(int)); t.Columns.Add("g", typeof(string)); t.Columns.Add("txt", typeof(string)); t.Columns.Add("v", typeof(double)); t.Columns.Add("use", typeof(int));
        if (rows > 0)
        {
            t.Rows.Add(1, "GA", "R1", 5.0, 0);
            t.Rows.Add(2, "GA", "R2", 6.0, 0);
            t.Rows.Add(3, "GB", "R3", DBNull.Value, 1);
            t.Rows.Add(4, "GB", "R4", 8.0, 1);
        }
        return ds;
    }

    /// <summary>A number field in its own type; a source "@..." is a formula with a number.</summary>
    static void Number(Ctx x, Section sec, string name, string source, int left, int top, int width, int height, string font, int size, Action<FieldObject> set = null)
    {
        CrFieldValueTypeEnum type = CrFieldValueTypeEnum.crFieldValueTypeNumberField;
        if (source.StartsWith("@", StringComparison.Ordinal))
        {
            string f = "num" + (++_formulas).ToString("D3");
            x.Rcd.DataDefController.FormulaFieldController.Add(new FormulaField { Name = f, Text = source.Substring(1), Syntax = CrFormulaSyntaxEnum.crFormulaSyntaxCrystal, Type = type });
            source = "{@" + f + "}";
        }
        else if (source.StartsWith("{T.", StringComparison.Ordinal))
            type = ((ISCRTable)x.Rcd.Database.Tables[0]).DataFields.Cast<ISCRField>().First(f => f.Name == source.Trim('{', '}').Substring(2)).Type;
        var fo = new FieldObject { Name = name, DataSourceName = source, FieldValueType = type, Left = left, Top = top, Width = width, Height = height, FontColor = new FontColor { Font = new RasFont { Name = font, Size = size } } };
        set?.Invoke(fo);
        x.Rdc.ReportObjectController.Add(fo, sec, -1);
    }

    // ------------------------------------------------------------------ data

    static DataSet Table(int rows, string prefix = "R")
    {
        var ds = new DataSet("WP8");
        var t = ds.Tables.Add("T");
        t.Columns.Add("id", typeof(int)); t.Columns.Add("g", typeof(string)); t.Columns.Add("txt", typeof(string));
        for (int i = 1; i <= rows; i++) t.Rows.Add(i, "G1", $"{prefix}{i:D2} Zeile {i} von {rows}");
        return ds;
    }

    static DataSet Grouped(params int[] sizes)
    {
        var ds = new DataSet("WP8");
        var t = ds.Tables.Add("T");
        t.Columns.Add("id", typeof(int)); t.Columns.Add("g", typeof(string)); t.Columns.Add("txt", typeof(string)); t.Columns.Add("h", typeof(string));
        int id = 1;
        for (int g = 0; g < sizes.Length; g++)
            for (int k = 0; k < sizes[g]; k++, id++)
                t.Rows.Add(id, "G" + (char)('A' + g), $"R{id:D3}", "H" + (k / 25));
        return ds;
    }

    static readonly string[] Words =
    {
        "Rechnung", "Kunde", "Lieferung", "und", "der", "die", "das", "mit", "Betrag", "offen", "bitte", "Zahlung", "innerhalb",
        "von", "Tagen", "ohne", "Abzug", "Vertrag", "gemäß", "Anlage", "Position", "Menge", "Preis", "netto", "brutto",
        "Mehrwertsteuer", "Hinweis", "Abholung", "Termin", "vereinbart", "Ersatzteil", "Wartung", "Reparatur", "a", "in",
        "Straßenverkehrsordnung", "Fahrzeug", "Kennzeichen", "Halter", "Versicherung", "Schaden", "Gutachten", "Werkstatt",
    };

    static DataSet Paragraphs(int rows)
    {
        var ds = new DataSet("WP8");
        var t = ds.Tables.Add("T");
        t.Columns.Add("id", typeof(int)); t.Columns.Add("g", typeof(string)); t.Columns.Add("txt", typeof(string));
        uint seed = 12345;
        uint Next() { seed = seed * 1664525 + 1013904223; return seed >> 8; }
        for (int i = 1; i <= rows; i++)
        {
            int n = 3 + (int)(Next() % 40);
            var sb = new StringBuilder($"P{i:D3}");
            for (int k = 0; k < n; k++)
            {
                sb.Append(' ').Append(Words[Next() % Words.Length]);
                if (Next() % 9 == 0) sb.Append(',');
            }
            sb.Append('.');
            t.Rows.Add(i, "G1", sb.ToString());
        }
        return ds;
    }

    static string[] Lines(string p, int n) => Enumerable.Range(1, n).Select(i => $"{p}{i:D2} Zeile {i} von {n}").ToArray();

    // ------------------------------------------------------------------ building

    static void Build(string name, DataSet data, Action<Ctx> fill)
    {
        string path = Path.Combine(_out, name + ".rpt");
        var doc = new ReportDocument();
        doc.Load(_blank);
        var x = new Ctx { Doc = doc, Rcd = doc.ReportClientDocument, Rdc = doc.ReportClientDocument.ReportDefController, Data = data };
        x.Rcd.DatabaseController.AddDataSource(DataSetConverter.Convert(data));
        Text(x, x.Def.PageHeaderArea.Sections[0], "PH", 0, 0, 4000, 200, new[] { "PAGEHEADER" }, size: 8);
        Text(x, x.Def.PageFooterArea.Sections[0], "PF", 0, 0, 4000, 200, new[] { "PAGEFOOTER" }, size: 8);
        fill(x);
        bool direct = Environment.GetEnvironmentVariable("RTDIRECT") != null;
        var print = doc;
        if (!direct)
        {
            doc.SaveAs(path);
            doc.Close();
            print = new ReportDocument();
            print.Load(path);
        }
        print.SetDataSource(data);
        foreach (var sub in x.SubData) print.Subreports[sub.Key].SetDataSource(sub.Value);
        var ps = new PrinterSettings { PrinterName = "Microsoft Print to PDF", PrintToFile = true, PrintFileName = Path.ChangeExtension(Path.GetFullPath(path), ".pdf") };
        print.PrintToPrinter(ps, new PageSettings(ps), false);
        int pages = print.FormatEngine.GetLastPageNumber(new CrystalDecisions.Shared.ReportPageRequestContext());
        print.Close();
        Console.WriteLine($"{name}: {pages} pages");
        Log.AppendLine($"{name}\t{pages}");
    }

    static void BuildSub(string path, DataSet data, Action<Ctx> fill)
    {
        var doc = new ReportDocument();
        doc.Load(_blank);
        var x = new Ctx { Doc = doc, Rcd = doc.ReportClientDocument, Rdc = doc.ReportClientDocument.ReportDefController, Data = data };
        x.Rcd.DatabaseController.AddDataSource(DataSetConverter.Convert(data));
        fill(x);
        foreach (Section s in x.Def.DetailArea.Sections) SectionFlags(x, s, f => f.EnableKeepTogether = false);
        doc.SaveAs(path);
        doc.Close();
    }

    static void Group(Ctx x, string field = "g")
    {
        var table = (ISCRTable)x.Rcd.Database.Tables[0];
        var g = table.DataFields.Cast<ISCRField>().First(f => f.Name == field);
        x.Rcd.DataDefController.GroupController.Add(-1, new Group { ConditionField = (Field)g });
    }

    /// <summary>Group header "GH g", details "Rnnn", group footer "GF g", 15 pt each; no keepTogether on sections.</summary>
    static void GroupLayout(Ctx x)
    {
        Field(x, x.GroupHeader(), "GH", "\"GH \" & {T.g}", 0, 0, 3000, 240);
        Height(x, x.GroupHeader(), 300);
        Field(x, x.Detail(0), "D", "{T.txt}", 0, 0, 3000, 240);
        Height(x, x.Detail(0), 300);
        Field(x, x.GroupFooter(), "GF", "\"GF \" & {T.g}", 0, 0, 3000, 240);
        Height(x, x.GroupFooter(), 300);
        foreach (var s in new[] { x.GroupHeader(), x.Detail(0), x.GroupFooter() }) SectionFlags(x, s, f => f.EnableKeepTogether = false);
    }

    static Section AddDetail(Ctx x)
    {
        var area = x.Def.DetailArea;
        var s = new Section { Kind = CrAreaSectionKindEnum.crAreaSectionKindDetail, Name = "D" + area.Sections.Count, Height = 400 };
        x.Rdc.ReportSectionController.Add(s, area, -1);
        var added = area.Sections[area.Sections.Count - 1];
        SectionFlags(x, added, f => f.EnableKeepTogether = false);
        return area.Sections[area.Sections.Count - 1];
    }

    static void Spacer(Ctx x, Section s, int height)
    {
        Text(x, s, "SP", 0, 0, 4000, 200, new[] { "SPACER" }, size: 8);
        Height(x, s, height);
        SectionFlags(x, s, f => f.EnableKeepTogether = false);
    }

    static void Text(Ctx x, Section sec, string name, int left, int top, int width, int height, string[] lines,
        bool grow = false, bool okt = false, string font = "Arial", int size = 10)
    {
        var t = new TextObject { Name = name, Left = left, Top = top, Width = width, Height = height };
        var fc = new FontColor { Font = new RasFont { Name = font, Size = size } };
        t.FontColor = fc;
        foreach (var line in lines)
        {
            var p = new Paragraph { Alignment = CrAlignmentEnum.crAlignmentLeft };
            p.ParagraphElements.Add(new ParagraphTextElement { Text = line, Kind = CrParagraphElementKindEnum.crParagraphElementKindText, FontColor = fc.Clone(true) });
            t.Paragraphs.Add(p);
        }
        t.Format.EnableCanGrow = grow;
        t.Format.EnableKeepTogether = okt;
        x.Rdc.ReportObjectController.Add(t, sec, -1);
    }

    static void Formula(Ctx x, string name, string text)
    {
        var ff = new FormulaField { Name = name, Text = text, Syntax = CrFormulaSyntaxEnum.crFormulaSyntaxCrystal, Type = CrFieldValueTypeEnum.crFieldValueTypeStringField };
        x.Rcd.DataDefController.FormulaFieldController.Add(ff);
    }

    static int _formulas;

    /// <summary>A field object; a source that is not a plain field reference becomes a string formula.</summary>
    static void Field(Ctx x, Section sec, string name, string source, int left, int top, int width, int height,
        bool grow = false, bool okt = false, string font = "Arial", int size = 10)
    {
        string ds = source;
        if (!(source.StartsWith("{") && source.EndsWith("}") && source.IndexOf('}') == source.Length - 1))
        {
            string f = "f" + (++_formulas).ToString("D3");
            Formula(x, f, source);
            ds = "{@" + f + "}";
        }
        var fo = new FieldObject
        {
            Name = name, DataSourceName = ds, FieldValueType = CrFieldValueTypeEnum.crFieldValueTypeStringField,
            Left = left, Top = top, Width = width, Height = height,
            FontColor = new FontColor { Font = new RasFont { Name = font, Size = size } },
        };
        fo.Format.EnableCanGrow = grow;
        fo.Format.EnableKeepTogether = okt;
        x.Rdc.ReportObjectController.Add(fo, sec, -1);
    }

    static void Subreport(Ctx x, Section s, string name, string path, int left, int top, int width, int height, bool okt)
    {
        x.Rcd.SubreportController.ImportSubreport(name, path, s);
        ISCRReportObject so = null;
        foreach (ISCRReportObject o in s.ReportObjects)
            if (o.Kind == CrReportObjectKindEnum.crReportObjectKindSubreport) so = o;
        var copy = (ISCRReportObject)so.Clone(true);
        copy.Left = left; copy.Top = top; copy.Width = width; copy.Height = height;
        copy.Format.EnableKeepTogether = okt;
        x.Rdc.ReportObjectController.Modify(so, copy);
    }

    static void SectionFlags(Ctx x, Section s, Action<SectionFormat> set, params (F Type, string Text)[] formulas)
    {
        var f = (SectionFormat)s.Format.Clone(true);
        set?.Invoke(f);
        foreach (var (type, text) in formulas)
            f.ConditionFormulas[type] = new ConditionFormula { Text = text, Syntax = CrFormulaSyntaxEnum.crFormulaSyntaxCrystal };
        x.Rdc.ReportSectionController.SetProperty(s, CrReportSectionPropertyEnum.crReportSectionPropertyFormat, f);
    }

    static void Height(Ctx x, Section s, int height)
        => x.Rdc.ReportSectionController.SetProperty(s, CrReportSectionPropertyEnum.crReportSectionPropertyHeight, height);
}
