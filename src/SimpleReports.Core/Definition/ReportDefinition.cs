using System.Collections.Generic;
using SimpleReports.Data;
using SimpleReports.Diagnostics;

namespace SimpleReports.Definition
{
    public enum SectionKind
    {
        ReportHeader,
        PageHeader,
        GroupHeader,
        Details,
        GroupFooter,
        PageFooter,
        ReportFooter,
    }

    public enum TextAlign
    {
        Left,
        Center,
        Right,
    }

    public enum LineStyle
    {
        Solid,
        Dash,
        Dot,
    }

    /// <summary>Formula text with the position of its first character in the report file.</summary>
    public sealed class FormulaSource
    {
        public FormulaSource(string text, SourceLocation location)
        {
            Text = text;
            Location = location;
        }

        public string Text { get; }
        public SourceLocation Location { get; }
    }

    /// <summary>Conditional properties (<c>&lt;Conditional property="..."&gt;</c>, spec §3.4), by property name.</summary>
    public sealed class Conditionals
    {
        public static readonly Conditionals None = new Conditionals(new Dictionary<string, FormulaSource>());

        public Conditionals(IReadOnlyDictionary<string, FormulaSource> formulas)
        {
            Formulas = formulas;
        }

        public IReadOnlyDictionary<string, FormulaSource> Formulas { get; }

        public FormulaSource? Get(string property) => Formulas.TryGetValue(property, out FormulaSource? f) ? f : null;
    }

    /// <summary>Flags common to all elements.</summary>
    public sealed class ElementOptions
    {
        public static readonly ElementOptions Default = new ElementOptions(false, false, false, 0, Conditionals.None);

        public ElementOptions(bool suppress, bool suppressIfDuplicated, bool canGrow, int maxLines, Conditionals conditionals)
        {
            Suppress = suppress;
            SuppressIfDuplicated = suppressIfDuplicated;
            CanGrow = canGrow;
            MaxLines = maxLines;
            Conditionals = conditionals;
        }

        public bool Suppress { get; }
        public bool SuppressIfDuplicated { get; }
        public bool CanGrow { get; }

        /// <summary>0 = no limit.</summary>
        public int MaxLines { get; }

        public Conditionals Conditionals { get; }
    }

    /// <summary>Effective font and paragraph properties of an element, after styles are resolved.</summary>
    public sealed class TextStyle
    {
        public TextStyle(string font, double size, bool bold, bool italic, bool underline, string color, TextAlign align)
        {
            Font = font;
            Size = size;
            Bold = bold;
            Italic = italic;
            Underline = underline;
            Color = color;
            Align = align;
        }

        public string Font { get; }
        public double Size { get; }
        public bool Bold { get; }
        public bool Italic { get; }
        public bool Underline { get; }
        public string Color { get; }
        public TextAlign Align { get; }
    }

    public abstract class ReportElement
    {
        private protected ReportElement(string? name, SourceLocation location, ElementOptions options)
        {
            Name = name;
            Location = location;
            Options = options;
        }

        public string? Name { get; }
        public SourceLocation Location { get; }
        public ElementOptions Options { get; }
    }

    /// <summary>An element with a box and text properties (Text, Field).</summary>
    public abstract class TextBoxElement : ReportElement
    {
        private protected TextBoxElement(string? name, SourceLocation location, ElementOptions options, double x, double y, double w, double h, TextStyle style)
            : base(name, location, options)
        {
            X = x;
            Y = y;
            W = w;
            H = h;
            Style = style;
        }

        public double X { get; }
        public double Y { get; }
        public double W { get; }
        public double H { get; }
        public TextStyle Style { get; }
    }

    /// <summary>Static text; braces are literal (Q33).</summary>
    public sealed class TextElement : TextBoxElement
    {
        public TextElement(string? name, SourceLocation location, ElementOptions options, double x, double y, double w, double h, TextStyle style, string text)
            : base(name, location, options, x, y, w, h, style)
        {
            Text = text;
        }

        public string Text { get; }
    }

    /// <summary>A value: database field, parameter, special field or formula expression.</summary>
    public sealed class FieldElement : TextBoxElement
    {
        public FieldElement(string? name, SourceLocation location, ElementOptions options, double x, double y, double w, double h, TextStyle style, FormulaSource value, string? format)
            : base(name, location, options, x, y, w, h, style)
        {
            Value = value;
            Format = format;
        }

        public FormulaSource Value { get; }
        public string? Format { get; }
    }

    public sealed class LineElement : ReportElement
    {
        public LineElement(string? name, SourceLocation location, ElementOptions options, double x1, double y1, double x2, double y2, double width, string color, LineStyle style)
            : base(name, location, options)
        {
            X1 = x1;
            Y1 = y1;
            X2 = x2;
            Y2 = y2;
            Width = width;
            Color = color;
            Style = style;
        }

        public double X1 { get; }
        public double Y1 { get; }
        public double X2 { get; }
        public double Y2 { get; }
        public double Width { get; }
        public string Color { get; }
        public LineStyle Style { get; }
    }

    /// <summary>Section flags (spec §3.3). Each can also be a conditional formula of the same name.</summary>
    public sealed class SectionOptions
    {
        public SectionOptions(
            bool suppress, bool keepTogether, bool suppressBlank, bool newPageBefore, bool newPageAfter, bool resetPageNumberAfter,
            bool printAtBottomOfPage, bool repeatOnNewPage, bool keepGroupTogether, Conditionals conditionals)
        {
            Suppress = suppress;
            KeepTogether = keepTogether;
            SuppressBlank = suppressBlank;
            NewPageBefore = newPageBefore;
            NewPageAfter = newPageAfter;
            ResetPageNumberAfter = resetPageNumberAfter;
            PrintAtBottomOfPage = printAtBottomOfPage;
            RepeatOnNewPage = repeatOnNewPage;
            KeepGroupTogether = keepGroupTogether;
            Conditionals = conditionals;
        }

        public bool Suppress { get; }
        public bool KeepTogether { get; }
        public bool SuppressBlank { get; }
        public bool NewPageBefore { get; }
        public bool NewPageAfter { get; }
        public bool ResetPageNumberAfter { get; }
        public bool PrintAtBottomOfPage { get; }

        /// <summary>Group headers: "Repeat Group Header On Each Page".</summary>
        public bool RepeatOnNewPage { get; }

        /// <summary>Group headers: "Keep Group Together" (AD31).</summary>
        public bool KeepGroupTogether { get; }

        public Conditionals Conditionals { get; }
    }

    public sealed class SectionDefinition
    {
        public SectionDefinition(SectionKind kind, string name, string? group, double height, SectionOptions options, IReadOnlyList<ReportElement> elements, SourceLocation location)
        {
            Kind = kind;
            Name = name;
            Group = group;
            Height = height;
            Options = options;
            Elements = elements;
            Location = location;
        }

        public SectionOptions Options { get; }

        public SectionKind Kind { get; }
        public string Name { get; }

        /// <summary>The group name for group headers and footers.</summary>
        public string? Group { get; }

        public double Height { get; }
        public bool Suppress => Options.Suppress;
        public IReadOnlyList<ReportElement> Elements { get; }
        public SourceLocation Location { get; }
    }

    public sealed class GroupDefinition
    {
        public GroupDefinition(string name, FormulaSource on, bool descending)
        {
            Name = name;
            On = on;
            Descending = descending;
        }

        public string Name { get; }
        public FormulaSource On { get; }
        public bool Descending { get; }
    }

    public sealed class SortDefinition
    {
        public SortDefinition(FormulaSource field, bool descending)
        {
            Field = field;
            Descending = descending;
        }

        public FormulaSource Field { get; }
        public bool Descending { get; }
    }

    public sealed class ParameterDefinition
    {
        public ParameterDefinition(string name, FieldType type, string? defaultValue, SourceLocation location)
        {
            Name = name;
            Type = type;
            DefaultValue = defaultValue;
            Location = location;
        }

        public string Name { get; }
        public FieldType Type { get; }

        /// <summary>The default in invariant notation (numbers with '.', dates as yyyy-MM-dd), or null.</summary>
        public string? DefaultValue { get; }

        public SourceLocation Location { get; }
    }

    public sealed class PageSetup
    {
        public PageSetup(double width, double height, bool landscape, double marginTop, double marginRight, double marginBottom, double marginLeft)
        {
            Width = width;
            Height = height;
            Landscape = landscape;
            MarginTop = marginTop;
            MarginRight = marginRight;
            MarginBottom = marginBottom;
            MarginLeft = marginLeft;
        }

        /// <summary>Page width in pt, orientation already applied.</summary>
        public double Width { get; }

        public double Height { get; }
        public bool Landscape { get; }
        public double MarginTop { get; }
        public double MarginRight { get; }
        public double MarginBottom { get; }
        public double MarginLeft { get; }
    }

    public sealed class ReportOptions
    {
        public ReportOptions(bool caseInsensitiveStrings, bool convertNullToDefault, bool convertOtherNullsToDefault)
        {
            CaseInsensitiveStrings = caseInsensitiveStrings;
            ConvertNullToDefault = convertNullToDefault;
            ConvertOtherNullsToDefault = convertOtherNullsToDefault;
        }

        /// <summary>Crystal: "Database Server is Case-Insensitive" (Q31).</summary>
        public bool CaseInsensitiveStrings { get; }

        /// <summary>Crystal: "Convert Database NULL Values to Default" (Q31, K8).</summary>
        public bool ConvertNullToDefault { get; }

        /// <summary>Crystal: "Convert Other NULL Values to Default" (Q31, K8).</summary>
        public bool ConvertOtherNullsToDefault { get; }
    }

    public sealed class FormulaDefinition
    {
        public FormulaDefinition(string name, FieldType type, FormulaSource text)
        {
            Name = name;
            Type = type;
            Text = text;
        }

        public string Name { get; }
        public FieldType Type { get; }
        public FormulaSource Text { get; }
    }

    public enum RunningTotalFunction
    {
        Sum,
        Count,
        Average,
        Minimum,
        Maximum,
    }

    public enum RunningTotalCondition
    {
        /// <summary>Evaluate: every record. Reset: never.</summary>
        None,

        /// <summary>When the value of a field changes.</summary>
        Change,

        /// <summary>When a group changes.</summary>
        Group,

        /// <summary>When a formula is true.</summary>
        Formula,
    }

    /// <summary>A running total (spec §3.5): evaluated per record in print order.</summary>
    public sealed class RunningTotalDefinition
    {
        public RunningTotalDefinition(
            string name, RunningTotalFunction function, FormulaSource of,
            RunningTotalCondition evaluate, FormulaSource? evaluateArgument, string? evaluateGroup,
            RunningTotalCondition reset, FormulaSource? resetArgument, string? resetGroup)
        {
            Name = name;
            Function = function;
            Of = of;
            Evaluate = evaluate;
            EvaluateArgument = evaluateArgument;
            EvaluateGroup = evaluateGroup;
            Reset = reset;
            ResetArgument = resetArgument;
            ResetGroup = resetGroup;
        }

        public string Name { get; }
        public RunningTotalFunction Function { get; }
        public FormulaSource Of { get; }
        public RunningTotalCondition Evaluate { get; }

        /// <summary>The field for <see cref="RunningTotalCondition.Change"/>, the formula for <see cref="RunningTotalCondition.Formula"/>.</summary>
        public FormulaSource? EvaluateArgument { get; }

        public string? EvaluateGroup { get; }
        public RunningTotalCondition Reset { get; }
        public FormulaSource? ResetArgument { get; }
        public string? ResetGroup { get; }
    }

    /// <summary>An immutable, loaded report definition (architecture §4).</summary>
    public sealed class ReportDefinition
    {
        public ReportDefinition(
            string name,
            string? filePath,
            string? culture,
            PageSetup page,
            ReportOptions options,
            DataModel data,
            IReadOnlyList<ParameterDefinition> parameters,
            IReadOnlyList<FormulaDefinition> formulas,
            IReadOnlyList<RunningTotalDefinition> runningTotals,
            FormulaSource? recordSelection,
            IReadOnlyList<GroupDefinition> groups,
            IReadOnlyList<SortDefinition> sort,
            IReadOnlyList<SectionDefinition> sections)
        {
            Name = name;
            FilePath = filePath;
            Culture = culture;
            Page = page;
            Options = options;
            Data = data;
            Parameters = parameters;
            Formulas = formulas;
            RunningTotals = runningTotals;
            RecordSelection = recordSelection;
            Groups = groups;
            Sort = sort;
            Sections = sections;
        }

        public string Name { get; }
        public string? FilePath { get; }

        /// <summary>The culture override from the file (<c>culture="de-DE"</c>), or null.</summary>
        public string? Culture { get; }

        public PageSetup Page { get; }
        public ReportOptions Options { get; }
        public DataModel Data { get; }
        public IReadOnlyList<ParameterDefinition> Parameters { get; }
        public IReadOnlyList<FormulaDefinition> Formulas { get; }
        public IReadOnlyList<RunningTotalDefinition> RunningTotals { get; }
        public FormulaSource? RecordSelection { get; }
        public IReadOnlyList<GroupDefinition> Groups { get; }
        public IReadOnlyList<SortDefinition> Sort { get; }
        public IReadOnlyList<SectionDefinition> Sections { get; }
    }
}
