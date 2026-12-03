using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Data.SqlClient;

namespace SimpleReports.Synth
{
    /// <summary>
    /// Reads table definitions from a read-only source database and creates matching tables,
    /// primary keys, and unique indexes in a marked synthetic database (architecture §13.4).
    /// </summary>
    public static class SchemaCopier
    {
        public static (string Schema, string Name) SplitTableName(string raw)
        {
            string trimmed = raw.Trim();
            int dot = trimmed.IndexOf('.');
            if (dot < 0)
                return ("dbo", Unquote(trimmed));

            string schema = Unquote(trimmed.Substring(0, dot));
            string name = Unquote(trimmed.Substring(dot + 1));
            if (string.IsNullOrWhiteSpace(schema)) schema = "dbo";
            return (schema, name);
        }

        private static string Unquote(string part)
        {
            string s = part.Trim();
            if (s.Length >= 2 && s[0] == '[' && s[s.Length - 1] == ']')
                s = s.Substring(1, s.Length - 2).Replace("]]", "]");
            return s;
        }

        /// <summary>Reads a table list from a JSON string array or a newline-delimited text file.</summary>
        public static List<string> LoadTableListFromFile(string path)
        {
            string text = File.ReadAllText(path, Encoding.UTF8).Trim();
            if (text.StartsWith("[", StringComparison.Ordinal))
            {
                var list = JsonSerializer.Deserialize<List<string>>(text, new JsonSerializerOptions
                {
                    ReadCommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true
                });
                return list?
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .Select(s => s.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
                    .ToList() ?? new List<string>();
            }

            var result = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using var reader = new StringReader(text);
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                string trimmed = line.Trim();
                if (trimmed.Length == 0 || trimmed.StartsWith("#", StringComparison.Ordinal) || trimmed.StartsWith("//", StringComparison.Ordinal))
                    continue;
                if (seen.Add(trimmed))
                    result.Add(trimmed);
            }
            result.Sort(StringComparer.OrdinalIgnoreCase);
            return result;
        }

        /// <summary>Extracts unique table names from <c>&lt;Table name="..."&gt;</c> elements in one or more <c>.report.xml</c> files or folders.</summary>
        public static List<string> DiscoverTablesFromReports(IEnumerable<string> reportPaths)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var files = new List<string>();
            foreach (string path in reportPaths)
            {
                if (File.Exists(path))
                {
                    files.Add(path);
                }
                else if (Directory.Exists(path))
                {
                    files.AddRange(Directory.EnumerateFiles(path, "*.report.xml", SearchOption.AllDirectories));
                }
                else
                {
                    throw new FileNotFoundException($"Report path not found: '{path}'.", path);
                }
            }

            files.Sort(StringComparer.OrdinalIgnoreCase);
            foreach (string file in files)
            {
                XDocument doc = XDocument.Load(file);
                foreach (XElement tableEl in doc.Descendants().Where(e => e.Name.LocalName == "Table"))
                {
                    string? name = (string?)tableEl.Attribute("name");
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        seen.Add(name.Trim());
                    }
                }
            }

            return seen.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>Reads all user tables (or the requested subset) from a database using read-only catalog queries.</summary>
        public static List<TableSchema> ReadSchemas(string server, string database, IReadOnlyCollection<string>? requestedTables)
        {
            using var conn = new SqlConnection(DatabaseGuard.BuildReadOnlyConnectionString(server, database));
            conn.Open();

            var allTables = ReadTableList(conn);
            List<(int ObjectId, string Schema, string Name)> selected;

            if (requestedTables == null || requestedTables.Count == 0)
            {
                selected = allTables;
            }
            else
            {
                var lookupByFull = new Dictionary<string, (int ObjectId, string Schema, string Name)>(StringComparer.OrdinalIgnoreCase);
                var lookupByName = new Dictionary<string, List<(int ObjectId, string Schema, string Name)>>(StringComparer.OrdinalIgnoreCase);
                foreach (var t in allTables)
                {
                    lookupByFull[$"{t.Schema}.{t.Name}"] = t;
                    if (!lookupByName.TryGetValue(t.Name, out var list))
                    {
                        list = new List<(int, string, string)>();
                        lookupByName[t.Name] = list;
                    }
                    list.Add(t);
                }

                selected = new List<(int, string, string)>();
                var addedIds = new HashSet<int>();
                var missing = new List<string>();

                foreach (string req in requestedTables.OrderBy(s => s, StringComparer.OrdinalIgnoreCase))
                {
                    var (schema, name) = SplitTableName(req);
                    string full = $"{schema}.{name}";
                    if (lookupByFull.TryGetValue(full, out var match))
                    {
                        if (addedIds.Add(match.ObjectId))
                            selected.Add(match);
                    }
                    else if (!req.Contains('.') && lookupByName.TryGetValue(name, out var matches) && matches.Count == 1)
                    {
                        if (addedIds.Add(matches[0].ObjectId))
                            selected.Add(matches[0]);
                    }
                    else
                    {
                        missing.Add(req);
                    }
                }

                if (missing.Count > 0)
                {
                    throw new InvalidOperationException(
                        $"Table(s) not found in source database '{database}': {string.Join(", ", missing)}.");
                }
            }

            selected.Sort((a, b) =>
            {
                int sc = StringComparer.OrdinalIgnoreCase.Compare(a.Schema, b.Schema);
                return sc != 0 ? sc : StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
            });

            var result = new List<TableSchema>(selected.Count);
            foreach (var t in selected)
            {
                var columns = ReadColumns(conn, t.ObjectId);
                var indexes = ReadIndexes(conn, t.ObjectId);
                result.Add(new TableSchema(t.Schema, t.Name, columns, indexes));
            }
            return result;
        }

        private static List<(int ObjectId, string Schema, string Name)> ReadTableList(SqlConnection conn)
        {
            var list = new List<(int, string, string)>();
            using var cmd = new SqlCommand(
                @"SELECT t.object_id, s.name AS schema_name, t.name AS table_name
                  FROM sys.tables t
                  INNER JOIN sys.schemas s ON s.schema_id = t.schema_id
                  WHERE t.is_ms_shipped = 0
                  ORDER BY s.name, t.name;",
                conn);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                list.Add((reader.GetInt32(0), reader.GetString(1), reader.GetString(2)));
            }
            return list;
        }

        private static List<ColumnSchema> ReadColumns(SqlConnection conn, int objectId)
        {
            var list = new List<ColumnSchema>();
            using var cmd = new SqlCommand(
                @"SELECT c.column_id,
                         c.name,
                         bt.name AS base_type_name,
                         c.max_length,
                         c.precision,
                         c.scale,
                         c.is_nullable,
                         c.is_identity,
                         c.is_computed,
                         c.collation_name
                  FROM sys.columns c
                  INNER JOIN sys.types ut ON ut.user_type_id = c.user_type_id
                  INNER JOIN sys.types bt ON bt.user_type_id = ut.system_type_id AND bt.system_type_id = bt.user_type_id
                  WHERE c.object_id = @objId
                  ORDER BY c.column_id;",
                conn);
            cmd.Parameters.AddWithValue("@objId", objectId);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                list.Add(new ColumnSchema(
                    columnId: reader.GetInt32(0),
                    name: reader.GetString(1),
                    sqlTypeName: reader.GetString(2),
                    maxLength: reader.GetInt16(3),
                    precision: reader.GetByte(4),
                    scale: reader.GetByte(5),
                    isNullable: reader.GetBoolean(6),
                    isIdentity: reader.GetBoolean(7),
                    isComputed: reader.GetBoolean(8),
                    collationName: reader.IsDBNull(9) ? null : reader.GetString(9)));
            }
            return list;
        }

        private static List<IndexSchema> ReadIndexes(SqlConnection conn, int objectId)
        {
            var indexes = new Dictionary<int, (string Name, bool IsPk, bool IsUnique, string? Filter, List<IndexColumnSchema> Cols)>();
            var order = new List<int>();

            using var cmd = new SqlCommand(
                @"SELECT i.index_id,
                         i.name,
                         i.is_primary_key,
                         i.is_unique,
                         i.filter_definition,
                         c.name AS column_name,
                         ic.is_descending_key
                  FROM sys.indexes i
                  INNER JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
                  INNER JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                  WHERE i.object_id = @objId
                    AND (i.is_primary_key = 1 OR i.is_unique = 1)
                    AND ic.is_included_column = 0
                    AND i.name IS NOT NULL
                  ORDER BY i.is_primary_key DESC, i.name, ic.key_ordinal;",
                conn);
            cmd.Parameters.AddWithValue("@objId", objectId);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                int indexId = reader.GetInt32(0);
                if (!indexes.TryGetValue(indexId, out var entry))
                {
                    entry = (
                        reader.GetString(1),
                        reader.GetBoolean(2),
                        reader.GetBoolean(3),
                        reader.IsDBNull(4) ? null : reader.GetString(4),
                        new List<IndexColumnSchema>());
                    indexes[indexId] = entry;
                    order.Add(indexId);
                }
                entry.Cols.Add(new IndexColumnSchema(reader.GetString(5), reader.GetBoolean(6)));
            }

            var result = new List<IndexSchema>(order.Count);
            foreach (int id in order)
            {
                var e = indexes[id];
                result.Add(new IndexSchema(e.Name, e.IsPk, e.IsUnique, e.Filter, e.Cols));
            }
            return result;
        }

        /// <summary>Generates the SQL DDL statements to recreate a table with its PK and unique indexes.</summary>
        public static List<string> BuildTableDdl(TableSchema table)
        {
            var statements = new List<string>();
            string qSchema = DatabaseGuard.QuoteIdent(table.Schema);
            string qTable = DatabaseGuard.QuoteIdent(table.Name);
            string fullQuoted = $"{qSchema}.{qTable}";

            if (!string.Equals(table.Schema, "dbo", StringComparison.OrdinalIgnoreCase))
            {
                string schemaLiteral = table.Schema.Replace("'", "''");
                statements.Add($"IF SCHEMA_ID(N'{schemaLiteral}') IS NULL EXEC(N'CREATE SCHEMA {qSchema}');");
            }

            string fullLiteral = $"{table.Schema}.{table.Name}".Replace("'", "''");
            statements.Add($"IF OBJECT_ID(N'{fullLiteral}', N'U') IS NOT NULL DROP TABLE {fullQuoted};");

            var sb = new StringBuilder();
            sb.Append("CREATE TABLE ").Append(fullQuoted).AppendLine(" (");
            for (int i = 0; i < table.Columns.Count; i++)
            {
                ColumnSchema col = table.Columns[i];
                sb.Append("    ").Append(DatabaseGuard.QuoteIdent(col.Name)).Append(' ').Append(FormatSqlType(col));
                // Computed columns and timestamp/rowversion columns are materialized as nullable regular columns
                // so deterministic inserts never fail; IDENTITY is omitted so explicit link keys can be inserted.
                bool nullable = col.IsNullable || col.IsComputed || col.SqlTypeName == "timestamp" || col.SqlTypeName == "rowversion";
                sb.Append(nullable ? " NULL" : " NOT NULL");
                if (i < table.Columns.Count - 1)
                    sb.Append(',');
                sb.AppendLine();
            }

            IndexSchema? pk = table.Indexes.FirstOrDefault(ix => ix.IsPrimaryKey);
            if (pk != null && pk.Columns.Count > 0)
            {
                // Append PK constraint inside CREATE TABLE
                int lastNewline = sb.ToString().LastIndexOf(Environment.NewLine, StringComparison.Ordinal);
                if (lastNewline >= 0)
                    sb.Insert(lastNewline, ",");
                sb.Append("    CONSTRAINT ").Append(DatabaseGuard.QuoteIdent(pk.Name)).Append(" PRIMARY KEY (");
                sb.Append(string.Join(", ", pk.Columns.Select(c => DatabaseGuard.QuoteIdent(c.ColumnName) + (c.IsDescending ? " DESC" : " ASC"))));
                sb.AppendLine(")");
            }

            sb.Append(");");
            statements.Add(sb.ToString());

            foreach (IndexSchema ix in table.Indexes.Where(i => !i.IsPrimaryKey && i.IsUnique && i.Columns.Count > 0))
            {
                var ixSb = new StringBuilder();
                ixSb.Append("CREATE UNIQUE INDEX ").Append(DatabaseGuard.QuoteIdent(ix.Name))
                    .Append(" ON ").Append(fullQuoted).Append(" (")
                    .Append(string.Join(", ", ix.Columns.Select(c => DatabaseGuard.QuoteIdent(c.ColumnName) + (c.IsDescending ? " DESC" : " ASC"))))
                    .Append(')');
                if (!string.IsNullOrWhiteSpace(ix.FilterDefinition))
                {
                    ixSb.Append(" WHERE ").Append(ix.FilterDefinition);
                }
                ixSb.Append(';');
                statements.Add(ixSb.ToString());
            }

            return statements;
        }

        public static string FormatSqlType(ColumnSchema col)
        {
            switch (col.SqlTypeName)
            {
                case "nvarchar":
                case "nchar":
                    return col.MaxLength < 0
                        ? $"{col.SqlTypeName}(max)"
                        : $"{col.SqlTypeName}({(col.MaxLength / 2).ToString(CultureInfo.InvariantCulture)})";
                case "varchar":
                case "char":
                case "varbinary":
                case "binary":
                    return col.MaxLength < 0
                        ? $"{col.SqlTypeName}(max)"
                        : $"{col.SqlTypeName}({col.MaxLength.ToString(CultureInfo.InvariantCulture)})";
                case "decimal":
                case "numeric":
                    return $"{col.SqlTypeName}({col.Precision.ToString(CultureInfo.InvariantCulture)},{col.Scale.ToString(CultureInfo.InvariantCulture)})";
                case "datetime2":
                case "datetimeoffset":
                case "time":
                    return $"{col.SqlTypeName}({col.Scale.ToString(CultureInfo.InvariantCulture)})";
                case "timestamp":
                case "rowversion":
                    return "varbinary(8)";
                default:
                    return col.SqlTypeName;
            }
        }

        /// <summary>
        /// Copies the requested tables' schemas from source (read-only) to target (creating and marking target if absent,
        /// or refusing if target exists without the <c>SimpleReports.Synth</c> mark).
        /// </summary>
        public static int CopySchemas(
            string sourceServer,
            string sourceDatabase,
            string targetServer,
            string targetDatabase,
            IReadOnlyCollection<string>? requestedTables,
            TextWriter? log = null)
        {
            bool created = DatabaseGuard.EnsureTargetDatabaseForSchema(targetServer, targetDatabase);
            log?.WriteLine(created
                ? $"Created and marked synthetic database '{targetDatabase}' on '{targetServer}'."
                : $"Using existing marked synthetic database '{targetDatabase}' on '{targetServer}'.");

            List<TableSchema> tables = ReadSchemas(sourceServer, sourceDatabase, requestedTables);

            using var targetConn = new SqlConnection(DatabaseGuard.BuildWriteConnectionString(targetServer, targetDatabase));
            targetConn.Open();

            foreach (TableSchema table in tables)
            {
                foreach (string sql in BuildTableDdl(table))
                {
                    using var cmd = new SqlCommand(sql, targetConn) { CommandTimeout = 120 };
                    cmd.ExecuteNonQuery();
                }
                log?.WriteLine($"  schema: {table.FullName} ({table.Columns.Count} cols, {table.Indexes.Count} key/unique idx)");
            }

            return tables.Count;
        }
    }
}
