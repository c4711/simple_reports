// K7 side check: does Crystal print an area whose "Hide (Drill-Down OK)" flag is set? Synthetic report, no corpus content.
using System;
using System.Data;
using System.IO;
using System.Linq;
using CrystalDecisions.ReportAppServer.ClientDoc;
using CrystalDecisions.ReportAppServer.DataDefModel;
using CrystalDecisions.ReportAppServer.DataSetConversion;
using CrystalDecisions.ReportAppServer.ReportDefModel;
using CrystalDecisions.Shared;
using ReportDocument = CrystalDecisions.CrystalReports.Engine.ReportDocument;

static class HideTest
{
    public static void Run(string blank, string outDir)
    {
        Directory.CreateDirectory(outDir);
        var ds = new System.Data.DataSet("K7");
        var t = ds.Tables.Add("T");
        t.Columns.Add("g", typeof(string)); t.Columns.Add("v", typeof(string));
        t.Rows.Add("A", "a1"); t.Rows.Add("A", "a2"); t.Rows.Add("B", "b1");
        foreach (bool hide in new[] { false, true })
        {
            var doc = new ReportDocument();
            doc.Load(blank);
            ISCDReportClientDocument rcd = doc.ReportClientDocument;
            rcd.DatabaseController.AddDataSource(DataSetConverter.Convert(ds));
            var table = (ISCRTable)rcd.Database.Tables[0];
            var gField = table.DataFields.Cast<ISCRField>().First(f => f.Name == "g");
            var vField = table.DataFields.Cast<ISCRField>().First(f => f.Name == "v");
            rcd.DataDefController.GroupController.Add(-1, new Group { ConditionField = (Field)gField });
            var rdc = rcd.ReportDefController;
            var def = rcd.ReportDefinition;
            void Text(Section s, string txt) => rdc.ReportObjectController.Add(new TextObject
            {
                Name = "T_" + txt.Replace("-", ""), Left = 0, Top = 0, Width = 3000, Height = 240,
                Paragraphs = Para(txt)
            }, s, -1);
            Text(def.ReportHeaderArea.Sections[0], "RHMARK");
            Text(def.ReportFooterArea.Sections[0], "RFMARK");
            var gh = def.GroupHeaderArea[0].Sections[0];
            Text(gh, "GHMARK");
            rdc.ReportObjectController.Add(new FieldObject { Name = "F_v", DataSourceName = "{T.v}", FieldValueType = CrFieldValueTypeEnum.crFieldValueTypeStringField, Left = 0, Top = 0, Width = 3000, Height = 240 }, def.DetailArea.Sections[0], -1);
            string path = Path.Combine(outDir, (hide ? "hidden" : "visible") + ".rpt");
            doc.SaveAs(path);
            doc.Close();
            // set Hide through the engine API on the saved report, then export
            var d2 = new ReportDocument();
            d2.Load(path);
            d2.SetDataSource(ds);
            foreach (CrystalDecisions.CrystalReports.Engine.Area a in d2.ReportDefinition.Areas)
                if (hide && (a.Kind == AreaSectionKind.ReportHeader || a.Kind == AreaSectionKind.GroupHeader)) a.AreaFormat.EnableHideForDrillDown = true;
            string txtOut = Path.Combine(outDir, (hide ? "hidden" : "visible") + ".txt");
            d2.ExportToDisk(ExportFormatType.Text, txtOut);
            Console.WriteLine((hide ? "hidden: " : "visible: ") + string.Join(" | ", File.ReadAllLines(txtOut).Where(l => l.Trim().Length > 0).Select(l => l.Trim())));
            d2.Close();
        }
    }

    static Paragraphs Para(string s)
    {
        var ps = new Paragraphs();
        var p = new Paragraph();
        var els = new ParagraphElements();
        els.Add(new ParagraphTextElement { Text = s });
        p.ParagraphElements = els;
        ps.Add(p);
        return ps;
    }
}
