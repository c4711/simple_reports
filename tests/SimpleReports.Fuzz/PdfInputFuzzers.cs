using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using SimpleReports.Diagnostics;
using SimpleReports.Fonts;
using SimpleReports.PageModel;
using SimpleReports.Pdf;
using SimpleReports.Pdf.Writer;
using SimpleReports.Tests;

namespace SimpleReports.Fuzz
{
    /// <summary>What the fuzzers of the PDF writer share: damage to binary files, and limits of time and memory per file.</summary>
    internal static class BinaryFuzz
    {
        private const double MaxSeconds = 10;

        private static readonly uint[] Edges = { 0, 1, 2, 0x7F, 0x80, 0xFF, 0x7FFF, 0x8000, 0xFFFF, 0x10000, 0x7FFFFFFF, 0x80000000, 0xFFFFFFFE, 0xFFFFFFFF };

        /// <summary>A few changes, each at a place that <paramref name="pick"/> chooses.</summary>
        public static byte[] Damage(ref SplitMix64 rng, byte[] file, Func<int, int> pick)
        {
            var data = (byte[])file.Clone();
            int changes = rng.NextInt(1, 6);
            for (int i = 0; i < changes && data.Length > 8; i++)
            {
                int at = Math.Min(pick(i), data.Length - 1);
                switch (rng.NextInt(12))
                {
                    case 0:
                    case 1:
                    case 2: data[at] ^= (byte)(1 << rng.NextInt(8)); break;
                    case 3:
                    case 4:
                    case 5: data[at] = (byte)rng.NextInt(256); break;
                    case 6: Put(data, at, 2, rng.Pick(Edges)); break;
                    case 7: Put(data, at, 4, rng.Pick(Edges)); break;
                    case 8: Put(data, at, 4, (uint)rng.NextInt(data.Length * 2)); break;
                    case 9: Array.Clear(data, at, Math.Min(rng.NextInt(1, 64), data.Length - at)); break;
                    case 10:
                        int from = rng.NextInt(data.Length), length = Math.Min(rng.NextInt(1, 64), data.Length - Math.Max(at, from));
                        Buffer.BlockCopy(data, from, data, at, length);
                        break;
                    default:
                        if (rng.NextInt(4) == 0) Array.Resize(ref data, at + 1);
                        break;
                }
            }
            return data;
        }

        private static void Put(byte[] data, int at, int bytes, uint value)
        {
            for (int i = 0; i < bytes && at + i < data.Length; i++) data[at + i] = (byte)(value >> 8 * (bytes - 1 - i));
        }

        public static string HashOf(byte[] data) => "sha256:" + Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

        /// <summary>
        /// Runs one file. <paramref name="use"/> returns the size of the PDF, or -1 when the file was refused as it should
        /// be. A result that took too long or too much memory is a failure as well.
        /// </summary>
        public static string? Try(string target, ulong seed, long iteration, string name, byte[] file, long maxBytes, Func<long> use, ref long accepted)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            var watch = Stopwatch.StartNew();
            try
            {
                if (use() >= 0) accepted++;
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                if (watch.Elapsed.TotalSeconds > MaxSeconds) throw new TimeoutException("It took " + watch.Elapsed.TotalSeconds.ToString("F1") + " s.");
                if (bytes > maxBytes) throw new InsufficientMemoryException("It allocated " + (bytes >> 20) + " MB.");
                return null;
            }
            catch (Exception e)
            {
                string path = FuzzSupport.WriteCrashArtifact(target, seed, iteration, name + ", " + file.Length + " bytes; the file is next to this one", e);
                File.WriteAllBytes(Path.ChangeExtension(path, ".bin"), file);
                return target + " fuzzer failed at iteration " + iteration + " (seed=0x" + seed.ToString("X16") + "): " + e.GetType().Name + ": " + e.Message + " Saved to " + path;
            }
        }
    }

    /// <summary>
    /// Damaged PNG, BMP and JPEG files in the own PDF writer (doc/pdf_writer_spec.md PW-F35, PW-F37). Contract: a PDF, or
    /// <see cref="ReportException"/> with SR5013 before the first byte is written; never another exception.
    /// </summary>
    internal static class PdfImageFuzzer
    {
        public static long Run(TimeSpan duration, ulong seed, out string? failure, out long accepted)
        {
            ImageCase[] cases = ImageCases.Supported().Concat(ImageCases.Rejected()).ToArray();
            string file = Path.Combine(Path.GetTempPath(), "sr-fuzz-" + Environment.ProcessId + "-" + seed.ToString("X16") + ".img");
            var rng = new SplitMix64(seed);
            var watch = Stopwatch.StartNew();
            long iterations = 0;
            accepted = 0;
            failure = null;
            try
            {
                while (failure == null && watch.Elapsed < duration)
                {
                    iterations++;
                    ImageCase source = rng.Pick(cases);
                    int length = source.File.Length;
                    // The headers are at the start; half of the changes go there.
                    var places = new int[6];
                    for (int i = 0; i < places.Length; i++) places[i] = rng.NextInt(rng.NextBool() ? Math.Min(64, length) : length);
                    byte[] data = BinaryFuzz.Damage(ref rng, source.File, i => places[i]);
                    if (source.Extension == "png" && rng.NextBool(85)) ImageFiles.RepairChecksums(data);
                    File.WriteAllBytes(file, data);
                    var image = new ImageEntry("i1", file, BinaryFuzz.HashOf(data), ImageCases.Width, ImageCases.Height);
                    var model = new PageModelDocument(PageModelDocument.CurrentVersion, "Fuzz", Array.Empty<FontEntry>(), new[] { image },
                        new[] { new Page(1, 1, 595.28, 841.89, false, new PageItem[] { new ImageItem(50, 50, 100, 80, "i1", "stretch", null, null) }) });
                    // Deflate can turn 1 KB into 1 MB, so the limit is far above the size of the files (up to 2 KB).
                    failure = BinaryFuzz.Try("pdf_image", seed, iterations, source.Name, data, 64L << 20, () => Render(model), ref accepted);
                }
            }
            finally
            {
                File.Delete(file);
            }
            return iterations;
        }

        private static long Render(PageModelDocument model)
        {
            using var output = new MemoryStream();
            try
            {
                PageModelPdfWriter.Render(model, output, new PdfOptions(new DateTime(2026, 12, 23, 10, 0, 0)));
            }
            catch (ReportException e)
            {
                if (output.Length > 0) throw new InvalidOperationException("A part of the PDF was already written.", e);
                if (e.Diagnostics.Any(d => d.Code != DiagnosticCodes.ImageNotUsable)) throw new InvalidOperationException("Another diagnostic than SR5013.", e);
                return -1;
            }
            string end = Encoding.ASCII.GetString(output.GetBuffer(), (int)output.Length - 6, 6);
            if (!end.Contains("%%EOF")) throw new InvalidOperationException("The PDF is not complete.");
            return output.Length;
        }
    }

    /// <summary>
    /// Damaged font files in the font reader and in the own PDF writer (PW-F21, PW-F25). Contract: <see cref="FontProgram.Load"/>
    /// refuses a font with <see cref="InvalidDataException"/>, or text can be written with it and its subset embedded.
    /// The fonts bypass the writer's cache, which would keep every one of them.
    /// </summary>
    internal static class PdfFontFuzzer
    {
        private const string Text = "Total 1.234,56 \u20AC \u00C4\u00D6\u00FC AVAWA \u1EA4\u0416 \uD83D\uDE00\uD800 ff";

        public static long Run(TimeSpan duration, ulong seed, out string? failure, out long accepted)
        {
            string folder = Path.Combine(FuzzSupport.FindRepoRoot(), "fonts");
            byte[][] fonts =
            {
                File.ReadAllBytes(Path.Combine(folder, "LiberationSans-Regular.ttf")),
                File.ReadAllBytes(Path.Combine(folder, "LiberationSerif-BoldItalic.ttf")),
                FontCollections.Build(Path.Combine(folder, "LiberationSans-Regular.ttf"), Path.Combine(folder, "LiberationSerif-Bold.ttf")),
            };
            List<(int Offset, int Length)>[] parts = fonts.Select(Parts).ToArray();
            var rng = new SplitMix64(seed);
            var watch = Stopwatch.StartNew();
            long iterations = 0;
            accepted = 0;
            failure = null;
            while (failure == null && watch.Elapsed < duration)
            {
                iterations++;
                int font = rng.NextInt(fonts.Length);
                // Every table gets the same share, whatever its size, and its first bytes half of that.
                var places = new int[6];
                for (int i = 0; i < places.Length; i++)
                {
                    (int offset, int length) = parts[font][rng.NextInt(parts[font].Count)];
                    places[i] = offset + rng.NextInt(rng.NextBool() ? Math.Min(64, length) : length);
                }
                byte[] data = BinaryFuzz.Damage(ref rng, fonts[font], i => places[i]);
                int index = font == 2 ? rng.NextInt(3) : 0;
                failure = BinaryFuzz.Try("pdf_font", seed, iterations, "font " + font + ", face " + index, data, 256L << 20, () => Write(data, index), ref accepted);
            }
            return iterations;
        }

        private static long Write(byte[] data, int index)
        {
            FontProgram program;
            try
            {
                program = FontProgram.Load(data, index);
            }
            catch (InvalidDataException)
            {
                return -1;
            }
            using var output = new MemoryStream();
            using var hash = new ContentHash();
            var file = new PdfFileWriter(output);
            var font = new PdfFont(program, 0, file.NewObject());
            var content = new PdfBuffer(256);
            font.Show(content, Text);
            for (int c = 0x20; c < 0x600; c += 7) font.Show(content, ((char)c).ToString());
            font.Write(file, hash);
            return output.Length;
        }

        /// <summary>The table directories and the tables of a font file.</summary>
        private static List<(int, int)> Parts(byte[] font)
        {
            var parts = new List<(int, int)> { (0, 12) };
            int faces = TrueTypeFont.U32(font, 0) == 0x74746366 ? (int)TrueTypeFont.U32(font, 8) : 1;
            for (int i = 0; i < faces; i++)
            {
                int face = TrueTypeFont.FaceOffset(font, i);
                parts.Add((face, 12 + 16 * TrueTypeFont.U16(font, face + 4)));
                parts.AddRange(TrueTypeFont.ReadTableDirectory(font, face).Values.Where(t => t.Length > 0));
            }
            return parts;
        }
    }
}
