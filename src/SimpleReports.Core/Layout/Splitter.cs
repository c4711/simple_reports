using System;
using System.Collections.Generic;
using System.Linq;

namespace SimpleReports.Layout
{
    internal enum SplitKind
    {
        /// <summary>The block fits above the cut.</summary>
        Fits,

        /// <summary>The whole block moves to the next page (moved up by <see cref="SplitResult.Shift"/>).</summary>
        Move,

        /// <summary>The head prints above the cut; the tail (if any) continues on the next page.</summary>
        Split,
    }

    internal sealed class SplitResult
    {
        public static readonly SplitResult Fits = new SplitResult(SplitKind.Fits, null, null, 0);

        public SplitResult(SplitKind kind, Block? head, Block? tail, double shift)
        {
            Kind = kind;
            Head = head;
            Tail = tail;
            Shift = shift;
        }

        public SplitKind Kind { get; }
        public Block? Head { get; }

        /// <summary>For <see cref="SplitKind.Split"/>: what continues on the next page (AD19 rule 4: also empty space).</summary>
        public Block? Tail { get; }

        public double Shift { get; }

        public static SplitResult Move(double shift) => new SplitResult(SplitKind.Move, null, null, shift);
    }

    /// <summary>
    /// Splits a block at the bottom of the page body (AD19; K4, S3, WP8 cases w01–w05, WP26.2 cases s1–s5, m1–m4, k1–k6, e):
    /// <list type="number">
    /// <item>section keepTogether moves the block when its design height does not fit;</item>
    /// <item>every text and every flow keeps the whole lines (rows) that fit and continues at the top of the next body; with
    /// keepTogether, when its box crosses the cut, or when not even its first line fits, it <b>moves</b>;</item>
    /// <item>the highest element that moves sets the place from which the section continues: what starts at or below it moves
    /// with it and keeps its distance to it, also an element that would have fit. Without one the section continues from the
    /// cut. Elements above stay;</item>
    /// <item>lines and boxes are cut; images move;</item>
    /// <item>the rest of the section continues in full, also when it is empty: it takes its space on the next page, and a page
    /// of its own when nothing follows;</item>
    /// <item>when nothing of the section is left above, the whole block moves.</item>
    /// </list>
    /// At the top of a page what starts there does not move: it is split or overflows.
    /// </summary>
    internal static class Splitter
    {
        private const double Epsilon = 0.001;

        /// <summary>The smallest empty rest of a section that continues on the next page (S3 R4: 0.35 pt does not; WP26.2: 1 pt does).</summary>
        private const double MinimumRest = 0.5;

        /// <param name="c">The space from the block's top to the bottom of the body.</param>
        /// <param name="atTop">The block starts at the top of an empty body: moving it would not help.</param>
        /// <param name="tooTall">Called for a keepTogether element that has to be split at the top of a page.</param>
        public static SplitResult Split(Block b, double c, bool atTop, Action<Flow> tooTall)
        {
            if (b.Height <= c + Epsilon) return SplitResult.Fits;
            if (c <= Epsilon)
            {
                if (atTop) return SplitResult.Fits;   // a body without room: overflow rather than move forever
                c = 0;
            }
            if (!atTop && b.KeepTogether && b.DesignHeight > c + Epsilon) return SplitResult.Move(0);

            // The elements that move; the highest one is where the section continues ("from"). What reaches below that point
            // without a line above it moves as well, so the search repeats until nothing changes (S3 R4: a one-line field
            // beside a moving one moves with it; WP26.2 k2: the lines of a text above the point stay).
            double from = c;
            bool moves = false;
            var splits = new Dictionary<Flow, (List<Row> Head, List<Row> Tail)>();
            for (bool changed = true; changed;)
            {
                changed = false;
                void Move(double top)
                {
                    if (top >= from - Epsilon) return;
                    moves = true;
                    from = top;
                    changed = true;
                }

                foreach (Piece p in b.Pieces)
                {
                    if (p.Top >= from - Epsilon || p.Bottom <= from + Epsilon || p.Kind == PieceKind.Strokes || (atTop && p.Top <= Epsilon)) continue;
                    bool straddlesCut = p.Bottom > c + Epsilon;
                    if (p.Kind == PieceKind.Solid || (p.KeepTogether && straddlesCut) || p.LinesAbove(from) == 0) Move(p.Top);
                }
                splits.Clear();
                foreach (Flow f in b.Flows)
                {
                    if (f.Top + f.Height <= from + Epsilon || f.Top >= from - Epsilon) continue;
                    // At the top of a page a flow that sits at the top (or at its post-move gap) cannot gain room by moving;
                    // and a keepTogether flow never moves off a page that already starts at the top (WP27 kt1–kt4).
                    bool stays = atTop && f.Top <= f.Spacing.TopGap + Epsilon;
                    var (head, tail) = SplitRows(f, from - RowsTop(f) - f.Spacing.BottomGap, stays, tooTall);
                    // A subreport starts where its design height plus bottom border gap fits, and lies a top gap lower when it moves (WP26.2 v4, u2–u4; WP27.1).
                    bool noRoom = head.Count == 0 || (f.IsSubreport && f.First && f.Top + f.MinHeight + f.Spacing.BottomGap > from + Epsilon);
                    if ((!atTop && f.KeepTogether && f.Top + f.Height > c + Epsilon) || (!stays && noRoom))
                    {
                        Move(f.Top - f.Spacing.TopGap);
                        continue;
                    }
                    if (tail.Count == 0) continue;   // all lines are above, only the box crosses the cut
                    splits[f] = (head, tail);
                }
            }
            foreach (Flow f in splits.Keys)
                if (f.KeepTogether) tooTall(f);

            Block headBlock = b.Shell(c), tailBlock = b.Shell(0);
            headBlock.Spans.AddRange(b.Spans);
            bool Below(double top, double bottom) => top >= from - Epsilon && (moves || bottom > c + Epsilon);
            foreach (Piece p in b.Pieces)
            {
                if (Below(p.Top, p.Bottom)) tailBlock.Pieces.Add(p.Shift(-from));
                else if (p.Kind == PieceKind.Strokes)
                {
                    if (p.Bottom <= c + Epsilon) headBlock.Pieces.Add(p);
                    else
                    {
                        headBlock.Pieces.Add(p.StrokesAbove(c));
                        tailBlock.Pieces.Add(p.StrokesBelow(from));
                    }
                }
                else if (p.Bottom <= from + Epsilon) headBlock.Pieces.Add(p);
                else
                {
                    int n = p.Kind == PieceKind.Lines ? p.LinesAbove(from) : 0;
                    if (n == 0 || n == p.Lines.Count) headBlock.Pieces.Add(p);   // all lines fit, or nothing helps at the top of a page
                    else
                    {
                        headBlock.Pieces.Add(p.Head(n, c));
                        tailBlock.Pieces.Add(p.Tail(n));
                    }
                }
            }
            foreach (Flow f in b.Flows)
            {
                if (Below(f.Top, f.Top + f.Height)) tailBlock.Flows.Add(f.With(f.Top - from, f.Rows, f.First));
                else if (splits.TryGetValue(f, out var parts))
                {
                    headBlock.Flows.Add(f.With(f.Top, parts.Head, f.First));
                    tailBlock.Flows.Add(f.With(0, parts.Tail, false));
                }
                else headBlock.Flows.Add(f);
            }
            // Each part remembers the duplicates it prints: the tail is built again on its page, where its values are the ones
            // printed; a value left on the page before prints again with the next record. Those of subreports go with both.
            foreach (var d in b.Duplicates)
            {
                headBlock.Duplicates[d.Key] = d.Value;
                bool own = b.Section != null && b.Section.Elements.Contains(d.Key);
                if (!own || tailBlock.Pieces.Any(p => p.Element == d.Key) || tailBlock.Flows.Any(f => f.Element == d.Key)) tailBlock.Duplicates[d.Key] = d.Value;
            }
            if (moves && !atTop && headBlock.Pieces.Count == 0 && headBlock.Flows.Count == 0) return SplitResult.Move(from);

            // Less than half a point of empty space does not continue: Crystal places sections on its printer's pixels, so
            // a section that ends a fraction of a point below the body in our layout ends within it there (S3 R4).
            if (!moves && tailBlock.Pieces.Count == 0 && tailBlock.Flows.Count == 0 && b.Height - c < MinimumRest) return SplitResult.Fits;

            // The rest of the section, or what its elements need when they kept less than the cut gave them.
            tailBlock.Height = tailBlock.Flows.Select(f => f.Top + f.Height).Concat(tailBlock.Pieces.Select(p => p.Bottom)).Concat(new[] { b.Height - from }).Max();
            return new SplitResult(SplitKind.Split, headBlock, tailBlock, 0);
        }

        /// <summary>Where a fragment's rows start: a continuation of a top-bordered subreport starts its top gap lower (WP8 w05, WP27.1).</summary>
        public static double RowsTop(Flow f) => f.Top + (f.First ? 0 : f.Spacing.TopGap);

        /// <summary>
        /// The rows of a flow that fit into <paramref name="avail"/>, and the rest. A subreport's section is split itself; the rest
        /// starts with the repeated headers of the groups it continues.
        /// </summary>
        private static (List<Row> Head, List<Row> Tail) SplitRows(Flow f, double avail, bool atTop, Action<Flow> tooTall)
        {
            var head = new List<Row>();
            var tail = new List<Row>();
            bool cut = false;
            double y = 0;
            foreach (Row row in f.Rows)
            {
                if (cut)
                {
                    tail.Add(row);
                    continue;
                }
                if (y + row.Height <= avail + Epsilon)
                {
                    head.Add(row);
                    y += row.Height;
                    continue;
                }
                cut = true;
                bool first = atTop && head.All(r => r.IsRepeated);
                Row rest = row;
                if (row.Inner != null)
                {
                    SplitResult r = Split(row.Inner, avail - y, first, tooTall);
                    if (r.Kind == SplitKind.Split)
                    {
                        head.Add(row.With(r.Head!));
                        rest = row.With(r.Tail!);
                    }
                    else if (r.Kind == SplitKind.Move) rest = row.With(row.Inner.Shifted(-r.Shift));
                }
                if (first && ReferenceEquals(rest, row))
                {
                    // Nothing fits even at the top of a page: the row overflows the body rather than move forever.
                    head.Add(row);
                    y += row.Height;
                    cut = false;
                    avail = y;
                    continue;
                }
                tail.AddRange(row.Repeat);
                tail.Add(rest);
            }
            return (head, tail);
        }
    }
}
