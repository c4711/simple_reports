using System.Collections.Generic;
using SimpleReports.Data;

namespace SimpleReports.Expressions
{
    /// <summary>
    /// Translates the record selection into the public filter model the way Crystal pushes it
    /// (AD13, AD33): each top-level <c>and</c> conjunct that consists only of field-vs-constant
    /// comparisons, lists, <c>startswith</c>, <c>IsNull</c> and <c>and</c>/<c>or</c>/<c>not</c> is offered.
    /// Function calls, arithmetic and ranges are not pushed. The engine re-checks the whole selection in memory.
    /// </summary>
    internal static class SelectionTranslator
    {
        public static IReadOnlyList<FilterNode> Translate(Node selection, IReadOnlyDictionary<string, Value> parameters)
        {
            var result = new List<FilterNode>();
            foreach (Node conjunct in Conjuncts(selection))
            {
                FilterNode? filter = TryTranslate(conjunct, parameters);
                if (filter != null) result.Add(filter);
            }
            return result;
        }

        private static IEnumerable<Node> Conjuncts(Node node)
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

        private static FilterNode? TryTranslate(Node node, IReadOnlyDictionary<string, Value> parameters)
        {
            switch (node)
            {
                case BinaryNode b when b.Op == "and" || b.Op == "or":
                    {
                        FilterNode? left = TryTranslate(b.Left, parameters);
                        FilterNode? right = TryTranslate(b.Right, parameters);
                        if (left == null || right == null) return null;
                        var operands = new[] { left, right };
                        return b.Op == "and" ? new AndFilter(operands) : (FilterNode)new OrFilter(operands);
                    }

                case UnaryNode u when u.Op == "not":
                    {
                        FilterNode? operand = TryTranslate(u.Operand, parameters);
                        return operand == null ? null : new NotFilter(operand);
                    }

                case BinaryNode b when b.Op == "startswith":
                    {
                        if (b.Left is FieldNode f && TryConstant(b.Right, parameters, out Value prefix) && prefix.Kind == ValueKind.String)
                            return new StartsWithFilter(f.Field, prefix.AsString);
                        return null;
                    }

                case BinaryNode b when IsComparison(b.Op):
                    {
                        if (b.Left is FieldNode lf && TryConstant(b.Right, parameters, out Value rv) && !rv.IsNull)
                            return new CompareFilter(lf.Field, Op(b.Op), rv);
                        if (b.Right is FieldNode rf && TryConstant(b.Left, parameters, out Value lv) && !lv.IsNull)
                            return new CompareFilter(rf.Field, Flip(Op(b.Op)), lv);
                        return null;
                    }

                case InNode inNode:
                    {
                        if (!(inNode.Operand is FieldNode f) || !(inNode.Target is ArrayNode array)) return null;
                        var values = new List<Value>();
                        foreach (Node item in array.Items)
                        {
                            if (item is RangeNode || !TryConstant(item, parameters, out Value v) || v.IsNull) return null;
                            values.Add(v);
                        }
                        return values.Count == 0 ? null : new InFilter(f.Field, values);
                    }

                case CallNode call when call.Arguments.Count == 1 && call.Arguments[0] is FieldNode field
                                        && string.Equals(call.Name, "IsNull", System.StringComparison.OrdinalIgnoreCase):
                    return new IsNullFilter(field.Field);

                default:
                    return null;
            }
        }

        private static bool TryConstant(Node node, IReadOnlyDictionary<string, Value> parameters, out Value value)
        {
            switch (node)
            {
                case LiteralNode literal:
                    value = literal.Value;
                    return true;
                case ParameterNode p:
                    return parameters.TryGetValue(p.Name, out value);
                case UnaryNode u when u.Op == "-" && u.Operand is LiteralNode n && n.Value.Kind == ValueKind.Number:
                    value = Value.FromNumber(-n.Value.AsNumber);
                    return true;
                default:
                    value = Value.Null;
                    return false;
            }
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
