// Throw-away driver for S3 (implementation_plan.md §3): renders host reports twice, with the same data and selection:
//   crystal  the .rpt through Crystal's print path to "Microsoft Print to PDF" (AD27), live against the local database
//   ours     the extracted report.xml through SimpleReports (ReportConnection to the same database)
// Report names, data and output stay in local/ (spec §10).
// Usage: S3.Parity <reports.tsv> <rpt dir> <extract dir> <out dir> <server> <database> [crystal|ours|both] [alias ...]
//   reports.tsv: alias <TAB> report name <TAB> record selection (Crystal syntax, may be empty)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing.Printing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using CrystalDecisions.CrystalReports.Engine;
using SimpleReports;
using SimpleReports.Data.SqlServer;
using SimpleReports.Diagnostics;

static class Program
{
    static int Main(string[] a)
    {
        string tsv = a[0], rptDir = a[1], extractDir = a[2], outDir = a[3], server = a[4], database = a[5];
        string mode = a.Length > 6 ? a[6] : "both";
        var only = new HashSet<string>(a.Skip(7), StringComparer.OrdinalIgnoreCase);
        var now = DateTime.Now;
        int failures = 0;

        foreach (string line in File.ReadAllLines(tsv, Encoding.UTF8))
        {
            if (line.Trim().Length == 0 || line.StartsWith("#")) continue;
            string[] c = line.Split('\t');
            string alias = c[0], name = c[1], selection = c.Length > 2 ? c[2].Trim() : "";
            if (only.Count > 0 && !only.Contains(alias)) continue;
            string dir = Path.Combine(outDir, alias);
            Directory.CreateDirectory(dir);

            if (mode == "crystal" || mode == "both")
            {
                var sw = Stopwatch.StartNew();
                var doc = new ReportDocument();
                doc.Load(Path.Combine(rptDir, name + ".rpt"));
                if (selection.Length > 0) doc.RecordSelectionFormula = selection;
                var ps = new PrinterSettings { PrinterName = "Microsoft Print to PDF", PrintToFile = true, PrintFileName = Path.GetFullPath(Path.Combine(dir, "crystal.pdf")) };
                doc.PrintToPrinter(ps, new PageSettings(ps), false);
                int pages = doc.FormatEngine.GetLastPageNumber(new CrystalDecisions.Shared.ReportPageRequestContext());
                doc.Close();
                Console.WriteLine($"{alias} crystal: {pages} pages, {sw.Elapsed.TotalSeconds:F1} s");
            }

            if (mode == "ours" || mode == "both")
            {
                var sw = Stopwatch.StartNew();
                var log = new StringBuilder();
                try
                {
                    var engine = new ReportEngine(ReportConnection.SqlServer(server, database));
                    Report report = engine.Load(Path.Combine(extractDir, name + ".report.xml"));
                    report.Culture = CultureInfo.GetCultureInfo("de-DE");
                    report.Now = now;
                    report.RecordSelection = selection.Length > 0 ? selection : null;
                    File.WriteAllText(Path.Combine(dir, "ours.json"), report.DumpLayout(), new UTF8Encoding(false));
                    report.RenderPdf(Path.Combine(dir, "ours.pdf"));
                    foreach (Diagnostic d in report.Diagnostics) log.AppendLine(d.ToString());
                    Console.WriteLine($"{alias} ours: {report.RowCount} rows, {sw.Elapsed.TotalSeconds:F1} s, {report.Diagnostics.Length} diagnostics");
                }
                catch (ReportException ex)
                {
                    failures++;
                    foreach (Diagnostic d in ex.Diagnostics) log.AppendLine(d.ToString());
                    Console.WriteLine($"{alias} ours: FAILED, {ex.Diagnostics.Count} diagnostics, first: {ex.Message}");
                }
                File.WriteAllText(Path.Combine(dir, "diagnostics.txt"), log.ToString(), new UTF8Encoding(false));
            }
        }
        return failures == 0 ? 0 : 1;
    }
}
