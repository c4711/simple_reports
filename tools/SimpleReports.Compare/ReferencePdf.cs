using System;
using System.Collections.Generic;
using System.Linq;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace SimpleReports.Compare
{
    /// <summary>One visible glyph of the reference PDF, y measured from the top of the page.</summary>
    internal sealed class Glyph
    {
        public Glyph(char value, double x, double right, double y, int order)
        {
            Char = value;
            X = x;
            Right = right;
            Y = y;
            Order = order;
        }

        public char Char { get; }
        public double X { get; }
        public double Right { get; }
        public double Y { get; }

        /// <summary>The position in the content stream.</summary>
        public int Order { get; }

        /// <summary>Matched to one of our runs.</summary>
        public bool Used { get; set; }

        /// <summary>Not matched, but reported as what the reference shows in place of a missing run.</summary>
        public bool Claimed { get; set; }
    }

    /// <summary>The glyphs on one baseline, by x or in content-stream order.</summary>
    internal sealed class GlyphLine
    {
        public GlyphLine(IReadOnlyList<Glyph> glyphs, double y, bool byX)
        {
            Glyphs = glyphs;
            Y = y;
            ByX = byX;
            Text = new string(glyphs.Select(g => g.Char).ToArray());
        }

        public IReadOnlyList<Glyph> Glyphs { get; }
        public double Y { get; }
        public bool ByX { get; }
        public string Text { get; }
    }

    /// <summary>The content of a reference PDF: its glyphs per page, grouped into baselines, and its lines.</summary>
    internal sealed class ReferencePdf
    {
        private const double BaselineTolerance = 0.6;

        public ReferencePdf(IEnumerable<IEnumerable<Glyph>> pages, IReadOnlyList<IReadOnlyList<Stroke>>? strokes = null)
        {
            Strokes = strokes ?? Array.Empty<IReadOnlyList<Stroke>>();
            Pages = pages.Select(p => (IReadOnlyList<Glyph>)p.ToList()).ToList();
            Lines = Pages.Select(Baselines).ToList();
        }

        public IReadOnlyList<IReadOnlyList<Glyph>> Pages { get; }

        /// <summary>The horizontal and vertical lines of each page.</summary>
        public IReadOnlyList<IReadOnlyList<Stroke>> Strokes { get; }

        /// <summary>
        /// Per page its baselines by y, each sorted by x and, where that differs, also in content-stream order: text objects
        /// that overlap on one baseline (an overflowing field) interleave by x but not in the stream (S3).
        /// </summary>
        public IReadOnlyList<IReadOnlyList<GlyphLine>> Lines { get; }

        /// <summary>Reads the text and the lines of a PDF; throws <see cref="InvalidReferenceException"/> when it is no readable PDF.</summary>
        public static ReferencePdf Read(byte[] pdf)
        {
            try
            {
                using (PdfDocument document = PdfDocument.Open(pdf))
                {
                    var pages = new List<List<Glyph>>();
                    var strokes = new List<List<Stroke>>();
                    foreach (Page page in document.GetPages())
                    {
                        var glyphs = new List<Glyph>();
                        foreach (Letter letter in page.Letters)
                            foreach (char c in letter.Value)   // a ligature counts as its letters
                                if (!char.IsWhiteSpace(c))
                                    glyphs.Add(new Glyph(c, letter.StartBaseLine.X, letter.EndBaseLine.X, page.Height - letter.StartBaseLine.Y, glyphs.Count));
                        pages.Add(glyphs);
                        strokes.Add(LineMatcher.FromPdf(page));
                    }
                    return new ReferencePdf(pages, strokes);
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // PdfPig reports broken files with many exception types.
                throw new InvalidReferenceException(ex.Message, ex);
            }
        }

        private static IReadOnlyList<GlyphLine> Baselines(IReadOnlyList<Glyph> glyphs)
        {
            var groups = new List<List<Glyph>>();
            foreach (Glyph g in glyphs.OrderBy(g => g.Y).ThenBy(g => g.Order))
            {
                if (groups.Count > 0 && g.Y - groups[^1][0].Y <= BaselineTolerance) groups[^1].Add(g);
                else groups.Add(new List<Glyph> { g });
            }
            var result = new List<GlyphLine>();
            foreach (List<Glyph> group in groups)
            {
                List<Glyph> byX = group.OrderBy(g => g.X).ThenBy(g => g.Order).ToList(), byStream = group.OrderBy(g => g.Order).ToList();
                result.Add(new GlyphLine(byX, group[0].Y, true));
                if (!byX.SequenceEqual(byStream)) result.Add(new GlyphLine(byStream, group[0].Y, false));
            }
            return result;
        }
    }

    internal sealed class InvalidReferenceException : Exception
    {
        public InvalidReferenceException(string message, Exception inner) : base(message, inner) { }
    }
}
