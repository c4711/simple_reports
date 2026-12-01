using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SimpleReports.PageModel;
using SimpleReports.Pdf;

namespace SimpleReports.Compare.Tests
{
    /// <summary>
    /// Synthetic pages: our runs as Page Model texts and the reference as glyphs. Every glyph is half an em wide, a blank
    /// 0.28 em, on both sides.
    /// </summary>
    internal sealed class Kit
    {
        private readonly List<List<PageItem>> _ours = new List<List<PageItem>>();
        private readonly List<List<Glyph>> _reference = new List<List<Glyph>>();

        public const double Size = 10;

        public static double Width(string text, double size = Size) => text.Sum(c => c == ' ' ? 0.28 * size : 0.5 * size);

        /// <summary>A text of ours in a section's element.</summary>
        public Kit Ours(int page, double x, double y, string text, string section = "Details", string element = "T", Rect? clip = null)
        {
            while (_ours.Count < page) _ours.Add(new List<PageItem>());
            _ours[page - 1].Add(new TextItem(x, y, "f1", Size, "#000000", text, Width(text), false, clip, "section:" + section + "/elem:" + element));
            return this;
        }

        /// <summary>A text of the reference; blanks move on, they are no glyphs.</summary>
        public Kit Reference(int page, double x, double y, string text)
        {
            while (_reference.Count < page) _reference.Add(new List<Glyph>());
            foreach (char c in text)
            {
                if (c != ' ') _reference[page - 1].Add(new Glyph(c, x, x + 0.5 * Size, y, _reference[page - 1].Count));
                x += Width(c.ToString());
            }
            return this;
        }

        /// <summary>The same text on both sides.</summary>
        public Kit Both(int page, double x, double y, string text, string section = "Details", string element = "T") =>
            Ours(page, x, y, text, section, element).Reference(page, x, y, text);

        public PageModelDocument Model => new PageModelDocument("kit", new[] { new FontEntry("f1", "Kit", false, false, "kit.ttf", "sha256:0") },
            _ours.Select((items, i) => new Page(i + 1, i + 1, 595.28, 841.89, false, items)).ToList());

        /// <summary>New glyphs each time: a match marks them.</summary>
        public ReferencePdf Pdf => new ReferencePdf(_reference.Select(p => p.Select(g => new Glyph(g.Char, g.X, g.Right, g.Y, g.Order))));

        public TextMatch Match() => TextMatcher.Match(ExpectedRun.FromPageModel(Model), Pdf);

        public List<SectionDifference> Sections() => SectionSequence.Compare(Match(), _ours.Count, _reference.Count);

        public static byte[] Render(PageModelDocument model)
        {
            using (var stream = new MemoryStream())
            {
                PdfRenderer.Render(model, stream, new PdfOptions(new DateTime(2026, 12, 1, 9, 0, 0)));
                return stream.ToArray();
            }
        }
    }
}
