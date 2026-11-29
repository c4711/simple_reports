using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SimpleReports.CrystalBridge
{
    public enum TokenKind
    {
        Comment,
        String,

        /// <summary>A reference in braces: a field, formula, parameter or running total.</summary>
        Reference,
        DateLiteral,
        Word,
        Number,
        Symbol,
    }

    public sealed class Token
    {
        public Token(TokenKind kind, string text, int position)
        {
            Kind = kind;
            Text = text;
            Position = position;
        }

        public TokenKind Kind { get; }
        public string Text { get; }
        public int Position { get; }
    }

    /// <summary>
    /// The little the converter does with Crystal formula text. Formulas pass through unchanged (spec §8.2); only Crystal's
    /// color and font style constants in conditional formulas and the "daily" argument of date groups are rewritten.
    /// </summary>
    public static class FormulaText
    {
        private static readonly Dictionary<string, string> Colors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["crBlack"] = "#000000", ["crMaroon"] = "#800000", ["crGreen"] = "#008000", ["crOlive"] = "#808000",
            ["crNavy"] = "#000080", ["crPurple"] = "#800080", ["crTeal"] = "#008080", ["crGray"] = "#808080",
            ["crSilver"] = "#C0C0C0", ["crRed"] = "#FF0000", ["crLime"] = "#00FF00", ["crYellow"] = "#FFFF00",
            ["crBlue"] = "#0000FF", ["crFuchsia"] = "#FF00FF", ["crAqua"] = "#00FFFF", ["crWhite"] = "#FFFFFF",
            ["crNoColor"] = "", ["DefaultAttribute"] = "",   // an empty color keeps the design color
        };

        private static readonly HashSet<string> SummaryFunctions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Sum", "Count", "Average", "Minimum", "Maximum", "GroupName",
        };

        public static IEnumerable<Token> Tokens(string text)
        {
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                if (char.IsWhiteSpace(c))
                {
                    i++;
                    continue;
                }
                int start = i;
                TokenKind kind;
                if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
                {
                    kind = TokenKind.Comment;
                    while (i < text.Length && text[i] != '\n' && text[i] != '\r') i++;
                }
                else if (c == '"' || c == '\'')
                {
                    kind = TokenKind.String;
                    i = ClosingQuote(text, i);
                }
                else if (c == '{')
                {
                    kind = TokenKind.Reference;
                    int end = text.IndexOf('}', i);
                    i = end < 0 ? text.Length : end + 1;
                }
                else if (c == '#')
                {
                    kind = TokenKind.DateLiteral;
                    int end = text.IndexOf('#', i + 1);
                    i = end < 0 ? text.Length : end + 1;
                }
                else if (char.IsLetter(c) || c == '_')
                {
                    kind = TokenKind.Word;
                    while (i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '_')) i++;
                }
                else if (char.IsDigit(c))
                {
                    kind = TokenKind.Number;
                    while (i < text.Length && (char.IsDigit(text[i]) || text[i] == '.')) i++;
                }
                else
                {
                    kind = TokenKind.Symbol;
                    i++;
                }
                yield return new Token(kind, text.Substring(start, i - start), start);
            }
        }

        private static int ClosingQuote(string text, int open)
        {
            int i = open + 1;
            while (i < text.Length)
            {
                if (text[i] == text[open])
                {
                    if (i + 1 < text.Length && text[i + 1] == text[open]) i++;   // a doubled quote
                    else return i + 1;
                }
                i++;
            }
            return text.Length;
        }

        /// <summary>Empty or only comments: Crystal treats such a conditional formula as absent (WP8).</summary>
        public static bool IsBlank(string? text) => text == null || Tokens(text).All(t => t.Kind == TokenKind.Comment);

        /// <summary>References outside comments and strings, without braces: alias.field, @formula, ?parameter, #total.</summary>
        public static IEnumerable<string> References(string text) =>
            Tokens(text).Where(t => t.Kind == TokenKind.Reference).Select(t => t.Text.Trim('{', '}').Trim());

        /// <summary>A conditional color: Crystal's constants become "#RRGGBB" strings.</summary>
        public static string ColorFormula(string text) =>
            ReplaceWords(text, w => Colors.TryGetValue(w, out string? color) ? "\"" + color + "\"" : null);

        /// <summary>A conditional font style as a boolean formula for bold or italic.</summary>
        public static string StyleFormula(string text, bool bold) => ReplaceWords(text, w =>
        {
            switch (w.ToLowerInvariant())
            {
                case "crregular": return "False";
                case "crbold": return bold ? "True" : "False";
                case "critalic": return bold ? "False" : "True";
                case "crbolditalic": return "True";
                default: return null;
            }
        });

        public static bool UsesItalic(string text) =>
            Tokens(text).Any(t => t.Kind == TokenKind.Word && (Same(t.Text, "crItalic") || Same(t.Text, "crBoldItalic")));

        private static string ReplaceWords(string text, Func<string, string?> replacement)
        {
            var result = new StringBuilder();
            int done = 0;
            foreach (Token t in Tokens(text).Where(t => t.Kind == TokenKind.Word))
            {
                string? with = replacement(t.Text);
                if (with == null) continue;
                result.Append(text, done, t.Position - done).Append(with);
                done = t.Position + t.Text.Length;
            }
            return result.Append(text, done, text.Length - done).ToString();
        }

        /// <summary>
        /// Summaries and GroupName over a date group carry its condition as their last argument: Sum({a.x}, {a.d}, "daily").
        /// "daily" on a Date field is the same as any change, so the argument is dropped; other conditions stay.
        /// </summary>
        public static string DropDaily(string text)
        {
            List<Token> tokens = Tokens(text).Where(t => t.Kind != TokenKind.Comment).ToList();
            var cuts = new List<KeyValuePair<int, int>>();
            for (int i = 2; i + 1 < tokens.Count; i++)
            {
                if (tokens[i].Kind != TokenKind.String || !Same(tokens[i].Text.Trim('"', '\''), "daily")) continue;
                if (tokens[i - 1].Text != "," || tokens[i + 1].Text != ")" || !InSummary(tokens, i)) continue;
                int start = tokens[i - 1].Position;
                cuts.Add(new KeyValuePair<int, int>(start, tokens[i].Position + tokens[i].Text.Length - start));
            }
            for (int i = cuts.Count - 1; i >= 0; i--) text = text.Remove(cuts[i].Key, cuts[i].Value);
            return text;
        }

        private static bool InSummary(List<Token> tokens, int index)
        {
            int depth = 0;
            for (int i = index; i > 0; i--)
            {
                if (tokens[i].Text == ")") depth++;
                else if (tokens[i].Text == "(")
                {
                    if (depth == 0) return tokens[i - 1].Kind == TokenKind.Word && SummaryFunctions.Contains(tokens[i - 1].Text);
                    depth--;
                }
            }
            return false;
        }

        /// <summary>One boolean formula from two. The line breaks end a trailing comment.</summary>
        public static string Combine(string first, string op, string second) => "(" + first.Trim() + "\n) " + op + " (" + second.Trim() + "\n)";

        /// <summary>
        /// True when the selection has the conjunct <c>{field} = {?parameter}</c> (in either order): then the subreport link
        /// filters by that field. A selection with "or", "not" or "if" is not analysed.
        /// </summary>
        public static bool HasLinkConjunct(string selection, string field, string parameter)
        {
            List<Token> tokens = Tokens(selection).Where(t => t.Kind != TokenKind.Comment).ToList();
            if (tokens.Any(t => t.Kind == TokenKind.Word && (Same(t.Text, "or") || Same(t.Text, "not") || Same(t.Text, "if")))) return false;
            for (int i = 0; i + 2 < tokens.Count; i++)
            {
                if (tokens[i + 1].Text != "=" || tokens[i].Kind != TokenKind.Reference || tokens[i + 2].Kind != TokenKind.Reference) continue;
                if (i > 0 && !Same(tokens[i - 1].Text, "and") && tokens[i - 1].Text != "(") continue;
                if (i + 3 < tokens.Count && !Same(tokens[i + 3].Text, "and") && tokens[i + 3].Text != ")") continue;
                string a = tokens[i].Text, b = tokens[i + 2].Text;
                if ((Same(a, field) && Same(b, parameter)) || (Same(b, field) && Same(a, parameter))) return true;
            }
            return false;
        }

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }
}
