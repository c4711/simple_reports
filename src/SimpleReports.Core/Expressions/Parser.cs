using System;
using System.Collections.Generic;
using System.Globalization;
using SimpleReports.Data;

namespace SimpleReports.Expressions
{
    /// <summary>
    /// Recursive-descent parser for the Crystal-syntax subset (spec §4, architecture §5.1). Precedence, loosest first:
    /// <c>;</c> sequence · <c>if</c>/<c>select</c> · <c>or</c> · <c>and</c> · <c>not</c> · comparison
    /// (<c>= &lt;&gt; &lt; &lt;= &gt; &gt;= like startswith in</c>) · <c>&amp;</c> · <c>+ -</c> · <c>mod</c> · <c>\</c> ·
    /// <c>* / %</c> · unary <c>- +</c> · <c>^</c> (K8: -2 ^ 2 = -4; 1 + 2 * 3 ^ 2 = 19).
    /// </summary>
    internal sealed class Parser
    {
        /// <summary>Deepest syntax tree accepted (T-SEC-02: no stack overflow on deep nesting).</summary>
        public const int MaxDepth = 200;

        /// <summary>Deepest parser recursion (parentheses, unary operators, nested if/select).</summary>
        private const int MaxNesting = 100;

        private readonly List<Token> _tokens;
        private int _index;
        private int _nesting;

        private Parser(List<Token> tokens) { _tokens = tokens; }

        public static Node Parse(string text)
        {
            var parser = new Parser(Lexer.Tokenize(text));
            return parser.Formula();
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
            if (Current.Kind != kind) throw new FormulaSyntaxException("Expected " + what + " but found " + Current + ".", Current.Position);
            _index++;
        }

        private static T Limit<T>(T node) where T : Node
        {
            if (node.Depth > MaxDepth) throw new FormulaSyntaxException("The formula is nested too deeply (more than " + MaxDepth + " levels).", node.Position);
            return node;
        }

        private void Enter()
        {
            if (++_nesting > MaxNesting) throw new FormulaSyntaxException("The formula is nested too deeply (more than " + MaxNesting + " levels).", Current.Position);
        }

        private void Leave() => _nesting--;

        // ------------------------------------------------------------------ statements

        private Node Formula()
        {
            var statements = new List<Node>();
            while (Current.Kind == TokenKind.Semicolon) _index++;
            while (Current.Kind != TokenKind.End)
            {
                statements.Add(Expression());
                if (Current.Kind == TokenKind.End) break;
                if (Current.Kind != TokenKind.Semicolon)
                    throw new FormulaSyntaxException(StartsValue(Current.Kind)
                        ? "Unexpected " + Current + ": an operator or ';' is missing before it."
                        : "Unexpected " + Current + ".", Current.Position);
                while (Current.Kind == TokenKind.Semicolon) _index++;
            }
            if (statements.Count == 0) return new EmptyNode();
            return statements.Count == 1 ? statements[0] : Limit(new SequenceNode(statements));
        }

        private static bool StartsValue(TokenKind kind) =>
            kind == TokenKind.Number || kind == TokenKind.String || kind == TokenKind.Date || kind == TokenKind.Field || kind == TokenKind.Parameter
            || kind == TokenKind.Formula || kind == TokenKind.RunningTotal || kind == TokenKind.Identifier || kind == TokenKind.LeftParen || kind == TokenKind.LeftBracket;

        private Node Expression()
        {
            Enter();
            try
            {
                if (Current.Is("if")) return If();
                if (Current.Is("select")) return Select();
                return Or();
            }
            finally
            {
                Leave();
            }
        }

        private Node If()
        {
            int position = Next().Position;
            Node condition = Expression();
            if (!AcceptKeyword("then")) throw new FormulaSyntaxException("Expected 'then' but found " + Current + ".", Current.Position);
            Node then = Expression();
            Node? otherwise = AcceptKeyword("else") ? Expression() : null;
            return Limit(new IfNode(condition, then, otherwise, position));
        }

        private Node Select()
        {
            int position = Next().Position;
            Node selector = Expression();
            var cases = new List<SelectCase>();
            Node? otherwise = null;
            while (true)
            {
                if (AcceptKeyword("case"))
                {
                    var labels = new List<Node> { RangeOrValue() };
                    while (Current.Kind == TokenKind.Comma)
                    {
                        _index++;
                        labels.Add(RangeOrValue());
                    }
                    Expect(TokenKind.Colon, "':' after the case values");
                    cases.Add(new SelectCase(labels, Expression()));
                    continue;
                }
                if (AcceptKeyword("default"))
                {
                    Expect(TokenKind.Colon, "':' after default");
                    otherwise = Expression();
                }
                break;
            }
            if (cases.Count == 0) throw new FormulaSyntaxException("Select needs at least one Case.", position);
            return Limit(new SelectNode(selector, cases, otherwise, position));
        }

        // ------------------------------------------------------------------ boolean operators

        private Node Or()
        {
            Node left = And();
            while (Current.Is("or"))
            {
                int position = Next().Position;
                left = Limit(new BinaryNode("or", left, And(), position));
            }
            return left;
        }

        private Node And()
        {
            Node left = Conjunct();
            while (Current.Is("and"))
            {
                int position = Next().Position;
                left = Limit(new BinaryNode("and", left, Conjunct(), position));
            }
            return left;
        }

        private Node Conjunct()
        {
            int start = Current.Position;
            Node node = Not();
            node.Span = (start, Current.Position);
            return node;
        }

        private Node Not()
        {
            if (!Current.Is("not")) return Comparison();
            Enter();
            try
            {
                int position = Next().Position;
                return Limit(new UnaryNode("not", Not(), position));
            }
            finally
            {
                Leave();
            }
        }

        private Node Comparison()
        {
            Node left = Concatenation();
            Token t = Current;
            if (t.Kind == TokenKind.Operator && (t.Text == "=" || t.Text == "<>" || t.Text == "<" || t.Text == "<=" || t.Text == ">" || t.Text == ">="))
            {
                _index++;
                return Limit(new BinaryNode(t.Text, left, Concatenation(), t.Position));
            }
            if (t.Is("startswith") || t.Is("like"))
            {
                _index++;
                return Limit(new BinaryNode(t.Text.ToLowerInvariant(), left, Concatenation(), t.Position));
            }
            if (t.Is("in"))
            {
                _index++;
                Node target = Current.Kind == TokenKind.LeftBracket ? Array() : RangeOrValue();
                return Limit(new InNode(left, target, t.Position));
            }
            return left;
        }

        /// <summary>A value, or a range <c>a to b</c> (also <c>_to</c>, <c>to_</c>, <c>_to_</c>).</summary>
        private Node RangeOrValue()
        {
            Node lower = Concatenation();
            Token t = Current;
            bool lowerOpen = t.Is("_to") || t.Is("_to_");
            bool upperOpen = t.Is("to_") || t.Is("_to_");
            if (!(t.Is("to") || lowerOpen || upperOpen)) return lower;
            _index++;
            Node upper = Concatenation();
            return Limit(new RangeNode(lower, upper, !lowerOpen, !upperOpen, t.Position));
        }

        private Node Array()
        {
            int position = Current.Position;
            Expect(TokenKind.LeftBracket, "'['");
            var items = new List<Node>();
            if (Current.Kind != TokenKind.RightBracket)
            {
                items.Add(RangeOrValue());
                while (Current.Kind == TokenKind.Comma)
                {
                    _index++;
                    items.Add(RangeOrValue());
                }
            }
            Expect(TokenKind.RightBracket, "']'");
            return Limit(new ArrayNode(items, position));
        }

        // ------------------------------------------------------------------ arithmetic

        private Node Concatenation()
        {
            Node left = Additive();
            while (Current.IsOp("&"))
            {
                int position = Next().Position;
                left = Limit(new BinaryNode("&", left, Additive(), position));
            }
            return left;
        }

        private Node Additive()
        {
            Node left = Modulo();
            while (Current.IsOp("+") || Current.IsOp("-"))
            {
                Token op = Next();
                left = Limit(new BinaryNode(op.Text, left, Modulo(), op.Position));
            }
            return left;
        }

        private Node Modulo()
        {
            Node left = IntegerDivision();
            while (Current.Is("mod"))
            {
                int position = Next().Position;
                left = Limit(new BinaryNode("mod", left, IntegerDivision(), position));
            }
            return left;
        }

        private Node IntegerDivision()
        {
            Node left = Multiplicative();
            while (Current.IsOp("\\"))
            {
                int position = Next().Position;
                left = Limit(new BinaryNode("\\", left, Multiplicative(), position));
            }
            return left;
        }

        private Node Multiplicative()
        {
            Node left = Unary();
            while (Current.IsOp("*") || Current.IsOp("/") || Current.IsOp("%"))
            {
                Token op = Next();
                left = Limit(new BinaryNode(op.Text, left, Unary(), op.Position));
            }
            return left;
        }

        private Node Unary()
        {
            if (!Current.IsOp("-") && !Current.IsOp("+")) return Power();
            Enter();
            try
            {
                Token op = Next();
                Node operand = Unary();
                return op.Text == "+" ? operand : Limit(new UnaryNode("-", operand, op.Position));
            }
            finally
            {
                Leave();
            }
        }

        private Node Power()
        {
            Node left = Primary();
            while (Current.IsOp("^"))
            {
                int position = Next().Position;
                left = Limit(new BinaryNode("^", left, PowerOperand(), position));
            }
            return left;
        }

        private Node PowerOperand()
        {
            if (!Current.IsOp("-") && !Current.IsOp("+")) return Primary();
            Enter();
            try
            {
                Token op = Next();
                Node operand = PowerOperand();
                return op.Text == "+" ? operand : Limit(new UnaryNode("-", operand, op.Position));
            }
            finally
            {
                Leave();
            }
        }

        // ------------------------------------------------------------------ primary

        private Node Primary()
        {
            Token t = Current;
            switch (t.Kind)
            {
                case TokenKind.Number:
                    _index++;
                    if (!double.TryParse(t.Text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double number))
                        throw new FormulaSyntaxException("Invalid number '" + t.Text + "'.", t.Position);
                    return new LiteralNode(Value.FromNumber(number), t.Position);
                case TokenKind.String:
                    _index++;
                    return new LiteralNode(Value.FromString(t.Text), t.Position);
                case TokenKind.Date:
                    _index++;
                    return new LiteralNode(ParseDateLiteral(t), t.Position);
                case TokenKind.Field:
                    {
                        _index++;
                        int dot = t.Text.IndexOf('.');
                        if (dot <= 0 || dot == t.Text.Length - 1)
                            throw new FormulaSyntaxException("A field is written {alias.field}, e.g. {inv.Amount}.", t.Position);
                        return new FieldNode(new FieldRef(t.Text.Substring(0, dot).Trim(), t.Text.Substring(dot + 1).Trim()), t.Position);
                    }
                case TokenKind.Parameter:
                    _index++;
                    return new ParameterNode(t.Text, t.Position);
                case TokenKind.Formula:
                    _index++;
                    return new FormulaRefNode(t.Text, t.Position);
                case TokenKind.RunningTotal:
                    _index++;
                    return new RunningTotalNode(t.Text, t.Position);
                case TokenKind.LeftParen:
                    {
                        _index++;
                        Node inner = Expression();
                        Expect(TokenKind.RightParen, "')'");
                        return inner;
                    }
                case TokenKind.LeftBracket:
                    return Array();
                case TokenKind.Identifier:
                    if (t.Is("if") || t.Is("select")) return Expression();
                    _index++;
                    return Identifier(t);
                default:
                    throw new FormulaSyntaxException(t.Kind == TokenKind.End ? "Unexpected end of formula." : "Unexpected " + t + ".", t.Position);
            }
        }

        private static readonly string[] Reserved =
        {
            "and", "or", "not", "then", "else", "case", "default", "to", "_to", "to_", "_to_", "in", "like", "startswith", "mod",
        };

        private Node Identifier(Token t)
        {
            if (t.Is("true")) return new LiteralNode(Value.FromBoolean(true), t.Position);
            if (t.Is("false")) return new LiteralNode(Value.FromBoolean(false), t.Position);

            if (FunctionLibrary.TrySpecialField(t.Text, out SpecialField special))
            {
                if (Current.Kind == TokenKind.LeftParen && Current.Position == t.Position + t.Text.Length && _tokens[_index + 1].Kind == TokenKind.RightParen)
                    _index += 2; // CurrentDate() is accepted as well
                return new SpecialNode(special, t.Position);
            }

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
                Expect(TokenKind.RightParen, "')' or ',' in the call of " + t.Text);
                return Limit(new CallNode(t.Text, args, t.Position));
            }

            foreach (string word in Reserved)
                if (t.Is(word)) throw new FormulaSyntaxException("Unexpected '" + t.Text + "': a value is missing before it.", t.Position);
            string? suggestion = FunctionLibrary.Suggest(t.Text);
            throw new FormulaSyntaxException("Unknown name '" + t.Text + "'." + (suggestion == null ? "" : " Did you mean " + suggestion + "?")
                + " Fields are written {alias.field}, formulas {@name}, parameters {?name}.", t.Position);
        }

        /// <summary>
        /// A date-time literal (WP3 probe: <c>#2026-01-31#</c> is a DateTime at midnight). Accepted: ISO dates with an
        /// optional time and the invariant culture's formats (<c>#1/31/2026#</c>, <c>#Jan 31, 2026#</c>); not <c>#31.01.2026#</c>.
        /// </summary>
        private static Value ParseDateLiteral(Token t)
        {
            string text = t.Text.Trim();
            string[] iso = { "yyyy-MM-dd", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-ddTHH:mm:ss", "yyyy/MM/dd", "yyyy/MM/dd HH:mm:ss" };
            if (DateTime.TryParseExact(text, iso, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime value)
                || DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.NoCurrentDateDefault, out value))
                return Value.FromDateTime(value);
            throw new FormulaSyntaxException("The date-time literal #" + t.Text + "# cannot be read. Write #yyyy-MM-dd# or #yyyy-MM-dd HH:mm:ss#.", t.Position);
        }
    }
}
