using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using PDFtoImage;
using SimpleReports.PageModel;
using SkiaSharp;

namespace SimpleReports.Cli
{
    /// <summary>
    /// The PNG images of <c>sr render --png</c> and <c>--overlay</c> (spec C9): pages of the PDF rasterized by PDFium, so
    /// they show what the PDF shows; the overlay draws the box and name of every element and section on top (from
    /// <see cref="Page.Frames"/>). Dev tooling: no product library references PDFium or SkiaSharp (spec §8.3).
    /// </summary>
    internal static class PageImages
    {
        public const int DefaultDpi = 100;
        public const int MinDpi = 36;
        public const int MaxDpi = 600;

        // Element frames and their names in a magenta, section frames in a blue: both stand out from black report text.
        private static readonly SKColor ElementColor = new SKColor(0xD6, 0x33, 0x6C);
        private static readonly SKColor SectionColor = new SKColor(0x1F, 0x6F, 0xD9);
        // Translucent, so that the report text under a name stays visible.
        private static readonly SKColor LabelBack = new SKColor(0xFF, 0xFF, 0xFF, 0xB0);

        /// <summary>One page of <paramref name="pdf"/> (0-based) as a bitmap with a white background.</summary>
        public static SKBitmap Rasterize(byte[] pdf, int pageIndex, int dpi)
        {
            if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
                return Conversion.ToImage(pdf, pageIndex, null, new RenderOptions(Dpi: dpi, BackgroundColor: SKColors.White, WithAnnotations: false));
            throw new PlatformNotSupportedException("PNG images need Windows, Linux or macOS (PDFium).");
        }

        public static void SavePng(SKBitmap bitmap, string path)
        {
            using (SKData data = bitmap.Encode(SKEncodedImageFormat.Png, 100))
            using (FileStream file = File.Create(path))
                data.SaveTo(file);
        }

        /// <summary>
        /// Draws the frames of <paramref name="page"/> onto its image: sections as dashed blue boxes named at their right
        /// edge, elements as magenta boxes named at their top left (above the box when it is too low for the name).
        /// </summary>
        public static void DrawOverlay(SKBitmap bitmap, Page page)
        {
            double sx = bitmap.Width / page.Width, sy = bitmap.Height / page.Height;
            float textSize = Math.Max(9f, 6f * (float)sx);
            using (var canvas = new SKCanvas(bitmap))
            using (var font = new SKFont(SKTypeface.Default, textSize))
            using (var sectionPen = new SKPaint { Color = SectionColor, Style = SKPaintStyle.Fill, IsAntialias = false })
            using (var elementPen = new SKPaint { Color = ElementColor, Style = SKPaintStyle.Fill, IsAntialias = false })
            using (var back = new SKPaint { Color = LabelBack, Style = SKPaintStyle.Fill })
            using (var sectionText = new SKPaint { Color = SectionColor, IsAntialias = true })
            using (var elementText = new SKPaint { Color = ElementColor, IsAntialias = true })
            {
                font.GetFontMetrics(out SKFontMetrics metrics);
                float ascent = -metrics.Ascent, labelHeight = ascent + metrics.Descent + 2;

                foreach (ElementFrame frame in page.Frames.Where(f => f.IsSection))
                {
                    // The name goes into the space left of the section (the page margin) when it fits there, without the
                    // subreport's name if need be; else inside the section at its right edge.
                    SKRectI r = Rect(frame, sx, sy);
                    Outline(canvas, r, sectionPen, dashed: true);
                    string name = Name(frame.Source, withSubreport: true);
                    if (font.MeasureText(name) + 6 > r.Left) name = Name(frame.Source, withSubreport: false);
                    float width = font.MeasureText(name);
                    SKRect label = width + 6 <= r.Left
                        ? new SKRect(r.Left - width - 5, r.Top + 1, r.Left - 1, r.Top + 1 + labelHeight)
                        : new SKRect(r.Right - width - 4, r.Top + 1, r.Right - 1, r.Top + 1 + labelHeight);
                    canvas.DrawRect(label, back);
                    canvas.DrawText(name, label.Left + 2, label.Top + 1 + ascent, SKTextAlign.Left, font, sectionText);
                }

                foreach (ElementFrame frame in page.Frames.Where(f => !f.IsSection))
                {
                    SKRectI r = Rect(frame, sx, sy);
                    Outline(canvas, r, elementPen, dashed: false);
                    string name = Fit(Name(frame.Source, withSubreport: false), font, Math.Max(40, r.Width - 6));
                    float width = font.MeasureText(name);
                    float top = r.Height >= labelHeight + 2 || r.Top < labelHeight ? r.Top + 1 : r.Top - labelHeight;
                    var label = new SKRect(r.Left + 1, top, r.Left + 1 + width + 4, top + labelHeight);
                    canvas.DrawRect(label, back);
                    canvas.DrawText(name, label.Left + 2, label.Top + 1 + ascent, SKTextAlign.Left, font, elementText);
                }
            }
        }

        /// <summary>The name, shortened with "…" to at most <paramref name="width"/> pixels (a long formula of an unnamed field).</summary>
        private static string Fit(string name, SKFont font, float width)
        {
            if (font.MeasureText(name) <= width) return name;
            int n = name.Length;
            while (n > 1 && font.MeasureText(name.Substring(0, n) + "…") > width) n--;
            return name.Substring(0, n) + "…";
        }

        /// <summary>A frame in image pixels: the rows and columns of its edges (the pixel that starts at the nearest pixel boundary).</summary>
        internal static SKRectI Rect(ElementFrame frame, double sx, double sy) =>
            new SKRectI(Pixel(frame.X * sx), Pixel(frame.Y * sy), Pixel((frame.X + frame.W) * sx), Pixel((frame.Y + frame.H) * sy));

        private static int Pixel(double v) => (int)Math.Round(v, MidpointRounding.AwayFromZero);

        /// <summary>A one-pixel outline on exactly the rows and columns of <paramref name="r"/>; dashed 4 on, 3 off.</summary>
        private static void Outline(SKCanvas canvas, SKRectI r, SKPaint paint, bool dashed)
        {
            void Horizontal(int y, int from, int to)
            {
                for (int x = from; x <= to; x += dashed ? 7 : to - from + 1)
                    canvas.DrawRect(new SKRect(x, y, Math.Min(to + 1, dashed ? x + 4 : to + 1), y + 1), paint);
            }
            void Vertical(int x, int from, int to)
            {
                for (int y = from; y <= to; y += dashed ? 7 : to - from + 1)
                    canvas.DrawRect(new SKRect(x, y, x + 1, Math.Min(to + 1, dashed ? y + 4 : to + 1)), paint);
            }
            Horizontal(r.Top, r.Left, r.Right);
            Horizontal(r.Bottom, r.Left, r.Right);
            Vertical(r.Left, r.Top, r.Bottom);
            Vertical(r.Right, r.Top, r.Bottom);
        }

        /// <summary>The label of a frame: the element name, or the section name; in a subreport optionally prefixed by its name.</summary>
        internal static string Name(string source, bool withSubreport)
        {
            string subreport = "";
            if (source.StartsWith("subreport:", StringComparison.Ordinal))
            {
                int slash = source.IndexOf('/');
                if (withSubreport) subreport = source.Substring("subreport:".Length, slash - "subreport:".Length) + "/";
                source = source.Substring(slash + 1);
            }
            int elem = source.IndexOf("/elem:", StringComparison.Ordinal);
            string name = elem >= 0 ? source.Substring(elem + "/elem:".Length) : source.Substring(source.IndexOf(':') + 1);
            return subreport + name;
        }

        /// <summary>The 1-based page numbers of a list such as <c>1-3,7</c>; null for all pages.</summary>
        public static SortedSet<int> ParsePages(string text)
        {
            var pages = new SortedSet<int>();
            foreach (string part in text.Split(','))
            {
                string[] range = part.Trim().Split('-');
                if (range.Length > 2 || !int.TryParse(range[0], NumberStyles.None, CultureInfo.InvariantCulture, out int from)
                    || !int.TryParse(range[range.Length - 1], NumberStyles.None, CultureInfo.InvariantCulture, out int to) || from < 1 || to < from)
                    throw new UsageException("--pages takes page numbers and ranges such as 1-3,7, not '" + text + "'.");
                for (int p = from; p <= to; p++) pages.Add(p);
            }
            return pages;
        }
    }
}
