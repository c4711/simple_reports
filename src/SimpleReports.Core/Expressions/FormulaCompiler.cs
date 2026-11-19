using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SimpleReports.Data;
using SimpleReports.Diagnostics;
using SimpleReports.Formatting;

namespace SimpleReports.Expressions
{
    /// <summary>Per-record evaluation state (architecture §8.1).</summary>
    internal sealed class EvalContext
    {
        public Value[] Row = Array.Empty<Value>();
        public int RecordNumber;
        public int PageNumber;
        public int TotalPageCount;
        public DateTime Now;
    }

    internal delegate Value Evaluator(EvalContext context);

    internal sealed class FormulaRuntimeException : Exception
    {
        public FormulaRuntimeException(string message) : base(message) { }
    }

    /// <summary>Crystal's semantics where the spike needs them (Q26, K8): comparison, null propagation, arithmetic.</summary>
    internal sealed class CrystalSemantics
    {
        private readonly CompareInfo _compare;
        private readonly CompareOptions _options;

        public CrystalSemantics(CultureInfo culture, bool caseInsensitiveStrings)
        {
            _compare = culture.CompareInfo;
            _options = caseInsensitiveStrings ? CompareOptions.IgnoreCase : CompareOptions.None;
            Formatter = new ValueFormatter(culture);
        }

        public ValueFormatter Formatter { get; }

        /// <summary>Compares two non-null values; strings by culture collation with trailing blanks ignored (K8).</summary>
        public int Compare(Value a, Value b)
        {
            if (a.IsNumeric && b.IsNumeric)
            {
                if (a.Kind == ValueKind.Currency || b.Kind == ValueKind.Currency) return a.AsCurrency.CompareTo(b.AsCurrency);
                return a.AsNumber.CompareTo(b.AsNumber);
            }
            if (a.Kind == ValueKind.String && b.Kind == ValueKind.String)
                return _compare.Compare(a.AsString.TrimEnd(' '), b.AsString.TrimEnd(' '), _options);
            if (IsDateLike(a) && IsDateLike(b))
            {
                // DateTime compared with Date compares the date part (K8).
                DateTime x = a.AsDateTime, y = b.AsDateTime;
                if (a.Kind == ValueKind.Date || b.Kind == ValueKind.Date)
                {
                    x = x.Date;
                    y = y.Date;
                }
                return x.CompareTo(y);
            }
            if (a.Kind == ValueKind.Boolean && b.Kind == ValueKind.Boolean) return a.AsBoolean.CompareTo(b.AsBoolean);
            if (a.Kind == ValueKind.Time && b.Kind == ValueKind.Time) return a.AsTime.CompareTo(b.AsTime);
            throw new FormulaRuntimeException("Cannot compare " + a.Kind + " with " + b.Kind + ".");
        }

        /// <summary>Sort order: nulls first, then <see cref="Compare"/>.</summary>
        public int SortCompare(Value a, Value b)
        {
            if (a.IsNull) return b.IsNull ? 0 : -1;
            if (b.IsNull) return 1;
            return Compare(a, b);
        }

        private static bool IsDateLike(Value v) => v.Kind == ValueKind.Date || v.Kind == ValueKind.DateTime;
    }

    /// <summary>Binds a parsed formula and compiles it into a closure tree (AD4).</summary>
    internal sealed class FormulaCompiler
    {
        private readonly IReadOnlyDictionary<FieldRef, int> _columns;
        private readonly DataModel _model;
        private readonly IReadOnlyDictionary<string, Value> _parameters;
        private readonly CrystalSemantics _semantics;

        public FormulaCompiler(DataModel model, IReadOnlyDictionary<FieldRef, int> columns, IReadOnlyDictionary<string, Value> parameters, CrystalSemantics semantics)
        {
            _model = model;
            _columns = columns;
            _parameters = parameters;
            _semantics = semantics;
        }

        /// <summary>Parses a formula; reports SR2001 on syntax errors.</summary>
        public static Node? TryParse(string text, SourceLocation location, DiagnosticBag diagnostics)
        {
            try
            {
                return Parser.Parse(text);
            }
            catch (FormulaSyntaxException ex)
            {
                diagnostics.Add(FormulaErrors.Syntax(ex, location));
                return null;
            }
        }

        /// <summary>Collects the data fields a formula reads.</summary>
        public static IEnumerable<(FieldRef Field, int Position)> FieldsOf(Node node)
        {
            switch (node)
            {
                case FieldNode f:
                    yield return (f.Field, f.Position);
                    break;
                case UnaryNode u:
                    foreach (var x in FieldsOf(u.Operand)) yield return x;
                    break;
                case BinaryNode b:
                    foreach (var x in FieldsOf(b.Left)) yield return x;
                    foreach (var x in FieldsOf(b.Right)) yield return x;
                    break;
                case InNode n:
                    foreach (var x in FieldsOf(n.Operand)) yield return x;
                    foreach (Node item in n.Items)
                        foreach (var x in FieldsOf(item)) yield return x;
                    break;
                case CallNode c:
                    foreach (Node a in c.Arguments)
                        foreach (var x in FieldsOf(a)) yield return x;
                    break;
                case IfNode i:
                    foreach (var x in FieldsOf(i.Condition)) yield return x;
                    foreach (var x in FieldsOf(i.Then)) yield return x;
                    if (i.Otherwise != null)
                        foreach (var x in FieldsOf(i.Otherwise)) yield return x;
                    break;
            }
        }

        /// <summary>True if the formula needs the total page count (page-count phase, architecture §8.4).</summary>
        public static bool UsesTotalPageCount(Node node) => node switch
        {
            SpecialNode s => s.Field == SpecialField.TotalPageCount || s.Field == SpecialField.PageNofM,
            UnaryNode u => UsesTotalPageCount(u.Operand),
            BinaryNode b => UsesTotalPageCount(b.Left) || UsesTotalPageCount(b.Right),
            InNode n => UsesTotalPageCount(n.Operand) || n.Items.Any(UsesTotalPageCount),
            CallNode c => c.Arguments.Any(UsesTotalPageCount),
            IfNode i => UsesTotalPageCount(i.Condition) || UsesTotalPageCount(i.Then) || (i.Otherwise != null && UsesTotalPageCount(i.Otherwise)),
            _ => false,
        };

        /// <summary>Compiles a formula; reports binding errors (unknown fields, parameters, functions).</summary>
        public Evaluator? Compile(Node node, SourceLocation location, DiagnosticBag diagnostics)
        {
            var errors = new List<Diagnostic>();
            Evaluator result = Build(node, location, errors);
            diagnostics.AddRange(errors);
            return errors.Count == 0 ? result : null;
        }

        private Evaluator Build(Node node, SourceLocation location, List<Diagnostic> errors)
        {
            switch (node)
            {
                case LiteralNode literal:
                    {
                        Value v = literal.Value;
                        return _ => v;
                    }

                case FieldNode field:
                    {
                        if (!_columns.TryGetValue(field.Field, out int index))
                        {
                            string suggestion = Suggest(field.Field);
                            errors.Add(new Diagnostic("SR1101", DiagnosticSeverity.Error,
                                "Unknown field " + field.Field + "." + suggestion, location.Offset(field.Position)));
                            return _ => Value.Null;
                        }
                        return c => c.Row[index];
                    }

                case ParameterNode parameter:
                    {
                        if (!_parameters.TryGetValue(parameter.Name, out Value v))
                        {
                            errors.Add(new Diagnostic("SR1102", DiagnosticSeverity.Error,
                                "Unknown parameter {?" + parameter.Name + "}.", location.Offset(parameter.Position)));
                            return _ => Value.Null;
                        }
                        return _ => v;
                    }

                case SpecialNode special:
                    return BuildSpecial(special.Field);

                case UnaryNode unary:
                    {
                        Evaluator operand = Build(unary.Operand, location, errors);
                        if (unary.Op == "not")
                            return c =>
                            {
                                Value v = operand(c);
                                return v.IsNull ? v : Value.FromBoolean(!Bool(v));
                            };
                        return c =>
                        {
                            Value v = operand(c);
                            if (v.IsNull) return v;
                            if (v.Kind == ValueKind.Currency) return Value.FromCurrency(-v.AsCurrency);
                            if (v.Kind == ValueKind.Number) return Value.FromNumber(-v.AsNumber);
                            throw new FormulaRuntimeException("Unary minus needs a number.");
                        };
                    }

                case BinaryNode binary:
                    return BuildBinary(binary, Build(binary.Left, location, errors), Build(binary.Right, location, errors));

                case InNode inNode:
                    {
                        Evaluator operand = Build(inNode.Operand, location, errors);
                        Evaluator[] items = inNode.Items.Select(i => Build(i, location, errors)).ToArray();
                        CrystalSemantics sem = _semantics;
                        return c =>
                        {
                            Value v = operand(c);
                            if (v.IsNull) return v;
                            foreach (Evaluator item in items)
                            {
                                Value candidate = item(c);
                                if (!candidate.IsNull && sem.Compare(v, candidate) == 0) return Value.FromBoolean(true);
                            }
                            return Value.FromBoolean(false);
                        };
                    }

                case CallNode call:
                    return BuildCall(call, location, errors);

                case IfNode ifNode:
                    {
                        Evaluator condition = Build(ifNode.Condition, location, errors);
                        Evaluator then = Build(ifNode.Then, location, errors);
                        Evaluator? otherwise = ifNode.Otherwise == null ? null : Build(ifNode.Otherwise, location, errors);
                        return c =>
                        {
                            Value v = condition(c);
                            if (!v.IsNull && Bool(v)) return then(c);
                            return otherwise != null ? otherwise(c) : Value.Null;
                        };
                    }

                default:
                    throw new InvalidOperationException("Unknown node " + node.GetType().Name);
            }
        }

        private Evaluator BuildSpecial(SpecialField field)
        {
            switch (field)
            {
                case SpecialField.PrintDate: return c => Value.FromDate(c.Now);
                case SpecialField.PrintTime: return c => Value.FromTime(c.Now.TimeOfDay);
                case SpecialField.PageNumber: return c => Value.FromNumber(c.PageNumber);
                case SpecialField.TotalPageCount: return c => Value.FromNumber(c.TotalPageCount);
                case SpecialField.RecordNumber: return c => Value.FromNumber(c.RecordNumber);
                case SpecialField.PageNofM:
                    // Open detail (S2): Crystal's text for "Page N of M" depends on its language resources.
                    return c => Value.FromString(string.Format(CultureInfo.InvariantCulture, "Page {0} of {1}", c.PageNumber, c.TotalPageCount));
                default: throw new ArgumentOutOfRangeException(nameof(field));
            }
        }

        private Evaluator BuildBinary(BinaryNode node, Evaluator left, Evaluator right)
        {
            CrystalSemantics sem = _semantics;
            switch (node.Op)
            {
                case "and":
                    return c =>
                    {
                        Value a = left(c);
                        if (a.IsNull) return a;
                        if (!Bool(a)) return Value.FromBoolean(false);
                        return right(c);
                    };
                case "or":
                    return c =>
                    {
                        Value a = left(c);
                        if (a.IsNull) return a;
                        if (Bool(a)) return Value.FromBoolean(true);
                        return right(c);
                    };
                case "=":
                case "<>":
                case "<":
                case "<=":
                case ">":
                case ">=":
                    {
                        string op = node.Op;
                        return c =>
                        {
                            Value a = left(c);
                            if (a.IsNull) return a;
                            Value b = right(c);
                            if (b.IsNull) return b;
                            int r = sem.Compare(a, b);
                            switch (op)
                            {
                                case "=": return Value.FromBoolean(r == 0);
                                case "<>": return Value.FromBoolean(r != 0);
                                case "<": return Value.FromBoolean(r < 0);
                                case "<=": return Value.FromBoolean(r <= 0);
                                case ">": return Value.FromBoolean(r > 0);
                                default: return Value.FromBoolean(r >= 0);
                            }
                        };
                    }
                case "startswith":
                    return c =>
                    {
                        Value a = left(c);
                        if (a.IsNull) return a;
                        Value b = right(c);
                        if (b.IsNull) return b;
                        string s = a.AsString, prefix = b.AsString;
                        if (prefix.Length == 0) return Value.FromBoolean(true);
                        if (s.Length < prefix.Length) return Value.FromBoolean(false);
                        return Value.FromBoolean(sem.Compare(Value.FromString(s.Substring(0, prefix.Length)), b) == 0);
                    };
                case "&":
                    return c => Value.FromString(sem.Formatter.Format(left(c), null) + sem.Formatter.Format(right(c), null));
                case "+":
                case "-":
                case "*":
                case "/":
                    {
                        string op = node.Op;
                        return c =>
                        {
                            Value a = left(c);
                            if (a.IsNull) return a;
                            Value b = right(c);
                            if (b.IsNull) return b;
                            return Arithmetic(op, a, b);
                        };
                    }
                default:
                    throw new InvalidOperationException("Unknown operator " + node.Op);
            }
        }

        private static Value Arithmetic(string op, Value a, Value b)
        {
            if (op == "+" && a.Kind == ValueKind.String && b.Kind == ValueKind.String)
                return Value.FromString(a.AsString + b.AsString);

            if (a.IsNumeric && b.IsNumeric)
            {
                if (a.Kind == ValueKind.Currency || b.Kind == ValueKind.Currency)
                {
                    decimal x = a.AsCurrency, y = b.AsCurrency;
                    switch (op)
                    {
                        case "+": return Value.FromCurrency(x + y);
                        case "-": return Value.FromCurrency(x - y);
                        case "*": return Value.FromCurrency(x * y);
                        default:
                            if (y == 0) throw new FormulaRuntimeException("Division by zero.");
                            return Value.FromCurrency(x / y);
                    }
                }
                double p = a.AsNumber, q = b.AsNumber;
                switch (op)
                {
                    case "+": return Value.FromNumber(p + q);
                    case "-": return Value.FromNumber(p - q);
                    case "*": return Value.FromNumber(p * q);
                    default:
                        if (q == 0) throw new FormulaRuntimeException("Division by zero.");
                        return Value.FromNumber(p / q);
                }
            }

            if (a.Kind == ValueKind.Date && b.Kind == ValueKind.Number && (op == "+" || op == "-"))
            {
                double days = b.AsNumber;
                if (days != Math.Floor(days)) throw new FormulaRuntimeException("A date can only be moved by whole days.");
                return Value.FromDate(a.AsDateTime.AddDays(op == "+" ? days : -days));
            }
            if (a.Kind == ValueKind.Date && b.Kind == ValueKind.Date && op == "-")
                return Value.FromNumber((a.AsDateTime - b.AsDateTime).TotalDays);

            throw new FormulaRuntimeException("Operator " + op + " is not defined for " + a.Kind + " and " + b.Kind + ".");
        }

        private Evaluator BuildCall(CallNode call, SourceLocation location, List<Diagnostic> errors)
        {
            Evaluator[] args = call.Arguments.Select(a => Build(a, location, errors)).ToArray();
            string name = call.Name.ToLowerInvariant();
            switch (name)
            {
                case "isnull":
                    if (args.Length != 1 || !(call.Arguments[0] is FieldNode))
                    {
                        errors.Add(new Diagnostic("SR2003", DiagnosticSeverity.Error, "IsNull takes one field.", location.Offset(call.Position)));
                        return _ => Value.Null;
                    }
                    return c => Value.FromBoolean(args[0](c).IsNull);
                case "uppercase":
                case "ucase":
                    if (args.Length != 1) break;
                    return c =>
                    {
                        Value v = args[0](c);
                        return v.IsNull ? v : Value.FromString(v.AsString.ToUpperInvariant());
                    };
                case "trim":
                    if (args.Length != 1) break;
                    return c =>
                    {
                        Value v = args[0](c);
                        return v.IsNull ? v : Value.FromString(v.AsString.Trim(' '));
                    };
                default:
                    errors.Add(new Diagnostic("SR2002", DiagnosticSeverity.Error,
                        "Unknown function '" + call.Name + "' (the phase 0b spike knows IsNull, UpperCase, Trim).", location.Offset(call.Position)));
                    return _ => Value.Null;
            }
            errors.Add(new Diagnostic("SR2003", DiagnosticSeverity.Error, call.Name + " takes one argument.", location.Offset(call.Position)));
            return _ => Value.Null;
        }

        private static bool Bool(Value v)
        {
            if (v.Kind != ValueKind.Boolean) throw new FormulaRuntimeException("A boolean is needed here, not " + v.Kind + ".");
            return v.AsBoolean;
        }

        private string Suggest(FieldRef field)
        {
            string wanted = field.Name;
            string? best = null;
            int bestDistance = int.MaxValue;
            foreach (TableDefinition t in _model.Tables)
                foreach (FieldDefinition f in t.Fields)
                {
                    string candidate = t.Alias + "." + f.Name;
                    int d = Distance(wanted.ToLowerInvariant(), candidate.ToLowerInvariant());
                    if (d < bestDistance)
                    {
                        bestDistance = d;
                        best = candidate;
                    }
                }
            return best != null && bestDistance <= 3 ? " Did you mean {" + best + "}?" : "";
        }

        /// <summary>Damerau–Levenshtein distance (optimal string alignment), architecture §11.</summary>
        private static int Distance(string a, string b)
        {
            var d = new int[a.Length + 1, b.Length + 1];
            for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
            for (int j = 0; j <= b.Length; j++) d[0, j] = j;
            for (int i = 1; i <= a.Length; i++)
                for (int j = 1; j <= b.Length; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                    if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                        d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
                }
            return d[a.Length, b.Length];
        }
    }
}
