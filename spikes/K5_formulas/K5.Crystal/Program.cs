// Throw-away prototype for check K5: can CrystalBridge generate a report with a DataSet and formula fields through
// in-process RAS, let Crystal evaluate the formulas, and export the results as text (for the conformance suite)?
// Usage: K5.Crystal <blank.rpt> <cases.tsv> <outDir>
//   cases.tsv: id <TAB> resultType (string|number|boolean|date|currency) <TAB> formula text
//   Every formula sees one record of table T: n1=7, n2=2, n3=-2.5, s1=NULL, s2="abc", d1=2026-01-31, c1=1234.5 (decimal)
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Text;
using CrystalDecisions.ReportAppServer.ClientDoc;
using CrystalDecisions.ReportAppServer.Controllers;
using CrystalDecisions.ReportAppServer.DataDefModel;
using CrystalDecisions.ReportAppServer.DataSetConversion;
using CrystalDecisions.ReportAppServer.ReportDefModel;
using CrystalDecisions.Shared;
using ReportDocument = CrystalDecisions.CrystalReports.Engine.ReportDocument;
using Section = CrystalDecisions.ReportAppServer.ReportDefModel.Section;
using FieldObject = CrystalDecisions.ReportAppServer.ReportDefModel.FieldObject;
using DataSet = System.Data.DataSet;
using RasFont = CrystalDecisions.ReportAppServer.ReportDefModel.Font;

static class Program
{
    static int Main(string[] a)
    {
        string blank = a[0], casesPath = a[1], outDir = a[2];
        Directory.CreateDirectory(outDir);
        var cases = File.ReadAllLines(casesPath, Encoding.UTF8).Where(l => l.Length > 0 && !l.StartsWith("#"))
                        .Select(l => l.Split('\t')).Select(c => (id: c[0], type: c[1], text: c[2])).ToList();

        var ds = new DataSet("K5");
        var t = ds.Tables.Add("T");
        t.Columns.Add("n1", typeof(double)); t.Columns.Add("n2", typeof(double)); t.Columns.Add("n3", typeof(double));
        t.Columns.Add("s1", typeof(string)); t.Columns.Add("s2", typeof(string));
        t.Columns.Add("d1", typeof(DateTime)); t.Columns.Add("c1", typeof(decimal));
        t.Rows.Add(7.0, 2.0, -2.5, DBNull.Value, "abc", new DateTime(2026, 1, 31), 1234.5m);

        var doc = new ReportDocument();
        doc.Load(blank);
        ISCDReportClientDocument rcd = doc.ReportClientDocument;
        rcd.DatabaseController.AddDataSource(DataSetConverter.Convert(ds));
        Console.WriteLine("tables after AddDataSource: " + string.Join(",", rcd.Database.Tables.Cast<ISCRTable>().Select(x => x.Name)));

        var rdc = rcd.ReportDefController;
        var detail = rcd.ReportDefinition.DetailArea.Sections[0];
        int top = 0;
        var errors = new List<string>();
        foreach (var c in cases)
        {
            var ff = new FormulaField
            {
                Name = c.id, Text = c.text, Syntax = CrFormulaSyntaxEnum.crFormulaSyntaxCrystal,
                Type = TypeOf(c.type)
            };
            try { rcd.DataDefController.FormulaFieldController.Add(ff); }
            catch (Exception ex) { errors.Add($"{c.id}: add formula failed: {ex.Message}"); continue; }
            var fo = new FieldObject
            {
                Name = "F_" + c.id, DataSourceName = "{@" + c.id + "}", FieldValueType = TypeOf(c.type),
                Left = 0, Top = top, Width = 9000, Height = 240,
                FontColor = new FontColor { Font = new RasFont { Name = "Arial", Size = 9 } }
            };
            try { rdc.ReportObjectController.Add(fo, detail, -1); }
            catch (Exception ex) { errors.Add($"{c.id}: add field failed: {ex.Message}"); continue; }
            top += 260;
        }
        rdc.ReportSectionController.SetProperty(detail, CrReportSectionPropertyEnum.crReportSectionPropertyHeight, top + 100);
        foreach (var e in errors) Console.WriteLine(e);

        doc.SaveAs(Path.Combine(outDir, "k5.rpt"));
        // export 1: CSV (one row per detail record, one column per field object)
        var csvOpts = new CharacterSeparatedValuesFormatOptions { SeparatorText = "\t", Delimiter = "", ExportMode = CsvExportMode.Standard };
        var eo = doc.ExportOptions;
        eo.ExportDestinationType = ExportDestinationType.DiskFile;
        eo.ExportFormatType = ExportFormatType.CharacterSeparatedValues;
        eo.DestinationOptions = new DiskFileDestinationOptions { DiskFileName = Path.Combine(outDir, "k5.csv") };
        eo.ExportFormatOptions = csvOpts;
        doc.Export();
        // export 2: plain text (formatted as on the page)
        doc.ExportToDisk(ExportFormatType.Text, Path.Combine(outDir, "k5.txt"));
        doc.Close();
        Console.WriteLine("exported");
        return 0;
    }

    static CrFieldValueTypeEnum TypeOf(string t) => t switch
    {
        "number" => CrFieldValueTypeEnum.crFieldValueTypeNumberField,
        "currency" => CrFieldValueTypeEnum.crFieldValueTypeCurrencyField,
        "boolean" => CrFieldValueTypeEnum.crFieldValueTypeBooleanField,
        "date" => CrFieldValueTypeEnum.crFieldValueTypeDateField,
        _ => CrFieldValueTypeEnum.crFieldValueTypeStringField,
    };
}
