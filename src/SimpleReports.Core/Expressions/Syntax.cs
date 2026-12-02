using System;
using System.Collections.Generic;
using System.Linq;
using SimpleReports.Data;
using SimpleReports.Diagnostics;

namespace SimpleReports.Expressions
{
    /// <summary>A node of the formula syntax tree, with its offset in the formula text and its depth (T-SEC-02).</summary>
    internal abstract class Node
    {
        protected Node(int position, int depth = 1)
        {
            Position = position;
            Depth = depth;
        }

        public int Position { get; }

        /// <summary>Start and end of an operand of <c>and</c> in the formula text (0, 0: none recorded), to show it by its own text.</summary>
        public (int Start, int End) Span { get; set; }

        /// <summary>1 for a leaf; the parser rejects trees deeper than <see cref="Parser.MaxDepth"/>.</summary>
        public int Depth { get; }

        public abstract IEnumerable<Node> Children { get; }

        protected static int DepthOf(params Node?[] children) => 1 + children.Max(c => c?.Depth ?? 0);

        protected static int DepthOf(IEnumerable<Node> children) => 1 + children.Select(c => c.Depth).DefaultIfEmpty(0).Max();
    }

    internal sealed class LiteralNode : Node
    {
        public LiteralNode(Value value, int position) : base(position) { Value = value; }

        public Value Value { get; }

        public override IEnumerable<Node> Children => Array.Empty<Node>();
    }

    internal sealed class FieldNode : Node
    {
        public FieldNode(FieldRef field, int position) : base(position) { Field = field; }

        public FieldRef Field { get; }

        public override IEnumerable<Node> Children => Array.Empty<Node>();
    }

    internal sealed class ParameterNode : Node
    {
        public ParameterNode(string name, int position) : base(position) { Name = name; }

        public string Name { get; }

        public override IEnumerable<Node> Children => Array.Empty<Node>();
    }

    internal sealed class FormulaRefNode : Node
    {
        public FormulaRefNode(string name, int position) : base(position) { Name = name; }

        public string Name { get; }

        public override IEnumerable<Node> Children => Array.Empty<Node>();
    }

    internal sealed class RunningTotalNode : Node
    {
        public RunningTotalNode(string name, int position) : base(position) { Name = name; }

        public string Name { get; }

        public override IEnumerable<Node> Children => Array.Empty<Node>();
    }

    /// <summary>A formula with no expression (empty, or only comments): its value is null.</summary>
    internal sealed class EmptyNode : Node
    {
        public EmptyNode() : base(0) { }

        public override IEnumerable<Node> Children => Array.Empty<Node>();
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

    internal sealed class SpecialNode : Node
    {
        public SpecialNode(SpecialField field, int position) : base(position) { Field = field; }

        public SpecialField Field { get; }

        public override IEnumerable<Node> Children => Array.Empty<Node>();
    }

    internal sealed class UnaryNode : Node
    {
        public UnaryNode(string op, Node operand, int position) : base(position, DepthOf(operand))
        {
            Op = op;
            Operand = operand;
        }

        /// <summary>"not" or "-".</summary>
        public string Op { get; }

        public Node Operand { get; }

        public override IEnumerable<Node> Children => new[] { Operand };
    }

    internal sealed class BinaryNode : Node
    {
        public BinaryNode(string op, Node left, Node right, int position) : base(position, DepthOf(left, right))
        {
            Op = op;
            Left = left;
            Right = right;
        }

        /// <summary>Lower-case operator: = &lt;&gt; &lt; &lt;= &gt; &gt;= + - * / \ ^ % mod &amp; and or startswith like.</summary>
        public string Op { get; }

        public Node Left { get; }
        public Node Right { get; }

        public override IEnumerable<Node> Children => new[] { Left, Right };
    }

    /// <summary>A range <c>a to b</c>; <c>_to</c>, <c>to_</c> and <c>_to_</c> exclude the bound on the side of the underscore.</summary>
    internal sealed class RangeNode : Node
    {
        public RangeNode(Node lower, Node upper, bool lowerIncluded, bool upperIncluded, int position) : base(position, DepthOf(lower, upper))
        {
            Lower = lower;
            Upper = upper;
            LowerIncluded = lowerIncluded;
            UpperIncluded = upperIncluded;
        }

        public Node Lower { get; }
        public Node Upper { get; }
        public bool LowerIncluded { get; }
        public bool UpperIncluded { get; }

        public override IEnumerable<Node> Children => new[] { Lower, Upper };
    }

    /// <summary>An array literal <c>[a, b to c, …]</c>; items may be ranges.</summary>
    internal sealed class ArrayNode : Node
    {
        public ArrayNode(IReadOnlyList<Node> items, int position) : base(position, DepthOf(items)) { Items = items; }

        public IReadOnlyList<Node> Items { get; }

        public override IEnumerable<Node> Children => Items;
    }

    /// <summary><c>x in [list]</c>, <c>x in a to b</c>, or <c>s in "text"</c> (substring).</summary>
    internal sealed class InNode : Node
    {
        public InNode(Node operand, Node target, int position) : base(position, DepthOf(operand, target))
        {
            Operand = operand;
            Target = target;
        }

        public Node Operand { get; }

        /// <summary>An <see cref="ArrayNode"/>, a <see cref="RangeNode"/>, or a string expression.</summary>
        public Node Target { get; }

        public override IEnumerable<Node> Children => new[] { Operand, Target };
    }

    internal sealed class CallNode : Node
    {
        public CallNode(string name, IReadOnlyList<Node> arguments, int position) : base(position, DepthOf(arguments))
        {
            Name = name;
            Arguments = arguments;
        }

        public string Name { get; }
        public IReadOnlyList<Node> Arguments { get; }

        public override IEnumerable<Node> Children => Arguments;
    }

    internal sealed class IfNode : Node
    {
        public IfNode(Node condition, Node then, Node? otherwise, int position) : base(position, DepthOf(condition, then, otherwise))
        {
            Condition = condition;
            Then = then;
            Otherwise = otherwise;
        }

        public Node Condition { get; }
        public Node Then { get; }

        /// <summary>Null without <c>else</c>: the value is then the default of the type (K8: 0, "", false; dates null).</summary>
        public Node? Otherwise { get; }

        public override IEnumerable<Node> Children => Otherwise == null ? new[] { Condition, Then } : new[] { Condition, Then, Otherwise };
    }

    internal sealed class SelectCase
    {
        public SelectCase(IReadOnlyList<Node> labels, Node result)
        {
            Labels = labels;
            Result = result;
        }

        /// <summary>Values or <see cref="RangeNode"/>s.</summary>
        public IReadOnlyList<Node> Labels { get; }

        public Node Result { get; }
    }

    /// <summary><c>Select x Case 1, 2: … Case 3 to 5: … Default: …</c>.</summary>
    internal sealed class SelectNode : Node
    {
        public SelectNode(Node selector, IReadOnlyList<SelectCase> cases, Node? otherwise, int position)
            : base(position, DepthOf(new[] { selector }.Concat(cases.SelectMany(c => c.Labels.Concat(new[] { c.Result }))).Concat(otherwise == null ? Array.Empty<Node>() : new[] { otherwise })))
        {
            Selector = selector;
            Cases = cases;
            Otherwise = otherwise;
        }

        public Node Selector { get; }
        public IReadOnlyList<SelectCase> Cases { get; }
        public Node? Otherwise { get; }

        public override IEnumerable<Node> Children
        {
            get
            {
                yield return Selector;
                foreach (SelectCase c in Cases)
                {
                    foreach (Node l in c.Labels) yield return l;
                    yield return c.Result;
                }
                if (Otherwise != null) yield return Otherwise;
            }
        }
    }

    /// <summary>Statements separated by <c>;</c>: all are evaluated, the value is the last one's (K8 i16).</summary>
    internal sealed class SequenceNode : Node
    {
        public SequenceNode(IReadOnlyList<Node> statements) : base(statements[0].Position, DepthOf(statements)) { Statements = statements; }

        public IReadOnlyList<Node> Statements { get; }

        public override IEnumerable<Node> Children => Statements;
    }

    internal static class FormulaErrors
    {
        public static Diagnostic Syntax(FormulaSyntaxException ex, SourceLocation location) =>
            new Diagnostic(DiagnosticCodes.FormulaSyntax, DiagnosticSeverity.Error, ex.Message, location.Offset(ex.Position));
    }
}
