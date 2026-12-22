using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SimpleReports.PageModel;
using SimpleReports.Tests;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Graphics;
using Xunit;
using PdfPigDocument = UglyToad.PdfPig.PdfDocument;

namespace SimpleReports.Pdf.Tests
{
    /// <summary>
    /// T-PDF-03: lines, rectangles and images are drawn where the Page Model puts them, with its widths, colors, dash
    /// styles and fills, read back as paths and images by PdfPig. (Rotation is not a Page Model feature, SR1901; the PNG
    /// goldens come with the rasterizer of WP14.)
    /// </summary>
    public sealed class GraphicsPdfTests
    {
        private const double Height = 841.89;

        private static List<PdfPath> Paths(out IReadOnlyList<IPdfImage> images, string renderer = PdfChecks.Product)
        {
            string font = Path.Combine(TestPaths.Fonts, "LiberationSans-Regular.ttf");
            string image = Path.Combine(TestPaths.Root, "tests", "layout", "golden", "logo.png");
            var items = new PageItem[]
            {
                new LineItem(20, 100, 220, 100, 2, "#FF0000", "solid", "solid"),
                new LineItem(20, 120, 220, 120, 1, "#0000FF", "dash", "dash"),
                new LineItem(20, 140, 20, 340, 0.5, "#000000", "dot", "dot"),
                new RectItem(250, 100, 100, 50, null, 0, "solid", "#00FF00", 0, "fill"),
                new RectItem(250, 200, 100, 50, "#800000", 1.5, "solid", null, 0, "stroke"),
                new RectItem(250, 300, 100, 50, "#008000", 1, "dash", "#E0E0FF", 6, "rounded"),
                new ImageItem(400, 100, 60, 30, "i1", "stretch", null, "image"),
            };
            var model = new PageModelDocument("graphics", new[] { new FontEntry("f1", "Liberation Sans", false, false, font, PdfChecks.HashOf(font)) },
                new[] { new ImageEntry("i1", image, PdfChecks.HashOf(image), 8, 4) },
                new[] { new SimpleReports.PageModel.Page(1, 1, 595.28, Height, false, items) });
            using (PdfPigDocument document = PdfPigDocument.Open(PdfChecks.Render(model, new DateTime(2026, 11, 25), renderer)))
            {
                UglyToad.PdfPig.Content.Page page = document.GetPage(1);
                images = page.GetImages().ToList();
                return page.Paths.Where(p => !p.IsClipping).ToList();
            }
        }

        /// <summary>The path's box in Page Model coordinates (origin top left, y down).</summary>
        private static (double X, double Y, double W, double H) Box(PdfPath path)
        {
            PdfRectangle r = path.GetBoundingRectangle()!.Value;
            return (r.Left, Height - r.Top, r.Width, r.Height);
        }

        private static string Rgb(UglyToad.PdfPig.Graphics.Colors.IColor? color)
        {
            Assert.NotNull(color);
            (double r, double g, double b) = color!.ToRGBValues();
            return "#" + ((int)Math.Round(r * 255)).ToString("X2") + ((int)Math.Round(g * 255)).ToString("X2") + ((int)Math.Round(b * 255)).ToString("X2");
        }

        private static void Near(double expected, double actual, string what) =>
            Assert.True(Math.Abs(expected - actual) < 0.01, what + ": expected " + expected + ", got " + actual);

        private static PdfPath At(List<PdfPath> paths, double x, double y) =>
            paths.Single(p => Math.Abs(Box(p).X - x) < 1 && Math.Abs(Box(p).Y - y) < 1);

        [Theory]
        [InlineData(PdfChecks.Product)]
        [InlineData(PdfChecks.Writer)]
        public void LinesHaveTheirPositionWidthColorAndDash(string renderer)
        {
            List<PdfPath> paths = Paths(out _, renderer);

            PdfPath solid = At(paths, 20, 100);
            Assert.True(solid.IsStroked && !solid.IsFilled);
            Near(200, Box(solid).W, "solid line length");
            Near(0, Box(solid).H, "solid line height");
            Near(2, solid.LineWidth, "solid line width");
            Assert.Equal("#FF0000", Rgb(solid.StrokeColor));
            Assert.True(solid.LineDashPattern == null || solid.LineDashPattern.Value.Array.Count == 0);

            PdfPath dash = At(paths, 20, 120);
            Assert.Equal("#0000FF", Rgb(dash.StrokeColor));
            Near(1, dash.LineWidth, "dash line width");
            Assert.NotNull(dash.LineDashPattern);
            Assert.NotEmpty(dash.LineDashPattern!.Value.Array);

            PdfPath dot = At(paths, 20, 140);
            Near(200, Box(dot).H, "vertical line length");
            Near(0.5, dot.LineWidth, "dot line width");
            Assert.NotEmpty(dot.LineDashPattern!.Value.Array);
            Assert.NotEqual(dash.LineDashPattern!.Value.Array, dot.LineDashPattern!.Value.Array);
        }

        [Theory]
        [InlineData(PdfChecks.Product)]
        [InlineData(PdfChecks.Writer)]
        public void RectanglesHaveTheirBoxStrokeAndFill(string renderer)
        {
            List<PdfPath> paths = Paths(out _, renderer);

            PdfPath fill = At(paths, 250, 100);
            Assert.True(fill.IsFilled && !fill.IsStroked);
            Assert.Equal("#00FF00", Rgb(fill.FillColor));
            Near(100, Box(fill).W, "fill width");
            Near(50, Box(fill).H, "fill height");

            PdfPath stroke = At(paths, 250, 200);
            Assert.True(stroke.IsStroked && !stroke.IsFilled);
            Assert.Equal("#800000", Rgb(stroke.StrokeColor));
            Near(1.5, stroke.LineWidth, "stroke width");
            Near(100, Box(stroke).W, "stroke box width");

            // A rounded box is drawn with curves, filled and stroked, inside its box.
            PdfPath rounded = At(paths, 250, 300);
            Assert.True(rounded.IsFilled && rounded.IsStroked);
            Assert.Equal("#E0E0FF", Rgb(rounded.FillColor));
            Assert.Equal("#008000", Rgb(rounded.StrokeColor));
            Assert.Contains(rounded.SelectMany(s => s.Commands), c => c is PdfSubpath.BezierCurve);
            Assert.NotEmpty(rounded.LineDashPattern!.Value.Array);
            Near(100, Box(rounded).W, "rounded width");
            Near(50, Box(rounded).H, "rounded height");
        }

        [Theory]
        [InlineData(PdfChecks.Product)]
        [InlineData(PdfChecks.Writer)]
        public void AStretchedImageFillsItsBox(string renderer)
        {
            Paths(out IReadOnlyList<IPdfImage> images, renderer);
            PdfRectangle bounds = Assert.Single(images).BoundingBox;
            Near(400, bounds.Left, "image x");
            Near(Height - 100, bounds.Top, "image top");
            Near(60, bounds.Width, "image width");
            Near(30, bounds.Height, "image height");
        }
    }
}
