using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using SimpleReports.Data;
using SimpleReports.Diagnostics;
using SimpleReports.PageModel;
using SimpleReports.Processing;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using Xunit;
using PdfPigDocument = UglyToad.PdfPig.PdfDocument;

namespace SimpleReports.Pdf.Tests
{
    /// <summary>T-PDF-01 and T-DET-01 on the phase 0b spike report, with the repository's Liberation fonts only.</summary>
    public sealed class SpikePdfTests
    {
        private static readonly DateTime Now = new DateTime(2026, 11, 19, 10, 30, 0);

        private static RenderResult Render()
        {
            var processor = new ReportProcessor(new ProcessorOptions(new[] { SimpleReports.Tests.TestPaths.Fonts }));
            var definition = processor.Load(SimpleReports.Tests.TestPaths.SpikeReport);
            var request = new RenderRequest(CultureInfo.GetCultureInfo("de-DE"), Now);
            return processor.Render(definition, request, new InMemoryDataProvider(SimpleReports.Tests.SpikeData.Orders()), CancellationToken.None);
        }

        private static byte[] Pdf(PageModelDocument model)
        {
            using (var stream = new MemoryStream())
            {
                PdfRenderer.Render(model, stream, new PdfOptions(Now));
                return stream.ToArray();
            }
        }

        [Fact]
        public void SpikeReportRendersWithFontSubstitutionWarningsOnly()
        {
            RenderResult result = Render();

            Assert.NotNull(result.PageModel);
            Assert.DoesNotContain(result.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
            // Arial is not in /fonts: Liberation Sans is used, and said so (SR4001).
            Assert.Contains(result.Diagnostics, d => d.Code == "SR4001");
            Assert.Equal(150, result.RowCount);
            Assert.True(result.PageModel!.Pages.Count >= 3, "pages: " + result.PageModel.Pages.Count);
        }

        [Fact]
        public void PdfTextLinesSitAtTheirPageModelPositions()
        {
            // T-PDF-01: PdfPig finds every text line within 0.1 pt of the Page Model.
            PageModelDocument model = Render().PageModel!;
            byte[] pdf = Pdf(model);

            var failures = new List<string>();
            int checkedLines = 0;
            using (PdfPigDocument document = PdfPigDocument.Open(pdf))
            {
                foreach (SimpleReports.PageModel.Page page in model.Pages)
                {
                    UglyToad.PdfPig.Content.Page pdfPage = document.GetPage(page.Number);
                    List<Letter> letters = pdfPage.Letters.ToList();
                    double height = pdfPage.Height;
                    var used = new bool[letters.Count];
                    foreach (TextItem text in page.Items.OfType<TextItem>())
                    {
                        checkedLines++;
                        if (!Find(letters, used, height, text, out double dx, out double dy))
                            failures.Add("page " + page.Number + ": '" + text.Text + "' not found at " + text.X + "/" + text.Baseline);
                        else if (dx > 0.1 || dy > 0.1)
                            failures.Add("page " + page.Number + ": '" + text.Text + "' off by " + dx + "/" + dy);
                    }
                }
            }

            Assert.True(checkedLines > 300, "lines checked: " + checkedLines);
            Assert.True(failures.Count == 0, string.Join("\n", failures.Take(20)));
        }

        [Fact]
        public void FontsAreEmbeddedAsSubsets()
        {
            byte[] pdf = Pdf(Render().PageModel!);
            string raw = Encoding.GetEncoding(28591).GetString(pdf);
            List<string> baseFonts = Regex.Matches(raw, @"/BaseFont\s*/([^/\s>\[]+)").Cast<Match>().Select(m => m.Groups[1].Value).Distinct().ToList();
            int fontFiles = Regex.Matches(raw, @"/FontFile2\s").Count;

            Assert.NotEmpty(baseFonts);
            Assert.All(baseFonts, b => Assert.Matches("^SR[A-Z]{4}\\+", b));
            Assert.Equal(baseFonts.Count, fontFiles);
        }

        [Fact]
        public void OutputIsByteIdenticalAcrossRuns()
        {
            // T-DET-01 within one runtime.
            byte[] first = Pdf(Render().PageModel!);
            byte[] second = Pdf(Render().PageModel!);
            Assert.Equal(first, second);
            Assert.Equal(PageModelJsonWriter.Write(Render().PageModel!), PageModelJsonWriter.Write(Render().PageModel!));
        }

        [Fact]
        public void XmpUuidsDeriveFromThePageModel()
        {
            // T-DET-02 (part): PDFsharp's Deflate output differs between net48 and net10 (AD24), so the XMP
            // UUIDs must not come from the file bytes. They are the two halves of the Page Model hash, and
            // the Page Model JSON is byte-identical on both runtimes.
            PageModelDocument model = Render().PageModel!;
            byte[] hash;
            using (var sha = System.Security.Cryptography.SHA256.Create())
                hash = sha.ComputeHash(Encoding.UTF8.GetBytes(PageModelJsonWriter.Write(model)));
            string raw = Encoding.GetEncoding(28591).GetString(Pdf(model));

            List<string> uuids = Regex.Matches(raw, @"uuid:[0-9a-f-]{36}").Cast<Match>().Select(m => m.Value.Substring(5).Replace("-", "")).ToList();
            Assert.Equal(2, uuids.Count);
            Assert.Equal(BitConverter.ToString(hash, 0, 16).Replace("-", "").ToLowerInvariant(), uuids[0]);
            Assert.Equal(BitConverter.ToString(hash, 16, 16).Replace("-", "").ToLowerInvariant(), uuids[1]);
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
