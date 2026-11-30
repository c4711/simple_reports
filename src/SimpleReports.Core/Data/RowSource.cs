using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading;
using SimpleReports.Diagnostics;

namespace SimpleReports.Data
{
    /// <summary>
    /// Rows the host or a tool supplies itself (spec §5, architecture §6.1): a <see cref="DataTable"/>, an
    /// <see cref="IDataReader"/>, objects, JSON or CSV. The values are converted to the types the report declares in
    /// <c>&lt;Data&gt;</c> when the data phase reads them (<see cref="ToRowSet"/>), so every adapter gives the same
    /// <see cref="RowSet"/> for the same data (T-DATA-01).
    /// <para>
    /// Columns match a field <c>{alias.field}</c> by the name <c>alias.field</c> (Q22, AD3), ignoring case. A source
    /// with a <see cref="DefaultAlias"/> also matches the plain name <c>field</c> for fields of that alias, as Crystal's
    /// <c>SetDataSource</c> does with a table named like the alias (AD34).
    /// </para>
    /// <para>
    /// A <see cref="DataTable"/> is read each time the data phase runs; an <see cref="IDataReader"/>, objects, JSON and
    /// CSV are read once, when the source is created.
    /// </para>
    /// </summary>
    public sealed class RowSource
    {
        private readonly Func<IEnumerable<object?[]>> _rows;

        /// <summary>
        /// A JSON array without rows: its columns come from the rows, so it has none, and it stands for no rows of any
        /// fields (T-CLI-05 task 02, finding 13); SR3020 does not apply.
        /// </summary>
        private bool _noRowsAnyColumns;

        private RowSource(IReadOnlyList<string> columns, string? defaultAlias, Func<IEnumerable<object?[]>> rows)
        {
            Columns = columns;
            DefaultAlias = string.IsNullOrEmpty(defaultAlias) ? null : defaultAlias;
            _rows = rows;
        }

        /// <summary>The column names of the source, in source order.</summary>
        public IReadOnlyList<string> Columns { get; }

        /// <summary>False for a JSON array without rows, which cannot name its columns and stands for no rows of any fields.</summary>
        public bool HasColumns => !_noRowsAnyColumns;

        /// <summary>The alias plain column names belong to, or null.</summary>
        public string? DefaultAlias { get; }

        // ------------------------------------------------------------------ adapters

        /// <summary>A DataTable whose columns are named <c>alias.field</c>, or plain names when the table is named like the alias.</summary>
        public static RowSource FromDataTable(DataTable table) => FromDataTable(table, table?.TableName);

        /// <param name="table">The table; read each time the data phase runs.</param>
        /// <param name="alias">The alias of plain column names, or null.</param>
        public static RowSource FromDataTable(DataTable table, string? alias)
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            string[] columns = table.Columns.Cast<DataColumn>().Select(c => c.ColumnName).ToArray();
            return new RowSource(columns, alias, () => DataTableRows(table));
        }

        private static IEnumerable<object?[]> DataTableRows(DataTable table)
        {
            foreach (DataRow row in table.Rows)
                if (row.RowState != DataRowState.Deleted) yield return row.ItemArray;
        }

        /// <summary>Reads the reader to its end now; columns named <c>alias.field</c>.</summary>
        public static RowSource FromDataReader(IDataReader reader) => FromDataReader(reader, null, DataRequest.DefaultRowLimit);

        /// <param name="reader">Read to its end now (a reader can be read only once).</param>
        /// <param name="alias">The alias of plain column names, or null.</param>
        /// <param name="rowLimit">More rows raise SR3010.</param>
        public static RowSource FromDataReader(IDataReader reader, string? alias, int rowLimit)
        {
            if (reader == null) throw new ArgumentNullException(nameof(reader));
            var columns = new string[reader.FieldCount];
            for (int i = 0; i < columns.Length; i++) columns[i] = reader.GetName(i);
            var rows = new List<object?[]>();
            while (reader.Read())
            {
                if (rows.Count >= rowLimit) throw RowLimitExceeded(rowLimit);
                var row = new object?[columns.Length];
                for (int i = 0; i < row.Length; i++) row[i] = reader.IsDBNull(i) ? null : reader.GetValue(i);
                rows.Add(row);
            }
            return new RowSource(columns, alias, () => rows);
        }

        /// <summary>Objects; each public readable property is a column <c>alias.Property</c>. Read now.</summary>
        public static RowSource FromObjects<T>(IEnumerable<T> items, string alias) => FromObjects(items, typeof(T), alias);

        /// <summary>Objects of <paramref name="elementType"/>; each public readable property is a column <c>alias.Property</c>. Read now.</summary>
        public static RowSource FromObjects(IEnumerable items, Type elementType, string alias)
        {
            if (items == null) throw new ArgumentNullException(nameof(items));
            if (elementType == null) throw new ArgumentNullException(nameof(elementType));
            if (string.IsNullOrEmpty(alias)) throw new ArgumentException("An alias is required: properties are plain names.", nameof(alias));

            PropertyInfo[] properties = elementType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
                .OrderBy(p => p.MetadataToken)
                .ToArray();
            var rows = new List<object?[]>();
            foreach (object? item in items)
            {
                var row = new object?[properties.Length];
                if (item != null)
                    for (int i = 0; i < properties.Length; i++) row[i] = properties[i].GetValue(item, null);
                rows.Add(row);
            }
            return new RowSource(properties.Select(p => alias + "." + p.Name).ToArray(), alias, () => rows);
        }

        /// <summary>
        /// A JSON array of objects, one per row, with properties named <c>alias.field</c>: strings, numbers, booleans and
        /// null; dates and times as ISO 8601 strings. A property missing in a row is null. Read now.
        /// </summary>
        public static RowSource FromJson(string json)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));
            object? document;
            try
            {
                document = Json.Parse(json);
            }
            catch (FormatException ex)
            {
                throw Error(DiagnosticCodes.InvalidData, ex.Message);
            }
            return FromJsonDocument(document);
        }

        internal static RowSource FromJsonDocument(object? document)
        {
            if (!(document is List<object?> array)) throw Error(DiagnosticCodes.InvalidData, "Invalid JSON data: the document must be an array of objects, one per row.");
            var columns = new List<string>();
            var index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var objects = new List<JsonObject>(array.Count);
            for (int r = 0; r < array.Count; r++)
            {
                if (!(array[r] is JsonObject obj)) throw Error(DiagnosticCodes.InvalidData, "Invalid JSON data: row " + (r + 1).ToString(CultureInfo.InvariantCulture) + " is not an object.");
                foreach (KeyValuePair<string, object?> p in obj)
                {
                    if (p.Value is JsonObject || p.Value is List<object?>)
                        throw Error(DiagnosticCodes.InvalidData, "Invalid JSON data: row " + (r + 1).ToString(CultureInfo.InvariantCulture) + ", property '" + p.Key
                            + "' is an object or array; only strings, numbers, booleans and null are values.");
                    if (!index.ContainsKey(p.Key))
                    {
                        index.Add(p.Key, columns.Count);
                        columns.Add(p.Key);
                    }
                }
                objects.Add(obj);
            }

            var rows = new List<object?[]>(objects.Count);
            foreach (JsonObject obj in objects)
            {
                var row = new object?[columns.Count];
                var seen = new HashSet<int>();
                foreach (KeyValuePair<string, object?> p in obj)
                {
                    int i = index[p.Key];
                    if (!seen.Add(i)) throw Error(DiagnosticCodes.InvalidData, "Invalid JSON data: row " + (rows.Count + 1).ToString(CultureInfo.InvariantCulture) + " has the property '" + p.Key + "' twice.");
                    row[i] = p.Value;
                }
                rows.Add(row);
            }
            return new RowSource(columns, null, () => rows) { _noRowsAnyColumns = rows.Count == 0 };
        }

        /// <summary>CSV after RFC 4180 with a header line of <c>alias.field</c> names (see the class remarks of the CSV reader). Read now.</summary>
        public static RowSource FromCsv(string csv) => FromCsv(csv, ',');

        /// <param name="csv">The text.</param>
        /// <param name="separator">The field separator, e.g. ',' or ';'.</param>
        public static RowSource FromCsv(string csv, char separator)
        {
            if (csv == null) throw new ArgumentNullException(nameof(csv));
            try
            {
                (List<string> header, List<object?[]> rows) = Csv.Parse(csv, separator);
                return new RowSource(header, null, () => rows);
            }
            catch (FormatException ex)
            {
                throw Error(DiagnosticCodes.InvalidData, ex.Message);
            }
        }

        /// <summary>A row set built in code (tests, tools). Its values convert to the requested types like any other source.</summary>
        public static RowSource FromRowSet(RowSet rows)
        {
            if (rows == null) throw new ArgumentNullException(nameof(rows));
            string[] columns = rows.Fields.Select(f => f.Field.Name).ToArray();
            return new RowSource(columns, null, () => rows.Rows.Select(r => r.Select(v => (object?)v).ToArray()));
        }

        // ------------------------------------------------------------------ conversion

        /// <summary>
        /// The rows as a <see cref="RowSet"/> with exactly <paramref name="fields"/>, in that order and of those types.
        /// Throws <see cref="ReportException"/>: SR3020 when a field has no column, SR3021 when a value does not convert,
        /// SR3010 when there are more than <paramref name="rowLimit"/> rows. A JSON array without rows (<c>[]</c>) gives
        /// no rows for any fields: it cannot name its columns.
        /// </summary>
        public RowSet ToRowSet(IReadOnlyList<RowField> fields, int rowLimit, CancellationToken cancellationToken)
        {
            if (fields == null) throw new ArgumentNullException(nameof(fields));
            if (!HasColumns) return new RowSet(fields, new List<Value[]>());
            var map = new int[fields.Count];
            for (int i = 0; i < fields.Count; i++)
            {
                map[i] = ColumnOf(fields[i].Field);
                if (map[i] < 0)
                    throw Error(DiagnosticCodes.MissingColumn, "The supplied data has no column for " + fields[i].Field + ". Name the column '" + fields[i].Field.Name
                        + "'. The data has the columns: " + Describe(Columns) + ".");
            }

            return Read(fields, map, rowLimit, "", cancellationToken);
        }

        /// <summary>
        /// The rows read as one database table (AD44): columns carry plain field names, whatever alias the report gives the
        /// table (<see cref="TableColumnOf"/>); no row limit. Throws <see cref="ReportException"/>: SR3020, SR3021.
        /// </summary>
        /// <param name="tableName">The name the table is known by.</param>
        /// <param name="origin">How messages name the table, e.g. <c>table 'invoice'</c>.</param>
        /// <param name="fields">The fields to read; a field may appear with more than one type.</param>
        /// <param name="cancellationToken">Checked for every row.</param>
        public RowSet ReadTable(string tableName, string origin, IReadOnlyList<RowField> fields, CancellationToken cancellationToken)
        {
            if (fields == null) throw new ArgumentNullException(nameof(fields));
            if (!HasColumns) return new RowSet(fields, new List<Value[]>());
            var map = new int[fields.Count];
            for (int i = 0; i < fields.Count; i++)
            {
                map[i] = TableColumnOf(tableName, fields[i].Field);
                if (map[i] < 0)
                    throw Error(DiagnosticCodes.MissingColumn, "The " + origin + " has no column '" + fields[i].Field.Field + "' for " + fields[i].Field
                        + ". Its columns: " + Describe(Columns) + ".");
            }
            return Read(fields, map, int.MaxValue, "In " + origin + ": ", cancellationToken);
        }

        private RowSet Read(IReadOnlyList<RowField> fields, int[] map, int rowLimit, string where, CancellationToken cancellationToken)
        {
            var rows = new List<Value[]>();
            foreach (object?[] source in _rows())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (rows.Count >= rowLimit) throw RowLimitExceeded(rowLimit);
                var row = new Value[map.Length];
                for (int i = 0; i < map.Length; i++)
                {
                    object? raw = source[map[i]];
                    try
                    {
                        row[i] = ValueConversion.Convert(raw, fields[i].Type);
                    }
                    catch (Exception ex) when (ex is FormatException || ex is InvalidCastException || ex is OverflowException)
                    {
                        throw Error(DiagnosticCodes.DataConversion, where + "Row " + (rows.Count + 1).ToString(CultureInfo.InvariantCulture) + ", column '" + Columns[map[i]] + "': "
                            + ValueConversion.Describe(raw) + " is " + Reason(ex) + "; the field " + fields[i].Field + " is declared as " + TypeName(fields[i].Type) + ".");
                    }
                }
                rows.Add(row);
            }
            return new RowSet(fields, rows);
        }

        /// <summary>The source column of a field, or -1.</summary>
        public int ColumnOf(FieldRef field)
        {
            string full = field.Name;
            for (int i = 0; i < Columns.Count; i++)
                if (string.Equals(Columns[i], full, StringComparison.OrdinalIgnoreCase)) return i;
            if (DefaultAlias != null && string.Equals(DefaultAlias, field.Alias, StringComparison.OrdinalIgnoreCase))
                for (int i = 0; i < Columns.Count; i++)
                    if (string.Equals(Columns[i], field.Field, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        /// <summary>The column of a field when the source is table <paramref name="tableName"/>: <c>field</c>, <c>alias.field</c> or <c>table.field</c>; or -1.</summary>
        public int TableColumnOf(string tableName, FieldRef field)
        {
            foreach (string name in new[] { field.Field, field.Name, tableName + "." + field.Field, (DefaultAlias ?? tableName) + "." + field.Field })
                for (int i = 0; i < Columns.Count; i++)
                    if (string.Equals(Columns[i], name, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        private static string Reason(Exception ex) => ex is FormatException ? ex.Message : "out of range";

        private static string TypeName(FieldType type) => type == FieldType.DateTime ? "datetime" : type.ToString().ToLowerInvariant();

        private static string Describe(IReadOnlyList<string> columns)
        {
            if (columns.Count == 0) return "(none)";
            string list = string.Join(", ", columns.Take(12));
            return columns.Count > 12 ? list + ", …" : list;
        }

        internal static ReportException RowLimitExceeded(int rowLimit) =>
            Error(DiagnosticCodes.RowLimit, "The report reads more than " + rowLimit.ToString(CultureInfo.InvariantCulture)
                + " rows (row limit). Narrow the record selection or raise ReportEngineOptions.RowLimit.");

        private static ReportException Error(string code, string message) =>
            new ReportException(new[] { new Diagnostic(code, DiagnosticSeverity.Error, message, SourceLocation.None) });
    }
}
