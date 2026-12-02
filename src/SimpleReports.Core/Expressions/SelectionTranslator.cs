using System;
using System.Collections.Generic;
using System.Linq;
using SimpleReports.Data;

namespace SimpleReports.Expressions
{
    /// <summary>What the translator needs from the report run.</summary>
    internal interface ISelectionScope
    {
        /// <summary>The declared type of a data field, or null if the report has no such field.</summary>
        FieldType? FieldType(FieldRef field);

        /// <summary>
        /// The value of an expression that reads no record data (literals, parameters, <c>Date(2026, 1, 31)</c>,
        /// <c>CurrentDate</c>, …); false when the expression depends on the record, the page, or fails.
        /// </summary>
        bool TryConstant(Node node, out Value value);
    }

    /// <summary>
    /// The pushability analysis (AD13, AD33, K10): translates the record selection into the public filter model the way
    /// Crystal pushes it to the database. Each top-level <c>and</c> conjunct is offered when it is built only from
    /// <list type="bullet">
    /// <item>a field compared with a constant (<c>= &lt;&gt; &lt; &lt;= &gt; &gt;=</c>), either side;</item>
    /// <item><c>in</c> with a list of constants and ranges, or a range (<c>to</c>, <c>_to</c>, <c>to_</c>, <c>_to_</c>);</item>
    /// <item><c>startswith</c> and <c>like</c> with a constant string;</item>
    /// <item><c>IsNull(field)</c> and a boolean field on its own;</item>
    /// <item><c>and</c>, <c>or</c>, <c>not</c> over the above.</item>
    /// </list>
    /// A constant is any expression without record data: literals, parameters (already resolved, AQ1), and constant
    /// function calls such as <c>Date(2026, 1, 31)</c>. Comparisons on Date fields, or with Date values, become day
    /// ranges; on DateTime fields one-second ranges (K10). Functions or arithmetic on the field side, formulas,
    /// <c>If</c>, <c>Previous</c>/<c>Next</c> and page numbers are not offered; such a conjunct stays in memory. The
    /// engine re-checks the whole selection in memory in any case, so offering a conjunct never changes the formula's
    /// rows beyond what Crystal's database does (AD33).
    /// </summary>
    internal static class SelectionTranslator
    {
        private static readonly TimeSpan Day = TimeSpan.FromDays(1);
        private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

        public static IReadOnlyList<FilterNode> Translate(Node selection, ISelectionScope scope)
        {
            var result = new List<FilterNode>();
            foreach (Node conjunct in Conjuncts(selection))
            {
                FilterNode? filter = TryTranslate(conjunct, scope);
                if (filter != null) result.Add(filter);
            }
            return result;
        }

        /// <summary>The operands of the top-level <c>and</c>s, left to right.</summary>
        public static IEnumerable<Node> Conjuncts(Node node)
        {
            if (node is BinaryNode b && b.Op == "and")
            {
                foreach (Node n in Conjuncts(b.Left)) yield return n;
                foreach (Node n in Conjuncts(b.Right)) yield return n;
            }
            else
            {
                yield return node;
            }
        }

        private static FilterNode? TryTranslate(Node node, ISelectionScope scope)
        {
            switch (node)
            {
                case BinaryNode b when b.Op == "and" || b.Op == "or":
                    {
                        FilterNode? left = TryTranslate(b.Left, scope);
                        FilterNode? right = TryTranslate(b.Right, scope);
                        if (left == null || right == null) return null;
                        return b.Op == "and" ? new AndFilter(Flatten<AndFilter>(left, right, f => f.Operands)) : (FilterNode)new OrFilter(Flatten<OrFilter>(left, right, f => f.Operands));
                    }

                case UnaryNode u when u.Op == "not":
                    {
                        FilterNode? operand = TryTranslate(u.Operand, scope);
                        return operand == null ? null : new NotFilter(operand);
                    }

                case FieldNode f when scope.FieldType(f.Field) == FieldType.Boolean:
                    return new CompareFilter(f.Field, CompareOp.Equal, Value.FromBoolean(true));

                case BinaryNode b when b.Op == "startswith" || b.Op == "like":
                    {
                        if (!(b.Left is FieldNode f) || scope.FieldType(f.Field) != FieldType.String) return null;
                        if (!scope.TryConstant(b.Right, out Value text) || text.Kind != ValueKind.String) return null;
                        return b.Op == "startswith" ? new StartsWithFilter(f.Field, text.AsString) : (FilterNode)new LikeFilter(f.Field, text.AsString);
                    }

                case BinaryNode b when IsComparison(b.Op):
                    {
                        if (b.Left is FieldNode lf && scope.FieldType(lf.Field) is FieldType lt && scope.TryConstant(b.Right, out Value rv))
                            return Compare(lf.Field, lt, Op(b.Op), rv);
                        if (b.Right is FieldNode rf && scope.FieldType(rf.Field) is FieldType rt && scope.TryConstant(b.Left, out Value lv))
                            return Compare(rf.Field, rt, Flip(Op(b.Op)), lv);
                        return null;
                    }

                case InNode inNode:
                    {
                        if (!(inNode.Operand is FieldNode f) || !(scope.FieldType(f.Field) is FieldType type)) return null;
                        if (inNode.Target is RangeNode range) return Range(f.Field, type, range, scope);
                        if (!(inNode.Target is ArrayNode array) || array.Items.Count == 0) return null;

                        var values = new List<Value>();
                        var parts = new List<FilterNode>();
                        foreach (Node item in array.Items)
                        {
                            if (item is RangeNode r)
                            {
                                FilterNode? part = Range(f.Field, type, r, scope);
                                if (part == null) return null;
                                parts.Add(part);
                            }
                            else
                            {
                                if (!scope.TryConstant(item, out Value v) || v.IsNull) return null;
                                if (IsTemporal(type, v)) parts.Add(Compare(f.Field, type, CompareOp.Equal, v)!);
                                else values.Add(v);
                            }
                        }
                        if (values.Count > 0) parts.Insert(0, values.Count == 1 ? new CompareFilter(f.Field, CompareOp.Equal, values[0]) : (FilterNode)new InFilter(f.Field, values));
                        return parts.Count == 1 ? parts[0] : new OrFilter(parts);
                    }

                case CallNode call when call.Arguments.Count == 1 && call.Arguments[0] is FieldNode field && scope.FieldType(field.Field) != null
                                        && string.Equals(call.Name, "IsNull", StringComparison.OrdinalIgnoreCase):
                    return new IsNullFilter(field.Field);

                default:
                    return null;
            }
        }

        private static IReadOnlyList<FilterNode> Flatten<T>(FilterNode left, FilterNode right, Func<T, IReadOnlyList<FilterNode>> operands)
            where T : FilterNode
        {
            var list = new List<FilterNode>();
            foreach (FilterNode f in new[] { left, right })
            {
                if (f is T same) list.AddRange(operands(same));
                else list.Add(f);
            }
            return list;
        }

        /// <summary>A date comparison is by day when the field or the value is a Date, otherwise by second (K10, K8).</summary>
        private static bool IsTemporal(FieldType type, Value v) =>
            type == FieldType.Date || type == FieldType.DateTime || v.Kind == ValueKind.Date || v.Kind == ValueKind.DateTime;

        private static TimeSpan Unit(FieldType type, Value v) =>
            type == FieldType.Date || v.Kind == ValueKind.Date ? Day : Second;

        private static Value Floor(Value v, TimeSpan unit) =>
            Value.FromDateTime(unit == Day ? v.AsDateTime.Date : v.AsDateTime);

        private static FilterNode? Compare(FieldRef field, FieldType type, CompareOp op, Value value)
        {
            if (value.IsNull) return null;
            if (!IsTemporal(type, value) || !(value.Kind == ValueKind.Date || value.Kind == ValueKind.DateTime))
                return IsTemporal(type, value) ? null : new CompareFilter(field, op, value);

            TimeSpan unit = Unit(type, value);
            Value low = Floor(value, unit);
            if (!TryAdd(low, unit, out Value high)) return null;
            switch (op)
            {
                case CompareOp.Equal: return new RangeFilter(field, low, high, true, false);
                case CompareOp.NotEqual:
                    return new OrFilter(new FilterNode[] { new CompareFilter(field, CompareOp.Less, low), new CompareFilter(field, CompareOp.GreaterOrEqual, high) });
                case CompareOp.Less: return new CompareFilter(field, CompareOp.Less, low);
                case CompareOp.LessOrEqual: return new CompareFilter(field, CompareOp.Less, high);
                case CompareOp.Greater: return new CompareFilter(field, CompareOp.GreaterOrEqual, high);
                default: return new CompareFilter(field, CompareOp.GreaterOrEqual, low);
            }
        }

        private static FilterNode? Range(FieldRef field, FieldType type, RangeNode range, ISelectionScope scope)
        {
            if (!scope.TryConstant(range.Lower, out Value low) || low.IsNull) return null;
            if (!scope.TryConstant(range.Upper, out Value high) || high.IsNull) return null;
            bool lowTemporal = IsTemporal(type, low), highTemporal = IsTemporal(type, high);
            if (lowTemporal != highTemporal) return null;
            if (!lowTemporal) return new RangeFilter(field, low, high, range.LowerIncluded, range.UpperIncluded);
            if (!(low.Kind == ValueKind.Date || low.Kind == ValueKind.DateTime) || !(high.Kind == ValueKind.Date || high.Kind == ValueKind.DateTime)) return null;

            // Half-open [from, to) in the comparison's unit, as Crystal writes it (K10: the upper bound becomes "< t + 1 s").
            TimeSpan lowUnit = Unit(type, low), highUnit = Unit(type, high);
            Value from = Floor(low, lowUnit), to = Floor(high, highUnit);
            if (!range.LowerIncluded && !TryAdd(from, lowUnit, out from)) return null;
            if (range.UpperIncluded && !TryAdd(to, highUnit, out to)) return null;
            return new RangeFilter(field, from, to, true, false);
        }

        private static bool TryAdd(Value v, TimeSpan unit, out Value result)
        {
            DateTime t = v.AsDateTime;
            if (DateTime.MaxValue - t < unit)
            {
                result = Value.Null;
                return false;
            }
            result = Value.FromDateTime(t + unit);
            return true;
        }

        private static bool IsComparison(string op) => op == "=" || op == "<>" || op == "<" || op == "<=" || op == ">" || op == ">=";

        private static CompareOp Op(string op)
        {
            switch (op)
            {
                case "=": return CompareOp.Equal;
                case "<>": return CompareOp.NotEqual;
                case "<": return CompareOp.Less;
                case "<=": return CompareOp.LessOrEqual;
                case ">": return CompareOp.Greater;
                default: return CompareOp.GreaterOrEqual;
            }
        }

        private static CompareOp Flip(CompareOp op)
        {
            switch (op)
            {
                case CompareOp.Less: return CompareOp.Greater;
                case CompareOp.LessOrEqual: return CompareOp.GreaterOrEqual;
                case CompareOp.Greater: return CompareOp.Less;
                case CompareOp.GreaterOrEqual: return CompareOp.LessOrEqual;
                default: return op;
            }
        }
    }
}
