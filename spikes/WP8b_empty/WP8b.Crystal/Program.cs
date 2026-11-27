// Throw-away generator of the WP8 follow-up cases on summaries over no rows (T-CLI-05 task 02, finding 1): what do
// Count and Sum give in the report header and footer of a report, and of a subreport instance, that has no rows?
// SimpleReports gives null; with rows whose values are all null, Crystal gives Count 0 (WP3 case m05) and Sum null (q69).
// Built like spikes/WP8_layout (in-process RAS from SAP's blank item template, a DataSet as data, printed through
// Crystal's print path to "Microsoft Print to PDF", AD27), plus a text export of the same report for reading the values.
// Usage: WP8b.Crystal <blank.rpt> <outDir> [case ...]
//
// Each value is printed as a marker, so that the output tells 0 from null from "section not printed":
//   CNT[<Count>] / SUM[<Sum>]  – a string formula; it is null as a whole, and prints nothing, when the summary is null
//   ISNULL-CNT / NOTNULL-CNT   – from IsNull over a formula field that holds the summary (IsNull takes a field)
//   EQ0-PRINTED / GT0-PRINTED  – sections suppressed by Count(...) = 0 and Count(...) > 0: a null condition prints both
//   RH-PRINTED / RF-PRINTED    – the section itself printed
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
using CrystalDecisions.Shared;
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
        public string Table;
        public Dictionary<string, DataSet> SubData = new Dictionary<string, DataSet>();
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

    static IEnumerable<KeyValuePair<string, Action>> Cases()
    {
        KeyValuePair<string, Action> C(string name, Action action) => new KeyValuePair<string, Action>(name, action);

        // e01: the main report has no rows at all.
        yield return C("e01_main_no_rows", () => Build("e01_main_no_rows", Data("T", 0), x => Markers(x, "T", "")));

        // e02: the main report's rows are all removed by the record selection.
        yield return C("e02_main_selected_away", () => Build("e02_main_selected_away", Data("T", 3), x =>
        {
            Markers(x, "T", "");
            x.Rcd.DataDefController.RecordFilterController.SetFormulaText("{T.id} < 0");
        }));

        // e03: rows whose value is null (comparison: Count 0 as in WP3 case m05, Sum null as in q69).
        yield return C("e03_main_null_values", () => Build("e03_main_null_values", Data("T", 2, nullValues: true), x => Markers(x, "T", "")));

        // e04: a subreport (in the main report's details, 2 rows) whose table has no rows.
        yield return C("e04_sub_no_rows", () => WithSub("e04_sub_no_rows", Data("S", 0), null));

        // e05: a subreport whose rows are all removed by its record selection.
        yield return C("e05_sub_selected_away", () => WithSub("e05_sub_selected_away", Data("S", 3), "{S.id} < 0"));

        // e06: a subreport with rows (comparison: the markers with values).
        yield return C("e06_sub_with_rows", () => WithSub("e06_sub_with_rows", Data("S", 3), null));
    }

    static void WithSub(string name, DataSet subData, string selection)
    {
        string subPath = Path.Combine(_out, name + "_sub.rpt");
        BuildSub(subPath, subData, x =>
        {
            Markers(x, "S", "SUB-");
            if (selection != null) x.Rcd.DataDefController.RecordFilterController.SetFormulaText(selection);
        });
        Build(name, Data("T", 2), x =>
        {
            var d = x.Def.DetailArea.Sections[0];
            Field(x, d, "D", "\"DETAIL \" & ToText({T.id}, \"0\")", 0, 0, 3000, 240);
            Subreport(x, d, "Sub1", subPath, 0, 300, 6000, 300);
            Height(x, d, 700);
            x.SubData["Sub1"] = subData;
        });
    }

    // ------------------------------------------------------------------ the markers

    /// <summary>
    /// Report header: RH-PRINTED, CNT[…], SUM[…], ISNULL-/NOTNULL-CNT and -SUM; report footer the same; two more report
    /// header sections suppressed by Count = 0 and Count > 0. Details print "ROW n" so that a row shows.
    /// </summary>
    static void Markers(Ctx x, string table, string prefix)
    {
        string id = "{" + table + ".id}", n = "{" + table + ".n}";
        Formula(x, "cnt", "Count(" + id + ")", CrFieldValueTypeEnum.crFieldValueTypeNumberField);
        Formula(x, "sum", "Sum(" + n + ")", CrFieldValueTypeEnum.crFieldValueTypeNumberField);
        foreach (var (area, tag) in new[] { (x.Def.ReportHeaderArea, "RH"), (x.Def.ReportFooterArea, "RF") })
        {
            var s = area.Sections[0];
            Text(x, s, tag + "P", 0, 0, 2400, 240, prefix + tag + "-PRINTED");
            Field(x, s, tag + "C", "\"" + prefix + tag + "-CNT[\" & ToText(Count(" + id + "), \"0\") & \"]\"", 2500, 0, 2400, 240);
            Field(x, s, tag + "S", "\"" + prefix + tag + "-SUM[\" & ToText(Sum(" + n + "), \"0.00\") & \"]\"", 5000, 0, 2400, 240);
            Field(x, s, tag + "IC", "if IsNull({@cnt}) then \"" + prefix + tag + "-ISNULL-CNT\" else \"" + prefix + tag + "-NOTNULL-CNT\"", 0, 260, 2400, 240);
            Field(x, s, tag + "IS", "if IsNull({@sum}) then \"" + prefix + tag + "-ISNULL-SUM\" else \"" + prefix + tag + "-NOTNULL-SUM\"", 2500, 260, 2400, 240);
            Height(x, s, 560);
        }
        var eq = AddSection(x, x.Def.ReportHeaderArea, CrAreaSectionKindEnum.crAreaSectionKindReportHeader);
        Text(x, eq, "EQ", 0, 0, 3000, 240, prefix + "EQ0-PRINTED");
        Height(x, eq, 300);
        SectionFlags(x, eq, null, (F.crSectionAreaConditionFormulaTypeEnableSuppress, "Count(" + id + ") = 0"));
        var gt = AddSection(x, x.Def.ReportHeaderArea, CrAreaSectionKindEnum.crAreaSectionKindReportHeader);
        Text(x, gt, "GT", 0, 0, 3000, 240, prefix + "GT0-PRINTED");
        Height(x, gt, 300);
        SectionFlags(x, gt, null, (F.crSectionAreaConditionFormulaTypeEnableSuppress, "Count(" + id + ") > 0"));
        var d = x.Def.DetailArea.Sections[0];
        if (prefix.Length > 0)
        {
            Field(x, d, "R", "\"" + prefix + "ROW \" & ToText(" + id + ", \"0\")", 0, 0, 3000, 240);
            Height(x, d, 300);
        }
    }

    // ------------------------------------------------------------------ data

    /// <summary>A table (id int, n double) with ids 1..rows and n = id × 1.5, or null.</summary>
    static DataSet Data(string table, int rows, bool nullValues = false)
    {
        var ds = new DataSet("WP8b");
        var t = ds.Tables.Add(table);
        t.Columns.Add("id", typeof(int));
        t.Columns.Add("n", typeof(double));
        for (int i = 1; i <= rows; i++) t.Rows.Add(i, nullValues ? (object)DBNull.Value : i * 1.5);
        return ds;
    }

    // ------------------------------------------------------------------ building (as spikes/WP8_layout)

    static void Build(string name, DataSet data, Action<Ctx> fill)
    {
        string path = Path.Combine(_out, name + ".rpt");
        var doc = new ReportDocument();
        doc.Load(_blank);
        var x = new Ctx { Doc = doc, Rcd = doc.ReportClientDocument, Rdc = doc.ReportClientDocument.ReportDefController };
        x.Rcd.DatabaseController.AddDataSource(DataSetConverter.Convert(data));
        fill(x);
        doc.SaveAs(path);
        doc.Close();

        var print = new ReportDocument();
        print.Load(path);
        print.SetDataSource(data);
        foreach (var sub in x.SubData) print.Subreports[sub.Key].SetDataSource(sub.Value);
        var ps = new PrinterSettings { PrinterName = "Microsoft Print to PDF", PrintToFile = true, PrintFileName = Path.ChangeExtension(Path.GetFullPath(path), ".pdf") };
        print.PrintToPrinter(ps, new PageSettings(ps), false);
        // The values once more as text (the PDF is the reference; the text export is easier to read).
        print.ExportToDisk(ExportFormatType.Text, Path.ChangeExtension(Path.GetFullPath(path), ".txt"));
        int pages = print.FormatEngine.GetLastPageNumber(new ReportPageRequestContext());
        print.Close();
        Console.WriteLine($"{name}: {pages} pages");
        Log.AppendLine($"{name}\t{pages}");
    }

    static void BuildSub(string path, DataSet data, Action<Ctx> fill)
    {
        var doc = new ReportDocument();
        doc.Load(_blank);
        var x = new Ctx { Doc = doc, Rcd = doc.ReportClientDocument, Rdc = doc.ReportClientDocument.ReportDefController };
        x.Rcd.DatabaseController.AddDataSource(DataSetConverter.Convert(data));
        fill(x);
        doc.SaveAs(path);
        doc.Close();
    }

    static Section AddSection(Ctx x, ISCRArea area, CrAreaSectionKindEnum kind)
    {
        var s = new Section { Kind = kind, Name = "S" + area.Sections.Count + area.Name, Height = 300 };
        x.Rdc.ReportSectionController.Add(s, area, -1);
        return area.Sections[area.Sections.Count - 1];
    }

    static void Text(Ctx x, Section sec, string name, int left, int top, int width, int height, string text)
    {
        var t = new TextObject { Name = name, Left = left, Top = top, Width = width, Height = height };
        var fc = new FontColor { Font = new RasFont { Name = "Arial", Size = 8 } };
        t.FontColor = fc;
        var p = new Paragraph { Alignment = CrAlignmentEnum.crAlignmentLeft };
        p.ParagraphElements.Add(new ParagraphTextElement { Text = text, Kind = CrParagraphElementKindEnum.crParagraphElementKindText, FontColor = fc.Clone(true) });
        t.Paragraphs.Add(p);
        x.Rdc.ReportObjectController.Add(t, sec, -1);
    }

    static void Formula(Ctx x, string name, string text, CrFieldValueTypeEnum type = CrFieldValueTypeEnum.crFieldValueTypeStringField)
    {
        var ff = new FormulaField { Name = name, Text = text, Syntax = CrFormulaSyntaxEnum.crFormulaSyntaxCrystal, Type = type };
        x.Rcd.DataDefController.FormulaFieldController.Add(ff);
    }

    static int _formulas;

    /// <summary>A field object over a new string formula.</summary>
    static void Field(Ctx x, Section sec, string name, string source, int left, int top, int width, int height)
    {
        string f = "f" + (++_formulas).ToString("D3");
        Formula(x, f, source);
        var fo = new FieldObject
        {
            Name = name, DataSourceName = "{@" + f + "}", FieldValueType = CrFieldValueTypeEnum.crFieldValueTypeStringField,
            Left = left, Top = top, Width = width, Height = height,
            FontColor = new FontColor { Font = new RasFont { Name = "Arial", Size = 8 } },
        };
        x.Rdc.ReportObjectController.Add(fo, sec, -1);
    }

    static void Subreport(Ctx x, Section s, string name, string path, int left, int top, int width, int height)
    {
        x.Rcd.SubreportController.ImportSubreport(name, path, s);
        ISCRReportObject so = null;
        foreach (ISCRReportObject o in s.ReportObjects)
            if (o.Kind == CrReportObjectKindEnum.crReportObjectKindSubreport) so = o;
        var copy = (ISCRReportObject)so.Clone(true);
        copy.Left = left; copy.Top = top; copy.Width = width; copy.Height = height;
        copy.Format.EnableKeepTogether = false;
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
