using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SimpleReports.Compare;
using SimpleReports.PageModel;
using SkiaSharp;
using Xunit;

namespace SimpleReports.PdfVisual.Tests
{
    /// <summary>
    /// T-PDF-06 and T-PDF-07 on Page Models outside the repository (WP31.9, removal gate no. 5). Does nothing unless
    /// SR_PRIVATE_MODELS names a folder; every *.pagemodel.json below it is drawn with both renderers. Images are looked up
    /// below the same folder, fonts in the Windows fonts folder and in /fonts. The result, a line per file (same; KNOWN, for the two
    /// known reasons only; DIFFERENT), goes to
    /// SR_PRIVATE_RESULT, which must be a git-ignored place. SR_PRIVATE_SHARD (e.g. 2/6) takes a part of the files.
    /// </summary>
    public sealed class PrivateModelTests
    {
        [Fact]
        public void PrivatePagesLookAndSayTheSame()
        {
            string? root = Environment.GetEnvironmentVariable("SR_PRIVATE_MODELS"), result = Environment.GetEnvironmentVariable("SR_PRIVATE_RESULT");
            if (string.IsNullOrEmpty(root) || string.IsNullOrEmpty(result)) return;
            int[] shard = (Environment.GetEnvironmentVariable("SR_PRIVATE_SHARD") ?? "0/1").Split('/').Select(s => int.Parse(s, CultureInfo.InvariantCulture)).ToArray();

            string[] files = Directory.GetFiles(root, "*.pagemodel.json", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal).Where((_, i) => i % shard[1] == shard[0]).ToArray();
            string[] imageFolders = Directory.GetFiles(root, "*.*", SearchOption.AllDirectories)
                .Where(f => new[] { ".png", ".bmp", ".jpg", ".jpeg" }.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .Select(f => Path.GetDirectoryName(f)!).Distinct().ToArray();
            string[] fonts = { Environment.GetFolderPath(Environment.SpecialFolder.Fonts), SimpleReports.Tests.TestPaths.Fonts };
            Assert.NotEmpty(files);

            int failed = 0;
            using (var lines = new StreamWriter(result))
            {
                foreach (string file in files)
                {
                    string line;
                    try
                    {
                        // The images of the report itself first: other reports may have others under the same name.
                        IEnumerable<string> images = imageFolders.OrderByDescending(f => Common(f, file)).ThenBy(f => f, StringComparer.Ordinal);
                        line = Compare(PageModelJsonReader.ReadFile(file, fonts.Concat(images)));
                    }
                    catch (Exception e)
                    {
                        line = "ERROR\t" + e.GetType().Name + ": " + e.Message.Replace('\n', ' ').Replace('\r', ' ');
                    }
                    if (!line.StartsWith("same", StringComparison.Ordinal)) failed++;
                    lines.WriteLine(Path.GetRelativePath(root, file) + "\t" + line);
                }
            }
            Assert.True(failed == 0, failed + " of " + files.Length + " Page Models differ; see " + result);
        }

        private static string Compare(PageModelDocument model)
        {
            if (model.Pages.Count == 0) return "same\t0 pages";
            (byte[] reference, byte[] ours) = VisualDocuments.Render(model);
            List<string> contents = PageComparison.Contents(reference, ours, 0.4);
            int pages = 0, worstPage = 0;
            string first = "";
            for (int page = 0; page < model.Pages.Count; page++)
                using (SKBitmap a = PdfRaster.Page(reference, page, PageComparison.Dpi))
                using (SKBitmap b = PdfRaster.Page(ours, page, PageComparison.Dpi))
                {
                    (int outside, int worst, string where) = PageComparison.Pixels(a, b);
                    worstPage = Math.Max(worstPage, worst);
                    if (outside == 0) continue;
                    if (pages++ == 0) first = "page " + (page + 1) + " at " + where + ", " + outside + " pixels";
                }
            double shift = PageComparison.LargestShift(reference, ours);
            string numbers = model.Pages.Count + " pages\tworst " + worstPage + "\t" + ours.Length + " bytes, before " + reference.Length + "\tshift " + shift.ToString("F2", CultureInfo.InvariantCulture);
            if (contents.Count == 0 && pages == 0) return "same\t" + numbers;

            // Known reasons (doc/checks/WP31.9_gate.md): PDFsharp's rounded character widths add up in long lines, and a
            // missing character is copied as U+FFFD instead of a space. Everything else must still be the same.
            string rest = PageComparison.Contents(reference, ours, 1.0).FirstOrDefault(p => !p.Contains(" and '\uFFFD' ")) ?? "";
            for (int page = 0; rest.Length == 0 && page < model.Pages.Count; page++)
                using (SKBitmap a = PdfRaster.Page(reference, page, PageComparison.Dpi))
                using (SKBitmap b = PdfRaster.Page(ours, page, PageComparison.Dpi))
                {
                    (int outside, int worst, string where) = PageComparison.Pixels(a, b, 1 + (int)Math.Ceiling(shift * PageComparison.Dpi / 72));
                    if (outside > 0) rest = "page " + (page + 1) + " at " + where + ", " + outside + " pixels by up to " + worst;
                }
            return (rest.Length == 0 ? "KNOWN\t" : "DIFFERENT\t" + rest + "\t") + numbers + "\t" + pages + " pages look different (" + first + ")\t" + contents.Count + " contents: " + string.Join(" | ", contents.Take(3));
        }

        private static int Common(string a, string b)
        {
            int n = 0;
            while (n < a.Length && n < b.Length && a[n] == b[n]) n++;
            return n;
        }
    }
}
