using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SimpleReports.PageModel;
using SimpleReports.Pdf;

namespace SimpleReports.Benchmarks
{
    internal static class Program
    {
        private static string Folder = "";

        private static int Main(string[] args)
        {
            if (args[0] == "--pdf") return PdfComparison.Run(args.Skip(1).ToArray());
            string folder = Path.GetFullPath(args[0]);
            Directory.CreateDirectory(folder);
            if (args.Length > 1) return Compare(folder, args[1]);
            Folder = folder;
            using (var scenarios = new PdfScenarios())
            {
                var documents = new List<(string Name, PageModelDocument Model)>();
                foreach (string id in new[] { "PW-S04", "PW-S05", "PW-S10", "PW-S12" })
                    documents.Add((id, scenarios.All().Single(s => s.Id == id).Documents()[0]));
                PageModelDocument s04 = documents[0].Model, s10 = documents[2].Model;
                documents.Add(("glyphs", Glyphs(s04.Fonts, s10, false)));
                documents.Add(("missing", Glyphs(s04.Fonts, s10, true)));
                foreach (var (name, model) in documents)
                    foreach (bool a3 in new[] { false, true })
                    {
                        var options = new PdfOptions(SyntheticReports.FixedNow) { Conformance = a3 ? PdfConformance.PdfA3b : PdfConformance.Standard };
                        byte[] sharp = Save(name + (a3 ? "-a3" : "") + "-pdfsharp.pdf", model, options, PdfSharpBaseline.PdfRenderer.Render);
                        byte[] trial = Save(name + (a3 ? "-a3" : "") + "-trial.pdf", model, options, PdfRenderer.Render);
                        if (!a3) Check(name, sharp, trial);
                    }
            }
            return 0;

            byte[] Save(string name, PageModelDocument model, PdfOptions options, PdfRender render)
            {
                using (var stream = new MemoryStream())
                {
                    render(model, stream, options);
                    File.WriteAllBytes(Path.Combine(folder, name), stream.ToArray());
                    return stream.ToArray();
                }
            }
        }

        /// <summary>"folder PW-S02": the product's new writer (WP31.3 and later) against PDFsharp, page by page.</summary>
        private static int Compare(string folder, string id)
        {
            Folder = folder;
            using (var scenarios = new PdfScenarios())
            {
                PageModelDocument model = scenarios.All().Single(s => s.Id == id).Documents()[0];
                var sharp = new MemoryStream();
                var writer = new MemoryStream();
                PdfSharpBaseline.PdfRenderer.Render(model, sharp, new PdfOptions(SyntheticReports.FixedNow));
                Pdf.Writer.PageModelPdfWriter.Render(model, writer, new PdfOptions(SyntheticReports.FixedNow));
                Check(id, sharp.ToArray(), writer.ToArray());
            }
            return 0;
        }

        /// <summary>Composite glyphs, brackets and backslash, glyph numbers with special bytes, kerning, every font; the transparent image over text.</summary>
        private static PageModelDocument Glyphs(IReadOnlyList<FontEntry> fonts, PageModelDocument image, bool missing)
        {
            string[] lines = missing
                ? new[] { "Not in the font: \u4E2D\u6587 \uD83D\uDE00 end" }
                : new[]
                {
                    "\u00C4\u00D6\u00DC \u00E4\u00F6\u00FC \u00DF \u20AC \u00E9\u00E8\u00EA\u00F1\u00E7 \u01FA\u1EA4\u1EC6 fi \u00BD (a) [b] \\c",
                    new string(Enumerable.Range(0x21, 94).Select(c => (char)c).ToArray()),
                    "AVATAR Tel. Wort. Yoga LT P. 11 V\u00E4ter To",
                };
            var items = new List<PageItem>();
            double y = 40;
            foreach (FontEntry f in fonts)
                foreach (string line in lines) items.Add(new TextItem(30, y += 16, f.Id, 9, "#103070", line, 500, false, null, null));
            items.Add(new ImageItem(100, 100, 400, 240, image.Images[0].Id, "contain", null, null));
            return new PageModelDocument("Trial", fonts, image.Images, new[] { new Page(1, 1, 595.28, 841.89, false, items) });
        }

#if NET48
        private static void Check(string name, byte[] sharp, byte[] trial) { }
#else
        /// <summary>PDFium: pixels of both files at 150 dpi. PdfPig: the same letters at the same places.</summary>
        private static void Check(string name, byte[] sharp, byte[] trial)
        {
            using var pa = UglyToad.PdfPig.PdfDocument.Open(sharp);
            using var pb = UglyToad.PdfPig.PdfDocument.Open(trial);
            for (int page = 0; page < pa.NumberOfPages; page++)
            {
                var la = pa.GetPage(page + 1).Letters;
                var lb = pb.GetPage(page + 1).Letters;
                int text = la.Zip(lb, (x, z) => x.Value == z.Value ? 0 : 1).Sum();
                double far = la.Zip(lb, (x, z) => Math.Max(Math.Abs(x.StartBaseLine.X - z.StartBaseLine.X), Math.Abs(x.StartBaseLine.Y - z.StartBaseLine.Y))).DefaultIfEmpty().Max();
                using var a = PDFtoImage.Conversion.ToImage(sharp, page: page, options: new PDFtoImage.RenderOptions(Dpi: 150));
                using var b = PDFtoImage.Conversion.ToImage(trial, page: page, options: new PDFtoImage.RenderOptions(Dpi: 150));
                byte[] ba = a.Bytes, bb = b.Bytes;
                foreach (var (bitmap, kind) in new[] { (a, "pdfsharp"), (b, "trial") })
                    using (var png = File.Create(Path.Combine(Folder, name + "-p" + (page + 1) + "-" + kind + ".png"))) bitmap.Encode(png, SkiaSharp.SKEncodedImageFormat.Png, 90);
                int bad = 0;
                for (int i = 0; i < Math.Min(la.Count, lb.Count) && bad < 6; i++)
                    if (la[i].Value != lb[i].Value || Math.Abs(la[i].StartBaseLine.X - lb[i].StartBaseLine.X) > 0.1) { bad++; Console.WriteLine($"   {i}: U+{(int)la[i].Value[0]:X4} at {la[i].StartBaseLine.X:F2} / U+{(int)lb[i].Value[0]:X4} at {lb[i].StartBaseLine.X:F2}"); }
                int differ = 0, strong = 0, ink = 0;
                for (int i = 0; i < ba.Length; i += 4)
                {
                    int d = Math.Max(Math.Abs(ba[i] - bb[i]), Math.Max(Math.Abs(ba[i + 1] - bb[i + 1]), Math.Abs(ba[i + 2] - bb[i + 2])));
                    if (ba[i] + ba[i + 1] + ba[i + 2] < 765) ink++;
                    if (d > 0) differ++;
                    if (d > 64) strong++;
                }
                Console.WriteLine($"{name} p{page + 1}: letters {la.Count}/{lb.Count}, other text {text}, farthest {far:F3} pt; pixels: ink {ink}, differ {differ}, by more than 64: {strong}");
            }
        }
#endif
    }
}

namespace SimpleReports.Benchmarks.Pdf.Writer
{
    /// <summary>Calls the product's internal class of this name, which the linked harness uses directly.</summary>
    internal static class PageModelPdfWriter
    {
        public static void Render(PageModelDocument model, Stream output, PdfOptions options) =>
            typeof(PdfOptions).Assembly.GetType("SimpleReports.Pdf.Writer.PageModelPdfWriter", true)!.GetMethod("Render")!.Invoke(null, new object[] { model, output, options });
    }
}
