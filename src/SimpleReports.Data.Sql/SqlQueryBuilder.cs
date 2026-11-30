using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Text;
using SimpleReports.Diagnostics;

namespace SimpleReports.Data.Sql
{
    /// <summary>A generated query: SQL text plus parameters, and what it restricts (AD12, §7.4).</summary>
    public sealed class SqlQuery
    {
        public SqlQuery(string text, IReadOnlyList<DbParameter> parameters, IReadOnlyList<int> appliedFilters)
            : this(text, parameters, appliedFilters, false)
        {
        }

        public SqlQuery(string text, IReadOnlyList<DbParameter> parameters, IReadOnlyList<int> appliedFilters, bool partitionFilterApplied)
        {
            Text = text;
            Parameters = parameters;
            AppliedFilters = appliedFilters;
            PartitionFilterApplied = partitionFilterApplied;
        }

        public string Text { get; }
        public IReadOnlyList<DbParameter> Parameters { get; }

        /// <summary>Indices into <see cref="DataRequest.Filters"/> of the filters in the WHERE clause.</summary>
        public IReadOnlyList<int> AppliedFilters { get; }

        /// <summary>True when the WHERE clause restricts the rows to <see cref="DataRequest.PartitionValues"/>.</summary>
        public bool PartitionFilterApplied { get; }
    }

    /// <summary>
    /// Builds <c>SELECT … FROM … JOIN … WHERE … ORDER BY</c> from a <see cref="DataRequest"/> (architecture §7.2–7.4).
    /// Only <c>SELECT</c> is ever generated; all values are parameters; identifiers are validated and quoted by the dialect.
    /// </summary>
    public static class SqlQueryBuilder
    {
        public static SqlQuery Build(DataRequest request, ISqlDialect dialect)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (dialect == null) throw new ArgumentNullException(nameof(dialect));
            DataModel model = request.Model;
            IReadOnlyList<JoinStep> plan = JoinPlan.Create(model);

            var sql = new StringBuilder("SELECT ");
            IReadOnlyList<RowField> fields = request.Fields;
            if (fields.Count == 0) sql.Append("1 AS ").Append(dialect.QuoteIdentifier("sr_dummy"));
            for (int i = 0; i < fields.Count; i++)
            {
                if (i > 0) sql.Append(", ");
                sql.Append(Column(fields[i].Field, dialect)).Append(" AS ").Append(dialect.QuoteIdentifier(fields[i].Field.Name));
            }

            sql.Append(" FROM ");
            AppendJoins(sql, plan, request.TableReplacements, dialect);

            // Filters first (AD13); then the subreport partition with the parameters that are left (§7.4).
            var parameters = new List<DbParameter>();
            var applied = new List<int>();
            var conditions = new List<string>();
            for (int i = 0; i < request.Filters.Count; i++)
            {
                var writer = new FilterWriter(model, dialect, parameters);
                string? condition = writer.Write(request.Filters[i]);
                if (condition == null || parameters.Count > dialect.MaxParameters)
                {
                    parameters.RemoveRange(writer.FirstParameter, parameters.Count - writer.FirstParameter);
                    continue;
                }
                conditions.Add(condition);
                applied.Add(i);
            }

            bool partitioned = false;
            if (request.PartitionBy.Count > 0)
            {
                string? partition = Partition(request, dialect, parameters);
                if (partition != null)
                {
                    conditions.Add(partition);
                    partitioned = true;
                }
            }
            if (conditions.Count > 0) sql.Append(" WHERE ").Append(string.Join(" AND ", conditions));

            if (request.Sort.Count > 0)
            {
                // A column may appear once (SQL Server); a repeated key adds nothing to the order anyway.
                var keys = new List<SortKey>();
                foreach (SortKey k in request.Sort)
                    if (!keys.Any(x => x.Field.Equals(k.Field))) keys.Add(k);
                sql.Append(" ORDER BY ").Append(string.Join(", ", keys.Select(k => Column(k.Field, dialect) + (k.Descending ? " DESC" : ""))));
            }

            return new SqlQuery(sql.ToString(), parameters, applied, partitioned);
        }

        /// <summary>A <see cref="ReportException"/> with one data diagnostic (SR3xxx).</summary>
        public static ReportException Error(string code, string message) =>
            new ReportException(new[] { new Diagnostic(code, DiagnosticSeverity.Error, message, SourceLocation.None) });

        internal static string Column(FieldRef field, ISqlDialect dialect) =>
            dialect.QuoteIdentifier(field.Alias) + "." + dialect.QuoteIdentifier(field.Field);

        // ------------------------------------------------------------------ joins (§7.2, JoinPlan)

        private static void AppendJoins(StringBuilder sql, IReadOnlyList<JoinStep> plan, IReadOnlyDictionary<string, string> replacements, ISqlDialect dialect)
        {
            sql.Append(TableReference(plan[0].Table, replacements, dialect));
            for (int i = 1; i < plan.Count; i++)
            {
                JoinStep step = plan[i];
                sql.Append(step.Type == LinkType.LeftOuter ? " LEFT OUTER JOIN " : " INNER JOIN ");
                sql.Append(TableReference(step.Table, replacements, dialect));
                sql.Append(" ON ");
                sql.Append(string.Join(" AND ", step.Links.Select(l => Column(l.From, dialect) + " = " + Column(l.To, dialect))));
            }
        }

        /// <summary>H6: a replacement names another table of the same shape; it goes through the same validation.</summary>
        private static string TableReference(TableDefinition table, IReadOnlyDictionary<string, string> replacements, ISqlDialect dialect)
        {
            string name = replacements.TryGetValue(table.Name, out string? replacement) ? replacement! : table.Name;
            return dialect.QuoteTable(name) + " AS " + dialect.QuoteIdentifier(table.Alias);
        }

        // ------------------------------------------------------------------ subreport partition (§7.4)

        /// <summary>
        /// <c>link IN (…)</c> for one link field, <c>(a = … AND b = …) OR …</c> for several; null when the tuples do not fit
        /// the parameters that are left. Tuples with a null match no row and are left out.
        /// </summary>
        private static string? Partition(DataRequest request, ISqlDialect dialect, List<DbParameter> parameters)
        {
            IReadOnlyList<FieldRef> by = request.PartitionBy;
            var tuples = request.PartitionValues.Where(t => t.All(v => !v.IsNull)).ToList();
            if (tuples.Count * by.Count > dialect.MaxParameters - parameters.Count) return null;
            if (tuples.Count == 0) return "1 = 0";

            var types = by.Select(f => request.Model.FindField(f)!.Type).ToArray();
            string Parameter(Value value, FieldType type)
            {
                string name = "p" + (parameters.Count + 1).ToString(CultureInfo.InvariantCulture);
                parameters.Add(dialect.CreateParameter(name, value, type));
                return dialect.ParameterMarker(name);
            }

            if (by.Count == 1)
                return Column(by[0], dialect) + " IN (" + string.Join(", ", tuples.Select(t => Parameter(t[0], types[0]))) + ")";
            return "(" + string.Join(" OR ", tuples.Select(t =>
                "(" + string.Join(" AND ", by.Select((f, i) => Column(f, dialect) + " = " + Parameter(t[i], types[i]))) + ")")) + ")";
        }
    }
}
