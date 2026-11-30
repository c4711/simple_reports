using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using SimpleReports.Diagnostics;

namespace SimpleReports.Data.InMemory
{
    /// <summary>
    /// Reads a report's <c>&lt;Data&gt;</c> from tables the host holds in memory, as a SQL provider reads a database (spec
    /// Q41, architecture §6.4, AD44): each table is registered under its table name; a request resolves the names through
    /// the table replacements (H6), joins along the links with a hash join in SQL Server's semantics, keeps a subreport's
    /// rows for the parent's link values and returns the requested fields. No filter is pushed: the engine evaluates the
    /// selection and sorts in memory (AD6, AD12).
    /// <para>
    /// Columns carry the plain field names (<c>CustNo</c>); <c>alias.CustNo</c> and <c>table.CustNo</c> match as well.
    /// Table names ignore case, and <c>dbo</c> is the default schema: <c>dbo.invoice</c> and <c>invoice</c> are one table.
    /// </para>
    /// <para>
    /// Thread-safe: each fetch works on the tables registered when it starts. Registering a name again replaces the table
    /// for later fetches.
    /// </para>
    /// </summary>
    public class TableDataProvider : IDataProvider
    {
        private readonly object _gate = new object();

        // Replaced as a whole by Register, never changed: a fetch reads one snapshot.
        private volatile Dictionary<string, TableSource> _tables = new Dictionary<string, TableSource>(StringComparer.OrdinalIgnoreCase);

        // ------------------------------------------------------------------ registration

        /// <summary>
        /// Registers any <see cref="RowSource"/>. A source made with <see cref="RowSource.FromDataTable(DataTable)"/> reads its
        /// table at every fetch; the table must not change while a report renders.
        /// </summary>
        public void Register(string tableName, RowSource rows)
        {
            if (string.IsNullOrWhiteSpace(tableName)) throw new ArgumentException("A table name is required.", nameof(tableName));
            if (rows == null) throw new ArgumentNullException(nameof(rows));
            var source = new TableSource(tableName, rows, "table '" + tableName + "'", DiagnosticCodes.MissingColumn);
            lock (_gate)
            {
                _tables = new Dictionary<string, TableSource>(_tables, StringComparer.OrdinalIgnoreCase) { [Key(tableName)] = source };
            }
        }

        /// <summary>Registers the rows the table holds now; register it again after changing it.</summary>
        public void Register(string tableName, DataTable table)
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            using (DataTableReader reader = table.CreateDataReader()) Register(tableName, reader);
        }

        /// <summary>Reads the reader to its end now.</summary>
        public void Register(string tableName, IDataReader reader) =>
            Register(tableName, RowSource.FromDataReader(reader, tableName, int.MaxValue));

        /// <summary>Objects, read now; each public readable property is a column.</summary>
        public void RegisterObjects<T>(string tableName, IEnumerable<T> items) =>
            Register(tableName, RowSource.FromObjects(items, tableName));

        /// <summary>A JSON array of objects, one per row.</summary>
        public void RegisterJson(string tableName, string json) => Register(tableName, RowSource.FromJson(json));

        /// <summary>CSV text (RFC 4180) with a header line.</summary>
        public void RegisterCsv(string tableName, string csv) => Register(tableName, RowSource.FromCsv(csv));

        // ------------------------------------------------------------------ fetch

        public FetchResult Fetch(DataRequest request, CancellationToken cancellationToken)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            cancellationToken.ThrowIfCancellationRequested();
            IReadOnlyList<JoinStep> plan = JoinPlan.Create(request.Model);
            var join = new HashJoin(request, plan);   // checks the link fields' types before anything is read (SR3023)

            Dictionary<string, TableSource> tables = _tables;
            var sources = new TableSource[plan.Count];
            var errors = new List<Diagnostic>();
            for (int i = 0; i < plan.Count; i++)
            {
                string declared = plan[i].Table.Name;
                string name = request.TableReplacements.TryGetValue(declared, out string? replacement) ? replacement! : declared;
                try
                {
                    sources[i] = tables.TryGetValue(Key(name), out TableSource? source) ? source! : Open(name);
                    errors.AddRange(join.MissingColumns(i, sources[i]));
                }
                catch (ReportException ex)
                {
                    errors.AddRange(ex.Diagnostics);
                }
            }
            if (errors.Count > 0)   // a table used under two aliases is reported once
                throw new ReportException(errors.GroupBy(e => e.Code + e.Message).Select(g => g.First()).ToArray());

            return new FetchResult(join.Run(sources, cancellationToken), Array.Empty<int>(), request.PartitionBy.Count > 0);
        }

        /// <summary>The source of a table that is not registered; SR3020 here.</summary>
        private protected virtual TableSource Open(string tableName)
        {
            string[] names = _tables.Values.Select(t => t.TableName).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            throw Error(DiagnosticCodes.MissingColumn, "No data is registered for table '" + tableName + "'. Registered tables: "
                + (names.Length == 0 ? "(none)" : string.Join(", ", names)) + ".");
        }

        /// <summary>The name tables are found by: without the default schema.</summary>
        private protected static string Key(string tableName) =>
            tableName.StartsWith("dbo.", StringComparison.OrdinalIgnoreCase) ? tableName.Substring(4) : tableName;

        private protected static ReportException Error(string code, string message) =>
            new ReportException(new[] { new Diagnostic(code, DiagnosticSeverity.Error, message, SourceLocation.None) });
    }
}
