using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SimpleReports.CrystalBridge
{
    /// <summary>The report options and culture of a conformance run (tests/conformance/record.json).</summary>
    public sealed class ConformanceRun
    {
        public ConformanceRun(string name, string culture, bool caseInsensitive, bool nullToDefault, bool otherNullsToDefault)
        {
            Name = name;
            Culture = culture;
            CaseInsensitive = caseInsensitive;
            NullToDefault = nullToDefault;
            OtherNullsToDefault = otherNullsToDefault;
        }

        public string Name { get; }
        public string Culture { get; }
        public bool CaseInsensitive { get; }
        public bool NullToDefault { get; }
        public bool OtherNullsToDefault { get; }
    }

    /// <summary>The one record every case reads, as a DataTable for Crystal, and the runs.</summary>
    public sealed class ConformanceRecord
    {
        private ConformanceRecord(DataTable table, IReadOnlyDictionary<string, ConformanceRun> runs)
        {
            Table = table;
            Runs = runs;
        }

        public DataTable Table { get; }
        public IReadOnlyDictionary<string, ConformanceRun> Runs { get; }

        public static ConformanceRecord Parse(string json)
        {
            JsonNode root = JsonNode.Parse(json)!;
            var table = new DataTable((string)root["table"]!);
            var values = new List<object>();
            foreach (JsonNode? field in root["fields"]!.AsArray())
            {
                // "column" names the DataSet column type where the value type does not say it: decimal, int, short
                string type = (string?)field!["column"] ?? (string)field["type"]!;
                Type clr = ColumnType(type);
                table.Columns.Add((string)field["name"]!, clr);
                values.Add(ColumnValue(field["value"], clr));
            }
            table.Rows.Add(values.ToArray());
            var runs = new Dictionary<string, ConformanceRun>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, JsonNode?> r in root["runs"]!.AsObject())
                runs.Add(r.Key, new ConformanceRun(r.Key, (string)r.Value!["culture"]!, (bool)r.Value["caseInsensitiveStrings"]!, (bool)r.Value["convertNullToDefault"]!, (bool)r.Value["convertOtherNullsToDefault"]!));
            return new ConformanceRecord(table, runs);
        }

        private static Type ColumnType(string type)
        {
            switch (type)
            {
                case "number": return typeof(double);
                case "currency":
                case "decimal": return typeof(decimal);
                case "int": return typeof(int);
                case "short": return typeof(short);
                case "boolean": return typeof(bool);
                case "date":
                case "datetime": return typeof(DateTime);
                default: return typeof(string);
            }
        }

        private static object ColumnValue(JsonNode? value, Type type)
        {
            if (value == null) return DBNull.Value;
            if (type == typeof(string)) return (string)value!;
            if (type == typeof(bool)) return (bool)value;
            if (type == typeof(DateTime)) return DateTime.Parse((string)value!, CultureInfo.InvariantCulture);
            return Convert.ChangeType(value.GetValue<decimal>(), type, CultureInfo.InvariantCulture);
        }
    }

    public sealed class ConformanceCase
    {
        public ConformanceCase(string id, string? type, string? formula, string? field)
        {
            Id = id;
            Type = type;
            Formula = formula;
            Field = field;
        }

        public string Id { get; }

        /// <summary>The type of the formula field; null for a field case.</summary>
        public string? Type { get; }

        public string? Formula { get; }

        /// <summary>A database field shown directly, "T.n1".</summary>
        public string? Field { get; }
    }

    /// <summary>A file of the formula conformance suite (tests/conformance/*.cases.json), for reading and for new Crystal results.</summary>
    public sealed class ConformanceFile
    {
        private readonly JsonNode _root;

        private ConformanceFile(JsonNode root)
        {
            _root = root;
            Runs = root["runs"]!.AsArray().Select(r => (string)r!).ToList();
            Cases = root["cases"]!.AsArray().Select(c => new ConformanceCase((string)c!["id"]!, (string?)c["type"], (string?)c["formula"], (string?)c["field"])).ToList();
        }

        public IReadOnlyList<string> Runs { get; }
        public IReadOnlyList<ConformanceCase> Cases { get; }

        public static ConformanceFile Parse(string json) => new ConformanceFile(JsonNode.Parse(json)!);

        private JsonObject Node(string id) => _root["cases"]!.AsArray().Select(c => c!.AsObject()).First(c => (string)c["id"]! == id);

        public bool IsSkipped(string id, string run) => Node(id)["skip"] is JsonObject skip && skip.ContainsKey(run);

        /// <summary>The expected text; null for a case that has none yet.</summary>
        public string? Expected(string id, string run)
        {
            JsonNode? e = Node(id)["expected"];
            if (e is JsonObject perRun) return (string?)(perRun[run] ?? perRun["base"]);
            return (string?)e;
        }

        /// <summary>An expected error matches any error: its message is informational.</summary>
        public bool Matches(string id, string run, string result)
        {
            string? expected = Expected(id, run);
            return expected == result || (expected != null && IsError(expected) && IsError(result));
        }

        private static bool IsError(string text) => text.StartsWith("#ERROR", StringComparison.Ordinal);

        /// <summary>Sets the expected texts of a case: one string when all runs agree, else the base and the runs that differ.</summary>
        public void SetExpected(string id, IReadOnlyDictionary<string, string> byRun)
        {
            string main = byRun["base"];
            JsonNode value;
            if (byRun.Values.All(v => v == main)) value = JsonValue.Create(main)!;
            else
            {
                var perRun = new JsonObject { ["base"] = main };
                foreach (KeyValuePair<string, string> r in byRun)
                    if (r.Key != "base" && r.Value != main) perRun[r.Key] = r.Value;
                value = perRun;
            }
            Node(id)["expected"] = value;
        }

        /// <summary>The file in the suite's notation: indented by one blank.</summary>
        public string ToJson()
        {
            string json = _root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            var result = new StringBuilder();
            foreach (string line in json.Replace("\r\n", "\n").Split('\n'))
            {
                string trimmed = line.TrimStart(' ');
                result.Append(' ', (line.Length - trimmed.Length) / 2).Append(trimmed).Append('\n');
            }
            return result.ToString();
        }
    }
}
