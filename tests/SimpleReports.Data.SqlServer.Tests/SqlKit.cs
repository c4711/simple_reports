using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using SimpleReports.Data.Sql;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.Engine;
using Xunit;

namespace SimpleReports.Data.SqlServer.Tests
{
    /// <summary>Synthetic reports over tests/sql/sqltests.sql, run through the engine's data phase.</summary>
    internal static class SqlKit
    {
        public static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
        public static readonly DateTime Now = new DateTime(2026, 11, 24, 9, 0, 0);

        /// <summary>
        /// A report with <paramref name="data"/> (the inner XML of &lt;Data&gt;) that shows <paramref name="shown"/> in its
        /// details, so exactly these fields (plus those of the selection, sort and groups) are requested.
        /// </summary>
        public static ReportDefinition Report(string data, IEnumerable<string> shown, string options = "", string head = "", string parameters = "")
        {
            var fields = new StringBuilder();
            int y = 0;
            foreach (string field in shown)
            {
                fields.Append("<Field x=\"0\" y=\"" + y.ToString(CultureInfo.InvariantCulture) + "\" w=\"100\" h=\"10\" font=\"Liberation Sans\" value=\""
                    + System.Security.SecurityElement.Escape(field) + "\"/>");
                y += 10;
            }
            string xml = "<Report xmlns=\"urn:simplereports:v1\" name=\"sqltest\"><Page size=\"A4\" margins=\"20 20 20 20\"/>" + options + parameters
                + "<Data>" + data + "</Data>" + head
                + "<Sections><Details height=\"" + Math.Max(y, 10).ToString(CultureInfo.InvariantCulture) + "\">" + fields + "</Details></Sections></Report>";
            var bag = new DiagnosticBag();
            ReportDefinition? definition = ReportReader.Load(new MemoryStream(Encoding.UTF8.GetBytes(xml)), "sqltest.report.xml", bag);
            Assert.True(definition != null && !bag.HasErrors, string.Join("\n", bag.Items));
            return definition!;
        }

        /// <summary>Compiles, fetches and runs the data phase; fails the test on errors.</summary>
        public static ReportRun Run(ReportDefinition definition, IDataProvider provider, string? recordSelection = null,
            IDictionary<string, object?>? parameters = null, IDictionary<string, string>? replacements = null)
        {
            ReportRun? run = TryRun(definition, provider, out DiagnosticBag bag, recordSelection, parameters, replacements);
            Assert.True(run != null && !bag.HasErrors, string.Join("\n", bag.Items));
            return run!;
        }

        public static ReportRun? TryRun(ReportDefinition definition, IDataProvider provider, out DiagnosticBag diagnostics, string? recordSelection = null,
            IDictionary<string, object?>? parameters = null, IDictionary<string, string>? replacements = null)
        {
            diagnostics = new DiagnosticBag();
            var request = new RunRequest(German, Now,
                parameters ?? new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase),
                recordSelection,
                replacements ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
            return ReportRun.Execute(definition, request, provider, DataRequest.DefaultRowLimit, diagnostics, CancellationToken.None);
        }

        /// <summary>The values of <paramref name="field"/> on the selected rows, in print order, as literals.</summary>
        public static List<string> Values(ReportRun run, string alias, string field)
        {
            int column = run.Request!.Fields.Select((f, i) => (f, i)).Single(x => x.f.Field.Equals(new FieldRef(alias, field))).i;
            return run.Rows.Select(r => FilterNode.Literal(r[column])).ToList();
        }

        /// <summary>The SQL the T-SQL dialect writes for <paramref name="request"/>.</summary>
        public static SqlQuery SqlOf(DataRequest request) => SqlQueryBuilder.Build(request, TSqlDialect.Instance);

        public static string Params(SqlQuery query) =>
            string.Join("; ", query.Parameters.Select(p => p.ParameterName + "=" + Convert.ToString(p.Value, CultureInfo.InvariantCulture)));

        /// <summary>A request for the given tables and links with no filters, sort or partition.</summary>
        public static DataRequest Request(IReadOnlyList<TableDefinition> tables, IReadOnlyList<LinkDefinition>? links = null,
            IReadOnlyList<FilterNode>? filters = null, IReadOnlyList<SortKey>? sort = null, IDictionary<string, string>? replacements = null,
            IReadOnlyList<FieldRef>? partitionBy = null, IReadOnlyList<Value[]>? partitionValues = null, int rowLimit = DataRequest.DefaultRowLimit) =>
            new DataRequest(
                new DataModel(tables, links ?? Array.Empty<LinkDefinition>()),
                new Dictionary<string, string>(replacements ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase),
                filters ?? Array.Empty<FilterNode>(),
                sort ?? Array.Empty<SortKey>(),
                rowLimit,
                partitionBy ?? Array.Empty<FieldRef>(),
                partitionValues ?? Array.Empty<Value[]>());

        public static TableDefinition Table(string name, string alias, params (string Name, FieldType Type)[] fields) =>
            new TableDefinition(name, alias, fields.Select(f => new FieldDefinition(f.Name, f.Type)).ToArray());

        /// <summary>A canonical text of a value: kind, literal and, for numbers, the exact bits (AD29: no double text).</summary>
        public static string Canonical(Value v)
        {
            if (v.IsNull) return "null";
            string text = v.Kind + ":" + FilterNode.Literal(v);
            if (v.Kind == ValueKind.Number) text += "/" + BitConverter.DoubleToInt64Bits(v.AsNumber).ToString("X16", CultureInfo.InvariantCulture);
            return text;
        }

        public static string Dump(RowSet rows) =>
            string.Join("\n", rows.Rows.Select(r => string.Join(" | ", r.Select(Canonical))));

        public static ReportException Throws(Action action) => Assert.Throws<ReportException>(action);
    }
}
