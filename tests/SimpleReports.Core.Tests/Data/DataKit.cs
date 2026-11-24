using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.Engine;
using SimpleReports.Expressions;
using Xunit;

namespace SimpleReports.Core.Tests.Data
{
    /// <summary>Small synthetic reports over one table <c>t</c> for the data-phase tests (T-DATA).</summary>
    internal static class DataKit
    {
        public static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
        public static readonly DateTime Now = new DateTime(2026, 11, 23, 10, 30, 0);

        public const string Data = @"
  <Data>
    <Table name=""t"" alias=""t"">
      <Field name=""g"" type=""string""/>
      <Field name=""h"" type=""string""/>
      <Field name=""s"" type=""string""/>
      <Field name=""n"" type=""number""/>
      <Field name=""m"" type=""number""/>
      <Field name=""c"" type=""currency""/>
      <Field name=""b"" type=""boolean""/>
      <Field name=""d"" type=""date""/>
      <Field name=""dt"" type=""datetime""/>
    </Table>
  </Data>";

        /// <summary>A report: <paramref name="head"/> goes before &lt;Sections&gt; (after &lt;Data&gt;), <paramref name="details"/> into the details.</summary>
        public static ReportDefinition Report(string head, string details = "", string options = "", string parameters = "")
        {
            string xml = "<Report xmlns=\"urn:simplereports:v1\" name=\"t\">"
                + "<Page size=\"A4\" margins=\"20 20 20 20\"/>" + options + parameters + Data + head
                + "<Sections><Details height=\"12\">" + details + "</Details></Sections></Report>";
            var bag = new DiagnosticBag();
            ReportDefinition? definition = ReportReader.Load(new MemoryStream(Encoding.UTF8.GetBytes(xml)), "t.report.xml", bag);
            Assert.True(definition != null && !bag.HasErrors, string.Join("\n", bag.Items));
            return definition!;
        }

        /// <summary>A Field element named <paramref name="name"/> showing <paramref name="formula"/> (escaped for XML).</summary>
        public static string Field(string name, string formula) =>
            "<Field name=\"" + name + "\" x=\"0\" y=\"0\" w=\"10\" h=\"10\" font=\"Liberation Sans\" value=\"" + System.Security.SecurityElement.Escape(formula) + "\"/>";

        /// <summary>All columns of table t, no rows.</summary>
        public static RowSource Empty => RowSource.FromCsv("t.g,t.h,t.s,t.n,t.m,t.c,t.b,t.d,t.dt\n");

        public static RowSource Json(string json) => RowSource.FromJson(json.Replace('\'', '"'));

        public static ReportRun? Execute(ReportDefinition definition, IDataProvider provider, out DiagnosticBag diagnostics,
            string? recordSelection = null, IDictionary<string, object?>? parameters = null, int rowLimit = DataRequest.DefaultRowLimit)
        {
            diagnostics = new DiagnosticBag();
            var request = new RunRequest(German, Now, parameters ?? new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase), recordSelection,
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
            return ReportRun.Execute(definition, request, provider, rowLimit, diagnostics, CancellationToken.None);
        }

        public static ReportRun Execute(ReportDefinition definition, RowSource rows, string? recordSelection = null, IDictionary<string, object?>? parameters = null)
        {
            ReportRun? run = Execute(definition, new InMemoryDataProvider(rows), out DiagnosticBag bag, recordSelection, parameters);
            Assert.True(run != null && !bag.HasErrors, string.Join("\n", bag.Items));
            return run!;
        }

        /// <summary>The value of field element <paramref name="name"/> on each row, as filter-literal text.</summary>
        public static List<string> Column(ReportRun run, string name)
        {
            CompiledField field = run.Fields.Single(f => f.Key.Name == name).Value;
            var result = new List<string>();
            for (int i = 0; i < run.Rows.Count; i++) result.Add(FilterNode.Literal(field.Evaluator(run.Context(i, 1, 1))));
            return result;
        }

        /// <summary>A canonical text of a row set: one line per row, values as literals with their kind.</summary>
        public static string Dump(RowSet rows) =>
            string.Join("\n", rows.Rows.Select(r => string.Join(" | ", r.Select(v => v.Kind + ":" + FilterNode.Literal(v)))));

        /// <summary>Records the request, then serves <paramref name="rows"/> (pushing nothing).</summary>
        public sealed class CapturingProvider : IDataProvider
        {
            private readonly IDataProvider _inner;

            public CapturingProvider(RowSource rows) { _inner = new InMemoryDataProvider(rows); }

            public DataRequest? Request { get; private set; }

            public FetchResult Fetch(DataRequest request, CancellationToken cancellationToken)
            {
                Request = request;
                return _inner.Fetch(request, cancellationToken);
            }
        }
    }
}
