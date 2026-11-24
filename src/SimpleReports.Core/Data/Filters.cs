using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace SimpleReports.Data
{
    /// <summary>
    /// The public filter model offered to providers (AD13). Only data fields and constant values
    /// appear; parameters and other constant expressions are already replaced by their values.
    /// Core offers the predicates Crystal pushes to the database (AD33, K10); a provider writes them in the
    /// database's own semantics, and the engine re-checks the whole selection in memory afterwards.
    /// <see cref="object.ToString"/> gives a readable form in formula syntax, for diagnostics and tests.
    /// </summary>
    public abstract class FilterNode
    {
        private protected FilterNode()
        {
        }

        public override string ToString()
        {
            var text = new StringBuilder();
            Write(text, false);
            return text.ToString();
        }

        internal abstract void Write(StringBuilder text, bool nested);

        internal static string Literal(Value value)
        {
            switch (value.Kind)
            {
                case ValueKind.String: return "\"" + value.AsString.Replace("\"", "\"\"") + "\"";
                case ValueKind.Number: return NumberText(value.AsNumber);
                case ValueKind.Currency: return "$" + value.AsCurrency.ToString(CultureInfo.InvariantCulture);
                case ValueKind.Boolean: return value.AsBoolean ? "true" : "false";
                case ValueKind.Date: return "#" + value.AsDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "#";
                case ValueKind.DateTime: return "#" + value.AsDateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "#";
                case ValueKind.Time: return "#" + value.AsTime.ToString("c", CultureInfo.InvariantCulture) + "#";
                default: return "null";
            }
        }

        private static string NumberText(double d)
        {
            // AD29: no double.ToString; through decimal where it fits.
            if (Math.Abs(d) < 7.9e27) return ((decimal)d).ToString(CultureInfo.InvariantCulture);
            return d > 0 ? "1e28+" : "-1e28+";
        }
    }

    public enum CompareOp
    {
        Equal,
        NotEqual,
        Less,
        LessOrEqual,
        Greater,
        GreaterOrEqual,
    }

    public sealed class AndFilter : FilterNode
    {
        public AndFilter(IReadOnlyList<FilterNode> operands) { Operands = operands; }

        public IReadOnlyList<FilterNode> Operands { get; }

        internal override void Write(StringBuilder text, bool nested) => WriteJunction(text, Operands, " and ", nested);

        internal static void WriteJunction(StringBuilder text, IReadOnlyList<FilterNode> operands, string separator, bool nested)
        {
            if (nested) text.Append('(');
            for (int i = 0; i < operands.Count; i++)
            {
                if (i > 0) text.Append(separator);
                operands[i].Write(text, true);
            }
            if (nested) text.Append(')');
        }
    }

    public sealed class OrFilter : FilterNode
    {
        public OrFilter(IReadOnlyList<FilterNode> operands) { Operands = operands; }

        public IReadOnlyList<FilterNode> Operands { get; }

        internal override void Write(StringBuilder text, bool nested) => AndFilter.WriteJunction(text, Operands, " or ", nested);
    }

    public sealed class NotFilter : FilterNode
    {
        public NotFilter(FilterNode operand) { Operand = operand; }

        public FilterNode Operand { get; }

        internal override void Write(StringBuilder text, bool nested)
        {
            text.Append("not (");
            Operand.Write(text, false);
            text.Append(')');
        }
    }

    public sealed class CompareFilter : FilterNode
    {
        public CompareFilter(FieldRef field, CompareOp op, Value value)
        {
            Field = field;
            Op = op;
            Value = value;
        }

        public FieldRef Field { get; }
        public CompareOp Op { get; }
        public Value Value { get; }

        internal override void Write(StringBuilder text, bool nested) =>
            text.Append(Field).Append(' ').Append(Symbol(Op)).Append(' ').Append(Literal(Value));

        public static string Symbol(CompareOp op)
        {
            switch (op)
            {
                case CompareOp.Equal: return "=";
                case CompareOp.NotEqual: return "<>";
                case CompareOp.Less: return "<";
                case CompareOp.LessOrEqual: return "<=";
                case CompareOp.Greater: return ">";
                default: return ">=";
            }
        }
    }

    public sealed class InFilter : FilterNode
    {
        public InFilter(FieldRef field, IReadOnlyList<Value> values)
        {
            Field = field;
            Values = values;
        }

        public FieldRef Field { get; }
        public IReadOnlyList<Value> Values { get; }

        internal override void Write(StringBuilder text, bool nested) =>
            text.Append(Field).Append(" in [").Append(string.Join(", ", Values.Select(Literal))).Append(']');
    }

    /// <summary>
    /// <c>low &lt;= field &lt;= high</c>, each bound inclusive or exclusive. Date and date-time comparisons arrive as
    /// ranges with an inclusive lower and an exclusive upper bound (K10: a Date is a day range, a DateTime a one-second range).
    /// </summary>
    public sealed class RangeFilter : FilterNode
    {
        public RangeFilter(FieldRef field, Value low, Value high, bool lowInclusive, bool highInclusive)
        {
            Field = field;
            Low = low;
            High = high;
            LowInclusive = lowInclusive;
            HighInclusive = highInclusive;
        }

        public FieldRef Field { get; }
        public Value Low { get; }
        public Value High { get; }
        public bool LowInclusive { get; }
        public bool HighInclusive { get; }

        internal override void Write(StringBuilder text, bool nested) =>
            text.Append(Field).Append(" in ").Append(Literal(Low)).Append(' ')
                .Append(LowInclusive ? "" : "_").Append("to").Append(HighInclusive ? "" : "_").Append(' ').Append(Literal(High));
    }

    public sealed class StartsWithFilter : FilterNode
    {
        public StartsWithFilter(FieldRef field, string prefix)
        {
            Field = field;
            Prefix = prefix;
        }

        public FieldRef Field { get; }
        public string Prefix { get; }

        internal override void Write(StringBuilder text, bool nested) =>
            text.Append(Field).Append(" startswith ").Append(Literal(Value.FromString(Prefix)));
    }

    /// <summary>
    /// <c>field like pattern</c> in Crystal's syntax: <c>*</c> matches any run of characters, <c>?</c> one character,
    /// every other character is literal (K8). The provider translates the wildcards and escapes its own.
    /// </summary>
    public sealed class LikeFilter : FilterNode
    {
        public LikeFilter(FieldRef field, string pattern)
        {
            Field = field;
            Pattern = pattern;
        }

        public FieldRef Field { get; }
        public string Pattern { get; }

        internal override void Write(StringBuilder text, bool nested) =>
            text.Append(Field).Append(" like ").Append(Literal(Value.FromString(Pattern)));
    }

    public sealed class IsNullFilter : FilterNode
    {
        public IsNullFilter(FieldRef field) { Field = field; }

        public FieldRef Field { get; }

        internal override void Write(StringBuilder text, bool nested) => text.Append("IsNull(").Append(Field).Append(')');
    }
}
