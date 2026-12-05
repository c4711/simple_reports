using System.Collections.Generic;
using SimpleReports.Data;
using SimpleReports.Diagnostics;

namespace SimpleReports.Definition
{
    // The immutable object model of a report file (architecture §4). Every class mirrors one
    // element of simplereports-v1.xsd; lengths are in pt; defaults are already applied.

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

    public enum VerticalAlign
    {
        Top,
        Middle,
        Bottom,
    }

    public enum LineStyle
    {
        Solid,
        Dash,
        Dot,
    }

    public enum BorderLine
    {
        None,
        Solid,
        Double,
        Dash,
        Dot,
    }

    public enum ImageFit
    {
        Fill,
        Contain,
        None,
    }

    public enum SubreportFetch
    {
        Shared,
        PerInstance,
    }

    /// <summary>Aggregate functions of summaries and running totals.</summary>
    public enum AggregateFunction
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

    /// <summary>Four lengths in pt, e.g. margins or padding.</summary>
    public sealed class Thickness
    {
        public static readonly Thickness Zero = new Thickness(0, 0, 0, 0);

        public Thickness(double top, double right, double bottom, double left)
        {
            Top = top;
            Right = right;
            Bottom = bottom;
            Left = left;
        }

        public double Top { get; }
        public double Right { get; }
        public double Bottom { get; }
        public double Left { get; }

        public bool IsZero => Top == 0 && Right == 0 && Bottom == 0 && Left == 0;
    }

    /// <summary>The border lines of a text box (top, right, bottom, left).</summary>
    public sealed class Border
    {
        public static readonly Border None = new Border(BorderLine.None, BorderLine.None, BorderLine.None, BorderLine.None, "#000000");

        public Border(BorderLine top, BorderLine right, BorderLine bottom, BorderLine left, string color)
        {
            Top = top;
            Right = right;
            Bottom = bottom;
            Left = left;
            Color = color;
        }

        public BorderLine Top { get; }
        public BorderLine Right { get; }
        public BorderLine Bottom { get; }
        public BorderLine Left { get; }
        public string Color { get; }

        public bool IsNone => Top == BorderLine.None && Right == BorderLine.None && Bottom == BorderLine.None && Left == BorderLine.None;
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
        public static readonly ElementOptions Default = new ElementOptions(false, false, false, 0, true, Conditionals.None);

        public ElementOptions(bool suppress, bool suppressIfDuplicated, bool canGrow, int maxLines, bool keepTogether, Conditionals conditionals)
        {
            Suppress = suppress;
            SuppressIfDuplicated = suppressIfDuplicated;
            CanGrow = canGrow;
            MaxLines = maxLines;
            KeepTogether = keepTogether;
            Conditionals = conditionals;
        }

        public bool Suppress { get; }
        public bool SuppressIfDuplicated { get; }
        public bool CanGrow { get; }

        /// <summary>0 = no limit.</summary>
        public int MaxLines { get; }

        /// <summary>Crystal's "Keep Object Together" (AD19 rule 6); true by default, as in Crystal.</summary>
        public bool KeepTogether { get; }

        public Conditionals Conditionals { get; }
    }

    /// <summary>Effective font and paragraph properties of an element, after styles are resolved.</summary>
    public sealed class TextStyle
    {
        public static readonly TextStyle Default = new TextStyle("Arial", 10, false, false, false, false, "#000000", null, TextAlign.Left, VerticalAlign.Top, null);

        public TextStyle(string font, double size, bool bold, bool italic, bool underline, bool strike, string color, string? backColor,
            TextAlign align, VerticalAlign verticalAlign, string? format)
        {
            Font = font;
            Size = size;
            Bold = bold;
            Italic = italic;
            Underline = underline;
            Strike = strike;
            Color = color;
            BackColor = backColor;
            Align = align;
            VerticalAlign = verticalAlign;
            Format = format;
        }

        public string Font { get; }
        public double Size { get; }
        public bool Bold { get; }
        public bool Italic { get; }
        public bool Underline { get; }
        public bool Strike { get; }
        public string Color { get; }

        /// <summary>Background fill, or null for none.</summary>
        public string? BackColor { get; }

        public TextAlign Align { get; }
        public VerticalAlign VerticalAlign { get; }

        /// <summary>The style's default display format for fields, or null.</summary>
        public string? Format { get; }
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

    /// <summary>An element with a box (Text, Field, Box, Image, Subreport).</summary>
    public abstract class BoxedElement : ReportElement
    {
        private protected BoxedElement(string? name, SourceLocation location, ElementOptions options, double x, double y, double w, double h)
            : base(name, location, options)
        {
            X = x;
            Y = y;
            W = w;
            H = h;
        }

        public double X { get; }
        public double Y { get; }
        public double W { get; }
        public double H { get; }
    }

    /// <summary>An element with a box and text properties (Text, Field).</summary>
    public abstract class TextBoxElement : BoxedElement
    {
        private protected TextBoxElement(string? name, SourceLocation location, ElementOptions options, double x, double y, double w, double h,
            TextStyle style, Border border, Thickness padding, int rotation)
            : base(name, location, options, x, y, w, h)
        {
            Style = style;
            Border = border;
            Padding = padding;
            Rotation = rotation;
        }

        public TextStyle Style { get; }
        public Border Border { get; }
        public Thickness Padding { get; }

        /// <summary>0, 90 or 270 degrees, counter-clockwise.</summary>
        public int Rotation { get; }
    }

    /// <summary>Static text; braces are literal (Q33).</summary>
    public sealed class TextElement : TextBoxElement
    {
        public TextElement(string? name, SourceLocation location, ElementOptions options, double x, double y, double w, double h,
            TextStyle style, Border border, Thickness padding, int rotation, string text)
            : base(name, location, options, x, y, w, h, style, border, padding, rotation)
        {
            Text = text;
        }

        public string Text { get; }
    }

    /// <summary>A value: database field, parameter, special field or formula expression.</summary>
    public sealed class FieldElement : TextBoxElement
    {
        public FieldElement(string? name, SourceLocation location, ElementOptions options, double x, double y, double w, double h,
            TextStyle style, Border border, Thickness padding, int rotation, FormulaSource value, string? format, string? nullText, bool allowClipping = false)
            : base(name, location, options, x, y, w, h, style, border, padding, rotation)
        {
            Value = value;
            Format = format;
            NullText = nullText;
            AllowClipping = allowClipping;
        }

        public FormulaSource Value { get; }

        /// <summary>The effective display format (the element's, else its style's), or null for Crystal's default.</summary>
        public string? Format { get; }

        /// <summary>Printed when the value is null; null means empty.</summary>
        public string? NullText { get; }

        /// <summary>A number too wide for the field is cut off instead of printing as # (Crystal: "Allow Field Clipping", Q42).</summary>
        public bool AllowClipping { get; }
    }

    public sealed class LineElement : ReportElement
    {
        public LineElement(string? name, SourceLocation location, ElementOptions options, double x1, double y1, double x2, double y2,
            double width, string color, LineStyle style, string? toSection)
            : base(name, location, options)
        {
            X1 = x1;
            Y1 = y1;
            X2 = x2;
            Y2 = y2;
            Width = width;
            Color = color;
            Style = style;
            ToSection = toSection;
        }

        public double X1 { get; }
        public double Y1 { get; }
        public double X2 { get; }

        /// <summary>From the top of this section, or of <see cref="ToSection"/>.</summary>
        public double Y2 { get; }

        public double Width { get; }
        public string Color { get; }
        public LineStyle Style { get; }

        /// <summary>The section where a spanning line ends (Q11), or null.</summary>
        public string? ToSection { get; }
    }

    public sealed class BoxElement : BoxedElement
    {
        public BoxElement(string? name, SourceLocation location, ElementOptions options, double x, double y, double w, double h,
            double width, string color, LineStyle style, string? backColor, double cornerRadius, string? toSection)
            : base(name, location, options, x, y, w, h)
        {
            Width = width;
            Color = color;
            Style = style;
            BackColor = backColor;
            CornerRadius = cornerRadius;
            ToSection = toSection;
        }

        /// <summary>Border line width; 0 = no border.</summary>
        public double Width { get; }

        public string Color { get; }
        public LineStyle Style { get; }
        public string? BackColor { get; }
        public double CornerRadius { get; }

        /// <summary>The section of the bottom edge of a spanning box (Q11), or null; <see cref="BoxedElement.H"/> is then measured from its top.</summary>
        public string? ToSection { get; }
    }

    public sealed class ImageElement : BoxedElement
    {
        public ImageElement(string? name, SourceLocation location, ElementOptions options, double x, double y, double w, double h, string source, ImageFit fit)
            : base(name, location, options, x, y, w, h)
        {
            Source = source;
            Fit = fit;
        }

        /// <summary>The file, relative to the report's folder (validated, SR4010).</summary>
        public string Source { get; }

        public ImageFit Fit { get; }
    }

    /// <summary>Passes a parent value to a subreport parameter (spec §3.7).</summary>
    public sealed class SubreportLink
    {
        public SubreportLink(FormulaSource parentField, string parameter, FormulaSource? field, SourceLocation location)
        {
            ParentField = parentField;
            Parameter = parameter;
            Field = field;
            Location = location;
        }

        public FormulaSource ParentField { get; }
        public string Parameter { get; }

        /// <summary>The subreport field the parameter is compared with, or null.</summary>
        public FormulaSource? Field { get; }

        public SourceLocation Location { get; }
    }

    /// <summary>An in-place subreport (spec §3.7). Its body is a report of its own, with the parent's page, options and styles.</summary>
    public sealed class SubreportElement : BoxedElement
    {
        public SubreportElement(string name, SourceLocation location, ElementOptions options, double x, double y, double w, double h,
            bool suppressBlank, SubreportFetch fetch, IReadOnlyList<SubreportLink> links, ReportDefinition report, Border? border = null)
            : base(name, location, options, x, y, w, h)
        {
            SuppressBlank = suppressBlank;
            Fetch = fetch;
            Links = links;
            Report = report;
            Border = border ?? Border.None;
        }

        public bool SuppressBlank { get; }
        public SubreportFetch Fetch { get; }
        public IReadOnlyList<SubreportLink> Links { get; }
        public ReportDefinition Report { get; }
        public Border Border { get; }
    }

    /// <summary>Section flags (spec §3.3). Each can also be a conditional formula of the same name.</summary>
    public sealed class SectionOptions
    {
        public SectionOptions(
            bool suppress, bool keepTogether, bool areaKeepTogether, bool suppressBlank, bool newPageBefore, bool newPageAfter,
            bool resetPageNumberAfter, bool printAtBottomOfPage, bool repeatOnNewPage, bool underlay, string? backColor, Conditionals conditionals)
        {
            Suppress = suppress;
            KeepTogether = keepTogether;
            AreaKeepTogether = areaKeepTogether;
            SuppressBlank = suppressBlank;
            NewPageBefore = newPageBefore;
            NewPageAfter = newPageAfter;
            ResetPageNumberAfter = resetPageNumberAfter;
            PrintAtBottomOfPage = printAtBottomOfPage;
            RepeatOnNewPage = repeatOnNewPage;
            Underlay = underlay;
            BackColor = backColor;
            Conditionals = conditionals;
        }

        public bool Suppress { get; }
        public bool KeepTogether { get; }

        /// <summary>Keeps the subsections of one instance of this section kind together (AD31).</summary>
        public bool AreaKeepTogether { get; }

        public bool SuppressBlank { get; }
        public bool NewPageBefore { get; }
        public bool NewPageAfter { get; }
        public bool ResetPageNumberAfter { get; }
        public bool PrintAtBottomOfPage { get; }

        /// <summary>Group headers: "Repeat Group Header On Each Page".</summary>
        public bool RepeatOnNewPage { get; }

        public bool Underlay { get; }
        public string? BackColor { get; }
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
        public GroupDefinition(string name, FormulaSource on, bool descending, bool keepTogether, SourceLocation location)
        {
            Name = name;
            On = on;
            Descending = descending;
            KeepTogether = keepTogether;
            Location = location;
        }

        public string Name { get; }
        public FormulaSource On { get; }
        public bool Descending { get; }

        /// <summary>"Keep Group Together" (AD31).</summary>
        public bool KeepTogether { get; }

        public SourceLocation Location { get; }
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

        /// <summary>The width between the left and right margins.</summary>
        public double BodyWidth => Width - MarginLeft - MarginRight;
    }

    public sealed class ReportOptions
    {
        public static readonly ReportOptions Default = new ReportOptions(false, false, false);

        public ReportOptions(bool caseInsensitiveStrings, bool convertNullToDefault, bool convertOtherNullsToDefault, bool suppressIfNoRecords = false)
        {
            SuppressIfNoRecords = suppressIfNoRecords;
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

        /// <summary>No pages when the main report has no rows (Crystal: "Suppress Printing If No Records", Q43, AD46).</summary>
        public bool SuppressIfNoRecords { get; }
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

    /// <summary>A named summary (spec §3.5), referenced as {#name}; computed in the data phase.</summary>
    public sealed class SummaryDefinition
    {
        public SummaryDefinition(string name, AggregateFunction function, FormulaSource of, string? group, SourceLocation location)
        {
            Name = name;
            Function = function;
            Of = of;
            Group = group;
            Location = location;
        }

        public string Name { get; }
        public AggregateFunction Function { get; }
        public FormulaSource Of { get; }

        /// <summary>The group of a group-scoped summary; null for scope="report".</summary>
        public string? Group { get; }

        public SourceLocation Location { get; }
    }

    /// <summary>A running total (spec §3.5): evaluated per record in print order.</summary>
    public sealed class RunningTotalDefinition
    {
        public RunningTotalDefinition(
            string name, AggregateFunction function, FormulaSource of,
            RunningTotalCondition evaluate, FormulaSource? evaluateArgument, string? evaluateGroup,
            RunningTotalCondition reset, FormulaSource? resetArgument, string? resetGroup, SourceLocation location)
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
            Location = location;
        }

        public string Name { get; }
        public AggregateFunction Function { get; }
        public FormulaSource Of { get; }
        public RunningTotalCondition Evaluate { get; }

        /// <summary>The field for <see cref="RunningTotalCondition.Change"/>, the formula for <see cref="RunningTotalCondition.Formula"/>.</summary>
        public FormulaSource? EvaluateArgument { get; }

        public string? EvaluateGroup { get; }
        public RunningTotalCondition Reset { get; }
        public FormulaSource? ResetArgument { get; }
        public string? ResetGroup { get; }
        public SourceLocation Location { get; }
    }

    /// <summary>An immutable, loaded report definition (architecture §4). Also the body of a subreport.</summary>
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
            IReadOnlyList<SummaryDefinition> summaries,
            IReadOnlyList<RunningTotalDefinition> runningTotals,
            FormulaSource? recordSelection,
            IReadOnlyList<GroupDefinition> groups,
            IReadOnlyList<SortDefinition> sort,
            IReadOnlyList<SectionDefinition> sections,
            bool isSubreport,
            SampleData? sampleData = null)
        {
            SampleData = sampleData;
            Name = name;
            FilePath = filePath;
            Culture = culture;
            Page = page;
            Options = options;
            Data = data;
            Parameters = parameters;
            Formulas = formulas;
            Summaries = summaries;
            RunningTotals = runningTotals;
            RecordSelection = recordSelection;
            Groups = groups;
            Sort = sort;
            Sections = sections;
            IsSubreport = isSubreport;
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
        public IReadOnlyList<SummaryDefinition> Summaries { get; }
        public IReadOnlyList<RunningTotalDefinition> RunningTotals { get; }
        public FormulaSource? RecordSelection { get; }
        public IReadOnlyList<GroupDefinition> Groups { get; }
        public IReadOnlyList<SortDefinition> Sort { get; }
        public IReadOnlyList<SectionDefinition> Sections { get; }

        /// <summary>True for the body of a <see cref="SubreportElement"/>.</summary>
        public bool IsSubreport { get; }

        /// <summary>The rows of <c>&lt;SampleData&gt;</c> for trying the report without a database (spec C8), or null. Only the CLI uses them.</summary>
        public SampleData? SampleData { get; }
    }

    /// <summary>
    /// Inline rows of a report or subreport (<c>&lt;SampleData&gt;</c>, spec C8): JSON or CSV text in the format of a data
    /// file. The CLI renders with them when no other data is given; host applications never use them.
    /// </summary>
    public sealed class SampleData
    {
        public SampleData(bool csv, string text, SourceLocation location)
        {
            IsCsv = csv;
            Text = text;
            Location = location;
        }

        /// <summary>CSV with a header line; else a JSON array of objects.</summary>
        public bool IsCsv { get; }

        public string Text { get; }
        public SourceLocation Location { get; }

        /// <summary>The rows; throws <see cref="ReportException"/> (SR3022) when the text is malformed.</summary>
        public RowSource ToRowSource() => IsCsv ? RowSource.FromCsv(Text) : RowSource.FromJson(Text);
    }
}
