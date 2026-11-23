using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.Expressions;
using SortKey = SimpleReports.Data.SortKey;

namespace SimpleReports.Engine
{
    /// <summary>A section to print, with the row it is evaluated on (-1: no row).</summary>
    internal sealed class SectionInstance
    {
        public SectionInstance(SectionDefinition section, int row, int level, bool firstOfGroup)
        {
            Section = section;
            Row = row;
            Level = level;
            FirstOfGroup = firstOfGroup;
        }

        public SectionDefinition Section { get; }
        public int Row { get; }

        /// <summary>Group index for group headers and footers, otherwise -1.</summary>
        public int Level { get; }

        /// <summary>The first header subsection of a group instance.</summary>
        public bool FirstOfGroup { get; }

        /// <summary>For <see cref="FirstOfGroup"/>: index of the group instance's last section instance.</summary>
        public int GroupEnd { get; set; } = -1;
    }

    /// <summary>The per-render inputs the engine needs (built by Processing from a RenderRequest).</summary>
    internal sealed class RunRequest
    {
        public RunRequest(CultureInfo culture, DateTime now, IDictionary<string, object?> parameters, string? recordSelection, IDictionary<string, string> tableReplacements)
        {
            Culture = culture;
            Now = now;
            Parameters = parameters;
            RecordSelection = recordSelection;
            TableReplacements = tableReplacements;
        }

        public CultureInfo Culture { get; }
        public DateTime Now { get; }
        public IDictionary<string, object?> Parameters { get; }
        public string? RecordSelection { get; }
        public IDictionary<string, string> TableReplacements { get; }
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
    /// One render's compile and data phase (architecture §3.1, phase 1) plus the band processor (§8.1):
    /// formulas, summaries (AD20) and running totals precomputed over the sorted rows.
    /// </summary>
    internal sealed class ReportRun : BindScope, IRunState
    {
        private readonly ReportDefinition _definition;
        private readonly DiagnosticBag _diagnostics;

        private readonly Dictionary<string, Value> _parameters = new Dictionary<string, Value>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<FieldRef, int> _columns = new Dictionary<FieldRef, int>();
        private readonly Dictionary<FieldRef, FieldType> _columnTypes = new Dictionary<FieldRef, FieldType>();
        private readonly Dictionary<string, FormulaDefinition> _formulaDefinitions = new Dictionary<string, FormulaDefinition>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Node?> _formulaNodes = new Dictionary<string, Node?>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, CompiledFormula> _formulas = new Dictionary<string, CompiledFormula>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _compiling = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private readonly List<Evaluator> _groupKeys = new List<Evaluator>();
        private readonly List<FieldRef?> _groupFields = new List<FieldRef?>();
        private readonly List<(Evaluator Key, bool Descending)> _sortKeys = new List<(Evaluator, bool)>();
        private Evaluator? _selection;
        private Node? _selectionNode;
        private DataRequest? _request;
        private FormulaCompiler? _compiler;

        private readonly List<SummarySpec> _summaries = new List<SummarySpec>();
        private readonly Dictionary<string, int> _summaryKeys = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly List<RunningTotalSpec> _runningTotals = new List<RunningTotalSpec>();

        /// <summary>groupStart[level][row]: row starts a new instance of the group at that level.</summary>
        private bool[][] _groupStart = Array.Empty<bool[]>();

        /// <summary>Compile only (validation): parameters without a value are null instead of an error.</summary>
        private bool _validationOnly;

        private readonly Dictionary<string, CompiledFormula> _declaredSummaries = new Dictionary<string, CompiledFormula>(StringComparer.OrdinalIgnoreCase);

        private ReportRun(ReportDefinition definition, DiagnosticBag diagnostics, CrystalSemantics semantics)
        {
            _definition = definition;
            _diagnostics = diagnostics;
            Semantics = semantics;
        }

        public CrystalSemantics Semantics { get; }
        public IReadOnlyList<Value[]> Rows { get; private set; } = Array.Empty<Value[]>();
        public Dictionary<FieldElement, CompiledField> Fields { get; } = new Dictionary<FieldElement, CompiledField>();

        /// <summary>Compiled conditional formulas of sections and elements, keyed by their source.</summary>
        public Dictionary<FormulaSource, Evaluator> Conditions { get; } = new Dictionary<FormulaSource, Evaluator>();

        public DateTime Now { get; private set; }
        public int ColumnCount { get; private set; }

        /// <summary>
        /// Compiles the report without data (validation, C3): binds and checks every formula of the report and its
        /// subreports. Parameters without a value are null here.
        /// </summary>
        public static void Check(ReportDefinition definition, CultureInfo culture, DiagnosticBag diagnostics)
        {
            CultureInfo effective = definition.Culture != null ? CultureInfo.GetCultureInfo(definition.Culture) : culture;
            var run = new ReportRun(definition, diagnostics, CreateSemantics(effective, definition.Options)) { _validationOnly = true };
            var request = new RunRequest(effective, new DateTime(2000, 1, 1), new Dictionary<string, object?>(), null, new Dictionary<string, string>());
            run.Compile(request, int.MaxValue);
            if (run._compiler != null)
            {
                // Formulas nobody refers to are still checked.
                var errors = new List<Diagnostic>();
                foreach (FormulaDefinition formula in definition.Formulas)
                    run.Formula(formula.Name, formula.Text.Location, errors);
                diagnostics.AddRange(errors.Distinct());
            }

            foreach (SectionDefinition section in definition.Sections)
                foreach (SubreportElement subreport in section.Elements.OfType<SubreportElement>())
                {
                    foreach (SubreportLink link in subreport.Links)
                    {
                        CheckLinkField(definition, link.ParentField, diagnostics);
                        if (link.Field != null) CheckLinkField(subreport.Report, link.Field, diagnostics);
                    }
                    Check(subreport.Report, effective, diagnostics);
                }
        }

        private static void CheckLinkField(ReportDefinition scope, FormulaSource source, DiagnosticBag diagnostics)
        {
            if (FormulaCompiler.TryParse(source.Text, source.Location, diagnostics) is FieldNode field && scope.Data.FindField(field.Field) == null)
            {
                string? suggestion = Suggest(scope, field.Field);
                diagnostics.Error(DiagnosticCodes.UnknownField, "Unknown field " + field.Field + " in subreport link." + (suggestion == null ? "" : " Did you mean " + suggestion + "?"),
                    source.Location.Offset(field.Position), suggestion);
            }
        }

        /// <summary>Compiles the report for one request and runs the data phase. Returns null on errors.</summary>
        public static ReportRun? Execute(ReportDefinition definition, RunRequest request, IDataProvider provider, int rowLimit, DiagnosticBag diagnostics, CancellationToken cancellationToken)
        {
            CultureInfo culture = definition.Culture != null ? CultureInfo.GetCultureInfo(definition.Culture) : request.Culture;
            var run = new ReportRun(definition, diagnostics, CreateSemantics(culture, definition.Options));
            run.Now = request.Now;
            if (!run.Compile(request, rowLimit)) return null;
            if (!run.Fetch(provider, cancellationToken)) return null;
            if (!run.Precompute()) return null;
            return run;
        }

        private static CrystalSemantics CreateSemantics(CultureInfo culture, ReportOptions options) =>
            new CrystalSemantics(culture, options.CaseInsensitiveStrings, options.ConvertOtherNullsToDefault);

        public EvalContext Context(int row, int pageNumber, int totalPages) => new EvalContext
        {
            Row = row >= 0 && row < Rows.Count ? Rows[row] : NullRow,
            RowIndex = row >= 0 && row < Rows.Count ? row : -1,
            Rows = Rows,
            RecordNumber = row + 1,
            PageNumber = pageNumber,
            TotalPageCount = totalPages,
            Now = Now,
            State = this,
            PageNofMFormat = Semantics.Formatter.Culture.TwoLetterISOLanguageName == "de" ? "Seite {0} von {1}" : "Page {0} of {1}",
        };

        private Value[]? _nullRow;

        /// <summary>The row for sections printed without a record: nulls (or defaults with "convert null to default").</summary>
        private Value[] NullRow => _nullRow ?? (_nullRow = new Value[ColumnCount]);

        // ------------------------------------------------------------------ compile

        private bool Compile(RunRequest request, int rowLimit)
        {
            BindParameters(request);
            foreach (FormulaDefinition f in _definition.Formulas) _formulaDefinitions[f.Name] = f;

            // Parse every formula first so the used fields are known before columns are assigned.
            var parsed = new List<(Node Node, FormulaSource Source, Action<CompiledFormula> Store)>();
            void Add(FormulaSource source, Action<CompiledFormula> store)
            {
                Node? node = FormulaCompiler.TryParse(source.Text, source.Location, _diagnostics);
                if (node != null) parsed.Add((node, source, store));
            }

            FormulaSource? selection = _definition.RecordSelection;
            if (request.RecordSelection != null)
                selection = request.RecordSelection.Trim().Length == 0 ? null : new FormulaSource(request.RecordSelection, new SourceLocation("RecordSelection", 1, 1));
            if (selection != null)
            {
                _selectionNode = FormulaCompiler.TryParse(selection.Text, selection.Location, _diagnostics);
                if (_selectionNode != null) parsed.Add((_selectionNode, selection, e => _selection = e.Evaluate));
            }

            // Running totals first, so formulas that refer to them know their types.
            foreach (RunningTotalDefinition rt in _definition.RunningTotals)
            {
                var spec = new RunningTotalSpec(rt);
                _runningTotals.Add(spec);
                Add(rt.Of, e =>
                {
                    spec.Of = e.Evaluate;
                    spec.Type = RunningTotalType(rt.Function, e.Type);
                });
                if (rt.EvaluateArgument != null) Add(rt.EvaluateArgument, e => spec.EvaluateBy = e.Evaluate);
                if (rt.ResetArgument != null) Add(rt.ResetArgument, e => spec.ResetBy = e.Evaluate);
            }

            foreach (GroupDefinition group in _definition.Groups)
                Add(group.On, e => _groupKeys.Add(e.Evaluate));
            foreach (SortDefinition sort in _definition.Sort)
            {
                bool descending = sort.Descending;
                Add(sort.Field, e => _sortKeys.Add((e.Evaluate, descending)));
            }

            foreach (SectionDefinition section in _definition.Sections)
            {
                foreach (FormulaSource c in section.Options.Conditionals.Formulas.Values)
                {
                    FormulaSource source = c;
                    Add(source, e => Conditions[source] = e.Evaluate);
                }
                foreach (ReportElement element in section.Elements)
                {
                    foreach (FormulaSource c in element.Options.Conditionals.Formulas.Values)
                    {
                        FormulaSource source = c;
                        Add(source, e => Conditions[source] = e.Evaluate);
                    }
                    if (element is FieldElement field)
                    {
                        Node? node = FormulaCompiler.TryParse(field.Value.Text, field.Value.Location, _diagnostics);
                        if (node == null) continue;
                        parsed.Add((node, field.Value, e => Fields.Add(field, new CompiledField(e.Evaluate, e.UsesTotalPageCount))));
                    }
                }
            }

            // Declared summaries are compiled when a formula refers to them; their fields count as used.
            var summaryNodes = new List<Node>();
            foreach (SummaryDefinition summary in _definition.Summaries)
            {
                Node? node = FormulaCompiler.TryParse(summary.Of.Text, summary.Of.Location, _diagnostics);
                if (node != null) summaryNodes.Add(node);
            }

            if (_diagnostics.HasErrors) return false;

            // Used fields, following formula references → the request model (tables in model order, fields in table order).
            var used = new HashSet<FieldRef>();
            var seenFormulas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pending = new Stack<Node>(parsed.Select(p => p.Node).Concat(summaryNodes));
            while (pending.Count > 0)
            {
                Node node = pending.Pop();
                foreach (Node d in FormulaCompiler.Descendants(node))
                {
                    if (d is FieldNode f && _definition.Data.FindField(f.Field) != null) used.Add(f.Field);
                    else if (d is FormulaRefNode r && seenFormulas.Add(r.Name) && FormulaNode(r.Name) is Node target) pending.Push(target);
                }
            }
            if (_diagnostics.HasErrors) return false;

            // Validation checks every formula, so every declared field is available.
            if (_validationOnly)
                foreach (TableDefinition table in _definition.Data.Tables)
                    foreach (FieldDefinition f in table.Fields)
                        used.Add(new FieldRef(table.Alias, f.Name));

            var tables = new List<TableDefinition>();
            foreach (TableDefinition table in _definition.Data.Tables)
            {
                var fields = table.Fields.Where(f => used.Contains(new FieldRef(table.Alias, f.Name))).ToArray();
                tables.Add(new TableDefinition(table.Name, table.Alias, fields));
            }
            var model = new DataModel(tables, _definition.Data.Links);

            int index = 0;
            foreach (TableDefinition table in tables)
                foreach (FieldDefinition f in table.Fields)
                {
                    _columns.Add(new FieldRef(table.Alias, f.Name), index++);
                    _columnTypes.Add(new FieldRef(table.Alias, f.Name), f.Type);
                }
            ColumnCount = index;

            foreach (GroupDefinition group in _definition.Groups)
            {
                Node? node = FormulaCompiler.TryParse(group.On.Text, group.On.Location, new DiagnosticBag());
                _groupFields.Add(node is FieldNode fn ? fn.Field : null);
            }

            _compiler = new FormulaCompiler(this, Semantics);
            foreach (var p in parsed)
            {
                CompiledFormula? compiled = _compiler.Compile(p.Node, p.Source.Location, _diagnostics);
                if (compiled != null) p.Store(compiled);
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

        private Node? FormulaNode(string name)
        {
            if (_formulaNodes.TryGetValue(name, out Node? node)) return node;
            node = _formulaDefinitions.TryGetValue(name, out FormulaDefinition? def)
                ? FormulaCompiler.TryParse(def!.Text.Text, def.Text.Location, _diagnostics)
                : null;
            _formulaNodes[name] = node;
            return node;
        }

        private void BindParameters(RunRequest request)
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
                    else if (_validationOnly)
                        _parameters[p.Name] = Value.Null;
                    else
                        _diagnostics.Error(DiagnosticCodes.ParameterWithoutValue, "Parameter '" + p.Name + "' has no value and no default.", p.Location);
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

        // ------------------------------------------------------------------ BindScope

        public override bool TryGetColumn(FieldRef field, out int index, out FieldType type)
        {
            type = FieldType.String;
            return _columns.TryGetValue(field, out index) && _columnTypes.TryGetValue(field, out type);
        }

        public override bool TryGetParameter(string name, out Value value, out FieldType type)
        {
            ParameterDefinition? p = _definition.Parameters.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
            type = p?.Type ?? FieldType.String;
            return _parameters.TryGetValue(name, out value);
        }

        /// <summary>Deepest chain of formula references (T-SEC-02: no stack overflow).</summary>
        private const int MaxFormulaNesting = 64;

        public override CompiledFormula? Formula(string name, SourceLocation location, List<Diagnostic> errors)
        {
            if (_formulas.TryGetValue(name, out CompiledFormula? done)) return done;
            if (!_formulaDefinitions.TryGetValue(name, out FormulaDefinition? def)) return null;
            if (_compiling.Contains(name))
            {
                errors.Add(new Diagnostic(DiagnosticCodes.FormulaCycle, DiagnosticSeverity.Error, "Formula {@" + name + "} refers to itself (cycle).", location));
                return new CompiledFormula(_ => Value.Null, def!.Type, FormulaFlags.None);
            }
            if (_compiling.Count >= MaxFormulaNesting)
            {
                errors.Add(new Diagnostic(DiagnosticCodes.FormulaCycle, DiagnosticSeverity.Error,
                    "Formula references are nested more than " + MaxFormulaNesting + " deep at {@" + name + "}.", location));
                return new CompiledFormula(_ => Value.Null, def!.Type, FormulaFlags.None);
            }

            _compiling.Add(name);
            Node? node = FormulaNode(name);
            CompiledFormula result = _compiler!.CompileNamed(def!.Name, def.Type, node, def.Text.Location, errors);
            _compiling.Remove(name);
            _formulas[name] = result;
            return result;
        }

        public override string? SuggestFormula(string name)
        {
            string? best = null;
            int bestDistance = int.MaxValue;
            foreach (FormulaDefinition f in _definition.Formulas)
            {
                int d = FormulaCompiler.Distance(name.ToLowerInvariant(), f.Name.ToLowerInvariant());
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = f.Name;
                }
            }
            return best != null && bestDistance <= 3 ? "{@" + best + "}" : null;
        }

        public override bool TryGetRunningTotal(string name, out int id, out FieldType type)
        {
            for (int i = 0; i < _runningTotals.Count; i++)
                if (string.Equals(_runningTotals[i].Definition.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    id = i;
                    type = _runningTotals[i].Type;
                    return true;
                }
            id = -1;
            type = FieldType.Number;
            return false;
        }

        private static FieldType RunningTotalType(AggregateFunction function, FieldType? of)
        {
            switch (function)
            {
                case AggregateFunction.Count: return FieldType.Number;
                case AggregateFunction.Sum:
                case AggregateFunction.Average: return of == FieldType.Currency ? FieldType.Currency : FieldType.Number;
                default: return of ?? FieldType.Number;
            }
        }

        public override int Summary(SummaryFunction function, Evaluator argument, string key, FieldRef? group, SourceLocation location, List<Diagnostic> errors)
        {
            if (_summaryKeys.TryGetValue(key, out int existing)) return existing;
            int level = -1;
            if (group != null)
            {
                level = _groupFields.FindIndex(f => f != null && f.Equals(group));
                if (level < 0)
                {
                    errors.Add(new Diagnostic("SR1106", DiagnosticSeverity.Error, "No group on " + group + " for this summary.", location));
                    return -1;
                }
            }
            _summaries.Add(new SummarySpec(function, argument, level));
            _summaryKeys.Add(key, _summaries.Count - 1);
            return _summaries.Count - 1;
        }

        public override string? Suggest(FieldRef field) => Suggest(_definition, field);

        private static string? Suggest(ReportDefinition definition, FieldRef field)
        {
            string wanted = field.Name.ToLowerInvariant();
            string? best = null;
            int bestDistance = int.MaxValue;
            foreach (TableDefinition t in definition.Data.Tables)
                foreach (FieldDefinition f in t.Fields)
                {
                    string candidate = t.Alias + "." + f.Name;
                    int d = FormulaCompiler.Distance(wanted, candidate.ToLowerInvariant());
                    if (d < bestDistance)
                    {
                        bestDistance = d;
                        best = candidate;
                    }
                }
            return best != null && bestDistance <= 3 ? "{" + best + "}" : null;
        }

        public override CompiledFormula? DeclaredSummary(string name, SourceLocation location, List<Diagnostic> errors)
        {
            if (_declaredSummaries.TryGetValue(name, out CompiledFormula? done)) return done;
            SummaryDefinition? summary = _definition.Summaries.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
            if (summary == null) return null;

            var bag = new DiagnosticBag();
            Node? node = FormulaCompiler.TryParse(summary.Of.Text, summary.Of.Location, bag);
            errors.AddRange(bag.Items);
            if (node == null) return new CompiledFormula(_ => Value.Null, null, FormulaFlags.Summary);
            CompiledFormula argument = _compiler!.CompileTopLevel(node, summary.Of.Location, errors);
            if ((argument.Flags & (FormulaFlags.PrintTime | FormulaFlags.Summary)) != FormulaFlags.None)
                errors.Add(new Diagnostic(DiagnosticCodes.SummaryOfPrintTimeFormula, DiagnosticSeverity.Error,
                    "Summary '" + summary.Name + "' cannot summarize a value that is only known while the pages are laid out (page numbers, Previous/Next, running totals, summaries; AD20).",
                    summary.Of.Location));

            FieldRef? group = null;
            if (summary.Group != null)
            {
                int level = _definition.Groups.ToList().FindIndex(g => g.Name == summary.Group);
                group = level >= 0 && level < _groupFields.Count ? _groupFields[level] : null;
                if (group == null)
                {
                    errors.Add(new Diagnostic(DiagnosticCodes.SummaryGroupMissing, DiagnosticSeverity.Error,
                        "Summary '" + summary.Name + "' is scoped to group '" + summary.Group + "', which is not grouped on a plain field.", summary.Location));
                    return new CompiledFormula(_ => Value.Null, null, FormulaFlags.Summary);
                }
            }

            int id = Summary(Function(summary.Function), argument.Evaluate, "declared|" + summary.Name.ToLowerInvariant(), group, location, errors);
            Evaluator evaluate = c =>
            {
                Value v = c.State == null || c.RowIndex < 0 || id < 0 ? Value.Null : c.State.Summary(id, c.RowIndex);
                if (v.IsNull) c.NullRead = true;
                return v;
            };
            var result = new CompiledFormula(evaluate, RunningTotalType(summary.Function, argument.Type), FormulaFlags.Summary);
            _declaredSummaries[name] = result;
            return result;
        }

        // ------------------------------------------------------------------ IRunState

        public Value Summary(int id, int row) => id < 0 ? Value.Null : _summaries[id].Values[row];

        public Value RunningTotal(int id, int row) => _runningTotals[id].Values[row];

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

            IReadOnlyList<Value[]> source = result.Rows.Rows;
            if (_definition.Options.ConvertNullToDefault)
            {
                // Q31/K8: null field values become their type's default (dates stay null).
                var defaults = expected.Select(f => CrystalSemantics.Default(f.Type)).ToArray();
                foreach (Value[] row in source)
                    for (int i = 0; i < row.Length; i++)
                        if (row[i].IsNull) row[i] = defaults[i];
                _nullRow = defaults;
            }

            var rows = new List<Value[]>(source.Count);
            if (_selection == null)
            {
                rows.AddRange(source);
            }
            else
            {
                // AD33: the whole selection is always re-checked in memory; null counts as false.
                EvalContext context = Context(-1, 0, 0);
                context.Rows = source;
                for (int i = 0; i < source.Count; i++)
                {
                    context.Row = source[i];
                    context.RowIndex = i;
                    context.RecordNumber = i + 1;
                    if (!TryEvaluate(_selection, context, out Value keep)) return false;
                    if (!keep.IsNull && keep.Kind == ValueKind.Boolean && keep.AsBoolean) rows.Add(source[i]);
                }
            }

            // AD6: stable in-memory sort, group keys first, then the record sort.
            var keys = _groupKeys.Select((k, i) => (Key: k, _definition.Groups[i].Descending)).Concat(_sortKeys).ToArray();
            if (keys.Length > 0)
            {
                EvalContext context = Context(-1, 0, 0);
                context.Rows = rows;
                var keyed = new List<(Value[] Row, Value[] Keys, int Index)>(rows.Count);
                for (int i = 0; i < rows.Count; i++)
                {
                    context.Row = rows[i];
                    context.RowIndex = i;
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
                    _diagnostics.Error(DiagnosticCodes.FormulaRuntime, "Sort keys cannot be compared: " + inner.Message, new SourceLocation(_definition.FilePath, 0, 0));
                    return false;
                }
                rows = keyed.Select(k => k.Row).ToList();
            }

            Rows = rows;
            return true;
        }

        /// <summary>Group boundaries, summaries and running totals over the sorted rows.</summary>
        private bool Precompute()
        {
            int count = Rows.Count;
            int levels = _groupKeys.Count;
            EvalContext context = Context(-1, 0, 0);

            // Group boundaries "on any change": a change at a level starts new instances at that level and all inner ones.
            var keys = new Value[count][];
            for (int i = 0; i < count; i++)
            {
                SetRow(context, i);
                keys[i] = new Value[levels];
                for (int g = 0; g < levels; g++)
                    if (!TryEvaluate(_groupKeys[g], context, out keys[i][g])) return false;
            }
            _groupStart = new bool[levels][];
            for (int g = 0; g < levels; g++) _groupStart[g] = new bool[count];
            for (int i = 0; i < count; i++)
            {
                int changed = i == 0 ? 0 : levels;
                for (int g = 0; g < levels && i > 0; g++)
                    if (Semantics.SortCompare(keys[i - 1][g], keys[i][g]) != 0)
                    {
                        changed = g;
                        break;
                    }
                for (int g = changed; g < levels; g++) _groupStart[g][i] = true;
            }

            // Summaries over the report or per group instance (AD20).
            foreach (SummarySpec s in _summaries)
            {
                s.Values = new Value[count];
                int start = 0;
                while (start < count)
                {
                    int end = start + 1;
                    if (s.Level < 0) end = count;
                    else while (end < count && !_groupStart[s.Level][end]) end++;
                    var aggregate = new Aggregate(Semantics);
                    for (int i = start; i < end; i++)
                    {
                        SetRow(context, i);
                        if (!TryEvaluate(s.Argument, context, out Value v)) return false;
                        aggregate.Add(v);
                    }
                    Value result = aggregate.Result(s.Function);
                    for (int i = start; i < end; i++) s.Values[i] = result;
                    start = end;
                }
            }

            // Running totals: evaluated per record in print order.
            foreach (RunningTotalSpec rt in _runningTotals)
            {
                rt.Values = new Value[count];
                var aggregate = new Aggregate(Semantics);
                Value previousEvaluate = Value.Null, previousReset = Value.Null;
                for (int i = 0; i < count; i++)
                {
                    SetRow(context, i);
                    if (!Condition(rt.Definition.Reset, rt.ResetBy, rt.Definition.ResetGroup, context, i, ref previousReset, false, out bool reset)) return false;
                    if (reset) aggregate = new Aggregate(Semantics);
                    if (!Condition(rt.Definition.Evaluate, rt.EvaluateBy, rt.Definition.EvaluateGroup, context, i, ref previousEvaluate, true, out bool evaluate)) return false;
                    if (evaluate)
                    {
                        if (!TryEvaluate(rt.Of!, context, out Value v)) return false;
                        aggregate.Add(v);
                    }
                    rt.Values[i] = aggregate.Result(Function(rt.Definition.Function));
                }
            }
            return true;
        }

        private bool Condition(RunningTotalCondition kind, Evaluator? by, string? group, EvalContext context, int row, ref Value previous, bool noneMeans, out bool result)
        {
            result = noneMeans;
            switch (kind)
            {
                case RunningTotalCondition.None:
                    return true;
                case RunningTotalCondition.Change:
                    {
                        if (!TryEvaluate(by!, context, out Value v)) return false;
                        result = row == 0 ? noneMeans : Semantics.SortCompare(previous, v) != 0;
                        previous = v;
                        return true;
                    }
                case RunningTotalCondition.Group:
                    {
                        int level = _definition.Groups.ToList().FindIndex(g => g.Name == group);
                        result = level >= 0 && _groupStart[level][row] && (row > 0 || noneMeans);
                        return true;
                    }
                case RunningTotalCondition.Formula:
                    {
                        if (!TryEvaluate(by!, context, out Value v)) return false;
                        result = !v.IsNull && v.Kind == ValueKind.Boolean && v.AsBoolean;
                        return true;
                    }
                default:
                    return true;
            }
        }

        private static SummaryFunction Function(AggregateFunction f) => (SummaryFunction)(int)f;

        private void SetRow(EvalContext context, int i)
        {
            context.Row = Rows[i];
            context.RowIndex = i;
            context.RecordNumber = i + 1;
            context.Rows = Rows;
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
                _diagnostics.Add(RuntimeError(ex, context.RecordNumber));
                value = Value.Null;
                return false;
            }
        }

        /// <summary>SR2501 (T-FX-RT): the message with the formula's name, the position in the formula and the record number.</summary>
        private Diagnostic RuntimeError(FormulaRuntimeException ex, int record)
        {
            string where = ex.FormulaName != null ? "Formula {@" + ex.FormulaName + "}: " : "";
            string message = where + ex.Message + (record > 0 ? " (record " + record.ToString(CultureInfo.InvariantCulture) + ")" : "");
            return new Diagnostic(DiagnosticCodes.FormulaRuntime, DiagnosticSeverity.Error, message, ex.ErrorLocation ?? new SourceLocation(_definition.FilePath, 0, 0));
        }

        /// <summary>Evaluates a boolean conditional; a null or failed result counts as false.</summary>
        public bool IsTrue(FormulaSource? condition, EvalContext context)
        {
            if (condition == null || !Conditions.TryGetValue(condition, out Evaluator? evaluator)) return false;
            if (!TryEvaluate(evaluator!, context, out Value v)) return false;
            return !v.IsNull && v.Kind == ValueKind.Boolean && v.AsBoolean;
        }

        // ------------------------------------------------------------------ band processor

        /// <summary>Section instances in print order, without page headers and footers (architecture §8.1).</summary>
        public List<SectionInstance> Bands()
        {
            var result = new List<SectionInstance>();
            IReadOnlyList<GroupDefinition> groups = _definition.Groups;
            int count = Rows.Count;
            var open = new int[groups.Count];

            void Emit(SectionKind kind, int level, int row)
            {
                string? group = level >= 0 ? groups[level].Name : null;
                bool first = true;
                foreach (SectionDefinition s in _definition.Sections)
                {
                    if (s.Kind != kind || s.Group != group) continue;
                    var instance = new SectionInstance(s, row, level, kind == SectionKind.GroupHeader && first);
                    if (instance.FirstOfGroup) open[level] = result.Count;
                    result.Add(instance);
                    first = false;
                }
            }

            void Close(int level, int row)
            {
                Emit(SectionKind.GroupFooter, level, row);
                if (open[level] >= 0 && open[level] < result.Count) result[open[level]].GroupEnd = result.Count - 1;
            }

            for (int g = 0; g < open.Length; g++) open[g] = -1;
            Emit(SectionKind.ReportHeader, -1, count > 0 ? 0 : -1);
            for (int i = 0; i < count; i++)
            {
                int changed = groups.Count;
                for (int g = 0; g < groups.Count; g++)
                    if (_groupStart[g][i])
                    {
                        changed = g;
                        break;
                    }
                if (i > 0)
                    for (int g = groups.Count - 1; g >= changed; g--) Close(g, i - 1);
                for (int g = changed; g < groups.Count; g++) Emit(SectionKind.GroupHeader, g, i);
                Emit(SectionKind.Details, -1, i);
            }
            if (count > 0)
                for (int g = groups.Count - 1; g >= 0; g--) Close(g, count - 1);
            Emit(SectionKind.ReportFooter, -1, count > 0 ? count - 1 : -1);
            return result;
        }

        // ------------------------------------------------------------------ helpers

        private sealed class SummarySpec
        {
            public SummarySpec(SummaryFunction function, Evaluator argument, int level)
            {
                Function = function;
                Argument = argument;
                Level = level;
            }

            public SummaryFunction Function { get; }
            public Evaluator Argument { get; }
            public int Level { get; }
            public Value[] Values { get; set; } = Array.Empty<Value>();
        }

        private sealed class RunningTotalSpec
        {
            public RunningTotalSpec(RunningTotalDefinition definition) { Definition = definition; }

            public RunningTotalDefinition Definition { get; }
            public FieldType Type { get; set; } = FieldType.Number;
            public Evaluator? Of { get; set; }
            public Evaluator? EvaluateBy { get; set; }
            public Evaluator? ResetBy { get; set; }
            public Value[] Values { get; set; } = Array.Empty<Value>();
        }

        /// <summary>sum, count, average, minimum, maximum over non-null values; currency stays decimal.</summary>
        private sealed class Aggregate
        {
            private readonly CrystalSemantics _semantics;
            private double _sum;
            private decimal _sumCurrency;
            private bool _currency;
            private int _count;
            private Value _min, _max;

            public Aggregate(CrystalSemantics semantics) { _semantics = semantics; }

            public void Add(Value v)
            {
                if (v.IsNull) return;
                _count++;
                if (v.Kind == ValueKind.Currency)
                {
                    _currency = true;
                    _sumCurrency += v.AsCurrency;
                }
                else if (v.Kind == ValueKind.Number)
                {
                    _sum += v.AsNumber;
                }
                if (_min.IsNull || _semantics.Compare(v, _min) < 0) _min = v;
                if (_max.IsNull || _semantics.Compare(v, _max) > 0) _max = v;
            }

            public Value Result(SummaryFunction function)
            {
                switch (function)
                {
                    case SummaryFunction.Count:
                        return Value.FromNumber(_count);
                    case SummaryFunction.Sum:
                        // WP3 probe q69: the sum of no values (all null) is null.
                        if (_count == 0) return Value.Null;
                        return _currency ? Value.FromCurrency(_sumCurrency + (decimal)_sum) : Value.FromNumber(_sum);
                    case SummaryFunction.Average:
                        if (_count == 0) return Value.Null;
                        return _currency ? Value.FromCurrency((_sumCurrency + (decimal)_sum) / _count) : Value.FromNumber(_sum / _count);
                    case SummaryFunction.Minimum:
                        return _min;
                    default:
                        return _max;
                }
            }
        }
    }
}
