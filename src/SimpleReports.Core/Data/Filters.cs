using System.Collections.Generic;

namespace SimpleReports.Data
{
    /// <summary>
    /// The public filter model offered to providers (AD13). Only data fields and constant values
    /// appear; parameters are already replaced by their values.
    /// </summary>
    public abstract class FilterNode
    {
        private protected FilterNode()
        {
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
    }

    public sealed class OrFilter : FilterNode
    {
        public OrFilter(IReadOnlyList<FilterNode> operands) { Operands = operands; }

        public IReadOnlyList<FilterNode> Operands { get; }
    }

    public sealed class NotFilter : FilterNode
    {
        public NotFilter(FilterNode operand) { Operand = operand; }

        public FilterNode Operand { get; }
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
    }

    public sealed class IsNullFilter : FilterNode
    {
        public IsNullFilter(FieldRef field) { Field = field; }

        public FieldRef Field { get; }
    }
}
