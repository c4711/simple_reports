using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SimpleReports.Data
{
    /// <summary>A JSON object with its properties in document order.</summary>
    internal sealed class JsonObject : List<KeyValuePair<string, object?>>
    {
    }

    /// <summary>
    /// Parses JSON text into a small document model (AD5): <see cref="JsonObject"/>, <c>List&lt;object?&gt;</c> for arrays,
    /// <c>string</c>, <see cref="JsonNumber"/>, <c>bool</c> and null. On net10.0 the text is parsed by
    /// <c>System.Text.Json</c>; the netstandard2.0 build has no package dependencies and uses <see cref="Parse"/>'s own
    /// reader. Both reject the same inputs: comments, trailing commas, duplicate property names, nesting deeper than 64.
    /// Errors are <see cref="FormatException"/> with line and column.
    /// </summary>
    internal static class Json
    {
        public const int MaxDepth = 64;

        public static object? Parse(string text)
        {
#if NET
            return SystemTextJson.Parse(text);
#else
            return ParseOwn(text);
#endif
        }

        /// <summary>The reader of the netstandard2.0 build; available in both builds so the tests compare it with System.Text.Json.</summary>
        public static object? ParseOwn(string text) => new Reader(text).ReadDocument();

        private sealed class Reader
        {
            private readonly string _text;
            private int _pos;

            public Reader(string text)
            {
                _text = text;
                if (_text.Length > 0 && _text[0] == (char)0xFEFF) _pos = 1;   // byte order mark
            }

            public object? ReadDocument()
            {
                SkipWhitespace();
                object? value = ReadValue(0);
                SkipWhitespace();
                if (_pos < _text.Length) throw Error("unexpected text after the end of the document");
                return value;
            }

            private object? ReadValue(int depth)
            {
                if (_pos >= _text.Length) throw Error("unexpected end of the document");
                char c = _text[_pos];
                switch (c)
                {
                    case '{': return ReadObject(depth + 1);
                    case '[': return ReadArray(depth + 1);
                    case '"': return ReadString();
                    case 't': return ReadWord("true", true);
                    case 'f': return ReadWord("false", false);
                    case 'n': return ReadWord("null", null);
                    default:
                        if (c == '-' || (c >= '0' && c <= '9')) return ReadNumber();
                        throw Error("unexpected character '" + c + "'");
                }
            }

            private JsonObject ReadObject(int depth)
            {
                if (depth > MaxDepth) throw Error("nesting deeper than " + MaxDepth.ToString(CultureInfo.InvariantCulture));
                _pos++;
                var result = new JsonObject();
                var names = new HashSet<string>(StringComparer.Ordinal);
                SkipWhitespace();
                if (Peek() == '}')
                {
                    _pos++;
                    return result;
                }
                while (true)
                {
                    SkipWhitespace();
                    if (Peek() != '"') throw Error("expected a property name");
                    int at = _pos;
                    string name = ReadString();
                    if (!names.Add(name)) throw Error("duplicate property '" + name + "'", at);
                    SkipWhitespace();
                    Expect(':');
                    SkipWhitespace();
                    result.Add(new KeyValuePair<string, object?>(name, ReadValue(depth)));
                    SkipWhitespace();
                    char c = Peek();
                    _pos++;
                    if (c == '}') return result;
                    if (c != ',') throw Error("expected ',' or '}'", _pos - 1);
                }
            }

            private List<object?> ReadArray(int depth)
            {
                if (depth > MaxDepth) throw Error("nesting deeper than " + MaxDepth.ToString(CultureInfo.InvariantCulture));
                _pos++;
                var result = new List<object?>();
                SkipWhitespace();
                if (Peek() == ']')
                {
                    _pos++;
                    return result;
                }
                while (true)
                {
                    SkipWhitespace();
                    result.Add(ReadValue(depth));
                    SkipWhitespace();
                    char c = Peek();
                    _pos++;
                    if (c == ']') return result;
                    if (c != ',') throw Error("expected ',' or ']'", _pos - 1);
                }
            }

            private string ReadString()
            {
                _pos++;
                var sb = new StringBuilder();
                while (true)
                {
                    if (_pos >= _text.Length) throw Error("unterminated string");
                    char c = _text[_pos++];
                    if (c == '"') return sb.ToString();
                    if (c < ' ') throw Error("control character in a string", _pos - 1);
                    if (c != '\\')
                    {
                        sb.Append(c);
                        continue;
                    }
                    if (_pos >= _text.Length) throw Error("unterminated string");
                    char e = _text[_pos++];
                    switch (e)
                    {
                        case '"': sb.Append('"'); break;
                        case '\\': sb.Append('\\'); break;
                        case '/': sb.Append('/'); break;
                        case 'b': sb.Append('\b'); break;
                        case 'f': sb.Append('\f'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        case 'u':
                            {
                                if (_pos + 4 > _text.Length) throw Error("invalid \\u escape");
                                int code = 0;
                                for (int i = 0; i < 4; i++)
                                {
                                    int h = HexValue(_text[_pos + i]);
                                    if (h < 0) throw Error("invalid \\u escape", _pos + i);
                                    code = code * 16 + h;
                                }
                                _pos += 4;
                                sb.Append((char)code);
                                break;
                            }
                        default:
                            throw Error("invalid escape '\\" + e + "'", _pos - 1);
                    }
                }
            }

            private static int HexValue(char c)
            {
                if (c >= '0' && c <= '9') return c - '0';
                if (c >= 'a' && c <= 'f') return c - 'a' + 10;
                if (c >= 'A' && c <= 'F') return c - 'A' + 10;
                return -1;
            }

            private JsonNumber ReadNumber()
            {
                int start = _pos;
                if (Peek() == '-') _pos++;
                if (Peek() == '0') _pos++;
                else if (IsDigit(Peek())) while (IsDigit(Peek())) _pos++;
                else throw Error("invalid number", start);
                if (Peek() == '.')
                {
                    _pos++;
                    if (!IsDigit(Peek())) throw Error("invalid number", start);
                    while (IsDigit(Peek())) _pos++;
                }
                if (Peek() == 'e' || Peek() == 'E')
                {
                    _pos++;
                    if (Peek() == '+' || Peek() == '-') _pos++;
                    if (!IsDigit(Peek())) throw Error("invalid number", start);
                    while (IsDigit(Peek())) _pos++;
                }
                return new JsonNumber(_text.Substring(start, _pos - start));
            }

            private static bool IsDigit(char c) => c >= '0' && c <= '9';

            private object? ReadWord(string word, object? value)
            {
                if (string.CompareOrdinal(_text, _pos, word, 0, word.Length) != 0) throw Error("unexpected character '" + _text[_pos] + "'");
                _pos += word.Length;
                return value;
            }

            private char Peek() => _pos < _text.Length ? _text[_pos] : '\0';

            private void Expect(char c)
            {
                if (Peek() != c) throw Error("expected '" + c + "'");
                _pos++;
            }

            private void SkipWhitespace()
            {
                while (_pos < _text.Length)
                {
                    char c = _text[_pos];
                    if (c != ' ' && c != '\t' && c != '\n' && c != '\r') break;
                    _pos++;
                }
            }

            private FormatException Error(string message) => Error(message, _pos);

            private FormatException Error(string message, int at)
            {
                int line = 1, column = 1;
                for (int i = 0; i < at && i < _text.Length; i++)
                {
                    if (_text[i] == '\n')
                    {
                        line++;
                        column = 1;
                    }
                    else
                    {
                        column++;
                    }
                }
                return new FormatException("Invalid JSON at line " + line.ToString(CultureInfo.InvariantCulture) + ", column "
                    + column.ToString(CultureInfo.InvariantCulture) + ": " + message + ".");
            }
        }

#if NET
        private static class SystemTextJson
        {
            public static object? Parse(string text)
            {
                try
                {
                    if (text.Length > 0 && text[0] == (char)0xFEFF) text = text.Substring(1);   // byte order mark
                    using (System.Text.Json.JsonDocument document = System.Text.Json.JsonDocument.Parse(text,
                        new System.Text.Json.JsonDocumentOptions { MaxDepth = MaxDepth }))
                        return Convert(document.RootElement);
                }
                catch (System.Text.Json.JsonException ex)
                {
                    string where = ex.LineNumber.HasValue
                        ? " at line " + (ex.LineNumber.Value + 1).ToString(CultureInfo.InvariantCulture) + ", column " + ((ex.BytePositionInLine ?? 0) + 1).ToString(CultureInfo.InvariantCulture)
                        : "";
                    throw new FormatException("Invalid JSON" + where + ": " + ex.Message);
                }
                catch (InvalidOperationException ex)
                {
                    throw new FormatException("Invalid JSON: " + ex.Message);
                }
            }

            private static object? Convert(System.Text.Json.JsonElement element)
            {
                switch (element.ValueKind)
                {
                    case System.Text.Json.JsonValueKind.Object:
                        {
                            var result = new JsonObject();
                            var names = new HashSet<string>(StringComparer.Ordinal);
                            foreach (System.Text.Json.JsonProperty property in element.EnumerateObject())
                            {
                                if (!names.Add(property.Name)) throw new FormatException("Invalid JSON: duplicate property '" + property.Name + "'.");
                                result.Add(new KeyValuePair<string, object?>(property.Name, Convert(property.Value)));
                            }
                            return result;
                        }
                    case System.Text.Json.JsonValueKind.Array:
                        {
                            var result = new List<object?>();
                            foreach (System.Text.Json.JsonElement item in element.EnumerateArray()) result.Add(Convert(item));
                            return result;
                        }
                    case System.Text.Json.JsonValueKind.String: return element.GetString();
                    case System.Text.Json.JsonValueKind.Number: return new JsonNumber(element.GetRawText());
                    case System.Text.Json.JsonValueKind.True: return true;
                    case System.Text.Json.JsonValueKind.False: return false;
                    default: return null;
                }
            }
        }
#endif
    }
}
