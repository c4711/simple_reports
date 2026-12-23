using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.Engine;
using SimpleReports.Expressions;
using SimpleReports.Fonts;
using SimpleReports.PageModel;

namespace SimpleReports.Layout
{
    /// <summary>
    /// The state one layout pass shares between the block builder and the paginator: the font and image registries of
    /// the Page Model, the values of "suppress if duplicated" fields, the page the blocks are built for, and whether a
    /// formula failed.
    /// </summary>
    internal sealed class LayoutContext
    {
        private readonly Dictionary<string, FontEntry> _fontByPath = new Dictionary<string, FontEntry>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<TextStyle, FontFace?> _faceByStyle = new Dictionary<TextStyle, FontFace?>();
        private readonly Dictionary<string, (ImageEntry Entry, ImageInfo Info)?> _imageByPath =
            new Dictionary<string, (ImageEntry, ImageInfo)?>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<(ReportElement, string)> _warned = new HashSet<(ReportElement, string)>();

        public LayoutContext(ReportDefinition definition, ReportRun run, FontResolver fonts, DiagnosticBag diagnostics)
        {
            Definition = definition;
            Run = run;
            Fonts = fonts;
            Diagnostics = diagnostics;
        }

        public ReportDefinition Definition { get; }
        public ReportRun Run { get; }
        public FontResolver Fonts { get; }
        public DiagnosticBag Diagnostics { get; }

        public List<FontEntry> FontEntries { get; } = new List<FontEntry>();
        public List<ImageEntry> ImageEntries { get; } = new List<ImageEntry>();

        /// <summary>The last printed value of every "suppress if duplicated" field (S3: restarts on each page).</summary>
        public Dictionary<ReportElement, string> LastValue { get; } = new Dictionary<ReportElement, string>();

        /// <summary>The logical page number blocks are built for.</summary>
        public int PageNumber { get; set; } = 1;

        /// <summary>TotalPageCount for formulas evaluated during layout: from the previous pass, 0 in the first (§8.4).</summary>
        public int TotalPages { get; set; }

        public bool Failed { get; set; }

        /// <summary>Record the box of every element and section fragment (<see cref="PFrame"/>) for overlays.</summary>
        public bool Frames { get; set; }

        private int _seq;

        public int NextSeq() => ++_seq;

        public EvalContext Context(Records records, int row) => records.Context(row, PageNumber, TotalPages);

        public FontFace? Face(TextStyle style, SourceLocation location)
        {
            if (!_faceByStyle.TryGetValue(style, out FontFace? face))
            {
                face = Fonts.Resolve(style.Font, style.Bold, style.Italic, location, Diagnostics);
                _faceByStyle.Add(style, face);
            }
            return face;
        }

        public string FontId(FontFace face)
        {
            string key = face.Path + "|" + face.Index.ToString(CultureInfo.InvariantCulture);
            if (!_fontByPath.TryGetValue(key, out FontEntry? entry))
            {
                entry = new FontEntry("f" + (FontEntries.Count + 1).ToString(CultureInfo.InvariantCulture), face.Family, face.Bold, face.Italic, face.Path, face.Index, face.Hash);
                FontEntries.Add(entry);
                _fontByPath.Add(key, entry);
            }
            return entry!.Id;
        }

        /// <summary>The image of an element, registered in the Page Model; null (SR4011, an error) when it cannot be read.</summary>
        public (ImageEntry Entry, ImageInfo Info)? Image(ImageElement element)
        {
            string folder = Path.GetDirectoryName(Path.GetFullPath(Definition.FilePath ?? ".")) ?? ".";
            string path = Path.GetFullPath(Path.Combine(folder, element.Source));
            if (_imageByPath.TryGetValue(path, out var known)) return known;
            ImageInfo? info = ImageInfo.Read(path, out string? error);
            (ImageEntry, ImageInfo)? result = null;
            if (info == null)
                Diagnostics.Error(DiagnosticCodes.ImageNotReadable, "Image '" + element.Source + "' " + error + ".", element.Location);
            else
            {
                var entry = new ImageEntry("i" + (ImageEntries.Count + 1).ToString(CultureInfo.InvariantCulture), path, info.Hash, info.PixelWidth, info.PixelHeight);
                ImageEntries.Add(entry);
                result = (entry, info);
            }
            _imageByPath.Add(path, result);
            return result;
        }

        /// <summary>Emits a warning once per element and code.</summary>
        public void WarnOnce(ReportElement element, string code, string message)
        {
            if (_warned.Add((element, code))) Diagnostics.Add(new Diagnostic(code, DiagnosticSeverity.Warning, message, element.Location));
        }
    }

    /// <summary>
    /// Measures section instances into blocks (AD19): text broken into lines, fixed elements as pieces, growing text and
    /// subreports as flows, conditional element properties applied. Positions are relative to the section's top left.
    /// </summary>
    internal sealed class BlockBuilder
    {
        private const double Epsilon = 0.001;

        /// <summary>The line pitch, in line heights, by which a fixed box counts the lines it shows (WP6 t06).</summary>
        private const double FixedLinePitch = 1.201;

        /// <summary>Width of a text element's or subreport's border lines (Crystal's single border measured 1.08 pt in w05).</summary>
        public const double BorderWidth = 1;

        private static readonly Regex ColorPattern = new Regex(@"\A#[0-9A-Fa-f]{6}\z", RegexOptions.CultureInvariant);

        private readonly LayoutContext _ctx;
        private readonly Dictionary<(TextStyle, string, bool, bool, bool, bool, string?), TextStyle> _derivedStyles =
            new Dictionary<(TextStyle, string, bool, bool, bool, bool, string?), TextStyle>();

        public BlockBuilder(LayoutContext context)
        {
            _ctx = context;
        }

        /// <summary>A section property: as the band processor resolved it, or evaluated now when it depends on the page.</summary>
        public bool Flag(SectionInstance instance, SectionFlag flag) =>
            instance.Resolved(flag) ?? instance.Records.Flag(instance.Section, flag, _ctx.Context(instance.Records, instance.Row));

        public Block Build(SectionInstance instance)
        {
            Block block = Build(instance.Section, instance.Records, instance.Row);
            block.KeepTogether = Flag(instance, SectionFlag.KeepTogether);
            return block;
        }

        public Block Build(SectionDefinition section, Records records, int row)
        {
            var block = new Block(section, section.Height);
            if (_ctx.Frames)
                block.Source = (records.Report.Definition.IsSubreport ? "subreport:" + records.Report.Definition.Name + "/" : "") + "section:" + section.Name;
            EvalContext context = _ctx.Context(records, row);
            block.BackSeq = _ctx.NextSeq();
            block.BackColor = Color(section.Options.Conditionals.Get("backColor"), section.Options.BackColor, records, context);
            // A growing text ends the section at its last line when it reaches below the design height: the design space
            // under it is not kept (WP6 t02, t03; WP8 w12: 102 of 102 sections). So does a subreport, with a gap (WP26.2 v1–v6).
            double bottom = section.Height;
            foreach (ReportElement element in section.Elements)
            {
                if (Suppressed(element.Options.Suppress, element.Options.Conditionals.Get("suppress"), records, context)) continue;
                string source = Source(records, section, element);
                switch (element)
                {
                    case TextElement text:
                        block.HasContent = true;   // also without a visible character (bl_details, bl_details2)
                        bottom = Math.Max(bottom, Text(block, text, Style(text, records, context), text.Text, source));
                        break;

                    case FieldElement field:
                        bottom = Math.Max(bottom, Field(block, section, field, records, row, context, source));
                        break;

                    case LineElement line:
                        {
                            string color = Color(line.Options.Conditionals.Get("color"), line.Color, records, context) ?? line.Color;
                            int seq = _ctx.NextSeq();
                            if (line.ToSection != null)
                            {
                                block.Spans.Add(new SpanStart(line, line.ToSection, records, seq, source, line.X1, line.Y1, line.X2, line.Y2));
                                break;
                            }
                            var prim = new PLine(seq, source, line.X1, line.Y1, line.X2, line.Y2, line.Width, color, line.Style);
                            var prims = new List<Prim> { prim };
                            Frame(prims, seq, source, Math.Min(line.X1, line.X2), Math.Min(line.Y1, line.Y2), Math.Abs(line.X2 - line.X1), Math.Abs(line.Y2 - line.Y1));
                            block.Pieces.Add(Piece.Strokes(Math.Min(line.Y1, line.Y2), Math.Max(line.Y1, line.Y2), prims));
                            break;
                        }

                    case BoxElement box:
                        {
                            int seq = _ctx.NextSeq();
                            if (box.ToSection != null)
                            {
                                block.Spans.Add(new SpanStart(box, box.ToSection, records, seq, source, box.X, box.Y, box.X + box.W, box.H));
                                break;
                            }
                            List<Prim> prims = BoxPrims(box, seq, source, box.Y, box.H, records, context);
                            Frame(prims, seq, source, box.X, box.Y, box.W, box.H);
                            block.Pieces.Add(Piece.Strokes(box.Y, box.Y + box.H, prims));
                            break;
                        }

                    case ImageElement image:
                        Image(block, image, source);
                        break;

                    case SubreportElement subreport:
                        bottom = Math.Max(bottom, Subreport(block, subreport, records, row, source));
                        break;
                }
            }
            block.Height = bottom;
            return block;
        }

        /// <summary>Adds the frame of an element's box to its prims when the render records frames (overlays).</summary>
        private void Frame(List<Prim> prims, int seq, string source, double x, double y, double w, double h)
        {
            if (_ctx.Frames) prims.Add(new PFrame(seq, source, x, y, w, h));
        }

        /// <summary>The prims of a box between <paramref name="top"/> and top + <paramref name="height"/> (also a page segment of a spanning box).</summary>
        public List<Prim> BoxPrims(BoxElement box, int seq, string source, double top, double height, Records records, EvalContext? context)
        {
            string color = box.Color, fill = box.BackColor ?? "";
            if (context != null)
            {
                color = Color(box.Options.Conditionals.Get("color"), box.Color, records, context) ?? box.Color;
                fill = Color(box.Options.Conditionals.Get("backColor"), box.BackColor, records, context) ?? "";
            }
            var prims = new List<Prim>();
            if (fill.Length > 0) prims.Add(new PRect(seq, source, box.X, top, box.W, height, null, 0, LineStyle.Solid, fill, box.CornerRadius));
            if (box.Width > 0) prims.Add(new PRect(seq, source, box.X, top, box.W, height, color, box.Width, box.Style, null, box.CornerRadius));
            return prims;
        }

        /// <summary>
        /// A conditional flag of an element (spec §3.4): with a formula, the formula decides and the design value is
        /// ignored (WP8 case w09, as for sections); a formula that is empty or only a comment counts as no formula.
        /// </summary>
        private bool Suppressed(bool design, FormulaSource? formula, Records records, EvalContext context) =>
            records.HasFormula(formula) ? records.IsTrue(formula, context) : design;

        private double Field(Block block, SectionDefinition section, FieldElement field, Records records, int row, EvalContext context, string source)
        {
            CompiledReport report = records.Report;
            CompiledField compiled = report.Fields[field];
            TextStyle style = Style(field, records, context);
            if (compiled.UsesTotalPageCount)
            {
                // Page-count phase (architecture §8.4): filled in once the total is known.
                var prim = new PPlaceholder(_ctx.NextSeq(), source, field, style, records, row);
                var prims = new List<Prim> { prim };
                Frame(prims, prim.Seq, source, field.X, field.Y, field.W, field.H);
                double line = _ctx.Face(style, field.Location)?.Font.LineMetrics(style.Size).LineHeight ?? field.H;
                block.Pieces.Add(Piece.Text(field.Y, field.Y + field.H, field,
                    new[] { new PieceLine(field.Y + field.Padding.Top, field.Y + field.Padding.Top + line, null) }, (top, height) => prims));
                block.HasContent = true;
                return 0;
            }
            if (!report.TryEvaluate(compiled.Evaluator, context, out Value value))
            {
                _ctx.Failed = true;
                return 0;
            }
            string text = value.IsNull && field.NullText != null ? field.NullText : report.Semantics.Formatter.Format(value, field.Format);
            // S3: Crystal applies "suppress if duplicated" in the details; in group footers it printed every value.
            if (field.Options.SuppressIfDuplicated && section.Kind == SectionKind.Details)
            {
                bool duplicate = _ctx.LastValue.TryGetValue(field, out string? last) && last == text;
                block.Duplicates[field] = text;
                if (duplicate) return 0;
            }
            // S3: a left-aligned or centred number keeps the place of its minus sign free.
            bool reserveSign = value.IsNumeric && style.Align != TextAlign.Right && !text.StartsWith("-", StringComparison.Ordinal);
            return Text(block, field, style, text, source, reserveSign, value.IsNumeric && !field.AllowClipping);
        }

        /// <summary>
        /// Lays out the lines of a text element; returns the bottom of a growing element that grew beyond its box (0 otherwise). A fixed element becomes a piece; a
        /// growing one a flow with one row per line (AD19). Padding narrows the text area; vAlign moves the lines of a
        /// fixed element inside it; borders and the background follow the element's box (of each fragment when it splits).
        /// </summary>
        /// <param name="number">A number that prints as # when it is too wide (Q42).</param>
        public double Text(Block block, TextBoxElement element, TextStyle style, string text, string source, bool reserveSign = false, bool number = false)
        {
            int seq = _ctx.NextSeq();
            bool canGrow = element.Options.CanGrow;
            Thickness pad = element.Padding;
            if (text.Length == 0)
            {
                Decorate(block, element, style, seq, source);
                return 0;
            }
            FontFace? face = _ctx.Face(style, element.Location);
            if (face == null)
            {
                _ctx.Failed = true;
                return 0;
            }

            (double ascent, double lineHeight) = face.Font.LineMetrics(style.Size);
            double ix = element.X + pad.Left, iy = element.Y + pad.Top;
            double iw = element.W - pad.Left - pad.Right, ih = element.H - pad.Top - pad.Bottom;
            bool field = element is FieldElement;
            bool overflowing = number && TooWide(ref text, face, style.Size, iw);
            if (overflowing)
            {
                reserveSign = false;
                style = new TextStyle(style.Font, style.Size, style.Bold, style.Italic, style.Underline, style.Strike, style.Color, style.BackColor, TextAlign.Left, style.VerticalAlign, style.Format);
            }
            int missing = TextLayout.MissingGlyph(text, face);
            if (missing >= 0)
                _ctx.WarnOnce(element, DiagnosticCodes.MissingGlyph, "Font '" + face.Family + "' has no glyph for U+" + missing.ToString("X4", CultureInfo.InvariantCulture)
                    + " in '" + element.Name + "'; it prints as the font's missing-glyph box.");
            // WP6 (t01, t02, t04, t06): a fixed box shows line k when its height is at least (k - 1) times 1.2 line
            // heights (Crystal's factor lies between 1.2002 and 1.2018 for Arial 10, Arial 14 and Times 12), so at least
            // one, clipped at the box. Where that is one line, a left-aligned text object prints its first paragraph
            // unwrapped, up to the box edge (S3, t05); so does a fixed field whose box is less than 1.5 lines high, whatever
            // its alignment. Otherwise the text wraps.
            int fit = canGrow ? int.MaxValue : 1 + (int)Math.Floor(ih / (FixedLinePitch * lineHeight) + 1e-9);
            bool unwrapped = overflowing || (!canGrow && (field ? ih < 1.5 * lineHeight - Epsilon : fit == 1 && style.Align == TextAlign.Left));
            List<TextLine> lines = unwrapped
                ? new List<TextLine> { TextLayout.FirstLine(text, face, style.Size) }
                : TextLayout.Wrap(text, face, style.Size, iw, keepTrailingSpaces: !field);
            int keep = Math.Min(lines.Count, fit);
            if (element.Options.MaxLines > 0) keep = Math.Min(keep, element.Options.MaxLines);
            lines = lines.Take(keep).ToList();
            if (lines.All(l => l.Text.Length == 0))
            {
                Decorate(block, element, style, seq, source);
                return 0;
            }

            block.HasContent = true;
            string font = _ctx.FontId(face);
            double sign = reserveSign ? face.Font.Measure("-", style.Size) : 0;

            void AddLine(List<Prim> target, TextLine line, double baseline, double bottom, ClipBox clip)
            {
                double x = ix + sign;
                if (style.Align == TextAlign.Right) x = ix + iw - line.AlignWidth;
                else if (style.Align == TextAlign.Center) x = Math.Max(ix, ix + (iw - line.AlignWidth + sign) / 2);   // WP6 t01/t03 I
                // Clipped when the line leaves the text area sideways or the box at the bottom (WP6 t04).
                bool overflow = x < ix - 0.005 || x + line.Width > ix + iw + 0.005 || bottom > clip.Y + clip.H + 0.005;
                ClipBox? lineClip = overflow ? clip : null;
                if (line.Text.IndexOf('\t') < 0)
                {
                    target.Add(new PText(seq, source, x, baseline, font, style, line.Text, line.Width, lineClip));
                    return;
                }
                double curX = x;
                int start = 0;
                while (true)
                {
                    int tab = line.Text.IndexOf('\t', start);
                    int end = tab < 0 ? line.Text.Length : tab;
                    if (end > start)
                    {
                        string seg = line.Text.Substring(start, end - start);
                        double segW = face.Font.Measure(seg, style.Size);
                        target.Add(new PText(seq, source, curX, baseline, font, style, seg, segW, lineClip));
                        curX += segW;
                    }
                    if (tab < 0) break;
                    curX = x + TextLayout.NextTabStop(curX - x);
                    start = tab + 1;
                }
            }

            if (!canGrow)
            {
                double textHeight = lines.Count * lineHeight, offset = 0;
                if (style.VerticalAlign == VerticalAlign.Middle) offset = Math.Max(0, (ih - textHeight) / 2);
                else if (style.VerticalAlign == VerticalAlign.Bottom) offset = Math.Max(0, ih - textHeight);
                var clip = new ClipBox(element.X, element.Y, element.W, element.H);
                var pieceLines = new List<PieceLine>();
                for (int i = 0; i < lines.Count; i++)
                {
                    double lineTop = iy + offset + i * lineHeight;
                    double lineBottom = Math.Min(lineTop + lineHeight, Math.Max(lineTop, element.Y + element.H));
                    // A line counts up to the box's bottom: it is clipped there anyway (a Times 10 line in an 11.3 pt box, S3 R4).
                    if (lines[i].Text.Length == 0)
                    {
                        pieceLines.Add(new PieceLine(lineTop, lineBottom, null));
                        continue;
                    }
                    var segs = new List<Prim>(1);
                    AddLine(segs, lines[i], lineTop + ascent, lineTop + lineHeight, clip);
                    if (segs.Count == 0)
                        pieceLines.Add(new PieceLine(lineTop, lineBottom, null));
                    else
                        foreach (Prim seg in segs)
                            pieceLines.Add(new PieceLine(lineTop, lineBottom, seg));
                }
                block.Pieces.Add(Piece.Text(element.Y, element.Y + element.H, element, pieceLines, (top, height) =>
                {
                    List<Prim> prims = Decoration(element, style, seq, source, top, height);
                    Frame(prims, seq, source, element.X, top, element.W, height);
                    return prims;
                }));
                return 0;
            }

            var rows = new List<Row>();
            for (int i = 0; i < lines.Count; i++)
            {
                double top = iy + i * lineHeight;
                var prims = new List<Prim>();
                if (lines[i].Text.Length > 0) AddLine(prims, lines[i], iy + ascent + i * lineHeight, top + lineHeight, new ClipBox(element.X, top, element.W, lineHeight));
                rows.Add(new Row(lineHeight, prims) { Origin = top });
            }
            Func<Flow, List<Prim>>? decor = null;
            if (style.BackColor != null || !element.Border.IsNone || _ctx.Frames)
                decor = f =>
                {
                    List<Prim> prims = Decoration(element, style, f.Seq, source, f.Top - pad.Top, f.Height + pad.Top + pad.Bottom);
                    Frame(prims, f.Seq, source, element.X, f.Top - pad.Top, element.W, f.Height + pad.Top + pad.Bottom);
                    return prims;
                };
            block.Flows.Add(new Flow(element, iy, ih, rows, element.Options.KeepTogether, SubreportSpacing.None, decor) { Seq = seq });
            return lines.Count * lineHeight > ih + Epsilon ? iy + lines.Count * lineHeight + pad.Bottom : 0;
        }

        /// <summary>
        /// Q42 (WP26.2 n1–n3): a number is too wide when its text, with room for a minus sign when it has none, is wider than
        /// the field; then as many # as fit print from the left edge, whatever the alignment. Crystal compares whole twips,
        /// with the widths rounded down. The field's height, can grow and the number of lines do not matter.
        /// </summary>
        private static bool TooWide(ref string text, FontFace face, double size, double width)
        {
            double needed = face.Font.Measure(text, size) + (text.StartsWith("-", StringComparison.Ordinal) ? 0 : face.Font.Measure("-", size));
            if (Twips(needed) <= width * 20 + Epsilon) return false;
            double hash = Twips(face.Font.Measure("#", size));
            int count = hash <= 0 ? 0 : (int)Math.Floor((width * 20 + Epsilon) / hash);
            text = new string('#', Math.Max(0, count));
            return true;
        }

        private static double Twips(double pt) => Math.Floor(pt * 20 + Epsilon);

        /// <summary>Background and border of an element without text.</summary>
        private void Decorate(Block block, TextBoxElement element, TextStyle style, int seq, string source)
        {
            List<Prim> prims = Decoration(element, style, seq, source, element.Y, element.H);
            if (prims.Count == 0) return;   // no piece: an empty element does not take part in page breaks
            Frame(prims, seq, source, element.X, element.Y, element.W, element.H);
            block.Pieces.Add(new Piece(element.Y, element.Y + element.H, prims));
        }

        /// <summary>The background fill and the border lines of a text element's box from <paramref name="top"/>.</summary>
        private static List<Prim> Decoration(TextBoxElement element, TextStyle style, int seq, string source, double top, double height)
        {
            var prims = new List<Prim>();
            if (style.BackColor != null) prims.Add(new PRect(seq, source, element.X, top, element.W, height, null, 0, LineStyle.Solid, style.BackColor, 0));
            Border b = element.Border;
            if (b.IsNone) return prims;
            double x1 = element.X, x2 = element.X + element.W, y1 = top, y2 = top + height;
            void Side(BorderLine kind, double ax, double ay, double bx, double by, double nx, double ny)
            {
                if (kind == BorderLine.None) return;
                LineStyle ls = kind == BorderLine.Dash ? LineStyle.Dash : kind == BorderLine.Dot ? LineStyle.Dot : LineStyle.Solid;
                prims.Add(new PLine(seq, source, ax, ay, bx, by, BorderWidth, b.Color, ls));
                // A double border is a second line 2 pt inside the first.
                if (kind == BorderLine.Double) prims.Add(new PLine(seq, source, ax + 2 * nx, ay + 2 * ny, bx + 2 * nx, by + 2 * ny, BorderWidth, b.Color, ls));
            }
            Side(b.Top, x1, y1, x2, y1, 0, 1);
            Side(b.Right, x2, y1, x2, y2, -1, 0);
            Side(b.Bottom, x1, y2, x2, y2, 0, -1);
            Side(b.Left, x1, y1, x1, y2, 1, 0);
            return prims;
        }

        private void Image(Block block, ImageElement element, string source)
        {
            var image = _ctx.Image(element);
            if (image == null)
            {
                _ctx.Failed = true;
                return;
            }
            ImageInfo info = image.Value.Info;
            double w = element.W, h = element.H;
            string fit = "stretch";
            ClipBox? clip = null;
            if (element.Fit == ImageFit.Contain)
            {
                double scale = Math.Min(element.W / info.NaturalWidth, element.H / info.NaturalHeight);
                w = info.NaturalWidth * scale;
                h = info.NaturalHeight * scale;
                fit = "contain";
            }
            else if (element.Fit == ImageFit.None)
            {
                w = info.NaturalWidth;
                h = info.NaturalHeight;
                fit = "none";
                if (w > element.W + 0.005 || h > element.H + 0.005) clip = new ClipBox(element.X, element.Y, element.W, element.H);
            }
            var prim = new PImage(_ctx.NextSeq(), source, element.X, element.Y, w, h, image.Value.Entry.Id, fit, clip);
            var prims = new List<Prim> { prim };
            Frame(prims, prim.Seq, source, element.X, element.Y, element.W, element.H);
            block.Pieces.Add(new Piece(element.Y, element.Y + element.H, prims));
            block.HasContent = true;
        }

        /// <summary>
        /// A subreport instance (spec §3.7) as a flow inside the element's box: one row per printed section, stacked from
        /// the box's top. It grows its section like a growing text and splits across pages like one (AD19 rule 1). A
        /// blank instance with "suppress blank subreport" prints nothing. Returns the bottom of a subreport that is taller than its box, with the gap below it (0 otherwise).
        /// </summary>
        private double Subreport(Block block, SubreportElement element, Records records, int row, string source)
        {
            if (!records.Report.Subreports.TryGetValue(element, out CompiledSubreport? compiled)) return 0;
            SubreportInstance? instance = _ctx.Run.Instance(compiled!, records, row);
            if (instance == null)
            {
                _ctx.Failed = true;
                return 0;
            }
            if (instance.IsBlank && element.SuppressBlank) return 0;

            block.HasContent = true;   // a subreport that prints nothing visible counts as content, too (bl_details2)
            var rows = new List<Row>();
            int seq = _ctx.NextSeq();
            double y = 0;
            // The repeated headers of the open groups by level: a page the subreport continues on starts with them (WP26.2 g1).
            var open = new SortedDictionary<int, List<Row>>();
            foreach (SectionInstance section in instance.Sections)
            {
                if (section.Section.Kind == SectionKind.GroupHeader && section.FirstOfGroup)
                    foreach (int level in open.Keys.Where(l => l >= section.Level).ToList()) open.Remove(level);
                bool printed = !Flag(section, SectionFlag.Suppress);
                Block? inner = printed ? Build(section) : null;
                if (inner != null && !(Flag(section, SectionFlag.SuppressBlank) && inner.IsBlank))
                {
                    var printedRow = new Row(inner, element.X) { Origin = element.Y + y };
                    int ownLevel = section.Section.Kind == SectionKind.GroupHeader ? section.Level : int.MaxValue;
                    if (section.Section.Kind == SectionKind.GroupHeader || section.Section.Kind == SectionKind.Details || section.Section.Kind == SectionKind.GroupFooter)
                        printedRow.Repeat = open.Where(o => o.Key < ownLevel).SelectMany(o => o.Value).ToArray();
                    if (section.Section.Kind == SectionKind.GroupHeader && section.Section.Options.RepeatOnNewPage)
                    {
                        if (!open.TryGetValue(section.Level, out List<Row>? headers)) open.Add(section.Level, headers = new List<Row>());
                        headers.Add(new Row(inner, element.X) { IsRepeated = true });
                    }
                    rows.Add(printedRow);
                    y += inner.Height;
                }
                if (section.Section.Kind == SectionKind.GroupFooter)
                    foreach (int level in open.Keys.Where(l => l > section.Level).ToList()) open.Remove(level);
                if (inner == null || rows.Count == 0 || rows[rows.Count - 1].Inner != inner) continue;
                foreach (var d in inner.Duplicates) block.Duplicates[d.Key] = d.Value;
            }
            SubreportSpacing spacing = SubreportSpacing.Of(element.Border);
            Func<Flow, List<Prim>>? decor = null;
            if (!element.Border.IsNone || _ctx.Frames)
                decor = f =>
                {
                    List<Prim> prims = SubreportBorder(element, f, source);
                    Frame(prims, f.Seq, source, element.X, f.Top, element.W, f.Height);
                    return prims;
                };
            block.Flows.Add(new Flow(element, element.Y, element.H, rows, element.Options.KeepTogether, spacing, decor, isSubreport: true) { Seq = seq });
            return y > element.H + Epsilon || spacing.BottomGap > 0 ? element.Y + Math.Max(element.H, y) + spacing.BottomGap : 0;
        }

        /// <summary>
        /// Border lines around one printed fragment of a subreport (WP27.1): 1 pt lines 1.5 pt outside the fragment's content box
        /// (plus an outer ring 3.5 pt outside for double borders). A top line above the section top (y &lt; 0) is clipped away, as in Crystal.
        /// </summary>
        private static List<Prim> SubreportBorder(SubreportElement element, Flow f, string source)
        {
            var prims = new List<Prim>();
            Border b = element.Border;
            if (b.IsNone) return prims;
            double rTop = Splitter.RowsTop(f);
            double rBottom = rTop + (f.First ? Math.Max(f.MinHeight, f.RowsHeight) : f.RowsHeight);
            void Ring(bool outer)
            {
                double d = outer ? 3.5 : 1.5;
                double Out(BorderLine s) => s == BorderLine.None ? 0 : (s == BorderLine.Double && outer ? 3.5 : 1.5);
                double hx1 = element.X - (b.Left == BorderLine.None ? 0 : Out(b.Left) + 0.5);
                double hx2 = element.X + element.W + (b.Right == BorderLine.None ? 0 : Out(b.Right) + 0.5);
                double vy1 = Math.Max(0, rTop - (b.Top == BorderLine.None ? 0 : Out(b.Top) + 0.5));
                double vy2 = rBottom + (b.Bottom == BorderLine.None ? 0 : Out(b.Bottom) + 0.5);
                void Side(BorderLine kind, double ax, double ay, double bx, double by)
                {
                    if (kind == BorderLine.None || (outer && kind != BorderLine.Double)) return;
                    LineStyle ls = kind == BorderLine.Dash ? LineStyle.Dash : kind == BorderLine.Dot ? LineStyle.Dot : LineStyle.Solid;
                    prims.Add(new PLine(f.Seq, source, ax, ay, bx, by, BorderWidth, b.Color, ls));
                }
                if (rTop - d >= -Epsilon) Side(b.Top, hx1, rTop - d, hx2, rTop - d);
                Side(b.Right, element.X + element.W + d, vy1, element.X + element.W + d, vy2);
                Side(b.Bottom, hx1, rBottom + d, hx2, rBottom + d);
                Side(b.Left, element.X - d, vy1, element.X - d, vy2);
            }
            Ring(false);
            if (b.Top == BorderLine.Double || b.Right == BorderLine.Double || b.Bottom == BorderLine.Double || b.Left == BorderLine.Double) Ring(true);
            return prims;
        }

        private static string Source(Records records, SectionDefinition section, ReportElement element)
        {
            string source = "section:" + section.Name + "/elem:" + (element.Name ?? ElementName(element));
            return records.Report.Definition.IsSubreport ? "subreport:" + records.Report.Definition.Name + "/" + source : source;
        }

        private static string ElementName(ReportElement element)
        {
            switch (element)
            {
                case FieldElement f: return f.Value.Text;
                case TextElement _: return "Text";
                default: return element.GetType().Name.Replace("Element", "");
            }
        }

        /// <summary>The element's style with its conditional color, bold, italic, underline, strike and backColor (spec §3.4).</summary>
        public TextStyle Style(TextBoxElement element, Records records, EvalContext context)
        {
            TextStyle style = element.Style;
            Conditionals conditionals = element.Options.Conditionals;
            if (conditionals.Formulas.Count == 0) return style;
            string color = Color(conditionals.Get("color"), style.Color, records, context) ?? style.Color;
            bool bold = Bool(conditionals.Get("bold"), style.Bold, records, context);
            bool italic = Bool(conditionals.Get("italic"), style.Italic, records, context);
            bool underline = Bool(conditionals.Get("underline"), style.Underline, records, context);
            bool strike = Bool(conditionals.Get("strike"), style.Strike, records, context);
            string? back = Color(conditionals.Get("backColor"), style.BackColor, records, context);
            if (color == style.Color && bold == style.Bold && italic == style.Italic && underline == style.Underline && strike == style.Strike
                && back == style.BackColor) return style;
            var key = (style, color, bold, italic, underline, strike, back);
            if (!_derivedStyles.TryGetValue(key, out TextStyle? derived))
            {
                derived = new TextStyle(style.Font, style.Size, bold, italic, underline, strike, color, back, style.Align, style.VerticalAlign, style.Format);
                _derivedStyles.Add(key, derived);
            }
            return derived!;
        }

        /// <summary>A conditional boolean element property: its formula's value when it has one (null: false), else the design value.</summary>
        private static bool Bool(FormulaSource? formula, bool design, Records records, EvalContext context) =>
            records.HasFormula(formula) ? records.IsTrue(formula, context) : design;

        /// <summary>A conditional color: the formula's "#RRGGBB" string; null or "" keeps the design color; anything else is SR2501.</summary>
        public string? Color(FormulaSource? formula, string? design, Records records, EvalContext context)
        {
            if (formula == null || !records.Report.Conditions.TryGetValue(formula, out CompiledCondition? compiled)) return design;
            if (!records.Report.TryEvaluate(compiled!.Evaluate, context, out Value value))
            {
                _ctx.Failed = true;
                return design;
            }
            string text = value.AsString.Trim();
            records.Report.Coverage?.Count(compiled, records, context, value.IsNull ? CoverageOutcome.Null : text.Length > 0 ? CoverageOutcome.True : CoverageOutcome.False);
            if (value.IsNull || (value.Kind == ValueKind.String && text.Length == 0)) return design;
            if (value.Kind == ValueKind.String && ColorPattern.IsMatch(text)) return text.ToUpperInvariant();
            records.Report.Error(DiagnosticCodes.FormulaRuntime, "The color formula gave '" + text + "', which is not a color written #RRGGBB, e.g. '#FF0000'"
                + (context.RowIndex >= 0 ? " (record " + context.RecordNumber.ToString(CultureInfo.InvariantCulture) + ")" : "") + ".", formula.Location);
            _ctx.Failed = true;
            return design;
        }
    }
}
