// Throw-away prototype for check K4: how does Crystal split growing sections and subreports across pages?
// Builds synthetic reports through in-process RAS from SAP's blank item template, prints them through
// Crystal's print path to "Microsoft Print to PDF" (AD27) and writes the element specification.
// Usage: K4.Crystal <blank.rpt> <outDir>
using System;
using System.Collections.Generic;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using System.Text;
using CrystalDecisions.ReportAppServer.ClientDoc;
using CrystalDecisions.ReportAppServer.Controllers;
using CrystalDecisions.ReportAppServer.ReportDefModel;
using Area = CrystalDecisions.ReportAppServer.ReportDefModel.Area;
using RasFont = CrystalDecisions.ReportAppServer.ReportDefModel.Font;
using ReportDocument = CrystalDecisions.CrystalReports.Engine.ReportDocument;
using Section = CrystalDecisions.ReportAppServer.ReportDefModel.Section;
using TextObject = CrystalDecisions.ReportAppServer.ReportDefModel.TextObject;

static class Program
{
    static string _blank, _out;
    static bool _okt = true;
    static string _case = "?";
    static readonly StringBuilder Spec = new StringBuilder("report\telement\tkind\tsection\tleftTw\ttopTw\twidthTw\theightTw\tfont\tsize\tlines\n");

    static int Main(string[] a)
    {
        _blank = a[0]; _out = a[1];
        Directory.CreateDirectory(_out);

        // subreport source: report header with 50 numbered lines
        _okt = Environment.GetEnvironmentVariable("K4_SUB_OKT") == "1";
        string subPath = Path.Combine(_out, "sub_source.rpt");
        Build(subPath, null, (rdc, rcd, rh) =>
        {
            AddText(rdc, rh[0], "S", "Arial", 9, 0, 0, 4000, 200, Lines("S", 50), true, "sub_source");
            SetHeight(rdc, rh[0], 300);
        }, export: false);

        // Content lives in the Details area: Details a = spacer, Details b = the test section.
        // kt = section keepTogether, okt = object keepTogether ("keep object together").
        void Case(string name, int spacer, bool kt, bool okt, Action<ReportDefController2, ISCDReportClientDocument, Section> body)
            => Build(Path.Combine(_out, name + ".rpt"), name, (rdc, rcd, rh) =>
            {
                var d = rcd.ReportDefinition.DetailArea.Sections[0];
                Spacer(rdc, d, spacer, name);
                SetKeep(rdc, d, false);
                var s = AddSection(rdc, rcd, 1);
                _okt = okt; _case = name;
                body(rdc, rcd, s);
                SetKeep(rdc, s, kt);
                Spec.AppendLine(string.Join("	", name, "#flags", kt ? "kt" : "-", okt ? "okt" : "-", spacer, 0, 0, 0, "", 0, 0));
            });

        Action<ReportDefController2, ISCDReportClientDocument, Section> single = (rdc, rcd, s) =>
        { AddText(rdc, s, "A", "Arial", 10, 0, 0, 4320, 240, Lines("A", 40), true, "?", 1); SetHeight(rdc, s, 400); };
        Action<ReportDefController2, ISCDReportClientDocument, Section> side = (rdc, rcd, s) =>
        {
            AddText(rdc, s, "A", "Arial", 10, 0, 0, 4320, 240, Lines("A", 40), true, "?", 1);
            AddText(rdc, s, "B", "Times New Roman", 12, 5040, 70, 4320, 290, Lines("B", 30), true, "?", 1);
            SetHeight(rdc, s, 400);
        };
        Action<ReportDefController2, ISCDReportClientDocument, Section> sub = (rdc, rcd, s) =>
        {
            AddText(rdc, s, "A", "Arial", 10, 0, 0, 4320, 240, Lines("A", 40), true, "?", 1);
            rcd.SubreportController.ImportSubreport("Sub1", subPath, s);
            ISCRReportObject so = null;
            foreach (ISCRReportObject o in s.ReportObjects)
                if (o.Kind == CrReportObjectKindEnum.crReportObjectKindSubreport) so = o;
            var copy = (ISCRReportObject)so.Clone(true);
            copy.Left = 5040; copy.Top = 0; copy.Width = 4320; copy.Height = 300;
            copy.Format.EnableKeepTogether = _okt;
            rdc.ReportObjectController.Modify(so, copy);
            SetHeight(rdc, s, 400);
        };
        Action<ReportDefController2, ISCDReportClientDocument, Section> tall = (rdc, rcd, s) =>
        {
            for (int k = 0; k < 20; k++)
                AddText(rdc, s, "M" + k.ToString("D2"), "Arial", 10, 0, k * 1000, 4320, 240, new[] { $"M{k:D2} fixed at {k * 1000} tw" }, false, "?", 1);
            SetHeight(rdc, s, 20200);
        };
        Action<ReportDefController2, ISCDReportClientDocument, Section> below = (rdc, rcd, s) =>
        {
            AddText(rdc, s, "A", "Arial", 10, 0, 0, 4320, 240, Lines("A", 40), true, "?", 1);
            AddText(rdc, s, "F", "Arial", 10, 0, 600, 4320, 240, new[] { "FIXED-BELOW" }, false, "?", 1);
            AddText(rdc, s, "G", "Arial", 10, 5040, 600, 4320, 240, new[] { "FIXED-RIGHT" }, false, "?", 1);
            SetHeight(rdc, s, 900);
        };
        Action<ReportDefController2, ISCDReportClientDocument, Section> stack = (rdc, rcd, s) =>
        {
            AddText(rdc, s, "A", "Arial", 10, 0, 0, 4320, 240, Lines("A", 30), true, "?", 1);
            AddText(rdc, s, "C", "Arial", 10, 0, 400, 4320, 240, Lines("C", 30), true, "?", 1);
            SetHeight(rdc, s, 700);
        };
        Action<ReportDefController2, ISCDReportClientDocument, Section> short25 = (rdc, rcd, s) =>
        { AddText(rdc, s, "A", "Arial", 10, 0, 0, 4320, 240, Lines("A", 25), true, "?", 1); SetHeight(rdc, s, 400); };

        Case("d1_single", 9000, false, false, single);
        Case("d2_side", 9000, false, false, side);
        Case("d3_side_okt", 9000, false, true, side);
        Case("d4_side_kt", 9000, true, false, side);
        Case("d5_sub", 9000, false, false, sub);
        Case("d6_tall", 2000, false, false, tall);
        Case("d7_tall_kt", 2000, true, false, tall);
        Case("d8_keep_fits", 9000, true, false, short25);
        Case("d9_below", 9000, false, false, below);
        Case("d10_stack", 9000, false, false, stack);
        File.WriteAllText(Path.Combine(_out, "spec.tsv"), Spec.ToString(), new UTF8Encoding(false));
        return 0;
    }

    static string[] Lines(string p, int n) => Enumerable.Range(1, n).Select(i => $"{p}{i:D2} Zeile {i} von {n}").ToArray();

    static void Build(string path, string name, Action<ReportDefController2, ISCDReportClientDocument, List<Section>> fill, bool export = true)
    {
        var doc = new ReportDocument();
        doc.Load(_blank);
        ISCDReportClientDocument rcd = doc.ReportClientDocument;
        var rdc = rcd.ReportDefController;
        // markers in page header and page footer
        var ph = rcd.ReportDefinition.PageHeaderArea.Sections[0];
        var pf = rcd.ReportDefinition.PageFooterArea.Sections[0];
        AddText(rdc, ph, "PH", "Arial", 8, 0, 0, 4000, 200, new[] { "PAGEHEADER" }, false, null);
        AddText(rdc, pf, "PF", "Arial", 8, 0, 0, 4000, 200, new[] { "PAGEFOOTER" }, false, null);
        var rh = new List<Section> { rcd.ReportDefinition.ReportHeaderArea.Sections[0] };
        fill(rdc, rcd, rh);
        doc.SaveAs(path);
        if (export)
        {
            var ps = new PrinterSettings { PrinterName = "Microsoft Print to PDF", PrintToFile = true, PrintFileName = Path.ChangeExtension(Path.GetFullPath(path), ".pdf") };
            doc.PrintToPrinter(ps, new PageSettings(ps), false);
            Console.WriteLine("printed " + name);
        }
        doc.Close();
    }

    static void Spacer(ReportDefController2 rdc, Section s, int height, string report)
    {
        AddText(rdc, s, "SP", "Arial", 8, 0, 0, 4000, 200, new[] { "SPACER" }, false, report, 0);
        SetHeight(rdc, s, height);
    }

    static void AddText(ReportDefController2 rdc, Section sec, string name, string font, int size, int left, int top, int width, int height,
                        string[] lines, bool canGrow, string report, int sectionIdx = 0)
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
        t.Format.EnableCanGrow = canGrow;
        t.Format.EnableKeepTogether = _okt;
        rdc.ReportObjectController.Add(t, sec, -1);
        if (report != null)
            Spec.AppendLine(string.Join("\t", report, name, "text", sectionIdx, left, top, width, height, font, size, lines.Length));
    }

    static Section AddSection(ReportDefController2 rdc, ISCDReportClientDocument rcd, int index)
    {
        var area = rcd.ReportDefinition.DetailArea;
        var s = new Section { Kind = CrAreaSectionKindEnum.crAreaSectionKindDetail, Name = "D" + index, Height = 400 };
        rdc.ReportSectionController.Add(s, area, -1);
        return area.Sections[area.Sections.Count - 1];
    }

    static void SetKeep(ReportDefController2 rdc, Section s, bool keep)
    {
        var f = s.Format.Clone(true);
        ((SectionFormat)f).EnableKeepTogether = keep;
        rdc.ReportSectionController.SetProperty(s, CrReportSectionPropertyEnum.crReportSectionPropertyFormat, f);
    }

    static void SetHeight(ReportDefController2 rdc, Section sec, int height)
        => rdc.ReportSectionController.SetProperty(sec, CrReportSectionPropertyEnum.crReportSectionPropertyHeight, height);
}
