// Throw-away prototype for check K2: generate synthetic Crystal reports with text objects through
// in-process RAS, export them to PDF, and write the object specification for the comparison.
// Usage: K2.Crystal <blank.rpt> <outDir>
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using CrystalDecisions.CrystalReports.Engine;
using CrystalDecisions.ReportAppServer.ClientDoc;
using CrystalDecisions.ReportAppServer.Controllers;
using CrystalDecisions.ReportAppServer.ReportDefModel;
using CrystalDecisions.Shared;
using RasFont = CrystalDecisions.ReportAppServer.ReportDefModel.Font;
using Section = CrystalDecisions.ReportAppServer.ReportDefModel.Section;
using Area = CrystalDecisions.ReportAppServer.ReportDefModel.Area;
using TextObject = CrystalDecisions.ReportAppServer.ReportDefModel.TextObject;
using ReportDocument = CrystalDecisions.CrystalReports.Engine.ReportDocument;

static class Program
{
    static readonly int[] Sizes = { 7, 8, 9, 10, 11, 12, 14 };
    static readonly (string name, bool bold)[] Fonts =
    {
        ("Arial", false), ("Arial", true), ("Times New Roman", false), ("Microsoft Sans Serif", false)
    };
    static readonly string[] Lines =
    {
        "Rechnungsbetrag inkl. MwSt.: 12.345,67 EUR (Kunde 0815)",
        "Lieferschein Nr. 4711 vom 01.01.2026 - Größe XL, Menge 1.000 Stück",
        "WWW iiii MMM llll 0123456789 ÄÖÜ äöü ß %&/()=?",
    };
    const string Para =
        "Die Lieferung erfolgt frei Haus innerhalb von vierzehn Tagen nach Auftragseingang. " +
        "Bei Zahlung innerhalb von zehn Tagen gewähren wir zwei Prozent Skonto, danach ist der " +
        "Rechnungsbetrag ohne Abzug fällig. Reklamationen werden nur innerhalb von acht Tagen nach " +
        "Erhalt der Ware anerkannt. Es gelten unsere Allgemeinen Geschäftsbedingungen.";

    static int Main(string[] args)
    {
        string blank = args[0], outDir = args[1];
        Directory.CreateDirectory(outDir);
        var spec = new StringBuilder();
        spec.AppendLine("report\tobject\tfont\tbold\tsize\talign\tsection\tleftTw\ttopTw\twidthTw\theightTw\twrap\ttext");

        int r = 0;
        foreach (var f in Fonts)
        {
            for (int li = 0; li < Lines.Length; li++)
                Build(blank, outDir, $"line_{r:D2}_{li}", f, spec, singleLine: Lines[li]);
            Build(blank, outDir, $"wrap_{r:D2}", f, spec, singleLine: null);
            r++;
        }
        File.WriteAllText(Path.Combine(outDir, "spec.tsv"), spec.ToString(), new UTF8Encoding(false));
        return 0;
    }

    static void Build(string blank, string outDir, string name, (string name, bool bold) font, StringBuilder spec, string singleLine)
    {
        var doc = new ReportDocument();
        doc.Load(blank);
        ISCDReportClientDocument rcd = doc.ReportClientDocument;
        var rdc = rcd.ReportDefController;
        var area = rcd.ReportDefinition.ReportHeaderArea;
        var sec = area.Sections[0];

        var placed = new List<(string obj, string align, int size, int sectionIdx, int left, int top, int width, int height, bool wrap, string text)>();
        if (singleLine != null)
        {
            // 7 sizes x 3 alignments, one section
            int top = 0;
            foreach (int size in Sizes)
                foreach (var align in new[] { "L", "C", "R" })
                {
                    int h = (int)Math.Ceiling(size * 20 * 1.5);
                    string obj = $"T{size}{align}";
                    AddText(rdc, sec, obj, font, size, align, 720, top, 7200, h, false, singleLine);
                    placed.Add((obj, align, size, 0, 720, top, 7200, h, false, singleLine));
                    top += h + 60;
                }
            SetHeight(rdc, sec, top + 200);
        }
        else
        {
            // one growing paragraph per size, each in its own section; plus a narrower box
            int idx = 0;
            foreach (int size in Sizes)
                foreach (int width in new[] { 3168, 4752 }) // 2.2 in, 3.3 in
                {
                    Section s = idx == 0 ? sec : AddSection(rdc, area, idx);
                    int h = (int)Math.Ceiling(size * 20 * 1.5);
                    string obj = $"P{size}w{width}";
                    AddText(rdc, s, obj, font, size, "L", 720, 0, width, h, true, Para);
                    placed.Add((obj, "L", size, idx, 720, 0, width, h, true, Para));
                    SetHeight(rdc, s, h + 120);
                    idx++;
                }
        }

        string pdf = Path.Combine(outDir, name + ".pdf");
        doc.ExportToDisk(ExportFormatType.PortableDocFormat, pdf);
        doc.SaveAs(Path.Combine(outDir, name + ".rpt"));
        doc.Close();
        foreach (var p in placed)
            spec.AppendLine(string.Join("\t", name, p.obj, font.name, font.bold ? "1" : "0", p.size.ToString(CultureInfo.InvariantCulture), p.align,
                p.sectionIdx, p.left, p.top, p.width, p.height, p.wrap ? "1" : "0", p.text));
        Console.WriteLine("exported " + pdf);
    }

    static void AddText(ReportDefController2 rdc, Section sec, string name, (string name, bool bold) font, int size, string align,
                        int left, int top, int width, int height, bool canGrow, string text)
    {
        var t = new TextObject { Name = name, Left = left, Top = top, Width = width, Height = height };
        var fc = new FontColor { Font = new RasFont { Name = font.name, Size = size, Bold = font.bold } };
        t.FontColor = fc;
        var p = new Paragraph
        {
            Alignment = align == "L" ? CrAlignmentEnum.crAlignmentLeft : align == "C" ? CrAlignmentEnum.crAlignmentHorizontalCenter : CrAlignmentEnum.crAlignmentRight
        };
        var e = new ParagraphTextElement { Text = text, Kind = CrParagraphElementKindEnum.crParagraphElementKindText, FontColor = fc.Clone(true) };
        p.ParagraphElements.Add(e);
        t.Paragraphs.Add(p);
        t.Format.EnableCanGrow = canGrow;
        rdc.ReportObjectController.Add(t, sec, -1);
    }

    static Section AddSection(ReportDefController2 rdc, ISCRArea area, int index)
    {
        var s = new Section { Kind = CrAreaSectionKindEnum.crAreaSectionKindReportHeader, Name = "RH" + index, Height = 400 };
        rdc.ReportSectionController.Add(s, area, -1);
        return area.Sections[area.Sections.Count - 1];
    }

    static void SetHeight(ReportDefController2 rdc, Section sec, int height)
    {
        var copy = sec.Clone(true);
        copy.Height = height;
        rdc.ReportSectionController.SetProperty(sec, CrReportSectionPropertyEnum.crReportSectionPropertyHeight, height);
    }
}
