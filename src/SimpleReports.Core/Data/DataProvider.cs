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
        /// <summary>The default row limit per report (spec §9, Q25).</summary>
        public const int DefaultRowLimit = 500000;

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

        /// <summary>
        /// Pushdown candidates (AD13): the top-level conjuncts of the record selection that Crystal would push (AD33).
        /// A provider may apply any of them in its own semantics; the engine re-checks the whole selection in memory.
        /// </summary>
        public IReadOnlyList<FilterNode> Filters { get; }

        /// <summary>Group keys, then the record sort, when all of them are plain fields; otherwise empty (AD6: the engine sorts anyway).</summary>
        public IReadOnlyList<SortKey> Sort { get; }

        /// <summary>A provider stops reading and raises SR3010 when there are more rows.</summary>
        public int RowLimit { get; }

        /// <summary>The requested fields in row-set order.</summary>
        public IReadOnlyList<RowField> Fields =>
            Model.Tables.SelectMany(t => t.Fields.Select(f => new RowField(new FieldRef(t.Alias, f.Name), f.Type))).ToArray();
    }

    /// <summary>The rows plus the filters the provider applied (AD12; since AD33 for diagnostics only).</summary>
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
        /// <summary>
        /// Called once per (sub)report per render. Report errors (database errors, the row limit, data that does not fit
        /// the declared types) are raised as <see cref="SimpleReports.Diagnostics.ReportException"/>.
        /// </summary>
        FetchResult Fetch(DataRequest request, CancellationToken cancellationToken);
    }

    /// <summary>
    /// Serves rows the caller already has (host <c>SetData</c>, sample data, tests; spec §5). Applies no filters: the
    /// engine's in-memory check of the selection gives the formula's rows (AD33). Checks the row limit (SR3010).
    /// </summary>
    public sealed class InMemoryDataProvider : IDataProvider
    {
        private readonly RowSource _source;

        public InMemoryDataProvider(RowSet rows)
            : this(RowSource.FromRowSet(rows))
        {
        }

        public InMemoryDataProvider(RowSource source)
        {
            _source = source ?? throw new ArgumentNullException(nameof(source));
        }

        public FetchResult Fetch(DataRequest request, CancellationToken cancellationToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            RowSet rows = _source.ToRowSet(request.Fields, request.RowLimit, cancellationToken);
            return new FetchResult(rows, Array.Empty<int>());
        }
    }
}
