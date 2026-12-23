using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.Expressions;
using SortKey = SimpleReports.Data.SortKey;

namespace SimpleReports.Engine
{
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

        /// <summary>Parameter values given as text in <see cref="Culture"/> (AD45); they come before <see cref="Parameters"/>.</summary>
        public IDictionary<string, string>? ParameterTexts { get; set; }

        /// <summary>Counts what the conditions and the selection's conjuncts decided; null = no coverage.</summary>
        public Coverage? Coverage { get; set; }

        /// <summary>Providers for subreports by name (host SetSubreportData); a subreport without one uses the main provider.</summary>
        public Func<string, IDataProvider?>? SubreportProvider { get; set; }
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

    /// <summary>A compiled conditional property formula (spec §3.4) with its dependencies.</summary>
    internal sealed class CompiledCondition
    {
        public CompiledCondition(Evaluator evaluate, FormulaFlags flags)
        {
            Evaluate = evaluate;
            Flags = flags;
        }

        public Evaluator Evaluate { get; }
        public FormulaFlags Flags { get; }

        /// <summary>The value depends on the page: the band processor leaves it to the paginator (architecture §8.1).</summary>
        public bool DependsOnPage => (Flags & (FormulaFlags.PageNumber | FormulaFlags.TotalPageCount)) != 0;
    }

    /// <summary>A subreport element compiled in its parent (spec §3.7, architecture §7.4).</summary>
    internal sealed class CompiledSubreport
    {
        public CompiledSubreport(SubreportElement element, CompiledReport report, Evaluator[] parentValues, FieldRef[] partitionBy, int[] partitionLinks)
        {
            Element = element;
            Report = report;
            ParentValues = parentValues;
            PartitionBy = partitionBy;
            PartitionLinks = partitionLinks;
        }

        public SubreportElement Element { get; }

        /// <summary>The subreport's body; its link parameters are instance parameters with the links' order as slots.</summary>
        public CompiledReport Report { get; }

        /// <summary>One evaluator per link, in the parent's scope: the link's parentField.</summary>
        public Evaluator[] ParentValues { get; }

        /// <summary>The subreport fields of the links that name one (<c>field</c>): the instance slices' key (§7.4).</summary>
        public FieldRef[] PartitionBy { get; }

        /// <summary>For each <see cref="PartitionBy"/> field, the index of its link.</summary>
        public int[] PartitionLinks { get; }
    }

    /// <summary>
    /// One (sub)report compiled for one render (architecture §3.1 "ReportCompiler"): every formula bound and compiled
    /// into closures (AD4), the data request (AD13), the data-phase plan, the running-total plan and the compiled
    /// subreports. Parameters are bound as constants, except a subreport's link parameters, which change per instance
    /// and are read from <see cref="EvalContext.Parameters"/>. Immutable after compilation.
    /// </summary>
    internal sealed class CompiledReport : BindScope, ISelectionScope
    {
        private DiagnosticBag _diagnostics;
        private readonly bool _validationOnly;

        private readonly Dictionary<string, Value> _parameters = new Dictionary<string, Value>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _instanceParameters = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<FieldRef, int> _columns = new Dictionary<FieldRef, int>();
        private readonly Dictionary<FieldRef, FieldType> _columnTypes = new Dictionary<FieldRef, FieldType>();
        private readonly Dictionary<string, FormulaDefinition> _formulaDefinitions = new Dictionary<string, FormulaDefinition>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Node?> _formulaNodes = new Dictionary<string, Node?>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, CompiledFormula> _formulas = new Dictionary<string, CompiledFormula>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _compiling = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, CompiledFormula> _declaredSummaries = new Dictionary<string, CompiledFormula>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _summaryKeys = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly List<string?> _groupKeys = new List<string?>();

        private Node? _selectionNode;
        private FormulaSource? _selectionSource;
        private FormulaCompiler? _compiler;

        private CompiledReport(ReportDefinition definition, CultureInfo culture, DateTime now, DiagnosticBag diagnostics, bool validationOnly)
        {
            Definition = definition;
            _diagnostics = diagnostics;
            _validationOnly = validationOnly;
            Semantics = new CrystalSemantics(culture, definition.Options.CaseInsensitiveStrings, definition.Options.ConvertOtherNullsToDefault);
            Now = now;
            Plan = new DataPhase(Semantics, TryEvaluate) { ConvertNullToDefault = definition.Options.ConvertNullToDefault };
            PageNofMFormat = culture.TwoLetterISOLanguageName == "de" ? "Seite {0} von {1}" : "Page {0} of {1}";
        }

        public ReportDefinition Definition { get; }
        public CrystalSemantics Semantics { get; }
        public DateTime Now { get; }

        /// <summary>The text of PageNofM in the report culture (S3, Q36).</summary>
        public string PageNofMFormat { get; }

        public Dictionary<FieldElement, CompiledField> Fields { get; } = new Dictionary<FieldElement, CompiledField>();

        /// <summary>Compiled conditional formulas of sections and elements, keyed by their source.</summary>
        public Dictionary<FormulaSource, CompiledCondition> Conditions { get; } = new Dictionary<FormulaSource, CompiledCondition>();

        /// <summary>The data phase's formulas: selection, group and sort keys, summaries.</summary>
        public DataPhase Plan { get; }

        public List<RunningTotalSpec> RunningTotals { get; } = new List<RunningTotalSpec>();

        /// <summary>The coverage counts of this render, shared with the subreports; null = none.</summary>
        public Coverage? Coverage { get; private set; }

        public Dictionary<SubreportElement, CompiledSubreport> Subreports { get; } = new Dictionary<SubreportElement, CompiledSubreport>();

        /// <summary>The request without a subreport partition (main report: the request as sent).</summary>
        public DataRequest? Request { get; private set; }

        public int ColumnCount { get; private set; }

        /// <summary>The number of instance parameters (a subreport's links).</summary>
        public int InstanceParameterCount => _instanceParameters.Count;

        // ------------------------------------------------------------------ compile

        /// <summary>
        /// Compiles <paramref name="definition"/> and its subreports. <paramref name="links"/> are the links of a subreport
        /// (null for a main report): their parameters become instance parameters. Returns null when there were errors.
        /// </summary>
        public static CompiledReport? Compile(ReportDefinition definition, RunRequest request, int rowLimit, DiagnosticBag diagnostics,
            IReadOnlyList<SubreportLink>? links = null, bool validationOnly = false)
        {
            CultureInfo culture = definition.Culture != null ? CultureInfo.GetCultureInfo(definition.Culture) : request.Culture;
            var report = new CompiledReport(definition, culture, request.Now, diagnostics, validationOnly) { Coverage = request.Coverage };
            if (links != null)
                foreach (SubreportLink link in links)
                    if (!report._instanceParameters.ContainsKey(link.Parameter))
                        report._instanceParameters.Add(link.Parameter, report._instanceParameters.Count);

            // Compile errors of each (sub)report are collected on their own, so that one report's errors do not hide another's.
            var bag = new DiagnosticBag();
            bool ok = report.CompileBody(request, rowLimit, bag, links);
            diagnostics.AddRange(bag.Items);
            return ok ? report : null;
        }

        /// <summary>
        /// Compiles the report without data (validation, C3): binds and checks every formula of the report and its
        /// subreports, referenced or not. Parameters without a value are null here.
        /// </summary>
        public static void Check(ReportDefinition definition, CultureInfo culture, DiagnosticBag diagnostics)
        {
            var request = new RunRequest(culture, new DateTime(2000, 1, 1), new Dictionary<string, object?>(), null, new Dictionary<string, string>());
            Check(definition, request, null, diagnostics);
        }

        private static void Check(ReportDefinition definition, RunRequest request, IReadOnlyList<SubreportLink>? links, DiagnosticBag diagnostics)
        {
            CultureInfo culture = definition.Culture != null ? CultureInfo.GetCultureInfo(definition.Culture) : request.Culture;
            var report = new CompiledReport(definition, culture, request.Now, diagnostics, validationOnly: true);
            if (links != null)
                foreach (SubreportLink link in links)
                    if (!report._instanceParameters.ContainsKey(link.Parameter))
                        report._instanceParameters.Add(link.Parameter, report._instanceParameters.Count);

            var bag = new DiagnosticBag();
            report.CompileBody(request, int.MaxValue, bag, links, compileSubreports: false);
            if (report._compiler != null)
            {
                // Formulas nobody refers to are still checked.
                var errors = new List<Diagnostic>();
                foreach (FormulaDefinition formula in definition.Formulas)
                    report.Formula(formula.Name, formula.Text.Location, errors);
                bag.AddRange(errors);
            }
            diagnostics.AddRange(bag.Items.Distinct());

            foreach (SectionDefinition section in definition.Sections)
                foreach (SubreportElement subreport in section.Elements.OfType<SubreportElement>())
                {
                    foreach (SubreportLink link in subreport.Links)
                    {
                        CheckLinkField(definition, link.ParentField, diagnostics);
                        if (link.Field != null) CheckLinkField(subreport.Report, link.Field, diagnostics);
                    }
                    Check(subreport.Report, request, subreport.Links, diagnostics);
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

        /// <summary>Boolean conditional properties (spec §3.4); the others (colors) take a string formula.</summary>
        private static bool IsBooleanProperty(string property) => property != "color" && property != "backColor";

        private bool CompileBody(RunRequest request, int rowLimit, DiagnosticBag bag, IReadOnlyList<SubreportLink>? links, bool compileSubreports = true)
        {
            ReportDefinition definition = Definition;
            BindParameters(request, bag, isSubreport: links != null);
            foreach (FormulaDefinition f in definition.Formulas) _formulaDefinitions[f.Name] = f;

            // Parse every formula first so the used fields are known before columns are assigned.
            var parsed = new List<(Node Node, FormulaSource Source, Action<CompiledFormula> Store)>();
            void Add(FormulaSource source, Action<CompiledFormula> store)
            {
                Node? node = FormulaCompiler.TryParse(source.Text, source.Location, bag);
                if (node != null) parsed.Add((node, source, store));
            }

            FormulaSource? selection = definition.RecordSelection;
            if (links == null && request.RecordSelection != null)
                selection = request.RecordSelection.Trim().Length == 0 ? null : new FormulaSource(request.RecordSelection, new SourceLocation("RecordSelection", 1, 1));
            if (selection != null)
            {
                _selectionSource = selection;
                _selectionNode = FormulaCompiler.TryParse(selection.Text, selection.Location, bag);
                if (_selectionNode != null)
                    parsed.Add((_selectionNode, selection, e =>
                    {
                        CheckDataPhase(e, selection, "The record selection", bag);
                        Plan.Selection = e.Evaluate;
                    }));
            }

            // Running totals first, so formulas that refer to them know their types.
            foreach (RunningTotalDefinition rt in definition.RunningTotals)
            {
                var spec = new RunningTotalSpec(rt, rt.EvaluateGroup == null ? -1 : IndexOfGroup(rt.EvaluateGroup), rt.ResetGroup == null ? -1 : IndexOfGroup(rt.ResetGroup));
                RunningTotals.Add(spec);
                Add(rt.Of, e =>
                {
                    spec.Of = e.Evaluate;
                    spec.Type = RunningTotalType(rt.Function, e.Type);
                });
                if (rt.EvaluateArgument != null) Add(rt.EvaluateArgument, e => spec.EvaluateBy = e.Evaluate);
                if (rt.ResetArgument != null) Add(rt.ResetArgument, e => spec.ResetBy = e.Evaluate);
            }

            foreach (GroupDefinition group in definition.Groups)
            {
                GroupDefinition g = group;
                Add(g.On, e =>
                {
                    CheckDataPhase(e, g.On, "Group '" + g.Name + "'", bag);
                    Plan.GroupKeys.Add((e.Evaluate, g.Descending));
                });
            }
            foreach (SortDefinition sort in definition.Sort)
            {
                SortDefinition s = sort;
                Add(s.Field, e =>
                {
                    CheckDataPhase(e, s.Field, "The sort key " + s.Field.Text.Trim(), bag);
                    Plan.SortKeys.Add((e.Evaluate, s.Descending));
                });
            }

            var subreportParents = new Dictionary<SubreportElement, Evaluator[]>();
            foreach (SectionDefinition section in definition.Sections)
            {
                foreach (var pair in section.Options.Conditionals.Formulas)
                    AddCondition(pair.Key, pair.Value, Add, bag);
                foreach (ReportElement element in section.Elements)
                {
                    foreach (var pair in element.Options.Conditionals.Formulas)
                        AddCondition(pair.Key, pair.Value, Add, bag);
                    if (element is FieldElement field)
                    {
                        Node? node = FormulaCompiler.TryParse(field.Value.Text, field.Value.Location, bag);
                        if (node == null) continue;
                        parsed.Add((node, field.Value, e => Fields.Add(field, new CompiledField(e.Evaluate, e.UsesTotalPageCount))));
                    }
                    else if (element is SubreportElement subreport)
                    {
                        // The parent's link fields are read for every instance: they are used fields of the parent.
                        var values = new Evaluator[subreport.Links.Count];
                        subreportParents[subreport] = values;
                        for (int i = 0; i < subreport.Links.Count; i++)
                        {
                            int link = i;
                            Add(subreport.Links[i].ParentField, e => values[link] = e.Evaluate);
                        }
                    }
                }
            }

            // Declared summaries are compiled when a formula refers to them; their fields count as used.
            var summaryNodes = new List<Node>();
            foreach (SummaryDefinition summary in definition.Summaries)
            {
                Node? node = FormulaCompiler.TryParse(summary.Of.Text, summary.Of.Location, bag);
                if (node != null) summaryNodes.Add(node);
            }

            // A subreport's link fields partition the shared fetch (§7.4): they are used fields of the subreport.
            var linkNodes = new List<Node>();
            if (links != null)
                foreach (SubreportLink link in links)
                    if (link.Field != null && FormulaCompiler.TryParse(link.Field.Text, link.Field.Location, new DiagnosticBag()) is Node node)
                        linkNodes.Add(node);

            if (bag.HasErrors) return false;

            // Used fields, following formula references → the request model (tables in model order, fields in table order).
            var used = new HashSet<FieldRef>();
            var seenFormulas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pending = new Stack<Node>(parsed.Select(p => p.Node).Concat(summaryNodes).Concat(linkNodes));
            while (pending.Count > 0)
            {
                Node node = pending.Pop();
                foreach (Node d in FormulaCompiler.Descendants(node))
                {
                    if (d is FieldNode f && definition.Data.FindField(f.Field) != null) used.Add(f.Field);
                    else if (d is FormulaRefNode r && seenFormulas.Add(r.Name) && FormulaNode(r.Name, bag) is Node target) pending.Push(target);
                }
            }
            if (bag.HasErrors) return false;

            // Validation checks every formula, so every declared field is available.
            if (_validationOnly)
                foreach (TableDefinition table in definition.Data.Tables)
                    foreach (FieldDefinition f in table.Fields)
                        used.Add(new FieldRef(table.Alias, f.Name));

            var tables = new List<TableDefinition>();
            foreach (TableDefinition table in definition.Data.Tables)
            {
                var fields = table.Fields.Where(f => used.Contains(new FieldRef(table.Alias, f.Name))).ToArray();
                tables.Add(new TableDefinition(table.Name, table.Alias, fields));
            }
            var model = new DataModel(tables, definition.Data.Links);

            int index = 0;
            foreach (TableDefinition table in tables)
                foreach (FieldDefinition f in table.Fields)
                {
                    _columns.Add(new FieldRef(table.Alias, f.Name), index++);
                    _columnTypes.Add(new FieldRef(table.Alias, f.Name), f.Type);
                }
            ColumnCount = index;

            foreach (GroupDefinition group in definition.Groups)
            {
                Node? node = FormulaCompiler.TryParse(group.On.Text, group.On.Location, new DiagnosticBag());
                _groupKeys.Add(FormulaCompiler.GroupKey(node));
            }

            _compiler = new FormulaCompiler(this, Semantics);
            foreach (var p in parsed)
            {
                CompiledFormula? compiled = _compiler.Compile(p.Node, p.Source.Location, bag);
                if (compiled != null) p.Store(compiled);
            }
            if (bag.HasErrors) return false;

            if (Coverage != null && _selectionNode != null && !(_selectionNode is EmptyNode))
                foreach (Node conjunct in SelectionTranslator.Conjuncts(_selectionNode))
                {
                    // Without a span (one statement of several, one `if`) the conjunct is the whole selection.
                    string text = _selectionSource!.Text;
                    (int start, int end) = conjunct.Span.End > 0 ? conjunct.Span : (0, text.Length);
                    string part = text.Substring(start, end - start);
                    start += part.Length - part.TrimStart().Length;
                    CompiledFormula? compiled = _compiler.Compile(conjunct, _selectionSource.Location, bag);
                    if (compiled != null) Plan.Conjuncts.Add(new CoveredConjunct(part.Trim(), _selectionSource.Location.Offset(start), compiled.Evaluate));
                }
            if (bag.HasErrors) return false;

            IReadOnlyList<FilterNode> filters = _selectionNode == null || _validationOnly
                ? Array.Empty<FilterNode>()
                : SelectionTranslator.Translate(_selectionNode, this);

            // Offered to the provider as ORDER BY when the keys are plain fields (AD6: the engine sorts anyway).
            var sortKeys = new List<SortKey>();
            var keyNodes = definition.Groups.Select(g => (g.On, g.Descending)).Concat(definition.Sort.Select(s => (On: s.Field, s.Descending)));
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
            RowField[] linkFields = definition.Data.Links.SelectMany(l => new[] { l.From, l.To }).Distinct()
                .Select(f => new RowField(f, definition.Data.FindField(f)!.Type)).ToArray();   // declared: SR1024
            Request = new DataRequest(model, replacements, filters, sortKeys, rowLimit, Array.Empty<FieldRef>(), Array.Empty<Value[]>(),
                linkFields, Semantics.Equality);

            if (!compileSubreports) return true;
            foreach (var pair in subreportParents)
            {
                SubreportElement element = pair.Key;
                var subRequest = new RunRequest(request.Culture, request.Now, new Dictionary<string, object?>(), null, request.TableReplacements) { Coverage = request.Coverage };
                CompiledReport? sub = Compile(element.Report, subRequest, rowLimit, bag, element.Links);
                if (sub == null) continue;
                var partitionBy = new List<FieldRef>();
                var partitionLinks = new List<int>();
                for (int i = 0; i < element.Links.Count; i++)
                    if (element.Links[i].Field != null
                        && FormulaCompiler.TryParse(element.Links[i].Field!.Text, element.Links[i].Field!.Location, new DiagnosticBag()) is FieldNode linkField
                        && !partitionBy.Contains(linkField.Field))
                    {
                        partitionBy.Add(linkField.Field);
                        partitionLinks.Add(i);
                    }
                Subreports.Add(element, new CompiledSubreport(element, sub, pair.Value, partitionBy.ToArray(), partitionLinks.ToArray()));
            }
            return !bag.HasErrors;
        }

        private void AddCondition(string property, FormulaSource source, Action<FormulaSource, Action<CompiledFormula>> add, DiagnosticBag bag)
        {
            // Crystal ignores a condition formula that is empty or only a comment: the design value applies (WP8 case w09).
            if (FormulaCompiler.TryParse(source.Text, source.Location, new DiagnosticBag()) is EmptyNode) return;
            add(source, e =>
            {
                bool boolean = IsBooleanProperty(property);
                if (e.Type is FieldType type && (boolean ? type != FieldType.Boolean : type != FieldType.String))
                    bag.Error(DiagnosticCodes.TypeMismatch, "The formula for '" + property + "' must give "
                        + (boolean ? "a boolean (true or false)" : "a color as a string, e.g. '#FF0000'") + ", not " + FunctionLibrary.Name(type) + ".", source.Location);
                Conditions[source] = new CompiledCondition(e.Evaluate, e.Flags);
            });
        }

        private int IndexOfGroup(string name)
        {
            for (int i = 0; i < Definition.Groups.Count; i++)
                if (Definition.Groups[i].Name == name) return i;
            return -1;
        }

        /// <summary>
        /// SR2104: formulas of the data phase (record selection, group and sort keys) cannot use what is only known in the
        /// layout phase or after the data phase: summaries, running totals, Previous/Next, page numbers (spec §3.5).
        /// </summary>
        private static void CheckDataPhase(CompiledFormula formula, FormulaSource source, string what, DiagnosticBag bag)
        {
            FormulaFlags late = formula.Flags & (FormulaFlags.PrintTime | FormulaFlags.Summary);
            if (late == FormulaFlags.None) return;
            var uses = new List<string>();
            if ((late & FormulaFlags.Summary) != 0) uses.Add("a summary");
            if ((late & FormulaFlags.RunningTotal) != 0) uses.Add("a running total");
            if ((late & FormulaFlags.PreviousNext) != 0) uses.Add("Previous/Next");
            if ((late & (FormulaFlags.PageNumber | FormulaFlags.TotalPageCount)) != 0) uses.Add("page numbers");
            bag.Error(DiagnosticCodes.DataPhaseFormula, what + " uses " + string.Join(", ", uses)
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
            // A link parameter changes per instance: the shared fetch filters by the partition instead (§7.4).
            if (FormulaCompiler.Descendants(node).Any(n => n is FieldNode || n is FormulaRefNode || n is RunningTotalNode
                || (n is ParameterNode p && _instanceParameters.ContainsKey(p.Name)))) return false;
            var errors = new List<Diagnostic>();
            CompiledFormula constant = _compiler!.CompileTopLevel(node, _selectionSource?.Location ?? SourceLocation.None, errors);
            if (errors.Count > 0 || constant.Flags != FormulaFlags.None) return false;
            try
            {
                value = constant.Evaluate(NewContext());
            }
            catch (FormulaRuntimeException)
            {
                return false;
            }
            return !value.IsNull;
        }

        private Node? FormulaNode(string name, DiagnosticBag bag)
        {
            if (_formulaNodes.TryGetValue(name, out Node? node)) return node;
            node = _formulaDefinitions.TryGetValue(name, out FormulaDefinition? def)
                ? FormulaCompiler.TryParse(def!.Text.Text, def.Text.Location, bag)
                : null;
            _formulaNodes[name] = node;
            return node;
        }

        private void BindParameters(RunRequest request, DiagnosticBag bag, bool isSubreport)
        {
            if (!isSubreport)
                foreach (string name in request.Parameters.Keys)
                    if (!Definition.Parameters.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
                        bag.Error(DiagnosticCodes.NoSuchParameter, "The report has no parameter '" + name + "'.", new SourceLocation(Definition.FilePath, 0, 0));

            foreach (ParameterDefinition p in Definition.Parameters)
            {
                if (_instanceParameters.ContainsKey(p.Name)) continue;   // set per instance from the parent's row
                try
                {
                    if (request.ParameterTexts != null && request.ParameterTexts.TryGetValue(p.Name, out string? text))
                    {
                        if (ParameterText.TryParse(text, p.Type, request.Culture, out Value parsed)) _parameters[p.Name] = parsed;
                        else
                            bag.Error(DiagnosticCodes.ParameterConversion, "Parameter '" + p.Name + "' cannot be converted to " + p.Type.ToString().ToLowerInvariant()
                                + ": '" + text + "' is not " + ParameterText.Expected(p.Type, request.Culture) + ".", p.Location);
                    }
                    else if (request.Parameters.TryGetValue(p.Name, out object? value))
                        _parameters[p.Name] = Value.FromObject(value, p.Type);
                    else if (p.DefaultValue != null)
                        _parameters[p.Name] = Value.FromObject(ParseInvariant(p.DefaultValue, p.Type), p.Type);
                    else if (_validationOnly)
                        _parameters[p.Name] = Value.Null;
                    else
                        bag.Error(DiagnosticCodes.ParameterWithoutValue, "Parameter '" + p.Name + "' has no value and no default"
                            + (isSubreport ? " (a subreport parameter needs a SubreportLink or a default)." : "."), p.Location);
                }
                catch (Exception ex) when (ex is FormatException || ex is InvalidCastException || ex is OverflowException)
                {
                    bag.Error(DiagnosticCodes.ParameterConversion, "Parameter '" + p.Name + "' cannot be converted to " + p.Type.ToString().ToLowerInvariant() + ": " + ex.Message, p.Location);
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
            ParameterDefinition? p = Definition.Parameters.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
            type = p?.Type ?? FieldType.String;
            return _parameters.TryGetValue(name, out value);
        }

        public override bool TryGetInstanceParameter(string name, out int slot, out FieldType type)
        {
            ParameterDefinition? p = Definition.Parameters.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
            type = p?.Type ?? FieldType.String;
            return _instanceParameters.TryGetValue(name, out slot) && p != null;
        }

        /// <summary>The slot of a link parameter in <see cref="EvalContext.Parameters"/>, or -1.</summary>
        public int InstanceParameterSlot(string name) => _instanceParameters.TryGetValue(name, out int slot) ? slot : -1;

        /// <summary>The declared type of a parameter (strings when unknown).</summary>
        public FieldType ParameterType(string name) =>
            Definition.Parameters.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase))?.Type ?? FieldType.String;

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
            var bag = new DiagnosticBag();
            Node? node = FormulaNode(name, bag);
            errors.AddRange(bag.Items);
            CompiledFormula result = _compiler!.CompileNamed(def!.Name, def.Type, node, def.Text.Location, errors);
            _compiling.Remove(name);
            _formulas[name] = result;
            return result;
        }

        public override string? SuggestFormula(string name)
        {
            string? best = null;
            int bestDistance = int.MaxValue;
            foreach (FormulaDefinition f in Definition.Formulas)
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
            for (int i = 0; i < RunningTotals.Count; i++)
                if (string.Equals(RunningTotals[i].Definition.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    id = i;
                    type = RunningTotals[i].Type;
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

        public override int Summary(SummaryFunction function, Evaluator argument, string key, string? group, SourceLocation location, List<Diagnostic> errors)
        {
            if (_summaryKeys.TryGetValue(key, out int existing)) return existing;
            int level = -1;
            if (group != null)
            {
                level = _groupKeys.IndexOf(group);
                if (level < 0)
                {
                    errors.Add(new Diagnostic(DiagnosticCodes.SummaryGroupMissing, DiagnosticSeverity.Error, "No group on " + group + " for this summary.", location));
                    return -1;
                }
            }
            return AddSummary(function, argument, key, level);
        }

        private int AddSummary(SummaryFunction function, Evaluator argument, string key, int level)
        {
            Plan.Summaries.Add(new SummarySpec(function, argument, level));
            _summaryKeys.Add(key, Plan.Summaries.Count - 1);
            return Plan.Summaries.Count - 1;
        }

        public override string? Suggest(FieldRef field) => Suggest(Definition, field);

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
            SummaryDefinition? summary = Definition.Summaries.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
            if (summary == null) return null;

            var bag = new DiagnosticBag();
            Node? node = FormulaCompiler.TryParse(summary.Of.Text, summary.Of.Location, bag);
            errors.AddRange(bag.Items);
            if (node == null) return new CompiledFormula(_ => Value.Null, null, FormulaFlags.Summary);
            CompiledFormula argument = _compiler!.CompileTopLevel(node, summary.Of.Location, errors);
            if ((argument.Flags & (FormulaFlags.PrintTime | FormulaFlags.Summary)) != FormulaFlags.None)
                errors.Add(new Diagnostic(DiagnosticCodes.SummaryOfPrintTimeFormula, DiagnosticSeverity.Error,
                    "Summary '" + summary.Name + "' cannot summarize a value that is only known while the pages are laid out (page numbers, Previous/Next, running totals, summaries).",
                    summary.Of.Location));

            int level = summary.Group == null ? -1 : IndexOfGroup(summary.Group);
            if (summary.Group != null && level < 0)
                return new CompiledFormula(_ => Value.Null, null, FormulaFlags.Summary);   // SR1021 when the report was read

            int id = AddSummary(Function(summary.Function), argument.Evaluate, "declared|" + summary.Name.ToLowerInvariant(), level);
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

        internal static SummaryFunction Function(AggregateFunction f) => (SummaryFunction)(int)f;

        // ------------------------------------------------------------------ evaluation

        /// <summary>A context with the run's clock and words, without a record and without row-set state.</summary>
        public EvalContext NewContext() => new EvalContext
        {
            Now = Now,
            PageNofMFormat = PageNofMFormat,
            Parameters = InstanceParameterCount == 0 ? Array.Empty<Value>() : new Value[InstanceParameterCount],
        };

        public bool TryEvaluate(Evaluator evaluator, EvalContext context, out Value value)
        {
            try
            {
                value = evaluator(context);
                return true;
            }
            catch (FormulaRuntimeException ex)
            {
                _diagnostics.Add(RuntimeError(ex, context.RowIndex < 0 ? 0 : context.RecordNumber));
                value = Value.Null;
                return false;
            }
        }

        /// <summary>SR2501 (T-FX-RT): the message with the formula's name, the position in the formula and the record number.</summary>
        private Diagnostic RuntimeError(FormulaRuntimeException ex, int record)
        {
            string where = ex.FormulaName != null ? "Formula {@" + ex.FormulaName + "}: " : "";
            string subreport = Definition.IsSubreport ? " in subreport '" + Definition.Name + "'" : "";
            string message = where + ex.Message + (record > 0 ? " (record " + record.ToString(CultureInfo.InvariantCulture) + subreport + ")" : "");
            return new Diagnostic(DiagnosticCodes.FormulaRuntime, DiagnosticSeverity.Error, message, ex.ErrorLocation ?? new SourceLocation(Definition.FilePath, 0, 0));
        }

        /// <summary>Sends the runtime errors of this report and its subreports to <paramref name="diagnostics"/> (the next phase's bag).</summary>
        public void Redirect(DiagnosticBag diagnostics)
        {
            _diagnostics = diagnostics;
            foreach (CompiledSubreport subreport in Subreports.Values) subreport.Report.Redirect(diagnostics);
        }

        /// <summary>Reports an error found while printing (e.g. a conditional color that is not a color).</summary>
        public void Error(string code, string message, SourceLocation location) => _diagnostics.Error(code, message, location);
    }

    /// <summary>A running total's compiled plan (spec §3.5); its values are computed by the band processor per row set.</summary>
    internal sealed class RunningTotalSpec
    {
        public RunningTotalSpec(RunningTotalDefinition definition, int evaluateLevel, int resetLevel)
        {
            Definition = definition;
            EvaluateLevel = evaluateLevel;
            ResetLevel = resetLevel;
        }

        public RunningTotalDefinition Definition { get; }

        /// <summary>The group level of evaluate="group" and reset="group" (-1 if none or unknown).</summary>
        public int EvaluateLevel { get; }

        public int ResetLevel { get; }

        public FieldType Type { get; set; } = FieldType.Number;
        public Evaluator? Of { get; set; }
        public Evaluator? EvaluateBy { get; set; }
        public Evaluator? ResetBy { get; set; }
    }
}
