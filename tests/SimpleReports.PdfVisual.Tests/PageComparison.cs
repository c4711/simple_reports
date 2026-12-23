using System;
using System.Collections.Generic;
using System.Linq;
using SkiaSharp;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Graphics;

namespace SimpleReports.PdfVisual.Tests
{
    /// <summary>Compares two PDFs of one Page Model: what a reader sees (T-PDF-06) and what the files say (T-PDF-07).</summary>
    internal static class PageComparison
    {
        public const int Dpi = 300;
        public const int Tolerance = 64;

        /// <summary>
        /// T-PDF-06: every colour value of a pixel lies in the range of the 3 x 3 pixels around it in the other image, give or
        /// take <see cref="Tolerance"/>, in both directions. A character that falls on another fraction of a pixel passes;
        /// something missing, added, or moved by more than a pixel (0.24 pt) does not.
        /// <paramref name="reach"/> widens the range for pages whose text is known to be shifted.
        /// Returns the number of pixels outside, the largest excess over the range and the first place in pt.
        /// </summary>
        public static (int Outside, int Worst, string Where) Pixels(SKBitmap a, SKBitmap b, int reach = 1)
        {
            if (a.Width != b.Width || a.Height != b.Height) return (int.MaxValue, 255, "size " + a.Width + "x" + a.Height + " and " + b.Width + "x" + b.Height);
            byte[] x = a.Bytes, y = b.Bytes;
            int outside = 0, worst = 0;
            string where = "";
            for (int row = 0; row < a.Height; row++)
                for (int column = 0; column < a.Width; column++)
                {
                    int i = row * a.RowBytes + column * 4;
                    if (x[i] == y[i] && x[i + 1] == y[i + 1] && x[i + 2] == y[i + 2]) continue;
                    int excess = Math.Max(Excess(x, y, a, row, column, reach), Excess(y, x, a, row, column, reach));
                    worst = Math.Max(worst, excess);
                    if (excess <= Tolerance) continue;
                    if (outside++ == 0) where = (column * 72.0 / Dpi).ToString("F1") + "/" + (row * 72.0 / Dpi).ToString("F1");
                }
            return (outside, worst, where);
        }

        private static int Excess(byte[] image, byte[] other, SKBitmap size, int row, int column, int reach)
        {
            int excess = 0;
            for (int channel = 0; channel < 3; channel++)
            {
                int low = 255, high = 0;
                for (int r = Math.Max(0, row - reach); r <= Math.Min(size.Height - 1, row + reach); r++)
                    for (int c = Math.Max(0, column - reach); c <= Math.Min(size.Width - 1, column + reach); c++)
                    {
                        int v = other[r * size.RowBytes + c * 4 + channel];
                        low = Math.Min(low, v);
                        high = Math.Max(high, v);
                    }
                int value = image[row * size.RowBytes + column * 4 + channel];
                excess = Math.Max(excess, Math.Max(low - value, value - high));
            }
            return excess;
        }

        /// <summary>
        /// T-PDF-07: the same letters, lines, boxes, clips and images in the same order, with the same colours, line widths and dash
        /// patterns. Letters may lie up to <paramref name="letterTolerance"/> pt apart: PDFsharp rounds character widths, and
        /// the difference adds up along a line.
        /// </summary>
        public static List<string> Contents(byte[] reference, byte[] ours, double letterTolerance)
        {
            var problems = new List<string>();
            using (PdfDocument a = PdfDocument.Open(reference))
            using (PdfDocument b = PdfDocument.Open(ours))
            {
                if (a.NumberOfPages != b.NumberOfPages) problems.Add("pages: " + a.NumberOfPages + " and " + b.NumberOfPages);
                for (int n = 1; n <= Math.Min(a.NumberOfPages, b.NumberOfPages); n++)
                {
                    Page p = a.GetPage(n), q = b.GetPage(n);
                    Letters(p.Letters, q.Letters, letterTolerance, "page " + n + ", letter ", problems);
                    Compare(Shapes(p.Paths.Where(s => !s.IsClipping)), Shapes(q.Paths.Where(s => !s.IsClipping)), letterTolerance, "page " + n + ", shape ", problems);
                    Compare(Shapes(p.Paths.Where(s => s.IsClipping)), Shapes(q.Paths.Where(s => s.IsClipping)), 0.002, "page " + n + ", clip ", problems);
                    Images(p.GetImages().ToList(), q.GetImages().ToList(), "page " + n + ", image ", problems);
                }
            }
            return problems;
        }

        /// <summary>The largest horizontal distance in pt between two letters that belong together.</summary>
        public static double LargestShift(byte[] reference, byte[] ours)
        {
            double largest = 0;
            using (PdfDocument a = PdfDocument.Open(reference))
            using (PdfDocument b = PdfDocument.Open(ours))
                for (int n = 1; n <= Math.Min(a.NumberOfPages, b.NumberOfPages); n++)
                    foreach ((Letter s, Letter t) in a.GetPage(n).Letters.Zip(b.GetPage(n).Letters))
                        largest = Math.Max(largest, Math.Abs(s.StartBaseLine.X - t.StartBaseLine.X));
            return largest;
        }

        private static void Letters(IReadOnlyList<Letter> a, IReadOnlyList<Letter> b, double tolerance, string place, List<string> problems)
        {
            if (a.Count != b.Count) problems.Add(place + "count: " + a.Count + " and " + b.Count);
            for (int i = 0; i < Math.Min(a.Count, b.Count); i++)
            {
                PdfPoint s = a[i].StartBaseLine, t = b[i].StartBaseLine;
                if (a[i].Value != b[i].Value || Math.Abs(s.X - t.X) > tolerance || Math.Abs(s.Y - t.Y) > 0.002 || Math.Abs(a[i].PointSize - b[i].PointSize) > 0.002 || Rgb(a[i].Color) != Rgb(b[i].Color))
                    problems.Add(place + i + ": '" + a[i].Value + "' " + s + " " + a[i].PointSize + " " + Rgb(a[i].Color) + " and '" + b[i].Value + "' " + t + " " + b[i].PointSize + " " + Rgb(b[i].Color));
            }
        }

        private static void Images(List<IPdfImage> a, List<IPdfImage> b, string place, List<string> problems)
        {
            if (a.Count != b.Count) problems.Add(place + "count: " + a.Count + " and " + b.Count);
            for (int i = 0; i < Math.Min(a.Count, b.Count); i++)
            {
                PdfRectangle s = a[i].BoundingBox, t = b[i].BoundingBox;
                if (a[i].WidthInSamples != b[i].WidthInSamples || a[i].HeightInSamples != b[i].HeightInSamples || a[i].Interpolate != b[i].Interpolate
                    || Math.Abs(s.Left - t.Left) > 0.002 || Math.Abs(s.Right - t.Right) > 0.002 || Math.Abs(s.Bottom - t.Bottom) > 0.002 || Math.Abs(s.Top - t.Top) > 0.002)
                    problems.Add(place + i + ": " + s + " " + a[i].WidthInSamples + "x" + a[i].HeightInSamples + " and " + t + " " + b[i].WidthInSamples + "x" + b[i].HeightInSamples);
            }
        }

        private sealed class Shape
        {
            public double Left, Bottom, Right, Top;
            public string Style = "";
            public bool Bar;
        }

        /// <summary>PDFsharp draws one underline per kerned piece of a line; touching bars of one colour count as one.</summary>
        private static List<Shape> Shapes(IEnumerable<PdfPath> paths)
        {
            var shapes = new List<Shape>();
            foreach (PdfPath path in paths)
            {
                PdfRectangle box = path.GetBoundingRectangle() ?? default;
                bool curved = path.SelectMany(s => s.Commands).Any(c => c is PdfSubpath.CubicBezierCurve);
                var shape = new Shape
                {
                    Left = box.Left, Right = box.Right, Bottom = box.Bottom, Top = box.Top,
                    Bar = path.IsFilled && !path.IsStroked && !curved,
                    Style = (path.IsFilled ? "filled " + Rgb(path.FillColor) : "")
                        + (path.IsStroked ? " stroked " + Rgb(path.StrokeColor) + " " + Math.Round((double)path.LineWidth, 3)
                            + " [" + string.Join(" ", path.LineDashPattern?.Array.Select(d => Math.Round((double)d, 3)) ?? Array.Empty<double>()) + "]" : "")
                        + (curved ? " curved" : ""),
                };
                Shape? joined = shape.Bar ? shapes.FirstOrDefault(s => s.Bar && s.Style == shape.Style && Math.Abs(s.Bottom - shape.Bottom) < 0.002
                    && Math.Abs(s.Top - shape.Top) < 0.002 && shape.Left <= s.Right + 0.4 && s.Left <= shape.Right + 0.4) : null;
                if (joined == null)
                {
                    shapes.Add(shape);
                    continue;
                }
                joined.Left = Math.Min(joined.Left, shape.Left);
                joined.Right = Math.Max(joined.Right, shape.Right);
            }
            return shapes;
        }

        private static void Compare(List<Shape> a, List<Shape> b, double barTolerance, string place, List<string> problems)
        {
            if (a.Count != b.Count) problems.Add(place + "count: " + a.Count + " and " + b.Count);
            for (int i = 0; i < Math.Min(a.Count, b.Count); i++)
            {
                double right = a[i].Bar ? barTolerance : 0.002;   // an underline is as wide as its text
                if (a[i].Style != b[i].Style || Math.Abs(a[i].Left - b[i].Left) > 0.002 || Math.Abs(a[i].Right - b[i].Right) > right
                    || Math.Abs(a[i].Top - b[i].Top) > 0.002 || Math.Abs(a[i].Bottom - b[i].Bottom) > 0.002)
                    problems.Add(place + i + ": " + Describe(a[i]) + " and " + Describe(b[i]));
            }
        }

        private static string Describe(Shape s) => s.Style + " " + s.Left.ToString("F3") + "/" + s.Bottom.ToString("F3") + "-" + s.Right.ToString("F3") + "/" + s.Top.ToString("F3");

        private static string Rgb(UglyToad.PdfPig.Graphics.Colors.IColor? color)
        {
            if (color == null) return "0,0,0";   // never set: black
            (double r, double g, double b) = color.ToRGBValues();
            return Math.Round(r * 255) + "," + Math.Round(g * 255) + "," + Math.Round(b * 255);
        }
    }
}
