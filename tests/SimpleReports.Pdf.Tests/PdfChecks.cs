using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using SimpleReports.PageModel;
using UglyToad.PdfPig.Content;
using PdfPigDocument = UglyToad.PdfPig.PdfDocument;

namespace SimpleReports.Pdf.Tests
{
    /// <summary>Checks of a rendered PDF against its Page Model, shared by the T-PDF tests.</summary>
    internal static class PdfChecks
    {
        public static readonly Encoding Latin1 = Encoding.GetEncoding(28591);

        /// <summary>The renderers the T-PDF tests run with: the product's (PDFsharp) and the new writer (WP31).</summary>
        public const string Product = "product", Writer = "writer";

        /// <summary>
        /// Golden Page Models the new writer cannot draw yet, with the reason. The tests expect a
        /// <see cref="NotSupportedException"/> for them, so a closed gap must leave the list; empty by WP31.7.
        /// </summary>
        public static readonly IReadOnlyDictionary<string, string> ExpectedGaps = new Dictionary<string, string>
        {
            { "lay08_spans_and_subreport.pagemodel.json", "boxes" },
            { "lay10_text_and_boxes.pagemodel.json", "boxes, underline, strike-through" },
            { "lay11_paper_custom.pagemodel.json", "boxes" },
            { "lay11_paper_fanfold.pagemodel.json", "dashed lines" },
            { "lay11_paper_landscape.pagemodel.json", "clipped text" },
            { "lay12_images.pagemodel.json", "images, boxes" },
        };

        /// <summary>True when the new writer has a gap for this golden file; checks that the gap is real.</summary>
        public static bool IsGap(string renderer, string name, PageModelDocument model, DateTime now)
        {
            if (renderer != Writer || !ExpectedGaps.ContainsKey(name)) return false;
            Xunit.Assert.Throws<NotSupportedException>(() => Render(model, now, renderer));
            return true;
        }

        /// <summary>The hash of a file as the Page Model lists it; the new writer checks it for fonts.</summary>
        public static string HashOf(string path)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return "sha256:" + BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
        }

        public static byte[] Render(PageModelDocument model, DateTime now, string renderer = Product) => Render(model, new PdfOptions(now), renderer);

        public static byte[] Render(PageModelDocument model, PdfOptions options, string renderer)
        {
            using (var stream = new MemoryStream())
            {
                if (renderer == Writer) SimpleReports.Pdf.Writer.PageModelPdfWriter.Render(model, stream, options);
                else PdfRenderer.Render(model, stream, options);
                return stream.ToArray();
            }
        }

        /// <summary>
        /// T-PDF-01: every text item of the Page Model is found in the PDF (PdfPig's letters, whitespace ignored) and its
        /// line start lies within <paramref name="tolerance"/> pt of the item's x and baseline.
        /// </summary>
        public static (int Checked, List<string> Failures) TextPositions(PageModelDocument model, byte[] pdf, double tolerance = 0.1)
        {
            var failures = new List<string>();
            int checkedLines = 0;
            using (PdfPigDocument document = PdfPigDocument.Open(pdf))
            {
                if (document.NumberOfPages != model.Pages.Count) failures.Add("pages: " + document.NumberOfPages + " in the PDF, " + model.Pages.Count + " in the Page Model");
                foreach (SimpleReports.PageModel.Page page in model.Pages)
                {
                    UglyToad.PdfPig.Content.Page pdfPage = document.GetPage(page.Number);
                    if (Math.Abs(pdfPage.Width - page.Width) > 0.01 || Math.Abs(pdfPage.Height - page.Height) > 0.01)
                        failures.Add("page " + page.Number + ": size " + pdfPage.Width + " x " + pdfPage.Height);
                    List<Letter> letters = pdfPage.Letters.ToList();
                    var used = new bool[letters.Count];
                    foreach (TextItem text in page.Items.OfType<TextItem>())
                    {
                        if (text.Text.Trim().Length == 0) continue;
                        checkedLines++;
                        if (!Find(letters, used, pdfPage.Height, text, out double dx, out double dy))
                            failures.Add("page " + page.Number + ": '" + text.Text + "' not found at " + text.X + "/" + text.Baseline);
                        else if (dx > tolerance || dy > tolerance)
                            failures.Add("page " + page.Number + ": '" + text.Text + "' off by " + dx + "/" + dy);
                    }
                }
            }
            return (checkedLines, failures);
        }

        /// <summary>The letters of a text item, in order, as PdfPig reads them: its widths come from the embedded font.</summary>
        public static List<Letter> LettersOf(UglyToad.PdfPig.Content.Page pdfPage, TextItem text)
        {
            List<Letter> letters = pdfPage.Letters.ToList();
            var used = new bool[letters.Count];
            if (!Find(letters, used, pdfPage.Height, text, out _, out _)) return new List<Letter>();
            return letters.Where((l, i) => used[i]).ToList();
        }

        /// <summary>The /BaseFont names of the PDF's fonts.</summary>
        public static List<string> BaseFonts(byte[] pdf) =>
            Regex.Matches(Latin1.GetString(pdf), @"/BaseFont\s*/([^/\s>\[]+)").Cast<Match>().Select(m => m.Groups[1].Value).Distinct().ToList();

        /// <summary>
        /// T-PDF-05: the cross-reference table is valid after the post-save layer: every in-use entry points at
        /// "n 0 obj" of its own number, and startxref points at the table.
        /// </summary>
        public static List<string> XrefProblems(byte[] pdf)
        {
            var problems = new List<string>();
            string raw = Latin1.GetString(pdf);
            Match start = Regex.Match(raw, @"startxref\s+(\d+)\s+%%EOF\s*$");
            if (!start.Success) return new List<string> { "no startxref at the end" };
            int xref = int.Parse(start.Groups[1].Value, CultureInfo.InvariantCulture);
            if (string.CompareOrdinal(raw, xref, "xref", 0, 4) != 0) return new List<string> { "startxref does not point at the xref table" };
            Match header = Regex.Match(raw.Substring(xref), @"^xref\s+(\d+)\s+(\d+)\s+");
            int first = int.Parse(header.Groups[1].Value, CultureInfo.InvariantCulture);
            int count = int.Parse(header.Groups[2].Value, CultureInfo.InvariantCulture);
            int at = xref + header.Length;
            for (int i = 0; i < count; i++)
            {
                string entry = raw.Substring(at + 20 * i, 18);
                if (entry[17] != 'n') continue;
                int offset = int.Parse(entry.Substring(0, 10), CultureInfo.InvariantCulture);
                string expected = (first + i).ToString(CultureInfo.InvariantCulture) + " 0 obj";
                if (string.CompareOrdinal(raw, offset, expected, 0, expected.Length) != 0) problems.Add("object " + (first + i) + " not at " + offset);
            }
            if (count < 2) problems.Add("xref with " + count + " entries");
            return problems;
        }

        /// <summary>T-PDF-08: /Length of every stream object leads exactly to its "endstream"; returns the number of streams.</summary>
        public static int CheckStreamLengths(byte[] pdf)
        {
            string raw = Latin1.GetString(pdf);
            MatchCollection streams = Regex.Matches(raw, @"/Length (\d+)>>\nstream\n");
            foreach (Match stream in streams)
            {
                int end = stream.Index + stream.Length + int.Parse(stream.Groups[1].Value, CultureInfo.InvariantCulture);
                Xunit.Assert.Equal("\nendstream\nendobj\n", raw.Substring(end, 18));
            }
            return streams.Count;
        }

        /// <summary>Finds an unused run of letters spelling the line (whitespace ignored) that starts near (x, baseline).</summary>
        private static bool Find(List<Letter> letters, bool[] used, double pageHeight, TextItem text, out double dx, out double dy)
        {
            string wanted = new string(text.Text.Where(c => c != ' ').ToArray());
            dx = dy = double.MaxValue;
            for (int i = 0; i < letters.Count; i++)
            {
                if (used[i]) continue;
                double x = letters[i].StartBaseLine.X;
                double y = pageHeight - letters[i].StartBaseLine.Y;
                if (Math.Abs(x - text.X) > 1 || Math.Abs(y - text.Baseline) > 1) continue;

                var spelled = new StringBuilder();
                var indices = new List<int>();
                for (int j = i; j < letters.Count && spelled.Length < wanted.Length; j++)
                {
                    if (letters[j].Value == " ") continue;
                    spelled.Append(letters[j].Value);
                    indices.Add(j);
                }
                if (spelled.ToString() != wanted) continue;

                foreach (int k in indices) used[k] = true;
                dx = Math.Abs(x - text.X);
                dy = Math.Abs(y - text.Baseline);
                return true;
            }
            return false;
        }
    }
}
