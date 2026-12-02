using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml.Linq;
using CrystalDecisions.ReportAppServer.ClientDoc;
using CrystalDecisions.ReportAppServer.DataDefModel;
using CrystalDecisions.ReportAppServer.ReportDefModel;
using CrystalDecisions.ReportAppServer.XmlSerialize;
using CrystalDecisions.Shared;
using ReportDocument = CrystalDecisions.CrystalReports.Engine.ReportDocument;

namespace SimpleReports.CrystalBridge
{
    /// <summary>Writes the RAS object model of a report and its subreports as Crystal's own XML (check K7).</summary>
    internal static class CrystalDump
    {
        /// <summary>The files of <see cref="ReportDump.Load"/> in <paramref name="folder"/>.</summary>
        /// <param name="sql">Also ask Crystal for the SQL it generates (connects to <paramref name="database"/>, or to the report's own data source).</param>
        public static void Write(string rpt, string folder, bool sql, string? server = null, string? database = null)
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
            if (sql && odbc) WriteSql(rpt, folder, server, database);
        }

        /// <summary>
        /// The SQL of the report and of every subreport (AD41), which shows the tables Crystal leaves out. Every parameter gets a
        /// made-up value, also a subreport's link parameters (Pm-…), which only the parent's record would set.
        /// </summary>
        private static void WriteSql(string rpt, string folder, string? server, string? database)
        {
            var thread = new Thread(() =>
            {
                var doc = new ReportDocument();
                try
                {
                    doc.Load(rpt, OpenReportMethod.OpenReportByTempCopy);
                    if (database != null) CrystalReport.Redirect(doc, null, database, test: false);
                    CrystalReport.SetDummyParameters(doc);
                    ISCDReportClientDocument rcd = doc.ReportClientDocument;
                    rcd.RowsetController.GetSQLStatement(new GroupPath(), out string sql);
                    if (!string.IsNullOrEmpty(sql)) File.WriteAllText(Path.Combine(folder, "main.sql"), sql, new UTF8Encoding(false));
                    var names = rcd.SubreportController.GetSubreportNames();
                    for (int k = 0; k < names.Count; k++) Unlink(rcd, names[k]);
                    CrystalReport.SetDummyLinkParameters(doc);
                    for (int k = 0; k < names.Count; k++)
                    {
                        try
                        {
                            rcd.SubreportController.GetSubreport(names[k]).RowsetController.GetSQLStatement(new GroupPath(), out string sub);
                            if (!string.IsNullOrEmpty(sub)) File.WriteAllText(Path.Combine(folder, "sub" + k.ToString("00") + ".sql"), sub, new UTF8Encoding(false));
                        }
                        catch (Exception ex)
                        {
                            // the conversion log says that its SQL is missing
                            Console.Error.WriteLine("  no SQL for a subreport: " + CrystalReport.OneLine(ex.Message));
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

        /// <summary>
        /// Takes a subreport's links away: a linked parameter takes no value. Crystal then also removes the link parameters and
        /// their conditions from the selection, so the selection is written again with made-up values in place of the
        /// parameters; without it Crystal might leave a table out. Only in the temporary copy.
        /// </summary>
        private static void Unlink(ISCDReportClientDocument rcd, string name)
        {
            var sub = rcd.SubreportController.GetSubreport(name);
            string selection = sub.DataDefController.DataDefinition.RecordFilter?.FreeEditingText ?? "";
            var types = new Dictionary<string, CrFieldValueTypeEnum>(StringComparer.OrdinalIgnoreCase);
            foreach (ISCRParameterField p in sub.DataDefController.DataDefinition.ParameterFields) types[p.Name] = p.Type;
            var links = rcd.SubreportController.GetSubreportLinks(name);
            if (links.Count == 0) return;
            foreach (ISCRSubreportLink link in links)
            {
                string parameter = link.LinkedParameterName.Trim('{', '?', '}');
                if (types.TryGetValue(parameter, out CrFieldValueTypeEnum type)) selection = selection.Replace("{?" + parameter + "}", Literal(type));
            }
            sub.DataDefController.RecordFilterController.SetFormulaText(selection);
            rcd.SubreportController.SetSubreportLinks(name, new SubreportLinksClass());
        }

        private static string Literal(CrFieldValueTypeEnum type)
        {
            switch (type)
            {
                case CrFieldValueTypeEnum.crFieldValueTypeStringField: return "'1'";
                case CrFieldValueTypeEnum.crFieldValueTypeDateField: return "Date (2000, 1, 1)";
                case CrFieldValueTypeEnum.crFieldValueTypeDateTimeField: return "DateTime (2000, 1, 1)";
                case CrFieldValueTypeEnum.crFieldValueTypeTimeField: return "Time (8, 0, 0)";
                case CrFieldValueTypeEnum.crFieldValueTypeBooleanField: return "True";
                default: return "1";
            }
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
