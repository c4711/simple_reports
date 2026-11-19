using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.Expressions;
using SimpleReports.Processing;
using SortKey = SimpleReports.Data.SortKey;

namespace SimpleReports.Engine
{
    /// <summary>A section to print, with the row it is evaluated on (-1: no row).</summary>
    internal readonly struct SectionInstance
    {
        public SectionInstance(SectionDefinition section, int row)
        {
            Section = section;
            Row = row;
        }

        public SectionDefinition Section { get; }
        public int Row { get; }
    }

    /// <summary>A compiled Field element.</summary>
    internal sealed class CompiledField
    {
        public CompiledField(Evaluator evaluator, bool usesTotalPageCount)
        {
            Evaluator = evaluator;
            UsesTotalPageCount = usesTotalPageCount;
        }

        public Evaluator Evaluator { get; }
        public bool UsesTotalPageCount { get; }
    }

    /// <summary>
    /// One render's compile and data phase (architecture §3.1, phase 1) plus the band processor
    /// (§8.1). Phase 0b spike: one flat row set, groups on any change, no summaries or running totals.
    /// </summary>
    internal sealed class ReportRun
    {
        private readonly ReportDefinition _definition;
        private readonly DiagnosticBag _diagnostics;

        private ReportRun(ReportDefinition definition, DiagnosticBag diagnostics, CrystalSemantics semantics)
        {
            _definition = definition;
            _diagnostics = diagnostics;
            Semantics = semantics;
        }

        public CrystalSemantics Semantics { get; }
        public CultureInfo Culture => Semantics.Formatter.Culture;
        public IReadOnlyList<Value[]> Rows { get; private set; } = Array.Empty<Value[]>();
        public Dictionary<FieldElement, CompiledField> Fields { get; } = new Dictionary<FieldElement, CompiledField>();
        public DateTime Now { get; private set; }
        public int ColumnCount { get; private set; }

        private readonly List<Evaluator> _groupKeys = new List<Evaluator>();
        private readonly List<(Evaluator Key, bool Descending)> _sortKeys = new List<(Evaluator, bool)>();
        private Evaluator? _selection;
        private Node? _selectionNode;
        private Dictionary<string, Value> _parameters = new Dictionary<string, Value>(StringComparer.OrdinalIgnoreCase);
        private DataRequest? _request;

        /// <summary>Compiles the report for one request and runs the data phase. Returns null on errors.</summary>
        public static ReportRun? Execute(ReportDefinition definition, RenderRequest request, IDataProvider provider, int rowLimit, DiagnosticBag diagnostics, CancellationToken cancellationToken)
        {
            CultureInfo culture = definition.Culture != null ? CultureInfo.GetCultureInfo(definition.Culture) : request.Culture;
            var run = new ReportRun(definition, diagnostics, new CrystalSemantics(culture, definition.Options.CaseInsensitiveStrings));
            run.Now = request.Now;
            if (!run.Compile(request, rowLimit)) return null;
            if (!run.Fetch(provider, cancellationToken)) return null;
            return run;
        }

        // ------------------------------------------------------------------ compile

        private bool Compile(RenderRequest request, int rowLimit)
        {
            BindParameters(request);

            // Parse every formula first so the used fields are known before columns are assigned.
            var parsed = new List<(Node Node, FormulaSource Source, Action<Evaluator> Store)>();

            FormulaSource? selection = _definition.RecordSelection;
            if (request.RecordSelection != null)
                selection = request.RecordSelection.Trim().Length == 0 ? null : new FormulaSource(request.RecordSelection, new SourceLocation("RecordSelection", 1, 1));
            if (selection != null)
            {
                _selectionNode = FormulaCompiler.TryParse(selection.Text, selection.Location, _diagnostics);
                if (_selectionNode != null) parsed.Add((_selectionNode, selection, e => _selection = e));
            }

            foreach (GroupDefinition group in _definition.Groups)
            {
                Node? node = FormulaCompiler.TryParse(group.On.Text, group.On.Location, _diagnostics);
                if (node != null) parsed.Add((node, group.On, e => _groupKeys.Add(e)));
            }

            foreach (SortDefinition sort in _definition.Sort)
            {
                Node? node = FormulaCompiler.TryParse(sort.Field.Text, sort.Field.Location, _diagnostics);
                bool descending = sort.Descending;
                if (node != null) parsed.Add((node, sort.Field, e => _sortKeys.Add((e, descending))));
            }

            var fieldNodes = new Dictionary<FieldElement, Node>();
            foreach (SectionDefinition section in _definition.Sections)
                foreach (FieldElement field in section.Elements.OfType<FieldElement>())
                {
                    Node? node = FormulaCompiler.TryParse(field.Value.Text, field.Value.Location, _diagnostics);
                    if (node == null) continue;
                    fieldNodes.Add(field, node);
                    FieldElement f = field;
                    Node n = node;
                    parsed.Add((node, field.Value, e => Fields.Add(f, new CompiledField(e, FormulaCompiler.UsesTotalPageCount(n)))));
                }

            if (_diagnostics.HasErrors) return false;

            // Used fields → the request model (tables in model order, fields in table order).
            var used = new HashSet<FieldRef>();
            foreach (var p in parsed)
                foreach (var (field, _) in FormulaCompiler.FieldsOf(p.Node))
                    if (_definition.Data.FindField(field) != null) used.Add(field);

            var tables = new List<TableDefinition>();
            foreach (TableDefinition table in _definition.Data.Tables)
            {
                var fields = table.Fields.Where(f => used.Contains(new FieldRef(table.Alias, f.Name))).ToArray();
                tables.Add(new TableDefinition(table.Name, table.Alias, fields));
            }
            var model = new DataModel(tables, _definition.Data.Links);

            var columns = new Dictionary<FieldRef, int>();
            int index = 0;
            foreach (TableDefinition table in tables)
                foreach (FieldDefinition f in table.Fields)
                    columns.Add(new FieldRef(table.Alias, f.Name), index++);
            ColumnCount = index;

            var compiler = new FormulaCompiler(_definition.Data, columns, _parameters, Semantics);
            foreach (var p in parsed)
            {
                Evaluator? evaluator = compiler.Compile(p.Node, p.Source.Location, _diagnostics);
                if (evaluator != null) p.Store(evaluator);
            }
            if (_diagnostics.HasErrors) return false;

            IReadOnlyList<FilterNode> filters = _selectionNode == null
                ? Array.Empty<FilterNode>()
                : SelectionTranslator.Translate(_selectionNode, _parameters);

            // Offered to the provider as ORDER BY when the keys are plain fields (AD6: the engine sorts anyway).
            var sortKeys = new List<SortKey>();
            var keyNodes = _definition.Groups.Select(g => (g.On, g.Descending)).Concat(_definition.Sort.Select(s => (On: s.Field, s.Descending)));
            foreach (var (on, descending) in keyNodes)
            {
                Node? node = FormulaCompiler.TryParse(on.Text, on.Location, new DiagnosticBag());
                if (node is FieldNode fieldNode) sortKeys.Add(new SortKey(fieldNode.Field, descending));
                else
                {
                    sortKeys.Clear();
                    break;
                }
            }

            var replacements = new Dictionary<string, string>(request.TableReplacements, StringComparer.OrdinalIgnoreCase);
            _request = new DataRequest(model, replacements, filters, sortKeys, rowLimit);
            return true;
        }

        private void BindParameters(RenderRequest request)
        {
            foreach (string name in request.Parameters.Keys)
                if (!_definition.Parameters.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
                    _diagnostics.Error("SR1104", "The report has no parameter '" + name + "'.", new SourceLocation(_definition.FilePath, 0, 0));

            foreach (ParameterDefinition p in _definition.Parameters)
            {
                try
                {
                    if (request.Parameters.TryGetValue(p.Name, out object? value))
                        _parameters[p.Name] = Value.FromObject(value, p.Type);
                    else if (p.DefaultValue != null)
                        _parameters[p.Name] = Value.FromObject(ParseInvariant(p.DefaultValue, p.Type), p.Type);
                    else
                        _diagnostics.Error("SR1103", "Parameter '" + p.Name + "' has no value and no default.", p.Location);
                }
                catch (Exception ex) when (ex is FormatException || ex is InvalidCastException || ex is OverflowException)
                {
                    _diagnostics.Error("SR1105", "Parameter '" + p.Name + "' cannot be converted to " + p.Type.ToString().ToLowerInvariant() + ": " + ex.Message, p.Location);
                }
            }
        }

        private static object ParseInvariant(string text, FieldType type)
        {
            switch (type)
            {
                case FieldType.Number: return double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
                case FieldType.Currency: return decimal.Parse(text, NumberStyles.Number, CultureInfo.InvariantCulture);
                case FieldType.Boolean: return bool.Parse(text);
                case FieldType.Date:
                case FieldType.DateTime: return DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.None);
                case FieldType.Time: return TimeSpan.Parse(text, CultureInfo.InvariantCulture);
                default: return text;
            }
        }

        // ------------------------------------------------------------------ data phase

        private bool Fetch(IDataProvider provider, CancellationToken cancellationToken)
        {
            DataRequest request = _request!;
            FetchResult result;
            try
            {
                result = provider.Fetch(request, cancellationToken);
            }
            catch (ReportException ex)
            {
                _diagnostics.AddRange(ex.Diagnostics);
                return false;
            }

            IReadOnlyList<RowField> expected = request.Fields;
            if (result.Rows.Fields.Count != expected.Count || expected.Where((f, i) => !f.Field.Equals(result.Rows.Fields[i].Field)).Any())
                throw new InvalidOperationException("The data provider returned other columns than requested.");

            var context = new EvalContext { Now = Now };
            var rows = new List<Value[]>(result.Rows.Rows.Count);
            int record = 0;
            foreach (Value[] row in result.Rows.Rows)
            {
                record++;
                if (_selection != null)
                {
                    // AD33: the whole selection is always re-checked in memory; null counts as false.
                    context.Row = row;
                    context.RecordNumber = record;
                    Value keep;
                    if (!TryEvaluate(_selection, context, out keep)) return false;
                    if (keep.IsNull || keep.Kind != ValueKind.Boolean || !keep.AsBoolean) continue;
                }
                rows.Add(row);
            }

            // AD6: stable in-memory sort, group keys first, then the record sort.
            var keys = _groupKeys.Select((k, i) => (Key: k, _definition.Groups[i].Descending)).Concat(_sortKeys).ToArray();
            if (keys.Length > 0)
            {
                var keyed = new List<(Value[] Row, Value[] Keys, int Index)>(rows.Count);
                for (int i = 0; i < rows.Count; i++)
                {
                    context.Row = rows[i];
                    context.RecordNumber = i + 1;
                    var values = new Value[keys.Length];
                    for (int k = 0; k < keys.Length; k++)
                        if (!TryEvaluate(keys[k].Key, context, out values[k])) return false;
                    keyed.Add((rows[i], values, i));
                }

                try
                {
                    keyed.Sort((a, b) =>
                    {
                        for (int k = 0; k < keys.Length; k++)
                        {
                            int c = Semantics.SortCompare(a.Keys[k], b.Keys[k]);
                            if (c != 0) return keys[k].Descending ? -c : c;
                        }
                        return a.Index.CompareTo(b.Index);
                    });
                }
                catch (InvalidOperationException ex) when (ex.InnerException is FormulaRuntimeException inner)
                {
                    _diagnostics.Error("SR2501", "Sort keys cannot be compared: " + inner.Message, new SourceLocation(_definition.FilePath, 0, 0));
                    return false;
                }
                rows = keyed.Select(k => k.Row).ToList();
            }

            Rows = rows;
            return true;
        }

        public bool TryEvaluate(Evaluator evaluator, EvalContext context, out Value value)
        {
            try
            {
                value = evaluator(context);
                return true;
            }
            catch (FormulaRuntimeException ex)
            {
                _diagnostics.Error("SR2501", ex.Message + " (record " + context.RecordNumber.ToString(CultureInfo.InvariantCulture) + ")",
                    new SourceLocation(_definition.FilePath, 0, 0));
                value = Value.Null;
                return false;
            }
        }

        // ------------------------------------------------------------------ band processor

        /// <summary>Section instances in print order, without page headers and footers (architecture §8.1).</summary>
        public List<SectionInstance> Bands()
        {
            var result = new List<SectionInstance>();
            IReadOnlyList<GroupDefinition> groups = _definition.Groups;
            int count = Rows.Count;

            void Emit(SectionKind kind, string? group, int row)
            {
                foreach (SectionDefinition s in _definition.Sections)
                    if (s.Kind == kind && s.Group == group) result.Add(new SectionInstance(s, row));
            }

            Emit(SectionKind.ReportHeader, null, count > 0 ? 0 : -1);

            var context = new EvalContext { Now = Now };
            Value[]? previousKeys = null;
            for (int i = 0; i < count; i++)
            {
                context.Row = Rows[i];
                context.RecordNumber = i + 1;
                var keys = new Value[groups.Count];
                for (int g = 0; g < groups.Count; g++)
                    if (!TryEvaluate(_groupKeys[g], context, out keys[g])) return result;

                int changed = 0;
                if (previousKeys != null)
                {
                    changed = groups.Count;
                    for (int g = 0; g < groups.Count; g++)
                        if (Semantics.SortCompare(previousKeys[g], keys[g]) != 0)
                        {
                            changed = g;
                            break;
                        }
                    for (int g = groups.Count - 1; g >= changed; g--) Emit(SectionKind.GroupFooter, groups[g].Name, i - 1);
                }
                for (int g = changed; g < groups.Count; g++) Emit(SectionKind.GroupHeader, groups[g].Name, i);
                Emit(SectionKind.Details, null, i);
                previousKeys = keys;
            }
            if (count > 0)
                for (int g = groups.Count - 1; g >= 0; g--) Emit(SectionKind.GroupFooter, groups[g].Name, count - 1);

            Emit(SectionKind.ReportFooter, null, count > 0 ? count - 1 : -1);
            return result;
        }
    }
}
