using System;
using SkiaSharp;

namespace SimpleReports.Compare
{
    /// <summary>The pixel comparison of two page images. <see cref="Image"/> shows both on top of each other.</summary>
    internal sealed class PixelDiff : IDisposable
    {
        private PixelDiff(double score, SKBitmap image)
        {
            Score = score;
            Image = image;
        }

        /// <summary>The share of printed pixels (not white in one of the images) that agree; 1 for equal images.</summary>
        public double Score { get; }

        /// <summary>Common content gray, the reference's alone red, ours alone blue.</summary>
        public SKBitmap Image { get; }

        public void Dispose() => Image.Dispose();

        /// <summary>
        /// A pixel agrees when the other image has a similar one (at most <paramref name="threshold"/> of 255 per channel)
        /// at most one pixel away: anti-aliasing and positions that round differently do not count.
        /// </summary>
        public static PixelDiff Compare(SKBitmap reference, SKBitmap ours, int threshold = 64)
        {
            int width = Math.Max(reference.Width, ours.Width), height = Math.Max(reference.Height, ours.Height);
            SKColor[] a = Pixels(reference, width, height), b = Pixels(ours, width, height);
            var image = new SKColor[width * height];
            long printed = 0, agreeing = 0;
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int i = y * width + x;
                    if (a[i] == SKColors.White && b[i] == SKColors.White)
                    {
                        image[i] = SKColors.White;
                        continue;
                    }
                    printed++;
                    if (Near(a[i], b, x, y, width, height, threshold) && Near(b[i], a, x, y, width, height, threshold))
                    {
                        agreeing++;
                        byte gray = (byte)(160 + Math.Min(Luminance(a[i]), Luminance(b[i])) * 95 / 255);
                        image[i] = new SKColor(gray, gray, gray);
                    }
                    else
                        image[i] = Luminance(a[i]) <= Luminance(b[i]) ? new SKColor(0xD9, 0x26, 0x26) : new SKColor(0x1F, 0x6F, 0xD9);
                }
            var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque)) { Pixels = image };
            return new PixelDiff(printed == 0 ? 1 : (double)agreeing / printed, bitmap);
        }

        /// <summary>The pixels on a white page of the common size.</summary>
        private static SKColor[] Pixels(SKBitmap bitmap, int width, int height)
        {
            SKColor[] source = bitmap.Pixels;
            if (bitmap.Width == width && bitmap.Height == height) return source;
            var target = new SKColor[width * height];
            Array.Fill(target, SKColors.White);
            for (int y = 0; y < bitmap.Height; y++) Array.Copy(source, y * bitmap.Width, target, y * width, bitmap.Width);
            return target;
        }

        private static bool Near(SKColor color, SKColor[] other, int x, int y, int width, int height, int threshold)
        {
            if (Similar(color, other[y * width + x], threshold)) return true;
            for (int v = Math.Max(0, y - 1); v <= Math.Min(height - 1, y + 1); v++)
                for (int u = Math.Max(0, x - 1); u <= Math.Min(width - 1, x + 1); u++)
                    if (Similar(color, other[v * width + u], threshold)) return true;
            return false;
        }

        private static bool Similar(SKColor a, SKColor b, int threshold) =>
            Math.Abs(a.Red - b.Red) <= threshold && Math.Abs(a.Green - b.Green) <= threshold && Math.Abs(a.Blue - b.Blue) <= threshold;

        private static int Luminance(SKColor c) => (c.Red * 299 + c.Green * 587 + c.Blue * 114) / 1000;
    }
}
