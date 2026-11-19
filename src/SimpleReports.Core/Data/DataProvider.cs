using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace SimpleReports.Data
{
    public sealed class RowField
    {
        public RowField(FieldRef field, FieldType type)
        {
            Field = field;
            Type = type;
        }

        public FieldRef Field { get; }
        public FieldType Type { get; }
    }

    /// <summary>A materialized row set (Q25): schema plus rows. Columns are named <c>alias.field</c>.</summary>
    public sealed class RowSet
    {
        public RowSet(IReadOnlyList<RowField> fields, IReadOnlyList<Value[]> rows)
        {
            Fields = fields;
            Rows = rows;
        }

        public IReadOnlyList<RowField> Fields { get; }
        public IReadOnlyList<Value[]> Rows { get; }

        public int IndexOf(FieldRef field)
        {
            for (int i = 0; i < Fields.Count; i++)
                if (Fields[i].Field.Equals(field)) return i;
            return -1;
        }
    }

    public sealed class SortKey
    {
        public SortKey(FieldRef field, bool descending)
        {
            Field = field;
            Descending = descending;
        }

        public FieldRef Field { get; }
        public bool Descending { get; }
    }

    /// <summary>
    /// What the engine asks a provider for (architecture §6.2). <see cref="Model"/> contains only the
    /// fields the report uses; the returned row set must have exactly these fields, in this order
    /// (tables in model order, fields in table order).
    /// </summary>
    public sealed class DataRequest
    {
        public DataRequest(
            DataModel model,
            IReadOnlyDictionary<string, string> tableReplacements,
            IReadOnlyList<FilterNode> filters,
            IReadOnlyList<SortKey> sort,
            int rowLimit)
        {
            Model = model;
            TableReplacements = tableReplacements;
            Filters = filters;
            Sort = sort;
            RowLimit = rowLimit;
        }

        public DataModel Model { get; }

        /// <summary>Table name → replacement table name (H6). Keys compare case-insensitively.</summary>
        public IReadOnlyDictionary<string, string> TableReplacements { get; }

        /// <summary>Pushdown candidates (AD13); the engine re-checks the whole selection in memory (AD33).</summary>
        public IReadOnlyList<FilterNode> Filters { get; }

        public IReadOnlyList<SortKey> Sort { get; }

        public int RowLimit { get; }

        /// <summary>The requested fields in row-set order.</summary>
        public IReadOnlyList<RowField> Fields =>
            Model.Tables.SelectMany(t => t.Fields.Select(f => new RowField(new FieldRef(t.Alias, f.Name), f.Type))).ToArray();
    }

    /// <summary>The rows plus the filters the provider applied (AD12).</summary>
    public sealed class FetchResult
    {
        public FetchResult(RowSet rows, IReadOnlyList<int> appliedFilters)
        {
            Rows = rows;
            AppliedFilters = appliedFilters;
        }

        public RowSet Rows { get; }
        public IReadOnlyList<int> AppliedFilters { get; }
    }

    public interface IDataProvider
    {
        /// <summary>Called once per (sub)report per render.</summary>
        FetchResult Fetch(DataRequest request, CancellationToken cancellationToken);
    }

    /// <summary>Serves rows the caller already has (host <c>SetData</c>, sample data, tests). Pushes no filters.</summary>
    public sealed class InMemoryDataProvider : IDataProvider
    {
        private readonly RowSet _source;

        public InMemoryDataProvider(RowSet source)
        {
            _source = source;
        }

        public FetchResult Fetch(DataRequest request, CancellationToken cancellationToken)
        {
            IReadOnlyList<RowField> fields = request.Fields;
            var map = new int[fields.Count];
            for (int i = 0; i < fields.Count; i++)
            {
                map[i] = _source.IndexOf(fields[i].Field);
                if (map[i] < 0)
                    throw new InvalidOperationException("The supplied rows have no column " + fields[i].Field.Name + ".");
            }

            var rows = new List<Value[]>(_source.Rows.Count);
            foreach (Value[] source in _source.Rows)
            {
                var row = new Value[map.Length];
                for (int i = 0; i < map.Length; i++) row[i] = source[map[i]];
                rows.Add(row);
            }
            return new FetchResult(new RowSet(fields, rows), Array.Empty<int>());
        }
    }
}
