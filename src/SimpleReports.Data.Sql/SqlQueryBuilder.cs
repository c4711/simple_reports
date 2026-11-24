using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using SimpleReports.Diagnostics;

namespace SimpleReports.Data.Sql
{
    /// <summary>What differs between databases (AD11).</summary>
    public interface ISqlDialect
    {
        /// <summary>Validates and quotes a (possibly schema-qualified) identifier; throws <see cref="ReportException"/> (SR3101) if invalid.</summary>
        string QuoteTable(string name);

        /// <summary>Validates and quotes a column name or alias.</summary>
        string QuoteIdentifier(string name);

        /// <summary>Creates a parameter for a value; <paramref name="name"/> is the marker without prefix.</summary>
        DbParameter CreateParameter(string name, Value value, FieldType fieldType);

        /// <summary>The marker for a parameter in SQL text, e.g. <c>@p1</c>.</summary>
        string ParameterMarker(string name);

        /// <summary>Escapes LIKE wildcards in a literal prefix; the result is used with <see cref="LikeEscapeClause"/>.</summary>
        string EscapeLike(string prefix);

        string LikeEscapeClause { get; }

        int MaxParameters { get; }
    }

    /// <summary>A generated query: SQL text plus parameters, and which filters it contains (AD12).</summary>
    public sealed class SqlQuery
    {
        public SqlQuery(string text, IReadOnlyList<DbParameter> parameters, IReadOnlyList<int> appliedFilters)
        {
            Text = text;
            Parameters = parameters;
            AppliedFilters = appliedFilters;
        }

        public string Text { get; }
        public IReadOnlyList<DbParameter> Parameters { get; }
        public IReadOnlyList<int> AppliedFilters { get; }
    }

    /// <summary>
    /// Builds <c>SELECT … FROM … JOIN … WHERE … ORDER BY</c> from a <see cref="DataRequest"/> (architecture §7.2, §7.3).
    /// All values are parameters; identifiers are validated and quoted by the dialect.
    /// </summary>
    public static class SqlQueryBuilder
    {
        public static SqlQuery Build(DataRequest request, ISqlDialect dialect)
        {
            DataModel model = request.Model;
            if (model.Tables.Count == 0)
                throw Error("SR3002", "The report has no tables in <Data>.");

            var sql = new StringBuilder("SELECT ");
            IReadOnlyList<RowField> fields = request.Fields;
            if (fields.Count == 0) sql.Append("1 AS ").Append(dialect.QuoteIdentifier("sr_dummy"));
            for (int i = 0; i < fields.Count; i++)
            {
                if (i > 0) sql.Append(", ");
                sql.Append(Column(fields[i].Field, dialect)).Append(" AS ").Append(dialect.QuoteIdentifier(fields[i].Field.Name));
            }

            sql.Append(" FROM ");
            AppendJoins(sql, model, request.TableReplacements, dialect);

            var parameters = new List<DbParameter>();
            var applied = new List<int>();
            var conditions = new List<string>();
            for (int i = 0; i < request.Filters.Count; i++)
            {
                var builder = new FilterWriter(model, dialect, parameters);
                string? condition = builder.Write(request.Filters[i]);
                if (condition == null || parameters.Count > dialect.MaxParameters)
                {
                    parameters.RemoveRange(builder.FirstParameter, parameters.Count - builder.FirstParameter);
                    continue;
                }
                conditions.Add(condition);
                applied.Add(i);
            }
            if (conditions.Count > 0) sql.Append(" WHERE ").Append(string.Join(" AND ", conditions));

            if (request.Sort.Count > 0)
            {
                sql.Append(" ORDER BY ");
                // A column may appear once (SQL Server); a repeated key adds nothing to the order anyway.
                var keys = new List<SortKey>();
                foreach (SortKey k in request.Sort)
                    if (!keys.Any(x => x.Field.Equals(k.Field))) keys.Add(k);
                sql.Append(string.Join(", ", keys.Select(k => Column(k.Field, dialect) + (k.Descending ? " DESC" : ""))));
            }

            return new SqlQuery(sql.ToString(), parameters, applied);
        }

        private static string Column(FieldRef field, ISqlDialect dialect) =>
            dialect.QuoteIdentifier(field.Alias) + "." + dialect.QuoteIdentifier(field.Field);

        /// <summary>Links form a tree rooted at the first table, in link order (Crystal's link order).</summary>
        private static void AppendJoins(StringBuilder sql, DataModel model, IReadOnlyDictionary<string, string> replacements, ISqlDialect dialect)
        {
            TableDefinition root = model.Tables[0];
            sql.Append(TableReference(root, replacements, dialect));
            var joined = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { root.Alias };
            var pending = model.Links.ToList();

            while (pending.Count > 0)
            {
                // Group links that bring in the same new table (multi-field joins).
                LinkDefinition? next = pending.FirstOrDefault(l => joined.Contains(l.From.Alias) != joined.Contains(l.To.Alias));
                if (next == null)
                {
                    LinkDefinition dangling = pending[0];
                    if (joined.Contains(dangling.From.Alias) && joined.Contains(dangling.To.Alias))
                        throw Error("SR3003", "Link " + dangling.From + " → " + dangling.To + " closes a cycle; links must form a tree.");
                    throw Error("SR3003", "Link " + dangling.From + " → " + dangling.To + " is not connected to the first table.");
                }

                string newAlias = joined.Contains(next.From.Alias) ? next.To.Alias : next.From.Alias;
                var links = pending.Where(l =>
                    (string.Equals(l.From.Alias, newAlias, StringComparison.OrdinalIgnoreCase) && joined.Contains(l.To.Alias)) ||
                    (string.Equals(l.To.Alias, newAlias, StringComparison.OrdinalIgnoreCase) && joined.Contains(l.From.Alias))).ToList();

                TableDefinition table = model.FindTable(newAlias) ?? throw Error("SR3003", "Unknown table alias '" + newAlias + "' in a link.");
                sql.Append(next.Type == LinkType.LeftOuter ? " LEFT OUTER JOIN " : " INNER JOIN ");
                sql.Append(TableReference(table, replacements, dialect));
                sql.Append(" ON ");
                sql.Append(string.Join(" AND ", links.Select(l => Column(l.From, dialect) + " = " + Column(l.To, dialect))));

                joined.Add(newAlias);
                foreach (LinkDefinition l in links) pending.Remove(l);
            }

            foreach (TableDefinition t in model.Tables)
                if (!joined.Contains(t.Alias))
                    throw Error("SR3003", "Table '" + t.Alias + "' is not linked to the first table.");
        }

        private static string TableReference(TableDefinition table, IReadOnlyDictionary<string, string> replacements, ISqlDialect dialect)
        {
            string name = replacements.TryGetValue(table.Name, out string? replacement) ? replacement! : table.Name;
            return dialect.QuoteTable(name) + " AS " + dialect.QuoteIdentifier(table.Alias);
        }

        /// <summary>A <see cref="ReportException"/> with one data diagnostic (SR3xxx).</summary>
        public static ReportException Error(string code, string message) =>
            new ReportException(new[] { new Diagnostic(code, DiagnosticSeverity.Error, message, SourceLocation.None) });

        /// <summary>Filter model → SQL condition (§7.3). Returns null for filters it cannot write.</summary>
        private sealed class FilterWriter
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
                            return Column(compare.Field, _dialect) + " " + Operator(compare.Op) + " " + Parameter(compare.Value, type.Value);
                        }
                    case InFilter inFilter:
                        {
                            FieldType? type = TypeOf(inFilter.Field);
                            if (type == null) return null;
                            return Column(inFilter.Field, _dialect) + " IN (" + string.Join(", ", inFilter.Values.Select(v => Parameter(v, type.Value))) + ")";
                        }
                    case StartsWithFilter startsWith:
                        {
                            if (TypeOf(startsWith.Field) != FieldType.String) return null;
                            string pattern = _dialect.EscapeLike(startsWith.Prefix) + "%";
                            return Column(startsWith.Field, _dialect) + " LIKE " + Parameter(Value.FromString(pattern), FieldType.String) + _dialect.LikeEscapeClause;
                        }
                    case RangeFilter range:
                        {
                            FieldType? type = TypeOf(range.Field);
                            if (type == null) return null;
                            string column = Column(range.Field, _dialect);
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
                            return Column(like.Field, _dialect) + " LIKE " + Parameter(Value.FromString(pattern.ToString()), FieldType.String) + _dialect.LikeEscapeClause;
                        }
                    case IsNullFilter isNull:
                        return TypeOf(isNull.Field) == null ? null : Column(isNull.Field, _dialect) + " IS NULL";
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

            // Filter fields are always in the request model: the engine selects them for the in-memory re-check.
            private FieldType? TypeOf(FieldRef field) => _model.FindField(field)?.Type;

            private string Parameter(Value value, FieldType type)
            {
                string name = "p" + (_parameters.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                _parameters.Add(_dialect.CreateParameter(name, value, type));
                return _dialect.ParameterMarker(name);
            }

            private static string Operator(CompareOp op)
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
    }

    /// <summary>Executes a <see cref="DataRequest"/> through ADO.NET (architecture §7, AD11).</summary>
    public abstract class SqlDataProvider : IDataProvider
    {
        protected abstract ISqlDialect Dialect { get; }

        protected abstract DbConnection OpenConnection();

        protected virtual int CommandTimeoutSeconds => 60;

        public FetchResult Fetch(DataRequest request, System.Threading.CancellationToken cancellationToken)
        {
            SqlQuery query = SqlQueryBuilder.Build(request, Dialect);
            IReadOnlyList<RowField> fields = request.Fields;
            var rows = new List<Value[]>();
            try
            {
                using (DbConnection connection = OpenConnection())
                using (DbCommand command = connection.CreateCommand())
                {
                    command.CommandText = query.Text;
                    command.CommandTimeout = CommandTimeoutSeconds;
                    foreach (DbParameter p in query.Parameters) command.Parameters.Add(p);
                    using (DbDataReader reader = command.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            if (rows.Count >= request.RowLimit)
                                throw SqlQueryBuilder.Error("SR3010", "The report reads more than " + request.RowLimit.ToString(System.Globalization.CultureInfo.InvariantCulture) + " rows (row limit).");
                            var row = new Value[fields.Count];
                            for (int i = 0; i < fields.Count; i++) row[i] = Read(reader, i, fields[i].Type);
                            rows.Add(row);
                        }
                    }
                }
            }
            catch (DbException ex)
            {
                throw SqlQueryBuilder.Error("SR3001", "SQL error: " + ex.Message);
            }
            return new FetchResult(new RowSet(fields, rows), query.AppliedFilters);
        }

        /// <summary>Reads one value; strings lose their trailing blanks, date-times keep seconds (K8, K10).</summary>
        protected virtual Value Read(DbDataReader reader, int ordinal, FieldType type)
        {
            if (reader.IsDBNull(ordinal)) return Value.Null;
            object raw = reader.GetValue(ordinal);
            if (type == FieldType.String) return Value.FromString(Convert.ToString(raw, System.Globalization.CultureInfo.InvariantCulture)!.TrimEnd(' '));
            return Value.FromObject(raw, type);
        }
    }

    /// <summary>Identifier rules shared by dialects that quote with brackets or double quotes.</summary>
    public static class SqlIdentifiers
    {
        private static readonly Regex Valid = new Regex(@"^[A-Za-z_][A-Za-z0-9_ $#@.]*$", RegexOptions.CultureInvariant);

        public static void Validate(string name)
        {
            if (!Valid.IsMatch(name) || name.Contains("..") || name.EndsWith(".", StringComparison.Ordinal))
                throw SqlQueryBuilder.Error("SR3101", "Invalid SQL identifier '" + name + "'.");
        }
    }
}
