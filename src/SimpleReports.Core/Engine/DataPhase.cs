using System;
using System.Collections.Generic;
using System.Linq;
using SimpleReports.Data;
using SimpleReports.Expressions;

namespace SimpleReports.Engine
{
    /// <summary>Evaluates a formula; reports a runtime error (SR2501) and returns false when it fails.</summary>
    internal delegate bool TryEvaluate(Evaluator evaluator, EvalContext context, out Value value);

    /// <summary>A summary over all rows (<see cref="Level"/> -1) or per instance of a group level (AD20).</summary>
    internal sealed class SummarySpec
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

        /// <summary>The summary's value for each row: the value of the group instance (or report) the row belongs to.</summary>
        public Value[] Values { get; set; } = Array.Empty<Value>();
    }

    /// <summary>
    /// The data phase of one (sub)report (architecture §6.3, spec §3.5) on the fetched rows:
    /// <list type="number">
    /// <item>"convert null to default" replaces null field values (Q31, K8);</item>
    /// <item>the whole record selection is evaluated in memory, whatever the provider pushed (AD33); null is false;</item>
    /// <item>a stable sort, group keys first, then the record sort, with Crystal's comparison (AD6);</item>
    /// <item>group boundaries "on any change" for all levels;</item>
    /// <item>group and report summaries, declared and implicit (AD20), so group headers can show them.</item>
    /// </list>
    /// Running totals, <c>Previous</c>/<c>Next</c> and page numbers belong to the layout phase; formulas of this phase
    /// cannot use them (SR2104, checked by the compiler).
    /// </summary>
    internal sealed class DataPhase
    {
        private readonly CrystalSemantics _semantics;
        private readonly Func<EvalContext> _newContext;
        private readonly TryEvaluate _tryEvaluate;

        public DataPhase(CrystalSemantics semantics, Func<EvalContext> newContext, TryEvaluate tryEvaluate)
        {
            _semantics = semantics;
            _newContext = newContext;
            _tryEvaluate = tryEvaluate;
        }

        // ------------------------------------------------------------------ plan

        public bool ConvertNullToDefault { get; set; }

        public Evaluator? Selection { get; set; }

        public List<(Evaluator Key, bool Descending)> GroupKeys { get; } = new List<(Evaluator, bool)>();

        public List<(Evaluator Key, bool Descending)> SortKeys { get; } = new List<(Evaluator, bool)>();

        public List<SummarySpec> Summaries { get; } = new List<SummarySpec>();

        // ------------------------------------------------------------------ results

        /// <summary>The selected rows in print order.</summary>
        public IReadOnlyList<Value[]> Rows { get; private set; } = Array.Empty<Value[]>();

        /// <summary>GroupStart[level][row]: the row starts a new instance of the group at that level (and of all inner levels).</summary>
        public bool[][] GroupStart { get; private set; } = Array.Empty<bool[]>();

        /// <summary>The values of a row printed without a record: nulls, or the defaults with "convert null to default".</summary>
        public Value[] NullRow { get; private set; } = Array.Empty<Value>();

        /// <summary>Runs the phase on the fetched rows. False when a formula failed (the diagnostics say which).</summary>
        public bool Run(RowSet fetched)
        {
            IReadOnlyList<Value[]> source = fetched.Rows;
            NullRow = new Value[fetched.Fields.Count];
            if (ConvertNullToDefault)
            {
                // Q31/K8: null field values become their type's default (dates and times stay null).
                Value[] defaults = fetched.Fields.Select(f => CrystalSemantics.Default(f.Type)).ToArray();
                foreach (Value[] row in source)
                    for (int i = 0; i < row.Length; i++)
                        if (row[i].IsNull) row[i] = defaults[i];
                NullRow = defaults;
            }

            List<Value[]>? selected = Select(source);
            if (selected == null) return false;
            List<Value[]>? sorted = Sort(selected);
            if (sorted == null) return false;
            Rows = sorted;
            return Group() && Summarize();
        }

        private List<Value[]>? Select(IReadOnlyList<Value[]> source)
        {
            var rows = new List<Value[]>(source.Count);
            if (Selection == null)
            {
                rows.AddRange(source);
                return rows;
            }

            EvalContext context = Context(source);
            for (int i = 0; i < source.Count; i++)
            {
                SetRow(context, source, i);
                if (!_tryEvaluate(Selection, context, out Value keep)) return null;
                if (!keep.IsNull && keep.Kind == ValueKind.Boolean && keep.AsBoolean) rows.Add(source[i]);
            }
            return rows;
        }

        private List<Value[]>? Sort(List<Value[]> rows)
        {
            var keys = GroupKeys.Concat(SortKeys).ToArray();
            if (keys.Length == 0 || rows.Count < 2) return rows;

            EvalContext context = Context(rows);
            var keyed = new (Value[] Row, Value[] Keys, int Index)[rows.Count];
            for (int i = 0; i < rows.Count; i++)
            {
                SetRow(context, rows, i);
                var values = new Value[keys.Length];
                for (int k = 0; k < keys.Length; k++)
                    if (!_tryEvaluate(keys[k].Key, context, out values[k])) return null;
                keyed[i] = (rows[i], values, i);
            }

            Comparison<(Value[] Row, Value[] Keys, int Index)> compare = (a, b) =>
            {
                for (int k = 0; k < keys.Length; k++)
                {
                    int c = _semantics.SortCompare(a.Keys[k], b.Keys[k]);
                    if (c != 0) return keys[k].Descending ? -c : c;
                }
                return a.Index.CompareTo(b.Index);   // stable (AD6)
            };
            try
            {
                Array.Sort(keyed, compare);
            }
            catch (InvalidOperationException ex) when (ex.InnerException is FormulaRuntimeException inner)
            {
                throw inner;
            }
            return keyed.Select(k => k.Row).ToList();
        }

        private bool Group()
        {
            int count = Rows.Count, levels = GroupKeys.Count;
            EvalContext context = Context(Rows);
            var keys = new Value[count][];
            for (int i = 0; i < count; i++)
            {
                SetRow(context, Rows, i);
                keys[i] = new Value[levels];
                for (int g = 0; g < levels; g++)
                    if (!_tryEvaluate(GroupKeys[g].Key, context, out keys[i][g])) return false;
            }

            // "On any change": a change at a level starts new instances at that level and at all inner ones.
            GroupStart = new bool[levels][];
            for (int g = 0; g < levels; g++) GroupStart[g] = new bool[count];
            for (int i = 0; i < count; i++)
            {
                int changed = i == 0 ? 0 : levels;
                for (int g = 0; g < levels && i > 0; g++)
                    if (_semantics.SortCompare(keys[i - 1][g], keys[i][g]) != 0)
                    {
                        changed = g;
                        break;
                    }
                for (int g = changed; g < levels; g++) GroupStart[g][i] = true;
            }
            return true;
        }

        private bool Summarize()
        {
            int count = Rows.Count;
            EvalContext context = Context(Rows);
            foreach (SummarySpec s in Summaries)
            {
                s.Values = new Value[count];
                int start = 0;
                while (start < count)
                {
                    int end = start + 1;
                    if (s.Level < 0) end = count;
                    else while (end < count && !GroupStart[s.Level][end]) end++;
                    var aggregate = new Aggregate(_semantics);
                    for (int i = start; i < end; i++)
                    {
                        SetRow(context, Rows, i);
                        if (!_tryEvaluate(s.Argument, context, out Value v)) return false;
                        aggregate.Add(v);
                    }
                    Value result = aggregate.Result(s.Function);
                    for (int i = start; i < end; i++) s.Values[i] = result;
                    start = end;
                }
            }
            return true;
        }

        private EvalContext Context(IReadOnlyList<Value[]> rows)
        {
            EvalContext context = _newContext();
            context.Rows = rows;
            return context;
        }

        private static void SetRow(EvalContext context, IReadOnlyList<Value[]> rows, int i)
        {
            context.Row = rows[i];
            context.RowIndex = i;
            context.RecordNumber = i + 1;
        }
    }

    /// <summary>sum, count, average, minimum, maximum over non-null values; currency stays decimal.</summary>
    internal sealed class Aggregate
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
