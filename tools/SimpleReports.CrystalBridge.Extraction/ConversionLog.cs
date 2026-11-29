using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using SimpleReports.Diagnostics;

namespace SimpleReports.CrystalBridge
{
    public enum LogLevel
    {
        /// <summary>A Crystal feature without counterpart: left out of the report definition.</summary>
        Unsupported,

        /// <summary>A formula outside the supported subset, kept verbatim for rewriting (SR2201).</summary>
        Untranslated,

        /// <summary>Converted, but not exactly.</summary>
        Approximated,

        /// <summary>Converted exactly; the owner should know about it.</summary>
        Warning,
    }

    public sealed class LogItem
    {
        public LogItem(LogLevel level, string where, string item, string detail)
        {
            Level = level;
            Where = where;
            Item = item;
            Detail = detail;
        }

        public LogLevel Level { get; }

        /// <summary>Part, section and object, e.g. "main DetailSection1/Field3".</summary>
        public string Where { get; }

        /// <summary>What it is, without report-specific names, so items can be counted over many reports.</summary>
        public string Item { get; }

        public string Detail { get; }
    }

    /// <summary>The conversion log of a report (spec §8.2): report.conversion.json.</summary>
    public sealed class ConversionLog
    {
        private readonly List<LogItem> _items = new List<LogItem>();

        public IReadOnlyList<LogItem> Items => _items;

        /// <summary>What the report contains: objects per kind, formulas, links, …</summary>
        public SortedDictionary<string, int> Counts { get; } = new SortedDictionary<string, int>(StringComparer.Ordinal);

        /// <summary>What <c>sr validate</c> says about the written report.</summary>
        public IReadOnlyList<Diagnostic> Validation { get; set; } = Array.Empty<Diagnostic>();

        public void Add(LogLevel level, string where, string item, string detail = "")
        {
            if (_items.Any(i => i.Level == level && i.Where == where && i.Item == item && i.Detail == detail)) return;
            _items.Add(new LogItem(level, where, item, detail));
        }

        public void Count(string what)
        {
            Counts.TryGetValue(what, out int n);
            Counts[what] = n + 1;
        }

        public string ToJson(string report)
        {
            using (var stream = new MemoryStream())
            {
                using (var w = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
                {
                    w.WriteStartObject();
                    w.WriteString("report", report);
                    w.WriteStartArray("items");
                    foreach (LogItem i in _items)
                    {
                        w.WriteStartObject();
                        w.WriteString("level", i.Level.ToString().ToLowerInvariant());
                        w.WriteString("where", i.Where);
                        w.WriteString("item", i.Item);
                        if (i.Detail.Length > 0) w.WriteString("detail", i.Detail);
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                    w.WriteStartArray("validation");
                    foreach (Diagnostic d in Validation)
                    {
                        w.WriteStartObject();
                        w.WriteString("code", d.Code);
                        w.WriteString("severity", d.Severity.ToString().ToLowerInvariant());
                        w.WriteNumber("line", d.Location.Line);
                        w.WriteString("message", d.Message);
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                    w.WriteStartObject("counts");
                    foreach (KeyValuePair<string, int> c in Counts) w.WriteNumber(c.Key, c.Value);
                    w.WriteEndObject();
                    w.WriteEndObject();
                }
                return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
            }
        }
    }
}
