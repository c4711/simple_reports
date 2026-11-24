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
            AppendJoins(sql, JoinPlan(model), request.TableReplacements, dialect);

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

        // ------------------------------------------------------------------ join tree (§7.2)

        /// <summary>One table joined to the tables before it, with all links between them.</summary>
        private sealed class JoinStep
        {
            public JoinStep(TableDefinition table, IReadOnlyList<LinkDefinition> links)
            {
                Table = table;
                Links = links;
            }

            public TableDefinition Table { get; }
            public IReadOnlyList<LinkDefinition> Links { get; }
            public LinkType Type => Links.Count > 0 && Links[0].Type == LinkType.LeftOuter ? LinkType.LeftOuter : LinkType.Inner;

            public bool Mentions(string alias) => Links.Any(l => Same(l.From.Alias, alias) || Same(l.To.Alias, alias));
        }

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Links form a tree rooted at the first table, joined in link order (Crystal's link order). Then tables of which
        /// the request uses no field and that are joined only by unenforced links, and that no other table is joined
        /// through, are left out, as Crystal leaves them out (AD41).
        /// </summary>
        private static List<JoinStep> JoinPlan(DataModel model)
        {
            var plan = new List<JoinStep> { new JoinStep(model.Tables[0], Array.Empty<LinkDefinition>()) };
            var joined = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { model.Tables[0].Alias };
            var pending = model.Links.ToList();

            while (pending.Count > 0)
            {
                LinkDefinition? next = pending.FirstOrDefault(l => joined.Contains(l.From.Alias) != joined.Contains(l.To.Alias));
                if (next == null)
                {
                    LinkDefinition dangling = pending[0];
                    if (joined.Contains(dangling.From.Alias) && joined.Contains(dangling.To.Alias))
                        throw Error("SR3003", "Link " + dangling.From + " → " + dangling.To + " closes a cycle; links must form a tree.");
                    throw Error("SR3003", "Link " + dangling.From + " → " + dangling.To + " is not connected to the first table.");
                }

                // All links that bring in the same new table (multi-field joins).
                string newAlias = joined.Contains(next.From.Alias) ? next.To.Alias : next.From.Alias;
                var links = pending.Where(l =>
                    (Same(l.From.Alias, newAlias) && joined.Contains(l.To.Alias)) ||
                    (Same(l.To.Alias, newAlias) && joined.Contains(l.From.Alias))).ToList();

                TableDefinition table = model.FindTable(newAlias) ?? throw Error("SR3003", "Unknown table alias '" + newAlias + "' in a link.");
                plan.Add(new JoinStep(table, links));
                joined.Add(newAlias);
                foreach (LinkDefinition l in links) pending.Remove(l);
            }

            foreach (TableDefinition t in model.Tables)
                if (!joined.Contains(t.Alias))
                    throw Error("SR3003", "Table '" + t.Alias + "' is not linked to the first table.");

            bool changed = true;
            while (changed)
            {
                changed = false;
                for (int i = plan.Count - 1; i >= 1; i--)
                {
                    JoinStep step = plan[i];
                    if (step.Table.Fields.Count > 0 || step.Links.Any(l => l.Enforced)) continue;
                    if (plan.Any(other => other != step && other.Mentions(step.Table.Alias))) continue;
                    plan.RemoveAt(i);
                    changed = true;
                }
            }
            return plan;
        }

        private static void AppendJoins(StringBuilder sql, List<JoinStep> plan, IReadOnlyDictionary<string, string> replacements, ISqlDialect dialect)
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
