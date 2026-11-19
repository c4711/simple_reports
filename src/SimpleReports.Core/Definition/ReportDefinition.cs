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
        private protected ReportElement(string? name, SourceLocation location)
        {
            Name = name;
            Location = location;
        }

        public string? Name { get; }
        public SourceLocation Location { get; }
    }

    /// <summary>An element with a box and text properties (Text, Field).</summary>
    public abstract class TextBoxElement : ReportElement
    {
        private protected TextBoxElement(string? name, SourceLocation location, double x, double y, double w, double h, TextStyle style)
            : base(name, location)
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
        public TextElement(string? name, SourceLocation location, double x, double y, double w, double h, TextStyle style, string text)
            : base(name, location, x, y, w, h, style)
        {
            Text = text;
        }

        public string Text { get; }
    }

    /// <summary>A value: database field, parameter, special field or formula expression.</summary>
    public sealed class FieldElement : TextBoxElement
    {
        public FieldElement(string? name, SourceLocation location, double x, double y, double w, double h, TextStyle style, FormulaSource value, string? format)
            : base(name, location, x, y, w, h, style)
        {
            Value = value;
            Format = format;
        }

        public FormulaSource Value { get; }
        public string? Format { get; }
    }

    public sealed class LineElement : ReportElement
    {
        public LineElement(string? name, SourceLocation location, double x1, double y1, double x2, double y2, double width, string color, LineStyle style)
            : base(name, location)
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

    public sealed class SectionDefinition
    {
        public SectionDefinition(SectionKind kind, string name, string? group, double height, bool suppress, IReadOnlyList<ReportElement> elements, SourceLocation location)
        {
            Kind = kind;
            Name = name;
            Group = group;
            Height = height;
            Suppress = suppress;
            Elements = elements;
            Location = location;
        }

        public SectionKind Kind { get; }
        public string Name { get; }

        /// <summary>The group name for group headers and footers.</summary>
        public string? Group { get; }

        public double Height { get; }
        public bool Suppress { get; }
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
        public ReportOptions(bool caseInsensitiveStrings)
        {
            CaseInsensitiveStrings = caseInsensitiveStrings;
        }

        /// <summary>Crystal: "Database Server is Case-Insensitive" (Q31).</summary>
        public bool CaseInsensitiveStrings { get; }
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
        public FormulaSource? RecordSelection { get; }
        public IReadOnlyList<GroupDefinition> Groups { get; }
        public IReadOnlyList<SortDefinition> Sort { get; }
        public IReadOnlyList<SectionDefinition> Sections { get; }
    }
}
