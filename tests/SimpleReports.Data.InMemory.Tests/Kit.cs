using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using SimpleReports.Diagnostics;
using Xunit;

namespace SimpleReports.Data.InMemory.Tests
{
    /// <summary>Requests and dumps for the in-memory provider tests.</summary>
    internal static class Kit
    {
        public static TableDefinition Table(string name, string alias, params (string Name, FieldType Type)[] fields) =>
            new TableDefinition(name, alias, fields.Select(f => new FieldDefinition(f.Name, f.Type)).ToArray());

        public static FieldRef Ref(string path) => new FieldRef(path.Split('.')[0], path.Split('.')[1]);

        public static RowField Field(string path, FieldType type) => new RowField(Ref(path), type);

        public static LinkDefinition Link(string from, string to, LinkType type = LinkType.Inner) => new LinkDefinition(Ref(from), Ref(to), type);

        public static DataRequest Request(IReadOnlyList<TableDefinition> tables, IReadOnlyList<LinkDefinition>? links = null, IReadOnlyList<RowField>? linkFields = null,
            ValueEquality? equality = null, IDictionary<string, string>? replacements = null, IReadOnlyList<FieldRef>? partitionBy = null,
            IReadOnlyList<Value[]>? partitionValues = null, int rowLimit = DataRequest.DefaultRowLimit) =>
            new DataRequest(
                new DataModel(tables, links ?? Array.Empty<LinkDefinition>()),
                new Dictionary<string, string>(replacements ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase),
                Array.Empty<FilterNode>(),
                Array.Empty<SortKey>(),
                rowLimit,
                partitionBy ?? Array.Empty<FieldRef>(),
                partitionValues ?? Array.Empty<Value[]>(),
                linkFields ?? Array.Empty<RowField>(),
                equality ?? ValueEquality.Invariant);

        private static string Text(IDataProvider provider, DataRequest request, string separator) =>
            string.Join("; ", provider.Fetch(request, CancellationToken.None).Rows.Rows.Select(r => string.Join(separator, r.Select(FilterNode.Literal))));

        /// <summary>The rows as text: values by blanks, rows by semicolons.</summary>
        public static string Dump(IDataProvider provider, DataRequest request) => Text(provider, request, " ");

        /// <summary>The same with hyphens, for rows of ids.</summary>
        public static string Ids(IDataProvider provider, DataRequest request) => Text(provider, request, "-");

        public static IReadOnlyList<Diagnostic> Throws(IDataProvider provider, DataRequest request) =>
            Assert.Throws<ReportException>(() => provider.Fetch(request, CancellationToken.None)).Diagnostics;
    }
}
