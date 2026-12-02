using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.Expressions;

namespace SimpleReports.Engine
{
    /// <summary>
    /// One render's engine work (architecture §3.1, phases 1 and the band processor of phase 2): compiles the report
    /// (<see cref="CompiledReport"/>), fetches and runs the data phase of the main report, computes its running totals,
    /// and on <see cref="Bands"/> produces the section instance stream. Subreports (spec §3.7, §7.4) are fetched once
    /// per subreport for all instances (or once per instance with <c>fetch="perInstance"</c>), sliced by the link values
    /// and run per instance, each with its own data phase and running totals.
    /// </summary>
    internal sealed class ReportRun
    {
        private readonly RunRequest _request;
        private readonly IDataProvider _provider;
        private DiagnosticBag _diagnostics;
        private CancellationToken _cancellationToken;
        private readonly Dictionary<CompiledSubreport, SubreportData> _subreports = new Dictionary<CompiledSubreport, SubreportData>();
        private List<SectionInstance>? _bands;

        private ReportRun(CompiledReport compiled, RunRequest request, IDataProvider provider, DiagnosticBag diagnostics, CancellationToken cancellationToken)
        {
            Compiled = compiled;
            _request = request;
            _provider = provider;
            _diagnostics = diagnostics;
            _cancellationToken = cancellationToken;
            Compiled.Redirect(diagnostics);
        }

        public CompiledReport Compiled { get; }

        /// <summary>The main report's rows after the data phase, with their running totals.</summary>
        public Records Main { get; private set; } = null!;

        public CrystalSemantics Semantics => Compiled.Semantics;
        public IReadOnlyList<Value[]> Rows => Main.Rows;
        public DataPhaseResult Data => Main.Data;
        public Dictionary<FieldElement, CompiledField> Fields => Compiled.Fields;

        /// <summary>The filters offered to the provider (AD13), for diagnostics and tests.</summary>
        public IReadOnlyList<FilterNode> Filters => Compiled.Request?.Filters ?? Array.Empty<FilterNode>();

        /// <summary>The request sent to the provider for the main report.</summary>
        public DataRequest? Request => Compiled.Request;

        /// <summary>The requests sent for subreports, in the order they were sent (tests, diagnostics).</summary>
        public List<(string Subreport, DataRequest Request, FetchResult Result)> SubreportFetches { get; } = new List<(string, DataRequest, FetchResult)>();

        public EvalContext Context(int row, int pageNumber, int totalPages) => Main.Context(row, pageNumber, totalPages);

        /// <summary>
        /// Sends the diagnostics of the next phase to <paramref name="diagnostics"/> and observes <paramref name="cancellationToken"/>:
        /// a run whose data phase ran for <c>RowCount</c> is laid out later by another call (architecture §10).
        /// </summary>
        public void Continue(DiagnosticBag diagnostics, CancellationToken cancellationToken)
        {
            _diagnostics = diagnostics;
            _cancellationToken = cancellationToken;
            Compiled.Redirect(diagnostics);
        }

        /// <summary>Compiles the report without data (validation, C3), including its subreports.</summary>
        public static void Check(ReportDefinition definition, CultureInfo culture, DiagnosticBag diagnostics) =>
            CompiledReport.Check(definition, culture, diagnostics);

        /// <summary>Compiles the report for one request and runs the main report's data phase and running totals. Null on errors.</summary>
        public static ReportRun? Execute(ReportDefinition definition, RunRequest request, IDataProvider provider, int rowLimit, DiagnosticBag diagnostics, CancellationToken cancellationToken)
        {
            CompiledReport? compiled = CompiledReport.Compile(definition, request, rowLimit, diagnostics);
            if (compiled == null) return null;
            var run = new ReportRun(compiled, request, provider, diagnostics, cancellationToken);
            FetchResult? fetched = run.Fetch(compiled, compiled.Request!, provider, null);
            if (fetched == null) return null;
            Records? main = run.Run(compiled, fetched.Rows, Array.Empty<Value>());
            if (main == null) return null;
            RowSet? all = run.AllRows(compiled, compiled.Request!, provider, fetched, null);
            if (all != null) Cover(compiled, all.Rows, Array.Empty<Value>());
            run.Main = main;
            return run;
        }

        /// <summary>
        /// The main report's section instances in print order, without page headers and footers (architecture §8.1),
        /// with the instances of their subreports. Errors (subreport data, formulas) go to the diagnostics.
        /// </summary>
        public List<SectionInstance> Bands()
        {
            if (_bands != null) return _bands;
            foreach (CompiledSubreport subreport in Compiled.Subreports.Values)
                if (subreport.Element.Fetch == SubreportFetch.Shared) Shared(subreport, Main);
            return _bands = BandProcessor.Sections(this, Main);
        }

        // ------------------------------------------------------------------ data

        private FetchResult? Fetch(CompiledReport report, DataRequest request, IDataProvider provider, string? subreport)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            FetchResult result;
            try
            {
                result = provider.Fetch(request, _cancellationToken);
            }
            catch (ReportException ex)
            {
                _diagnostics.AddRange(ex.Diagnostics);
                return null;
            }

            IReadOnlyList<RowField> expected = request.Fields;
            if (result.Rows.Fields.Count != expected.Count || expected.Where((f, i) => !f.Field.Equals(result.Rows.Fields[i].Field)).Any())
                throw new InvalidOperationException("The data provider returned other columns than requested.");
            if (subreport != null) SubreportFetches.Add((subreport, request, result));
            return result;
        }

        /// <summary>The data phase (architecture §6.3) and the running totals of one row set.</summary>
        private Records? Run(CompiledReport report, RowSet rows, Value[] parameters)
        {
            DataPhaseResult? data;
            try
            {
                data = report.Plan.Run(rows, () =>
                {
                    EvalContext context = report.NewContext();
                    context.Parameters = parameters;
                    return context;
                });
            }
            catch (FormulaRuntimeException ex)
            {
                _diagnostics.Error(DiagnosticCodes.FormulaRuntime, "Sort keys cannot be compared: " + ex.Message, new SourceLocation(report.Definition.FilePath, 0, 0));
                return null;
            }
            if (data == null) return null;
            var records = new Records(report, data, parameters);
            return BandProcessor.RunningTotals(records) ? records : null;
        }

        // ------------------------------------------------------------------ coverage

        /// <summary>
        /// Coverage only: the rows without the filters the provider applied, because a pushed conjunct is true on every row
        /// the provider returns. Null without conjuncts, or when there are too many rows or the read fails (a note says so).
        /// </summary>
        private RowSet? AllRows(CompiledReport report, DataRequest request, IDataProvider provider, FetchResult fetched, string? subreport)
        {
            if (report.Coverage == null || report.Plan.Conjuncts.Count == 0) return null;
            if (fetched.AppliedFilters.Count == 0) return fetched.Rows;
            try
            {
                RowSet rows = provider.Fetch(request.WithoutFilters(), _cancellationToken).Rows;
                report.Plan.ConvertNulls(rows);
                return rows;
            }
            catch (ReportException ex)
            {
                string reason = ex.Diagnostics.Count > 0 ? ex.Diagnostics[0].Message : ex.Message;
                report.Coverage.Note("The selection" + (subreport == null ? "" : " of subreport '" + subreport + "'") + " is not counted: " + reason);
                return null;
            }
        }

        private static void Cover(CompiledReport report, IReadOnlyList<Value[]> rows, Value[] parameters) =>
            report.Plan.Cover(rows, () =>
            {
                EvalContext context = report.NewContext();
                context.Parameters = parameters;
                return context;
            });

        // ------------------------------------------------------------------ subreports

        /// <summary>
        /// The instance of <paramref name="subreport"/> for the parent section printed on <paramref name="row"/> of
        /// <paramref name="parent"/>: the link values come from that row. Instances with the same link values are the same
        /// run and are made once. Null when its data or a formula failed (the diagnostics say why).
        /// </summary>
        public SubreportInstance? Instance(CompiledSubreport subreport, Records parent, int row)
        {
            SubreportData? data = Shared(subreport, parent);
            if (data == null) return null;

            EvalContext context = parent.Context(row, 0, 0);
            var values = new Value[subreport.ParentValues.Length];
            for (int i = 0; i < values.Length; i++)
                if (!parent.Report.TryEvaluate(subreport.ParentValues[i], context, out values[i])) return null;
            if (data.Instances.TryGetValue(values, out SubreportInstance? done)) return done;

            // Each link sets its parameter; the slot order is the order of the subreport's distinct link parameters.
            CompiledReport report = subreport.Report;
            var parameters = new Value[report.InstanceParameterCount];
            for (int i = 0; i < values.Length; i++)
            {
                SubreportLink link = subreport.Element.Links[i];
                parameters[report.InstanceParameterSlot(link.Parameter)] = ToParameter(values[i], report.ParameterType(link.Parameter));
            }

            IReadOnlyList<Value[]> slice;
            IReadOnlyList<Value[]>? covered = null;
            if (subreport.Element.Fetch == SubreportFetch.PerInstance)
            {
                DataRequest request = PartitionedRequest(subreport, new[] { Key(subreport, values) }.Where(k => !k.Any(v => v.IsNull)).ToList());
                FetchResult? fetched = Fetch(report, request, Provider(subreport), subreport.Element.Name);
                if (fetched == null) return null;
                report.Plan.ConvertNulls(fetched.Rows);
                slice = subreport.PartitionBy.Length == 0
                    ? fetched.Rows.Rows
                    : InstanceSlices.Create(fetched.Rows, subreport.PartitionBy, report.Semantics).Slice(Key(subreport, values));
                RowSet? all = AllRows(report, request, Provider(subreport), fetched, subreport.Element.Name);
                if (all != null)
                    covered = subreport.PartitionBy.Length == 0 ? all.Rows : InstanceSlices.Create(all, subreport.PartitionBy, report.Semantics).Slice(Key(subreport, values));
            }
            else
            {
                slice = subreport.PartitionBy.Length == 0 ? data.Rows!.Rows : data.Slices!.Slice(Key(subreport, values));
                if (data.CoveredRows != null)
                    covered = subreport.PartitionBy.Length == 0 ? data.CoveredRows.Rows : data.CoveredSlices!.Slice(Key(subreport, values));
            }
            if (covered != null) Cover(report, covered, parameters);

            Records? records = Run(report, new RowSet(data.Fields, slice), parameters);
            if (records == null) return null;
            var instance = new SubreportInstance(subreport, records, BandProcessor.Sections(this, records));
            data.Instances.Add(values, instance);
            return instance;
        }

        /// <summary>A link value converted to its parameter's type (a number field into a currency parameter, …).</summary>
        private static Value ToParameter(Value value, FieldType type)
        {
            if (value.IsNull) return value;
            try
            {
                return Value.FromObject(value.ToObject(), type);
            }
            catch (Exception ex) when (ex is FormatException || ex is InvalidCastException || ex is OverflowException)
            {
                return value;
            }
        }

        private static Value[] Key(CompiledSubreport subreport, Value[] values) => subreport.PartitionLinks.Select(i => values[i]).ToArray();

        private IDataProvider Provider(CompiledSubreport subreport) =>
            _request.SubreportProvider?.Invoke(subreport.Element.Name ?? "") ?? _provider;

        private DataRequest PartitionedRequest(CompiledSubreport subreport, IReadOnlyList<Value[]> keys)
        {
            DataRequest r = subreport.Report.Request!;
            return subreport.PartitionBy.Length == 0
                ? r
                : r.WithPartition(subreport.PartitionBy, keys);
        }

        /// <summary>The subreport's shared fetch (§7.4), made once per render on the first instance; null when it failed.</summary>
        private SubreportData? Shared(CompiledSubreport subreport, Records parent)
        {
            if (_subreports.TryGetValue(subreport, out SubreportData? data)) return data.Failed ? null : data;
            data = new SubreportData(subreport.Report.Request!.Fields);
            _subreports.Add(subreport, data);
            if (subreport.Element.Fetch == SubreportFetch.PerInstance) return data;

            // The distinct link values of all parent rows (and of the row printed without a record).
            var tuples = new List<Value[]>();
            for (int row = -1; row < parent.Rows.Count; row++)
            {
                EvalContext context = parent.Context(row, 0, 0);
                var values = new Value[subreport.ParentValues.Length];
                for (int i = 0; i < values.Length; i++)
                    if (!parent.Report.TryEvaluate(subreport.ParentValues[i], context, out values[i]))
                    {
                        data.Failed = true;
                        return null;
                    }
                tuples.Add(Key(subreport, values));
            }
            IReadOnlyList<Value[]> keys = InstanceSlices.DistinctKeys(tuples, subreport.Report.Semantics);

            DataRequest request = PartitionedRequest(subreport, keys);
            FetchResult? fetched = Fetch(subreport.Report, request, Provider(subreport), subreport.Element.Name);
            if (fetched == null)
            {
                data.Failed = true;
                return null;
            }
            subreport.Report.Plan.ConvertNulls(fetched.Rows);
            data.Rows = fetched.Rows;
            if (subreport.PartitionBy.Length > 0) data.Slices = InstanceSlices.Create(fetched.Rows, subreport.PartitionBy, subreport.Report.Semantics);
            data.CoveredRows = AllRows(subreport.Report, request, Provider(subreport), fetched, subreport.Element.Name);
            if (data.CoveredRows != null && subreport.PartitionBy.Length > 0)
                data.CoveredSlices = InstanceSlices.Create(data.CoveredRows, subreport.PartitionBy, subreport.Report.Semantics);
            return data;
        }

        private sealed class SubreportData
        {
            public SubreportData(IReadOnlyList<RowField> fields) { Fields = fields; }

            public IReadOnlyList<RowField> Fields { get; }
            public bool Failed { get; set; }

            /// <summary>The shared fetch; null with perInstance.</summary>
            public RowSet? Rows { get; set; }

            public InstanceSlices? Slices { get; set; }

            /// <summary>Coverage only: the rows the selection's conjuncts are counted on.</summary>
            public RowSet? CoveredRows { get; set; }

            public InstanceSlices? CoveredSlices { get; set; }

            /// <summary>Instances by their exact link values (a parameter can print, so "ABC" and "abc" are two runs).</summary>
            public Dictionary<Value[], SubreportInstance> Instances { get; } = new Dictionary<Value[], SubreportInstance>(ExactTupleComparer.Instance);
        }

        /// <summary>Tuples equal when every value has the same kind and the same content (strings ordinal).</summary>
        private sealed class ExactTupleComparer : IEqualityComparer<Value[]>
        {
            public static readonly ExactTupleComparer Instance = new ExactTupleComparer();

            public bool Equals(Value[]? x, Value[]? y)
            {
                if (x == null || y == null || x.Length != y.Length) return false;
                for (int i = 0; i < x.Length; i++)
                    if (x[i].Kind != y[i].Kind || !Equals(x[i].ToObject(), y[i].ToObject())) return false;
                return true;
            }

            public int GetHashCode(Value[] obj)
            {
                unchecked
                {
                    int hash = 17;
                    foreach (Value v in obj) hash = hash * 31 + ((int)v.Kind * 397 ^ (v.ToObject()?.GetHashCode() ?? 0));
                    return hash;
                }
            }
        }
    }
}
