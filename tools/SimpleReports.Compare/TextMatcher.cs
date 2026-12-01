using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace SimpleReports.Compare
{
    internal enum RunResult
    {
        /// <summary>Content and position agree (spec §8.3: 2 pt, 1 line).</summary>
        Pass,

        /// <summary>The content is on the page, but outside the tolerance.</summary>
        Moved,

        /// <summary>The content is on a neighbouring page: a page-break difference.</summary>
        OtherPage,

        /// <summary>The paragraph's text is there, broken into lines differently (AD26).</summary>
        LineBreak,

        /// <summary>The content is not in the reference.</summary>
        Missing,
    }

    /// <summary>What became of one of our runs. <see cref="Dx"/> and <see cref="Dy"/> are reference minus ours.</summary>
    internal sealed class RunOutcome
    {
        public RunOutcome(ExpectedRun run)
        {
            Run = run;
        }

        public ExpectedRun Run { get; }
        public RunResult Result { get; set; } = RunResult.Missing;
        public double Dx { get; set; }
        public double Dy { get; set; }

        /// <summary>The reference page the run was found on; 0 when missing.</summary>
        public int FoundPage { get; set; }

        /// <summary>The reference shows only the part of the run inside its clip.</summary>
        public bool Clipped { get; set; }

        /// <summary>For a missing run: the unmatched text the reference shows in its place, or null.</summary>
        public string? ReferenceText { get; set; }
    }

    /// <summary>Text of the reference that none of our runs has.</summary>
    internal sealed record ExtraText(int Page, double X, double Y, string Text);

    internal sealed class TextMatch
    {
        public TextMatch(IReadOnlyList<RunOutcome> outcomes, IReadOnlyList<ExtraText> extra, int extraGlyphs, int glyphs, IReadOnlyList<(int Page, double Y)> extraLines)
        {
            Outcomes = outcomes;
            Extra = extra;
            ExtraGlyphs = extraGlyphs;
            Glyphs = glyphs;
            ExtraLines = extraLines;
        }

        /// <summary>In document order.</summary>
        public IReadOnlyList<RunOutcome> Outcomes { get; }

        /// <summary>Unmatched text, except what is shown in place of a missing run (<see cref="RunOutcome.ReferenceText"/>).</summary>
        public IReadOnlyList<ExtraText> Extra { get; }

        /// <summary>All unmatched glyphs, including those in place of a missing run.</summary>
        public int ExtraGlyphs { get; }

        public int Glyphs { get; }

        /// <summary>Baselines of the reference that hold extra text only.</summary>
        public IReadOnlyList<(int Page, double Y)> ExtraLines { get; }
    }

    /// <summary>
    /// Level 2 (spec §8.3, AD35, K14): finds each run of our Page Model among the reference's glyphs, by content without
    /// whitespace; the anchor is the start of the first glyph for every alignment. The steps go over all runs one after
    /// the other, longest runs first, so that no run takes glyphs that belong to another run in its own place:
    /// in place, within the tolerance, paragraphs broken differently, clipped text, near, anywhere on the page, on a
    /// neighbouring page. Away from its place a run must also be whole words of the reference, so that a wrong number is
    /// not found inside another one.
    /// </summary>
    internal sealed class TextMatcher
    {
        public const double ToleranceX = 2.0;
        public const double LineFactor = 1.2;

        /// <summary>A gap wider than this many em separates words (a blank has at least 0.25 em).</summary>
        private const double WordGap = 0.15;

        /// <summary>A gap wider than this many em separates two texts on one baseline.</summary>
        private const double TextGap = 1.0;

        private readonly ReferencePdf _reference;
        private readonly Dictionary<ExpectedRun, RunOutcome> _outcomes = new Dictionary<ExpectedRun, RunOutcome>();

        private TextMatcher(ReferencePdf reference)
        {
            _reference = reference;
        }

        /// <summary>Matches the runs; marks the glyphs of <paramref name="reference"/>, so an instance serves one match.</summary>
        public static TextMatch Match(IReadOnlyList<ExpectedRun> runs, ReferencePdf reference) => new TextMatcher(reference).Match(runs);

        private TextMatch Match(IReadOnlyList<ExpectedRun> runs)
        {
            List<ExpectedRun> visible = runs.Where(IsVisible).ToList();
            foreach (ExpectedRun run in visible) _outcomes.Add(run, new RunOutcome(run));

            Step(visible, r => Find(r, r.Page, ToleranceX, 0.5 * r.LineHeight, wholeWords: false), RunResult.Pass);
            Step(visible, r => Find(r, r.Page, ToleranceX, r.LineHeight, wholeWords: false), RunResult.Pass);
            LineBreaks(visible);
            Clipped(visible);
            Step(visible, r => Find(r, r.Page, double.MaxValue, 1.5 * r.LineHeight, wholeWords: true), RunResult.Moved);
            Step(visible, r => Find(r, r.Page, double.MaxValue, double.MaxValue, wholeWords: true), RunResult.Moved);
            foreach (int offset in new[] { -1, 1, -2, 2 })
                Step(visible, r => Find(r, r.Page + offset, double.MaxValue, double.MaxValue, wholeWords: true), RunResult.OtherPage);

            foreach (ExpectedRun run in visible.Where(r => _outcomes[r].Result == RunResult.Missing)) Claim(_outcomes[run]);
            // A clip that leaves less than a glyph of a run can hide it altogether.
            List<RunOutcome> outcomes = visible.Select(r => _outcomes[r])
                .Where(o => o.Result != RunResult.Missing || o.ReferenceText != null || VisibleWidth(o.Run) >= Math.Min(o.Run.Width, o.Run.Size)).ToList();

            List<ExtraText> extra = _reference.Lines.SelectMany((lines, p) => lines.Where(l => l.ByX).SelectMany(l => ExtraTexts(l, p + 1))).ToList();
            List<(int, double)> extraLines = _reference.Lines
                .SelectMany((lines, p) => lines.Where(l => l.ByX && l.Glyphs.All(g => !g.Used && !g.Claimed)).Select(l => (p + 1, l.Y))).ToList();
            return new TextMatch(outcomes, extra, _reference.Pages.Sum(p => p.Count(g => !g.Used)), _reference.Pages.Sum(p => p.Count), extraLines);
        }

        // ------------------------------------------------------------------ whole runs

        private void Step(List<ExpectedRun> runs, Func<ExpectedRun, Hit?> find, RunResult result)
        {
            foreach (ExpectedRun run in runs.Where(r => _outcomes[r].Result == RunResult.Missing)
                         .OrderByDescending(r => r.Content.Length).ThenBy(r => r.Page).ThenBy(r => r.Baseline).ThenBy(r => r.X).ToList())
            {
                Hit? hit = find(run);
                if (hit == null) continue;
                for (int i = hit.Start; i < hit.Start + run.Content.Length; i++) hit.Line.Glyphs[i].Used = true;
                RunOutcome outcome = _outcomes[run];
                outcome.Result = result;
                outcome.FoundPage = hit.Page;
                outcome.Dx = hit.Line.Glyphs[hit.Start].X - run.X;
                outcome.Dy = hit.Line.Glyphs[hit.Start].Y - run.Baseline;
            }
        }

        private sealed record Hit(int Page, GlyphLine Line, int Start);

        /// <summary>The nearest unused occurrence of the run's content on a page, at most the given distances away.</summary>
        private Hit? Find(ExpectedRun run, int page, double maxDx, double maxDy, bool wholeWords)
        {
            if (page < 1 || page > _reference.Lines.Count) return null;
            Hit? best = null;
            double bestCost = double.MaxValue;
            string want = run.Content;
            foreach (GlyphLine line in _reference.Lines[page - 1])
            {
                double dy = line.Y - run.Baseline;
                if (Math.Abs(dy) > maxDy) continue;
                for (int s = line.Text.IndexOf(want, StringComparison.Ordinal); s >= 0; s = line.Text.IndexOf(want, s + 1, StringComparison.Ordinal))
                {
                    double dx = line.Glyphs[s].X - run.X;
                    if (Math.Abs(dx) > maxDx) continue;
                    double cost = Math.Abs(dx) + 10 * Math.Abs(dy);
                    if (cost >= bestCost || !IsFree(line, s, want.Length) || (wholeWords && !IsWholeWords(line, s, want.Length, run.Size))) continue;
                    bestCost = cost;
                    best = new Hit(page, line, s);
                }
            }
            return best;
        }

        private static bool IsFree(GlyphLine line, int start, int length)
        {
            for (int i = start; i < start + length; i++)
                if (line.Glyphs[i].Used) return false;
            return true;
        }

        private static bool IsWholeWords(GlyphLine line, int start, int length, double size)
        {
            int end = start + length;
            return (start == 0 || IsWordEnd(line.Glyphs[start - 1], line.Glyphs[start], size)) && (end == line.Glyphs.Count || IsWordEnd(line.Glyphs[end - 1], line.Glyphs[end], size));
        }

        /// <summary>Whether a word ends between two neighbours of a line: a gap, a jump back (stream order) or a matched neighbour.</summary>
        private static bool IsWordEnd(Glyph left, Glyph right, double size) =>
            left.Used || right.Used || right.X - left.Right > WordGap * size || right.X < left.X;

        // ------------------------------------------------------------------ line breaks (AD26)

        /// <summary>
        /// Neighbouring lines of a paragraph that are not found as they are: their joined text, found in the reference with
        /// other line breaks, is a break difference and no missing text.
        /// </summary>
        private void LineBreaks(List<ExpectedRun> runs)
        {
            foreach (List<ExpectedRun> block in MissingBlocks(runs)) Reflow(block);

            // A paragraph that continues on the next page: the lines left over on both sides of the page break together.
            List<List<ExpectedRun>> blocks = MissingBlocks(runs);
            foreach (List<ExpectedRun> tail in blocks.Where(b => b[^1].Next == null && b[0].Source != null))
            {
                List<ExpectedRun>? head = blocks.FirstOrDefault(b => b[0].Previous == null && b[0].Page == tail[0].Page + 1 && b[0].Source == tail[0].Source);
                if (head != null && tail.Concat(head).All(r => _outcomes[r].Result == RunResult.Missing)) Reflow(tail.Concat(head).ToList());
            }
        }

        private List<List<ExpectedRun>> MissingBlocks(List<ExpectedRun> runs)
        {
            var blocks = new List<List<ExpectedRun>>();
            foreach (ExpectedRun run in runs.Where(r => _outcomes[r].Result == RunResult.Missing))
            {
                if (run.Previous != null && blocks.Count > 0 && blocks[^1][^1] == run.Previous) blocks[^1].Add(run);
                else blocks.Add(new List<ExpectedRun> { run });
            }
            return blocks;
        }

        private void Reflow(List<ExpectedRun> block)
        {
            // The joined content and the places in it where a line may end.
            var content = new StringBuilder();
            var breaks = new HashSet<int>();
            var starts = new List<int>();
            foreach (ExpectedRun run in block)
            {
                starts.Add(content.Length);
                foreach (char c in run.Text)
                    if (char.IsWhiteSpace(c)) breaks.Add(content.Length);
                    else content.Append(c);
                breaks.Add(content.Length);
            }
            if (!breaks.Any(b => b > 0 && b < content.Length)) return;   // one word cannot break
            string want = content.ToString();

            ExpectedRun first = block[0];
            double left = block.Min(r => r.X) - ToleranceX, right = block.Max(r => r.X + r.Width) + 3 * first.Size;
            IEnumerable<(int Page, GlyphLine Line)> candidates = new[] { first.Page, first.Page - 1, first.Page + 1 }.Where(p => p >= 1 && p <= _reference.Lines.Count)
                .SelectMany(p => _reference.Lines[p - 1].OrderBy(l => Math.Abs(l.Y - first.Baseline)).Select(l => (p, l)));
            foreach ((int page, GlyphLine line) in candidates)
            {
                List<Part>? parts = Walk(want, breaks, page, line, left, right, first.Size);
                if (parts == null) continue;
                // The same lines elsewhere have moved; they are no break difference.
                var ends = new List<int>();
                foreach (Part p in parts) ends.Add(p.Length + (ends.Count == 0 ? 0 : ends[^1]));
                if (ends.Take(ends.Count - 1).SequenceEqual(starts.Skip(1))) continue;
                List<(int Page, Glyph Glyph)> glyphs = parts.SelectMany(p => Enumerable.Range(p.Start, p.Length).Select(i => (p.Page, p.Line.Glyphs[i]))).ToList();
                foreach ((int _, Glyph glyph) in glyphs) glyph.Used = true;
                for (int i = 0; i < block.Count; i++)
                {
                    (int foundPage, Glyph start) = glyphs[starts[i]];
                    RunOutcome outcome = _outcomes[block[i]];
                    outcome.Result = RunResult.LineBreak;
                    outcome.FoundPage = foundPage;
                    outcome.Dx = start.X - block[i].X;
                    outcome.Dy = start.Y - block[i].Baseline;
                }
                return;
            }
        }

        private sealed record Part(int Page, GlyphLine Line, int Start, int Length);

        /// <summary>Follows <paramref name="want"/> over the lines of the reference from <paramref name="line"/> on; null when it is not there.</summary>
        private List<Part>? Walk(string want, HashSet<int> breaks, int page, GlyphLine line, double left, double right, double size)
        {
            Part? part = Longest(want, 0, breaks, page, line, left, right, size);
            if (part == null) return null;
            var parts = new List<Part> { part };
            int at = part.Length;
            while (at < want.Length)
            {
                Part last = parts[^1];
                Part? next = _reference.Lines[last.Page - 1].Where(l => l.Y > last.Line.Y + 0.5 * size && l.Y <= last.Line.Y + 2 * size)
                    .Select(l => Longest(want, at, breaks, last.Page, l, left, right, size)).OfType<Part>().OrderByDescending(p => p.Length).FirstOrDefault();
                // The rest of the paragraph on the next page: its topmost line that continues the text.
                if (next == null && last.Page == page && page < _reference.Lines.Count)
                    next = _reference.Lines[page].Select(l => Longest(want, at, breaks, page + 1, l, left, right, size)).OfType<Part>().FirstOrDefault();
                if (next == null) return null;
                parts.Add(next);
                at += next.Length;
            }
            return parts;
        }

        /// <summary>
        /// The longest stretch of unused glyphs that continues the text from <paramref name="at"/>, ends where a line may end and
        /// is all there is of its text on the line, so that the text is not put together from the beginnings of several records.
        /// </summary>
        private static Part? Longest(string want, int at, HashSet<int> breaks, int page, GlyphLine line, double left, double right, double size)
        {
            Part? best = null;
            for (int s = 0; s < line.Glyphs.Count; s++)
            {
                if (line.Glyphs[s].X < left || line.Glyphs[s].X > right) continue;
                if (s > 0 && !IsTextEnd(line.Glyphs[s - 1], line.Glyphs[s], size)) continue;
                int length = 0;
                for (int n = 0; s + n < line.Glyphs.Count && at + n < want.Length && !line.Glyphs[s + n].Used && line.Glyphs[s + n].Char == want[at + n]; n++)
                    if (breaks.Contains(at + n + 1) && (s + n + 1 == line.Glyphs.Count || IsTextEnd(line.Glyphs[s + n], line.Glyphs[s + n + 1], size))) length = n + 1;
                if (length > (best?.Length ?? 0)) best = new Part(page, line, s, length);
            }
            return best;
        }

        /// <summary>Whether two neighbours of a line belong to different texts: a gap wider than a blank, a jump back or a matched neighbour.</summary>
        private static bool IsTextEnd(Glyph left, Glyph right, double size) => left.Used || right.Used || right.X - left.Right > 0.6 * size || right.X < left.X;

        // ------------------------------------------------------------------ clipped text

        /// <summary>Runs wider than their clip: the printer driver leaves out glyphs that lie outside it (WP6).</summary>
        private void Clipped(List<ExpectedRun> runs)
        {
            foreach (ExpectedRun run in runs.Where(r => _outcomes[r].Result == RunResult.Missing && r.Page <= _reference.Lines.Count && VisibleWidth(r) < r.Width - 0.01)
                         .OrderByDescending(r => r.Content.Length).ToList())
            {
                double from = Math.Max(run.X, run.Clip!.X), to = Math.Min(run.X + run.Width, run.Clip.X + run.Clip.W);
                (GlyphLine Line, int Start, int Offset, int Length)? best = null;
                foreach (GlyphLine line in _reference.Lines[run.Page - 1].Where(l => Math.Abs(l.Y - run.Baseline) <= run.LineHeight))
                    for (int s = 0; s < line.Glyphs.Count; s++)
                    {
                        if (line.Glyphs[s].Used || line.Glyphs[s].X < from - 1.5 * run.Size || line.Glyphs[s].X > to) continue;
                        for (int offset = 0; offset < run.Content.Length; offset++)
                        {
                            int n = 0;
                            while (s + n < line.Glyphs.Count && offset + n < run.Content.Length && !line.Glyphs[s + n].Used && line.Glyphs[s + n].Char == run.Content[offset + n]) n++;
                            if (n == 0 || (best != null && n <= best.Value.Length)) continue;
                            Glyph first = line.Glyphs[s], last = line.Glyphs[s + n - 1];
                            bool startsThere = offset == 0 ? Math.Abs(first.X - run.X) <= ToleranceX : first.X <= from + run.Size;
                            bool endsThere = offset + n == run.Content.Length || last.Right >= to - run.Size;
                            if (startsThere && endsThere) best = (line, s, offset, n);
                        }
                    }
                if (best == null) continue;
                for (int i = 0; i < best.Value.Length; i++) best.Value.Line.Glyphs[best.Value.Start + i].Used = true;
                RunOutcome outcome = _outcomes[run];
                outcome.Result = RunResult.Pass;
                outcome.Clipped = true;
                outcome.FoundPage = run.Page;
                // Cut at the start, the place of the first visible glyph in the run is not known.
                outcome.Dx = best.Value.Offset == 0 ? best.Value.Line.Glyphs[best.Value.Start].X - run.X : 0;
                outcome.Dy = best.Value.Line.Glyphs[best.Value.Start].Y - run.Baseline;
            }
        }

        private static double VisibleWidth(ExpectedRun run) => run.Clip == null ? run.Width
            : Math.Max(0, Math.Min(run.X + run.Width, run.Clip.X + run.Clip.W) - Math.Max(run.X, run.Clip.X));

        /// <summary>A run that lies wholly outside its clip prints nothing and is not compared.</summary>
        private static bool IsVisible(ExpectedRun run) => run.Content.Length > 0
            && (run.Clip == null || (VisibleWidth(run) > 0 && run.Baseline + 0.3 * run.Size > run.Clip.Y && run.Baseline - run.Size < run.Clip.Y + run.Clip.H));

        // ------------------------------------------------------------------ leftovers

        /// <summary>The unmatched text the reference shows where a missing run should be.</summary>
        private void Claim(RunOutcome outcome)
        {
            ExpectedRun run = outcome.Run;
            if (run.Page > _reference.Lines.Count) return;
            GlyphLine? line = _reference.Lines[run.Page - 1].Where(l => l.ByX && Math.Abs(l.Y - run.Baseline) <= 0.5 * run.LineHeight && l.Glyphs.Any(g => IsThere(g, run)))
                .OrderBy(l => Math.Abs(l.Y - run.Baseline)).FirstOrDefault();
            if (line == null) return;
            int first = line.Glyphs.Select((g, i) => IsThere(g, run) ? i : -1).First(i => i >= 0);
            int last = first;
            while (first > 0 && Continues(line.Glyphs[first - 1], line.Glyphs[first], run.Size)) first--;
            while (last + 1 < line.Glyphs.Count && Continues(line.Glyphs[last], line.Glyphs[last + 1], run.Size)) last++;
            outcome.ReferenceText = TextOf(line, first, last, run.Size);
            for (int i = first; i <= last; i++) line.Glyphs[i].Claimed = true;
        }

        private static bool IsThere(Glyph g, ExpectedRun run) => !g.Used && !g.Claimed && g.Right > run.X - ToleranceX && g.X < run.X + run.Width + ToleranceX;

        private static bool Continues(Glyph left, Glyph right, double size) =>
            !left.Used && !right.Used && !left.Claimed && !right.Claimed && right.X - left.Right <= TextGap * size;

        private static IEnumerable<ExtraText> ExtraTexts(GlyphLine line, int page)
        {
            const double size = 10;   // the glyphs carry no size; it only decides where one text ends
            for (int i = 0; i < line.Glyphs.Count; i++)
            {
                if (line.Glyphs[i].Used || line.Glyphs[i].Claimed) continue;
                int last = i;
                while (last + 1 < line.Glyphs.Count && Continues(line.Glyphs[last], line.Glyphs[last + 1], size)) last++;
                yield return new ExtraText(page, line.Glyphs[i].X, line.Y, TextOf(line, i, last, size));
                i = last;
            }
        }

        private static string TextOf(GlyphLine line, int first, int last, double size)
        {
            var text = new StringBuilder();
            for (int i = first; i <= last; i++)
            {
                if (i > first && line.Glyphs[i].X - line.Glyphs[i - 1].Right > WordGap * size) text.Append(' ');
                text.Append(line.Glyphs[i].Char);
            }
            return text.ToString();
        }
    }
}
