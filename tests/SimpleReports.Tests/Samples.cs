using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.Tests;

namespace SimpleReports.Facade.Tests
{
    /// <summary>
    /// The repository's samples as the facade runs them: the spike report with its 150 synthetic orders, the feature
    /// samples (samples/features, WP16) and every golden layout report (tests/layout/golden), each with its rows from
    /// name.data.json and name.Subreport.json next to it.
    /// </summary>
    internal static class Samples
    {
        public static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

        /// <summary>The time the golden layout files were rendered with.</summary>
        public static readonly DateTime Now = new DateTime(2026, 11, 24, 9, 0, 0);

        public const string Spike = "spike";

        public static string GoldenFolder => Path.Combine(TestPaths.Root, "tests", "layout", "golden");

        public static string FeatureFolder => Path.Combine(TestPaths.Root, "samples", "features");

        /// <summary>The spike first, then the feature samples and the golden reports in ordinal order.</summary>
        public static IReadOnlyList<string> Names { get; } =
            new[] { Spike }.Concat(ReportNames(FeatureFolder)).Concat(ReportNames(GoldenFolder)).ToList();

        private static IEnumerable<string> ReportNames(string folder) =>
            Directory.GetFiles(folder, "*.report.xml").Select(f => Path.GetFileName(f).Replace(".report.xml", "")).OrderBy(n => n, StringComparer.Ordinal);

        private static string FolderOf(string name) =>
            File.Exists(Path.Combine(FeatureFolder, name + ".report.xml")) ? FeatureFolder : GoldenFolder;

        public static IEnumerable<object[]> All() => Names.Select(n => new object[] { n });

        /// <summary>An engine without a database that finds only the repository's Liberation fonts.</summary>
        public static ReportEngine Engine() => new ReportEngine(new ReportEngineOptions(new[] { TestPaths.Fonts }, false, 500000));

        public static string PathOf(string name) =>
            name == Spike ? TestPaths.SpikeReport : Path.Combine(FolderOf(name), name + ".report.xml");

        /// <summary>Loads a sample and sets its data, culture and time.</summary>
        public static Report Load(ReportEngine engine, string name)
        {
            Report report = engine.Load(PathOf(name));
            report.Culture = German;
            report.Now = Now;
            if (name == Spike)
            {
                report.SetData(ToDataTable(SpikeData.Orders()));
                return report;
            }
            string folder = FolderOf(name);
            string data = Path.Combine(folder, name + ".data.json");
            if (File.Exists(data)) report.SetData(RowSource.FromJson(File.ReadAllText(data)));
            else SetSampleData(report, PathOf(name));
            foreach (string file in Directory.GetFiles(folder, name + ".*.json"))
            {
                if (file.EndsWith(".data.json", StringComparison.Ordinal) || file.EndsWith(".pagemodel.json", StringComparison.Ordinal)) continue;
                string subreport = Path.GetFileName(file).Substring(name.Length + 1).Replace(".json", "");
                report.SetSubreportData(subreport, RowSource.FromJson(File.ReadAllText(file)));
            }
            return report;
        }

        /// <summary>
        /// A sample without data files (09_sample_data): its &lt;SampleData&gt; rows, which the facade itself never reads,
        /// set as the host's data, as sr render uses them.
        /// </summary>
        private static void SetSampleData(Report report, string path)
        {
            var bag = new DiagnosticBag();
            ReportDefinition definition = ReportReader.Load(path, bag) ?? throw new InvalidOperationException(string.Join("\n", bag.Items));
            if (definition.SampleData != null) report.SetData(definition.SampleData.ToRowSource());
            foreach (SubreportElement subreport in definition.Sections.SelectMany(s => s.Elements).OfType<SubreportElement>())
                if (subreport.Report.SampleData != null) report.SetSubreportData(subreport.Name!, subreport.Report.SampleData.ToRowSource());
        }

        /// <summary>A DataTable with columns <c>alias.field</c>, as a host builds it (AD3).</summary>
        public static DataTable ToDataTable(RowSet rows)
        {
            var table = new DataTable("rows") { Locale = CultureInfo.InvariantCulture };
            foreach (RowField field in rows.Fields)
                table.Columns.Add(field.Field.Name, ClrType(field.Type));
            foreach (Value[] row in rows.Rows)
                table.Rows.Add(row.Select(v => v.IsNull ? DBNull.Value : v.ToObject()).ToArray());
            return table;
        }

        private static Type ClrType(FieldType type)
        {
            switch (type)
            {
                case FieldType.Number:
                    return typeof(double);
                case FieldType.Currency:
                    return typeof(decimal);
                case FieldType.Time:
                    return typeof(TimeSpan);
                case FieldType.Date:
                case FieldType.DateTime:
                    return typeof(DateTime);
                case FieldType.Boolean:
                    return typeof(bool);
                default:
                    return typeof(string);
            }
        }
    }
}
