using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml.Linq;
using CrystalDecisions.ReportAppServer.ClientDoc;
using CrystalDecisions.ReportAppServer.DataDefModel;
using CrystalDecisions.ReportAppServer.XmlSerialize;
using CrystalDecisions.Shared;
using ReportDocument = CrystalDecisions.CrystalReports.Engine.ReportDocument;

namespace SimpleReports.CrystalBridge
{
    /// <summary>Writes the RAS object model of a report and its subreports as Crystal's own XML (check K7).</summary>
    internal static class CrystalDump
    {
        /// <summary>The files of <see cref="ReportDump.Load"/> in <paramref name="folder"/>.</summary>
        /// <param name="sql">Also ask Crystal for the SQL it generates (connects to the report's data source).</param>
        public static void Write(string rpt, string folder, bool sql)
        {
            Directory.CreateDirectory(folder);
            foreach (string old in Directory.GetFiles(folder)) File.Delete(old);
            var serializer = new XmlSerializerClass();
            void Save(string name, object node) =>
                File.WriteAllText(Path.Combine(folder, name), Clean(serializer.SaveObjectToString((ISPersistXml)node)), new UTF8Encoding(false));

            bool odbc = true;
            var doc = new ReportDocument();
            try
            {
                doc.Load(rpt, OpenReportMethod.OpenReportByTempCopy);
                ISCDReportClientDocument rcd = doc.ReportClientDocument;
                Save("main.ReportDefinition.xml", rcd.ReportDefController.ReportDefinition);
                Save("main.DataDefinition.xml", rcd.DataDefController.DataDefinition);
                Save("main.Database.xml", rcd.DatabaseController.Database);
                Save("main.PrintOptions.xml", rcd.PrintOutputController.GetPrintOptions());
                Save("main.ReportOptions.xml", rcd.ReportOptions);
                File.WriteAllText(Path.Combine(folder, "author.txt"), doc.SummaryInfo.ReportAuthor ?? "", new UTF8Encoding(false));
                var index = new StringBuilder();
                var names = rcd.SubreportController.GetSubreportNames();
                for (int k = 0; k < names.Count; k++)
                {
                    string part = "sub" + k.ToString("00");
                    index.Append(part).Append('\t').Append(names[k]).Append('\n');
                    var sub = rcd.SubreportController.GetSubreport(names[k]);
                    Save(part + ".ReportDefinition.xml", sub.ReportDefController.ReportDefinition);
                    Save(part + ".DataDefinition.xml", sub.DataDefController.DataDefinition);
                    Save(part + ".Database.xml", sub.DatabaseController.Database);
                    Save(part + ".Links.xml", rcd.SubreportController.GetSubreportLinks(names[k]));
                }
                File.WriteAllText(Path.Combine(folder, "subreports.tsv"), index.ToString(), new UTF8Encoding(false));
                odbc = Directory.GetFiles(folder, "*.Database.xml").All(f => XElement.Load(f).All("Property")
                    .Where(p => p.Text("Name") == "QE_DatabaseType").All(p => p.Text("Value").Contains("ODBC")));
            }
            finally
            {
                Close(doc);
            }
            // without a logon GetSQLStatement waits for a dialog (K15), so only for data sources with integrated security
            if (sql && odbc) WriteSql(rpt, folder);
        }

        private static void WriteSql(string rpt, string folder)
        {
            var thread = new Thread(() =>
            {
                var doc = new ReportDocument();
                try
                {
                    doc.Load(rpt, OpenReportMethod.OpenReportByTempCopy);
                    CrystalReport.SetDummyParameters(doc);
                    ISCDReportClientDocument rcd = doc.ReportClientDocument;
                    rcd.RowsetController.GetSQLStatement(new GroupPath(), out string sql);
                    if (!string.IsNullOrEmpty(sql)) File.WriteAllText(Path.Combine(folder, "main.sql"), sql, new UTF8Encoding(false));
                    var names = rcd.SubreportController.GetSubreportNames();
                    for (int k = 0; k < names.Count; k++)
                    {
                        try
                        {
                            rcd.SubreportController.GetSubreport(names[k]).RowsetController.GetSQLStatement(new GroupPath(), out string sub);
                            if (!string.IsNullOrEmpty(sub)) File.WriteAllText(Path.Combine(folder, "sub" + k.ToString("00") + ".sql"), sub, new UTF8Encoding(false));
                        }
                        catch (Exception)
                        {
                            // a subreport with links needs its parent's record; the conversion log says that its SQL is missing
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("  no SQL: " + CrystalReport.OneLine(ex.Message));
                }
                finally
                {
                    Close(doc);
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            if (!thread.Join(TimeSpan.FromSeconds(60))) Console.Error.WriteLine("  no SQL: Crystal did not answer within 60 s.");
        }

        internal static void Close(ReportDocument doc)
        {
            try
            {
                doc.Close();
                doc.Dispose();
            }
            catch (Exception)
            {
                // a report that did not load cannot be closed either
            }
        }

        /// <summary>Crystal's serializer writes control characters XML 1.0 forbids; they do not print either.</summary>
        private static string Clean(string xml)
        {
            if (xml.All(System.Xml.XmlConvert.IsXmlChar)) return xml;
            var result = new StringBuilder(xml.Length);
            for (int i = 0; i < xml.Length; i++)
            {
                if (System.Xml.XmlConvert.IsXmlChar(xml[i])) result.Append(xml[i]);
                else if (i + 1 < xml.Length && char.IsSurrogatePair(xml[i], xml[i + 1])) result.Append(xml[i]).Append(xml[++i]);
            }
            return result.ToString();
        }
    }
}
