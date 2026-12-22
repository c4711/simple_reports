using System;
using System.IO;
using System.IO.Compression;

namespace SimpleReports.Tests
{
    /// <summary>
    /// Writes synthetic PNG, BMP and JPEG files for the tests and benchmarks of WP31, without an image library, so that
    /// every variant of doc/pdf_writer_spec.md §3.4 can be made on both runtimes.
    /// </summary>
    internal static class ImageFiles
    {
        /// <summary>A photo-like RGB picture (3 bytes per pixel, top row first): gradient, soft discs, a little noise.</summary>
        public static byte[] Photo(int width, int height, uint seed)
        {
            var rgb = new byte[width * height * 3];
            uint state = seed;
            for (int y = 0, p = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int g = 60 + 120 * x / width;
                    rgb[p++] = (byte)g;
                    rgb[p++] = (byte)(200 - 90 * y / height);
                    rgb[p++] = (byte)(230 - g / 2);
                }
            }
            int discs = width * height / 4000;
            for (int i = 0; i < discs; i++)
            {
                int cx = (int)(Next(ref state) % (uint)width), cy = (int)(Next(ref state) % (uint)height), r = 8 + (int)(Next(ref state) % 60);
                uint color = Next(ref state);
                for (int y = Math.Max(0, cy - r); y < Math.Min(height, cy + r); y++)
                {
                    for (int x = Math.Max(0, cx - r); x < Math.Min(width, cx + r); x++)
                    {
                        if ((x - cx) * (x - cx) + (y - cy) * (y - cy) > r * r) continue;
                        int p = (y * width + x) * 3;
                        rgb[p] = (byte)((rgb[p] * 2 + (int)(color & 255)) / 3);
                        rgb[p + 1] = (byte)((rgb[p + 1] * 2 + (int)(color >> 8 & 255)) / 3);
                        rgb[p + 2] = (byte)((rgb[p + 2] * 2 + (int)(color >> 16 & 255)) / 3);
                    }
                }
            }
            // Noise in every eighth pixel: enough to keep the compressor honest, little enough to stay picture-like.
            for (int p = 0; p < rgb.Length; p += 24) rgb[p] = (byte)Math.Min(255, rgb[p] + (int)(Next(ref state) & 3));
            return rgb;
        }

        public static uint Next(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return state;
        }

        /// <summary>
        /// A PNG file. <paramref name="colorType"/>: 0 grey, 2 RGB, 3 palette, 4 grey with alpha, 6 RGBA;
        /// <paramref name="rows"/> holds the packed samples, each row padded to whole bytes. Rows are Paeth or Sub filtered.
        /// </summary>
        public static byte[] Png(int width, int height, int bitDepth, int colorType, byte[] rows, byte[]? palette = null, byte[]? transparency = null, bool interlaced = false)
        {
            int channels = colorType == 2 ? 3 : colorType == 4 ? 2 : colorType == 6 ? 4 : 1;
            int bpp = Math.Max(1, channels * bitDepth / 8);
            var raw = new MemoryStream();
            if (!interlaced)
            {
                WriteRows(raw, rows, height, (width * channels * bitDepth + 7) / 8, bpp);
            }
            else
            {
                if (bitDepth != 8) throw new NotSupportedException("Interlaced test images have 8 bits per sample.");
                int[] x0 = { 0, 4, 0, 2, 0, 1, 0 }, y0 = { 0, 0, 4, 0, 2, 0, 1 }, dx = { 8, 8, 4, 4, 2, 2, 1 }, dy = { 8, 8, 8, 4, 4, 2, 2 };
                for (int pass = 0; pass < 7; pass++)
                {
                    int w = (width - x0[pass] + dx[pass] - 1) / dx[pass], h = (height - y0[pass] + dy[pass] - 1) / dy[pass];
                    if (w <= 0 || h <= 0) continue;
                    var part = new byte[w * h * bpp];
                    int p = 0;
                    for (int y = y0[pass]; y < height; y += dy[pass])
                        for (int x = x0[pass]; x < width; x += dx[pass])
                            for (int c = 0; c < bpp; c++) part[p++] = rows[(y * width + x) * bpp + c];
                    WriteRows(raw, part, h, w * bpp, bpp);
                }
            }

            var file = new MemoryStream();
            file.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, 0, 8);
            var ihdr = new byte[13];
            Put32(ihdr, 0, (uint)width);
            Put32(ihdr, 4, (uint)height);
            ihdr[8] = (byte)bitDepth;
            ihdr[9] = (byte)colorType;
            ihdr[12] = interlaced ? (byte)1 : (byte)0;
            Chunk(file, "IHDR", ihdr);
            if (palette != null) Chunk(file, "PLTE", palette);
            if (transparency != null) Chunk(file, "tRNS", transparency);
            byte[] data = Zlib(raw.ToArray());
            for (int at = 0; at < data.Length; at += 65536)
            {
                var part = new byte[Math.Min(65536, data.Length - at)];
                Buffer.BlockCopy(data, at, part, 0, part.Length);
                Chunk(file, "IDAT", part);
            }
            Chunk(file, "IEND", new byte[0]);
            return file.ToArray();
        }

        private static void WriteRows(Stream raw, byte[] rows, int height, int stride, int bpp)
        {
            var line = new byte[stride + 1];
            for (int y = 0; y < height; y++)
            {
                bool paeth = y > 0 && y % 4 != 0;
                line[0] = paeth ? (byte)4 : (byte)1;
                for (int i = 0; i < stride; i++)
                {
                    int at = y * stride + i;
                    int a = i >= bpp ? rows[at - bpp] : 0;
                    int predicted = a;
                    if (paeth)
                    {
                        int b = rows[at - stride], c = i >= bpp ? rows[at - stride - bpp] : 0;
                        int pa = Math.Abs(b - c), pb = Math.Abs(a - c), pc = Math.Abs(a + b - 2 * c);
                        predicted = pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
                    }
                    line[i + 1] = (byte)(rows[at] - predicted);
                }
                raw.Write(line, 0, line.Length);
            }
        }

        public static byte[] Zlib(byte[] data)
        {
            var output = new MemoryStream();
            output.WriteByte(0x78);
            output.WriteByte(0x9C);
            using (var deflate = new DeflateStream(output, CompressionLevel.Optimal, true)) deflate.Write(data, 0, data.Length);
            uint a = 1, b = 0;
            foreach (byte value in data)
            {
                a = (a + value) % 65521;
                b = (b + a) % 65521;
            }
            var adler = new byte[4];
            Put32(adler, 0, b << 16 | a);
            output.Write(adler, 0, 4);
            return output.ToArray();
        }

        private static void Chunk(Stream file, string type, byte[] data)
        {
            var head = new byte[8];
            Put32(head, 0, (uint)data.Length);
            for (int i = 0; i < 4; i++) head[4 + i] = (byte)type[i];
            file.Write(head, 0, 8);
            file.Write(data, 0, data.Length);
            uint crc = 0xFFFFFFFF;
            for (int i = 4; i < 8; i++) crc = Crc(crc, head[i]);
            foreach (byte value in data) crc = Crc(crc, value);
            var tail = new byte[4];
            Put32(tail, 0, ~crc);
            file.Write(tail, 0, 4);
        }

        /// <summary>Makes the chunk checksums of a changed PNG right again, as far as its chunks can be followed.</summary>
        public static void RepairChecksums(byte[] png)
        {
            for (long at = 8; at + 12 <= png.Length;)
            {
                int p = (int)at;
                long length = (uint)(png[p] << 24 | png[p + 1] << 16 | png[p + 2] << 8 | png[p + 3]);
                if (at + 12 + length > png.Length) return;
                uint crc = 0xFFFFFFFF;
                for (int i = p + 4; i < p + 8 + (int)length; i++) crc = Crc(crc, png[i]);
                Put32(png, p + 8 + (int)length, ~crc);
                at += 12 + length;
            }
        }

        private static uint Crc(uint crc, byte value)
        {
            crc ^= value;
            for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? 0xEDB88320 ^ crc >> 1 : crc >> 1;
            return crc;
        }

        private static void Put32(byte[] d, int p, uint v)
        {
            d[p] = (byte)(v >> 24);
            d[p + 1] = (byte)(v >> 16);
            d[p + 2] = (byte)(v >> 8);
            d[p + 3] = (byte)v;
        }

        /// <summary>An uncompressed 24-bit BMP, bottom row first, 96 dpi.</summary>
        public static byte[] Bmp24(int width, int height, byte[] rgb)
        {
            int stride = (width * 3 + 3) & ~3;
            var file = new byte[54 + stride * height];
            file[0] = (byte)'B';
            file[1] = (byte)'M';
            PutLittle(file, 2, file.Length);
            PutLittle(file, 10, 54);
            PutLittle(file, 14, 40);
            PutLittle(file, 18, width);
            PutLittle(file, 22, height);
            file[26] = 1;
            file[28] = 24;
            PutLittle(file, 34, stride * height);
            PutLittle(file, 38, 3780);
            PutLittle(file, 42, 3780);
            for (int y = 0; y < height; y++)
            {
                int from = (height - 1 - y) * width * 3, to = 54 + y * stride;
                for (int x = 0; x < width; x++, from += 3, to += 3)
                {
                    file[to] = rgb[from + 2];
                    file[to + 1] = rgb[from + 1];
                    file[to + 2] = rgb[from];
                }
            }
            return file;
        }

        /// <summary>
        /// A BMP of any depth. <paramref name="rows"/> holds the packed pixels as the format stores them (24 and 32 bit: BGR),
        /// top row first, each row padded to whole bytes; <paramref name="palette"/> is RGB. For compressed pixels, pass the
        /// finished data as <paramref name="compressed"/>.
        /// </summary>
        public static byte[] Bmp(int width, int height, int bits, byte[] rows, byte[]? palette = null, bool topDown = false, int compression = 0, byte[]? compressed = null)
        {
            int packed = (width * bits + 7) / 8, stride = (packed + 3) & ~3, colors = (palette?.Length ?? 0) / 3;
            int masks = compression == 3 ? 12 : 0, start = 54 + masks + colors * 4, size = compressed?.Length ?? stride * height;
            var file = new byte[start + size];
            file[0] = (byte)'B';
            file[1] = (byte)'M';
            PutLittle(file, 2, file.Length);
            PutLittle(file, 10, start);
            PutLittle(file, 14, 40);
            PutLittle(file, 18, width);
            PutLittle(file, 22, topDown ? -height : height);
            file[26] = 1;
            file[28] = (byte)bits;
            PutLittle(file, 30, compression);
            PutLittle(file, 34, size);
            PutLittle(file, 38, 3780);
            PutLittle(file, 42, 3780);
            PutLittle(file, 46, colors);
            if (masks > 0)
            {
                PutLittle(file, 54, bits == 16 ? 0xF800 : 0xFF0000);
                PutLittle(file, 58, bits == 16 ? 0x07E0 : 0x00FF00);
                PutLittle(file, 62, bits == 16 ? 0x001F : 0x0000FF);
            }
            for (int i = 0; i < colors; i++)
                for (int c = 0; c < 3; c++) file[54 + masks + i * 4 + c] = palette![i * 3 + 2 - c];
            if (compressed != null) Buffer.BlockCopy(compressed, 0, file, start, size);
            else
                for (int y = 0; y < height; y++) Buffer.BlockCopy(rows, (topDown ? y : height - 1 - y) * packed, file, start + y * stride, packed);
            return file;
        }

        private static void PutLittle(byte[] d, int p, int v)
        {
            d[p] = (byte)v;
            d[p + 1] = (byte)(v >> 8);
            d[p + 2] = (byte)(v >> 16);
            d[p + 3] = (byte)(v >> 24);
        }

        /// <summary>
        /// A JPEG (4:4:4, one quantisation step for all coefficients, the standard luminance Huffman tables);
        /// baseline, or progressive with one DC scan and one AC scan per component.
        /// <paramref name="components"/>: 3 colour, 1 grey, 4 a file that says CMYK (its picture has no meaning).
        /// </summary>
        public static byte[] Jpeg(int width, int height, byte[] rgb, bool progressive = false, int components = 3)
        {
            const int Q = 12;
            int bw = (width + 7) / 8, bh = (height + 7) / 8;
            var blocks = new short[components][];
            for (int c = 0; c < components; c++) blocks[c] = new short[bw * bh * 64];
            var cos = new double[64];
            for (int u = 0; u < 8; u++)
                for (int x = 0; x < 8; x++) cos[u * 8 + x] = Math.Cos((2 * x + 1) * u * Math.PI / 16) * (u == 0 ? Math.Sqrt(0.125) : 0.5);
            var s = new double[64];
            var t = new double[64];
            for (int c = 0; c < components; c++)
            {
                for (int by = 0; by < bh; by++)
                {
                    for (int bx = 0; bx < bw; bx++)
                    {
                        for (int i = 0; i < 64; i++)
                        {
                            int p = (Math.Min(height - 1, by * 8 + i / 8) * width + Math.Min(width - 1, bx * 8 + i % 8)) * 3;
                            double r = rgb[p], g = rgb[p + 1], b = rgb[p + 2];
                            s[i] = c == 0 || c == 3 ? 0.299 * r + 0.587 * g + 0.114 * b - 128 : c == 1 ? -0.168736 * r - 0.331264 * g + 0.5 * b : 0.5 * r - 0.418688 * g - 0.081312 * b;
                        }
                        for (int y = 0; y < 8; y++)
                            for (int u = 0; u < 8; u++)
                            {
                                double sum = 0;
                                for (int x = 0; x < 8; x++) sum += s[y * 8 + x] * cos[u * 8 + x];
                                t[y * 8 + u] = sum;
                            }
                        int at = (by * bw + bx) * 64;
                        for (int k = 0; k < 64; k++)
                        {
                            int u = ZigZag[k] % 8, v = ZigZag[k] / 8;
                            double sum = 0;
                            for (int y = 0; y < 8; y++) sum += t[y * 8 + u] * cos[v * 8 + y];
                            blocks[c][at + k] = (short)Math.Round(sum / Q);
                        }
                    }
                }
            }

            var o = new MemoryStream();
            Bytes(o, 0xFF, 0xD8, 0xFF, 0xE0, 0, 16, 'J', 'F', 'I', 'F', 0, 1, 1, 1, 0, 96, 0, 96, 0, 0);
            Bytes(o, 0xFF, 0xDB, 0, 67, 0);
            for (int i = 0; i < 64; i++) o.WriteByte(Q);
            Bytes(o, 0xFF, progressive ? 0xC2 : 0xC0, 0, 8 + 3 * components, 8, height >> 8, height & 255, width >> 8, width & 255, components);
            for (int c = 1; c <= components; c++) Bytes(o, c, 0x11, 0);
            Table(o, 0x00, DcCounts, DcValues);
            Table(o, 0x10, AcCounts, AcValues);
            int[][] dc = Codes(DcCounts, DcValues), ac = Codes(AcCounts, AcValues);
            var bits = new BitWriter(o);
            var last = new int[components];
            Bytes(o, 0xFF, 0xDA, 0, 6 + 2 * components, components);
            for (int c = 1; c <= components; c++) Bytes(o, c, 0);
            Bytes(o, 0, progressive ? 0 : 63, 0);
            for (int n = 0; n < bw * bh; n++)
            {
                for (int c = 0; c < components; c++)
                {
                    int value = blocks[c][n * 64], diff = value - last[c];
                    last[c] = value;
                    int size = Size(diff);
                    bits.Write(dc[0][size], dc[1][size]);
                    if (size > 0) bits.Write(diff < 0 ? diff + (1 << size) - 1 : diff, size);
                    if (!progressive) Ac(bits, blocks[c], n * 64, ac);
                }
            }
            bits.Flush();
            for (int c = 0; progressive && c < components; c++)
            {
                Bytes(o, 0xFF, 0xDA, 0, 8, 1, c + 1, 0, 1, 63, 0);
                for (int n = 0; n < bw * bh; n++) Ac(bits, blocks[c], n * 64, ac);
                bits.Flush();
            }
            Bytes(o, 0xFF, 0xD9);
            return o.ToArray();
        }

        private static void Ac(BitWriter bits, short[] b, int at, int[][] ac)
        {
            int run = 0;
            for (int k = 1; k < 64; k++)
            {
                int v = b[at + k];
                if (v == 0) { run++; continue; }
                for (; run > 15; run -= 16) bits.Write(ac[0][0xF0], ac[1][0xF0]);
                int size = Size(v), symbol = run << 4 | size;
                bits.Write(ac[0][symbol], ac[1][symbol]);
                bits.Write(v < 0 ? v + (1 << size) - 1 : v, size);
                run = 0;
            }
            if (run > 0) bits.Write(ac[0][0], ac[1][0]);
        }

        private static int Size(int v)
        {
            int n = 0;
            for (v = Math.Abs(v); v > 0; v >>= 1) n++;
            return n;
        }

        private static void Bytes(Stream o, params int[] values)
        {
            foreach (int v in values) o.WriteByte((byte)v);
        }

        private static void Table(Stream o, int id, byte[] counts, byte[] values)
        {
            int length = 19 + values.Length;
            Bytes(o, 0xFF, 0xC4, length >> 8, length & 255, id);
            o.Write(counts, 0, 16);
            o.Write(values, 0, values.Length);
        }

        private static int[][] Codes(byte[] counts, byte[] values)
        {
            var codes = new[] { new int[256], new int[256] };
            int code = 0, k = 0;
            for (int length = 1; length <= 16; length++, code <<= 1)
                for (int i = 0; i < counts[length - 1]; i++, k++)
                {
                    codes[0][values[k]] = code++;
                    codes[1][values[k]] = length;
                }
            return codes;
        }

        private sealed class BitWriter
        {
            private readonly Stream _o;
            private int _buffer, _count;

            public BitWriter(Stream o) { _o = o; }

            public void Write(int value, int size)
            {
                for (int i = size - 1; i >= 0; i--)
                {
                    _buffer = _buffer << 1 | (value >> i & 1);
                    if (++_count < 8) continue;
                    _o.WriteByte((byte)_buffer);
                    if (_buffer == 0xFF) _o.WriteByte(0);
                    _buffer = _count = 0;
                }
            }

            public void Flush()
            {
                while (_count > 0) Write(1, 1);
            }
        }

        private static readonly byte[] ZigZag =
        {
            0, 1, 8, 16, 9, 2, 3, 10, 17, 24, 32, 25, 18, 11, 4, 5, 12, 19, 26, 33, 40, 48, 41, 34, 27, 20, 13, 6, 7, 14, 21, 28,
            35, 42, 49, 56, 57, 50, 43, 36, 29, 22, 15, 23, 30, 37, 44, 51, 58, 59, 52, 45, 38, 31, 39, 46, 53, 60, 61, 54, 47, 55, 62, 63,
        };

        // ITU-T T.81 Annex K, tables K.3 and K.5.
        private static readonly byte[] DcCounts = { 0, 1, 5, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0 };
        private static readonly byte[] DcValues = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11 };
        private static readonly byte[] AcCounts = { 0, 2, 1, 3, 3, 2, 4, 3, 5, 5, 4, 4, 0, 0, 1, 0x7D };
        private static readonly byte[] AcValues =
        {
            0x01, 0x02, 0x03, 0x00, 0x04, 0x11, 0x05, 0x12, 0x21, 0x31, 0x41, 0x06, 0x13, 0x51, 0x61, 0x07, 0x22, 0x71, 0x14, 0x32, 0x81, 0x91, 0xA1, 0x08,
            0x23, 0x42, 0xB1, 0xC1, 0x15, 0x52, 0xD1, 0xF0, 0x24, 0x33, 0x62, 0x72, 0x82, 0x09, 0x0A, 0x16, 0x17, 0x18, 0x19, 0x1A, 0x25, 0x26, 0x27, 0x28,
            0x29, 0x2A, 0x34, 0x35, 0x36, 0x37, 0x38, 0x39, 0x3A, 0x43, 0x44, 0x45, 0x46, 0x47, 0x48, 0x49, 0x4A, 0x53, 0x54, 0x55, 0x56, 0x57, 0x58, 0x59,
            0x5A, 0x63, 0x64, 0x65, 0x66, 0x67, 0x68, 0x69, 0x6A, 0x73, 0x74, 0x75, 0x76, 0x77, 0x78, 0x79, 0x7A, 0x83, 0x84, 0x85, 0x86, 0x87, 0x88, 0x89,
            0x8A, 0x92, 0x93, 0x94, 0x95, 0x96, 0x97, 0x98, 0x99, 0x9A, 0xA2, 0xA3, 0xA4, 0xA5, 0xA6, 0xA7, 0xA8, 0xA9, 0xAA, 0xB2, 0xB3, 0xB4, 0xB5, 0xB6,
            0xB7, 0xB8, 0xB9, 0xBA, 0xC2, 0xC3, 0xC4, 0xC5, 0xC6, 0xC7, 0xC8, 0xC9, 0xCA, 0xD2, 0xD3, 0xD4, 0xD5, 0xD6, 0xD7, 0xD8, 0xD9, 0xDA, 0xE1, 0xE2,
            0xE3, 0xE4, 0xE5, 0xE6, 0xE7, 0xE8, 0xE9, 0xEA, 0xF1, 0xF2, 0xF3, 0xF4, 0xF5, 0xF6, 0xF7, 0xF8, 0xF9, 0xFA,
        };
    }
}
