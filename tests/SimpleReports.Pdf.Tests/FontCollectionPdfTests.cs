using System;
using System.IO;
using System.Linq;
using SimpleReports.PageModel;
using SimpleReports.Tests;
using Xunit;
using PdfPigDocument = UglyToad.PdfPig.PdfDocument;

namespace SimpleReports.Pdf.Tests
{
    /// <summary>
    /// T-FONT-01 in the PDF: a face of a font collection (Page Model 1.2 <c>index</c>) is embedded as that face; two files
    /// with the same face name are drawn in one process (AD49).
    /// </summary>
    public sealed class FontCollectionPdfTests
    {
        private static byte[] Draw(string path, int index, string family, bool bold)
        {
            var fonts = new[] { new FontEntry("f1", family, bold, false, path, index, PdfChecks.HashOf(path)) };
            var items = new PageItem[] { new TextItem(50, 100, "f1", 12, "#000000", "Face", 30, false, null, null) };
            var model = new PageModelDocument("face", fonts, new[] { new Page(1, 1, 595.28, 841.89, false, items) });
            return PdfChecks.Render(model, new DateTime(2026, 11, 24));
        }

        [Fact]
        public void TwoFilesWithTheSameFaceNameRenderInOneProcess()
        {
            // Another version of a font (here: the same file with 4 bytes more) in a second font folder. Fonts are
            // told apart by their hash, not by their name.
            string original = Path.Combine(TestPaths.Fonts, "LiberationSerif-Italic.ttf");
            string other = Path.Combine(Path.GetTempPath(), "sr-version-" + Guid.NewGuid().ToString("N") + ".ttf");
            byte[] data = File.ReadAllBytes(original);
            Array.Resize(ref data, data.Length + 4);
            File.WriteAllBytes(other, data);
            try
            {
                Assert.NotEmpty(Draw(original, 0, "Liberation Serif", false));
                Assert.NotEmpty(Draw(other, 0, "Liberation Serif", false));
            }
            finally
            {
                File.Delete(other);
            }
        }

        [Fact]
        public void TheFaceOfACollectionIsEmbedded()
        {
            string ttc = Path.Combine(Path.GetTempPath(), "sr-pair-" + Guid.NewGuid().ToString("N") + ".ttc");
            File.WriteAllBytes(ttc, FontCollections.Build(Path.Combine(TestPaths.Fonts, "LiberationSans-Regular.ttf"), Path.Combine(TestPaths.Fonts, "LiberationSerif-Bold.ttf")));
            try
            {
                var fonts = new[]
                {
                    new FontEntry("f1", "Liberation Sans", false, false, ttc, 0, PdfChecks.HashOf(ttc)),
                    new FontEntry("f2", "Liberation Serif", true, false, ttc, 1, PdfChecks.HashOf(ttc)),
                };
                var items = new PageItem[]
                {
                    new TextItem(50, 100, "f1", 12, "#000000", "Sans face", 50, false, null, null),
                    new TextItem(50, 130, "f2", 12, "#000000", "Serif face", 60, false, null, null),
                };
                var model = new PageModelDocument("ttc", fonts, new[] { new Page(1, 1, 595.28, 841.89, false, items) });
                byte[] pdf = PdfChecks.Render(model, new DateTime(2026, 11, 24));

                using (PdfPigDocument document = PdfPigDocument.Open(pdf))
                {
                    var letters = document.GetPage(1).Letters.ToList();
                    Assert.Equal("SansfaceSerifface", string.Concat(letters.Select(l => l.Value)).Replace(" ", ""));
                    Assert.Contains("LiberationSans", (letters.First(l => l.Value == "S").FontName ?? "").Replace(" ", ""));
                    Assert.Contains("LiberationSerif", (letters.Last(l => l.Value == "S").FontName ?? "").Replace(" ", ""));
                }
            }
            finally
            {
                File.Delete(ttc);
            }
        }
    }
}
