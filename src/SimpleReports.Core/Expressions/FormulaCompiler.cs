using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SimpleReports.Data;
using SimpleReports.Diagnostics;
using SimpleReports.Formatting;

namespace SimpleReports.Expressions
{
    /// <summary>Precomputed per-row values the evaluator reads: summaries (AD20) and running totals.</summary>
    internal interface IRunState
    {
        Value Summary(int id, int row);

        Value RunningTotal(int id, int row);
    }

    /// <summary>Per-record evaluation state (architecture §8.1).</summary>
    internal sealed class EvalContext
    {
        public Value[] Row = Array.Empty<Value>();

        /// <summary>Index of <see cref="Row"/> in <see cref="Rows"/>; -1 when there is no record.</summary>
        public int RowIndex = -1;

        public IReadOnlyList<Value[]> Rows = Array.Empty<Value[]>();
        public int RecordNumber;
        public int PageNumber;
        public int TotalPageCount;
        public DateTime Now;
        public IRunState? State;

        /// <summary>The text of the PageNofM special field.</summary>
        public string PageNofMFormat = "Page {0} of {1}";
    }

    internal delegate Value Evaluator(EvalContext context);

    internal sealed class FormulaRuntimeException : Exception
    {
        public FormulaRuntimeException(string message) : base(message) { }
    }

    internal enum SummaryFunction
    {
        Sum,
        Count,
        Average,
        Minimum,
        Maximum,
    }

    /// <summary>What a formula can refer to; implemented by the report run.</summary>
    internal abstract class BindScope
    {
        public abstract bool TryGetColumn(FieldRef field, out int index);

        public abstract bool TryGetParameter(string name, out Value value);

        /// <summary>A compiled formula by name, or null if unknown (the scope reports cycles).</summary>
        public abstract Evaluator? Formula(string name, SourceLocation location, List<Diagnostic> errors);

        public abstract int RunningTotal(string name);

        /// <summary>Registers a summary over all rows (<paramref name="group"/> null) or per instance of the group on that field.</summary>
        public abstract int Summary(SummaryFunction function, Evaluator argument, string key, FieldRef? group, SourceLocation location, List<Diagnostic> errors);

        /// <summary>A declared summary {#name} (spec §3.5), or null if there is none of that name.</summary>
        public abstract Evaluator? DeclaredSummary(string name, SourceLocation location, List<Diagnostic> errors);

        /// <summary>The field a misspelt reference probably meant, written {alias.field}, or null.</summary>
        public abstract string? Suggest(FieldRef field);
    }

    /// <summary>Crystal's semantics where the engine needs them (Q26, K8): comparison, null propagation, arithmetic.</summary>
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

        /// <summary>The default value of a type ("convert null to default", K8).</summary>
        public static Value Default(FieldType type)
        {
            switch (type)
            {
                case FieldType.String: return Value.FromString("");
                case FieldType.Number: return Value.FromNumber(0);
                case FieldType.Currency: return Value.FromCurrency(0m);
                case FieldType.Boolean: return Value.FromBoolean(false);
                default: return Value.Null;
            }
        }
    }

    /// <summary>Binds a parsed formula and compiles it into a closure tree (AD4).</summary>
    internal sealed class FormulaCompiler
    {
        private readonly BindScope _scope;
        private readonly CrystalSemantics _semantics;

        public FormulaCompiler(BindScope scope, CrystalSemantics semantics)
        {
            _scope = scope;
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

        public static IEnumerable<Node> Children(Node node)
        {
            switch (node)
            {
                case UnaryNode u: yield return u.Operand; break;
                case BinaryNode b: yield return b.Left; yield return b.Right; break;
                case InNode n:
                    yield return n.Operand;
                    foreach (Node i in n.Items) yield return i;
                    break;
                case CallNode c:
                    foreach (Node a in c.Arguments) yield return a;
                    break;
                case IfNode i:
                    yield return i.Condition;
                    yield return i.Then;
                    if (i.Otherwise != null) yield return i.Otherwise;
                    break;
            }
        }

        public static IEnumerable<Node> Descendants(Node node)
        {
            yield return node;
            foreach (Node child in Children(node))
                foreach (Node d in Descendants(child))
                    yield return d;
        }

        /// <summary>The data fields a formula reads directly (not through formula references).</summary>
        public static IEnumerable<(FieldRef Field, int Position)> FieldsOf(Node node) =>
            Descendants(node).OfType<FieldNode>().Select(f => (f.Field, f.Position));

        /// <summary>True if the formula needs the total page count (page-count phase, architecture §8.4).</summary>
        public static bool UsesTotalPageCount(Node node) =>
            Descendants(node).OfType<SpecialNode>().Any(s => s.Field == SpecialField.TotalPageCount || s.Field == SpecialField.PageNofM);

        /// <summary>Compiles a formula; reports binding errors (unknown fields, parameters, functions).</summary>
        public Evaluator? Compile(Node node, SourceLocation location, DiagnosticBag diagnostics)
        {
            var errors = new List<Diagnostic>();
            Evaluator result = Build(node, location, errors);
            diagnostics.AddRange(errors);
            return errors.Count == 0 ? result : null;
        }

        /// <summary>Compiles with an error list (used for formulas referenced by other formulas).</summary>
        public Evaluator Build(Node node, SourceLocation location, List<Diagnostic> errors)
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
                        if (!_scope.TryGetColumn(field.Field, out int index))
                        {
                            string? suggestion = _scope.Suggest(field.Field);
                            errors.Add(new Diagnostic(DiagnosticCodes.UnknownField, DiagnosticSeverity.Error,
                                "Unknown field " + field.Field + "." + (suggestion == null ? "" : " Did you mean " + suggestion + "?"),
                                location.Offset(field.Position), suggestion));
                            return _ => Value.Null;
                        }
                        return c => c.Row[index];
                    }

                case ParameterNode parameter:
                    {
                        if (!_scope.TryGetParameter(parameter.Name, out Value v))
                        {
                            errors.Add(new Diagnostic("SR1102", DiagnosticSeverity.Error,
                                "Unknown parameter {?" + parameter.Name + "}.", location.Offset(parameter.Position)));
                            return _ => Value.Null;
                        }
                        return _ => v;
                    }

                case FormulaRefNode formula:
                    {
                        Evaluator? target = _scope.Formula(formula.Name, location.Offset(formula.Position), errors);
                        if (target == null)
                        {
                            errors.Add(new Diagnostic("SR1103", DiagnosticSeverity.Error,
                                "Unknown formula {@" + formula.Name + "}.", location.Offset(formula.Position)));
                            return _ => Value.Null;
                        }
                        return target;
                    }

                case RunningTotalNode rt:
                    {
                        int id = _scope.RunningTotal(rt.Name);
                        if (id < 0)
                        {
                            Evaluator? summary = _scope.DeclaredSummary(rt.Name, location.Offset(rt.Position), errors);
                            if (summary != null) return summary;
                            errors.Add(new Diagnostic(DiagnosticCodes.UnknownRunningTotal, DiagnosticSeverity.Error,
                                "Unknown running total or summary {#" + rt.Name + "}.", location.Offset(rt.Position)));
                            return _ => Value.Null;
                        }
                        return c => c.State == null || c.RowIndex < 0 ? Value.Null : c.State.RunningTotal(id, c.RowIndex);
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

                case EmptyNode _:
                    return _ => Value.Null;

                default:
                    throw new InvalidOperationException("Unknown node " + node.GetType().Name);
            }
        }

        private static Evaluator BuildSpecial(SpecialField field)
        {
            switch (field)
            {
                case SpecialField.PrintDate: return c => Value.FromDate(c.Now);
                case SpecialField.CurrentDate: return c => Value.FromDate(c.Now);
                case SpecialField.PrintTime: return c => Value.FromTime(c.Now.TimeOfDay);
                case SpecialField.PageNumber: return c => Value.FromNumber(c.PageNumber);
                case SpecialField.TotalPageCount: return c => Value.FromNumber(c.TotalPageCount);
                case SpecialField.RecordNumber: return c => Value.FromNumber(c.RecordNumber);
                case SpecialField.OnFirstRecord: return c => Value.FromBoolean(c.RowIndex == 0);
                case SpecialField.OnLastRecord: return c => Value.FromBoolean(c.RowIndex >= 0 && c.RowIndex == c.Rows.Count - 1);
                case SpecialField.PageNofM:
                    // S3: the German Crystal runtime prints "Seite N von M". Crystal takes the words from its own language
                    // resources; here they follow the report culture (German or English).
                    return c => Value.FromString(string.Format(CultureInfo.InvariantCulture, c.PageNofMFormat, c.PageNumber, c.TotalPageCount));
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
            string name = call.Name.ToLowerInvariant();
            SourceLocation where = location.Offset(call.Position);

            // Summaries (AD20): Sum({field}) over the report, Sum({field}, {groupField}) per group instance.
            SummaryFunction? summary = SummaryOf(name);
            if (summary != null)
            {
                if (call.Arguments.Count < 1 || call.Arguments.Count > 2 || (call.Arguments.Count == 2 && !(call.Arguments[1] is FieldNode)))
                {
                    errors.Add(new Diagnostic("SR2003", DiagnosticSeverity.Error, call.Name + " takes a field and optionally the group's field.", where));
                    return _ => Value.Null;
                }
                Evaluator argument = Build(call.Arguments[0], location, errors);
                FieldRef? group = call.Arguments.Count == 2 ? ((FieldNode)call.Arguments[1]).Field : null;
                string key = name + "|" + Key(call.Arguments[0]) + "|" + (group?.Name.ToLowerInvariant() ?? "");
                int id = _scope.Summary(summary.Value, argument, key, group, where, errors);
                return c => c.State == null || c.RowIndex < 0 ? Value.Null : c.State.Summary(id, c.RowIndex);
            }

            // Next/Previous evaluate their argument on the neighbouring record (spec §4).
            if (name == "next" || name == "previous")
            {
                if (!Arity(call, 1, 1, where, errors)) return _ => Value.Null;
                Evaluator argument = Build(call.Arguments[0], location, errors);
                int step = name == "next" ? 1 : -1;
                return c => OnRow(c, c.RowIndex + step, argument);
            }

            Evaluator[] args = call.Arguments.Select(a => Build(a, location, errors)).ToArray();
            CrystalSemantics sem = _semantics;
            switch (name)
            {
                case "isnull":
                    if (args.Length != 1 || !(call.Arguments[0] is FieldNode))
                    {
                        errors.Add(new Diagnostic("SR2003", DiagnosticSeverity.Error, "IsNull takes one field.", where));
                        return _ => Value.Null;
                    }
                    return c => Value.FromBoolean(args[0](c).IsNull);

                case "uppercase":
                case "ucase":
                    if (!Arity(call, 1, 1, where, errors)) break;
                    return Str1(args[0], s => s.ToUpperInvariant());
                case "lowercase":
                case "lcase":
                    if (!Arity(call, 1, 1, where, errors)) break;
                    return Str1(args[0], s => s.ToLowerInvariant());
                case "trim":
                    if (!Arity(call, 1, 1, where, errors)) break;
                    return Str1(args[0], s => s.Trim(' '));
                case "trimleft":
                    if (!Arity(call, 1, 1, where, errors)) break;
                    return Str1(args[0], s => s.TrimStart(' '));
                case "trimright":
                    if (!Arity(call, 1, 1, where, errors)) break;
                    return Str1(args[0], s => s.TrimEnd(' '));

                case "len":
                case "length":
                    if (!Arity(call, 1, 1, where, errors)) break;
                    return c =>
                    {
                        Value v = args[0](c);
                        return v.IsNull ? v : Value.FromNumber(v.AsString.Length);
                    };

                case "left":
                case "right":
                    {
                        if (!Arity(call, 2, 2, where, errors)) break;
                        bool left = name == "left";
                        return c =>
                        {
                            Value s = args[0](c), n = args[1](c);
                            if (s.IsNull || n.IsNull) return Value.Null;
                            string text = s.AsString;
                            int count = Math.Max(0, Math.Min(text.Length, (int)n.AsNumber));
                            return Value.FromString(left ? text.Substring(0, count) : text.Substring(text.Length - count));
                        };
                    }

                case "mid":
                    if (!Arity(call, 2, 3, where, errors)) break;
                    return c =>
                    {
                        Value s = args[0](c), start = args[1](c);
                        if (s.IsNull || start.IsNull) return Value.Null;
                        string text = s.AsString;
                        int from = (int)start.AsNumber - 1;
                        if (from < 0) throw new FormulaRuntimeException("Mid: start must be 1 or more.");
                        if (from >= text.Length) return Value.FromString("");
                        int count = text.Length - from;
                        if (args.Length == 3)
                        {
                            Value length = args[2](c);
                            if (length.IsNull) return Value.Null;
                            count = Math.Max(0, Math.Min(count, (int)length.AsNumber));
                        }
                        return Value.FromString(text.Substring(from, count));
                    };

                case "totext":
                case "cstr":
                    if (!Arity(call, 1, 2, where, errors)) break;
                    return c =>
                    {
                        Value v = args[0](c);
                        if (v.IsNull) return Value.FromString("");
                        string? format = null;
                        if (args.Length == 2)
                        {
                            Value f = args[1](c);
                            if (f.Kind == ValueKind.String) format = f.AsString;
                            else if (f.IsNumeric) format = "#,##0" + ((int)f.AsNumber > 0 ? "." + new string('0', (int)f.AsNumber) : "");
                        }
                        return Value.FromString(sem.Formatter.Format(v, format));
                    };

                case "groupname":
                    if (!Arity(call, 1, 1, where, errors)) break;
                    return c => Value.FromString(sem.Formatter.Format(args[0](c), null));

                case "round":
                    if (!Arity(call, 1, 2, where, errors)) break;
                    return c =>
                    {
                        Value v = args[0](c);
                        if (v.IsNull) return v;
                        int digits = args.Length == 2 ? (int)args[1](c).AsNumber : 0;
                        if (v.Kind == ValueKind.Currency) return Value.FromCurrency(Math.Round(v.AsCurrency, Math.Max(0, digits), MidpointRounding.AwayFromZero));
                        return Value.FromNumber((double)Math.Round((decimal)v.AsNumber, Math.Max(0, Math.Min(digits, 15)), MidpointRounding.AwayFromZero));
                    };

                case "abs":
                    if (!Arity(call, 1, 1, where, errors)) break;
                    return c =>
                    {
                        Value v = args[0](c);
                        if (v.IsNull) return v;
                        return v.Kind == ValueKind.Currency ? Value.FromCurrency(Math.Abs(v.AsCurrency)) : Value.FromNumber(Math.Abs(v.AsNumber));
                    };

                default:
                    errors.Add(new Diagnostic("SR2002", DiagnosticSeverity.Error, "Unknown function '" + call.Name + "'.", where));
                    return _ => Value.Null;
            }
            return _ => Value.Null;
        }

        private static Value OnRow(EvalContext c, int row, Evaluator argument)
        {
            if (row < 0 || row >= c.Rows.Count) return Value.Null;
            Value[] savedRow = c.Row;
            int savedIndex = c.RowIndex;
            c.Row = c.Rows[row];
            c.RowIndex = row;
            try
            {
                return argument(c);
            }
            finally
            {
                c.Row = savedRow;
                c.RowIndex = savedIndex;
            }
        }

        private static Evaluator Str1(Evaluator argument, Func<string, string> f) => c =>
        {
            Value v = argument(c);
            return v.IsNull ? v : Value.FromString(f(v.AsString));
        };

        private static bool Arity(CallNode call, int min, int max, SourceLocation where, List<Diagnostic> errors)
        {
            if (call.Arguments.Count >= min && call.Arguments.Count <= max) return true;
            string count = min == max ? min.ToString(CultureInfo.InvariantCulture) : min.ToString(CultureInfo.InvariantCulture) + " to " + max.ToString(CultureInfo.InvariantCulture);
            errors.Add(new Diagnostic("SR2003", DiagnosticSeverity.Error, call.Name + " takes " + count + " arguments.", where));
            return false;
        }

        private static SummaryFunction? SummaryOf(string name)
        {
            switch (name)
            {
                case "sum": return SummaryFunction.Sum;
                case "count": return SummaryFunction.Count;
                case "average": return SummaryFunction.Average;
                case "minimum": return SummaryFunction.Minimum;
                case "maximum": return SummaryFunction.Maximum;
                default: return null;
            }
        }

        /// <summary>A canonical text for a summary argument, so identical calls share one summary.</summary>
        private static string Key(Node node)
        {
            switch (node)
            {
                case FieldNode f: return "{" + f.Field.Name.ToLowerInvariant() + "}";
                case FormulaRefNode r: return "{@" + r.Name.ToLowerInvariant() + "}";
                default: return "#" + node.GetHashCode().ToString(CultureInfo.InvariantCulture);
            }
        }

        private static bool Bool(Value v)
        {
            if (v.Kind != ValueKind.Boolean) throw new FormulaRuntimeException("A boolean is needed here, not " + v.Kind + ".");
            return v.AsBoolean;
        }

        /// <summary>Damerau–Levenshtein distance (optimal string alignment), architecture §11.</summary>
        public static int Distance(string a, string b)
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
