using System;
using System.Collections.Generic;
using System.Drawing.Printing;
using System.Globalization;
using System.IO;
using System.Linq;
using CrystalDecisions.CrystalReports.Engine;
using CrystalDecisions.Shared;
using DataSet = System.Data.DataSet;
using ReportDocument = CrystalDecisions.CrystalReports.Engine.ReportDocument;

namespace SimpleReports.CrystalBridge
{
    /// <summary>Loading a Crystal report, its data and parameters, and printing it (AD27, AD36).</summary>
    internal static class CrystalReport
    {
        public const string PdfPrinter = "Microsoft Print to PDF";

        /// <summary>
        /// Redirects every table of the report and its subreports to a database, as the hosts do on their test systems (H3).
        /// Tables in Access files have no such database; they are an error, because the output would mix two sources.
        /// </summary>
        public static void Redirect(ReportDocument doc, string? server, string database, bool test = true)
        {
            Redirect(doc.Database.Tables, server, database, test);
            foreach (ReportDocument sub in doc.Subreports) Redirect(sub.Database.Tables, server, database, test);
        }

        private static void Redirect(Tables tables, string? server, string database, bool test)
        {
            foreach (Table table in tables)
            {
                TableLogOnInfo logon = table.LogOnInfo;
                string source = logon.ConnectionInfo.ServerName ?? "";
                if (source.EndsWith(".accdb", StringComparison.OrdinalIgnoreCase) || source.EndsWith(".mdb", StringComparison.OrdinalIgnoreCase))
                    throw new BridgeException("Table " + table.Name + " reads an Access file; it cannot be redirected to a SQL Server database.");
                if (server != null) logon.ConnectionInfo.ServerName = server;
                logon.ConnectionInfo.DatabaseName = database;
                logon.ConnectionInfo.IntegratedSecurity = true;
                table.ApplyLogOnInfo(logon);
                // LogOnInfo still shows the old database afterwards; the connection test uses the new one
                if (test && !table.TestConnectivity()) throw new BridgeException("Table " + table.Name + " cannot be reached in the database " + database + ".");
            }
        }

        /// <summary>The hosts' table swap (H6): the table named <paramref name="from"/> reads <paramref name="to"/> instead.</summary>
        public static void ReplaceTable(ReportDocument doc, string from, string to)
        {
            int changed = 0;
            foreach (Tables tables in new[] { doc.Database.Tables }.Concat(doc.Subreports.Cast<ReportDocument>().Select(s => s.Database.Tables)))
                foreach (Table table in tables)
                {
                    string location = table.Location;
                    int dot = location.LastIndexOf('.');
                    if (!string.Equals(location.Substring(dot + 1), from, StringComparison.OrdinalIgnoreCase)) continue;
                    table.Location = location.Substring(0, dot + 1) + to;
                    changed++;
                }
            if (changed == 0) throw new BridgeException("The report has no table " + from + ".");
        }

        /// <summary>Binds one DataSet per report: "main" and the subreport names; DataTables are named like the table aliases (K6).</summary>
        public static void Bind(ReportDocument doc, IDictionary<string, DataSet> data)
        {
            if (doc.Database.Tables.Count > 0) Bind(doc, Data(data, TableSnapshot.Main));
            foreach (ReportDocument sub in doc.Subreports)
                if (sub.Database.Tables.Count > 0) Bind(sub, Data(data, sub.Name));
        }

        /// <summary>
        /// Table by table: SetDataSource of a whole DataSet looks tables up by their name in the database, so a table with
        /// another alias stays on its old data source.
        /// </summary>
        public static void Bind(ReportDocument doc, DataSet data)
        {
            foreach (Table table in doc.Database.Tables)
                table.SetDataSource(data.Tables[table.Name] ?? throw new BridgeException("No data for table " + table.Name + "."));
        }

        private static DataSet Data(IDictionary<string, DataSet> data, string part) =>
            data.TryGetValue(part, out DataSet set) ? set : throw new BridgeException("The snapshot has no data for " + (part == TableSnapshot.Main ? "the main report" : "subreport " + part) + ".");

        /// <summary>Sets report parameters given as text: numbers and dates in invariant notation.</summary>
        public static void SetParameters(ReportDocument doc, IEnumerable<KeyValuePair<string, string>> values)
        {
            foreach (KeyValuePair<string, string> p in values)
            {
                ParameterFieldDefinition? field = doc.DataDefinition.ParameterFields.Cast<ParameterFieldDefinition>()
                    .FirstOrDefault(f => f.ReportName.Length == 0 && string.Equals(f.Name, p.Key, StringComparison.OrdinalIgnoreCase));
                if (field == null) throw new BridgeException("The report has no parameter '" + p.Key + "'.");
                doc.SetParameterValue(field.Name, Value(field.ValueType, p.Key, p.Value));
            }
        }

        private static object Value(FieldValueType type, string name, string text)
        {
            try
            {
                switch (type)
                {
                    case FieldValueType.DateField:
                    case FieldValueType.DateTimeField: return DateTime.Parse(text, CultureInfo.InvariantCulture);
                    case FieldValueType.BooleanField: return bool.Parse(text);
                    case FieldValueType.StringField:
                    case FieldValueType.PersistentMemoField:
                    case FieldValueType.TransientMemoField: return text;
                    default: return double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
                }
            }
            catch (FormatException)
            {
                throw new BridgeException("Parameter " + name + ": '" + text + "' is not a valid " + type + ".");
            }
        }

        /// <summary>A value for every parameter that is not a subreport link, so that Crystal does not ask for it.</summary>
        public static void SetDummyParameters(ReportDocument doc)
        {
            foreach (ParameterFieldDefinition p in doc.DataDefinition.ParameterFields)
            {
                if (p.ReportName.Length > 0 || p.IsLinked()) continue;
                doc.SetParameterValue(p.Name, DummyValue(p.ValueType));
            }
        }

        /// <summary>A value for every parameter of the subreports, also the link parameters, to ask for their SQL outside a run.</summary>
        public static void SetDummyLinkParameters(ReportDocument doc)
        {
            foreach (ParameterFieldDefinition p in doc.DataDefinition.ParameterFields)
                if (p.ReportName.Length > 0) doc.SetParameterValue(p.Name, DummyValue(p.ValueType), p.ReportName);
        }

        private static object DummyValue(FieldValueType type)
        {
            switch (type)
            {
                case FieldValueType.DateField:
                case FieldValueType.DateTimeField: return new DateTime(2000, 1, 1);
                case FieldValueType.TimeField: return new TimeSpan(8, 0, 0);
                case FieldValueType.StringField:
                case FieldValueType.PersistentMemoField:
                case FieldValueType.TransientMemoField: return "1";
                case FieldValueType.BooleanField: return true;
                default: return 1.0;
            }
        }

        /// <summary>
        /// Prints through Crystal's print path to the fixed 600 dpi PDF printer (AD27). Crystal's PDF export is no reference:
        /// it draws fonts smaller than their nominal size (K2). Returns the page count; 0 when Crystal printed nothing.
        /// </summary>
        public static int Print(ReportDocument doc, string pdf)
        {
            string target = Path.GetFullPath(pdf);
            if (!PrinterSettings.InstalledPrinters.Cast<string>().Contains(PdfPrinter)) throw new BridgeException("The printer '" + PdfPrinter + "' is not installed.");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (File.Exists(target)) File.Delete(target);
            var settings = new PrinterSettings { PrinterName = PdfPrinter, PrintToFile = true, PrintFileName = target };
            doc.PrintToPrinter(settings, new PageSettings(settings), false);
            int pages = doc.FormatEngine.GetLastPageNumber(new ReportPageRequestContext());
            // the spooler writes the file after the call; a report that prints nothing (no records) leaves none
            for (int i = 0; i < 50 && !IsWritten(target); i++) System.Threading.Thread.Sleep(200);
            return IsWritten(target) ? pages : 0;
        }

        /// <summary>
        /// AD46: prints the report without records (selection 1 = 2, made-up parameter values) from the database and tells
        /// whether Crystal printed anything; null when the run failed. The file goes to the temporary folder.
        /// </summary>
        public static bool? PrintsWithoutRecords(string rpt, string? server, string database)
        {
            string pdf = Path.Combine(Path.GetTempPath(), "crystalbridge_" + Guid.NewGuid().ToString("N") + ".pdf");
            var doc = new ReportDocument();
            try
            {
                doc.Load(Path.GetFullPath(rpt), OpenReportMethod.OpenReportByTempCopy);
                Redirect(doc, server, database);
                doc.RecordSelectionFormula = "1 = 2";
                SetDummyParameters(doc);
                return Print(doc, pdf) > 0;
            }
            catch (Exception ex) when (ex is BridgeException || ex.GetType().Namespace?.StartsWith("CrystalDecisions", StringComparison.Ordinal) == true
                                       || ex is System.Runtime.InteropServices.COMException)
            {
                Console.Error.WriteLine("  no run without records: " + OneLine(ex.Message));
                return null;
            }
            finally
            {
                CrystalDump.Close(doc);
                if (File.Exists(pdf)) File.Delete(pdf);
            }
        }

        /// <summary>A message on one line; the runtime adds the name of its temporary copy and a blank line.</summary>
        public static string OneLine(string message) => string.Join(" ", message.Split(new[] { (char)13, (char)10 }, StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()));

        private static bool IsWritten(string file)
        {
            try
            {
                using (FileStream stream = File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None)) return stream.Length > 0;
            }
            catch (IOException)
            {
                return false;
            }
        }

        public static string FirstLine(string message) => message.Replace('\r', '\n').Split('\n')[0].Trim();
    }

    /// <summary>An error the user can act on; shown without a stack trace (exit code 1).</summary>
    internal sealed class BridgeException : Exception
    {
        public BridgeException(string message) : base(message)
        {
        }
    }
}
