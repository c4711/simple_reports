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

        /// <summary>For <see cref="SplitKind.Split"/>: what continues on the next page; null when only empty space would (AD19 rule 3a).</summary>
        public Block? Tail { get; }

        public double Shift { get; }

        public static SplitResult Move(double shift) => new SplitResult(SplitKind.Move, null, null, shift);
    }

    /// <summary>
    /// Splits a block at the bottom of the page body (AD19, K4, S3, WP8 cases w01–w05):
    /// <list type="number">
    /// <item>section keepTogether moves the block when its design height does not fit;</item>
    /// <item>a fixed piece straddling the cut, or a flow whose first line does not fit, moves the whole block, moved up so
    /// that its highest element starts at the top of the body (S3);</item>
    /// <item>a flow with keepTogether that would split moves the block, also when it is taller than a page (w03; it is then
    /// split on the new page with warning SR4030);</item>
    /// <item>otherwise every flow keeps the whole rows that fit and continues at the top of the next body; pieces below the
    /// cut keep their offset from it; when only empty space is left, nothing continues.</item>
    /// </list>
    /// At the top of a page nothing moves: what does not fit is split or overflows.
    /// </summary>
    internal static class Splitter
    {
        private const double Epsilon = 0.001;

        /// <param name="c">The space from the block's top to the bottom of the body.</param>
        /// <param name="atTop">The block starts at the top of an empty body: moving it would not help.</param>
        /// <param name="tooTall">Called for a keepTogether flow that has to be split at the top of a page.</param>
        public static SplitResult Split(Block b, double c, bool atTop, Action<Flow> tooTall)
        {
            if (b.Height <= c + Epsilon) return SplitResult.Fits;
            if (!atTop && b.KeepTogether && b.DesignHeight > c + Epsilon) return SplitResult.Move(0);

            bool straddles = !atTop && b.Pieces.Any(p => p.Top < c - Epsilon && p.Bottom > c + Epsilon);
            bool keepMoves = false;
            var splits = new Dictionary<Flow, (List<Row> Head, List<Row> Tail)>();
            foreach (Flow f in b.Flows)
            {
                if (f.Top + f.Height <= c + Epsilon || f.Top >= c - Epsilon) continue;
                double rowsTop = RowsTop(f);
                var (head, tail, emptyRest) = SplitRows(f, c - rowsTop, atTop && rowsTop <= Epsilon, tooTall);
                if (tail.Count == 0 && emptyRest) continue;   // a subreport section cut where only empty space follows
                if (head.Count == 0 || tail.Count == 0)
                {
                    // The first line does not fit, or all lines fit but the element's box crosses the cut: the element
                    // straddles the cut like a fixed one (S3).
                    if (!atTop) straddles = true;
                    continue;
                }
                if (f.KeepTogether)
                {
                    if (!atTop) keepMoves = true;
                    else tooTall(f);
                }
                splits.Add(f, (head, tail));
            }
            if (straddles)
            {
                double top = b.Pieces.Select(p => p.Top).Concat(b.Flows.Select(f => f.Top)).DefaultIfEmpty(0).Min();
                return SplitResult.Move(Math.Max(0, Math.Min(c, top)));
            }
            if (keepMoves) return SplitResult.Move(0);

            Block headBlock = b.Shell(c), tailBlock = b.Shell(0);
            // Both parts remember the duplicates: the tail is built again on its page, where its values are the ones printed.
            foreach (var d in b.Duplicates)
            {
                headBlock.Duplicates[d.Key] = d.Value;
                tailBlock.Duplicates[d.Key] = d.Value;
            }
            headBlock.Spans.AddRange(b.Spans);
            foreach (Piece p in b.Pieces)
            {
                if (p.Bottom <= c + Epsilon || p.Top < c - Epsilon) headBlock.Pieces.Add(p);
                else tailBlock.Pieces.Add(p.Shift(-c));
            }
            foreach (Flow f in b.Flows)
            {
                if (splits.TryGetValue(f, out var parts))
                {
                    headBlock.Flows.Add(f.With(f.Top, parts.Head, f.First));
                    tailBlock.Flows.Add(f.With(0, parts.Tail, false));
                }
                else if (f.Top >= c - Epsilon) tailBlock.Flows.Add(f.With(f.Top - c, f.Rows, f.First));
                else headBlock.Flows.Add(f);
            }
            if (tailBlock.Pieces.Count == 0 && tailBlock.Flows.Count == 0)
            {
                // AD19 rule 3a: everything printed above the cut; only empty space would continue.
                return new SplitResult(SplitKind.Split, b, null, 0);
            }
            // AD19 rule 4: after a split flow the continuation is as tall as its tallest part (w01, w05); without one it
            // keeps the rest of the section, its empty space included (S3).
            tailBlock.Height = splits.Count > 0
                ? Math.Max(0, tailBlock.Flows.Select(f => f.Top + f.Height).Concat(tailBlock.Pieces.Select(p => p.Bottom)).DefaultIfEmpty(0).Max())
                : b.Height - c;
            return new SplitResult(SplitKind.Split, headBlock, tailBlock, 0);
        }

        /// <summary>Where a fragment's rows start: a continuation of a subreport starts a gap lower (w05).</summary>
        public static double RowsTop(Flow f) => f.Top + (f.First ? 0 : f.Gap);

        /// <summary>The rows of a flow that fit into <paramref name="avail"/>, and the rest. A subreport's section is split itself.</summary>
        private static (List<Row> Head, List<Row> Tail, bool EmptyRest) SplitRows(Flow f, double avail, bool atTop, Action<Flow> tooTall)
        {
            var head = new List<Row>();
            var tail = new List<Row>();
            bool cut = false, emptyRest = false;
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
                bool first = atTop && head.Count == 0;
                if (row.Inner != null)
                {
                    SplitResult r = Split(row.Inner, avail - y, first, tooTall);
                    if (r.Kind == SplitKind.Split)
                    {
                        head.Add(new Row(r.Head!, row.DX) { Origin = row.Origin });
                        if (r.Tail != null) tail.Add(new Row(r.Tail, row.DX) { Origin = row.Origin });
                        else emptyRest = true;
                        continue;
                    }
                }
                if (first)
                {
                    // Nothing fits even at the top of a page: the row overflows the body rather than move forever.
                    head.Add(row);
                    y += row.Height;
                    continue;
                }
                tail.Add(row);
            }
            return (head, tail, emptyRest);
        }
    }
}
