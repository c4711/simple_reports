using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace SimpleReports.CrystalBridge
{
    /// <summary>
    /// The tables of a report and its subreports as a JSON file (AD36): what <c>SetDataSource</c> needs for synthetic golden
    /// tests. One DataSet per (sub)report, one DataTable per table alias, with the column types.
    /// <code>{ "parts": [ { "name": "main", "tables": [ { "alias": "t", "columns": [ { "name": "n", "type": "double" } ], "rows": [ [ 1.5 ] ] } ] } ] }</code>
    /// </summary>
    public static class TableSnapshot
    {
        /// <summary>The part name of the main report.</summary>
        public const string Main = "main";

        private static readonly Dictionary<string, Type> Types = new Dictionary<string, Type>(StringComparer.Ordinal)
        {
            ["string"] = typeof(string), ["boolean"] = typeof(bool), ["datetime"] = typeof(DateTime), ["decimal"] = typeof(decimal),
            ["double"] = typeof(double), ["single"] = typeof(float), ["long"] = typeof(long), ["int"] = typeof(int), ["short"] = typeof(short), ["byte"] = typeof(byte),
        };

        public static string Write(IEnumerable<KeyValuePair<string, DataSet>> parts)
        {
            using (var stream = new MemoryStream())
            {
                using (var w = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = false, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
                {
                    w.WriteStartObject();
                    w.WriteStartArray("parts");
                    foreach (KeyValuePair<string, DataSet> part in parts)
                    {
                        w.WriteStartObject();
                        w.WriteString("name", part.Key);
                        w.WriteStartArray("tables");
                        foreach (DataTable table in part.Value.Tables) WriteTable(w, table);
                        w.WriteEndArray();
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                    w.WriteEndObject();
                }
                return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
            }
        }

        private static void WriteTable(Utf8JsonWriter w, DataTable table)
        {
            w.WriteStartObject();
            w.WriteString("alias", table.TableName);
            w.WriteStartArray("columns");
            DataColumn[] columns = table.Columns.Cast<DataColumn>().ToArray();
            foreach (DataColumn c in columns)
            {
                w.WriteStartObject();
                w.WriteString("name", c.ColumnName);
                w.WriteString("type", TypeName(c.DataType) ?? throw new NotSupportedException("Column " + table.TableName + "." + c.ColumnName + " has the type " + c.DataType.Name + ", which a snapshot cannot hold."));
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartArray("rows");
            foreach (DataRow row in table.Rows)
            {
                w.WriteStartArray();
                foreach (DataColumn c in columns) WriteValue(w, row[c]);
                w.WriteEndArray();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }

        private static void WriteValue(Utf8JsonWriter w, object value)
        {
            switch (value)
            {
                case null:
                case DBNull _: w.WriteNullValue(); break;
                case string s: w.WriteStringValue(s); break;
                case bool b: w.WriteBooleanValue(b); break;
                case DateTime d: w.WriteStringValue(d.ToString("yyyy-MM-ddTHH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture)); break;
                case double d: w.WriteRawValue(d.ToString("R", CultureInfo.InvariantCulture)); break;
                case float f: w.WriteRawValue(f.ToString("R", CultureInfo.InvariantCulture)); break;
                case decimal m: w.WriteNumberValue(m); break;
                default: w.WriteNumberValue(Convert.ToInt64(value, CultureInfo.InvariantCulture)); break;
            }
        }

        public static Dictionary<string, DataSet> Read(string json)
        {
            var parts = new Dictionary<string, DataSet>(StringComparer.OrdinalIgnoreCase);
            using (JsonDocument doc = JsonDocument.Parse(json))
                foreach (JsonElement part in doc.RootElement.GetProperty("parts").EnumerateArray())
                {
                    string name = part.GetProperty("name").GetString()!;
                    var set = new DataSet(name);
                    foreach (JsonElement t in part.GetProperty("tables").EnumerateArray()) set.Tables.Add(ReadTable(t));
                    parts.Add(name, set);
                }
            return parts;
        }

        private static DataTable ReadTable(JsonElement t)
        {
            var table = new DataTable(t.GetProperty("alias").GetString());
            foreach (JsonElement c in t.GetProperty("columns").EnumerateArray())
            {
                string type = c.GetProperty("type").GetString()!;
                if (!Types.TryGetValue(type, out Type? clr)) throw new FormatException("Unknown column type '" + type + "'.");
                table.Columns.Add(c.GetProperty("name").GetString(), clr);
            }
            foreach (JsonElement r in t.GetProperty("rows").EnumerateArray())
            {
                object[] values = r.EnumerateArray().Select((v, i) => Value(v, table.Columns[i].DataType)).ToArray();
                table.Rows.Add(values);
            }
            return table;
        }

        private static object Value(JsonElement v, Type type)
        {
            if (v.ValueKind == JsonValueKind.Null) return DBNull.Value;
            if (type == typeof(string)) return v.GetString()!;
            if (type == typeof(bool)) return v.GetBoolean();
            if (type == typeof(DateTime)) return DateTime.Parse(v.GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.None);
            if (type == typeof(double)) return double.Parse(v.GetRawText(), NumberStyles.Float, CultureInfo.InvariantCulture);
            if (type == typeof(float)) return float.Parse(v.GetRawText(), NumberStyles.Float, CultureInfo.InvariantCulture);
            return Convert.ChangeType(v.GetDecimal(), type, CultureInfo.InvariantCulture);
        }

        private static string? TypeName(Type type) => Types.Where(t => t.Value == type).Select(t => t.Key).FirstOrDefault();
    }
}
