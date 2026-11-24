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
    internal sealed class ReportRun : BindScope, IRunState, ISelectionScope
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

        private readonly List<FieldRef?> _groupFields = new List<FieldRef?>();
        private Node? _selectionNode;
        private FormulaSource? _selectionSource;
        private DataRequest? _request;
        private FormulaCompiler? _compiler;

        private readonly DataPhase _data;
        private readonly Dictionary<string, int> _summaryKeys = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly List<RunningTotalSpec> _runningTotals = new List<RunningTotalSpec>();

        /// <summary>Compile only (validation): parameters without a value are null instead of an error.</summary>
        private bool _validationOnly;

        private readonly Dictionary<string, CompiledFormula> _declaredSummaries = new Dictionary<string, CompiledFormula>(StringComparer.OrdinalIgnoreCase);

        private ReportRun(ReportDefinition definition, DiagnosticBag diagnostics, CrystalSemantics semantics)
        {
            _definition = definition;
            _diagnostics = diagnostics;
            Semantics = semantics;
            _data = new DataPhase(semantics, () => Context(-1, 0, 0), TryEvaluate) { ConvertNullToDefault = definition.Options.ConvertNullToDefault };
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

        /// <summary>The filters offered to the provider (AD13), for diagnostics and tests.</summary>
        public IReadOnlyList<FilterNode> Filters => _request?.Filters ?? Array.Empty<FilterNode>();

        /// <summary>The request sent to the provider; null before compiling.</summary>
        public DataRequest? Request => _request;

        /// <summary>The data phase: rows, group boundaries, summaries.</summary>
        public DataPhase Data => _data;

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
        private Value[] NullRow => _data.NullRow.Length == ColumnCount ? _data.NullRow : _nullRow ?? (_nullRow = new Value[ColumnCount]);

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
                _selectionSource = selection;
                _selectionNode = FormulaCompiler.TryParse(selection.Text, selection.Location, _diagnostics);
                if (_selectionNode != null)
                    parsed.Add((_selectionNode, selection, e =>
                    {
                        CheckDataPhase(e, selection, "The record selection");
                        _data.Selection = e.Evaluate;
                    }));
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
            {
                GroupDefinition g = group;
                Add(g.On, e =>
                {
                    CheckDataPhase(e, g.On, "Group '" + g.Name + "'");
                    _data.GroupKeys.Add((e.Evaluate, g.Descending));
                });
            }
            foreach (SortDefinition sort in _definition.Sort)
            {
                SortDefinition s = sort;
                Add(s.Field, e =>
                {
                    CheckDataPhase(e, s.Field, "The sort key " + s.Field.Text.Trim());
                    _data.SortKeys.Add((e.Evaluate, s.Descending));
                });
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

            IReadOnlyList<FilterNode> filters = _selectionNode == null || _validationOnly
                ? Array.Empty<FilterNode>()
                : SelectionTranslator.Translate(_selectionNode, this);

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

        /// <summary>
        /// SR2104: formulas of the data phase (record selection, group and sort keys) cannot use what is only known in the
        /// layout phase or after the data phase: summaries, running totals, Previous/Next, page numbers (spec §3.5).
        /// </summary>
        private void CheckDataPhase(CompiledFormula formula, FormulaSource source, string what)
        {
            FormulaFlags late = formula.Flags & (FormulaFlags.PrintTime | FormulaFlags.Summary);
            if (late == FormulaFlags.None) return;
            var uses = new List<string>();
            if ((late & FormulaFlags.Summary) != 0) uses.Add("a summary");
            if ((late & FormulaFlags.RunningTotal) != 0) uses.Add("a running total");
            if ((late & FormulaFlags.PreviousNext) != 0) uses.Add("Previous/Next");
            if ((late & (FormulaFlags.PageNumber | FormulaFlags.TotalPageCount)) != 0) uses.Add("page numbers");
            _diagnostics.Error(DiagnosticCodes.DataPhaseFormula, what + " uses " + string.Join(", ", uses)
                + ", which are only known after the records are selected, sorted and grouped. Use data fields, parameters and functions of them.", source.Location);
        }

        // ------------------------------------------------------------------ ISelectionScope

        FieldType? ISelectionScope.FieldType(FieldRef field) => _columnTypes.TryGetValue(field, out FieldType type) ? type : (FieldType?)null;

        bool ISelectionScope.TryConstant(Node node, out Value value)
        {
            value = Value.Null;
            if (node is LiteralNode literal)
            {
                value = literal.Value;
                return !value.IsNull;
            }
            if (FormulaCompiler.Descendants(node).Any(n => n is FieldNode || n is FormulaRefNode || n is RunningTotalNode)) return false;
            var errors = new List<Diagnostic>();
            CompiledFormula constant = _compiler!.CompileTopLevel(node, _selectionSource?.Location ?? SourceLocation.None, errors);
            if (errors.Count > 0 || constant.Flags != FormulaFlags.None) return false;
            try
            {
                value = constant.Evaluate(Context(-1, 0, 0));
            }
            catch (FormulaRuntimeException)
            {
                return false;
            }
            return !value.IsNull;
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
            _data.Summaries.Add(new SummarySpec(function, argument, level));
            _summaryKeys.Add(key, _data.Summaries.Count - 1);
            return _data.Summaries.Count - 1;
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

        public Value Summary(int id, int row) => id < 0 ? Value.Null : _data.Summaries[id].Values[row];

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

            // Data phase (architecture §6.3): selection re-checked in memory (AD33), sort, groups, summaries.
            try
            {
                if (!_data.Run(result.Rows)) return false;
            }
            catch (FormulaRuntimeException ex)
            {
                _diagnostics.Error(DiagnosticCodes.FormulaRuntime, "Sort keys cannot be compared: " + ex.Message, new SourceLocation(_definition.FilePath, 0, 0));
                return false;
            }
            Rows = _data.Rows;
            return true;
        }

        /// <summary>Running totals over the sorted rows (layout phase; WP7 moves them into the band processor).</summary>
        private bool Precompute()
        {
            int count = Rows.Count;
            EvalContext context = Context(-1, 0, 0);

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
                        result = level >= 0 && _data.GroupStart[level][row] && (row > 0 || noneMeans);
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
                    if (_data.GroupStart[g][i])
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
    }
}
