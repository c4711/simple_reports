using System.Collections.Generic;

namespace SimpleReports.PageModel
{
    /// <summary>
    /// The Page Model (architecture Appendix A, version 1.0): positioned primitives in pt, origin at
    /// the top-left page corner, y downward. Renderers draw it and never measure or wrap.
    /// </summary>
    public sealed class PageModelDocument
    {
        public const string CurrentVersion = "1.0";

        public PageModelDocument(string report, IReadOnlyList<FontEntry> fonts, IReadOnlyList<Page> pages)
        {
            Report = report;
            Fonts = fonts;
            Pages = pages;
        }

        public string Version => CurrentVersion;
        public string Report { get; }
        public IReadOnlyList<FontEntry> Fonts { get; }
        public IReadOnlyList<Page> Pages { get; }
    }

    public sealed class FontEntry
    {
        public FontEntry(string id, string family, bool bold, bool italic, string path, string hash)
        {
            Id = id;
            Family = family;
            Bold = bold;
            Italic = italic;
            Path = path;
            Hash = hash;
        }

        public string Id { get; }
        public string Family { get; }
        public bool Bold { get; }
        public bool Italic { get; }

        /// <summary>Full path of the font file; only its file name is serialized.</summary>
        public string Path { get; }

        public string Hash { get; }
    }

    public sealed class Page
    {
        public Page(int number, int logicalNumber, double width, double height, bool landscape, IReadOnlyList<PageItem> items)
        {
            Number = number;
            LogicalNumber = logicalNumber;
            Width = width;
            Height = height;
            Landscape = landscape;
            Items = items;
        }

        public int Number { get; }
        public int LogicalNumber { get; }
        public double Width { get; }
        public double Height { get; }
        public bool Landscape { get; }
        public IReadOnlyList<PageItem> Items { get; }
    }

    public abstract class PageItem
    {
        private protected PageItem(string? source)
        {
            Source = source;
        }

        /// <summary>Origin for diagnostics and overlays, e.g. <c>section:Details/elem:Amount</c>. Renderers ignore it.</summary>
        public string? Source { get; }
    }

    /// <summary>One pre-broken line of text. <see cref="X"/> is the line start after alignment.</summary>
    public sealed class TextItem : PageItem
    {
        public TextItem(double x, double baseline, string font, double size, string color, string text, double width, bool underline, Rect? clip, string? source)
            : base(source)
        {
            X = x;
            Baseline = baseline;
            Font = font;
            Size = size;
            Color = color;
            Text = text;
            Width = width;
            Underline = underline;
            Clip = clip;
        }

        public double X { get; }
        public double Baseline { get; }

        /// <summary>Font id in <see cref="PageModelDocument.Fonts"/>.</summary>
        public string Font { get; }

        public double Size { get; }
        public string Color { get; }
        public string Text { get; }

        /// <summary>The measured advance width.</summary>
        public double Width { get; }

        public bool Underline { get; }
        public Rect? Clip { get; }
    }

    public sealed class LineItem : PageItem
    {
        public LineItem(double x1, double y1, double x2, double y2, double width, string color, string style, string? source)
            : base(source)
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

        /// <summary><c>solid</c>, <c>dash</c> or <c>dot</c>.</summary>
        public string Style { get; }
    }

    public sealed class Rect
    {
        public Rect(double x, double y, double w, double h)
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
}
