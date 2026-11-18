// Throw-away prototype for check K1 (implementation_plan.md §2): PDFsharp 6 against Q19 and AD15.
//
// Modes:
//   make-assets <dir>                         (net48 only) writes test.png / test.jpg / test.bmp
//   render <out.pdf> <fontDir> <assetDir>     one document, plus <out.pdf>.expected.txt
//   parallel <outDir> <fontDirA> <fontDirB> <assetDir> <n>
//                                             two "engines" with different font folders, n renders each, in parallel
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

static class Program
{
    static int Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        switch (args[0])
        {
            case "make-assets": MakeAssets(args[1]); return 0;
            case "render":
                Render(new Engine(args[2]), args[1], args[3], "doc");
                return 0;
            case "parallel":
            {
                var a = new Engine(args[2]);
                var b = new Engine(args[3]);
                int n = int.Parse(args[5]);
                Directory.CreateDirectory(args[1]);
                var tasks = new List<Task>();
                for (int i = 0; i < n; i++)
                {
                    int k = i;
                    tasks.Add(Task.Run(() => Render(a, Path.Combine(args[1], $"A{k:D2}.pdf"), args[4], "A")));
                    tasks.Add(Task.Run(() => Render(b, Path.Combine(args[1], $"B{k:D2}.pdf"), args[4], "B")));
                }
                Task.WaitAll(tasks.ToArray());
                return 0;
            }
        }
        return 2;
    }

    // ---------------------------------------------------------------- engine with its own font folder
    sealed class Engine
    {
        readonly string _dir;
        public Engine(string fontDir) { _dir = fontDir; }

        // family + style -> font file in this engine's folder (prototype of IFontSource)
        public string FileFor(string family, bool bold, bool italic)
        {
            if (family == "Arial")
                return @"C:\Windows\Fonts\" + (bold ? (italic ? "arialbi.ttf" : "arialbd.ttf") : (italic ? "ariali.ttf" : "arial.ttf"));
            string style = bold ? (italic ? "BoldItalic" : "Bold") : (italic ? "Italic" : "Regular");
            return Path.Combine(_dir, $"Liberation{family}-{style}.ttf");
        }

        public XFont Font(string family, bool bold, bool italic, double size)
        {
            string key = HashFontResolver.Register(File.ReadAllBytes(FileFor(family, bold, italic)));
            return new XFont(key, size, XFontStyleEx.Regular, new XPdfFontOptions(PdfFontEncoding.Unicode));
        }
    }

    // ---------------------------------------------------------------- AD15: content-addressed static resolver
    sealed class HashFontResolver : IFontResolver
    {
        static readonly ConcurrentDictionary<string, byte[]> Fonts = new ConcurrentDictionary<string, byte[]>();
        static readonly object InstallLock = new object();
        static HashFontResolver _instance;

        public static string Register(byte[] data)
        {
            EnsureInstalled();
            string key;
            using (var sha = SHA256.Create())
                key = "h" + BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").Substring(0, 32).ToLowerInvariant();
            Fonts.TryAdd(key, data);
            return key;
        }

        static void EnsureInstalled()
        {
            if (_instance != null) return;
            lock (InstallLock)
            {
                if (_instance != null) return;
                _instance = new HashFontResolver();
                GlobalFontSettings.FontResolver = _instance;
            }
        }

        public FontResolverInfo ResolveTypeface(string familyName, bool isBold, bool isItalic)
            => Fonts.ContainsKey(familyName) ? new FontResolverInfo(familyName) : null;

        public byte[] GetFont(string faceName) => Fonts[faceName];
    }

    // ---------------------------------------------------------------- the test document
    static void Render(Engine e, string outPath, string assetDir, string tag)
    {
        var expected = new StringBuilder();
        var doc = new PdfDocument();
        // Determinism (G5): fixed dates, IDs derived from content, fixed creator.
        var fixedDate = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        // PdfDate writes the machine's local UTC offset; write the date string ourselves.
        doc.Info.Elements.SetString("/CreationDate", "D:20260101000000Z");
        doc.Info.Elements.SetString("/ModDate", "D:20260101000000Z");
        if (Environment.GetEnvironmentVariable("K1_NOCOMPRESS") == "1")
        {
            doc.Options.NoCompression = true;
            doc.Options.CompressContentStreams = false;
        }
        doc.Info.Creator = "SimpleReports K1";
        doc.Info.Title = "K1 " + tag;
        doc.Internals.FirstDocumentID = "00112233445566778899AABBCCDDEEFF";
        doc.Internals.SecondDocumentID = "00112233445566778899AABBCCDDEEFF";

        var page = doc.AddPage();
        page.Width = XUnit.FromPoint(595.28);
        page.Height = XUnit.FromPoint(841.89);
        using (var g = XGraphics.FromPdfPage(page))
        {
            double y = 50;
            var fonts = new (string fam, bool b, bool i)[]
            {
                ("Sans", false, false), ("Sans", true, false), ("Sans", false, true),
                ("Serif", false, false), ("Arial", false, false), ("Arial", true, false)
            };
            foreach (var f in fonts)
                foreach (var size in new[] { 7.0, 9.0, 11.0, 14.0 })
                {
                    var font = e.Font(f.fam, f.b, f.i, size);
                    string text = $"{f.fam}{(f.b ? " Bold" : "")}{(f.i ? " Italic" : "")} {size}pt: Rechnung Nr. 4711 – Summe 1.234,56 € ÄÖÜäöüß";
                    double x = 40.25 + size; // arbitrary non-integer x
                    g.DrawString(text, font, XBrushes.Black, x, y, XStringFormats.BaseLineLeft);
                    expected.AppendLine(string.Join("\t", text, x.ToString("R"), y.ToString("R"), size.ToString("R"),
                        Path.GetFileName(e.FileFor(f.fam, f.b, f.i))));
                    y += size + 6.5;
                }

            // right-aligned amount: x computed from PDFsharp's measurement (Core will do this with its own reader)
            var fr = e.Font("Sans", false, false, 9);
            string amount = "12.345,67";
            double w = g.MeasureString(amount, fr).Width;
            double rx = 555.28 - w;
            g.DrawString(amount, fr, XBrushes.Black, rx, y, XStringFormats.BaseLineLeft);
            expected.AppendLine(string.Join("\t", amount, rx.ToString("R"), y.ToString("R"), "9", "LiberationSans-Regular.ttf"));
            y += 20;

            // lines (solid, dash, dot), boxes (stroke, fill, radius)
            var solid = new XPen(XColors.Black, 0.5);
            var dash = new XPen(XColors.Black, 1) { DashStyle = XDashStyle.Dash };
            var dot = new XPen(XColor.FromArgb(255, 0x33, 0x66, 0x99), 1) { DashStyle = XDashStyle.Dot };
            g.DrawLine(solid, 40, y, 555, y); y += 6;
            g.DrawLine(dash, 40, y, 555, y); y += 6;
            g.DrawLine(dot, 40, y, 555, y); y += 10;
            g.DrawRectangle(solid, 40, y, 150, 40);
            g.DrawRectangle(new XSolidBrush(XColor.FromArgb(255, 0xEE, 0xEE, 0xEE)), 210, y, 150, 40);
            g.DrawRoundedRectangle(solid, new XSolidBrush(XColor.FromArgb(255, 0xDD, 0xEE, 0xFF)), 380, y, 150, 40, 12, 12);
            y += 55;

            // images
            double ix = 40;
            foreach (var name in new[] { "test.png", "test.jpg", "test.bmp" })
            {
                using (var img = XImage.FromFile(Path.Combine(assetDir, name)))
                    g.DrawImage(img, ix, y, 120, 60);
                ix += 140;
            }
        }

        byte[] bytes;
        using (var ms = new MemoryStream())
        {
            doc.Save(ms, false);
            bytes = ms.ToArray();
        }
        if (Environment.GetEnvironmentVariable("K1_RAW") != "1")
            bytes = Deterministic.Fix(bytes);
        File.WriteAllBytes(outPath, bytes);
        File.WriteAllText(outPath + ".expected.txt", expected.ToString(), new UTF8Encoding(false));
    }

    // ---------------------------------------------------------------- G5: same-length patches after Save
    // PDFsharp writes random font subset tags, random XMP UUIDs and a runtime-specific trailer comment.
    // All three sit in uncompressed parts of the file; replacing them with values of the same length
    // keeps every byte offset (xref) valid.
    static class Deterministic
    {
        static readonly Encoding Latin1 = Encoding.GetEncoding(28591);

        public static byte[] Fix(byte[] pdf)
        {
            string s = Latin1.GetString(pdf);

            // 1. subset tags: map each random tag to SRAAAA, SRAAAB, ... in order of first appearance
            var map = new Dictionary<string, string>();
            s = System.Text.RegularExpressions.Regex.Replace(s, @"(?<=/)[A-Z]{6}(?=\+)", m =>
            {
                if (!map.TryGetValue(m.Value, out var t))
                {
                    int n = map.Count;
                    t = "SR" + (char)('A' + n / 17576 % 26) + (char)('A' + n / 676 % 26) + (char)('A' + n / 26 % 26) + (char)('A' + n % 26);
                    map[m.Value] = t;
                }
                return t;
            });

            // 2. trailer comment "% Created with PDFsharp ... under .NET x.y"
            s = System.Text.RegularExpressions.Regex.Replace(s, @"% Created with PDFsharp[^\r\n]*", m => "% SimpleReports".PadRight(m.Length));

            // 3. XMP UUIDs: derived from a hash of the document with the UUIDs blanked
            var rx = new System.Text.RegularExpressions.Regex(@"uuid:[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}");
            string blank = rx.Replace(s, "uuid:00000000-0000-0000-0000-000000000000");
            byte[] h;
            using (var sha = SHA256.Create()) h = sha.ComputeHash(Latin1.GetBytes(blank));
            int k = 0;
            s = rx.Replace(s, m =>
            {
                var g = new byte[16];
                Array.Copy(h, (k++ % 2) * 16, g, 0, 16);
                string hex = BitConverter.ToString(g).Replace("-", "").ToLowerInvariant();
                return "uuid:" + hex.Substring(0, 8) + "-" + hex.Substring(8, 4) + "-" + hex.Substring(12, 4) + "-" + hex.Substring(16, 4) + "-" + hex.Substring(20, 12);
            });

            byte[] result = Latin1.GetBytes(s);
            if (result.Length != pdf.Length) throw new InvalidOperationException("length changed");
            return result;
        }
    }

    // ---------------------------------------------------------------- assets (net48: System.Drawing)
    static void MakeAssets(string dir)
    {
#if NETFRAMEWORK
        Directory.CreateDirectory(dir);
        using (var bmp = new System.Drawing.Bitmap(240, 120))
        {
            using (var gr = System.Drawing.Graphics.FromImage(bmp))
            {
                gr.Clear(System.Drawing.Color.White);
                gr.FillEllipse(System.Drawing.Brushes.SteelBlue, 10, 10, 100, 100);
                gr.FillRectangle(System.Drawing.Brushes.OrangeRed, 130, 20, 100, 80);
            }
            bmp.Save(Path.Combine(dir, "test.png"), System.Drawing.Imaging.ImageFormat.Png);
            bmp.Save(Path.Combine(dir, "test.jpg"), System.Drawing.Imaging.ImageFormat.Jpeg);
            bmp.Save(Path.Combine(dir, "test.bmp"), System.Drawing.Imaging.ImageFormat.Bmp);
        }
#else
        throw new PlatformNotSupportedException("make-assets runs on net48");
#endif
    }
}
