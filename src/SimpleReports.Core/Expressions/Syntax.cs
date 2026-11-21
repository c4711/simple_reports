using System;
using System.Collections.Generic;
using System.Globalization;
using SimpleReports.Data;
using SimpleReports.Diagnostics;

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

        /// <summary>For Field/Parameter/Formula: the name inside the braces; for String: the unquoted text.</summary>
        public string Text { get; }

        public int Position { get; }

        public bool Is(string keyword) => Kind == TokenKind.Identifier && string.Equals(Text, keyword, StringComparison.OrdinalIgnoreCase);

        public bool IsOp(string op) => Kind == TokenKind.Operator && Text == op;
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

    /// <summary>Hand-written lexer for the Crystal-syntax subset (architecture §5.1).</summary>
    internal static class Lexer
    {
        public static List<Token> Tokenize(string text)
        {
            var tokens = new List<Token>();
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                if (char.IsWhiteSpace(c)) { i++; continue; }

                if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
                {
                    while (i < text.Length && text[i] != '\n') i++;
                    continue;
                }

                int start = i;
                if (c == '"' || c == '\'')
                {
                    var sb = new System.Text.StringBuilder();
                    i++;
                    while (true)
                    {
                        if (i >= text.Length) throw new FormulaSyntaxException("Unterminated string.", start);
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
                    if (end < 0) throw new FormulaSyntaxException("Missing '}'.", start);
                    string inner = text.Substring(i + 1, end - i - 1).Trim();
                    i = end + 1;
                    if (inner.StartsWith("?", StringComparison.Ordinal)) tokens.Add(new Token(TokenKind.Parameter, inner.Substring(1), start));
                    else if (inner.StartsWith("@", StringComparison.Ordinal)) tokens.Add(new Token(TokenKind.Formula, inner.Substring(1), start));
                    else if (inner.StartsWith("#", StringComparison.Ordinal)) tokens.Add(new Token(TokenKind.RunningTotal, inner.Substring(1), start));
                    else tokens.Add(new Token(TokenKind.Field, inner, start));
                    continue;
                }

                if (c == '#')
                {
                    int end = text.IndexOf('#', i + 1);
                    if (end < 0) throw new FormulaSyntaxException("Missing closing '#' of a date literal.", start);
                    tokens.Add(new Token(TokenKind.Date, text.Substring(i + 1, end - i - 1), start));
                    i = end + 1;
                    continue;
                }

                if (c >= '0' && c <= '9' || (c == '.' && i + 1 < text.Length && text[i + 1] >= '0' && text[i + 1] <= '9'))
                {
                    while (i < text.Length && ((text[i] >= '0' && text[i] <= '9') || text[i] == '.')) i++;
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
                    case '=':
                    case '<':
                    case '>':
                    case '+':
                    case '-':
                    case '*':
                    case '/':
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

        // AD30: explicit character sets, no Unicode category tables.
        private static bool IsIdentifierStart(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '_';

        private static bool IsIdentifierPart(char c) => IsIdentifierStart(c) || (c >= '0' && c <= '9');
    }

    // ---------------------------------------------------------------------- syntax tree

    internal abstract class Node
    {
        protected Node(int position) { Position = position; }

        public int Position { get; }
    }

    internal sealed class LiteralNode : Node
    {
        public LiteralNode(Value value, int position) : base(position) { Value = value; }

        public Value Value { get; }
    }

    internal sealed class FieldNode : Node
    {
        public FieldNode(FieldRef field, int position) : base(position) { Field = field; }

        public FieldRef Field { get; }
    }

    internal sealed class ParameterNode : Node
    {
        public ParameterNode(string name, int position) : base(position) { Name = name; }

        public string Name { get; }
    }

    internal enum SpecialField
    {
        PrintDate,
        PrintTime,
        PageNumber,
        TotalPageCount,
        PageNofM,
        RecordNumber,
        CurrentDate,
        OnFirstRecord,
        OnLastRecord,
    }

    internal sealed class FormulaRefNode : Node
    {
        public FormulaRefNode(string name, int position) : base(position) { Name = name; }

        public string Name { get; }
    }

    internal sealed class RunningTotalNode : Node
    {
        public RunningTotalNode(string name, int position) : base(position) { Name = name; }

        public string Name { get; }
    }

    /// <summary>A formula with no expression (empty, or only comments): its value is null.</summary>
    internal sealed class EmptyNode : Node
    {
        public EmptyNode() : base(0) { }
    }

    internal sealed class SpecialNode : Node
    {
        public SpecialNode(SpecialField field, int position) : base(position) { Field = field; }

        public SpecialField Field { get; }
    }

    internal sealed class UnaryNode : Node
    {
        public UnaryNode(string op, Node operand, int position) : base(position)
        {
            Op = op;
            Operand = operand;
        }

        public string Op { get; }
        public Node Operand { get; }
    }

    internal sealed class BinaryNode : Node
    {
        public BinaryNode(string op, Node left, Node right, int position) : base(position)
        {
            Op = op;
            Left = left;
            Right = right;
        }

        /// <summary>Lower-case operator: = &lt;&gt; &lt; &lt;= &gt; &gt;= + - * / &amp; and or startswith.</summary>
        public string Op { get; }

        public Node Left { get; }
        public Node Right { get; }
    }

    internal sealed class InNode : Node
    {
        public InNode(Node operand, IReadOnlyList<Node> items, int position) : base(position)
        {
            Operand = operand;
            Items = items;
        }

        public Node Operand { get; }
        public IReadOnlyList<Node> Items { get; }
    }

    internal sealed class CallNode : Node
    {
        public CallNode(string name, IReadOnlyList<Node> arguments, int position) : base(position)
        {
            Name = name;
            Arguments = arguments;
        }

        public string Name { get; }
        public IReadOnlyList<Node> Arguments { get; }
    }

    internal sealed class IfNode : Node
    {
        public IfNode(Node condition, Node then, Node? otherwise, int position) : base(position)
        {
            Condition = condition;
            Then = then;
            Otherwise = otherwise;
        }

        public Node Condition { get; }
        public Node Then { get; }
        public Node? Otherwise { get; }
    }

    /// <summary>Recursive-descent parser. Precedence: or, and, not, comparison, &amp;, + -, * /, unary.</summary>
    internal sealed class Parser
    {
        private readonly List<Token> _tokens;
        private int _index;

        private Parser(List<Token> tokens) { _tokens = tokens; }

        public static Node Parse(string text)
        {
            var parser = new Parser(Lexer.Tokenize(text));
            if (parser.Current.Kind == TokenKind.End) return new EmptyNode();
            Node node = parser.Expression();
            if (parser.Current.Kind != TokenKind.End)
                throw new FormulaSyntaxException("Unexpected '" + parser.Current.Text + "'.", parser.Current.Position);
            return node;
        }

        private Token Current => _tokens[_index];

        private Token Next() => _tokens[_index++];

        private bool AcceptKeyword(string keyword)
        {
            if (!Current.Is(keyword)) return false;
            _index++;
            return true;
        }

        private void Expect(TokenKind kind, string what)
        {
            if (Current.Kind != kind) throw new FormulaSyntaxException("Expected " + what + ".", Current.Position);
            _index++;
        }

        private Node Expression()
        {
            if (Current.Is("if"))
            {
                int position = Next().Position;
                Node condition = Expression();
                if (!AcceptKeyword("then")) throw new FormulaSyntaxException("Expected 'then'.", Current.Position);
                Node then = Expression();
                Node? otherwise = AcceptKeyword("else") ? Expression() : null;
                return new IfNode(condition, then, otherwise, position);
            }
            return Or();
        }

        private Node Or()
        {
            Node left = And();
            while (Current.Is("or"))
            {
                int position = Next().Position;
                left = new BinaryNode("or", left, And(), position);
            }
            return left;
        }

        private Node And()
        {
            Node left = Not();
            while (Current.Is("and"))
            {
                int position = Next().Position;
                left = new BinaryNode("and", left, Not(), position);
            }
            return left;
        }

        private Node Not()
        {
            if (Current.Is("not"))
            {
                int position = Next().Position;
                return new UnaryNode("not", Not(), position);
            }
            return Comparison();
        }

        private Node Comparison()
        {
            Node left = Concatenation();
            Token t = Current;
            if (t.Kind == TokenKind.Operator && (t.Text == "=" || t.Text == "<>" || t.Text == "<" || t.Text == "<=" || t.Text == ">" || t.Text == ">="))
            {
                _index++;
                return new BinaryNode(t.Text, left, Concatenation(), t.Position);
            }
            if (t.Is("startswith"))
            {
                _index++;
                return new BinaryNode("startswith", left, Concatenation(), t.Position);
            }
            if (t.Is("in"))
            {
                _index++;
                Expect(TokenKind.LeftBracket, "'['");
                var items = new List<Node>();
                if (Current.Kind != TokenKind.RightBracket)
                {
                    items.Add(Concatenation());
                    while (Current.Kind == TokenKind.Comma)
                    {
                        _index++;
                        items.Add(Concatenation());
                    }
                }
                Expect(TokenKind.RightBracket, "']'");
                return new InNode(left, items, t.Position);
            }
            return left;
        }

        private Node Concatenation()
        {
            Node left = Additive();
            while (Current.IsOp("&"))
            {
                int position = Next().Position;
                left = new BinaryNode("&", left, Additive(), position);
            }
            return left;
        }

        private Node Additive()
        {
            Node left = Multiplicative();
            while (Current.IsOp("+") || Current.IsOp("-"))
            {
                Token op = Next();
                left = new BinaryNode(op.Text, left, Multiplicative(), op.Position);
            }
            return left;
        }

        private Node Multiplicative()
        {
            Node left = Unary();
            while (Current.IsOp("*") || Current.IsOp("/"))
            {
                Token op = Next();
                left = new BinaryNode(op.Text, left, Unary(), op.Position);
            }
            return left;
        }

        private Node Unary()
        {
            if (Current.IsOp("-"))
            {
                int position = Next().Position;
                return new UnaryNode("-", Unary(), position);
            }
            if (Current.IsOp("+"))
            {
                _index++;
                return Unary();
            }
            return Primary();
        }

        private Node Primary()
        {
            Token t = Next();
            switch (t.Kind)
            {
                case TokenKind.Number:
                    if (!double.TryParse(t.Text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double number))
                        throw new FormulaSyntaxException("Invalid number '" + t.Text + "'.", t.Position);
                    return new LiteralNode(Value.FromNumber(number), t.Position);
                case TokenKind.String:
                    return new LiteralNode(Value.FromString(t.Text), t.Position);
                case TokenKind.Date:
                    return new LiteralNode(ParseDateLiteral(t), t.Position);
                case TokenKind.Field:
                    {
                        int dot = t.Text.IndexOf('.');
                        if (dot <= 0 || dot == t.Text.Length - 1)
                            throw new FormulaSyntaxException("A field is written {alias.field}.", t.Position);
                        return new FieldNode(new FieldRef(t.Text.Substring(0, dot), t.Text.Substring(dot + 1)), t.Position);
                    }
                case TokenKind.Parameter:
                    return new ParameterNode(t.Text, t.Position);
                case TokenKind.Formula:
                    return new FormulaRefNode(t.Text, t.Position);
                case TokenKind.RunningTotal:
                    return new RunningTotalNode(t.Text, t.Position);
                case TokenKind.LeftParen:
                    {
                        Node inner = Expression();
                        Expect(TokenKind.RightParen, "')'");
                        return inner;
                    }
                case TokenKind.Identifier:
                    return Identifier(t);
                default:
                    throw new FormulaSyntaxException(t.Kind == TokenKind.End ? "Unexpected end of formula." : "Unexpected '" + t.Text + "'.", t.Position);
            }
        }

        private Node Identifier(Token t)
        {
            if (t.Is("true")) return new LiteralNode(Value.FromBoolean(true), t.Position);
            if (t.Is("false")) return new LiteralNode(Value.FromBoolean(false), t.Position);

            foreach (SpecialField special in (SpecialField[])Enum.GetValues(typeof(SpecialField)))
                if (t.Is(special.ToString())) return new SpecialNode(special, t.Position);
            if (t.Is("Today")) return new SpecialNode(SpecialField.CurrentDate, t.Position);

            if (Current.Kind == TokenKind.LeftParen)
            {
                _index++;
                var args = new List<Node>();
                if (Current.Kind != TokenKind.RightParen)
                {
                    args.Add(Expression());
                    while (Current.Kind == TokenKind.Comma)
                    {
                        _index++;
                        args.Add(Expression());
                    }
                }
                Expect(TokenKind.RightParen, "')'");
                return new CallNode(t.Text, args, t.Position);
            }

            throw new FormulaSyntaxException("Unknown name '" + t.Text + "'.", t.Position);
        }

        private static Value ParseDateLiteral(Token t)
        {
            string[] formats = { "yyyy-MM-dd", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-ddTHH:mm:ss", "yyyy/MM/dd", "yyyy/MM/dd HH:mm:ss" };
            if (!DateTime.TryParseExact(t.Text.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime value))
                throw new FormulaSyntaxException("Date literals are written #yyyy-MM-dd# or #yyyy-MM-dd HH:mm:ss#.", t.Position);
            return value.TimeOfDay == TimeSpan.Zero && t.Text.Trim().Length <= 10 ? Value.FromDate(value) : Value.FromDateTime(value);
        }
    }

    internal static class FormulaErrors
    {
        public static Diagnostic Syntax(FormulaSyntaxException ex, SourceLocation location) =>
            new Diagnostic("SR2001", DiagnosticSeverity.Error, ex.Message, location.Offset(ex.Position));
    }
}
