using System;
using System.Collections.Generic;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.Expressions;

namespace SimpleReports.Engine
{
    /// <summary>The boolean section properties that can be set by a formula (spec §3.3, §3.4).</summary>
    internal enum SectionFlag
    {
        Suppress,
        SuppressBlank,
        KeepTogether,
        NewPageBefore,
        NewPageAfter,
        ResetPageNumberAfter,
        PrintAtBottomOfPage,
        Underlay,
    }

    /// <summary>
    /// A section to print, with the row set and row it is evaluated on (-1: no row), its conditional section properties
    /// as far as they do not depend on the page, and the subreport instances of its subreport elements.
    /// </summary>
    internal sealed class SectionInstance
    {
        private const int FlagCount = (int)SectionFlag.Underlay + 1;
        private readonly bool?[] _flags = new bool?[FlagCount];

        public SectionInstance(SectionDefinition section, Records records, int row, int level, bool firstOfGroup)
        {
            Section = section;
            Records = records;
            Row = row;
            Level = level;
            FirstOfGroup = firstOfGroup;
        }

        public SectionDefinition Section { get; }

        /// <summary>The row set the section is evaluated on: the main report's, or one subreport instance's.</summary>
        public Records Records { get; }

        public int Row { get; }

        /// <summary>Group index for group headers and footers, otherwise -1.</summary>
        public int Level { get; }

        /// <summary>The first header subsection of a group instance.</summary>
        public bool FirstOfGroup { get; }

        /// <summary>For <see cref="FirstOfGroup"/>: index of the group instance's last section instance.</summary>
        public int GroupEnd { get; set; } = -1;

        /// <summary>The instances of the section's subreport elements, in element order (spec §3.7).</summary>
        public List<SubreportInstance> Subreports { get; } = new List<SubreportInstance>();

        /// <summary>The property as resolved by the band processor; null when its formula depends on the page.</summary>
        public bool? Resolved(SectionFlag flag) => _flags[(int)flag];

        internal void Resolve(SectionFlag flag, bool value) => _flags[(int)flag] = value;
    }

    /// <summary>One run of a subreport for one parent section instance (spec §3.7): its own rows and sections.</summary>
    internal sealed class SubreportInstance
    {
        public SubreportInstance(CompiledSubreport subreport, Records records, IReadOnlyList<SectionInstance> sections)
        {
            Subreport = subreport;
            Records = records;
            Sections = sections;
        }

        public CompiledSubreport Subreport { get; }
        public Records Records { get; }

        /// <summary>
        /// The subreport's sections in print order, including its page header and footer, which print once, after its
        /// report header and at its end (K4 finding 5).
        /// </summary>
        public IReadOnlyList<SectionInstance> Sections { get; }

        /// <summary>No rows: "suppress blank subreport" hides the instance.</summary>
        public bool IsBlank => Records.Rows.Count == 0;
    }

    /// <summary>
    /// The evaluated state of one row set: the main report's, or one subreport instance's (spec §3.7: each instance is a
    /// fresh run). Rows, group boundaries and summaries come from the data phase; running totals from the band
    /// processor. <c>Previous</c>/<c>Next</c> and <c>RecordNumber</c> see only these rows.
    /// </summary>
    internal sealed class Records : IRunState
    {
        private Value[][] _runningTotals = Array.Empty<Value[]>();

        public Records(CompiledReport report, DataPhaseResult data, Value[] parameters)
        {
            Report = report;
            Data = data;
            Parameters = parameters;
        }

        public CompiledReport Report { get; }
        public DataPhaseResult Data { get; }

        /// <summary>The instance parameters (a subreport's link values, in link order); empty for a main report.</summary>
        public Value[] Parameters { get; }

        public IReadOnlyList<Value[]> Rows => Data.Rows;

        /// <summary>A context on <paramref name="row"/> (-1: no record; fields read the null row).</summary>
        public EvalContext Context(int row, int pageNumber, int totalPages)
        {
            bool inside = row >= 0 && row < Rows.Count;
            EvalContext context = Report.NewContext();
            context.Row = inside ? Rows[row] : NullRow;
            context.RowIndex = inside ? row : -1;
            context.Rows = Rows;
            context.RecordNumber = inside ? row + 1 : Rows.Count == 0 ? 1 : 0;   // without records Crystal counts 1 (em_main_*)
            context.PageNumber = pageNumber;
            context.TotalPageCount = totalPages;
            context.State = this;
            context.Parameters = Parameters;
            return context;
        }

        /// <summary>The row for sections printed without a record: nulls (or defaults with "convert null to default").</summary>
        /// <summary>
        /// Without any record all fields are null, also with "convert null to default" (em_main_default*): Crystal converts
        /// what it reads, and it read nothing.
        /// </summary>
        private Value[] NullRow => Rows.Count > 0 && Data.NullRow.Length == Report.ColumnCount ? Data.NullRow : new Value[Report.ColumnCount];

        public Value Summary(int id, int row) => id < 0 ? Value.Null : Data.Summaries[id][row];

        public Value RunningTotal(int id, int row) => _runningTotals[id][row];

        internal void SetRunningTotals(Value[][] values) => _runningTotals = values;

        /// <summary>Evaluates a boolean conditional; a null or failed result counts as false.</summary>
        public bool IsTrue(FormulaSource? condition, EvalContext context)
        {
            if (condition == null || !Report.Conditions.TryGetValue(condition, out CompiledCondition? compiled)) return false;
            if (!Report.TryEvaluate(compiled!.Evaluate, context, out Value v)) return false;
            bool result = !v.IsNull && v.Kind == ValueKind.Boolean && v.AsBoolean;
            Report.Coverage?.Count(compiled, this, context, v.IsNull ? CoverageOutcome.Null : result ? CoverageOutcome.True : CoverageOutcome.False);
            return result;
        }

        /// <summary>The formula exists and is not empty: a formula that is empty or only a comment counts as none (WP8 case w09).</summary>
        public bool HasFormula(FormulaSource? formula) => formula != null && Report.Conditions.ContainsKey(formula);

        /// <summary>
        /// A section property: with a formula, the formula's value (null: false); without one, the design value. The
        /// formula replaces the design value, also when the design value is set (WP8 case w09: suppress and new page
        /// after ticked in the design, with a formula, follow the formula).
        /// </summary>
        public bool Flag(SectionDefinition section, SectionFlag flag, EvalContext context)
        {
            FormulaSource? formula = section.Options.Conditionals.Get(Property(flag));
            return HasFormula(formula) ? IsTrue(formula, context) : Design(section.Options, flag);
        }

        internal static bool Design(SectionOptions options, SectionFlag flag)
        {
            switch (flag)
            {
                case SectionFlag.Suppress: return options.Suppress;
                case SectionFlag.SuppressBlank: return options.SuppressBlank;
                case SectionFlag.KeepTogether: return options.KeepTogether;
                case SectionFlag.NewPageBefore: return options.NewPageBefore;
                case SectionFlag.NewPageAfter: return options.NewPageAfter;
                case SectionFlag.ResetPageNumberAfter: return options.ResetPageNumberAfter;
                case SectionFlag.Underlay: return options.Underlay;
                default: return options.PrintAtBottomOfPage;
            }
        }

        internal static string Property(SectionFlag flag)
        {
            switch (flag)
            {
                case SectionFlag.Suppress: return "suppress";
                case SectionFlag.SuppressBlank: return "suppressBlank";
                case SectionFlag.KeepTogether: return "keepTogether";
                case SectionFlag.NewPageBefore: return "newPageBefore";
                case SectionFlag.NewPageAfter: return "newPageAfter";
                case SectionFlag.ResetPageNumberAfter: return "resetPageNumberAfter";
                case SectionFlag.Underlay: return "underlay";
                default: return "printAtBottomOfPage";
            }
        }
    }

    /// <summary>
    /// The band processor (architecture §8.1): turns one sorted and grouped row set into the stream of section instances
    /// in print order (report header, group headers, details, group footers, report footer), computes the running totals
    /// in print order, resolves the conditional section properties that do not depend on the page, and creates the
    /// subreport instances of the sections it emits. Page headers and footers of a main report are not in the stream (the
    /// paginator adds them); those of a subreport print once, as ordinary sections (K4 finding 5).
    /// </summary>
    internal sealed class BandProcessor
    {
        private static readonly SectionFlag[] AllFlags =
        {
            SectionFlag.Suppress, SectionFlag.SuppressBlank, SectionFlag.KeepTogether, SectionFlag.NewPageBefore,
            SectionFlag.NewPageAfter, SectionFlag.ResetPageNumberAfter, SectionFlag.PrintAtBottomOfPage, SectionFlag.Underlay,
        };

        private readonly ReportRun _run;
        private readonly Records _records;
        private readonly CompiledReport _report;

        private BandProcessor(ReportRun run, Records records)
        {
            _run = run;
            _records = records;
            _report = records.Report;
        }

        // ------------------------------------------------------------------ running totals

        /// <summary>
        /// Running totals (spec §3.5) over the rows of <paramref name="records"/> in print order: per record, the reset
        /// condition first, then the evaluate condition; the value on a row includes that row. They start from zero for
        /// every row set, so each subreport instance has its own (spec §3.7). False when a formula failed.
        /// </summary>
        public static bool RunningTotals(Records records)
        {
            CompiledReport report = records.Report;
            int count = records.Rows.Count;
            var values = new Value[report.RunningTotals.Count][];
            records.SetRunningTotals(values);
            EvalContext context = records.Context(-1, 0, 0);

            for (int id = 0; id < report.RunningTotals.Count; id++)
            {
                RunningTotalSpec rt = report.RunningTotals[id];
                values[id] = new Value[count];
                var aggregate = new Aggregate(report.Semantics);
                Value previousEvaluate = Value.Null, previousReset = Value.Null;
                for (int i = 0; i < count; i++)
                {
                    SetRow(context, records, i);
                    if (!Condition(records, rt.Definition.Reset, rt.ResetBy, rt.ResetLevel, context, i, ref previousReset, false, out bool reset)) return false;
                    if (reset) aggregate = new Aggregate(report.Semantics);
                    if (!Condition(records, rt.Definition.Evaluate, rt.EvaluateBy, rt.EvaluateLevel, context, i, ref previousEvaluate, true, out bool evaluate)) return false;
                    if (evaluate)
                    {
                        if (!report.TryEvaluate(rt.Of!, context, out Value v)) return false;
                        aggregate.Add(v);
                    }
                    values[id][i] = aggregate.Result(CompiledReport.Function(rt.Definition.Function));
                }
            }
            return true;
        }

        private static bool Condition(Records records, RunningTotalCondition kind, Evaluator? by, int level, EvalContext context, int row,
            ref Value previous, bool noneMeans, out bool result)
        {
            result = noneMeans;
            switch (kind)
            {
                case RunningTotalCondition.None:
                    return true;
                case RunningTotalCondition.Change:
                    {
                        if (!records.Report.TryEvaluate(by!, context, out Value v)) return false;
                        result = row == 0 ? noneMeans : records.Report.Semantics.SortCompare(previous, v) != 0;
                        previous = v;
                        return true;
                    }
                case RunningTotalCondition.Group:
                    result = level >= 0 && records.Data.GroupStart[level][row] && (row > 0 || noneMeans);
                    return true;
                case RunningTotalCondition.Formula:
                    {
                        if (!records.Report.TryEvaluate(by!, context, out Value v)) return false;
                        result = !v.IsNull && v.Kind == ValueKind.Boolean && v.AsBoolean;
                        return true;
                    }
                default:
                    return true;
            }
        }

        private static void SetRow(EvalContext context, Records records, int i)
        {
            context.Row = records.Rows[i];
            context.RowIndex = i;
            context.RecordNumber = i + 1;
        }

        // ------------------------------------------------------------------ section instances

        /// <summary>The section instances of <paramref name="records"/> in print order (running totals must be computed).</summary>
        public static List<SectionInstance> Sections(ReportRun run, Records records) => new BandProcessor(run, records).Emit();

        private List<SectionInstance> Emit()
        {
            var result = new List<SectionInstance>();
            IReadOnlyList<GroupDefinition> groups = _report.Definition.Groups;
            bool subreport = _report.Definition.IsSubreport;
            int count = _records.Rows.Count;
            var open = new int[groups.Count];
            for (int g = 0; g < open.Length; g++) open[g] = -1;

            void Add(SectionKind kind, int level, int row)
            {
                string? group = level >= 0 ? groups[level].Name : null;
                bool first = true;
                foreach (SectionDefinition s in _report.Definition.Sections)
                {
                    if (s.Kind != kind || s.Group != group) continue;
                    var instance = new SectionInstance(s, _records, row, level, kind == SectionKind.GroupHeader && first);
                    if (instance.FirstOfGroup) open[level] = result.Count;
                    Complete(instance);
                    result.Add(instance);
                    first = false;
                }
            }

            void Close(int level, int row)
            {
                Add(SectionKind.GroupFooter, level, row);
                if (open[level] >= 0 && open[level] < result.Count) result[open[level]].GroupEnd = result.Count - 1;
            }

            Add(SectionKind.ReportHeader, -1, count > 0 ? 0 : -1);
            if (subreport) Add(SectionKind.PageHeader, -1, count > 0 ? 0 : -1);
            for (int i = 0; i < count; i++)
            {
                int changed = groups.Count;
                for (int g = 0; g < groups.Count; g++)
                    if (_records.Data.GroupStart[g][i])
                    {
                        changed = g;
                        break;
                    }
                if (i > 0)
                    for (int g = groups.Count - 1; g >= changed; g--) Close(g, i - 1);
                for (int g = changed; g < groups.Count; g++) Add(SectionKind.GroupHeader, g, i);
                Add(SectionKind.Details, -1, i);
            }
            if (count > 0)
                for (int g = groups.Count - 1; g >= 0; g--) Close(g, count - 1);
            else
            {
                // Without records, Crystal prints the details and group sections once, as for a record of nulls (em_* cases).
                for (int g = 0; g < groups.Count; g++) Add(SectionKind.GroupHeader, g, -1);
                Add(SectionKind.Details, -1, -1);
                for (int g = groups.Count - 1; g >= 0; g--) Close(g, -1);
            }
            Add(SectionKind.ReportFooter, -1, count > 0 ? count - 1 : -1);
            if (subreport) Add(SectionKind.PageFooter, -1, count > 0 ? count - 1 : -1);
            return result;
        }

        /// <summary>Resolves the page-independent section properties and creates the subreport instances.</summary>
        private void Complete(SectionInstance instance)
        {
            SectionDefinition section = instance.Section;
            EvalContext? context = null;
            foreach (SectionFlag flag in AllFlags)
            {
                FormulaSource? formula = section.Options.Conditionals.Get(Records.Property(flag));
                if (!_records.HasFormula(formula))
                {
                    instance.Resolve(flag, Records.Design(section.Options, flag));
                    continue;
                }
                if (_report.Conditions[formula!].DependsOnPage) continue;
                context = context ?? _records.Context(instance.Row, 0, 0);
                instance.Resolve(flag, _records.Flag(section, flag, context));
            }

            // A suppressed section prints no subreport, so its instances are not run (as in Crystal).
            if (instance.Resolved(SectionFlag.Suppress) == true) return;
            foreach (ReportElement element in section.Elements)
                if (element is SubreportElement subreport && _report.Subreports.TryGetValue(subreport, out CompiledSubreport? compiled))
                {
                    SubreportInstance? sub = _run.Instance(compiled!, _records, instance.Row);
                    if (sub != null) instance.Subreports.Add(sub);
                }
        }
    }
}
