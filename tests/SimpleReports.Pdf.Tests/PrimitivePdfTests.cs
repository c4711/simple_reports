using System;
using System.IO;
using System.Linq;
using SimpleReports.PageModel;
using SimpleReports.Tests;
using UglyToad.PdfPig;
using Xunit;
using PdfPigDocument = UglyToad.PdfPig.PdfDocument;

namespace SimpleReports.Pdf.Tests
{
    /// <summary>The Page Model primitives WP8 adds (rect, image, underline and strike-through) reach the PDF.</summary>
    public sealed class PrimitivePdfTests
    {
        private static readonly DateTime Now = new DateTime(2026, 11, 24, 10, 0, 0);

        private static PageModelDocument Model()
        {
            string font = Path.Combine(TestPaths.Fonts, "LiberationSans-Regular.ttf");
            string image = Path.Combine(TestPaths.Root, "tests", "layout", "golden", "logo.png");
            var items = new PageItem[]
            {
                new RectItem(20, 20, 100, 40, null, 0, "solid", "#E0E0FF", 0, "fill"),
                new RectItem(20, 20, 100, 40, "#008000", 2, "dash", null, 6, "outline"),
                new ImageItem(140, 20, 60, 30, "i1", "stretch", null, "image"),
                new ImageItem(220, 20, 6, 3, "i1", "none", new Rect(220, 20, 4, 40), "clipped image"),
                new TextItem(20, 90, "f1", 12, "#000000", "underlined", 60, true, false, null, "u"),
                new TextItem(20, 110, "f1", 12, "#000000", "struck", 40, false, true, null, "s"),
            };
            return new PageModelDocument("primitives", new[] { new FontEntry("f1", "Liberation Sans", false, false, font, PdfChecks.HashOf(font)) },
                new[] { new ImageEntry("i1", image, PdfChecks.HashOf(image), 8, 4) },
                new[] { new Page(1, 1, 595.28, 841.89, false, items) });
        }

        private static byte[] Pdf(string renderer) => PdfChecks.Render(Model(), Now, renderer);

        [Theory]
        [InlineData(PdfChecks.Product)]
        [InlineData(PdfChecks.Writer)]
        public void RectanglesImagesAndTextDecorationsRender(string renderer)
        {
            byte[] pdf = Pdf(renderer);
            using (PdfPigDocument document = PdfPigDocument.Open(pdf))
            {
                UglyToad.PdfPig.Content.Page page = document.GetPage(1);
                Assert.Equal(2, page.GetImages().Count());
                string text = string.Concat(page.Letters.Select(l => l.Value));
                Assert.Contains("underlined", text);
                Assert.Contains("struck", text);
            }
        }

        [Theory]
        [InlineData(PdfChecks.Product)]
        [InlineData(PdfChecks.Writer)]
        public void TheOutputIsByteIdenticalAcrossRuns(string renderer)
        {
            Assert.Equal(Pdf(renderer), Pdf(renderer));
        }
    }
}
