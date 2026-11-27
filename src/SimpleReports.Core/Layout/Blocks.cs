using System;
using System.Collections.Generic;
using System.Linq;
using SimpleReports.Definition;
using SimpleReports.Engine;

namespace SimpleReports.Layout
{
    // The block model of AD19 (architecture §8.3): a section instance measured once into a block of fixed pieces and
    // growing flows, relative to the block's top left (x from the left margin). The paginator places blocks and splits
    // them across pages (Splitter); renderers never see blocks, only the Page Model they become.

    /// <summary>Drawing order inside one placed block: fills and images, then text, then strokes, then placeholders.</summary>
    internal enum Layer
    {
        Fill = 0,
        Text = 1,
        Stroke = 2,
        Placeholder = 3,

        /// <summary>Element and section frames for overlays (<see cref="PFrame"/>); never drawn.</summary>
        Frame = 4,
    }

    /// <summary>A drawing primitive relative to its container's origin. <see cref="Seq"/> is the element order.</summary>
    internal abstract class Prim
    {
        private protected Prim(int seq, string source)
        {
            Seq = seq;
            Source = source;
        }

        public int Seq { get; }
        public string Source { get; }
        public abstract Layer Layer { get; }
    }

    internal sealed class PText : Prim
    {
        public PText(int seq, string source, double x, double baseline, string font, TextStyle style, string text, double width, ClipBox? clip)
            : base(seq, source)
        {
            X = x;
            Baseline = baseline;
            Font = font;
            Style = style;
            Text = text;
            Width = width;
            Clip = clip;
        }

        public double X { get; }
        public double Baseline { get; }
        public string Font { get; }
        public TextStyle Style { get; }
        public string Text { get; }
        public double Width { get; }
        public ClipBox? Clip { get; }
        public override Layer Layer => Layer.Text;
    }

    internal sealed class PLine : Prim
    {
        public PLine(int seq, string source, double x1, double y1, double x2, double y2, double width, string color, LineStyle style)
            : base(seq, source)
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
        public override Layer Layer => Layer.Stroke;
    }

    /// <summary>A rectangle: a fill (layer Fill) or an outline (layer Stroke); a box with both is two prims.</summary>
    internal sealed class PRect : Prim
    {
        public PRect(int seq, string source, double x, double y, double w, double h, string? stroke, double strokeWidth, LineStyle strokeStyle,
            string? fill, double radius)
            : base(seq, source)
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
        public string? Stroke { get; }
        public double StrokeWidth { get; }
        public LineStyle StrokeStyle { get; }
        public string? Fill { get; }
        public double Radius { get; }
        public override Layer Layer => Stroke == null ? Layer.Fill : Layer.Stroke;
    }

    internal sealed class PImage : Prim
    {
        public PImage(int seq, string source, double x, double y, double w, double h, string image, string fit, ClipBox? clip)
            : base(seq, source)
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
        public string Image { get; }
        public string Fit { get; }
        public ClipBox? Clip { get; }
        public override Layer Layer => Layer.Fill;
    }

    /// <summary>
    /// The box of an element or section fragment as laid out, for overlays (<c>sr render --overlay</c>). Made only when
    /// the render asks for frames; it becomes a <see cref="PageModel.ElementFrame"/>, never a page item.
    /// </summary>
    internal sealed class PFrame : Prim
    {
        public PFrame(int seq, string source, double x, double y, double w, double h)
            : base(seq, source)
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
        public override Layer Layer => Layer.Frame;
    }

    /// <summary>A field whose text waits for the page count (architecture §8.4).</summary>
    internal sealed class PPlaceholder : Prim
    {
        public PPlaceholder(int seq, string source, FieldElement field, TextStyle style, Records records, int row)
            : base(seq, source)
        {
            Field = field;
            Style = style;
            Records = records;
            Row = row;
        }

        public FieldElement Field { get; }
        public TextStyle Style { get; }
        public Records Records { get; }
        public int Row { get; }
        public override Layer Layer => Layer.Placeholder;
    }

    /// <summary>A clip rectangle relative to the container's origin.</summary>
    internal sealed class ClipBox
    {
        public ClipBox(double x, double y, double w, double h)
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

    /// <summary>
    /// A fixed element (AD19 rule 3): it is never split; its extent decides whether a cut leaves it above, below or
    /// straddling. <see cref="DY"/> moves it when the piece continues on another page.
    /// </summary>
    internal sealed class Piece
    {
        public Piece(double top, double bottom, List<Prim> prims, double dy = 0)
        {
            Top = top;
            Bottom = bottom;
            Prims = prims;
            DY = dy;
        }

        /// <summary>Extent relative to the block's top (after <see cref="DY"/>).</summary>
        public double Top { get; }

        public double Bottom { get; }

        /// <summary>Prims are relative to the original section top; DY is added when placing.</summary>
        public double DY { get; }

        public List<Prim> Prims { get; }

        public Piece Shift(double dy) => new Piece(Top + dy, Bottom + dy, Prims, DY + dy);
    }

    /// <summary>
    /// A growing element (AD19 rule 1): a canGrow text (one row per line) or a subreport (one row per section of its
    /// instance). It keeps as many whole rows on a page as fit; the rest continues at the top of the next page's body.
    /// </summary>
    internal sealed class Flow
    {
        public Flow(ReportElement element, double top, double minHeight, List<Row> rows, bool keepTogether, double gap,
            Func<int, double, double, List<Prim>>? decor, bool first = true)
        {
            Element = element;
            Top = top;
            MinHeight = minHeight;
            Rows = rows;
            KeepTogether = keepTogether;
            Gap = gap;
            Decor = decor;
            First = first;
        }

        public ReportElement Element { get; }

        /// <summary>Where the first row starts, relative to the block's top.</summary>
        public double Top { get; }

        /// <summary>The element's design height: the first fragment is at least this tall.</summary>
        public double MinHeight { get; }

        public List<Row> Rows { get; }

        /// <summary>Crystal's "Keep Object Together" (AD19 rule 6).</summary>
        public bool KeepTogether { get; }

        /// <summary>Space above and below a continuation (a subreport's, measured in WP8 case w05).</summary>
        public double Gap { get; }

        /// <summary>Background and border of one fragment: (seq, top, height) → prims relative to the block's top.</summary>
        public Func<int, double, double, List<Prim>>? Decor { get; }

        /// <summary>The fragment that holds the element's first row (its design height applies).</summary>
        public bool First { get; }

        public double RowsHeight => Rows.Sum(r => r.Height);

        /// <summary>The fragment's height: at least the design height on the first fragment.</summary>
        public double Height => First ? Math.Max(MinHeight, RowsHeight) : RowsHeight + 2 * Gap;

        /// <summary>The element order of the flow's decoration.</summary>
        public int Seq { get; set; }

        public Flow With(double top, List<Row> rows, bool first) => new Flow(Element, top, MinHeight, rows, KeepTogether, Gap, Decor, first) { Seq = Seq };
    }

    /// <summary>One row of a flow: a line of text (prims relative to the row's top) or a section of a subreport.</summary>
    internal sealed class Row
    {
        public Row(double height, List<Prim> prims)
        {
            Height = height;
            Prims = prims;
        }

        public Row(Block inner, double dx)
        {
            Inner = inner;
            DX = dx;
            Height = inner.Height;
            Prims = new List<Prim>();
        }

        public double Height { get; }
        public List<Prim> Prims { get; }

        /// <summary>Where the row was laid out, relative to the block's top: its prims are relative to the same origin.</summary>
        public double Origin { get; set; }

        /// <summary>A subreport's section; laid out at <see cref="DX"/> from the parent's left edge.</summary>
        public Block? Inner { get; }

        public double DX { get; }
    }

    /// <summary>A measured section instance (AD19).</summary>
    internal sealed class Block
    {
        public Block(SectionDefinition? section, double designHeight)
        {
            Section = section;
            DesignHeight = designHeight;
        }

        public SectionDefinition? Section { get; }

        /// <summary>The section's origin for frames, e.g. <c>section:Details</c> or <c>subreport:Lines/section:Details</c>.</summary>
        public string? Source { get; set; }

        /// <summary>The section's height in the design (keepTogether is checked against it, AD19 rule 6).</summary>
        public double DesignHeight { get; }

        /// <summary>The height the block occupies: design height plus the growth of its flows.</summary>
        public double Height { get; set; }

        public bool KeepTogether { get; set; }

        public List<Piece> Pieces { get; } = new List<Piece>();
        public List<Flow> Flows { get; } = new List<Flow>();

        /// <summary>The section background (layer Fill, full body width), drawn for every fragment.</summary>
        public string? BackColor { get; set; }

        public int BackSeq { get; set; }

        public bool HasContent { get; set; }

        /// <summary>Lines and boxes count as content for "suppress blank section" too (S3).</summary>
        public bool HasStrokes { get; set; }

        public bool IsBlank => !HasContent && !HasStrokes;

        /// <summary>Values of "suppress if duplicated" fields, remembered once the block is placed.</summary>
        public Dictionary<ReportElement, string> Duplicates { get; } = new Dictionary<ReportElement, string>();

        /// <summary>Lines and boxes that span to a later section (Q11): started when the block is placed.</summary>
        public List<SpanStart> Spans { get; } = new List<SpanStart>();

        public Block Shell(double height)
        {
            var b = new Block(Section, DesignHeight) { Height = height, KeepTogether = KeepTogether, BackColor = BackColor, BackSeq = BackSeq, Source = Source };
            b.HasContent = HasContent;
            b.HasStrokes = HasStrokes;
            return b;
        }

        /// <summary>The whole block moved by <paramref name="dy"/> (a section that moves to the next page, AD19 rule 3c).</summary>
        public Block Shifted(double dy)
        {
            Block b = Shell(Height + dy);
            foreach (Piece p in Pieces) b.Pieces.Add(p.Shift(dy));
            foreach (Flow f in Flows) b.Flows.Add(f.With(f.Top + dy, f.Rows, f.First));
            foreach (var d in Duplicates) b.Duplicates[d.Key] = d.Value;
            foreach (SpanStart s in Spans) b.Spans.Add(s.Shift(dy));
            return b;
        }
    }

    /// <summary>A line or box with <c>toSection</c>, started in a placed block (relative to the block's top).</summary>
    internal sealed class SpanStart
    {
        public SpanStart(ReportElement element, string target, Records records, int seq, string source, double x, double y, double x2, double endOffset)
        {
            Element = element;
            Target = target;
            Records = records;
            Seq = seq;
            Source = source;
            X = x;
            Y = y;
            X2 = x2;
            EndOffset = endOffset;
        }

        public ReportElement Element { get; }
        public string Target { get; }
        public Records Records { get; }
        public int Seq { get; }
        public string Source { get; }

        /// <summary>Line: start x; box: left edge.</summary>
        public double X { get; }

        /// <summary>Start y relative to the block's top.</summary>
        public double Y { get; }

        /// <summary>Line: end x; box: right edge.</summary>
        public double X2 { get; }

        /// <summary>The end's offset from the top of the target section.</summary>
        public double EndOffset { get; }

        public SpanStart Shift(double dy) => new SpanStart(Element, Target, Records, Seq, Source, X, Y + dy, X2, EndOffset);
    }
}
