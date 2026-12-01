// Throw-away generator for WP26 (spec Q42, Q43): RAS exposes neither "Allow Field Clipping" nor "Suppress Printing If No
// Records". "make" writes base reports on synthetic data; the owner sets the flag in the designer
// (doc/checks/WP26_templates.md); "check" prints base and edited reports through Crystal's print path to
// "Microsoft Print to PDF" (AD27).
// Usage: WP26.Crystal make <blank.rpt> <folder> | WP26.Crystal check <folder>
using System;
using System.Data;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using CrystalDecisions.ReportAppServer.ClientDoc;
using CrystalDecisions.ReportAppServer.Controllers;
using CrystalDecisions.ReportAppServer.DataDefModel;
using CrystalDecisions.ReportAppServer.DataSetConversion;
using CrystalDecisions.ReportAppServer.ReportDefModel;
using DataSet = System.Data.DataSet;
using FieldObject = CrystalDecisions.ReportAppServer.ReportDefModel.FieldObject;
using K = CrystalDecisions.ReportAppServer.DataDefModel.CrFieldValueTypeEnum;
using RasFont = CrystalDecisions.ReportAppServer.ReportDefModel.Font;
using ReportDocument = CrystalDecisions.CrystalReports.Engine.ReportDocument;
using Section = CrystalDecisions.ReportAppServer.ReportDefModel.Section;
using TextObject = CrystalDecisions.ReportAppServer.ReportDefModel.TextObject;

static class Program
{
    static readonly int[] Widths = { 200, 400, 600, 800, 1000, 1200, 1400, 1600, 2000 };   // twips

    static int Main(string[] a)
    {
        if (a.Length == 3 && a[0] == "make") { Make(a[1], a[2]); return 0; }
        if (a.Length == 2 && a[0] == "check") { Check(a[1]); return 0; }
        if (a.Length == 3 && a[0] == "groups") { Groups(a[1], a[2]); return 0; }
        if (a.Length == 4 && a[0] == "toggle") { Toggle(a[1], a[2], a[3]); return 0; }
        if (a.Length == 6 && a[0] == "scan") { Scan(a[1], a[2], a[3], a[4], a[5]); return 0; }
        return 2;
    }

    /// <summary>
    /// Prints every report of a list without records (selection 1 = 2; parameters get dummy values) and says whether Crystal
    /// printed anything. scan &lt;rpt folder&gt; &lt;list of names&gt; &lt;server&gt; &lt;database&gt; &lt;out folder&gt;; results stay in local/.
    /// </summary>
    static void Scan(string folder, string list, string server, string database, string output)
    {
        Directory.CreateDirectory(output);
        foreach (string name in File.ReadAllLines(list).Where(l => l.Length > 0))
        {
            string result, pdf = Path.Combine(Path.GetFullPath(output), name + ".pdf");
            File.Delete(pdf);
            var doc = new ReportDocument();
            try
            {
                doc.Load(Path.Combine(folder, name + ".rpt"), CrystalDecisions.Shared.OpenReportMethod.OpenReportByTempCopy);
                int subs = doc.Subreports.Count;
                foreach (ReportDocument d in new[] { doc }.Concat(doc.Subreports.Cast<ReportDocument>()))
                    foreach (CrystalDecisions.CrystalReports.Engine.Table t in d.Database.Tables)
                    {
                        var logon = t.LogOnInfo;
                        if (server != "-") logon.ConnectionInfo.ServerName = server;
                        logon.ConnectionInfo.DatabaseName = database;
                        logon.ConnectionInfo.IntegratedSecurity = true;
                        t.ApplyLogOnInfo(logon);
                    }
                doc.RecordSelectionFormula = "1 = 2";
                foreach (CrystalDecisions.CrystalReports.Engine.ParameterFieldDefinition p in doc.DataDefinition.ParameterFields)
                    if (string.IsNullOrEmpty(p.ReportName))
                    {
                        object v = "x";
                        string kind = p.ValueType.ToString();
                        if (kind.Contains("Date")) v = new DateTime(2026, 1, 1);
                        else if (kind.Contains("Number") || kind.Contains("Currency") || kind.Contains("Int")) v = 1;
                        else if (kind.Contains("Boolean")) v = false;
                        doc.SetParameterValue(p.Name, v);
                    }
                var ps = new PrinterSettings { PrinterName = "Microsoft Print to PDF", PrintToFile = true, PrintFileName = pdf };
                doc.PrintToPrinter(ps, new PageSettings(ps), false);
                int pages = doc.FormatEngine.GetLastPageNumber(new CrystalDecisions.Shared.ReportPageRequestContext());
                bool written = false;
                for (int i = 0; i < 25 && !written; i++)
                {
                    System.Threading.Thread.Sleep(200);
                    written = File.Exists(pdf) && new FileInfo(pdf).Length > 0;
                }
                result = (written ? "PRINTED" : "NOTHING") + " lastPage=" + pages + " subreports=" + subs;
            }
            catch (Exception ex) { result = "ERROR " + string.Join(" ", ex.Message.Split((char[])null, StringSplitOptions.RemoveEmptyEntries)); }
            finally { doc.Close(); doc.Dispose(); }
            Console.WriteLine(name + (char)9 + result);
        }
    }

    static DataSet Data(int rows)
    {
        var ds = new DataSet("WP26");
        var t = ds.Tables.Add("T");
        t.Columns.Add("id", typeof(int));
        t.Columns.Add("n", typeof(double));
        t.Columns.Add("c", typeof(decimal));
        t.Columns.Add("s", typeof(string));
        double[] n = { 1234567.89, -1234.5, 7 };
        for (int i = 0; i < rows; i++) t.Rows.Add((i + 1) * 12345, n[i % 3], (decimal)n[i % 3], "ROW " + (i + 1));
        return ds;
    }

    static void Make(string blank, string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (string name in new[] { "clip_base", "norecords_sub_source", "norecords_base", "norecords_sub_base" })
        {
            string path = Path.Combine(Path.GetFullPath(folder), name + ".rpt");
            var doc = new ReportDocument();
            doc.Load(blank);
            ISCDReportClientDocument r = doc.ReportClientDocument;
            r.DatabaseController.AddDataSource(DataSetConverter.Convert(Data(3)));
            Section detail = r.ReportDefinition.DetailArea.Sections[0];
            if (name == "clip_base")
            {
                int top = 0;
                foreach (int w in Widths)
                {
                    Field(r, detail, "N" + w, "{T.n}", 0, top, w);
                    Field(r, detail, "C" + w, "{T.c}", 2600, top, w);
                    Field(r, detail, "I" + w, "{T.id}", 5200, top, w);
                    top += 300;
                }
                Height(r, detail, top + 100);
            }
            else
            {
                Field(r, detail, "D", "{T.s}", 0, 0, 3000);
                Height(r, detail, 300);
                if (name != "norecords_sub_source")
                {
                    Text(r, r.ReportDefinition.ReportHeaderArea.Sections[0], "RH", "REPORTHEADER");
                    Text(r, r.ReportDefinition.PageHeaderArea.Sections[0], "PH", "PAGEHEADER");
                    Text(r, r.ReportDefinition.ReportFooterArea.Sections[0], "RF", "REPORTFOOTER");
                    Text(r, r.ReportDefinition.PageFooterArea.Sections[0], "PF", "PAGEFOOTER");
                }
                if (name == "norecords_sub_base")
                    r.SubreportController.ImportSubreport("Sub", Path.Combine(Path.GetFullPath(folder), "norecords_sub_source.rpt"), r.ReportDefinition.ReportFooterArea.Sections[0]);
            }
            doc.SaveAs(path);
            doc.Close();
            Console.WriteLine("wrote " + path);
        }
    }

    /// <summary>Generated reports with a group, one area setting each, without records: does Crystal print?</summary>
    static void Groups(string blank, string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (string v in new[] { "none", "group", "newPageAfter", "reset", "newPageAfter_reset", "keepGroup", "repeat", "suppressed" })
        {
            string path = Path.Combine(Path.GetFullPath(folder), "g_" + v + ".rpt");
            var doc = new ReportDocument();
            doc.Load(blank);
            ISCDReportClientDocument r = doc.ReportClientDocument;
            r.DatabaseController.AddDataSource(DataSetConverter.Convert(Data(3)));
            Field(r, r.ReportDefinition.DetailArea.Sections[0], "D", "{T.s}", 0, 0, 3000);
            Text(r, r.ReportDefinition.PageHeaderArea.Sections[0], "PH", "PAGEHEADER");
            if (v != "none")
            {
                var field = ((ISCRTable)r.Database.Tables[0]).DataFields.Cast<ISCRField>().First(f => f.Name == "s");
                r.DataDefController.GroupController.Add(-1, new Group { ConditionField = (Field)field });
                Text(r, r.ReportDefinition.GroupFooterArea[0].Sections[0], "GF", "GROUPFOOTER");
            }
            doc.SaveAs(path);
            doc.Close();
            doc = new ReportDocument();
            doc.Load(path);
            if (v != "none" && v != "group")
            {
                var gf = doc.ReportDefinition.Areas.Cast<CrystalDecisions.CrystalReports.Engine.Area>().First(x => x.Kind.ToString() == "GroupFooter");
                var gh = (CrystalDecisions.CrystalReports.Engine.Area)doc.ReportDefinition.Areas.Cast<CrystalDecisions.CrystalReports.Engine.Area>().First(x => x.Kind.ToString() == "GroupHeader");
                if (v.Contains("newPageAfter")) gf.AreaFormat.EnableNewPageAfter = true;
                if (v.Contains("reset")) gf.AreaFormat.EnableResetPageNumberAfter = true;
                var gf2 = gh.AreaFormat as CrystalDecisions.CrystalReports.Engine.GroupAreaFormat;
                if (gf2 != null && v == "keepGroup") gf2.EnableKeepGroupTogether = true;
                if (gf2 != null && v == "repeat") gf2.EnableRepeatGroupHeader = true;
                if (v == "suppressed") gh.AreaFormat.EnableSuppress = true;
            }
            foreach (int rows in new[] { 0, 3 })
            {
                doc.Database.Tables[0].SetDataSource(Data(rows).Tables[0]);
                Console.WriteLine(v + " rows=" + rows + " " + Print(doc, Path.ChangeExtension(path, rows + ".pdf")));
            }
            doc.Close();
        }
    }

    static string Print(ReportDocument doc, string pdf)
    {
        File.Delete(pdf);
        var ps = new PrinterSettings { PrinterName = "Microsoft Print to PDF", PrintToFile = true, PrintFileName = pdf };
        doc.PrintToPrinter(ps, new PageSettings(ps), false);
        int pages = doc.FormatEngine.GetLastPageNumber(new CrystalDecisions.Shared.ReportPageRequestContext());
        bool written = false;
        for (int i = 0; i < 20 && !written; i++)
        {
            System.Threading.Thread.Sleep(200);
            written = File.Exists(pdf) && new FileInfo(pdf).Length > 0;
        }
        return (written ? "PRINTED" : "NOTHING") + " lastPage=" + pages;
    }

    /// <summary>One report without records, with area settings switched off one after the other.</summary>
    static void Toggle(string rpt, string database, string pdf)
    {
        foreach (string v in new[] { "asis", "selectionOnly", "noBreaks", "noBreaksNoKeep" })
        {
            var doc = new ReportDocument();
            try
            {
                doc.Load(rpt, CrystalDecisions.Shared.OpenReportMethod.OpenReportByTempCopy);
                foreach (ReportDocument d in new[] { doc }.Concat(doc.Subreports.Cast<ReportDocument>()))
                    foreach (CrystalDecisions.CrystalReports.Engine.Table t in d.Database.Tables)
                    {
                        var logon = t.LogOnInfo;
                        logon.ConnectionInfo.DatabaseName = database;
                        logon.ConnectionInfo.IntegratedSecurity = true;
                        t.ApplyLogOnInfo(logon);
                    }
                doc.RecordSelectionFormula = "1 = 2";
                if (v.StartsWith("noBreaks", StringComparison.Ordinal))
                    foreach (CrystalDecisions.CrystalReports.Engine.Area x in doc.ReportDefinition.Areas)
                    {
                        x.AreaFormat.EnableNewPageAfter = false;
                        x.AreaFormat.EnableNewPageBefore = false;
                        x.AreaFormat.EnableResetPageNumberAfter = false;
                        if (v == "noBreaksNoKeep")
                        {
                            x.AreaFormat.EnableKeepTogether = false;
                            var g = x.AreaFormat as CrystalDecisions.CrystalReports.Engine.GroupAreaFormat;
                            if (g != null) { g.EnableKeepGroupTogether = false; g.EnableRepeatGroupHeader = false; }
                        }
                    }
                Console.WriteLine(v + " " + Print(doc, pdf));
            }
            catch (Exception ex) { Console.WriteLine(v + " " + ex.Message.Trim()); }
            finally { doc.Close(); doc.Dispose(); }
        }
    }

    static void Check(string folder)
    {
        foreach (string path in Directory.GetFiles(folder, "*.rpt").OrderBy(f => f, StringComparer.Ordinal))
        {
            string name = Path.GetFileNameWithoutExtension(path);
            if (name == "norecords_sub_source") continue;
            foreach (int rows in name.StartsWith("norecords", StringComparison.Ordinal) ? new[] { 0, 3 } : new[] { 3 })
            {
                string pdf = Path.Combine(Path.GetFullPath(folder), name + "_" + rows + ".pdf");
                File.Delete(pdf);
                var doc = new ReportDocument();
                try
                {
                    doc.Load(Path.GetFullPath(path));
                    doc.Database.Tables[0].SetDataSource(Data(rows).Tables[0]);
                    foreach (ReportDocument s in doc.Subreports) s.Database.Tables[0].SetDataSource(Data(3).Tables[0]);
                    var ps = new PrinterSettings { PrinterName = "Microsoft Print to PDF", PrintToFile = true, PrintFileName = pdf };
                    doc.PrintToPrinter(ps, new PageSettings(ps), false);
                    int pages = doc.FormatEngine.GetLastPageNumber(new CrystalDecisions.Shared.ReportPageRequestContext());
                    Console.WriteLine(name + " rows=" + rows + " lastPage=" + pages + " pdf=" + (File.Exists(pdf) ? new FileInfo(pdf).Length + " bytes" : "NONE"));
                }
                catch (Exception ex)
                {
                    Console.WriteLine(name + " rows=" + rows + " " + ex.GetType().Name + ": " + ex.Message.Trim() + " pdf=" + File.Exists(pdf));
                }
                finally
                {
                    doc.Close();
                }
            }
        }
    }

    static K TypeOf(ISCDReportClientDocument r, string column) =>
        ((ISCRTable)r.Database.Tables[0]).DataFields.Cast<ISCRField>().First(f => f.Name == column).Type;

    static void Field(ISCDReportClientDocument r, Section s, string name, string source, int left, int top, int width) =>
        r.ReportDefController.ReportObjectController.Add(new FieldObject
        {
            Name = name, DataSourceName = source, FieldValueType = TypeOf(r, source.Trim('{', '}').Substring(2)), Left = left, Top = top, Width = width, Height = 240,
            FontColor = new FontColor { Font = new RasFont { Name = "Arial", Size = 10 } },
        }, s, -1);

    static void Text(ISCDReportClientDocument r, Section s, string name, string text)
    {
        var t = new TextObject { Name = name, Left = 0, Top = 0, Width = 3000, Height = 240 };
        var fc = new FontColor { Font = new RasFont { Name = "Arial", Size = 10 } };
        t.FontColor = fc;
        var p = new Paragraph();
        p.ParagraphElements.Add(new ParagraphTextElement { Text = text, Kind = CrParagraphElementKindEnum.crParagraphElementKindText, FontColor = fc.Clone(true) });
        t.Paragraphs.Add(p);
        r.ReportDefController.ReportObjectController.Add(t, s, -1);
    }

    static void Height(ISCDReportClientDocument r, Section s, int height) =>
        r.ReportDefController.ReportSectionController.SetProperty(s, CrReportSectionPropertyEnum.crReportSectionPropertyHeight, height);
}
