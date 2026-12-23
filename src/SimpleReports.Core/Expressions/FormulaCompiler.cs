using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SimpleReports.Data;
using SimpleReports.Diagnostics;

namespace SimpleReports.Expressions
{
    /// <summary>Precomputed per-row values the evaluator reads: summaries (AD20) and running totals.</summary>
    internal interface IRunState
    {
        Value Summary(int id, int row);

        Value RunningTotal(int id, int row);
    }

    /// <summary>Per-record evaluation state (architecture §8.1). One per render and thread; never shared.</summary>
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

        /// <summary>
        /// The values of the parameters that change per subreport instance (the link parameters, spec §3.7), by the slot the
        /// scope gave them (<see cref="BindScope.TryGetInstanceParameter"/>). Empty for a main report.
        /// </summary>
        public Value[] Parameters = Array.Empty<Value>();

        /// <summary>The text of the PageNofM special field.</summary>
        public string PageNofMFormat = "Page {0} of {1}";

        /// <summary>
        /// Set when the formula being evaluated read a null field, formula, summary or running total outside a null test.
        /// Crystal then makes the whole formula null (K8, WP3 probe), even if the null value was not needed for the result.
        /// </summary>
        public bool NullRead;
    }

    internal delegate Value Evaluator(EvalContext context);

    /// <summary>A formula runtime error (SR2501): Crystal's message, the offset in the formula and, once known, the formula's location.</summary>
    internal sealed class FormulaRuntimeException : Exception
    {
        public FormulaRuntimeException(string message, int position = -1) : base(message) { Position = position; }

        /// <summary>Offset in the formula text; -1 if unknown.</summary>
        public int Position { get; }

        /// <summary>The start of the formula that failed (the innermost named formula).</summary>
        public SourceLocation? Location { get; private set; }

        /// <summary>The formula's name, or null for an element's or a condition's formula.</summary>
        public string? FormulaName { get; private set; }

        public SourceLocation? ErrorLocation => Location?.Offset(Math.Max(0, Position));

        public void Attach(SourceLocation location, string? name)
        {
            if (Location != null) return;
            Location = location;
            FormulaName = name;
        }

        /// <summary>Maps a .NET exception from inside an evaluation (overflow, invalid date) to a formula error.</summary>
        public static bool IsEvaluationError(Exception ex) =>
            ex is ArithmeticException || ex is ArgumentException || ex is FormatException || ex is InvalidCastException;

        public static FormulaRuntimeException From(Exception ex) =>
            new FormulaRuntimeException(ex is OverflowException || ex is ArithmeticException ? "Numeric overflow." : "Invalid value: " + ex.Message);
    }

    internal enum SummaryFunction
    {
        Sum,
        Count,
        Average,
        Minimum,
        Maximum,
    }

    /// <summary>What a bound formula depends on (architecture §5.1); drives where it may be evaluated (§8.4).</summary>
    [Flags]
    internal enum FormulaFlags
    {
        None = 0,
        PageNumber = 1,
        TotalPageCount = 2,
        PreviousNext = 4,
        RunningTotal = 8,
        Summary = 16,
        Record = 32,

        /// <summary>Only known during layout: a summary over such a formula is an error (AD20).</summary>
        PrintTime = PageNumber | TotalPageCount | PreviousNext | RunningTotal,
    }

    /// <summary>A bound and compiled formula: its evaluator, static type and dependencies.</summary>
    internal sealed class CompiledFormula
    {
        public CompiledFormula(Evaluator evaluate, FieldType? type, FormulaFlags flags)
        {
            Evaluate = evaluate;
            Type = type;
            Flags = flags;
        }

        public Evaluator Evaluate { get; }

        /// <summary>The inferred type; null when binding failed or the formula is empty.</summary>
        public FieldType? Type { get; }

        public FormulaFlags Flags { get; }

        public bool UsesTotalPageCount => (Flags & FormulaFlags.TotalPageCount) != 0;
    }

    /// <summary>What a formula can refer to; implemented by the report run.</summary>
    internal abstract class BindScope
    {
        public abstract bool TryGetColumn(FieldRef field, out int index, out FieldType type);

        public abstract bool TryGetParameter(string name, out Value value, out FieldType type);

        /// <summary>
        /// A parameter whose value changes per subreport instance (a link parameter, spec §3.7): read at run time from
        /// <see cref="EvalContext.Parameters"/>[<paramref name="slot"/>] instead of being bound as a constant.
        /// </summary>
        public virtual bool TryGetInstanceParameter(string name, out int slot, out FieldType type)
        {
            slot = -1;
            type = FieldType.String;
            return false;
        }

        /// <summary>A named formula, compiled with <see cref="FormulaCompiler.CompileNamed"/>; null if unknown (the scope reports cycles).</summary>
        public abstract CompiledFormula? Formula(string name, SourceLocation location, List<Diagnostic> errors);

        public abstract bool TryGetRunningTotal(string name, out int id, out FieldType type);

        /// <summary>Registers a summary over all rows (<paramref name="group"/> null) or per instance of the group on that field or formula, written as <see cref="FormulaCompiler.GroupKey"/> gives it.</summary>
        public abstract int Summary(SummaryFunction function, Evaluator argument, string key, string? group, SourceLocation location, List<Diagnostic> errors);

        /// <summary>A declared summary {#name} (spec §3.5), or null if there is none of that name.</summary>
        public abstract CompiledFormula? DeclaredSummary(string name, SourceLocation location, List<Diagnostic> errors);

        /// <summary>The field a misspelt reference probably meant, written {alias.field}, or null.</summary>
        public abstract string? Suggest(FieldRef field);

        /// <summary>The formula a misspelt {@name} probably meant, written {@name}, or null.</summary>
        public virtual string? SuggestFormula(string name) => null;
    }

    /// <summary>
    /// Binds a parsed formula and compiles it into a tree of closures (AD4): resolves references to column indices,
    /// infers and checks types (spec §4, Q26), registers implicit summaries (AD20) and collects dependency flags.
    /// The semantics follow <see cref="CrystalSemantics"/>; null handling follows K8: a formula that reads a null
    /// field outside <c>IsNull</c> is null as a whole (see <see cref="EvalContext.NullRead"/>).
    /// </summary>
    internal sealed class FormulaCompiler
    {
        /// <summary>A bound node: evaluator, static type (null = unknown after an error) and flags.</summary>
        private readonly struct Bound
        {
            public Bound(Evaluator eval, FieldType? type, FormulaFlags flags = FormulaFlags.None)
            {
                Eval = eval;
                Type = type;
                Flags = flags;
            }

            public Evaluator Eval { get; }
            public FieldType? Type { get; }
            public FormulaFlags Flags { get; }
        }

        private sealed class Site
        {
            public Site(SourceLocation location, List<Diagnostic> errors)
            {
                Location = location;
                Errors = errors;
            }

            public SourceLocation Location { get; }
            public List<Diagnostic> Errors { get; }

            public void Error(string code, string message, int position, string? suggestion = null) =>
                Errors.Add(new Diagnostic(code, DiagnosticSeverity.Error, message, Location.Offset(position), suggestion));
        }

        private static readonly Evaluator NullEvaluator = _ => Value.Null;

        private readonly BindScope _scope;
        private readonly CrystalSemantics _semantics;

        public FormulaCompiler(BindScope scope, CrystalSemantics semantics)
        {
            _scope = scope;
            _semantics = semantics;
        }

        // ------------------------------------------------------------------ entry points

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

        public static IEnumerable<Node> Descendants(Node node)
        {
            var stack = new Stack<Node>();
            stack.Push(node);
            while (stack.Count > 0)
            {
                Node n = stack.Pop();
                yield return n;
                foreach (Node child in n.Children.Reverse()) stack.Push(child);
            }
        }

        /// <summary>The data fields a formula reads directly (not through formula references).</summary>
        public static IEnumerable<(FieldRef Field, int Position)> FieldsOf(Node node) =>
            Descendants(node).OfType<FieldNode>().Select(f => (f.Field, f.Position));

        /// <summary>
        /// Compiles a formula that is not a named formula: a Field element's value, a condition, the record selection,
        /// a sort or group key, a summary or running total argument. Reports binding errors; null if there were any.
        /// </summary>
        public CompiledFormula? Compile(Node node, SourceLocation location, DiagnosticBag diagnostics)
        {
            var errors = new List<Diagnostic>();
            CompiledFormula result = CompileTopLevel(node, location, errors);
            diagnostics.AddRange(errors);
            return errors.Count == 0 ? result : null;
        }

        /// <summary>As <see cref="Compile"/>, collecting errors in a list.</summary>
        public CompiledFormula CompileTopLevel(Node node, SourceLocation location, List<Diagnostic> errors)
        {
            Bound b = Build(node, new Site(location, errors));
            return new CompiledFormula(TopLevel(b.Eval, location, null), b.Type, b.Flags);
        }

        /// <summary>
        /// Compiles a named formula {@name}. Its value is null when it read a null field (K8); with "convert other nulls
        /// to default" a null value becomes the default of its type. Reading a null formula makes the caller null too,
        /// as a null database field does (WP3 probe). The declared type must be of the same kind as the inferred one.
        /// </summary>
        public CompiledFormula CompileNamed(string name, FieldType declared, Node? node, SourceLocation location, List<Diagnostic> errors)
        {
            var site = new Site(location, errors);
            Bound b = node == null || node is EmptyNode ? new Bound(NullEvaluator, null) : Build(node, site);
            if (b.Type is FieldType inferred && Family(inferred) != Family(declared))
                site.Error(DiagnosticCodes.TypeMismatch, "Formula {@" + name + "} is declared as " + FunctionLibrary.Name(declared) + " but its value is "
                    + Article(inferred) + ". Change type=\"" + FunctionLibrary.Name(inferred) + "\" or the formula.", node?.Position ?? 0, "type=\"" + FunctionLibrary.Name(inferred) + "\"");
            FieldType type = b.Type ?? declared;
            Evaluator body = b.Eval;
            bool toDefault = _semantics.ConvertOtherNullsToDefault;
            Value fallback = CrystalSemantics.Default(type);
            Evaluator evaluate = c =>
            {
                bool outer = c.NullRead;
                c.NullRead = false;
                Value v;
                try
                {
                    v = body(c);
                }
                catch (FormulaRuntimeException ex)
                {
                    ex.Attach(location, name);
                    throw;
                }
                catch (Exception ex) when (FormulaRuntimeException.IsEvaluationError(ex))
                {
                    FormulaRuntimeException mapped = FormulaRuntimeException.From(ex);
                    mapped.Attach(location, name);
                    throw mapped;
                }
                if (c.NullRead) v = Value.Null;
                if (v.IsNull && toDefault) v = fallback;
                c.NullRead = outer || v.IsNull;
                return v;
            };
            return new CompiledFormula(evaluate, type, b.Flags);
        }

        private static Evaluator TopLevel(Evaluator body, SourceLocation location, string? name) => c =>
        {
            c.NullRead = false;
            Value v;
            try
            {
                v = body(c);
            }
            catch (FormulaRuntimeException ex)
            {
                ex.Attach(location, name);
                throw;
            }
            catch (Exception ex) when (FormulaRuntimeException.IsEvaluationError(ex))
            {
                FormulaRuntimeException mapped = FormulaRuntimeException.From(ex);
                mapped.Attach(location, name);
                throw mapped;
            }
            if (!c.NullRead) return v;
            c.NullRead = false;
            return Value.Null;
        };

        // ------------------------------------------------------------------ binding

        private Bound Build(Node node, Site site)
        {
            switch (node)
            {
                case LiteralNode literal:
                    {
                        Value v = literal.Value;
                        return new Bound(_ => v, TypeOf(v.Kind));
                    }

                case FieldNode field:
                    {
                        if (!_scope.TryGetColumn(field.Field, out int index, out FieldType type))
                        {
                            string? suggestion = _scope.Suggest(field.Field);
                            site.Error(DiagnosticCodes.UnknownField, "Unknown field " + field.Field + "." + (suggestion == null ? "" : " Did you mean " + suggestion + "?"),
                                field.Position, suggestion);
                            return new Bound(NullEvaluator, null);
                        }
                        return new Bound(c =>
                        {
                            Value v = c.Row[index];
                            if (v.IsNull) c.NullRead = true;
                            return v;
                        }, type);
                    }

                case ParameterNode parameter:
                    {
                        if (_scope.TryGetInstanceParameter(parameter.Name, out int slot, out FieldType slotType))
                            return new Bound(c =>
                            {
                                Value p = c.Parameters[slot];
                                if (p.IsNull) c.NullRead = true;
                                return p;
                            }, slotType);
                        if (!_scope.TryGetParameter(parameter.Name, out Value v, out FieldType type))
                        {
                            site.Error(DiagnosticCodes.UnknownParameter, "Unknown parameter {?" + parameter.Name + "}.", parameter.Position);
                            return new Bound(NullEvaluator, null);
                        }
                        if (v.IsNull)
                            return new Bound(c =>
                            {
                                c.NullRead = true;
                                return Value.Null;
                            }, type);
                        return new Bound(_ => v, type);
                    }

                case FormulaRefNode formula:
                    {
                        CompiledFormula? target = _scope.Formula(formula.Name, site.Location.Offset(formula.Position), site.Errors);
                        if (target == null)
                        {
                            string? suggestion = _scope.SuggestFormula(formula.Name);
                            site.Error(DiagnosticCodes.UnknownFormula, "Unknown formula {@" + formula.Name + "}." + (suggestion == null ? "" : " Did you mean " + suggestion + "?"),
                                formula.Position, suggestion);
                            return new Bound(NullEvaluator, null);
                        }
                        return new Bound(target.Evaluate, target.Type, target.Flags);
                    }

                case RunningTotalNode rt:
                    {
                        if (_scope.TryGetRunningTotal(rt.Name, out int id, out FieldType type))
                        {
                            // Sum, minimum, maximum and average over no evaluated record are null, Count is 0; with "convert other
                            // nulls to default" the running total itself is the default, also for IsNull (T-DATA-10).
                            bool toDefault = _semantics.ConvertOtherNullsToDefault;
                            Value fallback = CrystalSemantics.Default(type);
                            return new Bound(c =>
                            {
                                Value v = c.RowIndex < 0 || c.State == null ? Value.Null : c.State.RunningTotal(id, c.RowIndex);
                                return Read(c, v.IsNull && toDefault ? fallback : v);
                            }, type, FormulaFlags.RunningTotal);
                        }
                        CompiledFormula? summary = _scope.DeclaredSummary(rt.Name, site.Location.Offset(rt.Position), site.Errors);
                        if (summary != null) return new Bound(summary.Evaluate, summary.Type, summary.Flags | FormulaFlags.Summary);
                        site.Error(DiagnosticCodes.UnknownRunningTotal, "Unknown running total or summary {#" + rt.Name + "}.", rt.Position);
                        return new Bound(NullEvaluator, null);
                    }

                case SpecialNode special:
                    return BuildSpecial(special.Field);

                case UnaryNode unary:
                    return BuildUnary(unary, site);

                case BinaryNode binary:
                    return BuildBinary(binary, site);

                case InNode inNode:
                    return BuildIn(inNode, site);

                case CallNode call:
                    return BuildCall(call, site);

                case IfNode ifNode:
                    return BuildIf(ifNode, site);

                case SelectNode select:
                    return BuildSelect(select, site);

                case SequenceNode sequence:
                    {
                        Bound[] parts = sequence.Statements.Select(s => Build(s, site)).ToArray();
                        Evaluator[] evals = parts.Select(p => p.Eval).ToArray();
                        return new Bound(c =>
                        {
                            Value v = Value.Null;
                            foreach (Evaluator e in evals) v = e(c);
                            return v;
                        }, parts[parts.Length - 1].Type, Flags(parts));
                    }

                case ArrayNode array:
                    site.Error(DiagnosticCodes.TypeMismatch, "An array [ … ] is only allowed after 'in' and in Minimum and Maximum.", array.Position);
                    return new Bound(NullEvaluator, null);

                case RangeNode range:
                    site.Error(DiagnosticCodes.TypeMismatch, "A range 'a to b' is only allowed after 'in', in an array and after 'Case'.", range.Position);
                    return new Bound(NullEvaluator, null);

                case EmptyNode _:
                    return new Bound(NullEvaluator, null);

                default:
                    throw new InvalidOperationException("Unknown node " + node.GetType().Name);
            }
        }

        /// <summary>A null read: the formula becomes null (summaries and running totals count as fields, like in Crystal).</summary>
        private static Value ReadNull(EvalContext c)
        {
            c.NullRead = true;
            return Value.Null;
        }

        private static Value Read(EvalContext c, Value v)
        {
            if (v.IsNull) c.NullRead = true;
            return v;
        }

        /// <summary>A report without records prints its bands once with nulls (WP32); Crystal calls that place both first and last.</summary>
        private static bool NoRecords(EvalContext c) => c.RowIndex < 0 && c.Rows.Count == 0;

        private static Bound BuildSpecial(SpecialField field)
        {
            switch (field)
            {
                case SpecialField.PrintDate:
                case SpecialField.CurrentDate:
                    return new Bound(c => Value.FromDate(c.Now), FieldType.Date);
                case SpecialField.PrintTime:
                    return new Bound(c => Value.FromTime(c.Now.TimeOfDay), FieldType.Time);
                case SpecialField.PageNumber:
                    return new Bound(c => Value.FromNumber(c.PageNumber), FieldType.Number, FormulaFlags.PageNumber);
                case SpecialField.TotalPageCount:
                    return new Bound(c => Value.FromNumber(c.TotalPageCount), FieldType.Number, FormulaFlags.TotalPageCount);
                case SpecialField.RecordNumber:
                    return new Bound(c => Value.FromNumber(c.RecordNumber), FieldType.Number, FormulaFlags.Record);
                case SpecialField.OnFirstRecord:
                    return new Bound(c => Value.FromBoolean(c.RowIndex == 0 || NoRecords(c)), FieldType.Boolean, FormulaFlags.Record);
                case SpecialField.OnLastRecord:
                    return new Bound(c => Value.FromBoolean(c.RowIndex >= 0 && c.RowIndex == c.Rows.Count - 1 || NoRecords(c)), FieldType.Boolean, FormulaFlags.Record);
                case SpecialField.PageNofM:
                    // S3: the German Crystal runtime prints "Seite N von M". Crystal takes the words from its own language
                    // resources; here they follow the report culture (German or English).
                    return new Bound(c => Value.FromString(string.Format(CultureInfo.InvariantCulture, c.PageNofMFormat, c.PageNumber, c.TotalPageCount)),
                        FieldType.String, FormulaFlags.PageNumber | FormulaFlags.TotalPageCount);
                default:
                    throw new ArgumentOutOfRangeException(nameof(field));
            }
        }

        // ------------------------------------------------------------------ operators

        private Bound BuildUnary(UnaryNode unary, Site site)
        {
            Bound operand = Build(unary.Operand, site);
            Evaluator e = operand.Eval;
            int position = unary.Position;
            if (unary.Op == "not")
            {
                Expect(operand, TypeSet.Boolean, "'not' needs a boolean", unary.Operand.Position, site);
                return new Bound(c =>
                {
                    Value v = e(c);
                    return v.IsNull ? v : Value.FromBoolean(!v.AsBoolean);
                }, FieldType.Boolean, operand.Flags);
            }
            Expect(operand, TypeSet.Numeric, "A minus sign needs a number", unary.Operand.Position, site);
            return new Bound(c =>
            {
                Value v = e(c);
                if (v.IsNull) return v;
                return v.Kind == ValueKind.Currency ? Value.FromCurrency(-v.AsCurrency) : Value.FromNumber(-v.AsNumber);
            }, operand.Type == FieldType.Currency ? FieldType.Currency : FieldType.Number, operand.Flags);
        }

        private Bound BuildBinary(BinaryNode node, Site site)
        {
            Bound left = Build(node.Left, site), right = Build(node.Right, site);
            Evaluator l = left.Eval, r = right.Eval;
            FormulaFlags flags = left.Flags | right.Flags;
            CrystalSemantics sem = _semantics;
            int position = node.Position;
            switch (node.Op)
            {
                case "and":
                case "or":
                    {
                        Expect(left, TypeSet.Boolean, "'" + node.Op + "' needs booleans", node.Left.Position, site);
                        Expect(right, TypeSet.Boolean, "'" + node.Op + "' needs booleans", node.Right.Position, site);
                        bool isAnd = node.Op == "and";
                        // K8: left to right with short-circuit; a null on the left decides nothing, the formula is null anyway.
                        return new Bound(c =>
                        {
                            Value a = l(c);
                            if (a.IsNull) return a;
                            if (a.AsBoolean != isAnd) return a;
                            return r(c);
                        }, FieldType.Boolean, flags);
                    }

                case "=":
                case "<>":
                case "<":
                case "<=":
                case ">":
                case ">=":
                    {
                        CheckComparable(left, right, node.Op, position, site);
                        string op = node.Op;
                        bool equality = op == "=" || op == "<>";
                        return new Bound(c =>
                        {
                            Value a = l(c);
                            Value b = r(c);
                            if (a.IsNull || b.IsNull) return Value.Null;
                            int x = equality ? (sem.Equal(a, b) ? 0 : 1) : sem.Compare(a, b);
                            switch (op)
                            {
                                case "=": return Value.FromBoolean(x == 0);
                                case "<>": return Value.FromBoolean(x != 0);
                                case "<": return Value.FromBoolean(x < 0);
                                case "<=": return Value.FromBoolean(x <= 0);
                                case ">": return Value.FromBoolean(x > 0);
                                default: return Value.FromBoolean(x >= 0);
                            }
                        }, FieldType.Boolean, flags);
                    }

                case "startswith":
                case "like":
                    {
                        Expect(left, TypeSet.String, "'" + node.Op + "' needs strings", node.Left.Position, site);
                        Expect(right, TypeSet.String, "'" + node.Op + "' needs strings", node.Right.Position, site);
                        bool like = node.Op == "like";
                        return new Bound(c =>
                        {
                            Value a = l(c);
                            Value b = r(c);
                            if (a.IsNull || b.IsNull) return Value.Null;
                            return Value.FromBoolean(like ? sem.Like(a.AsString, b.AsString) : sem.StartsWith(a.AsString, b.AsString));
                        }, FieldType.Boolean, flags);
                    }

                case "&":
                    // K8: & converts both sides with the default display; a null side gives "" (the null read makes the formula null anyway).
                    return new Bound(c => Value.FromString(sem.Text(l(c)) + sem.Text(r(c))), FieldType.String, flags);

                default:
                    {
                        FieldType? type = ArithmeticType(node.Op, left, right, node, site);
                        string op = node.Op;
                        return new Bound(c =>
                        {
                            Value a = l(c);
                            Value b = r(c);
                            if (a.IsNull || b.IsNull) return Value.Null;
                            return Arithmetic(op, a, b, position);
                        }, type, flags);
                    }
            }
        }

        /// <summary>The result type of an arithmetic operator, or an error (K8: "a" + 1 is an error; Date + 0.5 at runtime).</summary>
        private static FieldType? ArithmeticType(string op, Bound left, Bound right, BinaryNode node, Site site)
        {
            if (left.Type == null || right.Type == null) return null;
            FieldType a = left.Type.Value, b = right.Type.Value;
            bool numeric = IsNumeric(a) && IsNumeric(b);
            bool currency = a == FieldType.Currency || b == FieldType.Currency;
            switch (op)
            {
                case "+":
                    if (a == FieldType.String && b == FieldType.String) return FieldType.String;
                    if (numeric) return currency ? FieldType.Currency : FieldType.Number;
                    if (IsDateLike(a) && IsNumeric(b)) return a;
                    if (IsNumeric(a) && IsDateLike(b)) return b;
                    if (a == FieldType.Time && IsNumeric(b)) return FieldType.Time;
                    break;
                case "-":
                    if (numeric) return currency ? FieldType.Currency : FieldType.Number;
                    if (IsDateLike(a) && IsNumeric(b)) return a;
                    if (IsDateLike(a) && IsDateLike(b)) return FieldType.Number;
                    if (a == FieldType.Time && IsNumeric(b)) return FieldType.Time;
                    if (a == FieldType.Time && b == FieldType.Time) return FieldType.Number;
                    break;
                case "*":
                    if (numeric) return currency ? FieldType.Currency : FieldType.Number;
                    break;
                case "/":
                    if (numeric) return a == FieldType.Currency && b == FieldType.Currency ? FieldType.Number : currency ? FieldType.Currency : FieldType.Number;
                    break;
                default: // \ mod % ^
                    if (numeric) return FieldType.Number;
                    break;
            }
            string hint = op == "+" && (a == FieldType.String || b == FieldType.String) ? " To join text with a value, use &, e.g. \"No. \" & {inv.No}." : "";
            site.Error(DiagnosticCodes.TypeMismatch, "Operator " + op + " is not defined for " + Article(a) + " and " + Article(b) + "." + hint, node.Position);
            return null;
        }

        private static Value Arithmetic(string op, Value a, Value b, int position)
        {
            if (a.Kind == ValueKind.String) return Value.FromString(a.AsString + b.AsString);

            if (a.IsNumeric && b.IsNumeric)
            {
                if (op == "\\")
                {
                    // K8: \ rounds both operands to whole numbers (half away from zero), then divides and truncates.
                    double x = Math.Round(a.AsNumber, MidpointRounding.AwayFromZero), y = Math.Round(b.AsNumber, MidpointRounding.AwayFromZero);
                    if (y == 0) throw new FormulaRuntimeException("Division by zero.", position);
                    return Value.FromNumber(Math.Truncate(x / y));
                }
                if (op == "mod")
                {
                    double y = b.AsNumber;
                    if (y == 0) throw new FormulaRuntimeException("Division by zero.", position);
                    return Value.FromNumber(a.AsNumber % y); // the dividend's sign (K8)
                }
                if (op == "%")
                {
                    double y = b.AsNumber;
                    if (y == 0) throw new FormulaRuntimeException("Division by zero.", position);
                    return Checked(a.AsNumber / y * 100, position);
                }
                if (op == "^") return Checked(Math.Pow(a.AsNumber, b.AsNumber), position);

                if (a.Kind == ValueKind.Currency || b.Kind == ValueKind.Currency)
                {
                    decimal x = a.AsCurrency, y = b.AsCurrency;
                    switch (op)
                    {
                        case "+": return Value.FromCurrency(x + y);
                        case "-": return Value.FromCurrency(x - y);
                        case "*": return Value.FromCurrency(x * y);
                        default:
                            if (y == 0) throw new FormulaRuntimeException("Division by zero.", position);
                            return a.Kind == ValueKind.Currency && b.Kind == ValueKind.Currency ? Value.FromNumber((double)(x / y)) : Value.FromCurrency(x / y);
                    }
                }
                double p = a.AsNumber, q = b.AsNumber;
                switch (op)
                {
                    case "+": return Checked(p + q, position);
                    case "-": return Checked(p - q, position);
                    case "*": return Checked(p * q, position);
                    default:
                        if (q == 0) throw new FormulaRuntimeException("Division by zero.", position);
                        return Checked(p / q, position);
                }
            }

            // Dates (K8, WP3 probe): Date ± whole days; DateTime ± fractional days; differences in (fractional) days.
            if (a.IsNumeric && (b.Kind == ValueKind.Date || b.Kind == ValueKind.DateTime)) return Arithmetic(op, b, a, position);
            if (a.Kind == ValueKind.Date && b.IsNumeric)
            {
                double days = b.AsNumber;
                if (days != Math.Floor(days)) throw new FormulaRuntimeException("The number of days is out of range.", position);
                return Value.FromDate(a.AsDateTime.AddDays(op == "+" ? days : -days));
            }
            if (a.Kind == ValueKind.DateTime && b.IsNumeric)
                return Value.FromDateTime(a.AsDateTime.AddSeconds(Math.Round((op == "+" ? b.AsNumber : -b.AsNumber) * 86400.0)));
            if ((a.Kind == ValueKind.Date || a.Kind == ValueKind.DateTime) && (b.Kind == ValueKind.Date || b.Kind == ValueKind.DateTime))
                return Value.FromNumber((a.AsDateTime - b.AsDateTime).TotalDays);
            if (a.Kind == ValueKind.Time && b.IsNumeric)
            {
                double seconds = (op == "+" ? 1 : -1) * Math.Round(b.AsNumber);
                long ticks = (a.AsTime.Ticks + (long)seconds * TimeSpan.TicksPerSecond) % TimeSpan.TicksPerDay;
                return Value.FromTime(new TimeSpan(ticks < 0 ? ticks + TimeSpan.TicksPerDay : ticks));
            }
            if (a.Kind == ValueKind.Time && b.Kind == ValueKind.Time) return Value.FromNumber((a.AsTime - b.AsTime).TotalSeconds);

            throw new FormulaRuntimeException("Operator " + op + " is not defined for " + CrystalSemantics.Describe(a.Kind) + " and " + CrystalSemantics.Describe(b.Kind) + ".", position);
        }

        /// <summary>WP3 probe: an operation without a finite result (10 ^ 400, (-8) ^ (1/3)) is "Numeric overflow".</summary>
        private static Value Checked(double value, int position)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) throw new FormulaRuntimeException("Numeric overflow.", position);
            return Value.FromNumber(value);
        }

        // ------------------------------------------------------------------ in, ranges, if, select

        /// <summary>One item of an <c>in</c> list or a <c>Case</c>: a value or a range.</summary>
        private sealed class Matcher
        {
            public Evaluator? Value;
            public Evaluator? Lower, Upper;
            public bool LowerIncluded, UpperIncluded;
        }

        private Matcher[] BuildMatchers(IEnumerable<Node> items, Bound operand, ref FormulaFlags flags, Site site)
        {
            var result = new List<Matcher>();
            foreach (Node item in items)
            {
                if (item is RangeNode range)
                {
                    Bound lower = Build(range.Lower, site), upper = Build(range.Upper, site);
                    CheckComparable(operand, lower, "in", range.Lower.Position, site);
                    CheckComparable(operand, upper, "in", range.Upper.Position, site);
                    flags |= lower.Flags | upper.Flags;
                    result.Add(new Matcher { Lower = lower.Eval, Upper = upper.Eval, LowerIncluded = range.LowerIncluded, UpperIncluded = range.UpperIncluded });
                }
                else
                {
                    Bound value = Build(item, site);
                    CheckComparable(operand, value, "in", item.Position, site);
                    flags |= value.Flags;
                    result.Add(new Matcher { Value = value.Eval });
                }
            }
            return result.ToArray();
        }

        private static bool Matches(Matcher[] matchers, Value v, EvalContext c, CrystalSemantics sem)
        {
            foreach (Matcher m in matchers)
            {
                if (m.Value != null)
                {
                    Value candidate = m.Value(c);
                    if (!candidate.IsNull && sem.Equal(v, candidate)) return true;
                    continue;
                }
                Value lower = m.Lower!(c), upper = m.Upper!(c);
                if (lower.IsNull || upper.IsNull) continue;
                int a = sem.Compare(v, lower), b = sem.Compare(v, upper);
                if ((m.LowerIncluded ? a >= 0 : a > 0) && (m.UpperIncluded ? b <= 0 : b < 0)) return true;
            }
            return false;
        }

        private Bound BuildIn(InNode node, Site site)
        {
            Bound operand = Build(node.Operand, site);
            FormulaFlags flags = operand.Flags;
            Evaluator e = operand.Eval;
            CrystalSemantics sem = _semantics;

            if (node.Target is ArrayNode || node.Target is RangeNode)
            {
                IEnumerable<Node> items = node.Target is ArrayNode array ? array.Items : new[] { node.Target };
                Matcher[] matchers = BuildMatchers(items, operand, ref flags, site);
                return new Bound(c =>
                {
                    Value v = e(c);
                    if (v.IsNull) return v;
                    return Value.FromBoolean(Matches(matchers, v, c, sem));
                }, FieldType.Boolean, flags);
            }

            // s in "text": substring test (K8 s16).
            Bound text = Build(node.Target, site);
            Expect(operand, TypeSet.String, "'in' with a text needs a string on the left; for a list write x in [a, b]", node.Operand.Position, site);
            Expect(text, TypeSet.String, "'in' needs a list [a, b], a range a to b, or a text", node.Target.Position, site);
            Evaluator t = text.Eval;
            return new Bound(c =>
            {
                Value v = e(c);
                Value s = t(c);
                if (v.IsNull || s.IsNull) return Value.Null;
                return Value.FromBoolean(sem.Contains(s.AsString, v.AsString));
            }, FieldType.Boolean, flags | text.Flags);
        }

        private Bound BuildIf(IfNode node, Site site)
        {
            Bound condition = Build(node.Condition, site);
            Expect(condition, TypeSet.Boolean, "The condition of 'if' must be a boolean", node.Condition.Position, site);
            Bound then = Build(node.Then, site);
            Bound? otherwise = node.Otherwise == null ? (Bound?)null : Build(node.Otherwise, site);
            FieldType? type = otherwise == null ? then.Type : Unify(then, otherwise.Value, "The else branch", node.Otherwise!.Position, site);

            Evaluator cond = condition.Eval;
            Evaluator a = Coerce(then, type);
            // K8: without else the value is the type's default (0, "", false); dates and times have none and are null.
            Value fallback = type is FieldType t ? CrystalSemantics.Default(t) : Value.Null;
            Evaluator b = otherwise == null ? (_ => fallback) : Coerce(otherwise.Value, type);
            return new Bound(c =>
            {
                Value v = cond(c);
                return !v.IsNull && v.AsBoolean ? a(c) : b(c);
            }, type, condition.Flags | then.Flags | (otherwise?.Flags ?? FormulaFlags.None));
        }

        private Bound BuildSelect(SelectNode node, Site site)
        {
            Bound selector = Build(node.Selector, site);
            FormulaFlags flags = selector.Flags;
            var labels = new List<Matcher[]>();
            var results = new List<Bound>();
            FieldType? type = null;
            bool first = true;
            foreach (SelectCase c in node.Cases)
            {
                labels.Add(BuildMatchers(c.Labels, selector, ref flags, site));
                Bound result = Build(c.Result, site);
                flags |= result.Flags;
                type = first ? result.Type : Unify(new Bound(NullEvaluator, type), result, "This Case", c.Result.Position, site);
                first = false;
                results.Add(result);
            }
            Bound? otherwise = null;
            if (node.Otherwise != null)
            {
                otherwise = Build(node.Otherwise, site);
                flags |= otherwise.Value.Flags;
                type = Unify(new Bound(NullEvaluator, type), otherwise.Value, "Default", node.Otherwise.Position, site);
            }

            Evaluator sel = selector.Eval;
            Matcher[][] matchers = labels.ToArray();
            Evaluator[] values = results.Select(r => Coerce(r, type)).ToArray();
            Value fallback = type is FieldType t ? CrystalSemantics.Default(t) : Value.Null;
            Evaluator def = otherwise == null ? (_ => fallback) : Coerce(otherwise.Value, type);
            CrystalSemantics sem = _semantics;
            return new Bound(c =>
            {
                Value v = sel(c);
                if (v.IsNull) return v;
                for (int i = 0; i < matchers.Length; i++)
                    if (Matches(matchers[i], v, c, sem)) return values[i](c);
                return def(c);
            }, type, flags);
        }

        // ------------------------------------------------------------------ calls

        private Bound BuildCall(CallNode call, Site site)
        {
            string name = call.Name.ToLowerInvariant();
            int position = call.Position;
            IReadOnlyList<Node> args = call.Arguments;

            switch (name)
            {
                case "sum":
                case "count":
                case "average":
                case "minimum":
                case "maximum":
                    return BuildSummary(call, site);
                case "previous":
                case "next":
                    return BuildPreviousNext(call, name == "next" ? 1 : -1, site);
                case "previousisnull":
                case "nextisnull":
                    return BuildNeighbourIsNull(call, name == "nextisnull" ? 1 : -1, site);
                case "isnull":
                    return BuildIsNull(call, site);
                case "iif":
                    return BuildIIf(call, site);
            }

            if (!FunctionLibrary.TryGet(call.Name, out FunctionDef function))
            {
                string? suggestion = FunctionLibrary.Suggest(call.Name);
                site.Error(DiagnosticCodes.UnknownFunction, "Unknown function '" + call.Name + "'." + (suggestion == null ? "" : " Did you mean " + suggestion + "?")
                    + " Run 'sr functions' for the list.", position, suggestion);
                foreach (Node a in args) Build(a, site);
                return new Bound(NullEvaluator, null);
            }

            Bound[] bound = args.Select(a => Build(a, site)).ToArray();
            FieldType?[] types = bound.Select(b => b.Type).ToArray();
            FormulaFlags flags = Flags(bound);
            Overload? overload = function.Overloads.FirstOrDefault(o => o.Accepts(types));
            if (overload == null)
            {
                ReportSignatureError(function, call, types, site);
                return new Bound(NullEvaluator, null);
            }
            var k = new Call(function.Name, bound.Select(b => b.Eval).ToArray(), types, _semantics, position);
            return new Bound(overload.Build(k), overload.Returns(types), flags);
        }

        private static void ReportSignatureError(FunctionDef function, CallNode call, FieldType?[] types, Site site)
        {
            string signatures = string.Join("; ", function.Overloads.Select(o => o.Signature(function.Name, null).Split('→')[0].Trim()));
            bool arityFits = function.Overloads.Any(o => types.Length >= o.Required && types.Length <= o.Parameters.Length);
            if (!arityFits)
            {
                int min = function.Overloads.Min(o => o.Required), max = function.Overloads.Max(o => o.Parameters.Length);
                string count = min == max ? Count(min) : Count(min) + " to " + max.ToString(CultureInfo.InvariantCulture);
                site.Error(DiagnosticCodes.WrongArguments, function.Name + " takes " + count + " argument" + (max == 1 ? "" : "s") + ", not "
                    + types.Length.ToString(CultureInfo.InvariantCulture) + ": " + signatures + ".", call.Position);
                return;
            }
            string given = string.Join(", ", types.Select(t => t == null ? "?" : FunctionLibrary.Name(t.Value)));
            site.Error(DiagnosticCodes.TypeMismatch, function.Name + " does not take (" + given + "). It takes: " + signatures + ".", call.Position);
        }

        private static string Count(int n) => n.ToString(CultureInfo.InvariantCulture);

        private bool RequireArgs(CallNode call, int min, int max, string usage, Site site)
        {
            if (call.Arguments.Count >= min && call.Arguments.Count <= max) return true;
            site.Error(DiagnosticCodes.WrongArguments, usage, call.Position);
            foreach (Node a in call.Arguments) Build(a, site);
            return false;
        }

        private Bound BuildIsNull(CallNode call, Site site)
        {
            if (!RequireArgs(call, 1, 1, "IsNull takes one field, e.g. IsNull({cust.Phone}).", site)) return new Bound(NullEvaluator, FieldType.Boolean);
            Node arg = call.Arguments[0];
            switch (arg)
            {
                case FieldNode field:
                    {
                        if (!_scope.TryGetColumn(field.Field, out int index, out _))
                        {
                            Build(arg, site);
                            return new Bound(NullEvaluator, FieldType.Boolean);
                        }
                        return new Bound(c => Value.FromBoolean(c.Row[index].IsNull), FieldType.Boolean);
                    }
                case FormulaRefNode _:
                case RunningTotalNode _:
                case ParameterNode _:
                    {
                        Bound b = Build(arg, site);
                        Evaluator e = b.Eval;
                        return new Bound(c =>
                        {
                            bool outer = c.NullRead;
                            Value v = e(c);
                            c.NullRead = outer;
                            return Value.FromBoolean(v.IsNull);
                        }, FieldType.Boolean, b.Flags);
                    }
                default:
                    // K8 n06: IsNull({nn} + 1) is an error in Crystal ("A field is required here").
                    site.Error(DiagnosticCodes.WrongArguments, "IsNull takes a field or a formula field, e.g. IsNull({cust.Phone}), not an expression, a summary or a running total; to test a summary, put it in a formula and test IsNull({@thatFormula}).", arg.Position);
                    Build(arg, site);
                    return new Bound(NullEvaluator, FieldType.Boolean);
            }
        }

        private Bound BuildIIf(CallNode call, Site site)
        {
            if (!RequireArgs(call, 3, 3, "IIf takes three arguments: IIf(condition, valueIfTrue, valueIfFalse).", site)) return new Bound(NullEvaluator, null);
            Bound condition = Build(call.Arguments[0], site), a = Build(call.Arguments[1], site), b = Build(call.Arguments[2], site);
            Expect(condition, TypeSet.Boolean, "The first argument of IIf must be a boolean", call.Arguments[0].Position, site);
            FieldType? type = Unify(a, b, "The third argument of IIf", call.Arguments[2].Position, site);
            Evaluator cond = condition.Eval, x = Coerce(a, type), y = Coerce(b, type);
            // WP3 probe h12/h13: IIf is a function and evaluates all its arguments.
            return new Bound(c =>
            {
                Value v = cond(c);
                Value t = x(c);
                Value f = y(c);
                return !v.IsNull && v.AsBoolean ? t : f;
            }, type, condition.Flags | a.Flags | b.Flags);
        }

        private Bound BuildPreviousNext(CallNode call, int step, Site site)
        {
            string usage = call.Name + " takes one field or formula, e.g. " + call.Name + "({ord.Customer}).";
            if (!RequireArgs(call, 1, 1, usage, site)) return new Bound(NullEvaluator, null);
            Node arg = call.Arguments[0];
            if (!(arg is FieldNode || arg is FormulaRefNode))
            {
                site.Error(DiagnosticCodes.WrongArguments, usage, arg.Position);
                Build(arg, site);
                return new Bound(NullEvaluator, null);
            }
            Bound b = Build(arg, site);
            Evaluator e = b.Eval;
            // WP3 probe q25, q26: outside the records the value is null, and the formula with it.
            return new Bound(c =>
            {
                int row = c.RowIndex + step;
                if (c.RowIndex < 0 || row < 0 || row >= c.Rows.Count)
                {
                    c.NullRead = true;
                    return Value.Null;
                }
                return OnRow(c, row, e);
            }, b.Type, b.Flags | FormulaFlags.PreviousNext);
        }

        private Bound BuildNeighbourIsNull(CallNode call, int step, Site site)
        {
            string usage = call.Name + " takes one field, e.g. " + call.Name + "({ord.Customer}).";
            if (!RequireArgs(call, 1, 1, usage, site)) return new Bound(NullEvaluator, FieldType.Boolean);
            if (!(call.Arguments[0] is FieldNode field))
            {
                site.Error(DiagnosticCodes.WrongArguments, usage, call.Arguments[0].Position);
                Build(call.Arguments[0], site);
                return new Bound(NullEvaluator, FieldType.Boolean);
            }
            if (!_scope.TryGetColumn(field.Field, out int index, out _))
            {
                Build(field, site);
                return new Bound(NullEvaluator, FieldType.Boolean);
            }
            return new Bound(c =>
            {
                int row = c.RowIndex + step;
                return Value.FromBoolean(c.RowIndex < 0 || row < 0 || row >= c.Rows.Count || c.Rows[row][index].IsNull);
            }, FieldType.Boolean, FormulaFlags.PreviousNext);
        }

        private static Value OnRow(EvalContext c, int row, Evaluator argument)
        {
            Value[] savedRow = c.Row;
            int savedIndex = c.RowIndex, savedNumber = c.RecordNumber;
            c.Row = c.Rows[row];
            c.RowIndex = row;
            c.RecordNumber = row + 1;
            try
            {
                return argument(c);
            }
            finally
            {
                c.Row = savedRow;
                c.RowIndex = savedIndex;
                c.RecordNumber = savedNumber;
            }
        }

        private Bound BuildSummary(CallNode call, Site site)
        {
            string name = call.Name.ToLowerInvariant();
            SummaryFunction function = (SummaryFunction)Enum.Parse(typeof(SummaryFunction), name, ignoreCase: true);
            string display = function.ToString();
            IReadOnlyList<Node> args = call.Arguments;

            // Minimum([a, b]) / Maximum([a, b]) over an array (WP3 probe h17).
            if ((function == SummaryFunction.Minimum || function == SummaryFunction.Maximum) && args.Count == 1 && args[0] is ArrayNode array)
                return BuildArrayExtreme(array, function == SummaryFunction.Maximum, site);

            string usage = display + " takes a field or formula and optionally the field or formula of a group, e.g. " + display + "({inv.Amount}, {cust.Name}).";
            if (!RequireArgs(call, 1, 2, usage, site)) return new Bound(NullEvaluator, null);
            string? group = args.Count == 2 ? GroupKey(args[1]) : null;
            if (args.Count == 2 && group == null)
            {
                site.Error(DiagnosticCodes.WrongArguments, usage + " The second argument must be the field or formula the group is on.", args[1].Position);
                Build(args[0], site);
                return new Bound(NullEvaluator, null);
            }

            Bound argument = Build(args[0], site);
            FormulaFlags printTime = argument.Flags & (FormulaFlags.PrintTime | FormulaFlags.Summary);
            if (printTime != FormulaFlags.None)
            {
                site.Error(DiagnosticCodes.SummaryOfPrintTimeFormula, display + " cannot summarize this value: it uses " + Describe(printTime)
                    + ", which is only known while the pages are laid out.", args[0].Position);
                return new Bound(NullEvaluator, null);
            }

            FieldType? type;
            switch (function)
            {
                case SummaryFunction.Count:
                    type = FieldType.Number;
                    break;
                case SummaryFunction.Sum:
                case SummaryFunction.Average:
                    Expect(argument, TypeSet.Numeric, display + " needs a number or currency", args[0].Position, site);
                    type = argument.Type == FieldType.Currency ? FieldType.Currency : argument.Type == null ? (FieldType?)null : FieldType.Number;
                    break;
                default:
                    type = argument.Type;
                    break;
            }

            string key = name + "|" + Key(args[0]) + "|" + (group ?? "");
            Evaluator wrapped = TopLevel(argument.Eval, site.Location, null);
            int id = _scope.Summary(function, wrapped, key, group, site.Location.Offset(call.Position), site.Errors);
            return new Bound(c => id < 0 || c.RowIndex < 0 || c.State == null ? ReadNull(c) : Read(c, c.State.Summary(id, c.RowIndex)), type, FormulaFlags.Summary);
        }

        private Bound BuildArrayExtreme(ArrayNode array, bool maximum, Site site)
        {
            Bound[] items = array.Items.Select(i => Build(i, site)).ToArray();
            FieldType? type = null;
            for (int i = 0; i < items.Length; i++)
                type = i == 0 ? items[i].Type : Unify(new Bound(NullEvaluator, type), items[i], "This item", array.Items[i].Position, site);
            Evaluator[] evals = items.Select(b => Coerce(b, type)).ToArray();
            CrystalSemantics sem = _semantics;
            return new Bound(c =>
            {
                Value best = Value.Null;
                foreach (Evaluator e in evals)
                {
                    Value v = e(c);
                    if (v.IsNull) continue;
                    if (best.IsNull || (maximum ? sem.Compare(v, best) > 0 : sem.Compare(v, best) < 0)) best = v;
                }
                return best;
            }, type, Flags(items));
        }

        private static string Describe(FormulaFlags flags)
        {
            var parts = new List<string>();
            if ((flags & FormulaFlags.PageNumber) != 0) parts.Add("PageNumber");
            if ((flags & FormulaFlags.TotalPageCount) != 0) parts.Add("TotalPageCount");
            if ((flags & FormulaFlags.PreviousNext) != 0) parts.Add("Previous/Next");
            if ((flags & FormulaFlags.RunningTotal) != 0) parts.Add("a running total");
            if ((flags & FormulaFlags.Summary) != 0) parts.Add("a summary");
            return string.Join(" and ", parts);
        }

        /// <summary>A canonical text for a summary argument, so identical calls share one summary.</summary>
        /// <summary>The key of a group on a field or a named formula, e.g. {t.x} or {@f}; null for any other group expression.</summary>
        public static string? GroupKey(Node? node) => node is FieldNode || node is FormulaRefNode ? Key(node) : null;

        private static string Key(Node node)
        {
            switch (node)
            {
                case FieldNode f: return "{" + f.Field.Name.ToLowerInvariant() + "}";
                case FormulaRefNode r: return "{@" + r.Name.ToLowerInvariant() + "}";
                default: return "#" + node.Position.ToString(CultureInfo.InvariantCulture) + "#" + node.GetHashCode().ToString(CultureInfo.InvariantCulture);
            }
        }

        // ------------------------------------------------------------------ types

        private static FormulaFlags Flags(IEnumerable<Bound> parts)
        {
            FormulaFlags f = FormulaFlags.None;
            foreach (Bound b in parts) f |= b.Flags;
            return f;
        }

        public static FieldType? TypeOf(ValueKind kind)
        {
            switch (kind)
            {
                case ValueKind.Number: return FieldType.Number;
                case ValueKind.Currency: return FieldType.Currency;
                case ValueKind.String: return FieldType.String;
                case ValueKind.Boolean: return FieldType.Boolean;
                case ValueKind.Date: return FieldType.Date;
                case ValueKind.DateTime: return FieldType.DateTime;
                case ValueKind.Time: return FieldType.Time;
                default: return null;
            }
        }

        private static bool IsNumeric(FieldType t) => t == FieldType.Number || t == FieldType.Currency;

        private static bool IsDateLike(FieldType t) => t == FieldType.Date || t == FieldType.DateTime;

        /// <summary>Types that convert into each other silently: numbers and currency, dates and date-times.</summary>
        private static int Family(FieldType t) => IsNumeric(t) ? 0 : IsDateLike(t) ? 1 : 2 + (int)t;

        private static string Article(FieldType t) =>
            t == FieldType.Number ? "a number" : t == FieldType.Currency ? "a currency value" : t == FieldType.String ? "a string"
            : t == FieldType.Boolean ? "a boolean" : t == FieldType.Date ? "a date" : t == FieldType.DateTime ? "a date-time" : "a time";

        private static void Expect(Bound b, TypeSet allowed, string what, int position, Site site)
        {
            if (b.Type is FieldType t && (allowed & FunctionLibrary.Bit(t)) == 0)
                site.Error(DiagnosticCodes.TypeMismatch, what + ", not " + Article(t) + ".", position);
        }

        private static void CheckComparable(Bound a, Bound b, string op, int position, Site site)
        {
            if (!(a.Type is FieldType x) || !(b.Type is FieldType y)) return;
            if (Family(x) == Family(y)) return;
            site.Error(DiagnosticCodes.TypeMismatch, "Cannot compare " + Article(x) + " with " + Article(y) + " ('" + op + "').", position);
        }

        /// <summary>The common type of two branches (K8, WP3 probe q77: number and currency give currency), or an error.</summary>
        private static FieldType? Unify(Bound a, Bound b, string what, int position, Site site)
        {
            if (a.Type == null) return b.Type;
            if (b.Type == null) return a.Type;
            FieldType x = a.Type.Value, y = b.Type.Value;
            if (x == y) return x;
            if (IsNumeric(x) && IsNumeric(y)) return FieldType.Currency;
            if (IsDateLike(x) && IsDateLike(y)) return FieldType.DateTime;
            site.Error(DiagnosticCodes.TypeMismatch, what + " must be " + Article(x) + " like the first one, not " + Article(y) + ".", position);
            return x;
        }

        /// <summary>Converts a branch's value to the unified type (number → currency, date → date-time).</summary>
        private static Evaluator Coerce(Bound b, FieldType? type)
        {
            Evaluator e = b.Eval;
            if (type == null || b.Type == null || b.Type == type) return e;
            if (type == FieldType.Currency && b.Type == FieldType.Number)
                return c =>
                {
                    Value v = e(c);
                    return v.IsNull ? v : Value.FromCurrency(Formatting.CrystalText.ToDecimal(v.AsNumber));
                };
            if (type == FieldType.DateTime && b.Type == FieldType.Date)
                return c =>
                {
                    Value v = e(c);
                    return v.IsNull ? v : Value.FromDateTime(v.AsDateTime);
                };
            return e;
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
