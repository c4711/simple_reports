using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SimpleReports.Data
{
    /// <summary>
    /// CSV after RFC 4180: the first record is the header; fields are separated by the separator (default comma),
    /// records by CRLF or LF; a field in double quotes may contain separators, line breaks and doubled quotes.
    /// An empty unquoted field is null, a quoted empty field (<c>""</c>) is the empty string. Empty lines are skipped.
    /// Errors are <see cref="FormatException"/> with the line number.
    /// </summary>
    internal static class Csv
    {
        public static (List<string> Header, List<object?[]> Rows) Parse(string text, char separator)
        {
            if (separator == '"' || separator == '\r' || separator == '\n') throw new ArgumentException("Invalid CSV separator.", nameof(separator));
            int pos = text.Length > 0 && text[0] == (char)0xFEFF ? 1 : 0;   // byte order mark
            int line = 1;
            List<string>? header = null;
            var rows = new List<object?[]>();

            while (pos < text.Length)
            {
                int recordLine = line;
                if (text[pos] == '\n' || (text[pos] == '\r' && pos + 1 < text.Length && text[pos + 1] == '\n'))
                {
                    pos += text[pos] == '\r' ? 2 : 1;
                    line++;
                    continue;
                }

                var fields = new List<object?>();
                while (true)
                {
                    object? field;
                    if (pos < text.Length && text[pos] == '"')
                    {
                        pos++;
                        var sb = new StringBuilder();
                        while (true)
                        {
                            if (pos >= text.Length) throw Error(recordLine, "a quoted field is not closed");
                            char c = text[pos++];
                            if (c == '"')
                            {
                                if (pos < text.Length && text[pos] == '"')
                                {
                                    sb.Append('"');
                                    pos++;
                                    continue;
                                }
                                break;
                            }
                            if (c == '\n') line++;
                            sb.Append(c);
                        }
                        if (pos < text.Length && text[pos] != separator && text[pos] != '\n' && !(text[pos] == '\r' && pos + 1 < text.Length && text[pos + 1] == '\n'))
                            throw Error(line, "unexpected text after a closing quote");
                        field = sb.ToString();
                    }
                    else
                    {
                        int start = pos;
                        while (pos < text.Length && text[pos] != separator && text[pos] != '\n' && !(text[pos] == '\r' && pos + 1 < text.Length && text[pos + 1] == '\n'))
                            pos++;
                        field = pos == start ? null : text.Substring(start, pos - start);
                    }
                    fields.Add(field);

                    if (pos < text.Length && text[pos] == separator)
                    {
                        pos++;
                        continue;
                    }
                    if (pos < text.Length)
                    {
                        pos += text[pos] == '\r' ? 2 : 1;
                        line++;
                    }
                    break;
                }

                if (header == null)
                {
                    header = new List<string>();
                    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (object? f in fields)
                    {
                        string name = (f as string ?? "").Trim();
                        if (name.Length == 0) throw Error(recordLine, "the header has an empty column name");
                        if (!seen.Add(name)) throw Error(recordLine, "the header has the column '" + name + "' twice");
                        header.Add(name);
                    }
                }
                else
                {
                    if (fields.Count != header.Count)
                        throw Error(recordLine, "the record has " + fields.Count.ToString(CultureInfo.InvariantCulture) + " fields, the header has "
                            + header.Count.ToString(CultureInfo.InvariantCulture));
                    rows.Add(fields.ToArray());
                }
            }

            if (header == null) throw new FormatException("Invalid CSV: no header line.");
            return (header, rows);
        }

        private static FormatException Error(int line, string message) =>
            new FormatException("Invalid CSV at line " + line.ToString(CultureInfo.InvariantCulture) + ": " + message + ".");
    }
}
