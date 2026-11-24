using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Text;

namespace SimpleReports.Data.Sql
{
    /// <summary>
    /// Filter model → SQL condition (architecture §7.3), in the database's own semantics: plain comparisons, no
    /// <c>COLLATE</c>, no <c>ISNULL</c>, values as parameters (AD33). Returns null for a filter it cannot write;
    /// the engine re-checks the whole selection in memory anyway.
    /// </summary>
    internal sealed class FilterWriter
    {
        private readonly DataModel _model;
        private readonly ISqlDialect _dialect;
        private readonly List<DbParameter> _parameters;

        public FilterWriter(DataModel model, ISqlDialect dialect, List<DbParameter> parameters)
        {
            _model = model;
            _dialect = dialect;
            _parameters = parameters;
            FirstParameter = parameters.Count;
        }

        /// <summary>The parameter count before this writer added any; used to roll back a declined filter.</summary>
        public int FirstParameter { get; }

        public string? Write(FilterNode node)
        {
            switch (node)
            {
                case AndFilter and:
                    return Join(and.Operands, " AND ");
                case OrFilter or:
                    return Join(or.Operands, " OR ");
                case NotFilter not:
                    {
                        string? inner = Write(not.Operand);
                        if (inner == null) return null;
                        return not.Operand is AndFilter || not.Operand is OrFilter ? "NOT " + inner : "NOT (" + inner + ")";
                    }
                case CompareFilter compare:
                    {
                        FieldType? type = TypeOf(compare.Field);
                        if (type == null) return null;
                        return Column(compare.Field) + " " + CompareFilter.Symbol(compare.Op) + " " + Parameter(compare.Value, type.Value);
                    }
                case InFilter inFilter:
                    {
                        FieldType? type = TypeOf(inFilter.Field);
                        if (type == null || inFilter.Values.Count == 0) return null;
                        return Column(inFilter.Field) + " IN (" + string.Join(", ", inFilter.Values.Select(v => Parameter(v, type.Value))) + ")";
                    }
                case StartsWithFilter startsWith:
                    {
                        if (TypeOf(startsWith.Field) != FieldType.String) return null;
                        string pattern = _dialect.EscapeLike(startsWith.Prefix) + "%";
                        return Column(startsWith.Field) + " LIKE " + Parameter(Value.FromString(pattern), FieldType.String) + _dialect.LikeEscapeClause;
                    }
                case RangeFilter range:
                    {
                        FieldType? type = TypeOf(range.Field);
                        if (type == null) return null;
                        string column = Column(range.Field);
                        return "(" + column + (range.LowInclusive ? " >= " : " > ") + Parameter(range.Low, type.Value)
                            + " AND " + column + (range.HighInclusive ? " <= " : " < ") + Parameter(range.High, type.Value) + ")";
                    }
                case LikeFilter like:
                    {
                        if (TypeOf(like.Field) != FieldType.String) return null;
                        // Crystal's * and ? become % and _; everything else is literal (escaping only narrows the WHERE, AD33).
                        var pattern = new StringBuilder();
                        foreach (char c in like.Pattern)
                            pattern.Append(c == '*' ? "%" : c == '?' ? "_" : _dialect.EscapeLike(c.ToString()));
                        return Column(like.Field) + " LIKE " + Parameter(Value.FromString(pattern.ToString()), FieldType.String) + _dialect.LikeEscapeClause;
                    }
                case IsNullFilter isNull:
                    return TypeOf(isNull.Field) == null ? null : Column(isNull.Field) + " IS NULL";
                default:
                    return null;
            }
        }

        private string? Join(IReadOnlyList<FilterNode> operands, string separator)
        {
            var parts = new List<string>();
            foreach (FilterNode operand in operands)
            {
                string? part = Write(operand);
                if (part == null) return null;
                parts.Add(part);
            }
            return "(" + string.Join(separator, parts) + ")";
        }

        private string Column(FieldRef field) => SqlQueryBuilder.Column(field, _dialect);

        // Filter fields are always in the request model: the engine selects them for the in-memory re-check.
        private FieldType? TypeOf(FieldRef field) => _model.FindField(field)?.Type;

        private string Parameter(Value value, FieldType type)
        {
            string name = "p" + (_parameters.Count + 1).ToString(CultureInfo.InvariantCulture);
            _parameters.Add(_dialect.CreateParameter(name, value, type));
            return _dialect.ParameterMarker(name);
        }
    }
}
