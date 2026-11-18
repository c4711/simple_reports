// M-01 calibration page (test_plan.md §6): crosshairs, rulers and a box at known positions on A4, printed through the
// print path recommended by check K3 (G1/G2): text with GDI ExtTextOutW and per-glyph advances, fonts installed (Arial)
// or loaded privately from the repository (Liberation); lines and boxes with GDI+ and hard-margin compensation.
// Usage: K3.Print calibrate "<printer name>" [<fontDir>] [--dry <out.pdf>]
//   --dry prints to "Microsoft Print to PDF" into <out.pdf> instead (for checking the page without paper).
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Printing;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

static class Calibrate
{
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateFontW(int h, int w, int esc, int orient, int weight, uint italic, uint underline, uint strike, uint charset, uint outPrec, uint clipPrec, uint quality, uint pitch, string face);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern uint SetTextAlign(IntPtr hdc, uint align);
    [DllImport("gdi32.dll")] static extern int SetBkMode(IntPtr hdc, int mode);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern bool ExtTextOutW(IntPtr hdc, int x, int y, uint options, IntPtr rect, string s, uint count, int[] dx);
    [DllImport("gdi32.dll")] static extern int GetDeviceCaps(IntPtr hdc, int index);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern int AddFontResourceExW(string file, uint fl, IntPtr res);
    const int LOGPIXELSX = 88, LOGPIXELSY = 90, PHYSICALOFFSETX = 112, PHYSICALOFFSETY = 113, PHYSICALWIDTH = 110, PHYSICALHEIGHT = 111;

    static float Pt(double mm) => (float)(mm * 72.0 / 25.4);

    public static int Run(string[] a)
    {
        string printer = a[1];
        string fontDir = a.Length > 2 && !a[2].StartsWith("--") ? a[2] : Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"..\..\..\..\..\..\fonts"));
        int dry = Array.IndexOf(a, "--dry");
        int preview = Array.IndexOf(a, "--preview");
        string sansFile = Path.Combine(fontDir, "LiberationSans-Regular.ttf");
        if (!File.Exists(sansFile)) { Console.WriteLine("Liberation fonts not found in " + fontDir); return 2; }
        AddFontResourceExW(sansFile, 0x10 /*FR_PRIVATE*/, IntPtr.Zero);
        var pfc = new PrivateFontCollection();           // for advance widths only (one collection per file, K3 finding 4)
        pfc.AddFontFile(sansFile);

        var doc = new PrintDocument { PrintController = new StandardPrintController(), OriginAtMargins = false, DocumentName = "SimpleReports M-01 calibration" };
        doc.PrinterSettings.PrinterName = dry >= 0 || preview >= 0 ? "Microsoft Print to PDF" : printer;
        if (!doc.PrinterSettings.IsValid) { Console.WriteLine("Printer not found: " + doc.PrinterSettings.PrinterName); return 2; }
        if (dry >= 0) { doc.PrinterSettings.PrintToFile = true; doc.PrinterSettings.PrintFileName = Path.GetFullPath(a[dry + 1]); }
        var a4 = doc.PrinterSettings.PaperSizes.Cast<PaperSize>().FirstOrDefault(p => p.Kind == PaperKind.A4);
        if (a4 == null) { Console.WriteLine("Printer offers no A4 paper size"); return 2; }
        doc.DefaultPageSettings.PaperSize = a4;
        doc.DefaultPageSettings.Landscape = false;
        doc.DefaultPageSettings.Margins = new Margins(0, 0, 0, 0);

        doc.PrintPage += (s, e) =>
        {
            var g = e.Graphics;
            float hx = e.PageSettings.HardMarginX, hy = e.PageSettings.HardMarginY;   // 1/100 inch

            // ---- GDI+: lines, rulers, box (hard-margin compensation as in architecture §9.2)
            var state = g.Save();
            g.PageUnit = GraphicsUnit.Point;
            g.TranslateTransform(-hx * 0.72f, -hy * 0.72f);
            g.SmoothingMode = SmoothingMode.None;
            using (var pen = new Pen(Color.Black, Pt(0.15)))
            using (var thick = new Pen(Color.Black, Pt(0.3)))
            {
                foreach (var (x, y) in new[] { (20.0, 20.0), (190.0, 20.0), (20.0, 277.0), (190.0, 277.0), (105.0, 148.5) })
                {
                    g.DrawLine(pen, Pt(x - 6), Pt(y), Pt(x + 6), Pt(y));
                    g.DrawLine(pen, Pt(x), Pt(y - 6), Pt(x), Pt(y + 6));
                    g.DrawEllipse(pen, Pt(x - 2), Pt(y - 2), Pt(4), Pt(4));
                }
                // rulers: along the top at y = 10 mm (x 10..200 mm), along the left at x = 10 mm (y 30..287 mm)
                for (int mm = 10; mm <= 200; mm++)
                {
                    double len = mm % 10 == 0 ? 4 : mm % 5 == 0 ? 2.5 : 1.5;
                    g.DrawLine(mm % 10 == 0 ? thick : pen, Pt(mm), Pt(10), Pt(mm), Pt(10 + len));
                }
                for (int mm = 30; mm <= 287; mm++)
                {
                    double len = mm % 10 == 0 ? 4 : mm % 5 == 0 ? 2.5 : 1.5;
                    g.DrawLine(mm % 10 == 0 ? thick : pen, Pt(10), Pt(mm), Pt(10 + len), Pt(mm));
                }
                g.DrawRectangle(thick, Pt(55), Pt(180), Pt(100), Pt(50));       // box 100 x 50 mm
                g.DrawLine(pen, Pt(190), Pt(55), Pt(190), Pt(95));               // reference line at x = 190 mm for the text ends
            }
            g.Restore(state);

            // ---- GDI: text with explicit advances (G1), baseline-aligned
            IntPtr hdc = g.GetHdc();
            int dpiX = GetDeviceCaps(hdc, LOGPIXELSX), dpiY = GetDeviceCaps(hdc, LOGPIXELSY);
            int offX = GetDeviceCaps(hdc, PHYSICALOFFSETX), offY = GetDeviceCaps(hdc, PHYSICALOFFSETY);
            int physW = GetDeviceCaps(hdc, PHYSICALWIDTH), physH = GetDeviceCaps(hdc, PHYSICALHEIGHT);
            SetTextAlign(hdc, 24 /*TA_BASELINE*/);
            SetBkMode(hdc, 1);

            void Text(string text, string face, string advFile, double size, double xMm, double baselineMm, bool rightAligned, bool bold = false)
            {
                // unhinted advances (one PrivateFontCollection per file, GenericTypographic, K3 finding 4)
                FontFamily fam = advFile == null ? new FontFamily(face) : pfc.Families[0];
                using (var f = new Font(fam, (float)size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point))
                using (var bmp = new Bitmap(1, 1))
                using (var mg = Graphics.FromImage(bmp))
                {
                    mg.PageUnit = GraphicsUnit.Point; mg.TextRenderingHint = TextRenderingHint.AntiAlias;
                    var fmt = (StringFormat)StringFormat.GenericTypographic.Clone();
                    fmt.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
                    var adv = text.Select(c => mg.MeasureString(c.ToString(), f, PointF.Empty, fmt).Width).ToArray();
                    float total = adv.Sum();
                    double x = Pt(xMm) - (rightAligned ? total : 0);
                    var dx = new int[text.Length]; double cum = 0; int prev = 0;
                    for (int k = 0; k < text.Length; k++) { cum += adv[k] * dpiX / 72.0; int r = (int)Math.Round(cum); dx[k] = r - prev; prev = r; }
                    IntPtr hf = CreateFontW(-(int)Math.Round(size * dpiY / 72.0), 0, 0, 0, bold ? 700 : 400, 0, 0, 0, 1, 4, 0, 5, 0, face);
                    IntPtr old = SelectObject(hdc, hf);
                    ExtTextOutW(hdc, (int)Math.Round(x * dpiX / 72.0) - offX, (int)Math.Round(Pt(baselineMm) * dpiY / 72.0) - offY, 0, IntPtr.Zero, text, (uint)text.Length, dx);
                    SelectObject(hdc, old); DeleteObject(hf);
                }
            }

            Text("SimpleReports M-01 calibration page (A4)", "Arial", null, 12, 20, 32, false, bold: true);
            Text($"Printer: {doc.PrinterSettings.PrinterName}", "Arial", null, 8, 20, 38, false);
            Text($"Resolution {dpiX} x {dpiY} dpi; hard margins (GDI+) {hx / 100 * 25.4:F2} / {hy / 100 * 25.4:F2} mm; physical offset (GDI) {offX * 25.4 / dpiX:F2} / {offY * 25.4 / dpiY:F2} mm; paper {physW * 25.4 / dpiX:F1} x {physH * 25.4 / dpiY:F1} mm", "Arial", null, 8, 20, 42, false);
            Text($"Printed {DateTime.Now:yyyy-MM-dd HH:mm}. Crosshair centres: 20/20, 190/20, 20/277, 190/277, 105/148.5 mm from the left/top paper edge.", "Arial", null, 8, 20, 46, false);
            Text("Right-aligned, must end at the line: 12.345,67 EUR", "Arial", null, 12, 190, 62, true);
            Text("Liberation Sans 14 pt, right-aligned: Summe 1.234,56", "Liberation Sans", sansFile, 14, 190, 72, true);
            Text("Liberation Sans 7 pt (private font, must be real text): Rechnung Nr. 4711 vom 01.01.2026", "Liberation Sans", sansFile, 7, 20, 82, false);
            Text("Box: 100 x 50 mm, top-left corner at 55/180 mm", "Arial", null, 8, 55, 177, false);
            for (int mm = 20; mm <= 200; mm += 20) Text(mm.ToString(), "Arial", null, 6, mm - 1.2, 17.5, false);
            for (int mm = 40; mm <= 280; mm += 20) Text(mm.ToString(), "Arial", null, 6, 15.5, mm + 0.8, false);
            g.ReleaseHdc(hdc);

            Console.WriteLine($"printed on {doc.PrinterSettings.PrinterName}: {dpiX} dpi, hard margins {hx / 100 * 25.4:F2}/{hy / 100 * 25.4:F2} mm, physical offset {offX * 25.4 / dpiX:F2}/{offY * 25.4 / dpiY:F2} mm");
            e.HasMorePages = false;
        };
        if (preview >= 0)
        {
            // G3 check: the same drawing code recorded by PreviewPrintController (as PrintPreviewDialog does), saved as PNG
            var ctrl = new PreviewPrintController();
            doc.PrintController = ctrl;
            doc.Print();
            var info = ctrl.GetPreviewPageInfo();
            var size = info[0].PhysicalSize;                       // 1/100 inch
            int scale = 2;                                          // 200 dpi
            using (var bmp = new Bitmap(size.Width * scale, size.Height * scale))
            using (var bg = Graphics.FromImage(bmp))
            {
                bg.Clear(Color.White);
                bg.DrawImage(info[0].Image, 0, 0, bmp.Width, bmp.Height);
                bmp.Save(Path.GetFullPath(a[preview + 1]), System.Drawing.Imaging.ImageFormat.Png);
            }
            Console.WriteLine("preview saved to " + a[preview + 1]);
            return 0;
        }
        doc.Print();
        return 0;
    }
}
