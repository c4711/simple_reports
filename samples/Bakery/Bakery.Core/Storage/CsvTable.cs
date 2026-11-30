using System.Text;

namespace Bakery;

/// <summary>A data file that cannot be read; names the file and the line (BK-R33). The message is German.</summary>
public sealed class DataFileException(string file, int line, string problem)
    : Exception(line > 0 ? file + ", Zeile " + line + ": " + problem : file + ": " + problem)
{
    public string File { get; } = file;

    public int Line { get; } = line;
}

/// <summary>
/// One CSV file in the format of §6.1: RFC 4180, comma, header line, UTF-8 with byte order mark, CRLF. An empty field is
/// null, a quoted empty field the empty string, and both are written back as read.
/// </summary>
public sealed class CsvTable
{
    public CsvTable(IReadOnlyList<string> header)
    {
        Header = header;
    }

    public IReadOnlyList<string> Header { get; }

    /// <summary>The rows, each with as many fields as the header, and the line they start in (0 for a new row).</summary>
    public List<(string?[] Fields, int Line)> Rows { get; } = [];

    public static CsvTable Read(byte[] content, string file)
    {
        string text;
        try
        {
            text = new UTF8Encoding(false, true).GetString(content);
        }
        catch (DecoderFallbackException)
        {
            throw new DataFileException(file, 0, "Die Datei ist nicht UTF-8-kodiert.");
        }
        return new Parser(text.TrimStart('﻿'), file).Read();
    }

    public byte[] Write()
    {
        var text = new StringBuilder();
        Append(text, Header);
        foreach ((string?[] fields, _) in Rows) Append(text, fields);
        return [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(text.ToString())];
    }

    private static void Append(StringBuilder text, IReadOnlyList<string?> fields)
    {
        for (int i = 0; i < fields.Count; i++)
        {
            if (i > 0) text.Append(',');
            string? field = fields[i];
            if (field == null) continue;
            if (field.Length == 0 || field.AsSpan().IndexOfAny(",\"\r\n") >= 0) text.Append('"').Append(field.Replace("\"", "\"\"")).Append('"');
            else text.Append(field);
        }
        text.Append("\r\n");
    }

    private sealed class Parser(string text, string file)
    {
        private int _pos;
        private int _line = 1;

        public CsvTable Read()
        {
            CsvTable? table = null;
            while (_pos < text.Length)
            {
                if (LineBreak())
                {
                    Next();
                    continue;
                }
                int line = _line;
                string?[] fields = Record();
                if (table == null)
                {
                    if (fields.Any(string.IsNullOrEmpty) || fields.Distinct(StringComparer.OrdinalIgnoreCase).Count() < fields.Length)
                        throw new DataFileException(file, line, "Die Kopfzeile hat leere oder doppelte Spaltennamen.");
                    table = new CsvTable(fields!);
                }
                else if (fields.Length != table.Header.Count)
                {
                    throw new DataFileException(file, line, "Die Zeile hat " + fields.Length + " statt " + table.Header.Count + " Felder.");
                }
                else
                {
                    table.Rows.Add((fields, line));
                }
            }
            return table ?? throw new DataFileException(file, 1, "Die Kopfzeile fehlt.");
        }

        private bool LineBreak() => text[_pos] == '\n' || (text[_pos] == '\r' && _pos + 1 < text.Length && text[_pos + 1] == '\n');

        private void Next()
        {
            _pos += text[_pos] == '\r' ? 2 : 1;
            _line++;
        }

        private string?[] Record()
        {
            var fields = new List<string?>();
            while (true)
            {
                fields.Add(_pos < text.Length && text[_pos] == '"' ? Quoted() : Plain());
                if (_pos >= text.Length) break;
                if (text[_pos] == ',')
                {
                    _pos++;
                    continue;
                }
                if (!LineBreak()) throw new DataFileException(file, _line, "Nach einem schließenden Anführungszeichen steht weiterer Text.");
                Next();
                break;
            }
            return [.. fields];
        }

        private string? Plain()
        {
            int start = _pos;
            while (_pos < text.Length && text[_pos] != ',' && !LineBreak()) _pos++;
            return _pos == start ? null : text[start.._pos];
        }

        private string Quoted()
        {
            int line = _line;
            var value = new StringBuilder();
            for (_pos++; _pos < text.Length; _pos++)
            {
                char c = text[_pos];
                if (c == '"')
                {
                    if (_pos + 1 >= text.Length || text[_pos + 1] != '"')
                    {
                        _pos++;
                        return value.ToString();
                    }
                    _pos++;
                }
                if (c == '\n') _line++;
                value.Append(c);
            }
            throw new DataFileException(file, line, "Ein Feld in Anführungszeichen ist nicht geschlossen.");
        }
    }
}
