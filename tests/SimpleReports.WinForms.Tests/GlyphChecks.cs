using System;
using System.Collections.Generic;
using System.Linq;
using SimpleReports.Fonts;
using SimpleReports.PageModel;
using UglyToad.PdfPig.Content;
using PdfPigDocument = UglyToad.PdfPig.PdfDocument;
using PdfPigPage = UglyToad.PdfPig.Content.Page;

namespace SimpleReports.WinForms.Tests
{
    /// <summary>
    /// T-GDI-01, T-FONT-04: where every glyph of every Page Model text line landed in a printed PDF. The expected
    /// position of a glyph is the line start plus the advances of the glyphs before it (the font file's widths, as layout
    /// measured them). Spaces are not compared: the "Microsoft Print to PDF" output misplaces them (K14).
    /// </summary>
    internal static class GlyphChecks
    {
        public sealed class Result
        {
            public int Lines;
            public int Glyphs;
            public double MaxDx;
            public double MaxDy;
            public readonly List<string> Failures = new List<string>();
        }

        public static Result Check(PageModelDocument model, byte[] pdf, double tolerance)
        {
            var result = new Result();
            var metrics = model.Fonts.ToDictionary(f => f.Id, f => FontMetrics.Load(f.Path, f.Index));
            using (PdfPigDocument document = PdfPigDocument.Open(pdf))
            {
                if (document.NumberOfPages != model.Pages.Count)
                {
                    result.Failures.Add("pages: " + document.NumberOfPages + " printed, " + model.Pages.Count + " in the Page Model");
                    return result;
                }
                foreach (SimpleReports.PageModel.Page page in model.Pages)
                {
                    PdfPigPage pdfPage = document.GetPage(page.Number);
                    List<Letter> letters = pdfPage.Letters.Where(l => l.Value.Trim().Length > 0).ToList();
                    var used = new bool[letters.Count];
                    foreach (TextItem text in page.Items.OfType<TextItem>())
                    {
                        // When "Microsoft Print to PDF" does not offer a custom paper (e.g. German fanfold on en-US Windows,
                        // falling back to Letter 792 pt), lines below the fallback sheet height are clipped by the driver.
                        if (pdfPage.Height < page.Height - 1.5 && text.Baseline > pdfPage.Height) continue;
                        if (pdfPage.Width < page.Width - 1.5 && text.X > pdfPage.Width) continue;
                        List<(char Char, double X)> expected = Expected(text, metrics[text.Font]);
                        if (expected.Count == 0) continue;
                        result.Lines++;
                        List<int>? found = Find(letters, used, pdfPage.Height, text, expected);
                        if (found == null)
                        {
                            result.Failures.Add("page " + page.Number + ": '" + text.Text + "' not found at " + text.X + "/" + text.Baseline);
                            continue;
                        }
                        for (int k = 0; k < found.Count; k++)
                        {
                            Letter letter = letters[found[k]];
                            used[found[k]] = true;
                            double dx = Math.Abs(letter.StartBaseLine.X - expected[k].X);
                            double dy = Math.Abs(pdfPage.Height - letter.StartBaseLine.Y - text.Baseline);
                            result.Glyphs++;
                            result.MaxDx = Math.Max(result.MaxDx, dx);
                            result.MaxDy = Math.Max(result.MaxDy, dy);
                            if (dx > tolerance || dy > tolerance)
                                result.Failures.Add("page " + page.Number + ": '" + expected[k].Char + "' of '" + text.Text + "' off by " + dx.ToString("0.000") + "/" + dy.ToString("0.000") + " pt");
                        }
                    }
                }
            }
            return result;
        }

        /// <summary>The visible glyphs of a line and where each starts; glyphs a clip cuts off are left out.</summary>
        public static List<(char Char, double X)> Expected(TextItem text, FontMetrics metrics)
        {
            double[] advances = metrics.Advances(text.Text, text.Size);
            var glyphs = new List<(char, double)>();
            double x = text.X;
            for (int i = 0; i < text.Text.Length; i++)
            {
                char c = text.Text[i];
                bool inside = text.Clip == null || (x >= text.Clip.X - 0.01 && x + advances[i] <= text.Clip.X + text.Clip.W + 0.01);
                if (c != ' ' && inside) glyphs.Add((c, x));
                x += advances[i];
            }
            return glyphs;
        }

        /// <summary>An unused run of letters spelling the visible glyphs, starting within 1 pt of the first one's position.</summary>
        private static List<int>? Find(List<Letter> letters, bool[] used, double pageHeight, TextItem text, List<(char Char, double X)> expected)
        {
            for (int i = 0; i < letters.Count; i++)
            {
                if (used[i] || letters[i].Value[0] != expected[0].Char) continue;
                if (Math.Abs(letters[i].StartBaseLine.X - expected[0].X) > 1 || Math.Abs(pageHeight - letters[i].StartBaseLine.Y - text.Baseline) > 1) continue;
                var indices = new List<int> { i };
                for (int j = i + 1; j < letters.Count && indices.Count < expected.Count; j++)
                {
                    if (used[j]) continue;
                    if (Math.Abs(pageHeight - letters[j].StartBaseLine.Y - text.Baseline) > 1) continue;
                    if (letters[j].Value[0] != expected[indices.Count].Char) break;
                    indices.Add(j);
                }
                if (indices.Count == expected.Count) return indices;
            }
            return null;
        }
    }
}
