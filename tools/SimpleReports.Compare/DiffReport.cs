using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SimpleReports.PageModel;
using SkiaSharp;

namespace SimpleReports.Compare
{
    /// <summary>The pixel level of one page: informational (spec §8.3). <see cref="Png"/> is null for pages not shown.</summary>
    internal sealed record PixelPage(int Page, double Score, byte[]? Png);

    /// <summary>The comparison of a reference PDF with our Page Model on the three levels of spec §8.3.</summary>
    internal sealed class DiffReport
    {
        /// <summary>Q14: the share of runs that must pass.</summary>
        public const double Level2Required = 0.9;

        /// <summary>At most this many page images go into the HTML report, so that a long report stays readable.</summary>
        public const int MaxImages = 50;

        private DiffReport(string name, string referenceFile, string oursFile, int referencePages, int ourPages, TextMatch text, IReadOnlyList<SectionDifference> sections,
            IReadOnlyList<LineDifference> lines)
        {
            Name = name;
            ReferenceFile = referenceFile;
            OursFile = oursFile;
            ReferencePages = referencePages;
            OurPages = ourPages;
            Text = text;
            Sections = sections;
            Lines = lines;
        }

        public string Name { get; }
        public string ReferenceFile { get; }
        public string OursFile { get; }
        public int ReferencePages { get; }
        public int OurPages { get; }
        public TextMatch Text { get; }

        /// <summary>The pages whose section sequence differs.</summary>
        public IReadOnlyList<SectionDifference> Sections { get; }

        /// <summary>Lines, box edges and borders that only one side draws.</summary>
        public IReadOnlyList<LineDifference> Lines { get; }

        /// <summary>Remarks for the reader, e.g. why there is no pixel level.</summary>
        public List<string> Notes { get; } = new List<string>();

        /// <summary>Null when the pixel level was not run.</summary>
        public IReadOnlyList<PixelPage>? Pixels { get; private set; }

        public int Dpi { get; private set; }

        /// <summary>Level 1: the page counts and each page's sequence of sections must match exactly.</summary>
        public bool Level1Pass => ReferencePages == OurPages && Sections.Count == 0;

        public int Runs => Text.Outcomes.Count;

        public int Count(RunResult result) => Text.Outcomes.Count(o => o.Result == result);

        /// <summary>Level 2: the share of runs within 2 pt horizontally and one line vertically.</summary>
        public double Level2Score => Runs == 0 ? 1 : (double)Count(RunResult.Pass) / Runs;

        public bool Level2Pass => Level2Score >= Level2Required;

        /// <summary>Test plan §5: all text is there with equal content, and the reference has no other text.</summary>
        public bool ContentPass => Count(RunResult.Missing) == 0 && Text.ExtraGlyphs == 0;

        /// <summary>Both sides draw the same lines, box edges and borders.</summary>
        public bool LinesPass => Lines.Count == 0;

        public bool Pass => Level1Pass && Level2Pass && ContentPass && LinesPass;

        /// <summary>The mean score of the pages, or null without the pixel level.</summary>
        public double? PixelScore => Pixels == null || Pixels.Count == 0 ? null : Pixels.Average(p => p.Score);

        /// <summary>Levels 1 and 2, content and lines. Throws <see cref="InvalidReferenceException"/>.</summary>
        public static DiffReport Compare(string name, string referenceFile, byte[] reference, string oursFile, PageModelDocument ours)
        {
            ReferencePdf pdf = IsEmptyReference(referenceFile) ? EmptyReference(reference) : ReferencePdf.Read(reference);
            TextMatch text = TextMatcher.Match(ExpectedRun.FromPageModel(ours), pdf);
            return new DiffReport(name, referenceFile, oursFile, pdf.Pages.Count, ours.Pages.Count, text, SectionSequence.Compare(text, ours.Pages.Count, pdf.Pages.Count),
                LineMatcher.Compare(ours, pdf));
        }

        /// <summary>The name of the file CrystalBridge render writes when Crystal printed nothing (AD46): <c>crystal.empty.json</c>.</summary>
        public const string EmptySuffix = ".empty.json";

        public static bool IsEmptyReference(string file) => file.EndsWith(EmptySuffix, StringComparison.OrdinalIgnoreCase);

        /// <summary>A reference without pages; the file must be the JSON CrystalBridge writes, with "pages": 0.</summary>
        private static ReferencePdf EmptyReference(byte[] file)
        {
            try
            {
                using (System.Text.Json.JsonDocument json = System.Text.Json.JsonDocument.Parse(file))
                    if (json.RootElement.TryGetProperty("pages", out System.Text.Json.JsonElement pages) && pages.GetInt32() == 0)
                        return new ReferencePdf(Array.Empty<IEnumerable<Glyph>>());
            }
            catch (Exception ex) when (ex is System.Text.Json.JsonException || ex is InvalidOperationException || ex is FormatException)
            {
                throw new InvalidReferenceException("It is no JSON of a run without pages: " + ex.Message, ex);
            }
            throw new InvalidReferenceException("It does not say \"pages\": 0.", new FormatException());
        }

        /// <summary>Level 3: scores of all pages; images of the first page and of the pages that differ on level 1 or 2.</summary>
        public void ComparePixels(byte[] reference, byte[] ours, int dpi)
        {
            var shown = new HashSet<int>(PagesWithDifferences()) { 1 };
            int images = 0;
            var pages = new List<PixelPage>();
            for (int page = 1; page <= Math.Min(ReferencePages, OurPages); page++)
                using (SKBitmap a = PdfRaster.Page(reference, page - 1, dpi))
                using (SKBitmap b = PdfRaster.Page(ours, page - 1, dpi))
                using (PixelDiff diff = PixelDiff.Compare(a, b))
                {
                    bool image = shown.Contains(page) && images < MaxImages;
                    if (image) images++;
                    pages.Add(new PixelPage(page, diff.Score, image ? PdfRaster.Png(diff.Image) : null));
                }
            int wanted = shown.Count(p => p <= pages.Count);
            if (wanted > images) Notes.Add("Page images: the first " + Number(images) + " of " + Number(wanted) + " pages to show.");
            Dpi = dpi;
            Pixels = pages;
        }

        /// <summary>The pages on which something differs, ours or the reference's.</summary>
        public IEnumerable<int> PagesWithDifferences() =>
            Text.Outcomes.Where(o => o.Result != RunResult.Pass).Select(o => o.Run.Page)
                .Concat(Text.Extra.Select(e => e.Page)).Concat(Sections.Select(s => s.Page))
                .Concat(Lines.Select(l => l.Page)).Distinct().OrderBy(p => p);

        /// <summary>One line for the console.</summary>
        public string Summary()
        {
            string line = Name + ": " + Word(Pass) + "; level 1 " + Word(Level1Pass) + " (pages " + Number(OurPages) + " vs " + Number(ReferencePages)
                + (Sections.Count > 0 ? ", sections differ on " + Number(Sections.Count) + (Sections.Count == 1 ? " page" : " pages") : "") + "); level 2 " + Word(Level2Pass)
                + " " + Percent(Level2Score) + " (" + Number(Count(RunResult.Pass)) + "/" + Number(Runs) + "), moved " + Number(Count(RunResult.Moved)) + ", other page "
                + Number(Count(RunResult.OtherPage)) + ", line breaks " + Number(Count(RunResult.LineBreak)) + "; content " + Word(ContentPass) + ", missing "
                + Number(Count(RunResult.Missing)) + ", extra glyphs " + Number(Text.ExtraGlyphs) + " of " + Number(Text.Glyphs)
                + "; lines " + Word(LinesPass) + ", only ours " + Number(Lines.Count(l => l.Ours)) + ", only the reference " + Number(Lines.Count(l => !l.Ours));
            return PixelScore == null ? line : line + "; pixels " + Percent(PixelScore.Value);
        }

        internal static string Word(bool pass) => pass ? "PASS" : "FAIL";

        internal static string Number(int n) => n.ToString(CultureInfo.InvariantCulture);

        /// <summary>One decimal, rounded down, so that 100.0 % means all.</summary>
        internal static string Percent(double share) => (Math.Floor(share * 1000 + 1e-9) / 10).ToString("F1", CultureInfo.InvariantCulture) + " %";
    }
}
