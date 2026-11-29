using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using System.Globalization;
using System.IO;
using SimpleReports.Data;
using SimpleReports.Data.SqlServer;
using SimpleReports.Definition;

namespace SimpleReports.CrystalBridge
{
    /// <summary>Reads from the named database with Windows authentication: keys, table snapshots, joined rows.</summary>
    internal sealed class Database : ITableKeys
    {
        private const int Timeout = 300;

        private readonly string _server, _database;
        private Dictionary<string, IReadOnlyList<IReadOnlyList<string>>>? _keys;

        public Database(string server, string database)
        {
            _server = server;
            _database = database;
        }

        private SqlConnection Open()
        {
            var connection = new SqlConnection(new SqlConnectionStringBuilder
            {
                DataSource = _server, InitialCatalog = _database, IntegratedSecurity = true, TrustServerCertificate = true, ApplicationName = "CrystalBridge",
            }.ConnectionString);
            try
            {
                connection.Open();
            }
            catch (SqlException ex)
            {
                connection.Dispose();
                throw new BridgeException("Database " + _database + " on " + _server + ": " + ex.Message);
            }
            return connection;
        }

        public IReadOnlyList<IReadOnlyList<string>>? UniqueKeys(string table)
        {
            _keys ??= ReadKeys();
            return _keys.TryGetValue(table, out IReadOnlyList<IReadOnlyList<string>> keys) ? keys : null;
        }

        private Dictionary<string, IReadOnlyList<IReadOnlyList<string>>> ReadKeys()
        {
            const string sql = @"
SELECT o.name, i.index_id, c.name
FROM sys.objects o
LEFT JOIN sys.indexes i ON i.object_id = o.object_id AND i.is_unique = 1 AND i.has_filter = 0 AND i.is_disabled = 0 AND i.index_id > 0
LEFT JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.is_included_column = 0 AND ic.key_ordinal > 0
LEFT JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
WHERE o.type IN ('U', 'V')";
            var rows = new List<(string Table, int? Index, string? Column)>();
            using (SqlConnection connection = Open())
            using (var command = new SqlCommand(sql, connection) { CommandTimeout = Timeout })
            using (SqlDataReader reader = command.ExecuteReader())
                while (reader.Read())
                    rows.Add((reader.GetString(0), reader.IsDBNull(1) ? (int?)null : reader.GetInt32(1), reader.IsDBNull(2) ? null : reader.GetString(2)));
            return rows.GroupBy(r => r.Table, StringComparer.OrdinalIgnoreCase).ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<IReadOnlyList<string>>)g.Where(r => r.Index != null && r.Column != null).GroupBy(r => r.Index)
                    .Select(k => (IReadOnlyList<string>)k.Select(r => r.Column!).ToList()).ToList(),
                StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>Every table of a (sub)report, complete; DataTables are named like the table aliases (K6).</summary>
        public DataSet Snapshot(ReportPart part, int maxRows)
        {
            var set = new DataSet(part.Id == "main" ? TableSnapshot.Main : part.Name);
            using (SqlConnection connection = Open())
                foreach (var t in part.Database.All("Table"))
                {
                    string alias = t.Text("Alias").Length > 0 ? t.Text("Alias") : t.Text("Name");
                    string qualified = t.Text("QualifiedName");
                    string name = qualified.Length > 0 ? qualified.Substring(qualified.LastIndexOf('.') + 1) : t.Text("Name");
                    var table = new DataTable(alias);
                    using (var command = new SqlCommand("SELECT TOP (@n) * FROM [" + name.Replace("]", "]]") + "]", connection) { CommandTimeout = Timeout })
                    {
                        command.Parameters.AddWithValue("@n", maxRows + 1);
                        try
                        {
                            using (SqlDataReader reader = command.ExecuteReader()) Load(table, reader);
                        }
                        catch (SqlException ex)
                        {
                            throw new BridgeException("Table " + name + ": " + ex.Message);
                        }
                    }
                    if (table.Rows.Count > maxRows) throw new BridgeException("Table " + name + " has more than " + maxRows + " rows; raise --max-rows.");
                    set.Tables.Add(table);
                }
            return set;
        }

        /// <summary>Rows without the constraints <see cref="DataTable.Load(IDataReader)"/> would add; only column types a snapshot can hold.</summary>
        private static void Load(DataTable table, SqlDataReader reader)
        {
            var columns = new List<int>();
            for (int i = 0; i < reader.FieldCount; i++)
            {
                Type type = reader.GetFieldType(i);
                if (type == typeof(byte[]) || type == typeof(Guid) || type == typeof(TimeSpan) || type == typeof(DateTimeOffset) || type == typeof(object)) continue;   // no Crystal field uses them
                columns.Add(i);
                table.Columns.Add(reader.GetName(i), type);
            }
            while (reader.Read()) table.Rows.Add(columns.Select(reader.GetValue).ToArray());
        }

        /// <summary>
        /// The joined rows of a converted report and its subreports, as <c>sr render</c> reads them:
        /// <c>&lt;name&gt;.data.json</c> and <c>&lt;name&gt;.&lt;subreport&gt;.json</c>.
        /// </summary>
        public IEnumerable<string> WriteRows(ReportDefinition report, string folder, string name, int maxRows)
        {
            ReportConnection connection = ReportConnection.SqlServer(_server, _database);
            yield return Write(connection, report.Data, Path.Combine(folder, name + ".data.json"), maxRows);
            foreach (SubreportElement sub in report.Sections.SelectMany(s => s.Elements.OfType<SubreportElement>()))
                yield return Write(connection, sub.Report.Data, Path.Combine(folder, name + "." + sub.Name + ".json"), maxRows);
        }

        private static string Write(ReportConnection connection, DataModel model, string path, int maxRows)
        {
            var request = new DataRequest(model, new Dictionary<string, string>(), new FilterNode[0], new SimpleReports.Data.SortKey[0], maxRows);
            RowSet rows = connection.Fetch(request, CancellationToken.None).Rows;
            using (var stream = new MemoryStream())
            {
                using (var w = new Utf8JsonWriter(stream, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
                {
                    w.WriteStartArray();
                    foreach (Value[] row in rows.Rows)
                    {
                        w.WriteStartObject();
                        for (int i = 0; i < row.Length; i++)
                        {
                            w.WritePropertyName(rows.Fields[i].Field.Name);
                            WriteValue(w, row[i]);
                        }
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                }
                File.WriteAllText(path, Encoding.UTF8.GetString(stream.ToArray()) + "\n", new UTF8Encoding(false));
            }
            return path;
        }

        private static void WriteValue(Utf8JsonWriter w, Value v)
        {
            CultureInfo inv = CultureInfo.InvariantCulture;
            switch (v.Kind)
            {
                case ValueKind.Null: w.WriteNullValue(); break;
                case ValueKind.Number: w.WriteRawValue(v.AsNumber.ToString("R", inv)); break;
                case ValueKind.Currency: w.WriteNumberValue(v.AsCurrency); break;
                case ValueKind.Boolean: w.WriteBooleanValue(v.AsBoolean); break;
                case ValueKind.Date: w.WriteStringValue(v.AsDateTime.ToString("yyyy-MM-dd", inv)); break;
                case ValueKind.DateTime: w.WriteStringValue(v.AsDateTime.ToString("yyyy-MM-ddTHH:mm:ss", inv)); break;
                case ValueKind.Time: w.WriteStringValue(v.AsTime.ToString("hh\\:mm\\:ss", inv)); break;
                default: w.WriteStringValue(v.AsString); break;
            }
        }
    }
}
