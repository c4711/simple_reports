using System.Collections.Generic;

namespace SimpleReports.PageModel
{
    /// <summary>
    /// The Page Model (architecture Appendix A, version 1.2): positioned primitives in pt, origin at
    /// the top-left page corner, y downward. Renderers draw it and never measure or wrap.
    /// </summary>
    public sealed class PageModelDocument
    {
        public const string CurrentVersion = "1.2";

        public PageModelDocument(string report, IReadOnlyList<FontEntry> fonts, IReadOnlyList<Page> pages)
            : this(report, fonts, System.Array.Empty<ImageEntry>(), pages)
        {
        }

        public PageModelDocument(string report, IReadOnlyList<FontEntry> fonts, IReadOnlyList<ImageEntry> images, IReadOnlyList<Page> pages)
            : this(CurrentVersion, report, fonts, images, pages)
        {
        }

        /// <param name="version">The contract version, <c>major.minor</c>; <see cref="PageModelJsonReader"/> keeps the version it read.</param>
        public PageModelDocument(string version, string report, IReadOnlyList<FontEntry> fonts, IReadOnlyList<ImageEntry> images, IReadOnlyList<Page> pages)
        {
            Version = version ?? throw new System.ArgumentNullException(nameof(version));
            Report = report;
            Fonts = fonts;
            Images = images;
            Pages = pages;
        }

        /// <summary>The contract version, <c>major.minor</c> (Appendix A.4).</summary>
        public string Version { get; }
        public string Report { get; }
        public IReadOnlyList<FontEntry> Fonts { get; }

        /// <summary>The image files the pages refer to; serialized only when there are any.</summary>
        public IReadOnlyList<ImageEntry> Images { get; }

        public IReadOnlyList<Page> Pages { get; }
    }

    /// <summary>An image file (Appendix A.2). Renderers load it from <see cref="Path"/>; only its file name is serialized.</summary>
    public sealed class ImageEntry
    {
        public ImageEntry(string id, string path, string hash, int pixelWidth, int pixelHeight)
        {
            Id = id;
            Path = path;
            Hash = hash;
            PixelWidth = pixelWidth;
            PixelHeight = pixelHeight;
        }

        public string Id { get; }
        public string Path { get; }
        public string Hash { get; }
        public int PixelWidth { get; }
        public int PixelHeight { get; }
    }

    public sealed class FontEntry
    {
        public FontEntry(string id, string family, bool bold, bool italic, string path, string hash)
            : this(id, family, bold, italic, path, 0, hash)
        {
        }

        /// <param name="index">The face in a font collection (TTC); 0 for a single font.</param>
        public FontEntry(string id, string family, bool bold, bool italic, string path, int index, string hash)
        {
            Index = index;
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

        /// <summary>The face in a font collection (TTC); 0 for a single font. Serialized only when not 0 (contract 1.2).</summary>
        public int Index { get; }

        public string Hash { get; }
    }

    public sealed class Page
    {
        public Page(int number, int logicalNumber, double width, double height, bool landscape, IReadOnlyList<PageItem> items)
            : this(number, logicalNumber, width, height, landscape, items, System.Array.Empty<ElementFrame>())
        {
        }

        public Page(int number, int logicalNumber, double width, double height, bool landscape, IReadOnlyList<PageItem> items, IReadOnlyList<ElementFrame> frames)
        {
            Number = number;
            LogicalNumber = logicalNumber;
            Width = width;
            Height = height;
            Landscape = landscape;
            Items = items;
            Frames = frames;
        }

        public int Number { get; }
        public int LogicalNumber { get; }
        public double Width { get; }
        public double Height { get; }
        public bool Landscape { get; }
        public IReadOnlyList<PageItem> Items { get; }

        /// <summary>
        /// The boxes of the elements and sections on this page as laid out, for overlays (<c>sr render --overlay</c>);
        /// empty unless the render asked for them (<see cref="Processing.RenderRequest.ElementFrames"/>). Dev tooling:
        /// not part of the Page Model contract, never serialized, ignored by renderers.
        /// </summary>
        public IReadOnlyList<ElementFrame> Frames { get; }
    }

    /// <summary>
    /// The box of an element or section fragment on a page (pt, origin at the top-left page corner). A growing element or
    /// a section split across pages has one frame per page.
    /// </summary>
    public sealed class ElementFrame
    {
        public ElementFrame(double x, double y, double w, double h, string source)
        {
            X = x;
            Y = y;
            W = w;
            H = h;
            Source = source;
        }

        public double X { get; }
        public double Y { get; }
        public double W { get; }
        public double H { get; }

        /// <summary>
        /// <c>section:Details</c> for a section, <c>section:Details/elem:Amount</c> for an element; in a subreport prefixed
        /// with <c>subreport:Lines/</c>.
        /// </summary>
        public string Source { get; }

        /// <summary>True for a section's frame, false for an element's.</summary>
        public bool IsSection => Source.IndexOf("/elem:", System.StringComparison.Ordinal) < 0;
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
            : this(x, baseline, font, size, color, text, width, underline, false, clip, source)
        {
        }

        public TextItem(double x, double baseline, string font, double size, string color, string text, double width, bool underline, bool strike, Rect? clip, string? source)
            : base(source)
        {
            Strike = strike;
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
        public bool Strike { get; }
        public Rect? Clip { get; }
    }

    /// <summary>A rectangle: a box element, a fill (section or element background) or both (Appendix A.3).</summary>
    public sealed class RectItem : PageItem
    {
        public RectItem(double x, double y, double w, double h, string? stroke, double strokeWidth, string strokeStyle, string? fill, double radius, string? source)
            : base(source)
        {
            X = x;
            Y = y;
            W = w;
            H = h;
            Stroke = stroke;
            StrokeWidth = strokeWidth;
            StrokeStyle = strokeStyle;
            Fill = fill;
            Radius = radius;
        }

        public double X { get; }
        public double Y { get; }
        public double W { get; }
        public double H { get; }

        /// <summary>Outline color, or null for none.</summary>
        public string? Stroke { get; }

        public double StrokeWidth { get; }

        /// <summary><c>solid</c>, <c>dash</c> or <c>dot</c>.</summary>
        public string StrokeStyle { get; }

        /// <summary>Fill color, or null for none.</summary>
        public string? Fill { get; }

        public double Radius { get; }
    }

    /// <summary>An image drawn into a box; the fit mode is already resolved into the box (Appendix A.3).</summary>
    public sealed class ImageItem : PageItem
    {
        public ImageItem(double x, double y, double w, double h, string image, string fit, Rect? clip, string? source)
            : base(source)
        {
            X = x;
            Y = y;
            W = w;
            H = h;
            Image = image;
            Fit = fit;
            Clip = clip;
        }

        public double X { get; }
        public double Y { get; }
        public double W { get; }
        public double H { get; }

        /// <summary>Image id in <see cref="PageModelDocument.Images"/>.</summary>
        public string Image { get; }

        /// <summary><c>stretch</c>, <c>contain</c> or <c>none</c>.</summary>
        public string Fit { get; }

        /// <summary>The element's box when the image is larger than it (fit none), else null.</summary>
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
