// Throw-away generator of the WP6 reference cases (implementation plan §4.1, K14 open detail): what Crystal prints for a
// text object or field without "can grow" whose text is wider than its box, plus the line-breaking details of T-FONT-02
// (long words, hyphens, paragraphs, trailing spaces). Built through in-process RAS from SAP's blank item template and
// printed through Crystal's print path to "Microsoft Print to PDF" (AD27), as the WP8 generator.
// Usage: WP6.Crystal <blank.rpt> <outDir> [case ...]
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
        public Section Detail(int i) => Def.DetailArea.Sections[i];
    }

    static int Main(string[] a)
    {
        _blank = a[0]; _out = a[1];
        Directory.CreateDirectory(_out);
        var only = new HashSet<string>(a.Skip(2));
        foreach (var c in Cases())
        {
            if (only.Count > 0 && !only.Contains(c.Key)) continue;
            try { c.Value(); }
            catch (Exception ex) { Console.WriteLine(c.Key + " FAILED: " + ex); Log.AppendLine(c.Key + "\tFAILED\t" + ex.Message); }
        }
        File.AppendAllText(Path.Combine(_out, "log.tsv"), Log.ToString(), new UTF8Encoding(false));
        return 0;
    }

    /// <summary>The texts of the cases; shared with the test (tests/layout/crystal/wp6_crystal.tsv documents them).</summary>
    public static readonly string[] Words =
    {
        "Rechnung", "Kunde", "Lieferung", "und", "der", "die", "das", "mit", "Betrag", "offen", "bitte", "Zahlung", "innerhalb",
        "von", "Tagen", "ohne", "Abzug", "Vertrag", "Anlage", "Position", "Menge", "Preis", "netto", "brutto",
    };

    /// <summary>"P01 Rechnung P02 Kunde …" with <paramref name="n"/> numbered words.</summary>
    static string Long(string p, int n) => string.Join(" ", Enumerable.Range(1, n).Select(i => $"{p}{i:D2} {Words[(i - 1) % Words.Length]}"));

    static IEnumerable<KeyValuePair<string, Action>> Cases()
    {
        KeyValuePair<string, Action> C(string name, Action action) => new KeyValuePair<string, Action>(name, action);

        // t01: text objects without can grow, text wider than the box; every case in its own 72 pt section, object at the top.
        yield return C("t01_text_fixed", () => Build("t01_text_fixed", Table(1), x =>
        {
            var cases = new (string Name, int W, int H, string[] Paras, string Font, int Size, CrAlignmentEnum Align)[]
            {
                ("A", 7200, 240, new[] { Long("A", 30) }, "Arial", 10, CrAlignmentEnum.crAlignmentLeft),            // 1-line box, ~2.5 lines
                ("B", 7200, 290, new[] { Long("B", 30) }, "Arial", 12, CrAlignmentEnum.crAlignmentLeft),
                ("C", 7200, 330, new[] { Long("C", 26) }, "Arial", 14, CrAlignmentEnum.crAlignmentLeft),
                ("D", 7200, 500, new[] { Long("D", 48) }, "Arial", 10, CrAlignmentEnum.crAlignmentLeft),            // 2.2-line box, ~4 lines
                ("E", 7200, 120, new[] { Long("E", 24) }, "Arial", 10, CrAlignmentEnum.crAlignmentLeft),            // half a line high
                ("F", 7200, 240, new[] { "F1 erster Absatz", "F2 zweiter Absatz" }, "Arial", 10, CrAlignmentEnum.crAlignmentLeft),
                ("G", 2000, 240, new[] { "Gx Straßenverkehrsordnungsbehördenleiterin G2 und G3 mehr" }, "Arial", 10, CrAlignmentEnum.crAlignmentLeft),
                ("H", 2000, 720, new[] { "H1 Wartungs-Reparatur-Ersatzteil-Gutachten H2 und Fahrzeug-Kennzeichen-Halter H3" }, "Arial", 10, CrAlignmentEnum.crAlignmentLeft),
                ("I", 7200, 240, new[] { Long("I", 30) }, "Arial", 10, CrAlignmentEnum.crAlignmentHorizontalCenter),
                ("J", 7200, 240, new[] { Long("J", 30) }, "Arial", 10, CrAlignmentEnum.crAlignmentRight),
                ("K", 3000, 240, new[] { "K1 CENTER-TRAIL        " }, "Arial", 10, CrAlignmentEnum.crAlignmentHorizontalCenter),
                ("L", 3000, 240, new[] { "L1 RIGHT-TRAIL        " }, "Arial", 10, CrAlignmentEnum.crAlignmentRight),
                ("M", 7200, 290, new[] { Long("M", 30) }, "Times New Roman", 12, CrAlignmentEnum.crAlignmentLeft),
                ("N", 2000, 960, new[] { "N1 drei    Leerzeichen N2 vor dem N3 Umbruch       N4 hier N5 und N6 weiter" }, "Arial", 10, CrAlignmentEnum.crAlignmentLeft),
            };
            for (int i = 0; i < cases.Length; i++)
            {
                var c = cases[i];
                Section s = i == 0 ? x.Detail(0) : AddDetail(x);
                Text(x, s, c.Name, 0, 0, c.W, c.H, c.Paras, font: c.Font, size: c.Size, align: c.Align);
                Height(x, s, 1440);
            }
        }));

        // t02: string fields without can grow (S3: first line, clipped), a two-line box, and a value with a line break.
        yield return C("t02_field_fixed", () => Build("t02_field_fixed", Rows(Long("R", 30), "Q1 erste Zeile\nQ2 zweite Zeile"), x =>
        {
            Field(x, x.Detail(0), "FA", "{T.txt}", 0, 0, 7200, 240);
            Height(x, x.Detail(0), 1440);
            var b = AddDetail(x);
            Field(x, b, "FB", "{T.txt}", 0, 0, 7200, 500);
            Height(x, b, 1440);
            var c = AddDetail(x);
            Field(x, c, "FC", "{T.txt}", 0, 0, 7200, 240, grow: true);
            Height(x, c, 1440);
            var d = AddDetail(x);
            Field(x, d, "FD", "{T.txt}", 0, 0, 7200, 360);            // 1.6 lines high
            Height(x, d, 1440);
            var e = AddDetail(x);
            Field(x, e, "FE", "{T.txt}", 0, 0, 7200, 240, align: CrAlignmentEnum.crAlignmentRight);
            Height(x, e, 1440);
        }));

        // t03: growing twins of t01 (how Crystal breaks the same texts), hyphens, long words, right alignment in a 1-line box.
        yield return C("t03_text_grow", () => Build("t03_text_grow", Table(1), x =>
        {
            const string hyphens = "P1 Kfz-Kennzeichen P2 Wartungs-Vertrag P3 Ersatz-Teil P4 Halter-Wechsel P5 Liefer-Termin P6 Abhol-Datum "
                + "P7 Schaden-Gutachten P8 Rechnungs-Betrag P9 Zahlungs-Ziel P10 Kunden-Nummer P11 Mehrwert-Steuer P12 Anlagen-Verzeichnis";
            var cases = new (string Name, int W, int H, string[] Paras, bool Grow, CrAlignmentEnum Align)[]
            {
                ("GA", 7200, 240, new[] { Long("A", 30) }, true, CrAlignmentEnum.crAlignmentLeft),
                ("GE", 7200, 240, new[] { Long("E", 24) }, true, CrAlignmentEnum.crAlignmentLeft),
                ("AR", 7200, 240, new[] { Long("A", 30) }, false, CrAlignmentEnum.crAlignmentRight),
                ("GJ", 7200, 240, new[] { Long("J", 30) }, true, CrAlignmentEnum.crAlignmentRight),
                ("GI", 7200, 240, new[] { Long("I", 30) }, true, CrAlignmentEnum.crAlignmentHorizontalCenter),
                ("GG", 2000, 240, new[] { "Gx Straßenverkehrsordnungsbehördenleiterin G2 und G3 mehr" }, true, CrAlignmentEnum.crAlignmentLeft),
                ("GH", 2000, 240, new[] { "H1 Wartungs-Reparatur-Ersatzteil-Gutachten H2 und Fahrzeug-Kennzeichen-Halter H3" }, true, CrAlignmentEnum.crAlignmentLeft),
                ("GW", 2000, 240, new[] { "W1 kurz W2 Donaudampfschifffahrtsgesellschaftskapitän W3 kurz W4 Ende" }, true, CrAlignmentEnum.crAlignmentLeft),
                ("GP", 2500, 240, new[] { hyphens }, true, CrAlignmentEnum.crAlignmentLeft),
                ("GQ", 1700, 240, new[] { hyphens }, true, CrAlignmentEnum.crAlignmentLeft),
                ("GK", 3000, 240, new[] { "K1 CENTER-TRAIL        ", "K2 zweiter   " }, true, CrAlignmentEnum.crAlignmentHorizontalCenter),
                ("GR", 1500, 240, new[] { "R1 rechts R2 Umbruch R3 mit R4 Leerzeichen R5 am R6 Zeilenende" }, true, CrAlignmentEnum.crAlignmentRight),
            };
            for (int i = 0; i < cases.Length; i++)
            {
                var c = cases[i];
                Section s = i == 0 ? x.Detail(0) : AddDetail(x);
                Text(x, s, c.Name, 0, 0, c.W, c.H, c.Paras, grow: c.Grow, align: c.Align);
                Height(x, s, 400);
            }
        }));

        // t04: how many lines a fixed box shows: text objects and fields at 1.15 … 2.6 line heights (Arial 10: 11.4 pt).
        int[] heights = { 262, 296, 330, 364, 398, 524, 558, 592 };
        yield return C("t04_box_lines", () => Build("t04_box_lines", Rows(Long("R", 48)), x =>
        {
            for (int i = 0; i < heights.Length; i++)
            {
                Section s = i == 0 ? x.Detail(0) : AddDetail(x);
                Text(x, s, "T" + i, 0, 0, 5000, heights[i], new[] { Long("T" + i + "_", 30) });
                Field(x, s, "F" + i, "{T.txt}", 5500, 0, 5000, heights[i]);
                Height(x, s, 1000);
            }
        }));

        // t05: a one-line fixed box at 8 … 14 pt, Arial and Times, left and right: wrapped first line or the unwrapped text?
        yield return C("t05_one_line", () => Build("t05_one_line", Table(1), x =>
        {
            int i = 0;
            foreach (string font in new[] { "Arial", "Times New Roman" })
                foreach (int size in new[] { 8, 9, 10, 11, 12, 14 })
                    foreach (var align in new[] { CrAlignmentEnum.crAlignmentLeft, CrAlignmentEnum.crAlignmentRight })
                    {
                        Section s = i == 0 ? x.Detail(0) : AddDetail(x);
                        string name = (font[0] == 'A' ? "a" : "t") + size + (align == CrAlignmentEnum.crAlignmentLeft ? "L" : "R");
                        int h = (int)Math.Round(size * 20 * 1.2);
                        Text(x, s, name, 0, 0, 5000, h, new[] { Long(name + "_", 30) }, font: font, size: size, align: align);
                        Height(x, s, 500);
                        i++;
                    }
        }));

        // t06: the line count of a fixed box, scanned: box heights 1.0 … 1.5 and 2.0 … 3.0 line heights for Arial 10,
        // Arial 14 and Times 12 (GDI line heights at 600 dpi: 11.40, 16.08, 14.16 pt). Every section 36 pt, one object.
        yield return C("t06_line_scan", () => Build("t06_line_scan", Table(1), x =>
        {
            int i = 0;
            foreach (var (font, size, lh) in new[] { ("Arial", 10, 228.0), ("Arial", 14, 321.6), ("Times New Roman", 12, 283.2) })
                foreach (double f in Enumerable.Range(0, 11).Select(k => 1.0 + 0.05 * k).Concat(Enumerable.Range(0, 11).Select(k => 2.0 + 0.1 * k)))
                {
                    Section s = i == 0 ? x.Detail(0) : AddDetail(x);
                    int h = (int)Math.Round(lh * f);
                    Text(x, s, "S" + i, 0, 0, 5000, h, new[] { Long($"S{i:D2}.", 40) }, font: font, size: size);
                    Log.AppendLine($"t06\t{i}\t{font}\t{size}\t{h}\t{f:F2}");
                    Height(x, s, Math.Max(720, h + 100));
                    i++;
                }
        }));
    }

    static DataSet Table(int rows) => Rows(Enumerable.Range(1, rows).Select(i => $"R{i:D2}").ToArray());

    static DataSet Rows(params string[] texts)
    {
        var ds = new DataSet("WP6");
        var t = ds.Tables.Add("T");
        t.Columns.Add("id", typeof(int)); t.Columns.Add("g", typeof(string)); t.Columns.Add("txt", typeof(string));
        for (int i = 0; i < texts.Length; i++) t.Rows.Add(i + 1, "G1", texts[i]);
        return ds;
    }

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
        foreach (Section s in x.Def.DetailArea.Sections) SectionFlags(x, s, f => f.EnableKeepTogether = false);
        doc.SaveAs(path);
        doc.Close();

        var print = new ReportDocument();
        print.Load(path);
        print.SetDataSource(data);
        var ps = new PrinterSettings { PrinterName = "Microsoft Print to PDF", PrintToFile = true, PrintFileName = Path.ChangeExtension(Path.GetFullPath(path), ".pdf") };
        print.PrintToPrinter(ps, new PageSettings(ps), false);
        int pages = print.FormatEngine.GetLastPageNumber(new CrystalDecisions.Shared.ReportPageRequestContext());
        print.Close();
        Console.WriteLine($"{name}: {pages} pages");
        Log.AppendLine($"{name}\t{pages}");
    }

    static Section AddDetail(Ctx x)
    {
        var area = x.Def.DetailArea;
        var s = new Section { Kind = CrAreaSectionKindEnum.crAreaSectionKindDetail, Name = "D" + area.Sections.Count, Height = 400 };
        x.Rdc.ReportSectionController.Add(s, area, -1);
        return area.Sections[area.Sections.Count - 1];
    }

    static void Text(Ctx x, Section sec, string name, int left, int top, int width, int height, string[] paras,
        bool grow = false, string font = "Arial", int size = 10, CrAlignmentEnum align = CrAlignmentEnum.crAlignmentLeft)
    {
        var t = new TextObject { Name = name, Left = left, Top = top, Width = width, Height = height };
        var fc = new FontColor { Font = new RasFont { Name = font, Size = size } };
        t.FontColor = fc;
        foreach (var line in paras)
        {
            var p = new Paragraph { Alignment = align };
            p.ParagraphElements.Add(new ParagraphTextElement { Text = line, Kind = CrParagraphElementKindEnum.crParagraphElementKindText, FontColor = fc.Clone(true) });
            t.Paragraphs.Add(p);
        }
        t.Format.EnableCanGrow = grow;
        t.Format.EnableKeepTogether = false;
        x.Rdc.ReportObjectController.Add(t, sec, -1);
    }

    static void Field(Ctx x, Section sec, string name, string source, int left, int top, int width, int height,
        bool grow = false, string font = "Arial", int size = 10, CrAlignmentEnum align = CrAlignmentEnum.crAlignmentDefault)
    {
        var fo = new FieldObject
        {
            Name = name, DataSourceName = source, FieldValueType = CrFieldValueTypeEnum.crFieldValueTypeStringField,
            Left = left, Top = top, Width = width, Height = height,
            FontColor = new FontColor { Font = new RasFont { Name = font, Size = size } },
        };
        fo.Format.EnableCanGrow = grow;
        fo.Format.HorizontalAlignment = align;
        fo.Format.EnableKeepTogether = false;
        x.Rdc.ReportObjectController.Add(fo, sec, -1);
    }

    static void SectionFlags(Ctx x, Section s, Action<SectionFormat> set)
    {
        var f = (SectionFormat)s.Format.Clone(true);
        set?.Invoke(f);
        x.Rdc.ReportSectionController.SetProperty(s, CrReportSectionPropertyEnum.crReportSectionPropertyFormat, f);
    }

    static void Height(Ctx x, Section s, int height)
        => x.Rdc.ReportSectionController.SetProperty(s, CrReportSectionPropertyEnum.crReportSectionPropertyHeight, height);
}
