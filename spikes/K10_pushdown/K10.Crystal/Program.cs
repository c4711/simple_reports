// Throw-away prototype for check K10: how does Crystal select rows from a SQL Server table, and what SQL does it send?
// The report reads table SrK10.dbo.T through ODBC (DSN-less, ODBC Driver 18, Windows authentication), as the hosts do.
// Usage: K10.Crystal <blank.rpt> <cases.tsv> <out.tsv> [caseInsensitive=0|1] [nullDefault=0|1] [dateTime=Keep|ToDate]
//   For every case two results:
//   - "formula": Crystal evaluates the selection as a formula on every row (in memory) -> ids where it is True
//   - "select":  the selection is the report's record selection -> ids Crystal returns, plus the SQL Crystal generated
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using CrystalDecisions.ReportAppServer.ClientDoc;
using CrystalDecisions.ReportAppServer.Controllers;
using CrystalDecisions.ReportAppServer.DataDefModel;
using CrystalDecisions.ReportAppServer.ReportDefModel;
using CrystalDecisions.Shared;
using ReportDocument = CrystalDecisions.CrystalReports.Engine.ReportDocument;
using FieldObject = CrystalDecisions.ReportAppServer.ReportDefModel.FieldObject;
using Table = CrystalDecisions.ReportAppServer.DataDefModel.Table;
using ConnectionInfo = CrystalDecisions.ReportAppServer.DataDefModel.ConnectionInfo;
using ReportOptions = CrystalDecisions.ReportAppServer.ReportDefModel.ReportOptions;

static class Program
{
    static string blank, workDir;
    static Dictionary<string, string> opts;
    static int n;

    static int Main(string[] a)
    {
        blank = a[0];
        if (a.Length >= 2 && a[1] == "distinct") return Distinct();
        var cases = File.ReadAllLines(a[1], Encoding.UTF8).Where(l => l.Length > 0 && !l.StartsWith("#"))
                        .Select(l => l.Split('\t')).Select(c => (id: c[0], formula: c[1], sql: c[2])).ToList();
        opts = a.Skip(3).Select(x => x.Split('=')).ToDictionary(x => x[0], x => x[1]);
        workDir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(a[2])), Path.GetFileNameWithoutExtension(a[2]) + ".work");
        Directory.CreateDirectory(workDir);
        using (var w = new StreamWriter(a[2], false, new UTF8Encoding(false)))
        {
            // 1. all cases as boolean formulas over all rows (evaluated by Crystal in memory)
            var matrix = Matrix(cases.Select(c => c.formula).ToList());
            for (int k = 0; k < cases.Count; k++) w.Write(cases[k].id + "\tformula\t" + matrix[k] + "\n");
            // 2. the planned translator's WHERE, run directly on SQL Server
            foreach (var c in cases) w.Write(c.id + "\tours\t" + Ours(c.sql) + "\n");
            // 3. each case as record selection
            foreach (var c in cases)
            {
                var (ids, sql) = Select(c.formula);
                w.Write(c.id + "\tselect\t" + ids + "\n");
                w.Write(c.id + "\tsql\t" + sql.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ") + "\n");
            }
        }
        return 0;
    }

    static string Ours(string template)
    {
        if (template == "-") return "-";
        bool ci = !opts.TryGetValue("caseInsensitive", out var v) || v == "1";
        bool nd = opts.TryGetValue("nullDefault", out v) && v == "1";
        string where = template.Replace("{CS}", ci ? "" : " COLLATE Latin1_General_CS_AS")
            .Replace("{s}", nd ? "ISNULL([s], N'')" : "[s]").Replace("{n}", nd ? "ISNULL([n], 0)" : "[n]")
            .Replace("{i}", nd ? "ISNULL([i], 0)" : "[i]").Replace("{c}", nd ? "ISNULL([c], 0)" : "[c]")
            .Replace("{b}", nd ? "ISNULL([b], 0)" : "[b]");
        try
        {
            using (var con = new System.Data.SqlClient.SqlConnection(@"Server=.\SQLEXPRESS;Database=SrK10;Integrated Security=true;TrustServerCertificate=true"))
            {
                con.Open();
                var cmd = new System.Data.SqlClient.SqlCommand("SELECT id FROM dbo.T WHERE " + where + " ORDER BY id", con);
                var ids = new List<string>();
                using (var r = cmd.ExecuteReader()) while (r.Read()) ids.Add(r.GetInt32(0).ToString());
                return string.Join(" ", ids);
            }
        }
        catch (Exception ex) { return "#ERR " + ex.Message.Replace("\r", " ").Replace("\n", " "); }
    }

    static string tableName = "T";

    // Does Crystal drop duplicate rows? Table D has the rows 1, 1, 2 and no key; the report shows only D.v.
    static int Distinct()
    {
        opts = new Dictionary<string, string>();
        workDir = System.IO.Path.GetTempPath();
        tableName = "D";
        var doc = NewReport(out var rcd);
        AddField(rcd, "F_v", "{D.v}", CrFieldValueTypeEnum.crFieldValueTypeInt32sField, 0, 400);
        string csv = Export(doc, "distinct");
        string sql;
        rcd.RowsetController.GetSQLStatement(new GroupPath(), out sql);
        Console.WriteLine("rows: " + string.Join(" ", File.ReadAllLines(csv).Where(l => l.Length > 0)));
        Console.WriteLine("sql: " + sql.Replace('\r', ' ').Replace('\n', ' '));
        doc.Close();
        return 0;
    }

    static ReportDocument NewReport(out ISCDReportClientDocument rcd)
    {
        var doc = new ReportDocument();
        doc.Load(blank);
        rcd = doc.ReportClientDocument;
        var ro = (ReportOptions)rcd.ReportOptions.Clone(true);   // K8: only a clone takes effect
        if (opts.TryGetValue("caseInsensitive", out var v)) ro.EnableUseCaseInsensitiveSQLData = v == "1";
        if (opts.TryGetValue("nullDefault", out v)) ro.ConvertNullFieldToDefault = v == "1";
        if (opts.TryGetValue("dateTime", out v))
            ro.ConvertDateTimeType = v == "ToDate" ? CrConvertDateTimeTypeEnum.crConvertDateTimeTypeToDate : CrConvertDateTimeTypeEnum.crConvertDateTimeTypeKeepDateTimeType;
        rcd.ModifyReportOptions(ro);

        var logon = new PropertyBag();
        logon["Connection String"] = @"DRIVER={ODBC Driver 18 for SQL Server};SERVER=.\SQLEXPRESS;Trusted_Connection=Yes;TrustServerCertificate=Yes;DATABASE=SrK10";
        logon["UseDSNProperties"] = false;
        var attrs = new PropertyBag();
        attrs["Database DLL"] = "crdb_odbc.dll";
        attrs["QE_DatabaseName"] = "SrK10";
        attrs["QE_DatabaseType"] = "ODBC (RDO)";
        attrs["QE_LogonProperties"] = logon;
        attrs["QE_ServerDescription"] = @".\SQLEXPRESS";
        attrs["QE_SQLDB"] = true;
        attrs["SSO Enabled"] = false;
        var ci = new ConnectionInfo { Attributes = attrs, Kind = CrConnectionInfoKindEnum.crConnectionInfoKindCRQE, UserName = "", Password = "" };
        var t = new Table { ConnectionInfo = ci, Name = tableName, Alias = tableName, QualifiedName = "SrK10.dbo." + tableName };
        rcd.DatabaseController.AddTable(t, null);
        return doc;
    }

    static void AddField(ISCDReportClientDocument rcd, string name, string source, CrFieldValueTypeEnum type, int left, int width)
    {
        var detail = rcd.ReportDefinition.DetailArea.Sections[0];
        rcd.ReportDefController.ReportObjectController.Add(new FieldObject
        {
            Name = name, DataSourceName = source, FieldValueType = type, Left = left, Top = 0, Width = width, Height = 200,
            FontColor = new FontColor { Font = new CrystalDecisions.ReportAppServer.ReportDefModel.Font { Name = "Arial", Size = 6 } }
        }, detail, -1);
    }

    // Returns, per formula, the ids where Crystal evaluates it to True ("#ERR ..." if it fails)
    static List<string> Matrix(List<string> formulas)
    {
        var doc = NewReport(out var rcd);
        AddField(rcd, "F_id", "{T.id}", CrFieldValueTypeEnum.crFieldValueTypeInt32sField, 0, 400);
        for (int k = 0; k < formulas.Count; k++)
        {
            // boolean as text: "1" true, "0" false, empty when the formula is null
            rcd.DataDefController.FormulaFieldController.Add(new FormulaField
            {
                Name = "c" + k, Text = "if (" + formulas[k] + ") then \"1\" else \"0\"",
                Syntax = CrFormulaSyntaxEnum.crFormulaSyntaxCrystal, Type = CrFieldValueTypeEnum.crFieldValueTypeStringField
            });
            AddField(rcd, "F_c" + k, "{@c" + k + "}", CrFieldValueTypeEnum.crFieldValueTypeStringField, 450 + k * 200, 180);
        }
        string csv = Export(doc, "matrix");
        doc.Close();
        var res = Enumerable.Range(0, formulas.Count).Select(_ => new List<string>()).ToList();
        foreach (var line in File.ReadAllLines(csv, Encoding.UTF8).Where(l => l.Length > 0))
        {
            var cells = line.Split('\t');
            for (int k = 0; k < formulas.Count; k++)
                res[k].Add(cells[0] + "=" + (cells[k + 1] == "" ? "null" : cells[k + 1]));
        }
        return res.Select(r => string.Join(" ", r)).ToList();
    }

    static (string ids, string sql) Select(string formula)
    {
        var doc = NewReport(out var rcd);
        AddField(rcd, "F_id", "{T.id}", CrFieldValueTypeEnum.crFieldValueTypeInt32sField, 0, 400);
        string sql = "";
        try
        {
            rcd.DataDefController.RecordFilterController.SetFormulaText(formula);
            string csv = Export(doc, "sel");
            var ids = File.ReadAllLines(csv, Encoding.UTF8).Where(l => l.Length > 0).Select(l => l.Split('\t')[0]).ToList();
            try { rcd.RowsetController.GetSQLStatement(new GroupPath(), out sql); } catch (Exception ex) { sql = "#ERR " + ex.Message; }
            return (string.Join(" ", ids.Select(x => x.Replace(".", "").Replace(",00", ""))), sql);
        }
        catch (Exception ex) { return ("#ERR " + ex.Message.Replace("\r", " ").Replace("\n", " "), sql); }
        finally { doc.Close(); }
    }

    static string Export(ReportDocument doc, string tag)
    {
        string csv = Path.Combine(workDir, tag + "_" + (n++) + ".csv");
        var eo = doc.ExportOptions;
        eo.ExportDestinationType = ExportDestinationType.DiskFile;
        eo.ExportFormatType = ExportFormatType.CharacterSeparatedValues;
        eo.DestinationOptions = new DiskFileDestinationOptions { DiskFileName = csv };
        eo.ExportFormatOptions = new CharacterSeparatedValuesFormatOptions { SeparatorText = "\t", Delimiter = "", ExportMode = CsvExportMode.Standard };
        doc.Export();
        return csv;
    }
}
