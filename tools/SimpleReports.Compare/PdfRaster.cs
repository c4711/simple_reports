using System;
using System.IO;
using PDFtoImage;
using SkiaSharp;

namespace SimpleReports.Compare
{
    /// <summary>
    /// Pages of a PDF as images, rasterized by PDFium (spec §8.3): for the pixel level of <c>sr diff</c> and the images of
    /// <c>sr render</c>. Dev tooling: no product library references PDFium or SkiaSharp.
    /// </summary>
    internal static class PdfRaster
    {
        /// <summary>One page of <paramref name="pdf"/> (0-based) as a bitmap with a white background.</summary>
        public static SKBitmap Page(byte[] pdf, int pageIndex, int dpi)
        {
            if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
                return Conversion.ToImage(pdf, pageIndex, null, new RenderOptions(Dpi: dpi, BackgroundColor: SKColors.White, WithAnnotations: false));
            throw new PlatformNotSupportedException("PNG images need Windows, Linux or macOS (PDFium).");
        }

        public static byte[] Png(SKBitmap bitmap)
        {
            using (SKData data = bitmap.Encode(SKEncodedImageFormat.Png, 100))
                return data.ToArray();
        }

        public static void SavePng(SKBitmap bitmap, string path) => File.WriteAllBytes(path, Png(bitmap));
    }
}
