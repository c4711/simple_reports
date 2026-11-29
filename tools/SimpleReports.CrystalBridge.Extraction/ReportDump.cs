using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace SimpleReports.CrystalBridge
{
    /// <summary>One report or subreport of a dump: the RAS nodes the converter reads.</summary>
    public sealed class ReportPart
    {
        public ReportPart(string id, string name, XElement reportDefinition, XElement dataDefinition, XElement database)
        {
            Id = id;
            Name = name;
            ReportDefinition = reportDefinition;
            DataDefinition = dataDefinition;
            Database = database;
        }

        /// <summary>main, sub00, sub01, …</summary>
        public string Id { get; }

        /// <summary>The report's name; for a subreport its name in the main report.</summary>
        public string Name { get; }

        public XElement ReportDefinition { get; }
        public XElement DataDefinition { get; }
        public XElement Database { get; }

        /// <summary>Subreport links to the main report; null in the main report.</summary>
        public XElement? Links { get; set; }

        /// <summary>The SQL Crystal generates for the report; null when it was not read.</summary>
        public string? Sql { get; set; }
    }

    /// <summary>
    /// Crystal's XML serialization of a report and its subreports (check K7): one folder per report with
    /// main.*.xml, subNN.*.xml, subreports.tsv and, when read, *.sql and author.txt.
    /// </summary>
    public sealed class ReportDump
    {
        public ReportDump(ReportPart main, IReadOnlyList<ReportPart> subreports, XElement printOptions, XElement reportOptions)
        {
            Main = main;
            Subreports = subreports;
            PrintOptions = printOptions;
            ReportOptions = reportOptions;
        }

        public ReportPart Main { get; }
        public IReadOnlyList<ReportPart> Subreports { get; }
        public XElement PrintOptions { get; }
        public XElement ReportOptions { get; }

        /// <summary>The author from the report's summary info; null when it was not read.</summary>
        public string? Author { get; set; }

        public IEnumerable<ReportPart> Parts => new[] { Main }.Concat(Subreports);

        public static ReportDump Load(string folder, string name)
        {
            ReportPart main = LoadPart(folder, "main", name);
            var subreports = new List<ReportPart>();
            string index = Path.Combine(folder, "subreports.tsv");
            if (File.Exists(index))
                foreach (string line in File.ReadAllLines(index, Encoding.UTF8).Where(l => l.Trim().Length > 0))
                {
                    string[] cells = line.Split(new[] { '\t' }, 2);
                    ReportPart part = LoadPart(folder, cells[0], cells[1]);
                    part.Links = LoadXml(folder, cells[0] + ".Links.xml");
                    subreports.Add(part);
                }
            string author = Path.Combine(folder, "author.txt");
            return new ReportDump(main, subreports, Required(folder, "main.PrintOptions.xml"), Required(folder, "main.ReportOptions.xml"))
            {
                Author = File.Exists(author) ? File.ReadAllText(author, Encoding.UTF8) : null,
            };
        }

        private static ReportPart LoadPart(string folder, string id, string name)
        {
            string sql = Path.Combine(folder, id + ".sql");
            return new ReportPart(id, name, Required(folder, id + ".ReportDefinition.xml"), Required(folder, id + ".DataDefinition.xml"), Required(folder, id + ".Database.xml"))
            {
                Sql = File.Exists(sql) ? File.ReadAllText(sql, Encoding.UTF8) : null,
            };
        }

        private static XElement Required(string folder, string file) =>
            LoadXml(folder, file) ?? throw new FileNotFoundException("The dump is incomplete: " + Path.Combine(folder, file));

        private static XElement? LoadXml(string folder, string file)
        {
            string path = Path.Combine(folder, file);
            return File.Exists(path) ? XDocument.Parse(File.ReadAllText(path, Encoding.UTF8), LoadOptions.PreserveWhitespace).Root : null;
        }
    }
}
