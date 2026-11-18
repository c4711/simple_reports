// Throw-away prototype for check K7: dumps the complete RAS object model of every report (main report and
// subreports) as Crystal's own XML serialization. The analysis runs on the XML (analyze.py).
// Output contains corpus content -> write it under /local only.
//   K7.Inventory probe <report.rpt>
//   K7.Inventory dump <corpusRoot> <outDir>
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using CrystalDecisions.CrystalReports.Engine;
using CrystalDecisions.ReportAppServer.ClientDoc;
using CrystalDecisions.ReportAppServer.XmlSerialize;

static class Program
{
    static readonly XmlSerializerClass Ser = new XmlSerializerClass();

    static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "probe") { Probe(args[1]); return 0; }
        if (args.Length == 3 && args[0] == "dump") return Dump(args[1], args[2]);
        if (args.Length == 3 && args[0] == "hidetest") { HideTest.Run(args[1], args[2]); return 0; }
        Console.Error.WriteLine("usage: probe <rpt> | dump <root> <out>");
        return 2;
    }

    // which properties of the client documents serialize to XML?
    static void Probe(string file)
    {
        var doc = new ReportDocument();
        doc.Load(file);
        var rcd = doc.ReportClientDocument;
        ListPersistable("rcd", rcd);
        foreach (var c in new object[] { rcd.ReportDefController, rcd.DataDefController, rcd.DatabaseController, rcd.PrintOutputController, rcd.SubreportController })
            ListPersistable(c.GetType().Name, c);
        var names = rcd.SubreportController.GetSubreportNames();
        Console.WriteLine("subreports: " + names.Count);
        if (names.Count > 0)
        {
            var sub = rcd.SubreportController.GetSubreport(names[0]);
            ListPersistable("sub", sub);
            foreach (var c in new object[] { sub.ReportDefController, sub.DataDefController, sub.DatabaseController })
                ListPersistable("sub." + c.GetType().Name, c);
            var links = rcd.SubreportController.GetSubreportLinks(names[0]);
            Console.WriteLine("links persist=" + (links is ISPersistXml) + " count=" + links.Count);
        }
        doc.Close();
    }

    static void ListPersistable(string prefix, object o)
    {
        foreach (var p in o.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (p.GetIndexParameters().Length > 0) continue;
            object v;
            try { v = p.GetValue(o); } catch { continue; }
            if (v is ISPersistXml) Console.WriteLine($"{prefix}.{p.Name}: {v.GetType().Name}");
        }
        foreach (var m in o.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance).Where(m => m.Name.StartsWith("Get") && m.GetParameters().Length == 0 && !m.IsSpecialName))
        {
            object v;
            try { v = m.Invoke(o, null); } catch { continue; }
            if (v is ISPersistXml) Console.WriteLine($"{prefix}.{m.Name}(): {v.GetType().Name}");
        }
    }

    static void Save(string path, object o)
    {
        try { File.WriteAllText(path, Ser.SaveObjectToString((ISPersistXml)o), new UTF8Encoding(false)); }
        catch (Exception e) { File.WriteAllText(path + ".err", e.GetType().Name + ": " + e.Message); }
    }

    static int Dump(string root, string outDir)
    {
        var files = Directory.GetFiles(root, "*.rpt", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray();
        int i = 0, errors = 0;
        foreach (var file in files)
        {
            i++;
            string rel = file.Substring(root.Length).TrimStart('\\', '/');
            string dir = Path.Combine(outDir, Path.ChangeExtension(rel, null));
            if (File.Exists(Path.Combine(dir, "done"))) continue;
            Directory.CreateDirectory(dir);
            var doc = new ReportDocument();
            try
            {
                doc.Load(file, CrystalDecisions.Shared.OpenReportMethod.OpenReportByTempCopy);
                var rcd = doc.ReportClientDocument;
                Save(Path.Combine(dir, "main.ReportDefinition.xml"), rcd.ReportDefController.ReportDefinition);
                Save(Path.Combine(dir, "main.DataDefinition.xml"), rcd.DataDefController.DataDefinition);
                Save(Path.Combine(dir, "main.Database.xml"), rcd.DatabaseController.Database);
                Save(Path.Combine(dir, "main.PrintOptions.xml"), rcd.PrintOutputController.GetPrintOptions());
                try { Save(Path.Combine(dir, "main.ReportOptions.xml"), rcd.ReportOptions); } catch (Exception e) { File.WriteAllText(Path.Combine(dir, "main.ReportOptions.xml.err"), e.Message); }
                var names = rcd.SubreportController.GetSubreportNames();
                var index = new StringBuilder();
                for (int k = 0; k < names.Count; k++)
                {
                    string n = names[k];
                    string p = "sub" + k.ToString("00");
                    index.Append(p).Append('\t').Append(n).Append('\n');
                    var sub = rcd.SubreportController.GetSubreport(n);
                    Save(Path.Combine(dir, p + ".ReportDefinition.xml"), sub.ReportDefController.ReportDefinition);
                    Save(Path.Combine(dir, p + ".DataDefinition.xml"), sub.DataDefController.DataDefinition);
                    Save(Path.Combine(dir, p + ".Database.xml"), sub.DatabaseController.Database);
                    Save(Path.Combine(dir, p + ".Links.xml"), rcd.SubreportController.GetSubreportLinks(n));
                }
                File.WriteAllText(Path.Combine(dir, "subreports.tsv"), index.ToString(), new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(dir, "done"), "");
            }
            catch (Exception e) { errors++; File.WriteAllText(Path.Combine(dir, "error.txt"), e.ToString()); }
            finally { try { doc.Close(); doc.Dispose(); } catch { } }
            Console.WriteLine($"{i}/{files.Length} {rel}");
        }
        Console.WriteLine($"done, {errors} errors");
        return errors == 0 ? 0 : 1;
    }
}
