using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace SimpleReports.Compare
{
    /// <summary>One expected text run: one line of a text object from our Page Model (AD35).</summary>
    internal sealed record ExpectedRun(int Page, double X, double Baseline, double Size, string Text, string? Source);

    /// <summary>One glyph of the reference PDF, y measured from the top of the page; <see cref="Order"/> is its position in the content stream.</summary>
    internal sealed record Glyph(char Char, double X, double Y, int Order);

    internal enum RunResult
    {
        Pass,
        Moved,
        OtherPage,
        Missing,
    }

    internal sealed record RunOutcome(ExpectedRun Run, RunResult Result, double Dx, double Dy, int FoundPage);

    internal sealed class DiffReport
    {
        public required int ReferencePages { get; init; }
        public required int OurPages { get; init; }
        public required IReadOnlyList<RunOutcome> Runs { get; init; }
        public required int ExtraGlyphs { get; init; }
        public required int ReferenceGlyphs { get; init; }

        /// <summary>Level 1 (spec §8.3): the page counts must match exactly.</summary>
        public bool Level1Pass => ReferencePages == OurPages;

        public int Passed => Runs.Count(r => r.Result == RunResult.Pass);

        /// <summary>Level 2 (spec §8.3, Q14): share of runs found within 2 pt horizontally and 1 line vertically.</summary>
        public double Level2Score => Runs.Count == 0 ? 1 : (double)Passed / Runs.Count;
    }

    /// <summary>
    /// <c>sr diff</c> levels 1 and 2 (spec §8.3, AD35, K14). Runs come from our Page Model; the reference PDF's glyphs are
    /// matched to them, longest runs first, by content with all whitespace removed, on the same page within one line of the
    /// expected baseline. The anchor is the start of the first glyph for every alignment. A run whose content is found only
    /// on another page is reported as <see cref="RunResult.OtherPage"/> (it fails level 2; it shows a page-break difference).
    /// </summary>
    internal static class TextDiff
    {
        public const double ToleranceX = 2.0;
        public const double LineFactor = 1.2;

        public static IReadOnlyList<ExpectedRun> ReadPageModel(string path, out int pages)
        {
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllBytes(path));
            var runs = new List<ExpectedRun>();
            JsonElement pageArray = doc.RootElement.GetProperty("pages");
            pages = pageArray.GetArrayLength();
            foreach (JsonElement page in pageArray.EnumerateArray())
            {
                int number = page.GetProperty("number").GetInt32();
                foreach (JsonElement item in page.GetProperty("items").EnumerateArray())
                {
                    if (item.GetProperty("kind").GetString() != "text") continue;
                    runs.Add(new ExpectedRun(
                        number,
                        item.GetProperty("x").GetDouble(),
                        item.GetProperty("baseline").GetDouble(),
                        item.GetProperty("size").GetDouble(),
                        item.GetProperty("text").GetString() ?? "",
                        item.TryGetProperty("src", out JsonElement src) ? src.GetString() : null));
                }
            }
            return runs;
        }

        public static List<List<Glyph>> ReadPdf(string path)
        {
            using PdfDocument doc = PdfDocument.Open(path);
            var pages = new List<List<Glyph>>();
            foreach (Page p in doc.GetPages())
                pages.Add(p.Letters.Where(l => l.Value.Length > 0 && !char.IsWhiteSpace(l.Value[0]))
                    .Select((l, i) => new Glyph(l.Value[0], l.StartBaseLine.X, p.Height - l.StartBaseLine.Y, i)).ToList());
            return pages;
        }

        public static DiffReport Diff(IReadOnlyList<ExpectedRun> runs, int ourPages, List<List<Glyph>> reference)
        {
            // Baselines per page (0.6 pt tolerance), each sorted by x and, as a second line, in content-stream order:
            // text objects that overlap on one baseline (an overflowing field) interleave by x but not in the stream.
            var lines = reference.Select(Baselines).ToList();
            var used = lines.Select(_ => new HashSet<Glyph>()).ToList();   // per page; a glyph sits in up to two orderings
            var outcomes = new List<RunOutcome>();

            foreach (ExpectedRun run in runs.OrderByDescending(r => Normalize(r.Text).Length).ThenBy(r => r.Page).ThenBy(r => r.Baseline).ThenBy(r => r.X))
            {
                string want = Normalize(run.Text);
                if (want.Length == 0) continue;

                var hit = Find(lines, used, run, want, run.Page, nearOnly: true);
                if (hit != null)
                {
                    Mark(lines, used, hit.Value, want.Length);
                    bool ok = Math.Abs(hit.Value.Dx) <= ToleranceX && Math.Abs(hit.Value.Dy) <= LineFactor * run.Size;
                    outcomes.Add(new RunOutcome(run, ok ? RunResult.Pass : RunResult.Moved, hit.Value.Dx, hit.Value.Dy, run.Page));
                    continue;
                }

                // Not on its page: look on the neighbouring pages (a page-break difference), anywhere on the page.
                (int Page, int Line, int Start, double Dx, double Dy)? other = null;
                foreach (int page in new[] { run.Page - 1, run.Page + 1, run.Page - 2, run.Page + 2 })
                {
                    other = Find(lines, used, run, want, page, nearOnly: false);
                    if (other != null) break;
                }
                if (other != null)
                {
                    Mark(lines, used, other.Value, want.Length);
                    outcomes.Add(new RunOutcome(run, RunResult.OtherPage, other.Value.Dx, other.Value.Dy, other.Value.Page));
                }
                else
                {
                    outcomes.Add(new RunOutcome(run, RunResult.Missing, 0, 0, 0));
                }
            }

            int total = reference.Sum(p => p.Count);
            int extra = reference.Select((p, i) => p.Count(g => !used[i].Contains(g))).Sum();

            return new DiffReport
            {
                ReferencePages = reference.Count,
                OurPages = ourPages,
                Runs = outcomes,
                ExtraGlyphs = extra,
                ReferenceGlyphs = total,
            };
        }

        private static (int Page, int Line, int Start, double Dx, double Dy)? Find(
            List<List<List<Glyph>>> lines, List<HashSet<Glyph>> used, ExpectedRun run, string want, int page, bool nearOnly)
        {
            if (page < 1 || page > lines.Count) return null;
            var pageLines = lines[page - 1];
            (int, int, int, double, double)? best = null;
            double bestCost = double.MaxValue;
            for (int li = 0; li < pageLines.Count; li++)
            {
                List<Glyph> b = pageLines[li];
                double dy = b[0].Y - run.Baseline;
                if (nearOnly && Math.Abs(dy) > 1.5 * LineFactor * run.Size) continue;
                string have = new string(b.Select(g => g.Char).ToArray());
                for (int s = have.IndexOf(want, StringComparison.Ordinal); s >= 0; s = have.IndexOf(want, s + 1, StringComparison.Ordinal))
                {
                    bool free = true;
                    for (int i = s; i < s + want.Length; i++) free &= !used[page - 1].Contains(b[i]);
                    if (!free) continue;
                    double dx = b[s].X - run.X;
                    double cost = Math.Abs(dx) + 10 * Math.Abs(dy);
                    if (cost < bestCost)
                    {
                        bestCost = cost;
                        best = (page, li, s, dx, dy);
                    }
                }
            }
            return best;
        }

        private static void Mark(List<List<List<Glyph>>> lines, List<HashSet<Glyph>> used, (int Page, int Line, int Start, double Dx, double Dy) hit, int length)
        {
            List<Glyph> b = lines[hit.Page - 1][hit.Line];
            for (int i = hit.Start; i < hit.Start + length; i++) used[hit.Page - 1].Add(b[i]);
        }

        private static List<List<Glyph>> Baselines(List<Glyph> glyphs)
        {
            var groups = new List<List<Glyph>>();
            foreach (Glyph g in glyphs.OrderBy(g => g.Y))
            {
                if (groups.Count > 0 && Math.Abs(groups[^1][0].Y - g.Y) <= 0.6) groups[^1].Add(g);
                else groups.Add(new List<Glyph> { g });
            }
            var result = new List<List<Glyph>>();
            foreach (List<Glyph> g in groups)
            {
                var byX = g.OrderBy(x => x.X).ToList();
                var byStream = g.OrderBy(x => x.Order).ToList();
                result.Add(byX);
                if (!byX.SequenceEqual(byStream)) result.Add(byStream);
            }
            return result;
        }

        public static string Normalize(string s) => new string(s.Where(c => !char.IsWhiteSpace(c)).ToArray());
    }
}
