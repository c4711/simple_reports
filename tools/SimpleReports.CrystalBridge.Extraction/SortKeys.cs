using System;
using System.Collections.Generic;
using System.Linq;

namespace SimpleReports.CrystalBridge
{
    /// <summary>The unique keys of the database's tables.</summary>
    public interface ITableKeys
    {
        /// <summary>The columns of the primary key and of every unique index; null when the table does not exist.</summary>
        IReadOnlyList<IReadOnlyList<string>>? UniqueKeys(string table);
    }

    public sealed class SortKeyTable
    {
        public SortKeyTable(string alias, IReadOnlyList<IReadOnlyList<string>> uniqueKeys)
        {
            Alias = alias;
            UniqueKeys = uniqueKeys;
        }

        public string Alias { get; }
        public IReadOnlyList<IReadOnlyList<string>> UniqueKeys { get; }
    }

    /// <summary>One field pair of a link, as "alias.field".</summary>
    public sealed class SortKeyLink
    {
        public SortKeyLink(string from, string to, bool inner)
        {
            From = from;
            To = to;
            Inner = inner;
        }

        public string From { get; }
        public string To { get; }

        /// <summary>In an inner join the target's value also fixes the source's; in an outer join only the other way round.</summary>
        public bool Inner { get; }
    }

    /// <summary>
    /// Spec Q38: do the group and sort keys of a report identify every record? A table's row is identified when the known
    /// columns contain one of its unique keys; then all its columns are known, also those linked to other tables.
    /// </summary>
    public static class SortKeys
    {
        /// <summary>The tables whose row the keys leave open; empty when the sort order is unique.</summary>
        public static IReadOnlyList<string> Undetermined(IReadOnlyList<SortKeyTable> tables, IReadOnlyList<SortKeyLink> links, IEnumerable<string> keys)
        {
            var known = new HashSet<string>(keys, StringComparer.OrdinalIgnoreCase);
            var identified = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool Known(string column) => known.Contains(column) || identified.Contains(column.Substring(0, column.IndexOf('.')));
            bool changed = true;
            while (changed)
            {
                changed = false;
                foreach (SortKeyLink l in links)
                {
                    if (Known(l.From) && known.Add(l.To)) changed = true;
                    if (l.Inner && Known(l.To) && known.Add(l.From)) changed = true;
                }
                foreach (SortKeyTable t in tables)
                    if (!identified.Contains(t.Alias) && t.UniqueKeys.Any(k => k.Count > 0 && k.All(column => known.Contains(t.Alias + "." + column))))
                        changed |= identified.Add(t.Alias);
            }
            return tables.Select(t => t.Alias).Where(a => !identified.Contains(a)).ToList();
        }
    }
}
