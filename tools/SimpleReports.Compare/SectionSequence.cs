using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace SimpleReports.Compare
{
    /// <summary>A page whose sections differ: the sequences as "PageHeader, Details × 40, PageFooter".</summary>
    internal sealed record SectionDifference(int Page, string Ours, string Reference);

    /// <summary>
    /// Level 1 (spec §8.3): the sequence of sections on each page. A PDF has no sections, so the reference's sequence is our
    /// section fragments where level 2 found their text; only that they are there and in which order counts, not which record
    /// they show (records with equal sort keys may trade places, Q38). A fragment whose text is not found counts as present
    /// when the reference shows other text in its place; a line of the reference with text we do not have counts as a section
    /// of its own. Sections without text cannot be seen.
    /// </summary>
    internal static class SectionSequence
    {
        /// <summary>A section printed up to this far (pt) from our place counts as in place, so near sections do not swap.</summary>
        private const double Snap = 3.0;

        public const string Unknown = "(text not in ours)";

        private sealed class Fragment
        {
            public Fragment(string section)
            {
                Section = section;
            }

            public string Section { get; }
            public HashSet<string> Elements { get; } = new HashSet<string>(StringComparer.Ordinal);
            public List<RunOutcome> Runs { get; } = new List<RunOutcome>();
            public double Top => Runs.Min(r => r.Run.Baseline);
        }

        public static List<SectionDifference> Compare(TextMatch match, int ourPages, int referencePages)
        {
            var ours = new Dictionary<int, List<(double Y, string Section)>>();
            var reference = new Dictionary<int, List<(double Y, string Section)>>();
            foreach (IGrouping<int, RunOutcome> page in match.Outcomes.GroupBy(o => o.Run.Page))
                foreach (Fragment f in Fragments(page))
                {
                    Add(ours, page.Key, f.Top, f.Section);
                    // Where most of its text is; text replaced by other text is in place.
                    var place = f.Runs.Where(r => r.Result != RunResult.Missing || r.ReferenceText != null)
                        .Select(r => (Page: r.Result == RunResult.Missing ? page.Key : r.FoundPage, r.Dy, Weight: r.Run.Content.Length))
                        .GroupBy(r => r.Page).OrderByDescending(g => g.Sum(r => r.Weight)).ThenBy(g => Math.Abs(g.Key - page.Key)).ThenBy(g => g.Key).FirstOrDefault();
                    if (place == null) continue;
                    double[] dys = place.Select(p => p.Dy).OrderBy(d => d).ToArray();
                    double dy = dys[dys.Length / 2];
                    Add(reference, place.Key, f.Top + (place.Key == page.Key && Math.Abs(dy) <= Snap ? 0 : dy), f.Section);
                }
            foreach ((int page, double y) in match.ExtraLines) Add(reference, page, y, Unknown);

            var differences = new List<SectionDifference>();
            for (int page = 1; page <= Math.Max(ourPages, referencePages); page++)
            {
                string a = Sequence(ours, page), b = Sequence(reference, page);
                if (a != b) differences.Add(new SectionDifference(page, a, b));
            }
            return differences;
        }

        /// <summary>Consecutive texts of one section, until an element comes a second time (the next record or line).</summary>
        private static IEnumerable<Fragment> Fragments(IEnumerable<RunOutcome> runs)
        {
            Fragment? current = null;
            foreach (RunOutcome run in runs)
            {
                (string section, string element) = Split(run.Run.Source);
                if (current == null || current.Section != section || current.Elements.Contains(element))
                {
                    if (current != null) yield return current;
                    current = new Fragment(section);
                }
                current.Elements.Add(element);
                current.Runs.Add(run);
            }
            if (current != null) yield return current;
        }

        /// <summary><c>subreport:Lines/section:Details/elem:Amount</c> as "Lines/Details" and "Amount".</summary>
        internal static (string Section, string Element) Split(string? source)
        {
            if (source == null) return ("(no section)", "");
            int elem = source.IndexOf("/elem:", StringComparison.Ordinal);
            string section = elem < 0 ? source : source.Substring(0, elem);
            return (section.Replace("subreport:", "").Replace("section:", ""), elem < 0 ? "" : source.Substring(elem + "/elem:".Length));
        }

        private static void Add(Dictionary<int, List<(double Y, string Section)>> pages, int page, double y, string section)
        {
            if (!pages.TryGetValue(page, out List<(double Y, string Section)>? list)) pages.Add(page, list = new List<(double, string)>());
            list.Add((y, section));
        }

        private static string Sequence(Dictionary<int, List<(double Y, string Section)>> pages, int page)
        {
            if (!pages.TryGetValue(page, out List<(double Y, string Section)>? list)) return "(nothing)";
            var parts = new List<(string Section, int Count)>();
            foreach ((double _, string section) in list.OrderBy(f => f.Y).ThenBy(f => f.Section, StringComparer.Ordinal))
            {
                if (parts.Count > 0 && parts[^1].Section == section) parts[^1] = (section, parts[^1].Count + 1);
                else parts.Add((section, 1));
            }
            return string.Join(", ", parts.Select(p => p.Count == 1 ? p.Section : p.Section + " × " + p.Count.ToString(CultureInfo.InvariantCulture)));
        }
    }
}
