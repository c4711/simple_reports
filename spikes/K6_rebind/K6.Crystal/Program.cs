// Throw-away prototype for check K6: does Crystal's SetDataSource(DataSet) rebinding give the same output as the live
// database, for reports with joined tables and subreports? Report names and data stay local (corpus rules, spec §10).
// Usage: K6.Crystal <report.rpt> <outDir> <connectionString> [param=value ...]
//   writes <outDir>\live.pdf (live database) and <outDir>\dataset.pdf (all tables of main and subreports loaded
//   completely into DataSets and bound with SetDataSource), both through the print path (AD27).
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Drawing.Printing;
using System.Globalization;
using System.IO;
using System.Linq;
using CrystalDecisions.CrystalReports.Engine;

static class Program
{
    static int Main(string[] a)
    {
        string rpt = a[0], outDir = a[1], cs = a[2];
        var prms = a.Skip(3).Select(p => p.Split(new[] { '=' }, 2)).ToDictionary(p => p[0], p => p[1]);
        Directory.CreateDirectory(outDir);

        // 1. live
        var live = Load(rpt, prms);
        Describe(live, Path.Combine(outDir, "structure.txt"));
        Print(live, Path.Combine(outDir, "live.pdf"));
        live.Close();

        // 2. DataSet snapshot, bound with SetDataSource
        var doc = Load(rpt, prms);
        using (var con = new SqlConnection(cs))
        {
            con.Open();
            doc.SetDataSource(Snapshot(con, doc.Database.Tables, "main", outDir));
            foreach (ReportDocument sub in doc.Subreports)
                sub.SetDataSource(Snapshot(con, sub.Database.Tables, sub.Name, outDir));
        }
        SetParams(doc, prms);
        Print(doc, Path.Combine(outDir, "dataset.pdf"));
        doc.Close();
        Console.WriteLine("done");
        return 0;
    }

    static ReportDocument Load(string rpt, Dictionary<string, string> prms)
    {
        var d = new ReportDocument();
        d.Load(rpt);
        SetParams(d, prms);
        return d;
    }

    static void SetParams(ReportDocument d, Dictionary<string, string> prms)
    {
        foreach (var kv in prms)
        {
            object v = double.TryParse(kv.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && !kv.Value.Contains(" ") ? (object)n : kv.Value;
            d.SetParameterValue(kv.Key, v);
        }
    }

    static DataSet Snapshot(SqlConnection con, Tables tables, string label, string outDir)
    {
        var ds = new DataSet(label);
        using (var log = new StreamWriter(Path.Combine(outDir, "snapshot.txt"), append: true))
            foreach (Table t in tables)
            {
                string location = t.Location;          // physical table name; the DataTable is named like the report's table (alias)
                var dt = new DataTable(t.Name);
                using (var cmd = new SqlCommand("SELECT * FROM [" + location.Replace("]", "]]") + "]", con) { CommandTimeout = 300 })
                using (var r = cmd.ExecuteReader()) dt.Load(r);
                if (Environment.GetEnvironmentVariable("K6_MUTATE") == "1")   // control: mark every string value
                    foreach (DataColumn c in dt.Columns)
                        if (c.DataType == typeof(string)) { c.ReadOnly = false; c.MaxLength = -1; foreach (DataRow row in dt.Rows) if (row[c] is string sv && sv.Length > 0) row[c] = "#" + sv; }
                ds.Tables.Add(dt);
                log.WriteLine($"{label}\t{t.Name}\t{location}\t{dt.Rows.Count} rows\t{dt.Columns.Count} cols\t" +
                              string.Join(",", dt.Columns.Cast<DataColumn>().Where(c => c.DataType == typeof(DateTime)).Select(c => c.ColumnName)));
            }
        return ds;
    }

    static void Describe(ReportDocument d, string path)
    {
        using (var w = new StreamWriter(path))
        {
            w.WriteLine("main tables: " + string.Join(", ", d.Database.Tables.Cast<Table>().Select(t => t.Name + "=" + t.Location)));
            foreach (ReportDocument s in d.Subreports)
                w.WriteLine("subreport " + s.Name + ": " + string.Join(", ", s.Database.Tables.Cast<Table>().Select(t => t.Name + "=" + t.Location)));
        }
    }

    static void Print(ReportDocument d, string pdf)
    {
        var ps = new PrinterSettings { PrinterName = "Microsoft Print to PDF", PrintToFile = true, PrintFileName = Path.GetFullPath(pdf) };
        d.PrintToPrinter(ps, new PageSettings(ps), false);
        Console.WriteLine("printed " + pdf + "; pages (Crystal): " + d.FormatEngine.GetLastPageNumber(new CrystalDecisions.Shared.ReportPageRequestContext()));
        d.ExportToDisk(CrystalDecisions.Shared.ExportFormatType.PortableDocFormat, Path.ChangeExtension(pdf, ".export.pdf"));
    }
}
