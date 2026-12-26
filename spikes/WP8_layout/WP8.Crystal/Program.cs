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

        // pb_*: a page break is waiting and the next section does not print (WP33). Groups GA (3 records) and GB (60, two pages);
        // the group footer has "new page after" and "reset page number after": the last page is 2, a page after it would be 1.
        foreach (string place in new[] { "flow", "bottom", "bottomonly" })
            foreach (string kind in new[] { "printed", "field", "design", "blank" })
            {
                string name = "pb_rf_" + place + "_" + kind;
                yield return C(name, () => Build(name, Grouped(3, 60), x => { BreakLayout(x, place); NextSection(x, x.Def.ReportFooterArea.Sections[0], "RF", kind); }));
            }
        foreach (string kind in new[] { "pn_true", "pn_false", "pnf_true", "pnf_false", "pn_always", "tpc_true", "tpc_false", "blankpn_new", "blankpn_old" })
        {
            string name = "pb_rf_flow_" + kind;
            yield return C(name, () => Build(name, Grouped(3, 60), x => { BreakLayout(x, "flow"); NextSection(x, x.Def.ReportFooterArea.Sections[0], "RF", kind); }));
        }
        foreach (string kind in new[] { "pn3_true", "pn3_false" })   // without the reset: the new page would be 4
        {
            string name = "pb_rf_noreset_" + kind;
            yield return C(name, () => Build(name, Grouped(3, 60), x => { BreakLayout(x, "noreset"); NextSection(x, x.Def.ReportFooterArea.Sections[0], "RF", kind); }));
        }
        // Several sections that do not print, then one that does, or none.
        foreach (string last in new[] { "printed", "field", "pn_false", "pn_true" })
        {
            string name = "pb_several_" + last;
            yield return C(name, () => Build(name, Grouped(3, 60), x =>
            {
                BreakLayout(x, "flow");
                NextSection(x, x.Def.ReportFooterArea.Sections[0], "RFA", "field");
                NextSection(x, AddReportFooter(x), "RFB", "design");
                NextSection(x, AddReportFooter(x), "RFC", "blank");
                NextSection(x, AddReportFooter(x), "RFD", last);
            }));
        }
        // The next group's header does not print, its details do. The report footer is suppressed in the design.
        foreach (string kind in new[] { "printed", "field", "design", "blank", "pn_true", "pn_false" })
        {
            string name = "pb_gh_" + kind;
            yield return C(name, () => Build(name, Grouped(60, 3, 2), x =>
            {
                BreakLayout(x, "flow");
                SectionFlags(x, x.Def.ReportFooterArea.Sections[0], f => f.EnableSuppress = true);
                NextSection(x, AddHeader(x), "GHX", kind);
                SectionFlags(x, x.GroupHeader(), f => f.EnableSuppress = true);
            }));
        }
        // A span from the group footer with the break to a section that does not print; nothing prints after it, or FOOTER-C does.
        foreach (string kind in new[] { "field", "design", "blank", "pn_true" })
            foreach (bool more in new[] { false, true })
            {
                string name = "pb_span_" + kind + (more ? "_more" : "");
                yield return C(name, () => Build(name, Grouped(3, 4), x =>
                {
                    BreakLayout(x, "flow");
                    SectionFlags(x, x.Def.ReportFooterArea.Sections[0], f => f.EnableSuppress = true);
                    NextSection(x, AddFooter(x), "GFB", kind);
                    if (more) NextSection(x, AddFooter(x), "GFC", "printed");
                    Span(x, x.GroupFooter(), x.GroupFooter(0, 1), 100);
                }));
            }

        // pc_*: with which page number the condition is evaluated, depending on what the section after the break belongs to (WP33).
        // "PageNumber <> 1" is true on the old page (2) and false on the new one (1).
        const string OldOnly = "PageNumber <> 1";
        yield return C("pc_same_group", () => Build("pc_same_group", Grouped(60, 3, 60), x =>   // the next section of the same footer area
        {
            BreakLayout(x, "flow");
            SectionFlags(x, x.Def.ReportFooterArea.Sections[0], f => f.EnableSuppress = true);
            Marked(x, AddFooter(x), "GFB", OldOnly);
        }));
        foreach (bool reset in new[] { true, false })
        {
            string name = "pc_header_first" + (reset ? "" : "_noreset");   // the only header section of the next group
            yield return C(name, () => Build(name, Grouped(60, 3, 2), x =>
            {
                BreakLayout(x, reset ? "flow" : "noreset");
                SectionFlags(x, x.Def.ReportFooterArea.Sections[0], f => f.EnableSuppress = true);
                SectionFlags(x, x.GroupHeader(), null, (F.crSectionAreaConditionFormulaTypeEnableSuppress, reset ? OldOnly : "PageNumber = 2"));
            }));
        }
        foreach (string group in new[] { "GB", "GC" })   // a group in the middle or at the end of which nothing prints
            foreach (bool header in new[] { false, true })
            {
                string name = "pc_group_" + group + (header ? "_header" : "_nothing");
                yield return C(name, () => Build(name, Grouped(60, 3, 2), x =>
                {
                    BreakLayout(x, "flow");
                    SectionFlags(x, x.Def.ReportFooterArea.Sections[0], f => f.EnableSuppress = true);
                    string hide = "{T.g} = \"" + group + "\"";
                    foreach (var s in new[] { x.GroupHeader(), x.Detail(0), x.GroupFooter() })
                        SectionFlags(x, s, null, (F.crSectionAreaConditionFormulaTypeEnableSuppress, hide));
                    if (header) Marked(x, AddHeader(x), "GHX", OldOnly);
                }));
            }
        // Details: the break after record 60; then the next section of the same record, or the first section of the next record.
        foreach (string next in new[] { "same", "next", "last" })
        {
            string name = "pc_details_" + next;
            yield return C(name, () => Build(name, Table(next == "last" ? 60 : 62), x =>
            {
                SectionFlags(x, x.Def.ReportFooterArea.Sections[0], f => f.EnableSuppress = true);
                var a = x.Detail(0);
                if (next == "next") Marked(x, a, "FIRST", "PageNumber <> 1 and {T.id} > 60");
                var d = next == "next" ? AddDetail(x) : a;
                Field(x, d, "D", "{T.txt}", 0, 0, 3000, 240);
                Height(x, d, 300);
                SectionFlags(x, d, f => f.EnableKeepTogether = false, (F.crSectionAreaConditionFormulaTypeEnableNewPageAfter, "{T.id} = 60"),
                    (F.crSectionAreaConditionFormulaTypeEnableResetPageNumberAfter, "{T.id} = 60"));
                if (next != "next") Marked(x, AddDetail(x), "SECOND", "PageNumber <> 1 or {T.id} < 60");
            }));
        }
        // Report footer: a section suppressed on the old page only, then one that prints; and the other way round.
        yield return C("pc_rf_then_printed", () => Build("pc_rf_then_printed", Grouped(3, 60), x =>
        {
            BreakLayout(x, "flow");
            Marked(x, x.Def.ReportFooterArea.Sections[0], "RFA", OldOnly);
            Marked(x, AddReportFooter(x), "RFB", null);
        }));
        yield return C("pc_rf_true_then_suppressed", () => Build("pc_rf_true_then_suppressed", Grouped(3, 60), x =>
        {
            BreakLayout(x, "flow");
            Marked(x, x.Def.ReportFooterArea.Sections[0], "RFA", "PageNumber = 1");
            Marked(x, AddReportFooter(x), "RFB", OldOnly);
        }));

        // pd_*: which record the header of the new page shows; the break of a section that does not print; a break in the report header.
        foreach (string kind in new[] { "printed", "field", "design", "pn_false" })
        {
            string name = "pd_header_" + kind;
            yield return C(name, () => Build(name, Grouped(60, 3, 2), x =>
            {
                BreakLayout(x, "flow");
                SectionFlags(x, x.Def.ReportFooterArea.Sections[0], f => f.EnableSuppress = true);
                NextSection(x, AddFooter(x), "GFB", kind);
                Field(x, x.Def.PageHeaderArea.Sections[0], "PHR", "\"PHREC \" & ToText({T.id}, \"0\")", 5000, 0, 3000, 240);
                Field(x, x.Def.PageFooterArea.Sections[0], "PFR", "\"PFREC \" & ToText({T.id}, \"0\")", 2200, 0, 2000, 240);
            }));
        }
        foreach (string kind in new[] { "field", "blank" })
        {
            string name = "pd_break_" + kind;   // the group footer of GB has the break and the reset, but does not print
            yield return C(name, () => Build(name, Grouped(3, 3, 2), x =>
            {
                BreakLayout(x, "flow");
                SectionFlags(x, x.Def.ReportFooterArea.Sections[0], f => f.EnableSuppress = true);
                SectionFlags(x, x.GroupFooter(), f => { if (kind == "blank") f.EnableSuppressIfBlank = true; });
                if (kind == "field") SectionFlags(x, x.GroupFooter(), null, (F.crSectionAreaConditionFormulaTypeEnableSuppress, "{T.g} = \"GB\""));
                else
                {
                    x.Rdc.ReportObjectController.Remove(x.GroupFooter().ReportObjects[0]);
                    Field(x, x.GroupFooter(), "GF2", "if {T.g} = \"GB\" then \"\" else \"GF \" & {T.g}", 0, 0, 3000, 240);
                }
            }));
        }
        foreach (string kind in new[] { "field", "design" })
        {
            string name = "pd_rh_" + kind;   // the report header has the break, nothing else prints
            yield return C(name, () => Build(name, Table(3), x =>
            {
                var rh = x.Def.ReportHeaderArea.Sections[0];
                Text(x, rh, "T", 0, 0, 3000, 240, new[] { "TITLE" });
                SectionFlags(x, rh, f => f.EnableNewPageAfter = true);
                NextSection(x, x.Detail(0), "D", kind);
                NextSection(x, x.Def.ReportFooterArea.Sections[0], "RF", kind);
            }));
        }

        // bl_*: which sections count as blank for "suppress blank section" (WP32-Q1): 30 pt sections with the flag, each followed by a marker.
        foreach (var set in new[] { (Name: "bl_details", Kinds: BlankKinds), (Name: "bl_details2", Kinds: BlankKinds2) })
        yield return C(set.Name, () => BuildWithSub(set.Name, Table(1), Table(0, "S"), (x, sub) =>
        {
            Section first = x.Detail(0);
            Text(x, first, "M0", 0, 0, 3000, 240, new[] { "START" });
            Height(x, first, 300);
            SectionFlags(x, first, f => f.EnableKeepTogether = false);
            foreach (var kind in set.Kinds)
            {
                var s = AddDetail(x);
                Blank(x, s, kind, sub);
                Height(x, s, 600);
                SectionFlags(x, s, f => f.EnableSuppressIfBlank = true);
                var m = AddDetail(x);
                Text(x, m, "M" + kind, 0, 0, 4000, 240, new[] { "AFTER-" + kind.ToUpperInvariant() });
                Height(x, m, 300);
            }
        }, set.Name == "bl_details" ? null : (Action<Ctx>)(y =>
        {
            foreach (var s in new[] { y.Detail(0), y.Def.ReportHeaderArea.Sections[0], y.Def.ReportFooterArea.Sections[0], y.Def.PageHeaderArea.Sections[0], y.Def.PageFooterArea.Sections[0] })
                SectionFlags(y, s, f => f.EnableSuppress = true);
        })));
        // The same in group footers whose area prints at the bottom of the page.
        yield return C("bl_area", () => Build("bl_area", Grouped(3, 4), x =>
        {
            Group(x);
            GroupLayout(x);
            foreach (var kind in new[] { "empty", "nullfield", "line" })
            {
                var s = AddFooter(x);
                Blank(x, s, kind, null);
                Height(x, s, 600);
                SectionFlags(x, s, f => f.EnableSuppressIfBlank = true);
                var m = AddFooter(x);
                Text(x, m, "M" + kind, 0, 0, 4000, 240, new[] { "AFTER-" + kind.ToUpperInvariant() });
                Height(x, m, 300);
            }
            AreaBottom(x);
        }));
        // em_*: which sections a report or subreport without records prints (WP32-Q1).
        foreach (int groups in new[] { 0, 1, 2 })
            yield return C("em_main_" + groups, () => Build("em_main_" + groups, Table(0), x => EmptyLayout(x, groups)));
        yield return C("em_main_blank", () => Build("em_main_blank", Table(0), x =>
        {
            EmptyLayout(x, 1);
            foreach (var s in new[] { x.GroupHeader(), x.Detail(0), x.GroupFooter() }) SectionFlags(x, s, f => f.EnableSuppressIfBlank = true);
            var d = AddDetail(x);
            Field(x, d, "ONLYNULL", "{T.txt}", 0, 0, 3000, 240);
            Height(x, d, 600);
            SectionFlags(x, d, f => f.EnableSuppressIfBlank = true);
        }));
        yield return C("em_main_special", () => Build("em_main_special", Table(0), x =>
        {
            EmptyLayout(x, 1);
            string[] tests = { "OnFirstRecord", "OnLastRecord", "IsNull({T.id})", "PreviousIsNull({T.id})", "NextIsNull({T.id})", "Count({T.id}) = 0", "Count({T.id}) > 0", "Count({T.id}, {T.g}) = 0" };
            foreach (string t in tests)
            {
                var s = AddDetail(x);
                Field(x, s, "Q" + Array.IndexOf(tests, t), "if " + t + " then \"T: " + t + "\" else \"F: " + t + "\"", 0, 0, 5000, 240);
                Height(x, s, 300);
            }
        }));
        // "Convert null to default" without records: which nulls become 0 or ""?
        foreach (int level in new[] { 0, 1, 2 })
            yield return C("em_main_default" + level, () => Build("em_main_default" + level, Table(0), x =>
            {
                var ro = (CrystalDecisions.ReportAppServer.ReportDefModel.ReportOptions)x.Rcd.ReportOptions.Clone(true);
                ro.ConvertNullFieldToDefault = level > 0;
                ro.ConvertOtherNullsToDefault = level > 1;
                x.Rcd.ModifyReportOptions(ro);
                EmptyLayout(x, 1);
                foreach (var (s, n) in new[] { (x.Def.ReportHeaderArea.Sections[0], "RH"), (x.GroupHeader(), "GH"), (x.Detail(0), "D"), (x.GroupFooter(), "GF"), (x.Def.ReportFooterArea.Sections[0], "RF") })
                {
                    Field(x, s, n + "1", "\"" + n + "1 \" & ToText({T.id}, \"0\")", 5000, 0, 1000, 240);
                    Field(x, s, n + "2", "if {T.id} = 0 then \"" + n + "2 ZERO\" else \"" + n + "2 NOT\"", 6000, 0, 1500, 240);
                    Field(x, s, n + "3", "\"" + n + "3\" & {T.txt}", 7500, 0, 1000, 240);
                    Field(x, s, n + "4", "\"" + n + "4 \" & ToText(Sum({T.id}), \"0\")", 8500, 0, 1000, 240);
                    Field(x, s, n + "5", "if IsNull({T.id}) then \"" + n + "5\"", 9500, 0, 1000, 240);
                }
            }));
        yield return C("em_main_breaks", () => Build("em_main_breaks", Table(0), x =>
        {
            EmptyLayout(x, 1);
            SectionFlags(x, x.GroupFooter(), f => f.EnableNewPageAfter = true);
        }));
        // A subreport with records of its own in the details and group footer of a main report without records.
        yield return C("em_main_sub", () => BuildWithSub("em_main_sub", Table(0), Table(2, "S"), (x, sub) =>
        {
            EmptyLayout(x, 1);
            Subreport(x, x.Detail(0), "Sub1", sub, 5040, 0, 4320, 300, okt: false);
            Subreport(x, x.GroupFooter(), "Sub2", sub, 5040, 0, 4320, 300, okt: false);
            foreach (var s in new[] { x.Detail(0), x.GroupFooter() }) Height(x, s, 800);   // the import enlarges the section
        }));
        foreach (int groups in new[] { 0, 1 })
            yield return C("em_sub_" + groups, () => BuildWithSub("em_sub_" + groups, Table(2), Table(0, "S"), (x, sub) =>
            {
                Field(x, x.Detail(0), "D", "\"MAIN \" & ToText({T.id}, \"0\")", 0, 0, 3000, 240);
                Subreport(x, x.Detail(0), "Sub1", sub, 5040, 0, 4320, 300, okt: false);
                Height(x, x.Detail(0), 400);
            }, y => EmptyLayout(y, groups)));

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

    static Section AddReportFooter(Ctx x)
    {
        var area = x.Def.ReportFooterArea;
        x.Rdc.ReportSectionController.Add(new Section { Kind = CrAreaSectionKindEnum.crAreaSectionKindReportFooter, Name = "RF" + area.Sections.Count, Height = 300 }, area, -1);
        return area.Sections[area.Sections.Count - 1];
    }

    static Section AddHeader(Ctx x)
    {
        var area = x.Def.GroupHeaderArea[0];
        x.Rdc.ReportSectionController.Add(new Section { Kind = CrAreaSectionKindEnum.crAreaSectionKindGroupHeader, Name = "GH" + area.Sections.Count, Height = 300 }, area, -1);
        return area.Sections[area.Sections.Count - 1];
    }

    /// <summary>pb_*: group layout whose footer leaves a page break waiting; page number and page count in the page footer.</summary>
    static void BreakLayout(Ctx x, string place)
    {
        Group(x);
        GroupLayout(x);
        SectionFlags(x, x.GroupFooter(), f =>
        {
            f.EnablePrintAtBottomOfPage = place.StartsWith("bottom");
            f.EnableNewPageAfter = place != "bottomonly";
            f.EnableResetPageNumberAfter = place != "noreset" && place != "bottomonly";
        });
        var pf = x.Def.PageFooterArea.Sections[0];
        Field(x, pf, "PG", "\"PAGE \" & ToText(PageNumber, \"0\") & \" OF \" & ToText(TotalPageCount, \"0\")", 4500, 0, 3000, 240);
        Field(x, pf, "NM", "PageNofM", 8000, 0, 3000, 240);
    }

    /// <summary>pb_*: a section with its name and the page number, and what decides whether it prints. true/false: the condition on the new page.</summary>
    static void NextSection(Ctx x, Section s, string name, string kind)
    {
        string value = "\"" + name + " P\" & ToText(PageNumber, \"0\")";
        switch (kind)
        {
            case "blank": value = "\"\""; break;
            case "blankpn_new": value = "if PageNumber = 1 then \"\" else " + value; break;
            case "blankpn_old": value = "if PageNumber = 2 then \"\" else " + value; break;
        }
        Field(x, s, name, value, 0, 0, 3000, 240);
        Height(x, s, 300);
        string condition = null;
        switch (kind)
        {
            case "field": condition = "{T.id} > 0"; break;
            case "pn_true": condition = "PageNumber = 1"; break;
            case "pn_false": condition = "PageNumber <> 1"; break;
            case "pn_always": condition = "PageNumber > 0"; break;
            case "pn3_true": condition = "PageNumber = 4"; break;
            case "pn3_false": condition = "PageNumber <> 4"; break;
            case "tpc_true": condition = "TotalPageCount > 0"; break;
            case "tpc_false": condition = "TotalPageCount < 0"; break;
            case "pnf_true": Formula(x, "pn", "ToText(PageNumber, \"0\")"); condition = "{@pn} = \"1\""; break;
            case "pnf_false": Formula(x, "pn", "ToText(PageNumber, \"0\")"); condition = "{@pn} <> \"1\""; break;
        }
        var formulas = condition == null ? new (F, string)[0] : new[] { (F.crSectionAreaConditionFormulaTypeEnableSuppress, condition) };
        SectionFlags(x, s, f =>
        {
            f.EnableKeepTogether = false;
            if (kind == "design") f.EnableSuppress = true;
            if (kind.StartsWith("blank")) f.EnableSuppressIfBlank = true;
        }, formulas);
    }

    /// <summary>pc_*: a 15 pt section with its name and page number and an optional suppress condition.</summary>
    static void Marked(Ctx x, Section s, string name, string suppress, Action<SectionFormat> set = null)
    {
        Field(x, s, name, "\"" + name + " P\" & ToText(PageNumber, \"0\")", 3500, 0, 2000, 240);
        Height(x, s, 300);
        var formulas = suppress == null ? new (F, string)[0] : new[] { (F.crSectionAreaConditionFormulaTypeEnableSuppress, suppress) };
        SectionFlags(x, s, f => { f.EnableKeepTogether = false; set?.Invoke(f); }, formulas);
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

    static Section _spanFrom;
    static readonly string[] BlankKinds = { "empty", "nullfield", "emptyformula", "spaces", "line", "box", "lineandnull", "suppressedline", "suppressedtext",
        "formulasuppressedtext", "textspaces", "emptysub" };

    static readonly string[] BlankKinds2 = { "textempty", "textfield", "subnothing", "boxandnull", "lineandhidden", "lineandspaces", "spanandnull", "end", "suppressednull", "lineandsub" };

    /// <summary>The content of a section that may count as blank.</summary>
    static void Blank(Ctx x, Section s, string kind, string sub)
    {
        LineObject Line(string name) => new LineObject { Name = name, Left = 5000, Right = 8000, Top = 300, Bottom = 300, LineThickness = 20,
            LineStyle = CrLineStyleEnum.crLineStyleSingle, SectionName = s.Name, EndSectionName = s.Name };
        void Suppressed(string formula)
        {
            Text(x, s, "T" + kind, 0, 0, 3000, 240, new[] { "HIDDEN" });
            ISCRReportObject o = s.ReportObjects[0];
            var copy = (ISCRReportObject)o.Clone(true);
            if (formula == null) copy.Format.EnableSuppress = true;
            else copy.Format.ConditionFormulas[CrObjectFormatConditionFormulaTypeEnum.crObjectFormatConditionFormulaTypeEnableSuppress] =
                new ConditionFormula { Text = formula, Syntax = CrFormulaSyntaxEnum.crFormulaSyntaxCrystal };
            x.Rdc.ReportObjectController.Modify(o, copy);
        }
        switch (kind)
        {
            case "nullfield": Field(x, s, "F" + kind, "if {T.id} < 0 then {T.txt}", 0, 0, 3000, 240); break;
            case "emptyformula": Field(x, s, "F" + kind, "\"\"", 0, 0, 3000, 240); break;
            case "spaces": Field(x, s, "F" + kind, "\"   \"", 0, 0, 3000, 240); break;
            case "line": x.Rdc.ReportObjectController.Add(Line("L1"), s, -1); break;
            case "box":
                x.Rdc.ReportObjectController.Add(new BoxObject { Name = "B1", Left = 5000, Right = 8000, Top = 100, Bottom = 400, LineThickness = 20,
                    LineStyle = CrLineStyleEnum.crLineStyleSingle, SectionName = s.Name, EndSectionName = s.Name }, s, -1);
                break;
            case "lineandnull":
                x.Rdc.ReportObjectController.Add(Line("L2"), s, -1);
                Field(x, s, "F" + kind, "\"\"", 0, 0, 3000, 240);
                break;
            case "suppressedline":
                var l = Line("L3");
                l.Format.EnableSuppress = true;
                x.Rdc.ReportObjectController.Add(l, s, -1);
                break;
            case "textempty": Text(x, s, "T" + kind, 0, 0, 3000, 240, new[] { "" }); break;
            case "textfield":
            {
                Formula(x, "blankpart", "\"\"");
                var t = new TextObject { Name = "T" + kind, Left = 0, Top = 0, Width = 3000, Height = 240, FontColor = new FontColor { Font = new RasFont { Name = "Arial", Size = 10 } } };
                var p = new Paragraph { Alignment = CrAlignmentEnum.crAlignmentLeft };
                p.ParagraphElements.Add(new ParagraphFieldElement { DataSource = "{@blankpart}", Kind = CrParagraphElementKindEnum.crParagraphElementKindField, FontColor = t.FontColor.Clone(true) });
                t.Paragraphs.Add(p);
                x.Rdc.ReportObjectController.Add(t, s, -1);
                break;
            }
            case "subnothing": Subreport(x, s, "Sub1", sub, 0, 0, 4320, 300, okt: false); break;
            case "lineandsub":
                x.Rdc.ReportObjectController.Add(Line("L6"), s, -1);
                Subreport(x, s, "Sub2", sub, 0, 0, 4320, 200, okt: false);
                break;
            case "boxandnull":
                x.Rdc.ReportObjectController.Add(new BoxObject { Name = "B2", Left = 5000, Right = 8000, Top = 100, Bottom = 400, LineThickness = 20,
                    LineStyle = CrLineStyleEnum.crLineStyleSingle, SectionName = s.Name, EndSectionName = s.Name }, s, -1);
                Field(x, s, "F" + kind, "\"\"", 0, 0, 3000, 240);
                break;
            case "lineandhidden":
                Suppressed(null);
                x.Rdc.ReportObjectController.Add(Line("L4"), s, -1);
                break;
            case "lineandspaces":
                Text(x, s, "T" + kind, 0, 0, 3000, 240, new[] { "   " });
                x.Rdc.ReportObjectController.Add(Line("L5"), s, -1);
                break;
            case "spanandnull": Field(x, s, "F" + kind, "\"\"", 0, 0, 3000, 240); _spanFrom = s; break;
            case "end":
                Text(x, s, "T" + kind, 0, 0, 3000, 240, new[] { "END" });
                x.Rdc.ReportObjectController.Add(new LineObject { Name = "VS", Left = 6000, Right = 6000, Top = 100, Bottom = 100, LineThickness = 20,
                    LineStyle = CrLineStyleEnum.crLineStyleSingle, SectionName = _spanFrom.Name, EndSectionName = s.Name }, _spanFrom, -1);
                break;
            case "suppressednull":
                Suppressed(null);
                Field(x, s, "F" + kind, "\"\"", 0, 0, 3000, 240);
                break;
            case "suppressedtext": Suppressed(null); break;
            case "formulasuppressedtext": Suppressed("{T.id} > 0"); break;
            case "textspaces": Text(x, s, "T" + kind, 0, 0, 3000, 240, new[] { "   " }); break;
            case "emptysub": Subreport(x, s, "Sub1", sub, 0, 0, 4320, 300, okt: false); break;
        }
    }

    /// <summary>Texts, null fields, record numbers and lines in every section, to see which print without records.</summary>
    static void EmptyLayout(Ctx x, int groups)
    {
        void Fill(Section s, string name)
        {
            Text(x, s, "T" + name, 0, 0, 1500, 240, new[] { name + "-TEXT" });
            Field(x, s, "N" + name, "if IsNull({T.id}) then \"NULL\" else \"VALUE \" & ToText({T.id}, \"0\")", 1500, 0, 1000, 240);
            Field(x, s, "R" + name, "\"REC \" & ToText(RecordNumber, \"0\")", 2500, 0, 1500, 240);
            x.Rdc.ReportObjectController.Add(new LineObject { Name = "L" + name, Left = 0, Right = 4000, Top = 280, Bottom = 280, LineThickness = 20,
                LineStyle = CrLineStyleEnum.crLineStyleSingle, SectionName = s.Name, EndSectionName = s.Name }, s, -1);
            Height(x, s, 300);
            SectionFlags(x, s, f => f.EnableKeepTogether = false);
        }
        for (int g = 0; g < groups; g++)
        {
            var table = (ISCRTable)x.Rcd.Database.Tables[0];
            var field = table.DataFields.Cast<ISCRField>().First(f => f.Name == (g == 0 ? "g" : "txt"));
            x.Rcd.DataDefController.GroupController.Add(-1, new Group { ConditionField = (Field)field });
        }
        for (int g = 0; g < groups; g++)
        {
            Fill(x.GroupHeader(g), "GH" + (g + 1));
            Fill(x.GroupFooter(g), "GF" + (g + 1));
        }
        Fill(x.Detail(0), "D");
        Fill(x.Def.ReportHeaderArea.Sections[0], "RH");
        Field(x, x.Def.PageHeaderArea.Sections[0], "RPH", "\"PH-REC \" & ToText(RecordNumber, \"0\")", 5000, 0, 1500, 240);
        Fill(x.Def.ReportFooterArea.Sections[0], "RF");
    }

    /// <summary>Builds a subreport file first and gives its path to <paramref name="fill"/>.</summary>
    static void BuildWithSub(string name, DataSet data, DataSet subData, Action<Ctx, string> fill, Action<Ctx> subFill = null)
    {
        string sub = Path.Combine(_out, name + "_sub.rpt");
        BuildSub(sub, subData, subFill ?? (y => { Field(y, y.Detail(0), "S", "{T.txt}", 0, 0, 3000, 240); Height(y, y.Detail(0), 240);
            foreach (var s in new[] { y.Def.ReportHeaderArea.Sections[0], y.Def.ReportFooterArea.Sections[0], y.Def.PageHeaderArea.Sections[0], y.Def.PageFooterArea.Sections[0] })
                SectionFlags(y, s, f => f.EnableSuppress = true); }));
        Build(name, data, x =>
        {
            fill(x, sub);
            foreach (string n in x.Rcd.SubreportController.GetSubreportNames()) x.SubData[n] = subData;
        });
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
