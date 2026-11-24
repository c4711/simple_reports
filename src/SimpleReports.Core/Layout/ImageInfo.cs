using System;
using System.IO;
using System.Security.Cryptography;

namespace SimpleReports.Layout
{
    /// <summary>
    /// The size of a BMP, JPEG or PNG image file, read from its header (no decoding, no System.Drawing below the facade).
    /// The natural size in pt uses the resolution stored in the file, 96 dpi when it has none.
    /// </summary>
    internal sealed class ImageInfo
    {
        private ImageInfo(string path, string format, int pixelWidth, int pixelHeight, double dpiX, double dpiY, string hash)
        {
            Path = path;
            Format = format;
            PixelWidth = pixelWidth;
            PixelHeight = pixelHeight;
            DpiX = dpiX;
            DpiY = dpiY;
            Hash = hash;
        }

        public string Path { get; }
        public string Format { get; }
        public int PixelWidth { get; }
        public int PixelHeight { get; }
        public double DpiX { get; }
        public double DpiY { get; }
        public string Hash { get; }

        public double NaturalWidth => PixelWidth * 72.0 / DpiX;
        public double NaturalHeight => PixelHeight * 72.0 / DpiY;

        /// <summary>Reads the file's header; null with a reason when it is missing or not a BMP, JPEG or PNG file.</summary>
        public static ImageInfo? Read(string path, out string? error)
        {
            error = null;
            byte[] data;
            try
            {
                data = File.ReadAllBytes(path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                error = "cannot be read (" + ex.Message.TrimEnd('.') + ")";
                return null;
            }

            string hash;
            using (SHA256 sha = SHA256.Create())
                hash = "sha256:" + BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();

            int w = 0, h = 0;
            double dx = 0, dy = 0;
            string? format = null;
            if (data.Length > 24 && data[0] == 0x89 && data[1] == (byte)'P' && data[2] == (byte)'N' && data[3] == (byte)'G')
            {
                format = "png";
                w = BigEndian(data, 16);
                h = BigEndian(data, 20);
                for (int i = 8; i + 8 <= data.Length;)
                {
                    int length = BigEndian(data, i);
                    string type = new string(new[] { (char)data[i + 4], (char)data[i + 5], (char)data[i + 6], (char)data[i + 7] });
                    if (type == "pHYs" && i + 17 <= data.Length && data[i + 16] == 1)
                    {
                        dx = BigEndian(data, i + 8) * 0.0254;
                        dy = BigEndian(data, i + 12) * 0.0254;
                    }
                    if (type == "IDAT" || type == "IEND" || length < 0) break;
                    i += 12 + length;
                }
            }
            else if (data.Length > 4 && data[0] == 0xFF && data[1] == 0xD8)
            {
                format = "jpeg";
                for (int i = 2; i + 9 < data.Length;)
                {
                    if (data[i] != 0xFF) break;
                    byte marker = data[i + 1];
                    int length = (data[i + 2] << 8) | data[i + 3];
                    if (marker == 0xE0 && i + 18 < data.Length && data[i + 4] == (byte)'J' && data[i + 5] == (byte)'F' && data[i + 6] == (byte)'I' && data[i + 7] == (byte)'F')
                    {
                        int unit = data[i + 11];
                        int x = (data[i + 12] << 8) | data[i + 13], y = (data[i + 14] << 8) | data[i + 15];
                        if (unit == 1) { dx = x; dy = y; }
                        else if (unit == 2) { dx = x * 2.54; dy = y * 2.54; }
                    }
                    if (marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC)
                    {
                        h = (data[i + 5] << 8) | data[i + 6];
                        w = (data[i + 7] << 8) | data[i + 8];
                        break;
                    }
                    i += 2 + length;
                }
            }
            else if (data.Length > 46 && data[0] == (byte)'B' && data[1] == (byte)'M')
            {
                format = "bmp";
                w = LittleEndian(data, 18);
                h = Math.Abs(LittleEndian(data, 22));
                dx = LittleEndian(data, 38) * 0.0254;
                dy = LittleEndian(data, 42) * 0.0254;
            }

            if (format == null || w <= 0 || h <= 0)
            {
                error = "is not a BMP, JPEG or PNG image";
                return null;
            }
            if (dx < 1 || dy < 1)
            {
                dx = 96;
                dy = 96;
            }
            return new ImageInfo(path, format, w, h, dx, dy, hash);
        }

        private static int BigEndian(byte[] d, int i) => (d[i] << 24) | (d[i + 1] << 16) | (d[i + 2] << 8) | d[i + 3];

        private static int LittleEndian(byte[] d, int i) => d[i] | (d[i + 1] << 8) | (d[i + 2] << 16) | (d[i + 3] << 24);
    }
}
