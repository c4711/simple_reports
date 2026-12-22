// WP31.2, throw-away: a minimal PDF writer for text and images. Not product code: errors are plain exceptions.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using SimpleReports.PageModel;
using SimpleReports.Pdf;

namespace SimpleReports.Benchmarks
{
    /// <summary>Stand-in for the class of the benchmark project.</summary>
    internal static class Workloads
    {
        public static string RuntimeTag => (IntPtr.Size == 4 ? "x86 " : "x64 ") + Environment.Version;
    }

    /// <summary>In this namespace the name hides the product's class, so "--candidate product" of PdfComparison runs the trial.</summary>
    internal static class PdfRenderer
    {
        public static void Render(PageModelDocument model, Stream output, PdfOptions options) => new Writer(output, options).Render(model);
    }

    internal static class Settings
    {
        private static int Get(string name, int value) =>
            int.TryParse(Environment.GetEnvironmentVariable("TRIAL_" + name), out int v) ? v : value;
        public static readonly bool Up = Get("UP", 1) == 1;              // PNG "Up" predictor for converted images
        public static readonly int Level = Get("LEVEL", 2);              // zlib level of fonts and images on net10.0
        public static readonly bool HashPixels = Get("HASHPIXELS", 1) == 1;
        public static readonly bool FastSha = Get("FASTSHA", 1) == 1;    // net48: Windows' SHA-256 in place of the managed one
    }

    internal sealed class Bytes
    {
        public byte[] Data = new byte[65536];
        public int Length;
        private static readonly int[] Pow = { 1, 10, 100, 1000 };

        public void Need(int n)
        {
            if (Length + n > Data.Length) Array.Resize(ref Data, Math.Max(Data.Length * 2, Length + n));
        }
        public void Byte(byte b) { Need(1); Data[Length++] = b; }
        public Bytes S(string ascii)
        {
            Need(ascii.Length);
            for (int i = 0; i < ascii.Length; i++) Data[Length++] = (byte)ascii[i];
            return this;
        }
        public Bytes I(long value)
        {
            Need(20);
            if (value < 0) { Data[Length++] = (byte)'-'; value = -value; }
            int start = Length;
            do { Data[Length++] = (byte)('0' + value % 10); value /= 10; } while (value != 0);
            Array.Reverse(Data, start, Length - start);
            return this;
        }
        /// <summary>At most three decimals, no trailing zeros.</summary>
        public Bytes N(double value)
        {
            Need(24);
            long v = (long)Math.Round(value * 1000, MidpointRounding.AwayFromZero);
            if (v < 0) { Data[Length++] = (byte)'-'; v = -v; }
            I(v / 1000);
            int f = (int)(v % 1000);
            if (f == 0) return this;
            Data[Length++] = (byte)'.';
            for (int d = 2; f != 0; d--) { Data[Length++] = (byte)('0' + f / Pow[d]); f %= Pow[d]; }
            return this;
        }
        public void Hex4(int v)
        {
            Need(4);
            for (int s = 12; s >= 0; s -= 4) { int d = v >> s & 15; Data[Length++] = (byte)(d < 10 ? '0' + d : 'A' - 10 + d); }
        }
        /// <summary>One byte inside a literal string.</summary>
        public void Lit(int b)
        {
            if (b == '(' || b == ')' || b == '\\') { Data[Length++] = (byte)'\\'; Data[Length++] = (byte)b; }
            else if (b == 13) { Data[Length++] = (byte)'\\'; Data[Length++] = (byte)'r'; }
            else Data[Length++] = (byte)b;
        }
    }

    /// <summary>A parsed font: read-only, one per file and face in the process (PW-F25).</summary>
    internal sealed class Font
    {
        private static readonly ConcurrentDictionary<string, Font> Cache = new ConcurrentDictionary<string, Font>(StringComparer.Ordinal);
        public static Font Get(FontEntry e) => Cache.GetOrAdd(e.Hash + "|" + e.Index.ToString(CultureInfo.InvariantCulture), _ => new Font(e.Path, e.Index));

        private readonly byte[] _d;
        private readonly Dictionary<string, (int O, int L)> _t = new Dictionary<string, (int, int)>();
        public readonly ushort[] Glyph = new ushort[65536];
        private readonly Dictionary<int, int> _high = new Dictionary<int, int>();
        public readonly Dictionary<uint, short> Kern = new Dictionary<uint, short>();
        public readonly int Units, Glyphs, HMetrics;
        public readonly string Name;
        private readonly bool _longLoca;

        private int U16(int p) => _d[p] << 8 | _d[p + 1];
        private int S16(int p) => (short)U16(p);
        private int U32(int p) => _d[p] << 24 | _d[p + 1] << 16 | _d[p + 2] << 8 | _d[p + 3];

        private Font(string path, int index)
        {
            _d = File.ReadAllBytes(path);
            int face = U32(0) == 0x74746366 ? U32(12 + 4 * index) : 0;
            for (int i = 0, n = U16(face + 4); i < n; i++)
            {
                int e = face + 12 + 16 * i;
                _t[Encoding.ASCII.GetString(_d, e, 4)] = (U32(e + 8), U32(e + 12));
            }
            Units = U16(_t["head"].O + 18);
            _longLoca = U16(_t["head"].O + 50) == 1;
            Glyphs = U16(_t["maxp"].O + 4);
            HMetrics = U16(_t["hhea"].O + 34);
            Name = ReadName(6);
            ReadCmap(_t["cmap"].O);
            if (_t.TryGetValue("kern", out var k)) ReadKern(k.O);
        }

        private string ReadName(int id)
        {
            int n = _t["name"].O;
            for (int i = 0, c = U16(n + 2); i < c; i++)
            {
                int r = n + 6 + 12 * i;
                if (U16(r) == 3 && U16(r + 6) == id) return Encoding.BigEndianUnicode.GetString(_d, n + U16(n + 4) + U16(r + 10), U16(r + 8)).Replace(" ", "");
            }
            return "Font";
        }

        private void ReadCmap(int cmap)
        {
            for (int i = 0, n = U16(cmap + 2); i < n; i++)
            {
                if (U16(cmap + 4 + 8 * i) != 3) continue;
                int s = cmap + U32(cmap + 8 + 8 * i), format = U16(s);
                if (format == 12)
                {
                    for (int g = 0, c = U32(s + 12); g < c; g++)
                    {
                        int p = s + 16 + 12 * g, start = U32(p), end = U32(p + 4), glyph = U32(p + 8);
                        for (int ch = Math.Max(start, 0x10000); ch <= end; ch++) _high[ch] = glyph + ch - start;
                    }
                }
                else if (format == 4)
                {
                    int x2 = U16(s + 6), ends = s + 14, starts = s + 16 + x2, deltas = starts + x2, ranges = deltas + x2;
                    for (int k = 0; k < x2; k += 2)
                    {
                        int start = U16(starts + k), end = U16(ends + k), delta = U16(deltas + k), range = U16(ranges + k);
                        for (int c = start; c <= end && c != 0xFFFF; c++)
                        {
                            int g = range == 0 ? c : U16(ranges + k + range + 2 * (c - start));
                            Glyph[c] = (ushort)(range != 0 && g == 0 ? 0 : g + delta);
                        }
                    }
                }
            }
        }

        private void ReadKern(int k)
        {
            int p = k + 4;
            for (int t = 0, n = U16(k + 2); t < n; t++)
            {
                if (U16(p + 4) == 1)
                    for (int i = 0, c = U16(p + 6); i < c; i++)
                        Kern[(uint)U32(p + 14 + 6 * i)] = (short)U16(p + 18 + 6 * i);
                p += U16(p + 2);
            }
        }

        public int GlyphOf(int cp) => cp < 65536 ? Glyph[cp] : _high.TryGetValue(cp, out int g) ? g : 0;
        public int Advance(int g) => U16(_t["hmtx"].O + 4 * Math.Min(g, HMetrics - 1));
        private int Loca(int g) => _longLoca ? U32(_t["loca"].O + 4 * g) : 2 * U16(_t["loca"].O + 2 * g);

        /// <summary>FontBBox, ItalicAngle, Ascent, Descent, CapHeight in 1/1000 em.</summary>
        public string DescriptorValues()
        {
            int head = _t["head"].O, hhea = _t["hhea"].O, os2 = _t["OS/2"].O;
            string K(int v) => (v * 1000 / Units).ToString(CultureInfo.InvariantCulture);
            int cap = U16(os2) >= 2 ? S16(os2 + 88) : S16(hhea + 4);
            return "/FontBBox[" + K(S16(head + 36)) + " " + K(S16(head + 38)) + " " + K(S16(head + 40)) + " " + K(S16(head + 42)) + "]/ItalicAngle "
                + S16(_t["post"].O + 4) + "/Ascent " + K(S16(hhea + 4)) + "/Descent " + K(S16(hhea + 6)) + "/CapHeight " + K(cap) + "/StemV 80/Flags 32";
        }

        private static readonly string[] Keep = { "cvt ", "fpgm", "glyf", "head", "hhea", "hmtx", "loca", "maxp", "prep" };

        /// <summary>
        /// The font with the used glyphs only. Glyph numbers stay: unused glyphs are empty, and the tables end after the highest used one.
        /// Adds the parts of composite glyphs to <paramref name="used"/>.
        /// </summary>
        public byte[] Subset(bool[] used)
        {
            used[0] = true;
            int glyf = _t["glyf"].O;
            var queue = new Stack<int>();
            for (int g = 0; g < Glyphs; g++) if (used[g]) queue.Push(g);
            while (queue.Count > 0)
            {
                int g = queue.Pop(), o = Loca(g);
                if (Loca(g + 1) == o || S16(glyf + o) >= 0) continue;
                int p = glyf + o + 10, flags;
                do
                {
                    flags = U16(p);
                    int part = U16(p + 2);
                    if (!used[part]) { used[part] = true; queue.Push(part); }
                    p += 4 + ((flags & 1) != 0 ? 4 : 2) + ((flags & 8) != 0 ? 2 : (flags & 0x40) != 0 ? 4 : (flags & 0x80) != 0 ? 8 : 0);
                } while ((flags & 0x20) != 0);
            }
            int count = Glyphs;
            while (!used[count - 1]) count--;
            int size = 0;
            for (int g = 0; g < count; g++) if (used[g]) size += Loca(g + 1) - Loca(g) + 3 & ~3;
            bool shortLoca = size < 131072;
            int hm = Math.Min(HMetrics, count);

            var length = new int[Keep.Length];
            int tables = 0, total;
            for (int i = 0; i < Keep.Length; i++)
            {
                if (!_t.TryGetValue(Keep[i], out var t)) { length[i] = -1; continue; }
                tables++;
                length[i] = Keep[i] == "glyf" ? size : Keep[i] == "loca" ? (count + 1) * (shortLoca ? 2 : 4) : Keep[i] == "hmtx" ? hm * 4 + (count - hm) * 2 : t.L;
            }
            total = 12 + 16 * tables;
            foreach (int l in length) if (l > 0) total += l + 3 & ~3;
            var r = new byte[total];
            void P16(int p, int v) { r[p] = (byte)(v >> 8); r[p + 1] = (byte)v; }
            void P32(int p, uint v) { P16(p, (int)(v >> 16)); P16(p + 2, (int)(v & 0xFFFF)); }
            P32(0, 0x00010000);
            P16(4, tables);
            int e2 = 1, log = 0;
            while (e2 * 2 <= tables) { e2 *= 2; log++; }
            P16(6, e2 * 16); P16(8, log); P16(10, tables * 16 - e2 * 16);
            int dir = 12, at = 12 + 16 * tables, headAt = 0;
            for (int i = 0; i < Keep.Length; i++)
            {
                if (length[i] < 0) continue;
                string tag = Keep[i];
                int src = _t[tag].O;
                switch (tag)
                {
                    case "glyf":
                        for (int g = 0, p = at; g < count; g++)
                        {
                            if (!used[g]) continue;
                            int o = Loca(g), l = Loca(g + 1) - o;
                            Buffer.BlockCopy(_d, src + o, r, p, l);
                            p += l + 3 & ~3;
                        }
                        break;
                    case "loca":
                        for (int g = 0, p = 0; g <= count; g++)
                        {
                            if (shortLoca) P16(at + 2 * g, p >> 1); else P32(at + 4 * g, (uint)p);
                            if (g < count && used[g]) p += Loca(g + 1) - Loca(g) + 3 & ~3;
                        }
                        break;
                    case "hmtx":
                        for (int g = 0; g < count; g++)
                        {
                            if (g < hm) { if (used[g] || g == hm - 1) Buffer.BlockCopy(_d, src + 4 * g, r, at + 4 * g, 4); }
                            else if (used[g]) Buffer.BlockCopy(_d, src + 4 * HMetrics + 2 * (g - HMetrics), r, at + 4 * hm + 2 * (g - hm), 2);
                        }
                        break;
                    default:
                        Buffer.BlockCopy(_d, src, r, at, length[i]);
                        if (tag == "maxp") P16(at + 4, count);
                        if (tag == "hhea") P16(at + 34, hm);
                        if (tag == "head") { headAt = at; P32(at + 8, 0); P16(at + 50, shortLoca ? 0 : 1); }
                        break;
                }
                for (int c = 0; c < 4; c++) r[dir + c] = (byte)tag[c];
                P32(dir + 4, Sum(r, at, length[i] + 3 & ~3));
                P32(dir + 8, (uint)at);
                P32(dir + 12, (uint)length[i]);
                dir += 16;
                at += length[i] + 3 & ~3;
            }
            P32(headAt + 8, 0xB1B0AFBA - Sum(r, 0, r.Length));
            return r;
        }

        private static uint Sum(byte[] d, int at, int length)
        {
            uint sum = 0;
            for (int end = at + length; at < end; at += 4) sum += (uint)(d[at] << 24 | d[at + 1] << 16 | d[at + 2] << 8 | d[at + 3]);
            return sum;
        }
    }

    internal sealed class Writer
    {
        private sealed class Face
        {
            public Font Font = null!;
            public bool[] Used = null!;
            public int[] Unicode = null!;
            public int Object;
        }

        private readonly Stream _out;
        private readonly PdfOptions _options;
        private readonly bool _a3;
        private readonly Bytes _b = new Bytes();
        private readonly MemoryStream _packed = new MemoryStream();
        private readonly List<long> _offsets = new List<long> { 0 };
        private long _position;
        private readonly HashAlgorithm _sha =
#if NET48
            Settings.FastSha ? new SHA256CryptoServiceProvider() : (HashAlgorithm)SHA256.Create();
#else
            SHA256.Create();
#endif

        public Writer(Stream output, PdfOptions options)
        {
            _out = output;
            _options = options;
            _a3 = options.Conformance == PdfConformance.PdfA3b;
        }

        private int Reserve() { _offsets.Add(0); return _offsets.Count - 1; }
        private void Flush() { _out.Write(_b.Data, 0, _b.Length); _position += _b.Length; _b.Length = 0; }
        private void Raw(byte[] data, int length) { _out.Write(data, 0, length); _position += length; }
        private void Hash(byte[] data, int length)
        {
            byte[] l = BitConverter.GetBytes(length);
            _sha.TransformBlock(l, 0, 4, null, 0);
            _sha.TransformBlock(data, 0, length, null, 0);
        }

        private void Object(int id, string body)
        {
            _offsets[id] = _position;
            _b.I(id).S(" 0 obj\n").S(body).S("\nendobj\n");
            Flush();
        }

        private void StreamObject(int id, string entries, byte[] data, int length, bool page)
        {
            _packed.SetLength(0);
            Compress(data, length, page);
            _offsets[id] = _position;
            _b.I(id).S(" 0 obj\n<<").S(entries).S("/Filter/FlateDecode/Length ").I(_packed.Length).S(">>\nstream\n");
            Flush();
            Raw(_packed.GetBuffer(), (int)_packed.Length);
            _b.S("\nendstream\nendobj\n");
            Flush();
        }

        /// <summary>PW-F36.</summary>
        private void Compress(byte[] data, int length, bool page)
        {
#if NET48
            _packed.WriteByte(0x78);
            _packed.WriteByte(page ? (byte)0x9C : (byte)0x01);
            using (var z = new DeflateStream(_packed, page ? CompressionLevel.Optimal : CompressionLevel.Fastest, true)) z.Write(data, 0, length);
            uint a = 1, b = 0;
            for (int i = 0; i < length;)
            {
                for (int end = Math.Min(length, i + 5552); i < end; i++) { a += data[i]; b += a; }
                a %= 65521; b %= 65521;
            }
            foreach (uint v in new[] { b >> 8, b & 255, a >> 8, a & 255 }) _packed.WriteByte((byte)v);
#else
            using (var z = page ? new ZLibStream(_packed, CompressionLevel.Optimal, true) : new ZLibStream(_packed, new ZLibCompressionOptions { CompressionLevel = Settings.Level }, true))
                z.Write(data, 0, length);
#endif
        }

        public void Render(PageModelDocument model)
        {
            _b.S("%PDF-1.7\n%");
            for (int i = 0; i < 4; i++) _b.Byte(0xE2);
            _b.S("\n");
            Flush();
            int catalog = Reserve(), pages = Reserve(), info = Reserve(), resources = Reserve();
            var faces = new Dictionary<string, Face>(StringComparer.Ordinal);
            foreach (FontEntry e in model.Fonts)
            {
                Font f = Font.Get(e);
                faces[e.Id] = new Face { Font = f, Used = new bool[f.Glyphs], Unicode = new int[f.Glyphs], Object = Reserve() };
            }
            var images = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (ImageEntry e in model.Images) images[e.Id] = WriteImage(e);

            var kids = new StringBuilder();
            var content = new Bytes();
            foreach (Page page in model.Pages)
            {
                content.Length = 0;
                Content(content, page, faces);
                Hash(content.Data, content.Length);
                int id = Reserve(), stream = Reserve();
                kids.Append(id).Append(" 0 R ");
                var size = new Bytes();
                size.N(page.Width).S(" ").N(page.Height);
                Object(id, "<</Type/Page/Parent " + pages + " 0 R/MediaBox[0 0 " + Encoding.ASCII.GetString(size.Data, 0, size.Length) + "]/Resources " + resources
                    + " 0 R/Contents " + stream + " 0 R/Group<</S/Transparency/CS/DeviceRGB>>>>");
                StreamObject(stream, "", content.Data, content.Length, true);
            }
            int n = 0;
            foreach (Face f in faces.Values) WriteFont(f, n++);

            Object(resources, "<</Font<<" + string.Concat(faces.Select(f => "/" + f.Key + " " + f.Value.Object + " 0 R")) + ">>/XObject<<"
                + string.Concat(images.Values.Select(i => "/I" + i + " " + i + " 0 R")) + ">>>>");
            Object(pages, "<</Type/Pages/Count " + model.Pages.Count + "/Kids[" + kids + "]>>");
            _sha.TransformFinalBlock(new byte[0], 0, 0);
            string docId = BitConverter.ToString(_sha.Hash, 0, 16).Replace("-", "");
            _sha.Dispose();
            string extra = "";
            if (_a3) extra = WriteA3(model.Report);
            Object(catalog, "<</Type/Catalog/Pages " + pages + " 0 R" + extra + ">>");
            Object(info, "<</Title(" + model.Report + ")/Producer(SimpleReports)/Creator(SimpleReports)/CreationDate(" + Date() + ")/ModDate(" + Date() + ")>>");

            long xref = _position;
            _b.S("xref\n0 ").I(_offsets.Count).S("\n0000000000 65535 f \n");
            for (int i = 1; i < _offsets.Count; i++) _b.S(_offsets[i].ToString("D10", CultureInfo.InvariantCulture)).S(" 00000 n \n");
            _b.S("trailer\n<</Size ").I(_offsets.Count).S("/Root ").I(catalog).S(" 0 R/Info ").I(info).S(" 0 R/ID[<" + docId + "><" + docId + ">]>>\nstartxref\n").I(xref).S("\n%%EOF\n");
            Flush();
        }

        private string Date() => "D:" + _options.CreationDate.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + "Z";

        private string WriteA3(string title)
        {
            byte[] icc;
            using (Stream s = typeof(Writer).Assembly.GetManifestResourceStream("srgb.icc")!)
            using (var m = new MemoryStream()) { s.CopyTo(m); icc = m.ToArray(); }
            int profile = Reserve(), meta = Reserve();
            StreamObject(profile, "/N 3", icc, icc.Length, true);
            string date = _options.CreationDate.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) + "Z";
            byte[] xmp = Encoding.UTF8.GetBytes("<?xpacket begin=\"\uFEFF\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?><x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">"
                + "<rdf:Description rdf:about=\"\" xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\"><pdfaid:part>3</pdfaid:part><pdfaid:conformance>B</pdfaid:conformance></rdf:Description>"
                + "<rdf:Description rdf:about=\"\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\"><dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">" + title + "</rdf:li></rdf:Alt></dc:title></rdf:Description>"
                + "<rdf:Description rdf:about=\"\" xmlns:pdf=\"http://ns.adobe.com/pdf/1.3/\"><pdf:Producer>SimpleReports</pdf:Producer></rdf:Description>"
                + "<rdf:Description rdf:about=\"\" xmlns:xmp=\"http://ns.adobe.com/xap/1.0/\"><xmp:CreatorTool>SimpleReports</xmp:CreatorTool><xmp:CreateDate>" + date + "</xmp:CreateDate><xmp:ModifyDate>" + date + "</xmp:ModifyDate></rdf:Description>"
                + "</rdf:RDF></x:xmpmeta><?xpacket end=\"w\"?>");
            _offsets[meta] = _position;
            _b.I(meta).S(" 0 obj\n<</Type/Metadata/Subtype/XML/Length ").I(xmp.Length).S(">>\nstream\n");
            Flush();
            Raw(xmp, xmp.Length);
            _b.S("\nendstream\nendobj\n");
            Flush();
            return "/Metadata " + meta + " 0 R/OutputIntents[<</Type/OutputIntent/S/GTS_PDFA1/OutputConditionIdentifier(sRGB)/Info(sRGB)/DestOutputProfile " + profile + " 0 R>>]";
        }

        // ------------------------------------------------------------------ page content

        private Dictionary<string, int> _imageIds = new Dictionary<string, int>(StringComparer.Ordinal);

        private void Content(Bytes c, Page page, Dictionary<string, Face> faces)
        {
            string font = "", color = "";
            double size = 0;
            bool text = false;
            foreach (PageItem item in page.Items)
            {
                if (item is TextItem t)
                {
                    if (!text) { c.S("BT\n"); text = true; }
                    if (t.Font != font || t.Size != size) { c.S("/").S(font = t.Font).S(" ").N(size = t.Size).S(" Tf\n"); }
                    if (t.Color != color)
                    {
                        color = t.Color;
                        int v = int.Parse(color.Substring(1, 6), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                        c.N((v >> 16 & 255) / 255.0).S(" ").N((v >> 8 & 255) / 255.0).S(" ").N((v & 255) / 255.0).S(" rg\n");
                    }
                    c.S("1 0 0 1 ").N(t.X).S(" ").N(page.Height - t.Baseline).S(" Tm\n");
                    Show(c, t.Text, faces[t.Font]);
                }
                else if (item is ImageItem i)
                {
                    if (text) { c.S("ET\n"); text = false; }
                    // PDFsharp draws the image into the item's rectangle; the layout has already fitted it.
                    c.S("q\n").N(i.W).S(" 0 0 ").N(i.H).S(" ").N(i.X).S(" ").N(page.Height - i.Y - i.H).S(" cm\n/I").I(_imageIds[i.Image]).S(" Do\nQ\n");
                }
                else throw new NotSupportedException("The trial draws text and images only.");
            }
            if (text) c.S("ET\n");
        }

        private static void Show(Bytes c, string s, Face face)
        {
            Font f = face.Font;
            bool kerned = false, kern = f.Kern.Count > 0;
            int start = c.Length, previous = -1;
            c.Need(s.Length * 4 + 40);
            c.Byte((byte)'(');
            for (int i = 0; i < s.Length; i++)
            {
                int cp = s[i];
                if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) cp = char.ConvertToUtf32(s[i], s[++i]);
                int g = f.GlyphOf(cp);
                if (!face.Used[g]) { face.Used[g] = true; face.Unicode[g] = cp; }
                if (kern && previous >= 0 && f.Kern.TryGetValue((uint)(previous << 16 | g), out short k) && k != 0)
                {
                    if (!kerned)
                    {
                        kerned = true;
                        c.Need(1);
                        Buffer.BlockCopy(c.Data, start, c.Data, start + 1, c.Length - start);
                        c.Data[start] = (byte)'[';
                        c.Length++;
                    }
                    c.S(")").N(-k * 1000.0 / f.Units).S("(");
                }
                c.Need(4);
                c.Lit(g >> 8);
                c.Lit(g & 255);
                previous = g;
            }
            c.S(kerned ? ")]TJ\n" : ")Tj\n");
        }

        // ------------------------------------------------------------------ fonts

        private void WriteFont(Face face, int number)
        {
            Font f = face.Font;
            int cid = Reserve(), descriptor = Reserve(), file = Reserve(), unicode = Reserve();
            string name = "/SR" + (char)('A' + number / 17576 % 26) + (char)('A' + number / 676 % 26) + (char)('A' + number / 26 % 26) + (char)('A' + number % 26) + "+" + f.Name;
            var w = new Bytes();
            var map = new Bytes();
            map.S("/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n/CIDSystemInfo<</Registry(Adobe)/Ordering(UCS)/Supplement 0>>def\n/CMapName/Adobe-Identity-UCS def\n/CMapType 2 def\n1 begincodespacerange\n<0000><FFFF>\nendcodespacerange\n");
            int left = face.Used.Count(u => u), inBlock = 0;
            bool open = false;
            for (int g = 0; g < f.Glyphs; g++)
            {
                if (!face.Used[g]) { if (open) { w.S("]"); open = false; } continue; }
                if (!open) { w.I(g).S("["); open = true; } else w.S(" ");
                w.N(f.Advance(g) * 1000.0 / f.Units);
                if (inBlock == 0) { inBlock = Math.Min(100, left); map.I(inBlock).S(" beginbfchar\n"); }
                map.S("<"); map.Hex4(g);
                map.S("><");
                int cp = face.Unicode[g];
                if (cp < 65536) map.Hex4(cp); else { string pair = char.ConvertFromUtf32(cp); map.Hex4(pair[0]); map.Hex4(pair[1]); }
                map.S(">\n");
                left--;
                if (--inBlock == 0) map.S("endbfchar\n");
            }
            if (open) w.S("]");
            map.S("endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend");
            byte[] subset = f.Subset(face.Used);
            Hash(subset, subset.Length);

            Object(face.Object, "<</Type/Font/Subtype/Type0/BaseFont" + name + "/Encoding/Identity-H/DescendantFonts[" + cid + " 0 R]/ToUnicode " + unicode + " 0 R>>");
            Object(cid, "<</Type/Font/Subtype/CIDFontType2/BaseFont" + name + "/CIDSystemInfo<</Registry(Adobe)/Ordering(Identity)/Supplement 0>>/CIDToGIDMap/Identity/FontDescriptor "
                + descriptor + " 0 R/W[" + Encoding.ASCII.GetString(w.Data, 0, w.Length) + "]>>");
            Object(descriptor, "<</Type/FontDescriptor/FontName" + name + f.DescriptorValues() + "/FontFile2 " + file + " 0 R>>");
            StreamObject(file, "/Length1 " + subset.Length, subset, subset.Length, false);
            StreamObject(unicode, "", map.Data, map.Length, false);
        }

        // ------------------------------------------------------------------ images

        private int WriteImage(ImageEntry e)
        {
            byte[] file = File.ReadAllBytes(e.Path);
            int w, h, id;
            byte[] rgb;
            byte[]? alpha = null;
            if (file[0] == 'B') rgb = ReadBmp(file, out w, out h);
            else rgb = ReadPng(file, out w, out h, out alpha);
            string mask = "";
            if (alpha != null)
            {
                int m = Reserve();
                Pixels(m, alpha, w, h, 1, "/DeviceGray", "");
                mask = "/SMask " + m + " 0 R";
            }
            id = Reserve();
            Pixels(id, rgb, w, h, 3, "/DeviceRGB", mask);
            if (!Settings.HashPixels) Hash(file, file.Length);
            _imageIds[e.Id] = id;
            return id;
        }

        /// <summary><paramref name="data"/> has one spare byte before every row, for the predictor's row type.</summary>
        private void Pixels(int id, byte[] data, int w, int h, int channels, string space, string extra)
        {
            int stride = w * channels + 1;
            int length = data.Length;
            if (Settings.Up)
            {
                for (int y = h - 1; y >= 0; y--)
                {
                    int row = y * stride;
                    data[row] = y == 0 ? (byte)0 : (byte)2;
                    if (y > 0) SubtractRow(data, row + 1, row + 1 - stride, stride - 1);
                }
                extra += "/DecodeParms<</Predictor 15/Colors " + channels + "/Columns " + w + ">>";
            }
            else
            {
                for (int y = 0; y < h; y++) Buffer.BlockCopy(data, y * stride + 1, data, y * (stride - 1), stride - 1);
                length = h * (stride - 1);
            }
            if (Settings.HashPixels) Hash(data, length);
            StreamObject(id, "/Type/XObject/Subtype/Image/Width " + w + "/Height " + h + "/BitsPerComponent 8/ColorSpace" + space + extra, data, length, false);
        }

        private static void SubtractRow(byte[] d, int row, int above, int n)
        {
            int i = 0;
#if !NET48
            for (; i + System.Numerics.Vector<byte>.Count <= n; i += System.Numerics.Vector<byte>.Count)
                (new System.Numerics.Vector<byte>(d, row + i) - new System.Numerics.Vector<byte>(d, above + i)).CopyTo(d, row + i);
#endif
            for (; i < n; i++) d[row + i] -= d[above + i];
        }

        private static byte[] ReadBmp(byte[] f, out int w, out int h)
        {
            w = BitConverter.ToInt32(f, 18);
            h = BitConverter.ToInt32(f, 22);
            if (BitConverter.ToInt16(f, 28) != 24 || h < 0) throw new NotSupportedException("The trial reads 24-bit BMP only.");
            int at = BitConverter.ToInt32(f, 10), source = w * 3 + 3 & ~3, stride = w * 3 + 1;
            var r = new byte[stride * h];
            for (int y = 0; y < h; y++)
            {
                int s = at + (h - 1 - y) * source, d = y * stride + 1;
                for (int x = 0; x < w; x++, s += 3, d += 3) { r[d] = f[s + 2]; r[d + 1] = f[s + 1]; r[d + 2] = f[s]; }
            }
            return r;
        }

        private static readonly uint[][] CrcTables = MakeCrc();
        private static uint[][] MakeCrc()
        {
            var t = Enumerable.Range(0, 8).Select(_ => new uint[256]).ToArray();
            for (uint i = 0; i < 256; i++) { uint c = i; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ c >> 1 : c >> 1; t[0][i] = c; }
            for (int i = 0; i < 256; i++) for (int k = 1; k < 8; k++) t[k][i] = t[k - 1][i] >> 8 ^ t[0][t[k - 1][i] & 255];
            return t;
        }

        /// <summary>CRC-32, eight bytes a step.</summary>
        private static uint Crc(byte[] d, int at, int length)
        {
            uint[] t0 = CrcTables[0], t1 = CrcTables[1], t2 = CrcTables[2], t3 = CrcTables[3], t4 = CrcTables[4], t5 = CrcTables[5], t6 = CrcTables[6], t7 = CrcTables[7];
            uint c = 0xFFFFFFFF;
            int end = at + length;
            for (; at + 8 <= end; at += 8)
            {
                c ^= (uint)(d[at] | d[at + 1] << 8 | d[at + 2] << 16 | d[at + 3] << 24);
                c = t7[c & 255] ^ t6[c >> 8 & 255] ^ t5[c >> 16 & 255] ^ t4[c >> 24] ^ t3[d[at + 4]] ^ t2[d[at + 5]] ^ t1[d[at + 6]] ^ t0[d[at + 7]];
            }
            for (; at < end; at++) c = t0[(c ^ d[at]) & 255] ^ c >> 8;
            return ~c;
        }

        private static byte[] ReadPng(byte[] f, out int w, out int h, out byte[] alpha)
        {
            uint U32(int p) => (uint)(f[p] << 24 | f[p + 1] << 16 | f[p + 2] << 8 | f[p + 3]);
            w = (int)U32(16);
            h = (int)U32(20);
            if (f[24] != 8 || f[25] != 6 || f[28] != 0) throw new NotSupportedException("The trial reads 8-bit RGBA PNG only.");
            var idat = new MemoryStream(f.Length);
            for (int p = 8; p < f.Length;)
            {
                int l = (int)U32(p);
                if (Crc(f, p + 4, l + 4) != U32(p + 8 + l)) throw new InvalidDataException("Damaged PNG.");
                if (U32(p + 4) == 0x49444154) idat.Write(f, p + 8, l);
                p += l + 12;
            }
            idat.Position = 2;
            int stride = w * 4;
            byte[] row = new byte[stride], above = new byte[stride];
            var rgb = new byte[(w * 3 + 1) * h];
            alpha = new byte[(w + 1) * h];
            var input = new byte[(stride + 1) * 16];
            using (var z = new DeflateStream(idat, CompressionMode.Decompress))
            {
                int have = 0, at = 0;
                for (int y = 0; y < h; y++)
                {
                    if (at == have)
                    {
                        at = have = 0;
                        int want = Math.Min(16, h - y) * (stride + 1);
                        while (have < want) { int n = z.Read(input, have, want - have); if (n == 0) throw new InvalidDataException("Short PNG."); have += n; }
                    }
                    Unfilter(input, at, row, above, stride);
                    at += stride + 1;
                    int d = y * (w * 3 + 1) + 1, a = y * (w + 1) + 1;
                    for (int x = 0; x < row.Length - 3; x += 4, d += 3) { rgb[d] = row[x]; rgb[d + 1] = row[x + 1]; rgb[d + 2] = row[x + 2]; alpha[a++] = row[x + 3]; }
                    (row, above) = (above, row);
                }
            }
            return rgb;
        }

        private static void Unfilter(byte[] s, int at, byte[] row, byte[] above, int n)
        {
            int type = s[at++];
            switch (type)
            {
                case 0: Buffer.BlockCopy(s, at, row, 0, n); break;
                case 1:
                    for (int i = 0; i < 4; i++) row[i] = s[at + i];
                    for (int i = 4; i < n; i++) row[i] = (byte)(s[at + i] + row[i - 4]);
                    break;
                case 2: for (int i = 0; i < n; i++) row[i] = (byte)(s[at + i] + above[i]); break;
                case 3:
                    for (int i = 0; i < 4; i++) row[i] = (byte)(s[at + i] + (above[i] >> 1));
                    for (int i = 4; i < n; i++) row[i] = (byte)(s[at + i] + (row[i - 4] + above[i] >> 1));
                    break;
                case 4:
                    for (int i = 0; i < 4; i++) row[i] = (byte)(s[at + i] + above[i]);
                    for (int i = 4; i < n; i++)
                    {
                        int a = row[i - 4], b = above[i], c = above[i - 4], pa = Math.Abs(b - c), pb = Math.Abs(a - c), pc = Math.Abs(a + b - 2 * c);
                        row[i] = (byte)(s[at + i] + (pa <= pb && pa <= pc ? a : pb <= pc ? b : c));
                    }
                    break;
                default: throw new InvalidDataException("Damaged PNG.");
            }
        }
    }
}
