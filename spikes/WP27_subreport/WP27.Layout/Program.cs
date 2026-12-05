// Throw-away generator of the WP27 reference cases (multi-page subreport pagination with keepTogether):
// synthetic reports built through in-process RAS from SAP's blank item template, printed through Crystal's
// print path to "Microsoft Print to PDF" (AD27).
// WP27.1 adds the same layouts with borderless, bordered and partly bordered subreports (prefixes nb_, bd_, top_, ...).
// Usage: WP27.Layout <blank.rpt> <outDir> [case or prefix* ...]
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
using SectionFormat = CrystalDecisions.ReportAppServer.ReportDefModel.SectionFormat;
using DataSet = System.Data.DataSet;
using F = CrystalDecisions.ReportAppServer.ReportDefModel.CrSectionAreaFormatConditionFormulaTypeEnum;

static class Program
{
    static string _blank, _out;
    static readonly StringBuilder Log = new StringBuilder();

    sealed class Ctx
    {
        public ReportDocument Doc;
        public ISCDReportClientDocument Rcd;
        public ReportDefController2 Rdc;
        public ReportDefinition Def => Rcd.ReportDefinition;
        public DataSet Data;
        public Dictionary<string, DataSet> SubData = new Dictionary<string, DataSet>();

        public Section Detail(int i) => Def.DetailArea.Sections[i];
    }

    static int Main(string[] a)
    {
        _blank = a[0]; _out = a[1];
        Directory.CreateDirectory(_out);
        var only = new HashSet<string>(a.Skip(2));

        // Shared subreport template: 240 tw (12 pt) detail rows, all header/footer suppressed.
        string subPath = Path.Combine(_out, "wp27_sub.rpt");
        BuildSub(subPath, Table(1, "S"), x =>
        {
            Field(x, x.Detail(0), "S", "{T.txt}", 0, 0, 4320, 240);
            Height(x, x.Detail(0), 240);
            foreach (var h in new[] { x.Def.ReportHeaderArea.Sections[0], x.Def.PageHeaderArea.Sections[0], x.Def.PageFooterArea.Sections[0], x.Def.ReportFooterArea.Sections[0] })
                SectionFlags(x, h, f => f.EnableSuppress = true);
        });

        foreach (var c in Cases(subPath))
        {
            if (only.Count > 0 && !only.Any(o => o == c.Key || (o.EndsWith("*") && c.Key.StartsWith(o.TrimEnd('*'))))) continue;
            try { c.Value(); }
            catch (Exception ex) { Console.WriteLine(c.Key + " FAILED: " + ex.Message); Log.AppendLine(c.Key + "\tFAILED\t" + ex.Message); }
        }
        File.WriteAllText(Path.Combine(_out, "log.tsv"), Log.ToString(), new UTF8Encoding(false));
        return 0;
    }

    static IEnumerable<KeyValuePair<string, Action>> Cases(string subPath)
    {
        KeyValuePair<string, Action> C(string name, Action action) => new KeyValuePair<string, Action>(name, action);

        // KT-1: mid-page start (Spacer 6000 tw = 300 pt), keepTogether=true, taller than 1 page (80 rows = 960 pt; 140 rows = 1680 pt).
        yield return C("kt1_mid_noborder_80", () => Build("kt1_mid_noborder_80", Table(1), x =>
        {
            Spacer(x, x.Detail(0), 6000);
            var s = AddDetail(x);
            Subreport(x, s, "Sub1", subPath, 1000, 0, 4320, 300, okt: true, border: false);
            Height(x, s, 400);
            var n = AddDetail(x);
            Text(x, n, "N", 0, 0, 3000, 240, new[] { "NEXT-SECTION" });
            Height(x, n, 300);
            x.SubData["Sub1"] = Table(80, "S");
        }));

        yield return C("kt1_mid_80", () => Build("kt1_mid_80", Table(1), x =>
        {
            Spacer(x, x.Detail(0), 6000);
            var s = AddDetail(x);
            Subreport(x, s, "Sub1", subPath, 1000, 0, 4320, 300, okt: true);
            Height(x, s, 400);
            var n = AddDetail(x);
            Text(x, n, "N", 0, 0, 3000, 240, new[] { "NEXT-SECTION" });
            Height(x, n, 300);
            x.SubData["Sub1"] = Table(80, "S");
        }));

        yield return C("kt1_mid_y200_80", () => Build("kt1_mid_y200_80", Table(1), x =>
        {
            Spacer(x, x.Detail(0), 6000);
            var s = AddDetail(x);
            Text(x, s, "TOP", 0, 0, 3000, 180, new[] { "TOP" }, size: 8);
            Subreport(x, s, "Sub1", subPath, 1000, 200, 4320, 300, okt: true);
            Height(x, s, 600);
            var n = AddDetail(x);
            Text(x, n, "N", 0, 0, 3000, 240, new[] { "NEXT-SECTION" });
            Height(x, n, 300);
            x.SubData["Sub1"] = Table(80, "S");
        }));

        yield return C("kt1_mid_y300_80", () => Build("kt1_mid_y300_80", Table(1), x =>
        {
            Spacer(x, x.Detail(0), 6000);
            var s = AddDetail(x);
            Text(x, s, "TOP", 0, 0, 3000, 180, new[] { "TOP" }, size: 8);
            Subreport(x, s, "Sub1", subPath, 1000, 300, 4320, 300, okt: true);
            Height(x, s, 700);
            var n = AddDetail(x);
            Text(x, n, "N", 0, 0, 3000, 240, new[] { "NEXT-SECTION" });
            Height(x, n, 300);
            x.SubData["Sub1"] = Table(80, "S");
        }));

        yield return C("kt1_mid_140", () => Build("kt1_mid_140", Table(1), x =>
        {
            Spacer(x, x.Detail(0), 6000);
            var s = AddDetail(x);
            Subreport(x, s, "Sub1", subPath, 1000, 0, 4320, 300, okt: true);
            Height(x, s, 400);
            var n = AddDetail(x);
            Text(x, n, "N", 0, 0, 3000, 240, new[] { "NEXT-SECTION" });
            Height(x, n, 300);
            x.SubData["Sub1"] = Table(140, "S");
        }));

        // KT-2: top-of-page start, keepTogether=true, taller than 1 page (80 rows).
        yield return C("kt2_top_p1_norh_80", () => Build("kt2_top_p1_norh_80", Table(1), x =>
        {
            SectionFlags(x, x.Def.ReportHeaderArea.Sections[0], f => f.EnableSuppress = true);
            var s = x.Detail(0);
            SectionFlags(x, s, f => f.EnableKeepTogether = false);
            Subreport(x, s, "Sub1", subPath, 1000, 0, 4320, 300, okt: true);
            Height(x, s, 400);
            var n = AddDetail(x);
            Text(x, n, "N", 0, 0, 3000, 240, new[] { "NEXT-SECTION" });
            Height(x, n, 300);
            x.SubData["Sub1"] = Table(80, "S");
        }));

        yield return C("kt2_top_p1_80", () => Build("kt2_top_p1_80", Table(1), x =>
        {
            var s = x.Detail(0);
            SectionFlags(x, s, f => f.EnableKeepTogether = false);
            Subreport(x, s, "Sub1", subPath, 1000, 0, 4320, 300, okt: true);
            Height(x, s, 400);
            var n = AddDetail(x);
            Text(x, n, "N", 0, 0, 3000, 240, new[] { "NEXT-SECTION" });
            Height(x, n, 300);
            x.SubData["Sub1"] = Table(80, "S");
        }));

        yield return C("kt2_top_p2_80", () => Build("kt2_top_p2_80", Table(1), x =>
        {
            Spacer(x, x.Detail(0), 300);
            SectionFlags(x, x.Detail(0), f => { f.EnableKeepTogether = false; f.EnableNewPageAfter = true; });
            var s = AddDetail(x);
            Subreport(x, s, "Sub1", subPath, 1000, 0, 4320, 300, okt: true);
            Height(x, s, 400);
            var n = AddDetail(x);
            Text(x, n, "N", 0, 0, 3000, 240, new[] { "NEXT-SECTION" });
            Height(x, n, 300);
            x.SubData["Sub1"] = Table(80, "S");
        }));

        // KT-3: keepTogether=true, fits on 1 empty page (35 rows = 420 pt), does NOT fit remainder of page 1 (216 pt).
        yield return C("kt3_fit_p2_35", () => Build("kt3_fit_p2_35", Table(1), x =>
        {
            Spacer(x, x.Detail(0), 9000);
            var s = AddDetail(x);
            Subreport(x, s, "Sub1", subPath, 1000, 0, 4320, 300, okt: true);
            Height(x, s, 400);
            var n = AddDetail(x);
            Text(x, n, "N", 0, 0, 3000, 240, new[] { "NEXT-SECTION" });
            Height(x, n, 300);
            x.SubData["Sub1"] = Table(35, "S");
        }));

        yield return C("kt3_fit_p2_y300_35", () => Build("kt3_fit_p2_y300_35", Table(1), x =>
        {
            Spacer(x, x.Detail(0), 9000);
            var s = AddDetail(x);
            Text(x, s, "TOP", 0, 0, 3000, 180, new[] { "TOP" }, size: 8);
            Subreport(x, s, "Sub1", subPath, 1000, 300, 4320, 300, okt: true);
            Height(x, s, 700);
            var n = AddDetail(x);
            Text(x, n, "N", 0, 0, 3000, 240, new[] { "NEXT-SECTION" });
            Height(x, n, 300);
            x.SubData["Sub1"] = Table(35, "S");
        }));

        // KT-4: atTop=true on Page 2 with TOP above Sub1 (y=300 tw = 15 pt): 80 rows (> 1 page) vs 57 rows (fits empty page, not below TOP).
        yield return C("kt4_atTop_y300_80", () => Build("kt4_atTop_y300_80", Table(1), x =>
        {
            Spacer(x, x.Detail(0), 300);
            SectionFlags(x, x.Detail(0), f => { f.EnableKeepTogether = false; f.EnableNewPageAfter = true; });
            var s = AddDetail(x);
            Text(x, s, "TOP", 0, 0, 3000, 180, new[] { "TOP" }, size: 8);
            Subreport(x, s, "Sub1", subPath, 1000, 300, 4320, 300, okt: true);
            Height(x, s, 700);
            var n = AddDetail(x);
            Text(x, n, "N", 0, 0, 3000, 240, new[] { "NEXT-SECTION" });
            Height(x, n, 300);
            x.SubData["Sub1"] = Table(80, "S");
        }));

        yield return C("kt4_atTop_y300_57", () => Build("kt4_atTop_y300_57", Table(1), x =>
        {
            Spacer(x, x.Detail(0), 300);
            SectionFlags(x, x.Detail(0), f => { f.EnableKeepTogether = false; f.EnableNewPageAfter = true; });
            var s = AddDetail(x);
            Text(x, s, "TOP", 0, 0, 3000, 180, new[] { "TOP" }, size: 8);
            Subreport(x, s, "Sub1", subPath, 1000, 300, 4320, 300, okt: true);
            Height(x, s, 700);
            var n = AddDetail(x);
            Text(x, n, "N", 0, 0, 3000, 240, new[] { "NEXT-SECTION" });
            Height(x, n, 300);
            x.SubData["Sub1"] = Table(57, "S");
        }));

        // WP27.1: the same layouts with borderless (nb), bordered (bd) and partly bordered subreports.
        string[] all = { "nb", "bd", "top", "bottom", "left", "double", "dash", "dot" };
        foreach (string spec in all)
        {
            string b = spec;
            CrLineStyleEnum[] sides = Sides(b);
            bool main = b == "nb" || b == "bd";
            // splits in place across three pages: first fragment, continuation gap, bottom slack
            yield return C(b + "_mp1_140", () => Build(b + "_mp1_140", Table(1), x =>
            {
                Spacer(x, x.Detail(0), 6000);
                var s = AddDetail(x);
                Subreport(x, s, "Sub1", subPath, 1000, 0, 4320, 300, okt: false, sides: sides);
                Height(x, s, 400);
                Next(x);
                x.SubData["Sub1"] = Table(140, "S");
            }));
            // moves to page 2 (fits there)
            yield return C(b + "_kt3_35", () => Build(b + "_kt3_35", Table(1), x =>
            {
                Spacer(x, x.Detail(0), 9000);
                var s = AddDetail(x);
                Subreport(x, s, "Sub1", subPath, 1000, 0, 4320, 300, okt: true, sides: sides);
                Height(x, s, 400);
                Next(x);
                x.SubData["Sub1"] = Table(35, "S");
            }));
            // fits in place, taller than its box: the section's end (grow gap), with an element below (v5)
            foreach (var (id, height, below, rows) in new[] { ("v1", 2000, false, 8), ("v3", 800, false, 8), ("v5", 800, true, 8), ("small", 800, false, 1), ("small2", 400, false, 1) })
            {
                int h = height, n = rows; bool bl = below; string name = b + "_" + id;
                if (!main && id != "v1" && id != "small") continue;
                yield return C(name, () => Build(name, Table(1), x =>
                {
                    Straddle(x, 9000, h, s =>
                    {
                        Subreport(x, s, "Sub1", subPath, 1000, 0, 4320, 300, okt: false, sides: sides);
                        if (bl) Text(x, s, "B", 0, 500, 900, 240, new[] { "BELOW" });
                    });
                    x.SubData["Sub1"] = Table(n, "S");
                }));
            }
            // a box below the top of its section: is the top line drawn?
            yield return C(b + "_y300", () => Build(b + "_y300", Table(1), x =>
            {
                Straddle(x, 9000, 800, s => Subreport(x, s, "Sub1", subPath, 1000, 300, 4320, 300, okt: false, sides: sides));
                x.SubData["Sub1"] = Table(8, "S");
            }));
            // tight section (s.Height == Sub1.Height == 300 tw) with 1 row (240 tw < 300 tw): does the bottom border grow s?
            if (main || b == "top" || b == "bottom" || b == "double")
                yield return C(b + "_tight1", () => Build(b + "_tight1", Table(1), x =>
                {
                    Straddle(x, 9000, 300, s => Subreport(x, s, "Sub1", subPath, 1000, 0, 4320, 300, okt: false, sides: sides));
                    x.SubData["Sub1"] = Table(1, "S");
                }));
            if (!main)
            {
                // the room the first row needs with a partial or double border (slack and design-height rule)
                foreach (int room in new[] { 250, 260, 270, 280, 290, 300, 310, 320, 330 })
                {
                    int rm = room;
                    yield return C(b + "_v7_room" + room, () => Build(b + "_v7_room" + rm, Table(1), x =>
                    {
                        Straddle(x, rm, 800, s => Subreport(x, s, "Sub1", subPath, 1000, 0, 4320, 100, okt: false, sides: sides));
                        x.SubData["Sub1"] = Table(8, "S");
                    }));
                }
                if (b == "top" || b == "bottom" || b == "double")
                    foreach (int room in new[] { 300, 320, 340, 360, 380, 400 })
                    {
                        int rm = room;
                        yield return C(b + "_v4_room" + room, () => Build(b + "_v4_room" + rm, Table(1), x =>
                        {
                            Straddle(x, rm, 800, s => Subreport(x, s, "Sub1", subPath, 1000, 0, 4320, 300, okt: false, sides: sides));
                            x.SubData["Sub1"] = Table(8, "S");
                        }));
                    }
                continue;
            }
            // the room the first row needs (v4: box 300 tw, v7: box 100 tw)
            foreach (int room in new[] { 240, 250, 260, 270, 280, 290, 300, 310, 320, 330, 340, 360 })
            {
                int rm = room;
                yield return C(b + "_v4_room" + room, () => Build(b + "_v4_room" + rm, Table(1), x =>
                {
                    Straddle(x, rm, 800, s => Subreport(x, s, "Sub1", subPath, 1000, 0, 4320, 300, okt: false, sides: sides));
                    x.SubData["Sub1"] = Table(8, "S");
                }));
                yield return C(b + "_v7_room" + room, () => Build(b + "_v7_room" + rm, Table(1), x =>
                {
                    Straddle(x, rm, 800, s => Subreport(x, s, "Sub1", subPath, 1000, 0, 4320, 100, okt: false, sides: sides));
                    x.SubData["Sub1"] = Table(8, "S");
                }));
            }
            // keepTogether: moves from mid-page, 3+ pages; below a text; at the top of a page
            yield return C(b + "_kt1_140", () => Build(b + "_kt1_140", Table(1), x =>
            {
                Spacer(x, x.Detail(0), 6000);
                var s = AddDetail(x);
                Subreport(x, s, "Sub1", subPath, 1000, 0, 4320, 300, okt: true, sides: sides);
                Height(x, s, 400);
                Next(x);
                x.SubData["Sub1"] = Table(140, "S");
            }));
            foreach (int y in new[] { 100, 200, 300 })
            {
                int yy = y;
                yield return C(b + "_kt1_y" + y + "_80", () => Build(b + "_kt1_y" + yy + "_80", Table(1), x =>
                {
                    Spacer(x, x.Detail(0), 6000);
                    var s = AddDetail(x);
                    Text(x, s, "TOP", 0, 0, 3000, 180, new[] { "TOP" }, size: 8);
                    Subreport(x, s, "Sub1", subPath, 1000, yy, 4320, 300, okt: true, sides: sides);
                    Height(x, s, yy + 400);
                    Next(x);
                    x.SubData["Sub1"] = Table(80, "S");
                }));
            }
            yield return C(b + "_kt4_80", () => Build(b + "_kt4_80", Table(1), x =>
            {
                Spacer(x, x.Detail(0), 300);
                SectionFlags(x, x.Detail(0), f => { f.EnableKeepTogether = false; f.EnableNewPageAfter = true; });
                var s = AddDetail(x);
                Text(x, s, "TOP", 0, 0, 3000, 180, new[] { "TOP" }, size: 8);
                Subreport(x, s, "Sub1", subPath, 1000, 300, 4320, 300, okt: true, sides: sides);
                Height(x, s, 700);
                Next(x);
                x.SubData["Sub1"] = Table(80, "S");
            }));
            yield return C(b + "_kt2_p2_80", () => Build(b + "_kt2_p2_80", Table(1), x =>
            {
                Spacer(x, x.Detail(0), 300);
                SectionFlags(x, x.Detail(0), f => { f.EnableKeepTogether = false; f.EnableNewPageAfter = true; });
                var s = AddDetail(x);
                Subreport(x, s, "Sub1", subPath, 1000, 0, 4320, 300, okt: true, sides: sides);
                Height(x, s, 400);
                Next(x);
                x.SubData["Sub1"] = Table(80, "S");
            }));
        }

        // MP-1: keepTogether=false, 3+ pages (140 rows).
        yield return C("mp1_free_140", () => Build("mp1_free_140", Table(1), x =>
        {
            Spacer(x, x.Detail(0), 6000);
            var s = AddDetail(x);
            Subreport(x, s, "Sub1", subPath, 1000, 0, 4320, 300, okt: false);
            Height(x, s, 400);
            var n = AddDetail(x);
            Text(x, n, "N", 0, 0, 3000, 240, new[] { "NEXT-SECTION" });
            Height(x, n, 300);
            x.SubData["Sub1"] = Table(140, "S");
        }));
    }

    static void Next(Ctx x)
    {
        var n = AddDetail(x);
        Text(x, n, "N", 0, 0, 3000, 240, new[] { "NEXT-SECTION" });
        Height(x, n, 300);
    }

    /// <summary>As WP26: a spacer leaves <paramref name="room"/> twips of the body for the section filled by <paramref name="fill"/>.</summary>
    static void Straddle(Ctx x, int room, int height, Action<Section> fill, int body = 13335)
    {
        Spacer(x, x.Detail(0), body - room);
        var s = AddDetail(x);
        fill(s);
        Height(x, s, height);
        Next(x);
    }

    static DataSet Table(int rows, string prefix = "R")
    {
        var ds = new DataSet("WP27");
        var t = ds.Tables.Add("T");
        t.Columns.Add("id", typeof(int)); t.Columns.Add("g", typeof(string)); t.Columns.Add("txt", typeof(string));
        for (int i = 1; i <= rows; i++) t.Rows.Add(i, "G1", $"{prefix}{i:D3} Zeile {i} von {rows}");
        return ds;
    }

    static void Build(string name, DataSet data, Action<Ctx> fill)
    {
        string path = Path.Combine(_out, name + ".rpt");
        var doc = new ReportDocument();
        doc.Load(_blank);
        var x = new Ctx { Doc = doc, Rcd = doc.ReportClientDocument, Rdc = doc.ReportClientDocument.ReportDefController, Data = data };
        var po = (PrintOptions)x.Rcd.PrintOutputController.GetPrintOptions().Clone(true);
        po.PageMargins.Left = po.PageMargins.Right = po.PageMargins.Top = po.PageMargins.Bottom = 360;
        x.Rcd.PrintOutputController.ModifyPrintOptions(po);
        x.Rcd.DatabaseController.AddDataSource(DataSetConverter.Convert(data));
        Text(x, x.Def.PageHeaderArea.Sections[0], "PH", 0, 0, 4000, 200, new[] { "PAGEHEADER" }, size: 8);
        Text(x, x.Def.PageFooterArea.Sections[0], "PF", 0, 0, 4000, 200, new[] { "PAGEFOOTER" }, size: 8);
        fill(x);
        doc.SaveAs(path);
        doc.Close();
        var print = new ReportDocument();
        print.Load(path);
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
        var po = (PrintOptions)x.Rcd.PrintOutputController.GetPrintOptions().Clone(true);
        po.PageMargins.Left = po.PageMargins.Right = po.PageMargins.Top = po.PageMargins.Bottom = 360;
        x.Rcd.PrintOutputController.ModifyPrintOptions(po);
        x.Rcd.DatabaseController.AddDataSource(DataSetConverter.Convert(data));
        fill(x);
        foreach (Section s in x.Def.DetailArea.Sections) SectionFlags(x, s, f => f.EnableKeepTogether = false);
        doc.SaveAs(path);
        doc.Close();
    }

    static Section AddDetail(Ctx x)
    {
        var area = x.Def.DetailArea;
        var s = new Section { Kind = CrAreaSectionKindEnum.crAreaSectionKindDetail, Name = "D" + area.Sections.Count, Height = 400 };
        x.Rdc.ReportSectionController.Add(s, area, -1);
        var added = area.Sections[area.Sections.Count - 1];
        SectionFlags(x, added, f => f.EnableKeepTogether = false);
        return added;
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

    static void Field(Ctx x, Section sec, string name, string source, int left, int top, int width, int height,
        bool grow = false, bool okt = false, string font = "Arial", int size = 10)
    {
        var fo = new FieldObject
        {
            Name = name, DataSourceName = source, FieldValueType = CrFieldValueTypeEnum.crFieldValueTypeStringField,
            Left = left, Top = top, Width = width, Height = height,
            FontColor = new FontColor { Font = new RasFont { Name = font, Size = size } },
        };
        fo.Format.EnableCanGrow = grow;
        fo.Format.EnableKeepTogether = okt;
        x.Rdc.ReportObjectController.Add(fo, sec, -1);
    }

    static readonly CrLineStyleEnum No = CrLineStyleEnum.crLineStyleNoLine, Single = CrLineStyleEnum.crLineStyleSingle;

    /// <summary>Border sides (top, right, bottom, left) of a WP27.1 case, or null for RAS's default border.</summary>
    static CrLineStyleEnum[] Sides(string spec)
    {
        switch (spec)
        {
            case "bd": return null;
            case "nb": return new[] { No, No, No, No };
            case "top": return new[] { Single, No, No, No };
            case "bottom": return new[] { No, No, Single, No };
            case "left": return new[] { No, No, No, Single };
            case "double": return Enumerable.Repeat(CrLineStyleEnum.crLineStyleDouble, 4).ToArray();
            case "dash": return Enumerable.Repeat(CrLineStyleEnum.crLineStyleDashed, 4).ToArray();
            case "dot": return Enumerable.Repeat(CrLineStyleEnum.crLineStyleDotted, 4).ToArray();
            default: throw new ArgumentException(spec);
        }
    }

    static void Subreport(Ctx x, Section s, string name, string path, int left, int top, int width, int height, bool okt, bool border = true, CrLineStyleEnum[] sides = null)
    {
        x.Rcd.SubreportController.ImportSubreport(name, path, s);
        ISCRReportObject so = null;
        foreach (ISCRReportObject o in s.ReportObjects)
            if (o.Kind == CrReportObjectKindEnum.crReportObjectKindSubreport) so = o;
        var copy = (ISCRReportObject)so.Clone(true);
        copy.Left = left; copy.Top = top; copy.Width = width; copy.Height = height;
        copy.Format.EnableKeepTogether = okt;
        if (!border)
        {
            copy.Border.LeftLineStyle = CrLineStyleEnum.crLineStyleNoLine;
            copy.Border.RightLineStyle = CrLineStyleEnum.crLineStyleNoLine;
            copy.Border.TopLineStyle = CrLineStyleEnum.crLineStyleNoLine;
            copy.Border.BottomLineStyle = CrLineStyleEnum.crLineStyleNoLine;
        }
        if (sides != null)
        {
            copy.Border.TopLineStyle = sides[0];
            copy.Border.RightLineStyle = sides[1];
            copy.Border.BottomLineStyle = sides[2];
            copy.Border.LeftLineStyle = sides[3];
        }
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
