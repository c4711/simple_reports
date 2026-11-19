// Throw-away prototype for check K15 / spec Q34: what SQL does Crystal generate for a report (e.g. for "Advance" links)?
// Loads the report as the host does (its own ODBC DSN), sets every prompted parameter to a dummy value, and prints
// Crystal's SQL. Output contains host table names: redirect it into local/ only.
// Usage: K15.Sql <report.rpt>
using System;
using System.Linq;
using System.Threading;
using CrystalDecisions.CrystalReports.Engine;
using CrystalDecisions.ReportAppServer.DataDefModel;
using CrystalDecisions.Shared;

static class Program
{
    static int Main(string[] a)
    {
        if (a[0] == "pictures") return Pictures(a[1], a[2]);
        string result = "#TIMEOUT";
        var th = new Thread(() =>
        {
            try
            {
                var doc = new ReportDocument();
                doc.Load(a[0]);
                foreach (ParameterFieldDefinition p in doc.DataDefinition.ParameterFields)
                    if (!p.IsLinked() && p.ReportName == "")
                        doc.SetParameterValue(p.Name, p.ValueType == FieldValueType.NumberField ? (object)1 : p.ValueType == FieldValueType.DateField || p.ValueType == FieldValueType.DateTimeField ? (object)DateTime.Today : "x");
                var rcd = doc.ReportClientDocument;
                rcd.RowsetController.GetSQLStatement(new GroupPath(), out string sql);
                result = sql;
                foreach (var name in rcd.SubreportController.GetSubreportNames().Cast<string>())
                {
                    var sub = rcd.SubreportController.GetSubreport(name);
                    try { sub.RowsetController.GetSQLStatement(new GroupPath(), out string s2); result += "\n-- subreport " + name + "\n" + s2; }
                    catch (Exception ex) { result += "\n-- subreport " + name + ": " + ex.Message; }
                }
                doc.Close();
            }
            catch (Exception ex) { result = "#ERR " + ex.Message; }
        });
        th.SetApartmentState(ApartmentState.STA);
        th.IsBackground = true;
        th.Start();
        th.Join(TimeSpan.FromSeconds(60));
        Console.WriteLine(result);
        return 0;
    }

    // The RAS XML serialization leaves PictureData empty; read the bytes through the object model instead.
    // Usage: K15.Sql pictures <report.rpt> <outDir>  -> <outDir>\<report>_<part>_<object>.<ext>
    static int Pictures(string rpt, string outDir)
    {
        System.IO.Directory.CreateDirectory(outDir);
        var doc = new ReportDocument();
        doc.Load(rpt);
        var rcd = doc.ReportClientDocument;
        string baseName = System.IO.Path.GetFileNameWithoutExtension(rpt);
        int n = 0;
        void Scan(CrystalDecisions.ReportAppServer.ReportDefModel.ReportDefinition def, string part)
        {
            foreach (CrystalDecisions.ReportAppServer.ReportDefModel.Area area in def.Areas)
                foreach (CrystalDecisions.ReportAppServer.ReportDefModel.Section sec in area.Sections)
                    foreach (CrystalDecisions.ReportAppServer.ReportDefModel.ReportObject o in sec.ReportObjects)
                    {
                        if (Environment.GetEnvironmentVariable("K15_DEBUG") == "1") Console.Error.WriteLine(o.Kind + " " + o.GetType().FullName);
                        if (o.Kind != CrystalDecisions.ReportAppServer.ReportDefModel.CrReportObjectKindEnum.crReportObjectKindPicture) continue;
                        var pic = (CrystalDecisions.ReportAppServer.ReportDefModel.ISCRPictureObject)o;
                        byte[] b = pic.PictureData?.getref_ByteArray() ?? new byte[0];
                        string ext = b.Length > 4 && b[0] == 0x89 && b[1] == 0x50 ? ".png" : b.Length > 2 && b[0] == 0xFF && b[1] == 0xD8 ? ".jpg" : b.Length > 2 && b[0] == 0x42 && b[1] == 0x4D ? ".bmp" : ".bin";
                        if (b.Length > 0) System.IO.File.WriteAllBytes(System.IO.Path.Combine(outDir, $"{baseName}_{part}_{o.Name}{ext}"), b);
                        Console.WriteLine($"{part}\t{o.Name}\t{b.Length}\t{ext}");
                        n++;
                    }
        }
        Scan(rcd.ReportDefController.ReportDefinition, "main");
        int k = 0;
        foreach (var name in rcd.SubreportController.GetSubreportNames().Cast<string>())
            Scan(rcd.SubreportController.GetSubreport(name).ReportDefController.ReportDefinition, "sub" + (k++).ToString("00"));
        doc.Close();
        return n;
    }
}
