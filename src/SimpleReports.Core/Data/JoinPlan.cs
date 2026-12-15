using System;
using System.Collections.Generic;
using System.Linq;
using SimpleReports.Diagnostics;

namespace SimpleReports.Data
{
    /// <summary>One table joined to the tables before it, with all links between them.</summary>
    public sealed class JoinStep
    {
        internal JoinStep(TableDefinition table, IReadOnlyList<LinkDefinition> links)
        {
            Table = table;
            Links = links;
        }

        public TableDefinition Table { get; }

        /// <summary>Empty for the first table.</summary>
        public IReadOnlyList<LinkDefinition> Links { get; }

        public LinkType Type => Links.Count > 0 && Links[0].Type == LinkType.LeftOuter ? LinkType.LeftOuter : LinkType.Inner;

        internal bool Mentions(string alias) => Links.Any(l => JoinPlan.Same(l.From.Alias, alias) || JoinPlan.Same(l.To.Alias, alias));
    }

    /// <summary>
    /// The order in which a provider joins the tables of a model (architecture §7.2); the SQL and the in-memory providers
    /// share it, so that they join alike. Core itself joins nothing (Q3).
    /// </summary>
    public static class JoinPlan
    {
        internal static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Links form a tree rooted at the first table that can reach every table without reversing a <c>leftOuter</c>
        /// link (preferring a table that is used or has an enforced link), joined in link order (Crystal's link order).
        /// Then tables of which the request uses no field and that are joined only by unenforced links, and that no
        /// other table is joined through, are left out, as Crystal leaves them out (AD41). Throws
        /// <see cref="ReportException"/>: SR3002 without tables, SR3003 when the links are not a tree over all tables.
        /// </summary>
        public static IReadOnlyList<JoinStep> Create(DataModel model)
        {
            if (model == null) throw new ArgumentNullException(nameof(model));
            if (model.Tables.Count == 0) throw Error(DiagnosticCodes.NoTables, "The report has no tables in <Data>.");

            List<JoinStep>? plan = null;
            bool HasEnforced(TableDefinition t) =>
                model.Links.Any(l => l.Enforced && (Same(l.From.Alias, t.Alias) || Same(l.To.Alias, t.Alias)));

            foreach (TableDefinition root in model.Tables.OrderByDescending(t => t.Fields.Count > 0 || HasEnforced(t)))
            {
                plan = TryBuild(model, root, strictLeftOuter: true, throwOnError: false);
                if (plan != null) break;
            }
            plan ??= TryBuild(model, model.Tables[0], strictLeftOuter: false, throwOnError: true)!;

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

        private static List<JoinStep>? TryBuild(DataModel model, TableDefinition root, bool strictLeftOuter, bool throwOnError)
        {
            var plan = new List<JoinStep> { new JoinStep(root, Array.Empty<LinkDefinition>()) };
            var joined = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { root.Alias };
            var pending = model.Links.ToList();

            while (pending.Count > 0)
            {
                LinkDefinition? next = pending.FirstOrDefault(l =>
                {
                    bool fromIn = joined.Contains(l.From.Alias);
                    bool toIn = joined.Contains(l.To.Alias);
                    if (fromIn == toIn) return false;
                    return !strictLeftOuter || fromIn || l.Type != LinkType.LeftOuter;
                });
                if (next == null)
                {
                    if (!throwOnError) return null;
                    LinkDefinition dangling = pending[0];
                    if (joined.Contains(dangling.From.Alias) && joined.Contains(dangling.To.Alias))
                        throw Error(DiagnosticCodes.InvalidLinks, "Link " + dangling.From + " → " + dangling.To + " closes a cycle; links must form a tree.");
                    throw Error(DiagnosticCodes.InvalidLinks, "Link " + dangling.From + " → " + dangling.To + " is not connected to the first table.");
                }

                // All links that bring in the same new table (multi-field joins).
                string newAlias = joined.Contains(next.From.Alias) ? next.To.Alias : next.From.Alias;
                var links = pending.Where(l =>
                    (Same(l.From.Alias, newAlias) && joined.Contains(l.To.Alias)) ||
                    (Same(l.To.Alias, newAlias) && joined.Contains(l.From.Alias))).ToList();
                if (strictLeftOuter && links.Any(l => l.Type == LinkType.LeftOuter && Same(l.From.Alias, newAlias)))
                    return null;

                TableDefinition? table = model.FindTable(newAlias);
                if (table == null)
                {
                    if (!throwOnError) return null;
                    throw Error(DiagnosticCodes.InvalidLinks, "Unknown table alias '" + newAlias + "' in a link.");
                }
                plan.Add(new JoinStep(table, links));
                joined.Add(newAlias);
                foreach (LinkDefinition l in links) pending.Remove(l);
            }

            foreach (TableDefinition t in model.Tables)
                if (!joined.Contains(t.Alias))
                {
                    if (!throwOnError) return null;
                    throw Error(DiagnosticCodes.InvalidLinks, "Table '" + t.Alias + "' is not linked to the first table.");
                }

            return plan;
        }

        private static ReportException Error(string code, string message) =>
            new ReportException(new[] { new Diagnostic(code, DiagnosticSeverity.Error, message, SourceLocation.None) });
    }
}
