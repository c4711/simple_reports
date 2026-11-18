// Throw-away prototype for check K3: draw a Page Model on a real printer path ("Microsoft Print to PDF", 600 dpi)
// and measure where the text lands. Also measures GDI+ text widths at screen resolution (preview).
// Usage: K3.Print <pagemodel.tsv> <out.pdf> <variant>
//   ad16       GDI+ DrawString, fonts from PrivateFontCollection, AntiAlias, top = baseline - Core ascent (AD16 as written)
//   gridfit    as ad16 with AntiAliasGridFit
//   installed  GDI+ DrawString with the installed font by family name (Arial lines only), AntiAlias
//   gdi        GDI ExtTextOutW with the installed font and explicit per-glyph advances from the Page Model (Arial lines only)
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

static class Program
{
    sealed class Item
    {
        public int Id, Page; public string File, Family, Style, Text, Align; public float Size, X, Baseline, Width, Ascent; public float[] Adv;
    }

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateFontW(int h, int w, int esc, int orient, int weight, uint italic, uint underline, uint strike, uint charset, uint outPrec, uint clipPrec, uint quality, uint pitch, string face);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern uint SetTextAlign(IntPtr hdc, uint align);
    [DllImport("gdi32.dll")] static extern int SetBkMode(IntPtr hdc, int mode);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern bool ExtTextOutW(IntPtr hdc, int x, int y, uint options, IntPtr rect, string s, uint count, int[] dx);
    [DllImport("gdi32.dll")] static extern int GetDeviceCaps(IntPtr hdc, int index);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern int AddFontResourceExW(string file, uint fl, IntPtr res);
    const int LOGPIXELSX = 88, LOGPIXELSY = 90, PHYSICALOFFSETX = 112, PHYSICALOFFSETY = 113;
    const uint TA_BASELINE = 24, TA_LEFT = 0;

    static TextRenderingHint Hint(string v) => v == "gridfit" ? TextRenderingHint.AntiAliasGridFit : TextRenderingHint.AntiAlias;

    static int Main(string[] a)
    {
        if (a.Length > 0 && a[0] == "calibrate") return Calibrate.Run(a);
        var inv = CultureInfo.InvariantCulture;
        var items = File.ReadAllLines(a[0], Encoding.UTF8).Skip(1).Where(l => l.Length > 0).Select(l => l.Split('\t')).Select(c => new Item
        {
            Id = int.Parse(c[0]), Page = int.Parse(c[1]), File = c[2], Family = c[3], Style = c[4], Size = float.Parse(c[5], inv), Align = c[6],
            X = float.Parse(c[7], inv), Baseline = float.Parse(c[8], inv), Width = float.Parse(c[9], inv), Ascent = float.Parse(c[10], inv), Text = c[11],
            Adv = c[12].Split(',').Select(v => float.Parse(v, inv)).ToArray()
        }).ToList();
        string variant = a[2];
        if (variant == "installed" || variant == "gdi") items = items.Where(i => i.Family == "Arial").ToList();
        if (variant == "gdiprivate")
        {
            items = items.Where(i => i.Family != "Arial").ToList();
            foreach (var f in items.Select(i => i.File).Distinct()) Console.WriteLine($"AddFontResourceEx {Path.GetFileName(f)}: {AddFontResourceExW(f, 0x10 /*FR_PRIVATE*/, IntPtr.Zero)}");
        }

        var pfc = new PrivateFontCollection();
        foreach (var f in items.Select(i => i.File).Distinct()) pfc.AddFontFile(f);
        var fonts = new Dictionary<(string, string, float), Font>();
        var perFile = new Dictionary<string, PrivateFontCollection>();
        Font FontFor(Item i)
        {
            var key = (i.File, i.Style, i.Size);
            if (fonts.TryGetValue(key, out var f)) return f;
            var style = i.Style == "Bold" ? FontStyle.Bold : i.Style == "Italic" ? FontStyle.Italic : FontStyle.Regular;
            FontFamily fam;
            if (variant == "installed") fam = new FontFamily(i.Family);
            else if (Environment.GetEnvironmentVariable("K3_PFC_PER_FILE") == "1")
            {
                if (!perFile.TryGetValue(i.File, out var c)) { c = new PrivateFontCollection(); c.AddFontFile(i.File); perFile[i.File] = c; }
                fam = c.Families[0];
            }
            else fam = pfc.Families.First(ff => ff.Name == i.Family);
            f = new Font(fam, i.Size, style, GraphicsUnit.Point);
            fonts[key] = f;
            return f;
        }
        var fmt = (StringFormat)StringFormat.GenericTypographic.Clone();
        fmt.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;

        if (variant == "ad16")
        {
            // preview: GDI+ widths at 96 and 600 dpi vs. the Page Model width
            var report = new StringBuilder("id\tfamily\tstyle\tsize\tmodelWidth\tgdipW96\tgdipW600\tcoreAscent\tgdipAscent\n");
            using (var b96 = new Bitmap(10, 10)) using (var b600 = new Bitmap(10, 10))
            {
                b96.SetResolution(96, 96); b600.SetResolution(600, 600);
                using (var g96 = Graphics.FromImage(b96)) using (var g600 = Graphics.FromImage(b600))
                {
                    foreach (var g in new[] { g96, g600 }) { g.PageUnit = GraphicsUnit.Point; g.TextRenderingHint = TextRenderingHint.AntiAlias; }
                    foreach (var i in items)
                    {
                        var f = FontFor(i);
                        float w96 = g96.MeasureString(i.Text, f, PointF.Empty, fmt).Width, w600 = g600.MeasureString(i.Text, f, PointF.Empty, fmt).Width;
                        float gAsc = f.FontFamily.GetCellAscent(f.Style) * i.Size / f.FontFamily.GetEmHeight(f.Style);
                        report.AppendLine(string.Join("\t", i.Id, i.Family, i.Style, i.Size.ToString(inv), i.Width.ToString("F3", inv), w96.ToString("F3", inv), w600.ToString("F3", inv), i.Ascent.ToString("F3", inv), gAsc.ToString("F3", inv)));
                    }
                }
            }
            File.WriteAllText(Path.ChangeExtension(a[1], ".measure.tsv"), report.ToString(), new UTF8Encoding(false));
        }

        var pages = items.Select(i => i.Page).Distinct().OrderBy(p => p).ToList();
        int pi = 0;
        var doc = new PrintDocument { PrintController = new StandardPrintController(), OriginAtMargins = false };
        doc.PrinterSettings.PrinterName = "Microsoft Print to PDF";
        doc.PrinterSettings.PrintToFile = true;
        doc.PrinterSettings.PrintFileName = Path.GetFullPath(a[1]);
        doc.DefaultPageSettings.PaperSize = doc.PrinterSettings.PaperSizes.Cast<PaperSize>().First(p => p.Kind == PaperKind.A4);
        doc.DefaultPageSettings.Margins = new Margins(0, 0, 0, 0);
        doc.PrintPage += (s, e) =>
        {
            var g = e.Graphics;
            var pageItems = items.Where(i => i.Page == pages[pi]).ToList();
            if (variant == "gdi" || variant == "gdiprivate")
            {
                IntPtr hdc = g.GetHdc();
                int dpiX = GetDeviceCaps(hdc, LOGPIXELSX), dpiY = GetDeviceCaps(hdc, LOGPIXELSY);
                int offX = GetDeviceCaps(hdc, PHYSICALOFFSETX), offY = GetDeviceCaps(hdc, PHYSICALOFFSETY);
                SetTextAlign(hdc, TA_BASELINE | TA_LEFT);
                SetBkMode(hdc, 1);
                foreach (var i in pageItems)
                {
                    int weight = i.Style == "Bold" ? 700 : 400;
                    IntPtr hf = CreateFontW(-(int)Math.Round(i.Size * dpiY / 72.0), 0, 0, 0, weight, i.Style == "Italic" ? 1u : 0u, 0, 0, 1, 4 /*OUT_TT_PRECIS*/, 0, 5 /*CLEARTYPE*/, 0, i.Family);
                    IntPtr old = SelectObject(hdc, hf);
                    // per-glyph advances in device pixels, rounded cumulatively so the error never adds up
                    var dx = new int[i.Text.Length];
                    double cum = 0; int prev = 0;
                    for (int k = 0; k < i.Text.Length; k++) { cum += i.Adv[k] * dpiX / 72.0; int r = (int)Math.Round(cum); dx[k] = r - prev; prev = r; }
                    int x = (int)Math.Round(i.X * dpiX / 72.0) - offX, y = (int)Math.Round(i.Baseline * dpiY / 72.0) - offY;
                    ExtTextOutW(hdc, x, y, 0, IntPtr.Zero, i.Text, (uint)i.Text.Length, dx);
                    SelectObject(hdc, old); DeleteObject(hf);
                }
                g.ReleaseHdc(hdc);
            }
            else
            {
                float hx = e.PageSettings.HardMarginX, hy = e.PageSettings.HardMarginY;
                g.PageUnit = GraphicsUnit.Point;
                g.TranslateTransform(-hx * 0.72f, -hy * 0.72f);
                g.TextRenderingHint = Hint(variant);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                foreach (var i in pageItems)
                    g.DrawString(i.Text, FontFor(i), Brushes.Black, i.X, i.Baseline - i.Ascent, fmt);
            }
            pi++;
            e.HasMorePages = pi < pages.Count;
        };
        doc.Print();
        Console.WriteLine("printed " + a[1]);
        return 0;
    }
}
