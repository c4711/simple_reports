// Throw-away generator of the WP8 reference cases (implementation plan §4.1, K4 recommendation P5): synthetic reports
// built through in-process RAS from SAP's blank item template, printed through Crystal's print path to
// "Microsoft Print to PDF" (AD27). Each case settles one open layout rule before WP8 implements it.
// Usage: WP8.Crystal <blank.rpt> <outDir> [case ...]
// Page as in K4: US Letter, 0.25 in margins, page header and footer 30 pt each, body 696 pt (13,920 tw).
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
            if (only.Count > 0 && !only.Contains(c.Key)) continue;
            try { c.Value(); }
            catch (Exception ex) { Console.WriteLine(c.Key + " FAILED: " + ex.Message); Log.AppendLine(c.Key + "\tFAILED\t" + ex.Message); }
        }
        File.AppendAllText(Path.Combine(_out, "log.tsv"), Log.ToString(), new UTF8Encoding(false));
        return 0;
    }

    static IEnumerable<KeyValuePair<string, Action>> Cases()
    {
        KeyValuePair<string, Action> C(string name, Action action) => new KeyValuePair<string, Action>(name, action);

        // w01: where does the next section start after a section whose growing element was split? (AD19 open detail 1)
        yield return C("w01_next_after_growing", () => Build("w01_next_after_growing", Table(1), x =>
        {
            Spacer(x, x.Detail(0), 9000);
            var s = AddDetail(x);
            Text(x, s, "A", 0, 0, 4320, 240, Lines("A", 40), grow: true);
            Text(x, s, "FB", 5040, 0, 2000, 240, new[] { "FIXED-TOP" });
            Height(x, s, 400);
            var n = AddDetail(x);
            Text(x, n, "N", 0, 0, 4320, 240, new[] { "NEXT-SECTION" });
            Height(x, n, 300);
        }));

        // w02: a fixed element straddling the cut (AD19 rule 3c), in a normal and in a tall section.
        yield return C("w02_fixed_straddle", () => Build("w02_fixed_straddle", Table(1), x =>
        {
            Spacer(x, x.Detail(0), 13220);   // section starts 13,220 tw into the body: 700 tw left
            var s = AddDetail(x);
            Text(x, s, "S0", 0, 0, 3000, 240, new[] { "STRADDLE-TOP" });
            Text(x, s, "S1", 0, 600, 3000, 240, new[] { "STRADDLE-MID" });   // 600..840 straddles 700
            Text(x, s, "S2", 0, 1100, 3000, 240, new[] { "STRADDLE-LOW" });
            Height(x, s, 1400);
            var n = AddDetail(x);
            Text(x, n, "N", 0, 0, 3000, 240, new[] { "NEXT-SECTION" });
            Height(x, n, 300);
        }));
        yield return C("w02b_tall_straddle", () => Build("w02b_tall_straddle", Table(1), x =>
        {
            Spacer(x, x.Detail(0), 2000);
            var s = AddDetail(x);
            for (int k = 0; k < 20; k++)
                Text(x, s, "M" + k.ToString("D2"), 0, k * 1000, 4320, 240, new[] { $"M{k:D2} fixed at {k * 1000} tw" });
            Text(x, s, "MX", 5040, 11800, 3000, 240, new[] { "MX straddles at 11800 tw" });   // cut at 11,920
            Height(x, s, 20200);
        }));

        // w03: a "keep object together" element taller than a page (AD19 rule 7).
        yield return C("w03_okt_taller", () => Build("w03_okt_taller", Table(1), x =>
        {
            Spacer(x, x.Detail(0), 9000);
            var s = AddDetail(x);
            Text(x, s, "A", 0, 0, 4320, 240, Lines("A", 80), grow: true, okt: true);
            Height(x, s, 400);
            var n = AddDetail(x);
            Text(x, n, "N", 0, 0, 3000, 240, new[] { "NEXT-SECTION" });
            Height(x, n, 300);
        }));

        // w04: report-header pages (K4 finding 6): no page header/footer on a page the report header fills?
        yield return C("w04_rh_pages", () => Build("w04_rh_pages", Table(2), x =>
        {
            var rh = x.Def.ReportHeaderArea.Sections[0];
            Text(x, rh, "A", 0, 0, 4320, 240, Lines("A", 80), grow: true);
            Height(x, rh, 400);
            Field(x, x.Detail(0), "D", "\"DETAIL \" & ToText({T.id}, \"0\")", 0, 0, 3000, 240);
            Height(x, x.Detail(0), 300);
        }));
        yield return C("w04b_rh_newpage", () => Build("w04b_rh_newpage", Table(2), x =>
        {
            var rh = x.Def.ReportHeaderArea.Sections[0];
            Text(x, rh, "T", 0, 0, 4320, 240, new[] { "TITLE-PAGE" });
            Height(x, rh, 400);
            SectionFlags(x, rh, f => f.EnableNewPageAfter = true);
            Field(x, x.Detail(0), "D", "\"DETAIL \" & ToText({T.id}, \"0\")", 0, 0, 3000, 240);
            Height(x, x.Detail(0), 300);
        }));

        // w05: subreport continuation offset (K4: about 2 pt lower than a text continuation); subreport with details.
        yield return C("w05_sub_offset", () =>
        {
            string subPath = Path.Combine(_out, "w05_sub.rpt");
            BuildSub(subPath, Table(50, "S"), x =>
            {
                Field(x, x.Detail(0), "S", "{T.txt}", 0, 0, 4320, 240);
                Height(x, x.Detail(0), 240);
                var rh = x.Def.ReportHeaderArea.Sections[0];
                Text(x, rh, "SRH", 0, 0, 3000, 240, new[] { "SUB-RH" });
                Height(x, rh, 240);
            });
            Build("w05_sub_offset", Table(1), x =>
            {
                Spacer(x, x.Detail(0), 9000);
                var s = AddDetail(x);
                Text(x, s, "A", 0, 0, 4320, 240, Lines("A", 40), grow: true);
                Subreport(x, s, "Sub1", subPath, 5040, 0, 4320, 300, okt: false);
                Height(x, s, 400);
                var n = AddDetail(x);
                Text(x, n, "N", 0, 0, 3000, 240, new[] { "NEXT-SECTION" });
                Height(x, n, 300);
                x.SubData["Sub1"] = Table(50, "S");
            });
        });

        // w06: area keepTogether (AD31): Details a/b/c of one record, 15 pt each; off and on.
        foreach (bool kt in new[] { false, true })
        {
            string name = kt ? "w06b_area_kt" : "w06a_area_free";
            yield return C(name, () => Build(name, Table(40), x =>
            {
                Field(x, x.Detail(0), "Da", "\"Ra\" & ToText({T.id}, \"0\")", 0, 0, 3000, 240);
                Height(x, x.Detail(0), 300);
                var b = AddDetail(x);
                Field(x, b, "Db", "\"Rb\" & ToText({T.id}, \"0\")", 0, 0, 3000, 240);
                Height(x, b, 300);
                var c = AddDetail(x);
                Field(x, c, "Dc", "\"Rc\" & ToText({T.id}, \"0\")", 0, 0, 3000, 240);
                Height(x, c, 300);
                foreach (var s in new[] { x.Detail(0), b, c }) SectionFlags(x, s, f => f.EnableKeepTogether = false);
                var area = x.Def.DetailArea;
                var af = (AreaFormat)area.Format.Clone(true);
                af.EnableKeepTogether = kt;
                x.Rdc.ReportAreaController.SetProperty(area, CrReportAreaPropertyEnum.crReportAreaPropertyFormat, af);
            }));
        }

        // w07: group keepTogether (AD31): groups of 3, 20, 12, 5, 60 (taller than a page), 4 records.
        yield return C("w07_group_kt", () => Build("w07_group_kt", Grouped(3, 20, 12, 5, 60, 4), x =>
        {
            Group(x);
            GroupLayout(x);
            var area = x.Def.GroupHeaderArea[0];
            var gf = (GroupAreaFormat)area.Format.Clone(true);
            gf.EnableKeepGroupTogether = true;
            x.Rdc.ReportAreaController.SetProperty(area, CrReportAreaPropertyEnum.crReportAreaPropertyFormat, gf);
        }));

        // w08: print at bottom of page (AD31) on the group footer.
        yield return C("w08_print_bottom", () => Build("w08_print_bottom", Grouped(3, 50, 5), x =>
        {
            Group(x);
            GroupLayout(x);
            SectionFlags(x, x.GroupFooter(), f => f.EnablePrintAtBottomOfPage = true);
            Text(x, x.Def.ReportFooterArea.Sections[0], "RF", 0, 0, 3000, 240, new[] { "REPORT-FOOTER" });
        }));

        // w09: a section property set in the design and by a formula (architecture §8.1 open question).
        yield return C("w09_design_vs_formula", () => Build("w09_design_vs_formula", Table(8), x =>
        {
            // Details a: suppress ticked in the design, formula "id mod 2 = 0".
            Field(x, x.Detail(0), "Da", "\"SUPP-DESIGN-ON \" & ToText({T.id}, \"0\")", 0, 0, 4000, 240);
            Height(x, x.Detail(0), 300);
            SectionFlags(x, x.Detail(0), f => f.EnableSuppress = true, (F.crSectionAreaConditionFormulaTypeEnableSuppress, "{T.id} mod 2 = 0"));
            // Details b: new page after ticked, formula "id = 3".
            var b = AddDetail(x);
            Field(x, b, "Db", "\"NPA-DESIGN-ON \" & ToText({T.id}, \"0\")", 0, 0, 4000, 240);
            Height(x, b, 300);
            SectionFlags(x, b, f => f.EnableNewPageAfter = true, (F.crSectionAreaConditionFormulaTypeEnableNewPageAfter, "{T.id} = 3"));
            // Details c: suppress not ticked, formula "id = 5" (control).
            var c = AddDetail(x);
            Field(x, c, "Dc", "\"SUPP-DESIGN-OFF \" & ToText({T.id}, \"0\")", 0, 0, 4000, 240);
            Height(x, c, 300);
            SectionFlags(x, c, f => f.EnableSuppress = false, (F.crSectionAreaConditionFormulaTypeEnableSuppress, "{T.id} = 5"));
            // An object with suppress ticked and the formula "id = 2".
            var t = new TextObject { Name = "OBJ", Left = 5000, Top = 0, Width = 3000, Height = 240 };
            var fc = new FontColor { Font = new RasFont { Name = "Arial", Size = 10 } };
            t.FontColor = fc;
            var p = new Paragraph { Alignment = CrAlignmentEnum.crAlignmentLeft };
            p.ParagraphElements.Add(new ParagraphTextElement { Text = "OBJ-DESIGN-ON", Kind = CrParagraphElementKindEnum.crParagraphElementKindText, FontColor = fc.Clone(true) });
            t.Paragraphs.Add(p);
            t.Format.EnableSuppress = true;
            t.Format.ConditionFormulas[CrObjectFormatConditionFormulaTypeEnum.crObjectFormatConditionFormulaTypeEnableSuppress] =
                new ConditionFormula { Text = "{T.id} = 2", Syntax = CrFormulaSyntaxEnum.crFormulaSyntaxCrystal };
            x.Rdc.ReportObjectController.Add(t, c, -1);
            // An empty (comment-only) formula next to a ticked box: does the box count?
            var d = AddDetail(x);
            Field(x, d, "Dd", "\"NPB-COMMENT \" & ToText({T.id}, \"0\")", 0, 0, 4000, 240);
            Height(x, d, 300);
            SectionFlags(x, d, f => f.EnableSuppress = true, (F.crSectionAreaConditionFormulaTypeEnableSuppress, "// nothing"));
        }));

        // w10: underlay: the group header lies under the following sections.
        yield return C("w10_underlay", () => Build("w10_underlay", Grouped(3, 4), x =>
        {
            Group(x);
            Field(x, x.GroupHeader(), "G", "\"UNDER \" & {T.g}", 3000, 0, 3000, 240);
            Text(x, x.GroupHeader(), "G2", 3000, 400, 3000, 240, new[] { "UNDER-LOW" });
            Height(x, x.GroupHeader(), 700);
            SectionFlags(x, x.GroupHeader(), f => f.EnableUnderlaySection = true);
            Field(x, x.Detail(0), "D", "\"DETAIL \" & ToText({T.id}, \"0\")", 0, 0, 3000, 240);
            Height(x, x.Detail(0), 300);
            Text(x, x.GroupFooter(), "GF", 0, 0, 3000, 240, new[] { "GROUP-FOOTER" });
            Height(x, x.GroupFooter(), 300);
        }));

        // w11: a line and a box spanning from the group header to the group footer, across a page break.
        yield return C("w11_span", () => Build("w11_span", Grouped(5, 70), x =>
        {
            Group(x);
            GroupLayout(x);
            var gh = x.GroupHeader();
            var gf = x.GroupFooter();
            var line = new LineObject { Name = "VL", Left = 6000, Right = 6000, Top = 60, Bottom = 120, LineThickness = 20, LineStyle = CrLineStyleEnum.crLineStyleSingle, SectionName = gh.Name, EndSectionName = gf.Name };
            x.Rdc.ReportObjectController.Add(line, gh, -1);
            var box = new BoxObject { Name = "BX", Left = 7000, Right = 9000, Top = 60, Bottom = 200, LineThickness = 20, LineStyle = CrLineStyleEnum.crLineStyleSingle, SectionName = gh.Name, EndSectionName = gf.Name };
            x.Rdc.ReportObjectController.Add(box, gh, -1);
        }));

        // sp*: where a spanning line and box end when their end section prints, is blank or is suppressed (WP32). Group footers
        // a (start), m (always printed), b (the end section, 18 pt; line ends 10 pt, box 8 pt into it), c (always printed).
        foreach (string place in new[] { "flow", "bottom", "area" })
            foreach (string state in new[] { "printed", "blank", "formula", "design", "mixed" })
            {
                string name = "sp_" + place + "_" + state;
                yield return C(name, () => Build(name, Grouped(3, 4, 2), x => SpanFooters(x, place, state)));
            }
        // The same end states with the start in the group header and a page break in between.
        foreach (string state in new[] { "blank", "formula", "design" })
            yield return C("sp_break_" + state, () => Build("sp_break_" + state, Grouped(5, 70), x =>
            {
                Group(x);
                GroupLayout(x);
                var b = AddFooter(x);
                EndSection(x, b, state);
                var c = AddFooter(x);
                Text(x, c, "GFC", 0, 0, 3000, 240, new[] { "FOOTER-C" });
                Height(x, c, 300);
                Span(x, x.GroupHeader(), x.GroupFooter(0, 1), 60);
            }));

        // The only group footer is blank and its area prints at the bottom: where does the span end, where does the next group start?
        yield return C("sp_area_empty", () => Build("sp_area_empty", Grouped(3, 4, 2), x =>
        {
            Group(x);
            GroupLayout(x);
            var b = AddFooter(x);
            EndSection(x, b, "blank");
            SectionFlags(x, x.GroupFooter(), f => f.EnableSuppress = true);
            AreaBottom(x);
            Span(x, x.GroupHeader(), x.GroupFooter(0, 1), 60);
        }));
        // A page break between the start and an end section that does not print.
        foreach (string state in new[] { "blank", "formula", "design" })
            yield return C("sp_newpage_" + state, () => Build("sp_newpage_" + state, Grouped(3, 4, 2), x =>
            {
                SpanFooters(x, "flow", state);
                SectionFlags(x, x.GroupFooter(0, 1), f => f.EnableNewPageAfter = true);
            }));
        // From the page header to a page footer that is suppressed on page 1.
        yield return C("sp_pagefooter", () => Build("sp_pagefooter", Table(70), x =>
        {
            Field(x, x.Detail(0), "D", "{T.txt}", 0, 0, 3000, 240);
            Height(x, x.Detail(0), 300);
            var pf = x.Def.PageFooterArea.Sections[0];
            SectionFlags(x, pf, null, (F.crSectionAreaConditionFormulaTypeEnableSuppress, "PageNumber = 1"));
            Span(x, x.Def.PageHeaderArea.Sections[0], x.Def.PageFooterArea.Sections[0], 60);
        }));

        // w12: growing paragraphs (RK20, RK22): 120 records with a growing text field, Arial 10 at 200 pt and Times 12 at 150 pt.
        yield return C("w12_paragraphs", () => Build("w12_paragraphs", Paragraphs(120), x =>
        {
            Field(x, x.Detail(0), "P", "{T.txt}", 0, 0, 4000, 240, grow: true);
            Field(x, x.Detail(0), "Q", "{T.txt}", 4400, 0, 3000, 290, grow: true, font: "Times New Roman", size: 12);
            Height(x, x.Detail(0), 340);
            SectionFlags(x, x.Detail(0), f => f.EnableKeepTogether = false);
        }));

        // w13: page number reset per group, PageNofM in the page footer.
        yield return C("w13_page_reset", () => Build("w13_page_reset", Grouped(70, 10, 100), x =>
        {
            Group(x);
            GroupLayout(x);
            SectionFlags(x, x.GroupFooter(), f => { f.EnableNewPageAfter = true; f.EnableResetPageNumberAfter = true; });
            Formula(x, "pg", "\"PAGE \" & ToText(PageNumber, \"0\") & \" OF \" & ToText(TotalPageCount, \"0\")");
            Field(x, x.Def.PageFooterArea.Sections[0], "PG", "{@pg}", 4500, 0, 3000, 240);
        }));

        // w14: TotalPageCount in a section suppression formula (second layout pass, architecture §8.4).
        yield return C("w14_tpc_suppress", () => Build("w14_tpc_suppress", Table(70), x =>
        {
            Field(x, x.Detail(0), "D", "\"DETAIL \" & ToText({T.id}, \"0\")", 0, 0, 3000, 240);
            Height(x, x.Detail(0), 300);
            var b = AddDetail(x);
            Text(x, b, "B", 0, 0, 3000, 240, new[] { "ONLY-IF-ONE-PAGE" });
            Height(x, b, 300);
            SectionFlags(x, b, null, (F.crSectionAreaConditionFormulaTypeEnableSuppress, "TotalPageCount > 1"));
        }));

        // w15: keepTogether on a section whose design height does not fit (K4 d7 variant) next to repeat group header.
        yield return C("w15_repeat_header", () => Build("w15_repeat_header", Grouped(5, 70), x =>
        {
            Group(x);
            GroupLayout(x);
            var area = x.Def.GroupHeaderArea[0];
            var gf = (GroupAreaFormat)area.Format.Clone(true);
            gf.EnableRepeatGroupHeader = true;
            x.Rdc.ReportAreaController.SetProperty(area, CrReportAreaPropertyEnum.crReportAreaPropertyFormat, gf);
        }));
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
        t.Columns.Add("id", typeof(int)); t.Columns.Add("g", typeof(string)); t.Columns.Add("txt", typeof(string));
        int id = 1;
        for (int g = 0; g < sizes.Length; g++)
            for (int k = 0; k < sizes[g]; k++, id++)
                t.Rows.Add(id, "G" + (char)('A' + g), $"R{id:D3}");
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
        x.Rcd.DatabaseController.AddDataSource(DataSetConverter.Convert(data));
        fill(x);
        foreach (Section s in x.Def.DetailArea.Sections) SectionFlags(x, s, f => f.EnableKeepTogether = false);
        doc.SaveAs(path);
        doc.Close();
    }

    static void Group(Ctx x)
    {
        var table = (ISCRTable)x.Rcd.Database.Tables[0];
        var g = table.DataFields.Cast<ISCRField>().First(f => f.Name == "g");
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

    static Section AddFooter(Ctx x)
    {
        var area = x.Def.GroupFooterArea[0];
        x.Rdc.ReportSectionController.Add(new Section { Kind = CrAreaSectionKindEnum.crAreaSectionKindGroupFooter, Name = "GF" + area.Sections.Count, Height = 300 }, area, -1);
        SectionFlags(x, area.Sections[area.Sections.Count - 1], f => f.EnableKeepTogether = false);
        return area.Sections[area.Sections.Count - 1];
    }

    static void EndSection(Ctx x, Section b, string state)
    {
        Field(x, b, "GFB", state == "blank" ? "\"\"" : state == "mixed" ? "if {T.g} = \"GB\" then \"FOOTER-B\" else \"\"" : "\"FOOTER-B\"", 0, 0, 3000, 240);
        Height(x, b, 360);
        if (state == "blank" || state == "mixed") SectionFlags(x, b, f => f.EnableSuppressIfBlank = true);
        if (state == "formula") SectionFlags(x, b, null, (F.crSectionAreaConditionFormulaTypeEnableSuppress, "{T.id} > 0"));
        if (state == "design") SectionFlags(x, b, f => f.EnableSuppress = true);
    }

    static void Span(Ctx x, Section from, Section to, int top)
    {
        x.Rdc.ReportObjectController.Add(new LineObject { Name = "VL", Left = 6000, Right = 6000, Top = top, Bottom = 200, LineThickness = 20,
            LineStyle = CrLineStyleEnum.crLineStyleSingle, SectionName = from.Name, EndSectionName = to.Name }, from, -1);
        x.Rdc.ReportObjectController.Add(new BoxObject { Name = "BX", Left = 7000, Right = 9000, Top = top, Bottom = 160, LineThickness = 20,
            LineStyle = CrLineStyleEnum.crLineStyleSingle, SectionName = from.Name, EndSectionName = to.Name }, from, -1);
    }

    static void AreaBottom(Ctx x)
    {
        var area = x.Def.GroupFooterArea[0];
        var af = (GroupAreaFormat)area.Format.Clone(true);
        af.EnablePrintAtBottomOfPage = true;
        x.Rdc.ReportAreaController.SetProperty(area, CrReportAreaPropertyEnum.crReportAreaPropertyFormat, af);
    }

    /// <summary>"Print at bottom of page": not set (flow), set on each section (bottom) or on the group footer area (area).</summary>
    static void SpanFooters(Ctx x, string place, string state)
    {
        Group(x);
        GroupLayout(x);
        var m = AddFooter(x);
        Text(x, m, "GFM", 0, 0, 3000, 240, new[] { "FOOTER-M" });
        Height(x, m, 300);
        EndSection(x, AddFooter(x), state);
        var c = AddFooter(x);
        Text(x, c, "GFC", 0, 0, 3000, 240, new[] { "FOOTER-C" });
        Height(x, c, 300);
        if (place == "area") AreaBottom(x);
        if (place == "bottom")
            for (int i = 0; i < 4; i++) SectionFlags(x, x.GroupFooter(0, i), f => f.EnablePrintAtBottomOfPage = true);
        Span(x, x.GroupFooter(), x.GroupFooter(0, 2), 100);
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
