using System;
using System.Collections.Generic;
using System.Linq;
using SimpleReports.PageModel;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Graphics;

namespace SimpleReports.Compare
{
    /// <summary>
    /// A horizontal or vertical stroke, y measured from the top of the page: at <see cref="At"/> (y or x), from
    /// <see cref="From"/> to <see cref="To"/> (x or y).
    /// </summary>
    internal sealed record Stroke(bool Vertical, double At, double From, double To, string? Source = null);

    /// <summary>The part of a stroke that one side draws and the other does not. <see cref="Ours"/>: only we draw it.</summary>
    internal sealed record LineDifference(int Page, bool Ours, Stroke Part);

    /// <summary>
    /// Lines, box edges and borders (spec §8.3): both sides must draw the same horizontal and vertical strokes. Neither side
    /// says which strokes belong together (Crystal's printout joins and splits them), so each stroke is compared by the
    /// length the other side covers, not one by one.
    /// </summary>
    internal static class LineMatcher
    {
        /// <summary>How far a stroke may be off sideways, and how much of its length may be uncovered at each end, in points.</summary>
        public const double Tolerance = 3;

        /// <summary>A filled rectangle up to this thickness is a line; Crystal's printout draws most lines so.</summary>
        private const double MaxThickness = 3;

        /// <summary>Gaps up to this length belong to a dashed or dotted line.</summary>
        private const double MaxGap = 6;

        public static List<LineDifference> Compare(PageModelDocument ours, ReferencePdf reference)
        {
            var differences = new List<LineDifference>();
            for (int i = 0; i < Math.Min(ours.Pages.Count, reference.Strokes.Count); i++)
            {
                List<Stroke> we = FromPage(ours.Pages[i]), they = reference.Strokes[i].ToList();
                // The lines below and through text are part of the text in our Page Model.
                List<Stroke> text = ours.Pages[i].Items.OfType<TextItem>().Where(t => t.Underline || t.Strike)
                    .SelectMany(t => new[] { 0, 0.15, -0.3 }.Select(f => new Stroke(false, t.Baseline + f * t.Size, t.X, t.X + t.Width))).ToList();
                differences.AddRange(we.SelectMany(s => Uncovered(s, they)).Select(p => new LineDifference(i + 1, true, p)));
                differences.AddRange(they.SelectMany(s => Uncovered(s, we.Concat(text))).Select(p => new LineDifference(i + 1, false, p)));
            }
            return differences;
        }

        /// <summary>The strokes of one of our pages.</summary>
        private static List<Stroke> FromPage(SimpleReports.PageModel.Page page)
        {
            var strokes = new List<Stroke>();
            foreach (PageItem item in page.Items)
            {
                if (item is LineItem l) Add(strokes, l.X1, l.Y1, l.X2, l.Y2, l.Source);
                else if (item is RectItem r)
                {
                    if (r.Stroke != null) Rectangle(strokes, r.X, r.Y, r.X + r.W, r.Y + r.H, r.Radius, r.Source);
                    else Filled(strokes, r.X, r.Y, r.X + r.W, r.Y + r.H, r.Source);
                }
            }
            return Join(strokes);
        }

        /// <summary>The strokes of a page of the reference PDF.</summary>
        public static List<Stroke> FromPdf(UglyToad.PdfPig.Content.Page page)
        {
            var strokes = new List<Stroke>();
            foreach (PdfPath path in page.Paths)
            {
                if (!path.IsFilled && !path.IsStroked) continue;   // only a clip
                foreach (PdfSubpath part in path)
                {
                    if (path.IsStroked) Outline(strokes, part, page.Height);
                    else if (part.GetBoundingRectangle() is PdfRectangle b)
                        Filled(strokes, b.Left, page.Height - b.Top, b.Right, page.Height - b.Bottom, null);
                }
            }
            return Join(strokes);
        }

        /// <summary>The straight edges of a stroked path, also the one that closes it.</summary>
        private static void Outline(List<Stroke> strokes, PdfSubpath path, double height)
        {
            PdfPoint start = default, at = default;
            foreach (PdfSubpath.IPathCommand command in path.Commands)
            {
                PdfPoint to = at;
                if (command is PdfSubpath.Move m) start = to = m.Location;
                else if (command is PdfSubpath.Line l) to = l.To;
                else if (command is PdfSubpath.Close) to = start;
                else if (command is PdfSubpath.CubicBezierCurve c) to = c.EndPoint;
                else if (command is PdfSubpath.QuadraticBezierCurve q) to = q.EndPoint;
                if (command is PdfSubpath.Line || command is PdfSubpath.Close) Add(strokes, at.X, height - at.Y, to.X, height - to.Y, null);
                at = to;
            }
        }

        private static void Rectangle(List<Stroke> strokes, double left, double top, double right, double bottom, double radius, string? source)
        {
            // Round corners are not compared.
            Add(strokes, left + radius, top, right - radius, top, source);
            Add(strokes, left + radius, bottom, right - radius, bottom, source);
            Add(strokes, left, top + radius, left, bottom - radius, source);
            Add(strokes, right, top + radius, right, bottom - radius, source);
        }

        /// <summary>A thin filled rectangle is a line; a larger one is a background, which is not compared.</summary>
        private static void Filled(List<Stroke> strokes, double left, double top, double right, double bottom, string? source)
        {
            double w = right - left, h = bottom - top;
            if (h <= MaxThickness && h < w) Add(strokes, left, (top + bottom) / 2, right, (top + bottom) / 2, source);
            else if (w <= MaxThickness && w < h) Add(strokes, (left + right) / 2, top, (left + right) / 2, bottom, source);
        }

        private static void Add(List<Stroke> strokes, double x1, double y1, double x2, double y2, string? source)
        {
            if (Math.Abs(x1 - x2) < 0.1) strokes.Add(new Stroke(true, x1, Math.Min(y1, y2), Math.Max(y1, y2), source));
            else if (Math.Abs(y1 - y2) < 0.1) strokes.Add(new Stroke(false, y1, Math.Min(x1, x2), Math.Max(x1, x2), source));
        }

        /// <summary>Joins strokes that continue each other (dashes, a rule drawn field by field).</summary>
        private static List<Stroke> Join(IEnumerable<Stroke> strokes)
        {
            var joined = new List<Stroke>();
            foreach (Stroke s in strokes.OrderBy(s => s.Vertical).ThenBy(s => s.From).ThenBy(s => s.At))
            {
                int before = joined.FindLastIndex(j => j.Vertical == s.Vertical && Math.Abs(j.At - s.At) < 0.3 && s.From <= j.To + MaxGap);
                if (before < 0) joined.Add(s);
                else if (s.To > joined[before].To) joined[before] = joined[before] with { To = s.To };
            }
            return joined;
        }

        /// <summary>The parts of <paramref name="stroke"/> longer than the tolerance that no stroke of the other side covers.</summary>
        private static IEnumerable<Stroke> Uncovered(Stroke stroke, IEnumerable<Stroke> others)
        {
            double at = stroke.From;
            foreach (Stroke o in others.Where(o => o.Vertical == stroke.Vertical && Math.Abs(o.At - stroke.At) <= Tolerance).OrderBy(o => o.From))
            {
                double end = Math.Min(o.From, stroke.To);
                if (end - at > Tolerance) yield return stroke with { From = at, To = end };
                at = Math.Max(at, o.To);
            }
            if (stroke.To - at > Tolerance) yield return stroke with { From = at };
        }
    }
}
