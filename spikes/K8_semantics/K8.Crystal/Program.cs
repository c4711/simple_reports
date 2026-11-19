// Throw-away prototype for check K8: evaluates the formula conformance cases with Crystal (in-process RAS, K5 mechanism)
// under a given set of report options and locale, and writes one result per case.
// Usage: K8.Crystal <blank.rpt> <cases.tsv> <out.tsv> [nullDefault=0|1] [otherNullDefault=0|1] [caseInsensitive=0|1]
//                   [dateTime=Keep|ToDate|ToString] [locale=de-DE|en-US]
//   cases.tsv: id <TAB> type <TAB> formula. type = number|currency|string|boolean|date|datetime, or field:<column>
//   (a database field placed directly, to see Crystal's default display format).
//   Result per case: the exported text, "#COMPILE: msg" when Crystal rejects the formula, "#RUNTIME: msg" when the
//   report fails while evaluating it (isolated by bisection).
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using CrystalDecisions.ReportAppServer.ClientDoc;
using CrystalDecisions.ReportAppServer.Controllers;
using CrystalDecisions.ReportAppServer.DataDefModel;
using CrystalDecisions.ReportAppServer.DataSetConversion;
using CrystalDecisions.ReportAppServer.ReportDefModel;
using CrystalDecisions.Shared;
using ReportDocument = CrystalDecisions.CrystalReports.Engine.ReportDocument;
using FieldObject = CrystalDecisions.ReportAppServer.ReportDefModel.FieldObject;
using RasFont = CrystalDecisions.ReportAppServer.ReportDefModel.Font;
using DataSet = System.Data.DataSet;

static class Program
{
    static string blank, workDir;
    static Dictionary<string, string> opts;

    static int Main(string[] a)
    {
        blank = a[0];
        var cases = File.ReadAllLines(a[1], Encoding.UTF8).Where(l => l.Length > 0 && !l.StartsWith("#"))
                        .Select(l => l.Split('\t')).Select(c => new Case { Id = c[0], Type = c[1], Text = c[2] }).ToList();
        opts = a.Skip(3).Select(x => x.Split('=')).ToDictionary(x => x[0], x => x[1]);
        // the document locale cannot be changed once a report is open; use the process culture instead
        if (opts.TryGetValue("locale", out var loc))
        {
            var ci = new System.Globalization.CultureInfo(loc);
            System.Threading.Thread.CurrentThread.CurrentCulture = ci;
            System.Threading.Thread.CurrentThread.CurrentUICulture = ci;
            System.Globalization.CultureInfo.DefaultThreadCurrentCulture = ci;
            System.Globalization.CultureInfo.DefaultThreadCurrentUICulture = ci;
        }
        workDir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(a[2])), Path.GetFileNameWithoutExtension(a[2]) + ".work");
        Directory.CreateDirectory(workDir);

        // chunks of 30 cases per generated report; a failing chunk is bisected down to the failing case
        var results = new Dictionary<string, string>();
        foreach (var chunk in cases.Select((c, i) => (c, i)).GroupBy(x => x.i / 30, x => x.c))
            Evaluate(chunk.ToList(), results);
        using (var w = new StreamWriter(a[2], false, new UTF8Encoding(false)))
            foreach (var c in cases) w.Write(c.Id + "\t" + Esc(results.TryGetValue(c.Id, out var r) ? r : "#MISSING") + "\n");
        Console.WriteLine($"{cases.Count} cases, {results.Values.Count(v => v.StartsWith("#COMPILE"))} compile errors, {results.Values.Count(v => v.StartsWith("#RUNTIME"))} runtime errors");
        return 0;
    }

    sealed class Case { public string Id, Type, Text; }

    static string Esc(string s) => s.Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\r", "\\r").Replace("\n", "\\n");

    static void Evaluate(List<Case> cases, Dictionary<string, string> results)
    {
        string err = Run(cases, results);
        if (err == null) return;
        if (cases.Count == 1) { results[cases[0].Id] = "#RUNTIME: " + err; return; }
        int h = cases.Count / 2;
        Evaluate(cases.Take(h).ToList(), results);
        Evaluate(cases.Skip(h).ToList(), results);
    }

    static DataSet Data()
    {
        var ds = new DataSet("K8");
        var t = ds.Tables.Add("T");
        void Col(string n, Type ty) => t.Columns.Add(n, ty);
        foreach (var n in new[] { "n1", "n2", "n3", "n4", "n5", "n6", "n7", "n8", "nz", "nn" }) Col(n, typeof(double));
        foreach (var n in new[] { "c1", "c2", "c3", "cn" }) Col(n, typeof(decimal));
        Col("i1", typeof(int)); Col("i2", typeof(short));
        foreach (var n in new[] { "s1", "s2", "s3", "s4", "s5", "s6", "s7", "s8", "s9" }) Col(n, typeof(string));
        foreach (var n in new[] { "d1", "d2", "dn" }) Col(n, typeof(DateTime));
        foreach (var n in new[] { "b1", "b2", "bn" }) Col(n, typeof(bool));
        t.Rows.Add(7.0, 2.0, -2.5, 1.005, 2.675, 0.125, -0.004, 1234567.891, 0.0, DBNull.Value,
                   1234.5m, -0.004m, 2.675m, DBNull.Value,
                   42, (short)-7,
                   DBNull.Value, "abc", "Straße", "Strasse", "  pad  ", "Müller", "", "\u00e9", "e\u0301",
                   new DateTime(2026, 1, 31), new DateTime(2026, 3, 1, 13, 5, 9), DBNull.Value,
                   true, false, DBNull.Value);
        return ds;
    }

    static string Run(List<Case> cases, Dictionary<string, string> results)
    {
        var ds = Data();
        var doc = new ReportDocument();
        try
        {
            doc.Load(blank);
            ISCDReportClientDocument rcd = doc.ReportClientDocument;
            ApplyOptions(rcd);
            rcd.DatabaseController.AddDataSource(DataSetConverter.Convert(ds));
            var rdc = rcd.ReportDefController;
            var detail = rcd.ReportDefinition.DetailArea.Sections[0];
            // sentinel column first: a row whose case results are all null would otherwise export as an empty line
            rcd.DataDefController.FormulaFieldController.Add(new FormulaField { Name = "zzSentinel", Text = "\"|\"", Syntax = CrFormulaSyntaxEnum.crFormulaSyntaxCrystal, Type = CrFieldValueTypeEnum.crFieldValueTypeStringField });
            rdc.ReportObjectController.Add(new FieldObject { Name = "F_zzSentinel", DataSourceName = "{@zzSentinel}", FieldValueType = CrFieldValueTypeEnum.crFieldValueTypeStringField, Left = 0, Top = 0, Width = 500, Height = 240 }, detail, -1);
            int top = 260;
            var placed = new List<Case>();
            foreach (var c in cases)
            {
                string source;
                CrFieldValueTypeEnum vt;
                if (c.Type.StartsWith("field:"))
                {
                    source = "{T." + c.Type.Substring(6) + "}";
                    var col = ds.Tables[0].Columns[c.Type.Substring(6)];
                    vt = col.DataType == typeof(string) ? CrFieldValueTypeEnum.crFieldValueTypeStringField
                       : col.DataType == typeof(DateTime) ? CrFieldValueTypeEnum.crFieldValueTypeDateTimeField
                       : col.DataType == typeof(bool) ? CrFieldValueTypeEnum.crFieldValueTypeBooleanField
                       : CrFieldValueTypeEnum.crFieldValueTypeNumberField;
                }
                else
                {
                    vt = TypeOf(c.Type);
                    var ff = new FormulaField { Name = c.Id, Text = c.Text, Syntax = CrFormulaSyntaxEnum.crFormulaSyntaxCrystal, Type = vt };
                    try { rcd.DataDefController.FormulaFieldController.Add(ff); }
                    catch (Exception ex) { results[c.Id] = "#COMPILE: " + Clean(ex.Message); continue; }
                    source = "{@" + c.Id + "}";
                }
                var fo = new FieldObject
                {
                    Name = "F_" + c.Id, DataSourceName = source, FieldValueType = vt,
                    Left = 0, Top = top, Width = 11000, Height = 240,
                    FontColor = new FontColor { Font = new RasFont { Name = "Arial", Size = 8 } }
                };
                // a DataSet decimal or integer column may not be a Crystal Number field: try the other numeric kinds
                var kinds = vt == CrFieldValueTypeEnum.crFieldValueTypeNumberField && c.Type.StartsWith("field:")
                    ? new[] { vt, CrFieldValueTypeEnum.crFieldValueTypeCurrencyField, CrFieldValueTypeEnum.crFieldValueTypeInt32sField, CrFieldValueTypeEnum.crFieldValueTypeInt16sField, CrFieldValueTypeEnum.crFieldValueTypeInt32uField }
                    : new[] { vt };
                string addErr = null;
                foreach (var k in kinds)
                {
                    fo.FieldValueType = k;
                    try { rdc.ReportObjectController.Add(fo, detail, -1); addErr = null; break; }
                    catch (Exception ex) { addErr = Clean(ex.Message); }
                }
                if (addErr != null) { results[c.Id] = "#COMPILE: field: " + addErr; continue; }
                placed.Add(c);
                top += 260;
            }
            if (placed.Count == 0) return null;
            rdc.ReportSectionController.SetProperty(detail, CrReportSectionPropertyEnum.crReportSectionPropertyHeight, top + 100);
            string csv = Path.Combine(workDir, placed[0].Id + "_" + placed.Count + ".csv");
            // save and reopen like a real report file, then bind the data with SetDataSource (as CrystalBridge render does);
            // report options changed on the open document did not take effect in the first runs
            string rpt = Path.ChangeExtension(csv, ".rpt");
            try
            {
                doc.SaveAs(rpt);   // Crystal evaluates the formulas here already, so runtime errors can surface here
                doc.Close();
                doc = new ReportDocument();
                doc.Load(rpt);
                doc.SetDataSource(ds);
            }
            catch (Exception ex) { return Clean(ex.Message); }
            var eo = doc.ExportOptions;
            eo.ExportDestinationType = ExportDestinationType.DiskFile;
            eo.ExportFormatType = ExportFormatType.CharacterSeparatedValues;
            eo.DestinationOptions = new DiskFileDestinationOptions { DiskFileName = csv };
            eo.ExportFormatOptions = new CharacterSeparatedValuesFormatOptions { SeparatorText = "\t", Delimiter = "", ExportMode = CsvExportMode.Standard };
            try { doc.Export(); }
            catch (Exception ex) { return Clean(ex.Message); }
            var lines = File.ReadAllLines(csv, Encoding.UTF8).Where(l => l.Length > 0).ToList();
            var cells = lines.Count > 0 ? lines[0].Split('\t') : new string[0];
            if (lines.Count != 1 || cells.Length != placed.Count + 1 || cells[0] != "|")
                foreach (var c in placed) results[c.Id] = $"#EXPORT: {lines.Count} lines, {cells.Length} cells for {placed.Count} cases";
            else
                for (int i = 0; i < placed.Count; i++) results[placed[i].Id] = cells[i + 1];
            return null;
        }
        finally { try { doc.Close(); doc.Dispose(); } catch { } }
    }

    // keep only Crystal's message, without the temp file name and the formula text
    static string Clean(string s)
    {
        s = s.Replace("\r", " ").Replace("\n", " ").Trim();
        var m = System.Text.RegularExpressions.Regex.Match(s, @"^.*?(?:Fehler in Formel|Error in formula) [^:]+:\s+'.*'\s+(.*?)\s*Details:.*$");
        return m.Success ? m.Groups[1].Value : s;
    }

    static bool optionsPrinted;

    static void ApplyOptions(ISCDReportClientDocument rcd)
    {
        var ro = (CrystalDecisions.ReportAppServer.ReportDefModel.ReportOptions)rcd.ReportOptions.Clone(true);
        if (opts.TryGetValue("nullDefault", out var v)) ro.ConvertNullFieldToDefault = v == "1";
        if (opts.TryGetValue("otherNullDefault", out v)) ro.ConvertOtherNullsToDefault = v == "1";
        if (opts.TryGetValue("caseInsensitive", out v)) ro.EnableUseCaseInsensitiveSQLData = v == "1";
        if (opts.TryGetValue("dateTime", out v))
            ro.ConvertDateTimeType = v == "ToDate" ? CrConvertDateTimeTypeEnum.crConvertDateTimeTypeToDate
                                   : v == "ToString" ? CrConvertDateTimeTypeEnum.crConvertDateTimeTypeToString
                                   : CrConvertDateTimeTypeEnum.crConvertDateTimeTypeKeepDateTimeType;
        rcd.ModifyReportOptions(ro);
        var now = rcd.ReportOptions;
        if (optionsPrinted) return;
        optionsPrinted = true;
        Console.Error.WriteLine($"options: nullDefault={now.ConvertNullFieldToDefault} otherNullDefault={now.ConvertOtherNullsToDefault} " +
                                $"caseInsensitive={now.EnableUseCaseInsensitiveSQLData} dateTime={now.ConvertDateTimeType} locale={rcd.LocaleID}");
    }

    static CrFieldValueTypeEnum TypeOf(string t) => t switch
    {
        "number" => CrFieldValueTypeEnum.crFieldValueTypeNumberField,
        "currency" => CrFieldValueTypeEnum.crFieldValueTypeCurrencyField,
        "boolean" => CrFieldValueTypeEnum.crFieldValueTypeBooleanField,
        "date" => CrFieldValueTypeEnum.crFieldValueTypeDateField,
        "datetime" => CrFieldValueTypeEnum.crFieldValueTypeDateTimeField,
        _ => CrFieldValueTypeEnum.crFieldValueTypeStringField,
    };
}
