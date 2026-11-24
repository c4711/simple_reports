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
using SimpleReports.PageModel;
using SimpleReports.Processing;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.Core.Tests.Engine
{
    /// <summary>
    /// Synthetic reports for the band processor tests (WP7): a main report over orders <c>o</c> and subreports over
    /// positions <c>p</c>, with providers that record the requests they get.
    /// </summary>
    internal static class EngineKit
    {
        public static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
        public static readonly DateTime Now = new DateTime(2026, 11, 24, 9, 0, 0);

        public const string OrdersData = @"
  <Data>
    <Table name=""orders"" alias=""o"">
      <Field name=""id"" type=""number""/>
      <Field name=""cust"" type=""string""/>
      <Field name=""amount"" type=""number""/>
    </Table>
  </Data>";

        public const string PositionsData = @"
        <Data>
          <Table name=""positions"" alias=""p"">
            <Field name=""order"" type=""number""/>
            <Field name=""art"" type=""string""/>
            <Field name=""qty"" type=""number""/>
          </Table>
        </Data>";

        /// <summary>Orders 1..5 of customers A (1, 2), B (3, 4) and C (5).</summary>
        public static readonly string Orders =
            "[{'o.id':1,'o.cust':'A','o.amount':10},{'o.id':2,'o.cust':'A','o.amount':20},{'o.id':3,'o.cust':'B','o.amount':5},"
            + "{'o.id':4,'o.cust':'B','o.amount':7},{'o.id':5,'o.cust':'C','o.amount':1}]";

        /// <summary>Positions of orders 1 (x, y, z), 3 (u) and 4 (v, w); none for 2 and 5; one of an unknown order 9.</summary>
        public static readonly string Positions =
            "[{'p.order':1,'p.art':'x','p.qty':1},{'p.order':3,'p.art':'u','p.qty':4},{'p.order':1,'p.art':'y','p.qty':2},"
            + "{'p.order':4,'p.art':'v','p.qty':5},{'p.order':1,'p.art':'z','p.qty':3},{'p.order':9,'p.art':'q','p.qty':9},{'p.order':4,'p.art':'w','p.qty':6}]";

        public static RowSource Json(string json) => RowSource.FromJson(json.Replace('\'', '"'));

        /// <summary>A main report over the orders: <paramref name="head"/> after &lt;Data&gt;, <paramref name="sections"/> inside &lt;Sections&gt;.</summary>
        public static string Report(string head, string sections, string page = @"<Page size=""A4"" margins=""20 20 20 20""/>") =>
            "<Report xmlns=\"urn:simplereports:v1\" name=\"r\">" + page + OrdersData + head + "<Sections>" + sections + "</Sections></Report>";

        /// <summary>A field element named <paramref name="name"/> (XML-escaped formula).</summary>
        public static string Field(string name, string formula, double x = 0, double y = 0, double w = 60, double h = 12, string extra = "", string inner = "") =>
            "<Field name=\"" + name + "\" x=\"" + Num(x) + "\" y=\"" + Num(y) + "\" w=\"" + Num(w) + "\" h=\"" + Num(h) + "\" font=\"Liberation Sans\" size=\"10\" value=\""
            + System.Security.SecurityElement.Escape(formula) + "\" " + extra + (inner.Length == 0 ? "/>" : ">" + inner + "</Field>");

        public static string Num(double v) => v.ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// A subreport over the positions linked by order id (<c>{o.id}</c> → <c>Pm-o.id</c> → <c>{p.order}</c>).
        /// <paramref name="head"/> goes after the selection, <paramref name="sections"/> into its &lt;Sections&gt;.
        /// </summary>
        public static string Subreport(string sections, string head = "", string attributes = "", string selection = "{p.order} = {?Pm-o.id}",
            double x = 100, double y = 0, double w = 300, double h = 12, string name = "pos") =>
            "<Subreport name=\"" + name + "\" x=\"" + Num(x) + "\" y=\"" + Num(y) + "\" w=\"" + Num(w) + "\" h=\"" + Num(h) + "\" " + attributes + ">"
            + "<SubreportLink parentField=\"{o.id}\" parameter=\"Pm-o.id\" field=\"{p.order}\"/>"
            + "<Parameters><Parameter name=\"Pm-o.id\" type=\"number\"/></Parameters>"
            + PositionsData
            + (selection.Length == 0 ? "" : "<RecordSelection>" + System.Security.SecurityElement.Escape(selection) + "</RecordSelection>")
            + head + "<Sections>" + sections + "</Sections></Subreport>";

        public static ReportDefinition Load(string xml)
        {
            var bag = new DiagnosticBag();
            ReportDefinition? definition = ReportReader.Load(new MemoryStream(Encoding.UTF8.GetBytes(xml)), "r.report.xml", bag);
            Assert.True(definition != null && !bag.HasErrors, string.Join("\n", bag.Items));
            ReportValidator.Validate(definition!, bag);
            Assert.False(bag.HasErrors, string.Join("\n", bag.Items));
            return definition!;
        }

        /// <summary>Compiles and runs the data phase and the band processor (no layout).</summary>
        public static ReportRun Run(string xml, IDataProvider provider, out List<SectionInstance> bands, IDictionary<string, object?>? parameters = null)
        {
            var bag = new DiagnosticBag();
            var request = new RunRequest(German, Now, parameters ?? new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase), null,
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
            ReportRun? run = ReportRun.Execute(Load(xml), request, provider, DataRequest.DefaultRowLimit, bag, CancellationToken.None);
            Assert.True(run != null && !bag.HasErrors, string.Join("\n", bag.Items));
            bands = run!.Bands();
            Assert.False(bag.HasErrors, string.Join("\n", bag.Items));
            return run;
        }

        /// <summary>Renders through the processor; asserts success.</summary>
        public static PageModelDocument Render(string xml, IDataProvider provider, IDictionary<string, IDataProvider>? subreports = null)
        {
            RenderResult result = TryRender(xml, provider, subreports);
            Assert.True(result.PageModel != null, string.Join("\n", result.Diagnostics));
            return result.PageModel!;
        }

        public static RenderResult TryRender(string xml, IDataProvider provider, IDictionary<string, IDataProvider>? subreports = null)
        {
            string path = Path.Combine(Path.GetTempPath(), "sr-engine-" + Guid.NewGuid().ToString("N") + ".report.xml");
            File.WriteAllText(path, xml);
            try
            {
                var processor = new ReportProcessor(new ProcessorOptions(new[] { TestPaths.Fonts }));
                ReportDefinition definition = processor.Load(path);
                var request = new RenderRequest(German, Now);
                if (subreports != null)
                    foreach (var pair in subreports) request.SubreportProviders[pair.Key] = pair.Value;
                return processor.Render(definition, request, provider, CancellationToken.None);
            }
            finally
            {
                File.Delete(path);
            }
        }

        public static ValidationResult Validate(string xml)
        {
            string path = Path.Combine(Path.GetTempPath(), "sr-engine-" + Guid.NewGuid().ToString("N") + ".report.xml");
            File.WriteAllText(path, xml);
            try
            {
                return new ReportProcessor(new ProcessorOptions(new[] { TestPaths.Fonts })).Validate(path, German);
            }
            finally
            {
                File.Delete(path);
            }
        }

        /// <summary>The texts of one page in drawing order.</summary>
        public static List<string> Texts(PageModelDocument model, int page) =>
            model.Pages[page - 1].Items.OfType<TextItem>().Select(t => t.Text).ToList();

        public static TextItem Text(PageModelDocument model, int page, string text) =>
            model.Pages[page - 1].Items.OfType<TextItem>().Single(t => t.Text == text);

        /// <summary>
        /// The value of the field element named <paramref name="name"/> for every section instance that has it, in print
        /// order, including the sections of subreport instances; nulls as "null".
        /// </summary>
        public static List<string> Values(IEnumerable<SectionInstance> bands, string name)
        {
            var result = new List<string>();
            foreach (SectionInstance instance in bands)
            {
                foreach (FieldElement field in instance.Section.Elements.OfType<FieldElement>().Where(f => f.Name == name))
                {
                    EvalContext context = instance.Records.Context(instance.Row, 1, 1);
                    Value v = instance.Records.Report.Fields[field].Evaluator(context);
                    result.Add(v.IsNull ? "null" : instance.Records.Report.Semantics.Formatter.Format(v, field.Format));
                }
                foreach (SubreportInstance sub in instance.Subreports) result.AddRange(Values(sub.Sections, name));
            }
            return result;
        }

        /// <summary>Serves rows per alias of the request's first table, recording every request.</summary>
        public sealed class Provider : IDataProvider
        {
            private readonly Dictionary<string, RowSource> _sources = new Dictionary<string, RowSource>(StringComparer.OrdinalIgnoreCase);

            public Provider(string orders, string? positions = null)
            {
                _sources["o"] = Json(orders);
                if (positions != null) _sources["p"] = Json(positions);
            }

            public List<DataRequest> Requests { get; } = new List<DataRequest>();

            public FetchResult Fetch(DataRequest request, CancellationToken cancellationToken)
            {
                Requests.Add(request);
                RowSet rows = _sources[request.Model.Tables[0].Alias].ToRowSet(request.Fields, request.RowLimit, cancellationToken);
                return new FetchResult(rows, Array.Empty<int>());
            }
        }
    }
}
