using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using SimpleReports.Diagnostics;

namespace SimpleReports.Cli
{
    /// <summary>The list of <c>--coverage</c> (architecture §13.1): as text, or in the JSON of <c>--format json</c>.</summary>
    internal static class CoverageOutput
    {
        public static void WriteText(TextWriter output, CoverageResult coverage)
        {
            output.WriteLine("Coverage (true / false / null):");
            if (coverage.Entries.Count == 0) output.WriteLine("  no conditional formulas and no record selection");
            foreach (CoverageEntry e in coverage.Entries)
            {
                string counts = Text(e.True) + " / " + Text(e.False) + " / " + Text(e.Null) + (e.Failed > 0 ? ", failed " + Text(e.Failed) : "");
                string what = (e.Subreport != null ? "subreport " + e.Subreport + ", " : "") + (e.Where == e.Property ? e.Where : e.Where + ", " + e.Property);
                string never = e.Property == "color" || e.Property == "backColor" ? "" : e.True + e.False + e.Null == 0 ? "  <- never evaluated" : e.True == 0 ? "  <- never true" : e.False == 0 ? "  <- never false" : "";
                output.WriteLine("  " + counts.PadLeft(16) + "  " + what + ": " + Regex.Replace(e.Formula, @"\s+", " ") + never);
            }
            foreach (string note in coverage.Notes) output.WriteLine("  Note: " + note);
        }

        public static void WriteJson(Utf8JsonWriter json, CoverageResult coverage)
        {
            json.WriteStartObject("coverage");
            json.WriteStartArray("entries");
            foreach (CoverageEntry e in coverage.Entries)
            {
                json.WriteStartObject();
                json.WriteString("subreport", e.Subreport);
                json.WriteString("where", e.Where);
                json.WriteString("property", e.Property);
                json.WriteString("formula", e.Formula);
                json.WriteString("file", e.Location.File);
                json.WriteNumber("line", e.Location.Line);
                json.WriteNumber("column", e.Location.Column);
                json.WriteNumber("true", e.True);
                json.WriteNumber("false", e.False);
                json.WriteNumber("null", e.Null);
                json.WriteNumber("failed", e.Failed);
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteStartArray("notes");
            foreach (string note in coverage.Notes) json.WriteStringValue(note);
            json.WriteEndArray();
            json.WriteEndObject();
        }

        private static string Text(int n) => n.ToString(CultureInfo.InvariantCulture);
    }
}
