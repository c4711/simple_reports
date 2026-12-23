using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace SimpleReports.Pdf.Writer
{
    /// <summary>
    /// A PNG file: 8 bits per sample, or a palette of 1, 4 or 8 bits (PW-Q8). A plain one goes into the PDF as it is, because
    /// PDF can read PNG's compressed rows (PW-F31); transparent and interlaced ones are unpacked.
    /// </summary>
    internal sealed class PngImage
    {
        private const int Grey = 0, Rgb = 2, Indexed = 3, GreyAlpha = 4, RgbAlpha = 6;
        private const uint Ihdr = 0x49484452, Plte = 0x504C5445, Trns = 0x74524E53, Idat = 0x49444154, Iend = 0x49454E44;

        private static readonly int[] PassX = { 0, 4, 0, 2, 0, 1, 0 }, PassY = { 0, 0, 4, 0, 2, 0, 1 };
        private static readonly int[] StepX = { 8, 8, 4, 4, 2, 2, 1 }, StepY = { 8, 8, 8, 4, 4, 2, 2 };

        private readonly byte[] _file;
        private readonly List<ArraySegment<byte>> _data = new List<ArraySegment<byte>>();
        private readonly int _type;
        private readonly byte[]? _alphas;

        public static bool Is(byte[] f) => f.Length >= 8 && f[0] == 0x89 && f[1] == 'P' && f[2] == 'N' && f[3] == 'G' && f[4] == 13 && f[5] == 10 && f[6] == 26 && f[7] == 10;

        /// <summary>Reads the structure and checks every chunk's checksum; nothing is unpacked yet.</summary>
        public PngImage(byte[] file)
        {
            _file = file;
            bool ended = false;
            for (long next = 8; !ended;)
            {
                if (next + 12 > file.Length) throw ImageFormatException.Damaged("it ends too early");
                int at = (int)next;
                uint length = Big(at), type = Big(at + 4);
                next += 12L + length;
                if (next > file.Length) throw ImageFormatException.Damaged("it ends too early");
                int start = at + 8, size = (int)length;
                if (Crc32.Of(file, at + 4, size + 4) != Big(start + size)) throw ImageFormatException.Damaged("a checksum is wrong");
                if (at == 8 != (type == Ihdr)) throw ImageFormatException.Damaged("its header is not in place");
                switch (type)
                {
                    case Ihdr:
                        if (size != 13) throw ImageFormatException.Damaged("its header is not valid");
                        uint width = Big(start), height = Big(start + 4);
                        if (width == 0 || height == 0 || width > int.MaxValue || height > int.MaxValue) throw ImageFormatException.Damaged("its size is not valid");
                        Width = (int)width;
                        Height = (int)height;
                        Bits = file[start + 8];
                        _type = file[start + 9];
                        if (file[start + 10] != 0 || file[start + 11] != 0 || file[start + 12] > 1) throw ImageFormatException.Damaged("its header is not valid");
                        Interlaced = file[start + 12] == 1;
                        CheckType();
                        break;
                    case Plte:
                        if (size == 0 || size > 768 || size % 3 != 0) throw ImageFormatException.Damaged("its palette is not valid");
                        if (_type == Indexed) Palette = Copy(start, Math.Min(size, 3 << Bits));
                        break;
                    case Trns:
                        // The single transparent colour of a grey or RGB image is ignored, as before.
                        if (_type == Indexed) _alphas = Copy(start, size);
                        break;
                    case Idat:
                        if (size > 0) _data.Add(new ArraySegment<byte>(file, start, size));
                        break;
                    case Iend:
                        ended = true;
                        break;
                    default:
                        // An upper-case first letter: the image cannot be read without knowing this chunk.
                        if ((type >> 24 & 0x20) == 0) throw new ImageFormatException("it uses an unknown extension of PNG.");
                        break;
                }
            }
            if (_type == Indexed && Palette == null) throw ImageFormatException.Damaged("its palette is missing");
            CheckZlibHeader();
        }

        public int Width { get; }
        public int Height { get; }
        public int Bits { get; }
        public bool Interlaced { get; }

        /// <summary>RGB values, for an image with colour numbers.</summary>
        public byte[]? Palette { get; }

        /// <summary>The colours of a pixel, without transparency.</summary>
        public int Colors => _type == Rgb || _type == RgbAlpha ? 3 : 1;

        /// <summary>The compressed rows, as PDF's PNG predictor reads them; null when they must be unpacked.</summary>
        public List<ArraySegment<byte>>? Packed => Interlaced || _type == GreyAlpha || _type == RgbAlpha ? null : _data;

        private int Channels => _type == RgbAlpha ? 4 : _type == Rgb ? 3 : _type == GreyAlpha ? 2 : 1;

        private void CheckType()
        {
            bool palette = _type == Indexed;
            if (!palette && _type != Grey && _type != Rgb && _type != GreyAlpha && _type != RgbAlpha) throw ImageFormatException.Damaged("its colour type is not valid");
            if (Bits == 8 || (palette && (Bits == 1 || Bits == 4))) return;
            throw new ImageFormatException("a PNG " + (palette ? "with a palette" : _type == Grey ? "in greyscale" : "in colour") + " and " + Bits + " bits per " + (palette ? "pixel" : "colour value") + " is not supported.");
        }

        private void CheckZlibHeader()
        {
            var head = new int[2];
            int n = 0;
            foreach (ArraySegment<byte> part in _data)
                for (int i = 0; i < part.Count && n < 2; i++) head[n++] = part.Array![part.Offset + i];
            if (n < 2 || (head[0] & 15) != 8 || (head[0] * 256 + head[1]) % 31 != 0 || (head[1] & 32) != 0) throw ImageFormatException.Damaged("its pixels cannot be read");
        }

        /// <summary>
        /// Unpacks what cannot go into the PDF as it is. <paramref name="colors"/> is null when <see cref="Packed"/> serves,
        /// <paramref name="alpha"/> when every pixel is opaque.
        /// </summary>
        public void Unpack(out PixelRows? colors, out PixelRows? alpha)
        {
            colors = alpha = null;
            bool transparent = Channels != Colors || (_alphas != null && HasTransparency(_alphas));
            if (Packed != null && !transparent) return;

            // A wrong size in a damaged file must not reserve memory: deflate packs 1,032 bytes into one at most.
            long packed = 0, stride = ((long)Width * Channels * Bits + 7) / 8;
            foreach (ArraySegment<byte> part in _data) packed += part.Count;
            if (stride > packed * 1032 / Height) throw ImageFormatException.Damaged("its pixels end too early");
            if (stride >= PixelRows.MaxBytes) throw new ImageFormatException("it is too large.");

            if (Packed == null) colors = new PixelRows(Width, Height, Colors, Bits);
            if (transparent) alpha = new PixelRows(Width, Height, 1, 8);
            byte opaque = 255;
            try
            {
                using (var source = new SegmentStream(_data))
                using (var inflate = new DeflateStream(source, CompressionMode.Decompress))
                {
                    if (!Interlaced)
                    {
                        Pass(inflate, 0, 0, 1, 1, colors, alpha, ref opaque);
                    }
                    else
                    {
                        for (int p = 0; p < 7; p++) Pass(inflate, PassX[p], PassY[p], StepX[p], StepY[p], colors, alpha, ref opaque);
                    }
                }
            }
            catch (InvalidDataException)
            {
                throw ImageFormatException.Damaged("its pixels cannot be read");
            }
            if (opaque == 255) alpha = null;
        }

        private static bool HasTransparency(byte[] alphas)
        {
            foreach (byte a in alphas) if (a != 255) return true;
            return false;
        }

        /// <summary>One pass of an interlaced image, or the whole image as a pass with steps of 1.</summary>
        private void Pass(Stream inflate, int x0, int y0, int dx, int dy, PixelRows? colors, PixelRows? alpha, ref byte opaque)
        {
            int width = (int)(((long)Width - x0 + dx - 1) / dx), height = (int)(((long)Height - y0 + dy - 1) / dy);
            if (width <= 0 || height <= 0) return;
            int stride = (int)(((long)width * Channels * Bits + 7) / 8), distance = Math.Max(1, Channels * Bits / 8);
            byte[] row = new byte[stride], above = new byte[stride];
            int block = (int)Math.Min(height, Math.Max(1, 65536 / (stride + 1L)));   // rows read at once
            var input = new byte[block * (stride + 1)];
            int at = 0, have = 0;
            for (int n = 0; n < height; n++)
            {
                if (at == have)
                {
                    at = 0;
                    have = Math.Min(block, height - n) * (stride + 1);
                    for (int read = 0; read < have;)
                    {
                        int count = inflate.Read(input, read, have - read);
                        if (count == 0) throw ImageFormatException.Damaged("its pixels end too early");
                        read += count;
                    }
                }
                Unfilter(input, at, row, above, stride, distance);
                at += stride + 1;
                int y = y0 + n * dy;
                if (Bits == 8) Bytes(row, y, x0, dx, colors, alpha, ref opaque);
                else Packs(row, width, y, x0, dx, colors, alpha, ref opaque);
                byte[] swap = row;
                row = above;
                above = swap;
            }
        }

        private void Bytes(byte[] row, int y, int x0, int dx, PixelRows? colors, PixelRows? alpha, ref byte opaque)
        {
            byte[]? c = colors?.Data, a = alpha?.Data;
            int all = opaque, to = colors == null ? 0 : y * colors.Stride + 1 + x0 * Colors, toAlpha = alpha == null ? 0 : y * alpha.Stride + 1 + x0;
            switch (_type)
            {
                case RgbAlpha:
                    for (int i = 0; i + 3 < row.Length; i += 4, to += 3 * dx, toAlpha += dx)
                    {
                        c![to] = row[i];
                        c[to + 1] = row[i + 1];
                        c[to + 2] = row[i + 2];
                        a![toAlpha] = row[i + 3];
                        all &= row[i + 3];
                    }
                    break;
                case GreyAlpha:
                    for (int i = 0; i + 1 < row.Length; i += 2, to += dx, toAlpha += dx)
                    {
                        c![to] = row[i];
                        a![toAlpha] = row[i + 1];
                        all &= row[i + 1];
                    }
                    break;
                case Rgb:
                    for (int i = 0; i + 2 < row.Length; i += 3, to += 3 * dx)
                    {
                        c![to] = row[i];
                        c[to + 1] = row[i + 1];
                        c[to + 2] = row[i + 2];
                    }
                    break;
                default:
                    for (int i = 0; i < row.Length; i++, to += dx, toAlpha += dx)
                    {
                        if (c != null) c[to] = row[i];
                        if (a == null) continue;
                        byte value = row[i] < _alphas!.Length ? _alphas[row[i]] : (byte)255;
                        a[toAlpha] = value;
                        all &= value;
                    }
                    break;
            }
            opaque = (byte)all;
        }

        /// <summary>Colour numbers of 1 or 4 bits.</summary>
        private void Packs(byte[] row, int width, int y, int x0, int dx, PixelRows? colors, PixelRows? alpha, ref byte opaque)
        {
            int mask = (1 << Bits) - 1;
            for (int i = 0; i < width; i++)
            {
                int from = i * Bits, value = row[from >> 3] >> 8 - Bits - (from & 7) & mask, x = x0 + i * dx;
                if (colors != null)
                {
                    int to = x * Bits;
                    colors.Data[y * colors.Stride + 1 + (to >> 3)] |= (byte)(value << 8 - Bits - (to & 7));
                }
                if (alpha == null) continue;
                byte a = value < _alphas!.Length ? _alphas[value] : (byte)255;
                alpha.Data[y * alpha.Stride + 1 + x] = a;
                opaque &= a;
            }
        }

        private static void Unfilter(byte[] s, int at, byte[] row, byte[] above, int n, int distance)
        {
            int first = Math.Min(distance, n);
            switch (s[at++])
            {
                case 0:
                    Buffer.BlockCopy(s, at, row, 0, n);
                    break;
                case 1:
                    for (int i = 0; i < first; i++) row[i] = s[at + i];
                    for (int i = first; i < n; i++) row[i] = (byte)(s[at + i] + row[i - distance]);
                    break;
                case 2:
                    for (int i = 0; i < n; i++) row[i] = (byte)(s[at + i] + above[i]);
                    break;
                case 3:
                    for (int i = 0; i < first; i++) row[i] = (byte)(s[at + i] + (above[i] >> 1));
                    for (int i = first; i < n; i++) row[i] = (byte)(s[at + i] + (row[i - distance] + above[i] >> 1));
                    break;
                case 4:
                    for (int i = 0; i < first; i++) row[i] = (byte)(s[at + i] + above[i]);
                    for (int i = first; i < n; i++)
                    {
                        int a = row[i - distance], b = above[i], c = above[i - distance];
                        int pa = b - c, pb = a - c, pc = pa + pb;
                        if (pa < 0) pa = -pa;
                        if (pb < 0) pb = -pb;
                        if (pc < 0) pc = -pc;
                        row[i] = (byte)(s[at + i] + (pa <= pb && pa <= pc ? a : pb <= pc ? b : c));
                    }
                    break;
                default:
                    throw ImageFormatException.Damaged("its pixels cannot be read");
            }
        }

        private byte[] Copy(int start, int length)
        {
            var copy = new byte[length];
            Buffer.BlockCopy(_file, start, copy, 0, length);
            return copy;
        }

        private uint Big(int i) => (uint)(_file[i] << 24 | _file[i + 1] << 16 | _file[i + 2] << 8 | _file[i + 3]);

        /// <summary>The parts of the compressed rows as one stream, without the two bytes of the zlib header.</summary>
        private sealed class SegmentStream : Stream
        {
            private readonly List<ArraySegment<byte>> _parts;
            private int _part, _at, _skip = 2;

            public SegmentStream(List<ArraySegment<byte>> parts)
            {
                _parts = parts;
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                while (_part < _parts.Count)
                {
                    ArraySegment<byte> part = _parts[_part];
                    int skip = Math.Min(_skip, part.Count - _at);
                    _skip -= skip;
                    _at += skip;
                    int n = Math.Min(count, part.Count - _at);
                    if (n > 0)
                    {
                        Buffer.BlockCopy(part.Array!, part.Offset + _at, buffer, offset, n);
                        _at += n;
                        return n;
                    }
                    if (_at < part.Count) return 0;   // nothing asked for
                    _part++;
                    _at = 0;
                }
                return 0;
            }

            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
    }
}
