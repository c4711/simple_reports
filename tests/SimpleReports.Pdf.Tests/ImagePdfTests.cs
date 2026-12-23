using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using SimpleReports.Diagnostics;
using SimpleReports.PageModel;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.Pdf.Tests
{
    /// <summary>T-PDF-10: the image types of doc/pdf_writer_spec.md §3.4 in the own PDF writer.</summary>
    public sealed class ImagePdfTests : IDisposable
    {
        private static readonly PdfOptions Options = new PdfOptions(new DateTime(2026, 12, 22, 10, 0, 0));
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "sr-images-" + Path.GetRandomFileName());

        public ImagePdfTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        public static IEnumerable<object[]> SupportedNames() => ImageCases.Supported().Select(c => new object[] { c.Name });

        public static IEnumerable<object[]> RejectedNames() => ImageCases.Rejected().Select(c => new object[] { c.Name });

        [Theory]
        [MemberData(nameof(SupportedNames))]
        public void TheFileHoldsEveryPixel(string name)
        {
            ImageCase image = ImageCases.Supported().Single(c => c.Name == name);
            byte[] pdf = Render(image);
            Assert.Empty(PdfChecks.XrefProblems(pdf));
            Assert.Equal(pdf, Render(image));
            List<PdfPixels> found = PdfPixels.ReadAll(pdf);
            PdfPixels picture = found.Last();   // the mask comes first
            Assert.Equal(ImageCases.Width, picture.Width);
            Assert.Equal(ImageCases.Height, picture.Height);
            if (image.Rgba == null)
            {
                Assert.Single(found);
                Assert.Equal(image.File, picture.Data);   // unchanged (PW-F30)
                return;
            }
            bool transparent = false;
            for (int i = 3; i < image.Rgba.Length; i += 4) transparent |= image.Rgba[i] != 255;
            Assert.Equal(transparent ? 2 : 1, found.Count);
            for (int i = 0; i < ImageCases.Width * ImageCases.Height; i++)
            {
                int alpha = transparent ? found[0].Rgb(i)[0] : 255;
                Assert.Equal(image.Rgba.Skip(i * 4).Take(4).Select(b => (int)b), picture.Rgb(i).Select(b => (int)b).Concat(new[] { alpha }));
            }
        }

        [Theory]
        [InlineData("png-rgb")]
        [InlineData("png-grey")]
        [InlineData("png-palette-4")]
        [InlineData("png-palette-8-alpha")]
        public void PlainPngDataIsNotPackedAgain(string name)
        {
            ImageCase image = ImageCases.Supported().Single(c => c.Name == name);
            string file = PdfChecks.Latin1.GetString(image.File);
            int at = file.IndexOf("IDAT", StringComparison.Ordinal), length = image.File[at - 2] << 8 | image.File[at - 1];
            Assert.Contains(file.Substring(at + 4, length), PdfChecks.Latin1.GetString(Render(image)));
        }

        [Theory]
        [MemberData(nameof(RejectedNames))]
        public void AnUnusableFileIsSR5013AndNothingIsWritten(string name)
        {
            ImageCase image = ImageCases.Rejected().Single(c => c.Name == name);
            using (var output = new MemoryStream())
            {
                var e = Assert.Throws<ReportException>(() => Writer.PageModelPdfWriter.Render(Model(Entry(image)), output, Options));
                Diagnostic d = Assert.Single(e.Diagnostics);
                Assert.Equal("SR5013", d.Code);
                Assert.Contains(name + "." + image.Extension, d.Message);
                Assert.Equal(0, output.Length);
            }
        }

        [Fact]
        public void EveryUnusableFileIsReported()
        {
            ImageCase[] cases = ImageCases.Rejected().Take(2).ToArray();
            ImageEntry good = Entry(ImageCases.Supported()[0]), changed = Entry(ImageCases.Supported()[1]);
            var other = new ImageEntry("other", changed.Path, good.Hash.Replace('a', 'b'), 1, 1);
            var missing = new ImageEntry("missing", Path.Combine(_folder, "missing.png"), "sha256:0", 1, 1);
            var e = Assert.Throws<ReportException>(() => Render(Model(Entry(cases[0]), good, Entry(cases[1]), other, missing)));
            Assert.Equal(new[] { "SR5013", "SR5013", "SR5012", "SR5012" }, e.Diagnostics.Select(d => d.Code));
        }

        [Fact]
        public void AFileIsEmbeddedOnceAndAnUndrawnOneNotAtAll()
        {
            ImageEntry a = Entry(ImageCases.Supported()[0]), b = Entry(ImageCases.Supported()[2]);
            string copy = Path.Combine(_folder, "copy.png");
            File.Copy(a.Path, copy);
            var items = new PageItem[] { Item(a.Id, 10), Item("copy", 50), Item(a.Id, 90) };
            var model = new PageModelDocument("once", new FontEntry[0], new[] { a, new ImageEntry("copy", copy, a.Hash, 1, 1), b },
                new[] { new Page(1, 1, 200, 200, false, items), new Page(2, 1, 200, 200, false, items) });
            byte[] pdf = Render(model);
            Assert.Single(PdfPixels.ReadAll(pdf));
            using (var document = UglyToad.PdfPig.PdfDocument.Open(pdf))
                Assert.All(document.GetPages(), p => Assert.Equal(3, p.GetImages().Count()));
        }

        [Fact]
        public void AnotherImageChangesTheDocumentId()
        {
            string Id(ImageCase c) => Regex.Match(PdfChecks.Latin1.GetString(Render(c)), @"/ID\[<([0-9A-F]+)>").Groups[1].Value;
            List<ImageCase> cases = ImageCases.Supported();
            Assert.Equal(cases.Count, cases.Select(Id).Distinct().Count());
            Assert.Equal("657A3988D45805D66B15BC8005EC458E", Id(cases.Single(c => c.Name == "bmp-24")));   // the same on both runtimes (PW-F06)
        }

        /// <summary>Common in real files, though PDFsharp refused them or failed.</summary>
        [Fact]
        public void OrdinaryVariantsOfTheHeadersAreRead()
        {
            var palette = new byte[768];
            for (int i = 0; i < 768; i++) palette[i] = (byte)(i * 5);
            byte[] all = ImageFiles.Bmp(ImageCases.Width, ImageCases.Height, 8, new byte[ImageCases.Width * ImageCases.Height], palette);
            all[46] = all[47] = 0;   // "all colours"
            Assert.Equal(new byte[] { 0, 5, 10 }, PdfPixels.ReadAll(Render(new ImageCase("all-colours", "bmp", all, null))).Single().Rgb(0));

            byte[] bmp = ImageCases.Supported().Single(c => c.Name == "bmp-24").File;
            Render(new ImageCase("padded", "bmp", bmp.Concat(new byte[2]).ToArray(), null));
            byte[] jpeg = ImageCases.Supported().Single(c => c.Name == "jpeg").File;
            Render(new ImageCase("no-jfif", "jpg", jpeg.Take(2).Concat(jpeg.Skip(20)).ToArray(), null));
        }

        /// <summary>Sizes near the limits of the formats: found by the fuzzer (width times height did not fit into 64 bits).</summary>
        [Theory]
        [InlineData("bmp-32", 18, 22, false)]
        [InlineData("png-rgba", 16, 20, true)]
        [InlineData("png-rgb-interlaced", 16, 20, true)]
        public void AHugeSizeInASmallFileIsSR5013(string name, int width, int height, bool bigEndian)
        {
            foreach ((int w, int h) in new[] { (int.MaxValue, int.MaxValue), (0x4A000017, 0x6F00375A), (int.MaxValue, 1), (1, int.MaxValue) })
            {
                ImageCase source = ImageCases.Supported().Single(c => c.Name == name);
                var file = (byte[])source.File.Clone();
                for (int i = 0; i < 4; i++)
                {
                    int shift = bigEndian ? 24 - 8 * i : 8 * i;
                    file[width + i] = (byte)(w >> shift);
                    file[height + i] = (byte)(h >> shift);
                }
                if (bigEndian) ImageFiles.RepairChecksums(file);
                var e = Assert.Throws<ReportException>(() => Render(new ImageCase("huge", source.Extension, file, null)));
                Assert.Equal("SR5013", Assert.Single(e.Diagnostics).Code);
            }
        }

        /// <summary>A damaged file is drawn or gives SR5013, never another exception (more in SimpleReports.Fuzz).</summary>
        [Fact]
        public void DamagedFilesNeverCrash()
        {
            uint state = 20261222;
            int rejected = 0;
            foreach (ImageCase image in ImageCases.Supported())
            {
                for (int round = 0; round < 60; round++)
                {
                    var file = (byte[])image.File.Clone();
                    if (round % 4 == 0) Array.Resize(ref file, (int)(ImageFiles.Next(ref state) % (uint)file.Length));
                    // Most changes in the header, where the sizes are; PNG checksums are made right again.
                    else for (int n = 0; n < 3; n++) file[ImageFiles.Next(ref state) % (uint)Math.Min(file.Length, round % 2 == 0 ? 60 : file.Length)] = (byte)ImageFiles.Next(ref state);
                    if (image.Extension == "png") ImageFiles.RepairChecksums(file);
                    try
                    {
                        Render(new ImageCase("damaged", image.Extension, file, null));
                    }
                    catch (ReportException e)
                    {
                        rejected++;
                        Assert.All(e.Diagnostics, d => Assert.Equal("SR5013", d.Code));
                    }
                }
            }
            Assert.True(rejected > 500, rejected + " rejected");
        }

        private ImageEntry Entry(ImageCase image)
        {
            string path = Path.Combine(_folder, image.Name + "." + image.Extension);
            File.WriteAllBytes(path, image.File);
            return new ImageEntry(image.Name, path, PdfChecks.HashOf(path), ImageCases.Width, ImageCases.Height);
        }

        private static ImageItem Item(string id, double x) => new ImageItem(x, 20, 30, 20, id, "stretch", null, null);

        private static PageModelDocument Model(params ImageEntry[] images) =>
            new PageModelDocument("images", new FontEntry[0], images, new[] { new Page(1, 1, 200, 200, false, images.Select(i => (PageItem)Item(i.Id, 10)).ToArray()) });

        private byte[] Render(ImageCase image) => Render(Model(Entry(image)));

        private static byte[] Render(PageModelDocument model) => PdfChecks.Render(model, Options, PdfChecks.Writer);

        /// <summary>An image object of a PDF, unpacked by the test's own code.</summary>
        private sealed class PdfPixels
        {
            private byte[]? _palette;
            private int _colors, _bits;

            public int Width { get; private set; }
            public int Height { get; private set; }

            /// <summary>The packed samples without row types; the file itself for a JPEG.</summary>
            public byte[] Data { get; private set; } = new byte[0];

            public static List<PdfPixels> ReadAll(byte[] pdf)
            {
                string raw = PdfChecks.Latin1.GetString(pdf);
                return Regex.Matches(raw, @"<</Type/XObject/Subtype/Image/Width (\d+)/Height (\d+)/BitsPerComponent (\d)(.*?)/Length (\d+)>>\nstream\n", RegexOptions.Singleline)
                    .Cast<Match>().Select(m => new PdfPixels(m, pdf)).ToList();
            }

            private PdfPixels(Match m, byte[] pdf)
            {
                int Int(int group) => int.Parse(m.Groups[group].Value, CultureInfo.InvariantCulture);
                Width = Int(1);
                Height = Int(2);
                _bits = Int(3);
                string entries = m.Groups[4].Value;
                _colors = entries.Contains("/DeviceRGB") && !entries.Contains("/Indexed") ? 3 : 1;
                byte[] stream = pdf.Skip(m.Index + m.Length).Take(Int(5)).ToArray();
                if (entries.Contains("/DCTDecode"))
                {
                    Data = stream;
                    return;
                }
                Match palette = Regex.Match(entries, @"/Indexed/DeviceRGB (\d+)\((.*)\)\]", RegexOptions.Singleline);
                if (palette.Success)
                {
                    string text = Regex.Replace(palette.Groups[2].Value, @"\\(.)", e => e.Groups[1].Value == "r" ? "\r" : e.Groups[1].Value, RegexOptions.Singleline);
                    _palette = PdfChecks.Latin1.GetBytes(text);
                    Assert.Equal((int.Parse(palette.Groups[1].Value, CultureInfo.InvariantCulture) + 1) * 3, _palette.Length);
                }
                Assert.Contains("/DecodeParms<</Predictor 15/Colors " + _colors + "/BitsPerComponent " + _bits + "/Columns " + Width + ">>", entries);

                var unpacked = new MemoryStream();
                using (var inflate = new DeflateStream(new MemoryStream(stream, 2, stream.Length - 2), CompressionMode.Decompress)) inflate.CopyTo(unpacked);
                byte[] rows = unpacked.ToArray();
                int stride = (Width * _colors * _bits + 7) / 8, step = Math.Max(1, _colors * _bits / 8);
                Assert.Equal((stride + 1) * Height, rows.Length);
                Data = new byte[stride * Height];
                for (int y = 0; y < Height; y++)
                    for (int x = 0; x < stride; x++)
                    {
                        int at = y * stride + x, a = x >= step ? Data[at - step] : 0, b = y > 0 ? Data[at - stride] : 0, c = x >= step && y > 0 ? Data[at - stride - step] : 0;
                        int type = rows[y * (stride + 1)], p = a + b - c;
                        int paeth = Math.Abs(p - a) <= Math.Abs(p - b) && Math.Abs(p - a) <= Math.Abs(p - c) ? a : Math.Abs(p - b) <= Math.Abs(p - c) ? b : c;
                        Data[at] = (byte)(rows[y * (stride + 1) + 1 + x] + (type == 0 ? 0 : type == 1 ? a : type == 2 ? b : type == 3 ? (a + b) / 2 : paeth));
                    }
            }

            public byte[] Rgb(int pixel)
            {
                int stride = (Width * _colors * _bits + 7) / 8, x = pixel % Width, row = pixel / Width * stride;
                if (_colors == 3) return new[] { Data[row + x * 3], Data[row + x * 3 + 1], Data[row + x * 3 + 2] };
                int value = Data[row + x * _bits / 8] >> 8 - _bits - x * _bits % 8 & (1 << _bits) - 1;
                if (_palette == null) return new[] { (byte)value, (byte)value, (byte)value };
                return new[] { _palette[value * 3], _palette[value * 3 + 1], _palette[value * 3 + 2] };
            }
        }
    }
}
