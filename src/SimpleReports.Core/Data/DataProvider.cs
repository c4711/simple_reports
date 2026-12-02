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
            : this(model, tableReplacements, filters, sort, rowLimit, Array.Empty<FieldRef>(), Array.Empty<Value[]>())
        {
        }

        /// <summary>A request for a subreport: the rows of all instances whose link fields have one of the given value tuples (§7.4).</summary>
        /// <param name="partitionBy">The subreport-side link fields; each must be a field of <paramref name="model"/>.</param>
        /// <param name="partitionValues">The distinct link value tuples of the parent, each as long as <paramref name="partitionBy"/>.</param>
        public DataRequest(
            DataModel model,
            IReadOnlyDictionary<string, string> tableReplacements,
            IReadOnlyList<FilterNode> filters,
            IReadOnlyList<SortKey> sort,
            int rowLimit,
            IReadOnlyList<FieldRef> partitionBy,
            IReadOnlyList<Value[]> partitionValues)
            : this(model, tableReplacements, filters, sort, rowLimit, partitionBy, partitionValues, Array.Empty<RowField>(), ValueEquality.Invariant)
        {
        }

        /// <param name="partitionBy">The subreport-side link fields; empty for a main report.</param>
        /// <param name="partitionValues">The distinct link value tuples of the parent.</param>
        /// <param name="linkFields">The fields of the model's links with their declared types, used by the report or not.</param>
        /// <param name="equality">How the report compares link values.</param>
        public DataRequest(
            DataModel model,
            IReadOnlyDictionary<string, string> tableReplacements,
            IReadOnlyList<FilterNode> filters,
            IReadOnlyList<SortKey> sort,
            int rowLimit,
            IReadOnlyList<FieldRef> partitionBy,
            IReadOnlyList<Value[]> partitionValues,
            IReadOnlyList<RowField> linkFields,
            ValueEquality equality)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            TableReplacements = tableReplacements ?? throw new ArgumentNullException(nameof(tableReplacements));
            Filters = filters ?? throw new ArgumentNullException(nameof(filters));
            Sort = sort ?? throw new ArgumentNullException(nameof(sort));
            RowLimit = rowLimit;
            PartitionBy = partitionBy ?? throw new ArgumentNullException(nameof(partitionBy));
            PartitionValues = partitionValues ?? throw new ArgumentNullException(nameof(partitionValues));
            LinkFields = linkFields ?? throw new ArgumentNullException(nameof(linkFields));
            Equality = equality ?? throw new ArgumentNullException(nameof(equality));
            foreach (FieldRef field in partitionBy)
                if (model.FindField(field) == null)
                    throw new ArgumentException("Partition field " + field + " is not a field of the request's model.", nameof(partitionBy));
            foreach (Value[] tuple in partitionValues)
                if (tuple == null || tuple.Length != partitionBy.Count)
                    throw new ArgumentException("Every partition value tuple must have one value per partition field.", nameof(partitionValues));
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

        /// <summary>
        /// Subreports only (architecture §7.4): the subreport-side link fields, empty for a main report. The engine
        /// slices the returned rows into instances by these fields.
        /// </summary>
        public IReadOnlyList<FieldRef> PartitionBy { get; }

        /// <summary>
        /// The parent's distinct link value tuples. A provider may restrict the rows to them (e.g. <c>WHERE link IN (…)</c>)
        /// and then reports <see cref="FetchResult.PartitionFilterApplied"/>; it may also return all rows. A tuple with a
        /// null never matches a row, as in the subreport's selection.
        /// </summary>
        public IReadOnlyList<Value[]> PartitionValues { get; }

        /// <summary>
        /// The fields of the model's links with their declared types. <see cref="Model"/> holds only the fields the report
        /// uses, so a provider that joins itself (AD44) reads the types of the other link fields here.
        /// </summary>
        public IReadOnlyList<RowField> LinkFields { get; }

        /// <summary>How the report compares link values: its culture and its case option. A database uses its collation instead.</summary>
        public ValueEquality Equality { get; }

        /// <summary>The declared type of a link field, or null when the request does not know it.</summary>
        public FieldType? LinkFieldType(FieldRef field)
        {
            foreach (RowField f in LinkFields)
                if (f.Field.Equals(field)) return f.Type;
            return Model.FindField(field)?.Type;
        }

        /// <summary>This request restricted to a subreport's partition (§7.4).</summary>
        internal DataRequest WithPartition(IReadOnlyList<FieldRef> partitionBy, IReadOnlyList<Value[]> partitionValues) =>
            new DataRequest(Model, TableReplacements, Filters, Sort, RowLimit, partitionBy, partitionValues, LinkFields, Equality);

        /// <summary>This request without the pushdown candidates: every row of the joined tables (and of the partition).</summary>
        internal DataRequest WithoutFilters() =>
            new DataRequest(Model, TableReplacements, Array.Empty<FilterNode>(), Sort, RowLimit, PartitionBy, PartitionValues, LinkFields, Equality);

        /// <summary>The requested fields in row-set order.</summary>
        public IReadOnlyList<RowField> Fields =>
            Model.Tables.SelectMany(t => t.Fields.Select(f => new RowField(new FieldRef(t.Alias, f.Name), f.Type))).ToArray();
    }

    /// <summary>The rows plus the filters the provider applied (AD12; since AD33 for diagnostics only).</summary>
    public sealed class FetchResult
    {
        public FetchResult(RowSet rows, IReadOnlyList<int> appliedFilters)
            : this(rows, appliedFilters, false)
        {
        }

        public FetchResult(RowSet rows, IReadOnlyList<int> appliedFilters, bool partitionFilterApplied)
        {
            Rows = rows;
            AppliedFilters = appliedFilters;
            PartitionFilterApplied = partitionFilterApplied;
        }

        public RowSet Rows { get; }
        public IReadOnlyList<int> AppliedFilters { get; }

        /// <summary>True when the rows were restricted to <see cref="DataRequest.PartitionValues"/> (§7.4); for diagnostics and tests.</summary>
        public bool PartitionFilterApplied { get; }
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
