using System;

namespace SimpleReports.Pdf.Writer
{
    /// <summary>An uncompressed BMP file of 1, 4, 8, 24 or 32 bits per pixel, bottom or top row first (PW-Q8). A fourth byte per pixel is ignored.</summary>
    internal sealed class BmpImage
    {
        public BmpImage(byte[] f)
        {
            if (f.Length < 54) throw ImageFormatException.Damaged("it ends too early");
            long header = (uint)Little(f, 14);
            if (header < 40) throw new ImageFormatException("a BMP in the old OS/2 format is not supported.");
            int bits = f[28] | f[29] << 8, compression = Little(f, 30), height = Little(f, 22);
            Width = Little(f, 18);
            if (Width <= 0 || height == 0 || height == int.MinValue) throw ImageFormatException.Damaged("its size is not valid");
            Height = Math.Abs(height);
            if (bits != 1 && bits != 4 && bits != 8 && bits != 24 && bits != 32) throw new ImageFormatException("a BMP with " + bits + " bits per pixel is not supported.");
            if (compression != 0) throw new ImageFormatException("a BMP that is compressed or has colour masks is not supported.");

            long start = (uint)Little(f, 10), stride = ((long)Width * bits + 31) / 32 * 4;
            if (start < 14 + header || stride > (f.Length - start) / Height) throw ImageFormatException.Damaged("it ends too early");

            if (bits <= 8)
            {
                long colors = (uint)Little(f, 46), at = 14 + header;
                if (colors == 0 || colors > 1 << bits) colors = 1 << bits;   // 0: all of them
                colors = Math.Min(colors, (start - at) / 4);
                if (colors == 0) throw ImageFormatException.Damaged("its palette is missing");
                Palette = new byte[colors * 3];
                for (int i = 0; i < Palette.Length; i += 3, at += 4)
                {
                    Palette[i] = f[at + 2];
                    Palette[i + 1] = f[at + 1];
                    Palette[i + 2] = f[at];
                }
            }

            Rows = new PixelRows(Width, Height, bits <= 8 ? 1 : 3, Math.Min(bits, 8));
            byte[] d = Rows.Data;
            int bytes = bits / 8;
            for (int y = 0; y < Height; y++)
            {
                int from = (int)(start + stride * (height < 0 ? y : Height - 1 - y)), to = y * Rows.Stride + 1, end = to + Rows.Stride - 1;
                if (bits <= 8) Buffer.BlockCopy(f, from, d, to, end - to);
                else
                    for (; to < end; to += 3, from += bytes)
                    {
                        d[to] = f[from + 2];
                        d[to + 1] = f[from + 1];
                        d[to + 2] = f[from];
                    }
            }
        }

        public static bool Is(byte[] f) => f.Length >= 2 && f[0] == 'B' && f[1] == 'M';

        public int Width { get; }
        public int Height { get; }
        public byte[]? Palette { get; }
        public PixelRows Rows { get; }

        private static int Little(byte[] f, int i) => f[i] | f[i + 1] << 8 | f[i + 2] << 16 | f[i + 3] << 24;
    }
}
