using System;
using System.Collections.Generic;
using SimpleReports.Data;
using SimpleReports.Expressions;

namespace SimpleReports.Engine
{
    /// <summary>
    /// Splits the rows of one subreport fetch into per-instance slices by the link value tuple (spec §3.7, architecture
    /// §7.4). Keys match with <see cref="CrystalSemantics.Equality"/>, as the subreport's link selection compares them; a
    /// key with a null matches no row. Each slice is a list of its own, in fetched order, so <c>Previous</c>/<c>Next</c>
    /// and record numbers of one instance never see another instance's rows. The band processor (WP7) runs the
    /// subreport's data phase on each slice.
    /// </summary>
    internal sealed class InstanceSlices
    {
        private static readonly IReadOnlyList<Value[]> Empty = Array.Empty<Value[]>();

        private readonly Dictionary<Value[], List<Value[]>> _slices;

        private InstanceSlices(Dictionary<Value[], List<Value[]>> slices) { _slices = slices; }

        /// <summary>The number of distinct keys that have rows.</summary>
        public int Count => _slices.Count;

        /// <summary>Groups <paramref name="rows"/> by the columns <paramref name="by"/>.</summary>
        public static InstanceSlices Create(RowSet rows, IReadOnlyList<FieldRef> by, CrystalSemantics semantics)
        {
            var columns = new int[by.Count];
            for (int i = 0; i < by.Count; i++)
            {
                columns[i] = rows.IndexOf(by[i]);
                if (columns[i] < 0) throw new ArgumentException("The row set has no column " + by[i] + ".", nameof(by));
            }

            var slices = new Dictionary<Value[], List<Value[]>>(semantics.Equality);
            foreach (Value[] row in rows.Rows)
            {
                var key = new Value[columns.Length];
                bool hasNull = false;
                for (int i = 0; i < columns.Length; i++)
                {
                    key[i] = row[columns[i]];
                    hasNull |= key[i].IsNull;
                }
                if (hasNull) continue;
                if (!slices.TryGetValue(key, out List<Value[]>? slice)) slices.Add(key, slice = new List<Value[]>());
                slice.Add(row);
            }
            return new InstanceSlices(slices);
        }

        /// <summary>The rows of the instance with link values <paramref name="key"/>; empty when none match.</summary>
        public IReadOnlyList<Value[]> Slice(Value[] key)
        {
            foreach (Value v in key)
                if (v.IsNull) return Empty;
            return _slices.TryGetValue(key, out List<Value[]>? slice) ? slice : Empty;
        }

        /// <summary>
        /// The distinct link value tuples of the parent's rows, without tuples that contain a null, in first-seen order:
        /// the <see cref="DataRequest.PartitionValues"/> of a shared subreport fetch.
        /// </summary>
        public static IReadOnlyList<Value[]> DistinctKeys(IEnumerable<Value[]> tuples, CrystalSemantics semantics)
        {
            var seen = new HashSet<Value[]>(semantics.Equality);
            var result = new List<Value[]>();
            foreach (Value[] tuple in tuples)
            {
                bool hasNull = false;
                foreach (Value v in tuple) hasNull |= v.IsNull;
                if (!hasNull && seen.Add(tuple)) result.Add(tuple);
            }
            return result;
        }
    }
}
