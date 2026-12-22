using System;
using System.Collections.Generic;
using System.Linq;

namespace SimpleReports.Tests
{
    /// <summary>A small image file and what a page must show for it.</summary>
    internal sealed class ImageCase
    {
        public ImageCase(string name, string extension, byte[] file, byte[]? rgba)
        {
            Name = name;
            Extension = extension;
            File = file;
            Rgba = rgba;
        }

        public string Name { get; }
        public string Extension { get; }
        public byte[] File { get; }

        /// <summary>The expected pixels, top row first; null for a JPEG, whose pixels are the viewer's business.</summary>
        public byte[]? Rgba { get; }
    }

    /// <summary>The image types of doc/pdf_writer_spec.md §3.4 (T-PDF-10), 23 x 17 pixels each, so that rows end within a byte.</summary>
    internal static class ImageCases
    {
        public const int Width = 23, Height = 17;

        private static readonly byte[] Rgb = Picture();

        /// <summary>Types that must work.</summary>
        public static List<ImageCase> Supported()
        {
            var cases = new List<ImageCase>();
            void Add(string name, string extension, byte[] file, Func<int, uint>? pixel) => cases.Add(new ImageCase(name, extension, file, pixel == null ? null : Pixels(pixel)));

            byte[] rgba = Samples(4, (i, o) =>
            {
                Buffer.BlockCopy(Rgb, i * 3, o, i * 4, 3);
                o[i * 4 + 3] = Alpha(i);
            });
            byte[] grey = Samples(1, (i, o) => o[i] = Grey(i));
            byte[] greyAlpha = Samples(2, (i, o) =>
            {
                o[i * 2] = Grey(i);
                o[i * 2 + 1] = Alpha(i);
            });
            uint GreyPixel(int i) => Color(Grey(i), Grey(i), Grey(i), 255);

            foreach (bool interlaced in new[] { false, true })
            {
                string suffix = interlaced ? "-interlaced" : "";
                Add("png-rgb" + suffix, "png", ImageFiles.Png(Width, Height, 8, 2, Rgb, interlaced: interlaced), i => Opaque(i));
                Add("png-rgba" + suffix, "png", ImageFiles.Png(Width, Height, 8, 6, rgba, interlaced: interlaced), i => Opaque(i) & 0xFFFFFF | (uint)Alpha(i) << 24);
                Add("png-grey" + suffix, "png", ImageFiles.Png(Width, Height, 8, 0, grey, interlaced: interlaced), GreyPixel);
                Add("png-grey-alpha" + suffix, "png", ImageFiles.Png(Width, Height, 8, 4, greyAlpha, interlaced: interlaced), i => GreyPixel(i) & 0xFFFFFF | (uint)Alpha(i) << 24);
                Add("png-palette-8" + suffix, "png", ImageFiles.Png(Width, Height, 8, 3, Indexes(8, 200), Palette(200), interlaced: interlaced), i => Entry(i, 200));
            }
            Add("png-palette-4", "png", ImageFiles.Png(Width, Height, 4, 3, Indexes(4, 16), Palette(16)), i => Entry(i, 16));
            Add("png-palette-4-short", "png", ImageFiles.Png(Width, Height, 4, 3, Indexes(4, 5), Palette(5)), i => Entry(i, 5));
            Add("png-palette-1", "png", ImageFiles.Png(Width, Height, 1, 3, Indexes(1, 2), Palette(2)), i => Entry(i, 2));
            // Fewer alpha values than colours: the rest is opaque.
            byte[] alphas = { 0, 64, 128, 255, 200 };
            uint WithAlpha(int i, int colors) => Entry(i, colors) & 0xFFFFFF | (uint)(i % colors < alphas.Length ? alphas[i % colors] : 255) << 24;
            Add("png-palette-8-alpha", "png", ImageFiles.Png(Width, Height, 8, 3, Indexes(8, 200), Palette(200), alphas), i => WithAlpha(i, 200));
            Add("png-palette-4-alpha", "png", ImageFiles.Png(Width, Height, 4, 3, Indexes(4, 16), Palette(16), alphas), i => WithAlpha(i, 16));
            Add("png-palette-1-alpha", "png", ImageFiles.Png(Width, Height, 1, 3, Indexes(1, 2), Palette(2), new byte[] { 0 }), i => Entry(i, 2) & 0xFFFFFF | (i % 2 == 0 ? 0 : 0xFF000000));
            // A single transparent colour is ignored.
            Add("png-rgb-transparent-colour", "png", ImageFiles.Png(Width, Height, 8, 2, Rgb, transparency: new byte[] { 0, Rgb[0], 0, Rgb[1], 0, Rgb[2] }), i => Opaque(i));
            Add("png-grey-transparent-colour", "png", ImageFiles.Png(Width, Height, 8, 0, grey, transparency: new byte[] { 0, Grey(0) }), GreyPixel);

            byte[] bgr = Samples(3, (i, o) => { for (int c = 0; c < 3; c++) o[i * 3 + c] = Rgb[i * 3 + 2 - c]; });
            byte[] bgr0 = Samples(4, (i, o) => { for (int c = 0; c < 3; c++) o[i * 4 + c] = Rgb[i * 3 + 2 - c]; });
            foreach (bool topDown in new[] { false, true })
            {
                string suffix = topDown ? "-top-down" : "";
                Add("bmp-1" + suffix, "bmp", ImageFiles.Bmp(Width, Height, 1, Indexes(1, 2), Palette(2), topDown), i => Entry(i, 2));
                Add("bmp-4" + suffix, "bmp", ImageFiles.Bmp(Width, Height, 4, Indexes(4, 16), Palette(16), topDown), i => Entry(i, 16));
                Add("bmp-8" + suffix, "bmp", ImageFiles.Bmp(Width, Height, 8, Indexes(8, 200), Palette(200), topDown), i => Entry(i, 200));
                Add("bmp-24" + suffix, "bmp", ImageFiles.Bmp(Width, Height, 24, bgr, null, topDown), i => Opaque(i));
                Add("bmp-32" + suffix, "bmp", ImageFiles.Bmp(Width, Height, 32, bgr0, null, topDown), i => Opaque(i));
            }

            Add("jpeg", "jpg", ImageFiles.Jpeg(Width, Height, Rgb), null);
            Add("jpeg-progressive", "jpg", ImageFiles.Jpeg(Width, Height, Rgb, progressive: true), null);
            Add("jpeg-grey", "jpg", ImageFiles.Jpeg(Width, Height, Rgb, components: 1), null);
            byte[] cut = ImageFiles.Jpeg(Width, Height, Rgb);
            Array.Resize(ref cut, cut.Length - 60);
            Add("jpeg-truncated", "jpg", cut, null);
            return cases;
        }

        /// <summary>Types and damages that give a diagnostic.</summary>
        public static List<ImageCase> Rejected()
        {
            var cases = new List<ImageCase>();
            void Add(string name, string extension, byte[] file) => cases.Add(new ImageCase(name, extension, file, null));
            Add("png-grey-1", "png", ImageFiles.Png(Width, Height, 1, 0, Indexes(1, 2)));
            Add("png-grey-2", "png", ImageFiles.Png(Width, Height, 2, 0, Indexes(2, 4)));
            Add("png-grey-4", "png", ImageFiles.Png(Width, Height, 4, 0, Indexes(4, 16)));
            Add("png-palette-2", "png", ImageFiles.Png(Width, Height, 2, 3, Indexes(2, 4), Palette(4)));
            foreach (int type in new[] { 0, 2, 4, 6 })
                Add("png-16-bit-type-" + type, "png", ImageFiles.Png(Width, Height, 16, type, new byte[Width * Height * 2 * (type == 0 ? 1 : type == 2 ? 3 : type == 4 ? 2 : 4)]));
            byte[] good = ImageFiles.Png(Width, Height, 8, 2, Rgb);
            var damaged = (byte[])good.Clone();
            damaged[good.Length / 2] ^= 0x55;
            Add("png-damaged", "png", damaged);
            Add("png-truncated", "png", good.Take(good.Length / 2).ToArray());
            Add("bmp-16", "bmp", ImageFiles.Bmp(Width, Height, 16, new byte[(Width * 16 + 7) / 8 * Height]));
            var runs = new List<byte>();
            for (int y = 0; y < Height; y++) runs.AddRange(new byte[] { Width, (byte)y, 0, 0 });
            runs.AddRange(new byte[] { 0, 1 });
            Add("bmp-run-length", "bmp", ImageFiles.Bmp(Width, Height, 8, new byte[0], Palette(200), compression: 1, compressed: runs.ToArray()));
            Add("bmp-truncated", "bmp", ImageFiles.Bmp24(Width, Height, Rgb).Take(400).ToArray());
            Add("jpeg-cmyk", "jpg", ImageFiles.Jpeg(Width, Height, Rgb, components: 4));
            return cases;
        }

        private static byte[] Picture()
        {
            var rgb = new byte[Width * Height * 3];
            for (int i = 0; i < Width * Height; i++)
            {
                rgb[i * 3] = (byte)(i % Width * 11);
                rgb[i * 3 + 1] = (byte)(255 - i / Width * 15);
                rgb[i * 3 + 2] = (byte)(i * 37);
            }
            return rgb;
        }

        private static byte[] Samples(int bytes, Action<int, byte[]> set)
        {
            var samples = new byte[Width * Height * bytes];
            for (int i = 0; i < Width * Height; i++) set(i, samples);
            return samples;
        }

        private static byte Grey(int i) => (byte)(i * 7);
        private static byte Alpha(int i) => (byte)(i % 5 == 0 ? 0 : i % 5 == 1 ? 255 : i * 3);
        private static uint Color(int r, int g, int b, int a) => (uint)(r | g << 8 | b << 16) | (uint)a << 24;
        private static uint Opaque(int i) => Color(Rgb[i * 3], Rgb[i * 3 + 1], Rgb[i * 3 + 2], 255);

        /// <summary>Pixel i has the colour number i modulo <paramref name="colors"/>.</summary>
        private static byte[] Indexes(int bits, int colors)
        {
            int stride = (Width * bits + 7) / 8;
            var rows = new byte[stride * Height];
            for (int i = 0; i < Width * Height; i++)
            {
                int bit = i % Width * bits;
                rows[i / Width * stride + bit / 8] |= (byte)(i % colors << 8 - bits - bit % 8);
            }
            return rows;
        }

        private static byte[] Palette(int colors) => Enumerable.Range(0, colors).SelectMany(n => new[] { (byte)(250 - n), (byte)(n * 53 + 20), (byte)(n * 91) }).ToArray();

        private static uint Entry(int i, int colors)
        {
            byte[] palette = Palette(colors);
            int n = i % colors * 3;
            return Color(palette[n], palette[n + 1], palette[n + 2], 255);
        }

        private static byte[] Pixels(Func<int, uint> pixel) => Samples(4, (i, o) =>
        {
            uint v = pixel(i);
            for (int c = 0; c < 4; c++) o[i * 4 + c] = (byte)(v >> 8 * c);
        });
    }
}
