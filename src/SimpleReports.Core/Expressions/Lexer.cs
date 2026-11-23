using System;
using System.Collections.Generic;
using System.Text;

namespace SimpleReports.Expressions
{
    internal enum TokenKind
    {
        Number,
        String,
        Date,
        Field,
        Parameter,
        Formula,
        RunningTotal,
        Identifier,
        Operator,
        LeftParen,
        RightParen,
        LeftBracket,
        RightBracket,
        Comma,
        Colon,
        Semicolon,
        End,
    }

    internal sealed class Token
    {
        public Token(TokenKind kind, string text, int position)
        {
            Kind = kind;
            Text = text;
            Position = position;
        }

        public TokenKind Kind { get; }

        /// <summary>For Field/Parameter/Formula/RunningTotal: the name inside the braces; for String and Date: the text inside the quotes.</summary>
        public string Text { get; }

        /// <summary>Offset of the token in the formula text.</summary>
        public int Position { get; }

        public bool Is(string keyword) => Kind == TokenKind.Identifier && string.Equals(Text, keyword, StringComparison.OrdinalIgnoreCase);

        public bool IsOp(string op) => Kind == TokenKind.Operator && Text == op;

        public override string ToString() => Kind == TokenKind.End ? "end of formula" : "'" + Text + "'";
    }

    /// <summary>A syntax error with its offset inside the formula text.</summary>
    internal sealed class FormulaSyntaxException : Exception
    {
        public FormulaSyntaxException(string message, int position)
            : base(message)
        {
            Position = position;
        }

        public int Position { get; }
    }

    /// <summary>
    /// Hand-written lexer for the Crystal-syntax subset (spec §4, architecture §5.1): numbers without exponent
    /// (K8: 1e15 is a syntax error), strings in double or single quotes with doubled quotes, <c>#…#</c> date-time
    /// literals, <c>{…}</c> references, <c>//</c> comments. Keywords are identifiers, compared without case.
    /// </summary>
    internal static class Lexer
    {
        /// <summary>Longest formula text accepted (T-SEC-02).</summary>
        public const int MaxLength = 65536;

        public static List<Token> Tokenize(string text)
        {
            if (text.Length > MaxLength) throw new FormulaSyntaxException("The formula is longer than " + MaxLength + " characters.", 0);
            var tokens = new List<Token>();
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n' || c == '\f' || c == '\v' || c == ' ') { i++; continue; }

                if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
                {
                    while (i < text.Length && text[i] != '\n') i++;
                    continue;
                }

                int start = i;
                if (c == '"' || c == '\'')
                {
                    var sb = new StringBuilder();
                    i++;
                    while (true)
                    {
                        if (i >= text.Length) throw new FormulaSyntaxException("The string has no closing " + c + ".", start);
                        if (text[i] == c)
                        {
                            if (i + 1 < text.Length && text[i + 1] == c) { sb.Append(c); i += 2; continue; }
                            i++;
                            break;
                        }
                        sb.Append(text[i++]);
                    }
                    tokens.Add(new Token(TokenKind.String, sb.ToString(), start));
                    continue;
                }

                if (c == '{')
                {
                    int end = text.IndexOf('}', i);
                    if (end < 0) throw new FormulaSyntaxException("The reference has no closing '}'.", start);
                    string inner = text.Substring(i + 1, end - i - 1).Trim();
                    i = end + 1;
                    if (inner.Length == 0) throw new FormulaSyntaxException("Empty reference {}. Write {alias.field}, {@formula}, {?parameter} or {#runningTotal}.", start);
                    if (inner[0] == '?') tokens.Add(new Token(TokenKind.Parameter, inner.Substring(1).Trim(), start));
                    else if (inner[0] == '@') tokens.Add(new Token(TokenKind.Formula, inner.Substring(1).Trim(), start));
                    else if (inner[0] == '#') tokens.Add(new Token(TokenKind.RunningTotal, inner.Substring(1).Trim(), start));
                    else tokens.Add(new Token(TokenKind.Field, inner, start));
                    continue;
                }

                if (c == '#')
                {
                    int end = text.IndexOf('#', i + 1);
                    if (end < 0) throw new FormulaSyntaxException("The date-time literal has no closing '#'.", start);
                    tokens.Add(new Token(TokenKind.Date, text.Substring(i + 1, end - i - 1), start));
                    i = end + 1;
                    continue;
                }

                if (IsDigit(c) || (c == '.' && i + 1 < text.Length && IsDigit(text[i + 1])))
                {
                    bool dot = false;
                    while (i < text.Length && (IsDigit(text[i]) || (text[i] == '.' && !dot)))
                    {
                        if (text[i] == '.') dot = true;
                        i++;
                    }
                    tokens.Add(new Token(TokenKind.Number, text.Substring(start, i - start), start));
                    continue;
                }

                if (IsIdentifierStart(c))
                {
                    while (i < text.Length && IsIdentifierPart(text[i])) i++;
                    tokens.Add(new Token(TokenKind.Identifier, text.Substring(start, i - start), start));
                    continue;
                }

                if (i + 1 < text.Length)
                {
                    string two = text.Substring(i, 2);
                    if (two == "<>" || two == "<=" || two == ">=")
                    {
                        tokens.Add(new Token(TokenKind.Operator, two, start));
                        i += 2;
                        continue;
                    }
                }

                switch (c)
                {
                    case '(': tokens.Add(new Token(TokenKind.LeftParen, "(", start)); break;
                    case ')': tokens.Add(new Token(TokenKind.RightParen, ")", start)); break;
                    case '[': tokens.Add(new Token(TokenKind.LeftBracket, "[", start)); break;
                    case ']': tokens.Add(new Token(TokenKind.RightBracket, "]", start)); break;
                    case ',': tokens.Add(new Token(TokenKind.Comma, ",", start)); break;
                    case ':': tokens.Add(new Token(TokenKind.Colon, ":", start)); break;
                    case ';': tokens.Add(new Token(TokenKind.Semicolon, ";", start)); break;
                    case '=':
                    case '<':
                    case '>':
                    case '+':
                    case '-':
                    case '*':
                    case '/':
                    case '\\':
                    case '^':
                    case '%':
                    case '&':
                        tokens.Add(new Token(TokenKind.Operator, c.ToString(), start));
                        break;
                    default:
                        throw new FormulaSyntaxException("Unexpected character '" + c + "'.", start);
                }
                i++;
            }
            tokens.Add(new Token(TokenKind.End, "", text.Length));
            return tokens;
        }

        private static bool IsDigit(char c) => c >= '0' && c <= '9';

        // AD30: explicit character sets, no Unicode category tables.
        private static bool IsIdentifierStart(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '_';

        private static bool IsIdentifierPart(char c) => IsIdentifierStart(c) || IsDigit(c);
    }
}
