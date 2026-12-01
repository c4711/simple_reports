using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SimpleReports.Fonts;
using SimpleReports.PageModel;

namespace SimpleReports.Compare
{
    /// <summary>
    /// One expected text run: one line of a text object from our Page Model (AD35). Blank lines are no runs.
    /// </summary>
    internal sealed class ExpectedRun
    {
        public ExpectedRun(int page, double x, double baseline, double size, string text, string? source, double width, Rect? clip = null)
        {
            Page = page;
            X = x;
            Baseline = baseline;
            Size = size;
            Text = text;
            Source = source;
            Width = width;
            Clip = clip;
            Content = Normalize(text);
        }

        public int Page { get; }

        /// <summary>The start of the first visible glyph: after leading blanks (S3).</summary>
        public double X { get; }

        public double Baseline { get; }
        public double Size { get; }
        public string Text { get; }

        /// <summary>The text without whitespace, which is what is compared (K14).</summary>
        public string Content { get; }

        public string? Source { get; }

        /// <summary>The measured width from <see cref="X"/> to the end of the line.</summary>
        public double Width { get; }

        public Rect? Clip { get; }

        /// <summary>One line, in the sense of the vertical tolerance (spec §8.3).</summary>
        public double LineHeight => TextMatcher.LineFactor * Size;

        /// <summary>The paragraph line before and after this run (same element, on the same page); null when there is none.</summary>
        public ExpectedRun? Previous { get; set; }

        public ExpectedRun? Next { get; set; }

        public static string Normalize(string s) => new string(s.Where(c => !char.IsWhiteSpace(c)).ToArray());

        /// <summary>
        /// The runs of a Page Model in document order. Leading blanks are measured with the font file; when it is not
        /// resolved (a Page Model read without its font folders), a blank counts 0.278 em, its width in Arial.
        /// </summary>
        public static IReadOnlyList<ExpectedRun> FromPageModel(PageModelDocument model)
        {
            var metrics = new Dictionary<string, FontMetrics?>(StringComparer.Ordinal);
            var runs = new List<ExpectedRun>();
            foreach (Page page in model.Pages)
            {
                ExpectedRun? last = null;
                foreach (TextItem t in page.Items.OfType<TextItem>().Where(t => !string.IsNullOrWhiteSpace(t.Text)))
                {
                    double lead = Lead(model, t, metrics);
                    var run = new ExpectedRun(page.Number, t.X + lead, t.Baseline, t.Size, t.Text, t.Source, t.Width - lead, t.Clip);
                    if (last != null && run.Source != null && last.Source == run.Source && run.Baseline > last.Baseline && run.Baseline - last.Baseline <= 2 * run.Size)
                    {
                        last.Next = run;
                        run.Previous = last;
                    }
                    runs.Add(run);
                    last = run;
                }
            }
            return runs;
        }

        private static double Lead(PageModelDocument model, TextItem t, Dictionary<string, FontMetrics?> cache)
        {
            int n = 0;
            while (char.IsWhiteSpace(t.Text[n])) n++;
            if (n == 0) return 0;
            if (!cache.TryGetValue(t.Font, out FontMetrics? font))
            {
                FontEntry entry = model.Fonts.First(f => f.Id == t.Font);
                font = Path.IsPathRooted(entry.Path) && File.Exists(entry.Path) ? FontMetrics.Load(entry.Path, entry.Index) : null;
                cache.Add(t.Font, font);
            }
            return font != null ? font.Advances(t.Text.Substring(0, n), t.Size).Sum() : n * 0.278 * t.Size;
        }
    }
}
