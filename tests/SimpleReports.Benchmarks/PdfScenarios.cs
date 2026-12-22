using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SimpleReports.Fonts;
using SimpleReports.PageModel;
using SimpleReports.Pdf;
using SimpleReports.Processing;
using SimpleReports.Tests;

namespace SimpleReports.Benchmarks
{
    internal delegate void PdfRender(PageModelDocument model, Stream output, PdfOptions options);

    /// <summary>One performance scenario of doc/pdf_writer_spec.md §5.1: the documents to render, and on how many threads.</summary>
    internal sealed class PdfScenario
    {
        private readonly Func<PageModelDocument[]> _documents;
        private readonly Func<PdfOptions> _options;

        public PdfScenario(string id, string title, Func<PageModelDocument[]> documents, Func<PdfOptions> options, int threads = 1)
        {
            Id = id;
            Title = title;
            _documents = documents;
            _options = options;
            Threads = threads;
        }

        public string Id { get; }
        public string Title { get; }
        public int Threads { get; }

        public PageModelDocument[] Documents() => _documents();
        public PdfOptions Options() => _options();

        /// <summary>Renders every document once, each into a memory stream of its own; returns the PDF bytes written.</summary>
        public long Run(PageModelDocument[] documents, PdfOptions options, PdfRender render)
        {
            if (Threads == 1)
            {
                long bytes = 0;
                foreach (PageModelDocument document in documents) bytes += RenderOne(document, options, render);
                return bytes;
            }
            long total = 0;
            Parallel.ForEach(documents, new ParallelOptions { MaxDegreeOfParallelism = Threads },
                document => Interlocked.Add(ref total, RenderOne(document, options, render)));
            return total;
        }

        private static long RenderOne(PageModelDocument document, PdfOptions options, PdfRender render)
        {
            using (var stream = new MemoryStream())
            {
                render(document, stream, options);
                return stream.Length;
            }
        }
    }

    /// <summary>PW-S01…19: synthetic Page Models with the Liberation fonts and generated images.</summary>
    internal sealed class PdfScenarios : IDisposable
    {
        private const double PageWidth = 595.28, PageHeight = 841.89;
        private static readonly string[] FontNames =
        {
            "LiberationSans-Regular", "LiberationSans-Bold", "LiberationSans-Italic", "LiberationSans-BoldItalic",
            "LiberationSerif-Regular", "LiberationSerif-Bold", "LiberationSerif-Italic", "LiberationSerif-BoldItalic",
        };

        private readonly string _folder = Path.Combine(Path.GetTempPath(), "sr-pdf-" + System.Diagnostics.Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture));

        /// <summary>For the scenarios' files; deleted at the end.</summary>
        public string Folder => _folder;
        private readonly Dictionary<string, FontMetrics> _metrics = new Dictionary<string, FontMetrics>();
        private readonly Dictionary<string, string> _hashes = new Dictionary<string, string>();

        public PdfScenarios()
        {
            Directory.CreateDirectory(_folder);
        }

        public void Dispose()
        {
            try { Directory.Delete(_folder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        public IReadOnlyList<PdfScenario> All()
        {
            PageModelDocument[] One(PageModelDocument document) => new[] { document };
            return new[]
            {
                new PdfScenario("PW-S01", "Invoice, 1 page", () => One(Invoices(1, 0)), Standard),
                new PdfScenario("PW-S02", "List, about 40 pages", () => One(Ledger(1_900)), Standard),
                new PdfScenario("PW-S03", "Ledger, 1,031 pages", () => One(Ledger(49_500)), Standard),
                new PdfScenario("PW-S04", "8 font files, 4 pages", () => One(ManyFonts()), Standard),
                new PdfScenario("PW-S05", "Very many characters", () => One(ManyCharacters()), Standard),
                new PdfScenario("PW-S06", "Lines and boxes, 100 pages", () => One(Graphics()), Standard),
                new PdfScenario("PW-S07", "Kerned, clipped text, 100 pages", () => One(KernedText()), Standard),
                new PdfScenario("PW-S08", "200 invoices in one PDF", () => One(Invoices(200, 0)), Standard),
                new PdfScenario("PW-S09", "PNG photo, 3 MP", () => One(Images("photo.png")), Standard),
                new PdfScenario("PW-S10", "Transparent PNG, 0.6 MP", () => One(Images("alpha.png")), Standard),
                new PdfScenario("PW-S11", "JPEG photo, 3 MP", () => One(Images("photo.jpg")), Standard),
                new PdfScenario("PW-S12", "BMP, 3 MP", () => One(Images("photo.bmp")), Standard),
                new PdfScenario("PW-S13", "E-invoice (PDF/A-3b)", () => One(Invoices(1, 0)), EInvoice),
                new PdfScenario("PW-S14", "PDF/A-3b, 10 MB attachment", () => One(Invoices(1, 0)), LargeAttachment),
                new PdfScenario("PW-S15a", "400 invoices, 1 thread", () => Enumerable.Range(0, 400).Select(i => Invoices(1, i)).ToArray(), Standard),
                new PdfScenario("PW-S15b", "400 invoices, 8 threads", () => Enumerable.Range(0, 400).Select(i => Invoices(1, i)).ToArray(), Standard, 8),
                new PdfScenario("PW-S17", "Invoice, font collection", () => One(Invoices(1, 0, collection: true)), Standard),
                new PdfScenario("PW-S18", "Palette, grey, interlaced PNG", () => One(Images("palette.png", "grey.png", "interlaced.png")), Standard),
                new PdfScenario("PW-S19", "Ledger as PDF/A-3b", () => One(Ledger(49_500)), EInvoice),
            };
        }

        // ------------------------------------------------------------------ options

        private static PdfOptions Standard() => new PdfOptions(SyntheticReports.FixedNow);

        private static PdfOptions EInvoice()
        {
            var xml = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<rsm:CrossIndustryInvoice xmlns:rsm=\"urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100\" xmlns:ram=\"urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100\"><rsm:ExchangedDocumentContext><ram:GuidelineSpecifiedDocumentContextParameter><ram:ID>urn:cen.eu:en16931:2017</ram:ID></ram:GuidelineSpecifiedDocumentContextParameter></rsm:ExchangedDocumentContext>\n");
            for (int i = 0; i < 200; i++) xml.Append("<ram:Note>Line ").Append(i.ToString(CultureInfo.InvariantCulture)).Append(" of a synthetic invoice, amount ").Append((i * 37).ToString(CultureInfo.InvariantCulture)).Append("</ram:Note>\n");
            xml.Append("</rsm:CrossIndustryInvoice>");
            return PdfOptions.ForFacturX(SyntheticReports.FixedNow, Encoding.UTF8.GetBytes(xml.ToString()));
        }

        private static PdfOptions LargeAttachment()
        {
            var content = new byte[10_000_000];
            uint state = 4711;
            for (int i = 0; i < content.Length; i++) content[i] = (byte)ImageFiles.Next(ref state);
            return new PdfOptions(SyntheticReports.FixedNow)
            {
                Conformance = PdfConformance.PdfA3b,
                Attachments = new[] { new PdfAttachment("data.bin", content, "application/octet-stream", PdfAttachmentRelationship.Data, "Synthetic data") },
            };
        }

        // ------------------------------------------------------------------ documents

        private static PageModelDocument Ledger(int rows)
        {
            var definition = SyntheticReports.LoadXml(SyntheticReports.PerfLedgerXml, "PerfLedger.report.xml");
            var processor = new ReportProcessor(new ProcessorOptions(new[] { SyntheticReports.FontsFolder }));
            var request = new RenderRequest(SyntheticReports.DeCulture, SyntheticReports.FixedNow);
            RenderResult result = processor.Render(definition, request, new SyntheticReports.LedgerDataProvider(rows, rowsPerGroup: 100), CancellationToken.None);
            return result.PageModel ?? throw new InvalidOperationException("Ledger layout failed: " + string.Join("; ", result.Diagnostics));
        }

        private PageModelDocument Invoices(int pages, int first, bool collection = false)
        {
            FontEntry[] fonts = collection ? Collection() : Fonts(2);
            var logo = new[] { Image("logo.png") };
            return Document(fonts, logo, pages, page =>
            {
                int n = first + page;
                var items = new List<PageItem> { new ImageItem(400, 30, 120, 50, "logo.png", "contain", null, null) };
                for (int i = 0; i < 12; i++) items.Add(Text(fonts, i % 2, 50, 60 + i * 12, 9, "Kundennummer " + Number(n * 31 + i) + " Musterstra\u00DFe " + Number(i)));
                for (int r = 0; r < 25; r++)
                {
                    double y = 250 + r * 16;
                    items.Add(Text(fonts, 0, 50, y, 9, Number(r + 1)));
                    items.Add(Text(fonts, 0, 80, y, 9, "Artikel " + Number(r * 7 + n) + " Vollkornbrot gebacken", clip: new Rect(80, y - 10, 200, 14)));
                    items.Add(Text(fonts, 0, 300, y, 9, Number(r * 3 % 17)));
                    items.Add(Text(fonts, 0, 360, y, 9, Amount(r * 1.35m + n)));
                    items.Add(Text(fonts, 0, 440, y, 9, Amount(r * 11.35m + n) + " \u20AC"));
                    items.Add(new LineItem(50, y + 3, 545, y + 3, 0.4, "#808080", "solid", null));
                }
                items.Add(new RectItem(340, 680, 205, 40, "#000000", 0.8, "solid", "#EEEEEE", 3, null));
                items.Add(Text(fonts, 1, 350, 700, 11, "Gesamtbetrag 1.234,56 \u20AC", underline: true));
                return items;
            });
        }

        private PageModelDocument ManyFonts()
        {
            FontEntry[] fonts = Fonts(8);
            return Document(fonts, new ImageEntry[0], 4, page => Enumerable.Range(0, 400)
                .Select(i => (PageItem)Text(fonts, i % 8, 40 + i % 4 * 130, 40 + i / 4 * 7.5, 7, "Font sample AVATAR " + Number(i + page))).ToList());
        }

        private PageModelDocument ManyCharacters()
        {
            var all = new StringBuilder();
            for (int c = 0x21; c < 0x2600; c++)
                if (c < 0x7F || c > 0xA0) all.Append((char)c);
            string text = all.ToString();
            FontEntry[] fonts = Fonts(5);
            fonts = new[] { fonts[0], fonts[4] };
            // 80 characters a line, 100 lines a page, all of them once in each font.
            int lines = (text.Length + 79) / 80;
            return Document(fonts, new ImageEntry[0], 2, page => Enumerable.Range(0, lines)
                .Select(i => (PageItem)Text(fonts, page, 40, 40 + i * 6.4, 5, text.Substring(i * 80, Math.Min(80, text.Length - i * 80)))).ToList());
        }

        private PageModelDocument Graphics() => Document(Fonts(1), new ImageEntry[0], 100, page => Enumerable.Range(0, 600).Select(i =>
        {
            double y = 40 + i * 1.25;
            if (i % 3 == 0) return (PageItem)new LineItem(40 + i % 500, y, 555, y, 0.5, "#0000FF", i % 2 == 0 ? "dash" : "dot", null);
            if (i % 3 == 1) return new RectItem(40 + i % 400, y, 80, 12, "#FF0000", 0.5, "solid", "#FFEE00", 0, null);
            return new RectItem(40 + i % 400, y, 80, 12, "#00AA00", 0.5, "solid", null, 3, null);
        }).ToList());

        private PageModelDocument KernedText()
        {
            FontEntry[] fonts = Fonts(2);
            return Document(fonts, new ImageEntry[0], 100, page => Enumerable.Range(0, 300).Select(i =>
            {
                double x = 40 + i % 3 * 170, y = 40 + i / 3 * 7.5;
                return (PageItem)Text(fonts, i % 2, x, y, 8, "AVATAR Tel. Wort. Yoga " + Number(page + i), underline: i % 3 == 0, clip: new Rect(x, y - 10, 150, 12));
            }).ToList());
        }

        private PageModelDocument Images(params string[] names) => Document(Fonts(1), names.Select(Image).ToArray(), names.Length, page => new List<PageItem>
        {
            new ImageItem(40, 40, 400, 300, names[page], "contain", null, null),
            Text(Fonts(1), 0, 40, 400, 9, "Image " + Number(page + 1)),
        });

        private static PageModelDocument Document(FontEntry[] fonts, ImageEntry[] images, int pages, Func<int, List<PageItem>> items) =>
            new PageModelDocument("PdfScenario", fonts, images, Enumerable.Range(0, pages)
                .Select(p => new Page(p + 1, p + 1, PageWidth, PageHeight, false, items(p))).ToArray());

        private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
        private static string Amount(decimal value) => value.ToString("N2", SyntheticReports.DeCulture);

        private TextItem Text(FontEntry[] fonts, int font, double x, double baseline, double size, string text, bool underline = false, Rect? clip = null)
        {
            FontEntry entry = fonts[font];
            string key = entry.Path + "|" + Number(entry.Index);
            if (!_metrics.TryGetValue(key, out FontMetrics? metrics)) _metrics.Add(key, metrics = FontMetrics.Load(entry.Path, entry.Index));
            return new TextItem(x, baseline, entry.Id, size, "#000000", text, metrics!.Advances(text, size).Sum(), underline, clip, null);
        }

        // ------------------------------------------------------------------ files

        private FontEntry[] Fonts(int count) => Enumerable.Range(0, count).Select(i =>
        {
            string path = Path.Combine(SyntheticReports.FontsFolder, FontNames[i] + ".ttf");
            return new FontEntry("f" + Number(i + 1), i < 4 ? "Liberation Sans" : "Liberation Serif", i % 2 == 1, i % 4 > 1, path, Hash(path));
        }).ToArray();

        private FontEntry[] Collection()
        {
            string path = Path.Combine(_folder, "Liberation.ttc");
            if (!File.Exists(path)) File.WriteAllBytes(path, FontCollections.Build(FontNames.Take(4).Select(n => Path.Combine(SyntheticReports.FontsFolder, n + ".ttf")).ToArray()));
            return Enumerable.Range(0, 2).Select(i => new FontEntry("f" + Number(i + 1), "Liberation Sans", i == 1, false, path, i, Hash(path))).ToArray();
        }

        private ImageEntry Image(string name)
        {
            const int W = 2000, H = 1500;
            int width = name == "alpha.png" ? 1000 : W, height = name == "alpha.png" ? 600 : H;
            string path = Path.Combine(_folder, name);
            if (name == "logo.png")
            {
                path = Path.Combine(SyntheticReports.FindRepoRoot(), "samples", "features", "images", "logo.png");
                byte[] head = File.ReadAllBytes(path);
                width = head[18] << 8 | head[19];
                height = head[22] << 8 | head[23];
            }
            else if (!File.Exists(path))
            {
                byte[] rgb = ImageFiles.Photo(width, height, 4711);
                File.WriteAllBytes(path, Encode(name, width, height, rgb));
            }
            return new ImageEntry(name, path, Hash(path), width, height);
        }

        private static byte[] Encode(string name, int w, int h, byte[] rgb)
        {
            byte[] Sample(int channels, Action<int, byte[]> pixel)
            {
                var rows = new byte[w * h * channels];
                for (int i = 0; i < w * h; i++) pixel(i, rows);
                return rows;
            }
            switch (name)
            {
                case "photo.png": return ImageFiles.Png(w, h, 8, 2, rgb);
                case "interlaced.png": return ImageFiles.Png(w, h, 8, 2, rgb, interlaced: true);
                case "photo.bmp": return ImageFiles.Bmp24(w, h, rgb);
                case "photo.jpg": return ImageFiles.Jpeg(w, h, rgb);
                case "grey.png": return ImageFiles.Png(w, h, 8, 0, Sample(1, (i, o) => o[i] = rgb[i * 3 + 1]));
                case "alpha.png":
                    return ImageFiles.Png(w, h, 8, 6, Sample(4, (i, o) =>
                    {
                        Buffer.BlockCopy(rgb, i * 3, o, i * 4, 3);
                        int x = i % w - w / 2, y = i / w - h / 2;
                        o[i * 4 + 3] = (byte)Math.Max(0, Math.Min(255, 400 - (x * x + y * y) / 300));   // a disc with a soft edge
                    }));
                case "palette.png":
                    var palette = new byte[768];
                    for (int i = 0; i < 256; i++) { palette[i * 3] = (byte)(i & 0xE0); palette[i * 3 + 1] = (byte)(i << 3 & 0xE0); palette[i * 3 + 2] = (byte)(i << 6); }
                    return ImageFiles.Png(w, h, 8, 3, Sample(1, (i, o) => o[i] = (byte)(rgb[i * 3] & 0xE0 | rgb[i * 3 + 1] >> 5 << 2 | rgb[i * 3 + 2] >> 6)), palette);
                default: throw new ArgumentException("Unknown image: " + name);
            }
        }

        private string Hash(string path)
        {
            if (_hashes.TryGetValue(path, out string? hash)) return hash!;
            using (SHA256 sha = SHA256.Create())
                hash = "sha256:" + BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
            _hashes.Add(path, hash);
            return hash;
        }
    }
}
