using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using SimpleReports.Diagnostics;
using SimpleReports.Fonts;
using SimpleReports.PageModel;

namespace SimpleReports.WinForms
{
    /// <summary>
    /// Where a page lands on a device: its resolution and the device origin's offset from the paper's top-left corner,
    /// in device pixels. A printer's origin is its printable area (the hard margins, <c>PHYSICALOFFSETX/Y</c>); a
    /// preview page's origin is the paper corner.
    /// </summary>
    internal readonly struct DeviceSpace
    {
        public DeviceSpace(double dpiX, double dpiY, int offsetX, int offsetY)
        {
            DpiX = dpiX;
            DpiY = dpiY;
            OffsetX = offsetX;
            OffsetY = offsetY;
        }

        public double DpiX { get; }
        public double DpiY { get; }
        public int OffsetX { get; }
        public int OffsetY { get; }

        public int X(double pt) => (int)Math.Round(pt * DpiX / 72.0, MidpointRounding.AwayFromZero) - OffsetX;

        public int Y(double pt) => (int)Math.Round(pt * DpiY / 72.0, MidpointRounding.AwayFromZero) - OffsetY;
    }

    /// <summary>How text is drawn: GDI text for printers (AD16 G1), ClearType GDI for direct screen preview (B7), glyph outlines for metafile preview (G3).</summary>
    internal enum TextDrawing
    {
        /// <summary>GDI <c>ExtTextOutW</c>: real text with per-glyph advances in device pixels; for printers.</summary>
        Gdi,

        /// <summary>
        /// GDI+ glyph outlines, filled anti-aliased, each glyph at its exact Page Model position; for EMF metafile replay.
        /// </summary>
        Outlines,

        /// <summary>
        /// Direct GDI <c>ExtTextOutW</c> with <c>CLEARTYPE_QUALITY</c> hinted directly at the active screen zoom × monitor DPI
        /// onto an opaque page bitmap (B7): sharp TrueType hinting and RGB subpixel rendering at any zoom without EMF replay.
        /// </summary>
        ClearType,
    }

    /// <summary>
    /// Draws Page Model pages on a <see cref="Graphics"/> of a printer, a preview metafile or a bitmap (architecture §9.2):
    /// for printers, text with GDI <c>ExtTextOutW</c>, one advance per glyph from the font file in device pixels, rounded
    /// cumulatively, on the Page Model baseline (AD16 G1), in fonts loaded from the Page Model's files (G2); for the
    /// preview, text as glyph outlines at the same positions (G3); lines, boxes and images with GDI+. Hard margins are
    /// compensated with the exact device offset. Nothing is measured or wrapped. Use from one thread; dispose to free the
    /// fonts and images.
    /// </summary>
    internal sealed class GdiPageRenderer : IDisposable
    {
        private readonly PageModelDocument _model;
        private readonly Dictionary<string, FontEntry> _fonts = new Dictionary<string, FontEntry>(StringComparer.Ordinal);
        private readonly Dictionary<string, FontMetrics> _metrics = new Dictionary<string, FontMetrics>(StringComparer.Ordinal);
        private readonly Dictionary<(string, int, bool, bool, bool), IntPtr> _handles = new Dictionary<(string, int, bool, bool, bool), IntPtr>();
        private readonly Dictionary<string, ImageEntry> _imageEntries = new Dictionary<string, ImageEntry>(StringComparer.Ordinal);
        private readonly Dictionary<string, Image> _images = new Dictionary<string, Image>(StringComparer.Ordinal);
        private readonly Dictionary<string, PrivateFontCollection> _collections = new Dictionary<string, PrivateFontCollection>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, (FontFamily Family, FontStyle Style)> _outlineFonts = new Dictionary<string, (FontFamily, FontStyle)>(StringComparer.Ordinal);

        /// <summary>Loads the fonts the pages use into the process (G2). Throws <see cref="ReportException"/> for another major version.</summary>
        public GdiPageRenderer(PageModelDocument model)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            if (!string.Equals(model.Version.Split('.')[0], PageModelDocument.CurrentVersion.Split('.')[0], StringComparison.Ordinal))
                throw new ReportException(new[] { new Diagnostic(DiagnosticCodes.UnknownPageModelVersion, DiagnosticSeverity.Error, "Unknown Page Model major version " + model.Version + ".", SourceLocation.None) });

            var used = new HashSet<string>(model.Pages.SelectMany(p => p.Items.OfType<TextItem>()).Select(t => t.Font), StringComparer.Ordinal);
            foreach (FontEntry font in model.Fonts)
            {
                _fonts[font.Id] = font;
                if (!used.Contains(font.Id)) continue;
                GdiFonts.Register(font);
                _metrics[font.Id] = FontMetrics.Load(font.Path, font.Index);
            }
            foreach (ImageEntry image in model.Images) _imageEntries[image.Id] = image;
        }

        public PageModelDocument Model => _model;

        /// <summary>The fonts the pages draw text with.</summary>
        public IEnumerable<FontEntry> UsedFonts => _metrics.Keys.Select(id => _fonts[id]);

        /// <summary>SR5030 when GDI would draw a font of the pages from another file than the Page Model's (G2).</summary>
        public void Verify()
        {
            List<Diagnostic> problems = GdiFonts.Verify(UsedFonts);
            if (problems.Count > 0) throw new ReportException(problems);
        }

        /// <summary>Exact bounding rectangle (in pt) of a character slice within a <see cref="TextItem"/>, for search highlighting (B6).</summary>
        public RectangleF MeasureTextSlicePt(TextItem item, int start, int length)
        {
            double[] advances = _metrics[item.Font].Advances(item.Text, item.Size);
            double x0 = item.X;
            for (int i = 0; i < start && i < advances.Length; i++) x0 += advances[i];
            double w = 0;
            for (int i = start; i < start + length && i < advances.Length; i++) w += advances[i];
            double top = item.Baseline - item.Size * 0.85;
            double height = item.Size * 1.15;
            return new RectangleF((float)x0, (float)top, (float)Math.Max(2.0, w), (float)height);
        }

        /// <summary>Draws one page in its item order, text with GDI (printers).</summary>
        public void DrawPage(Graphics g, Page page, DeviceSpace device) => DrawPage(g, page, device, TextDrawing.Gdi);

        /// <summary>Draws one page in its item order.</summary>
        public void DrawPage(Graphics g, Page page, DeviceSpace device, TextDrawing textDrawing)
        {
            IReadOnlyList<PageItem> items = page.Items;
            if (textDrawing == TextDrawing.Outlines)
            {
                DrawGraphics(g, items, 0, items.Count, device);
                return;
            }
            bool clearType = textDrawing == TextDrawing.ClearType;
            int i = 0;
            while (i < items.Count)
            {
                int end = i;
                bool text = items[i] is TextItem;
                while (end < items.Count && (items[end] is TextItem) == text) end++;
                if (text) DrawText(g, items, i, end, device, clearType);
                else DrawGraphics(g, items, i, end, device);
                i = end;
            }
        }

        /// <summary>
        /// Renders one page onto an opaque white 32bpp RGB bitmap at the exact target resolution (monitor DPI × zoom),
        /// using direct ClearType hinted GDI text (B7) or the requested <paramref name="textDrawing"/> mode.
        /// </summary>
        public Bitmap RenderPageBitmap(Page page, double dpiX, double dpiY, TextDrawing textDrawing)
        {
            int width = Math.Max(1, (int)Math.Round(page.Width * dpiX / 72.0, MidpointRounding.AwayFromZero));
            int height = Math.Max(1, (int)Math.Round(page.Height * dpiY / 72.0, MidpointRounding.AwayFromZero));
            if (textDrawing != TextDrawing.Outlines)
                return RenderPageBitmapWithDib(page, width, height, dpiX, dpiY, textDrawing == TextDrawing.ClearType);

            var bitmap = new Bitmap(width, height, PixelFormat.Format32bppRgb);
            bitmap.SetResolution((float)dpiX, (float)dpiY);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.Clear(System.Drawing.Color.White);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                DrawPage(g, page, new DeviceSpace(dpiX, dpiY, 0, 0), textDrawing);
            }
            return bitmap;
        }

        /// <summary>
        /// Renders onto a real 32bpp top-down GDI DIB section instead of calling <see cref="Graphics.GetHdc"/> on a
        /// GDI+ <see cref="Bitmap"/>. <c>Graphics.FromImage(bitmap).GetHdc()</c> hands GDI a temporary surface filled
        /// with a near-black color-key sentinel (<c>0x000C0B0D</c>), causing ClearType/antialiased black text drawn
        /// with <c>TRANSPARENT</c> background mode to blend against near-black and appear artificially bold.
        /// </summary>
        private Bitmap RenderPageBitmapWithDib(Page page, int width, int height, double dpiX, double dpiY, bool clearType)
        {
            IntPtr memDc = NativeMethods.CreateCompatibleDC(IntPtr.Zero);
            if (memDc == IntPtr.Zero) throw new InvalidOperationException("CreateCompatibleDC failed.");
            IntPtr hbmp = IntPtr.Zero;
            IntPtr oldBmp = IntPtr.Zero;
            try
            {
                var bi = new NativeMethods.BITMAPINFO
                {
                    bmiHeader = new NativeMethods.BITMAPINFOHEADER
                    {
                        biSize = (uint)Marshal.SizeOf(typeof(NativeMethods.BITMAPINFOHEADER)),
                        biWidth = width,
                        biHeight = -height, // top-down
                        biPlanes = 1,
                        biBitCount = 32,
                        biCompression = NativeMethods.BI_RGB,
                    },
                };
                hbmp = NativeMethods.CreateDIBSection(memDc, ref bi, NativeMethods.DIB_RGB_COLORS, out IntPtr bits, IntPtr.Zero, 0);
                if (hbmp == IntPtr.Zero || bits == IntPtr.Zero)
                    throw new InvalidOperationException("CreateDIBSection failed.");
                oldBmp = NativeMethods.SelectObject(memDc, hbmp);

                using (Graphics g = Graphics.FromHdc(memDc))
                    g.Clear(System.Drawing.Color.White);

                var device = new DeviceSpace(dpiX, dpiY, 0, 0);
                IReadOnlyList<PageItem> items = page.Items;
                int i = 0;
                while (i < items.Count)
                {
                    int end = i;
                    bool text = items[i] is TextItem;
                    while (end < items.Count && (items[end] is TextItem) == text) end++;
                    if (text)
                    {
                        DrawTextOnHdc(memDc, items, i, end, device, clearType);
                    }
                    else
                    {
                        using (Graphics g = Graphics.FromHdc(memDc))
                        {
                            g.SmoothingMode = SmoothingMode.AntiAlias;
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            DrawGraphics(g, items, i, end, device);
                        }
                    }
                    i = end;
                }

                var bitmap = new Bitmap(width, height, PixelFormat.Format32bppRgb);
                bitmap.SetResolution((float)dpiX, (float)dpiY);
                BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                try
                {
                    int rowBytes = width * 4;
                    var row = new byte[rowBytes];
                    for (int y = 0; y < height; y++)
                    {
                        Marshal.Copy(IntPtr.Add(bits, y * rowBytes), row, 0, rowBytes);
                        Marshal.Copy(row, 0, IntPtr.Add(data.Scan0, y * data.Stride), rowBytes);
                    }
                }
                finally
                {
                    bitmap.UnlockBits(data);
                }
                return bitmap;
            }
            finally
            {
                if (oldBmp != IntPtr.Zero) NativeMethods.SelectObject(memDc, oldBmp);
                if (hbmp != IntPtr.Zero) NativeMethods.DeleteObject(hbmp);
                NativeMethods.DeleteDC(memDc);
            }
        }

        // ------------------------------------------------------------------ text (GDI)

        /// <summary>One batch of consecutive text items on the device context of <paramref name="g"/> (G1 / B7).</summary>
        private void DrawText(Graphics g, IReadOnlyList<PageItem> items, int start, int end, DeviceSpace device, bool clearType)
        {
            IntPtr hdc = g.GetHdc();
            try
            {
                DrawTextOnHdc(hdc, items, start, end, device, clearType);
            }
            finally
            {
                g.ReleaseHdc(hdc);
            }
        }

        private void DrawTextOnHdc(IntPtr hdc, IReadOnlyList<PageItem> items, int start, int end, DeviceSpace device, bool clearType)
        {
            int saved = NativeMethods.SaveDC(hdc);
            try
            {
                NativeMethods.SetTextAlign(hdc, NativeMethods.TA_BASELINE | NativeMethods.TA_LEFT);
                NativeMethods.SetBkMode(hdc, NativeMethods.TRANSPARENT);
                for (int i = start; i < end; i++)
                {
                    var item = (TextItem)items[i];
                    if (item.Text.Length > 0) DrawLine(hdc, item, device, clearType);
                }
            }
            finally
            {
                NativeMethods.RestoreDC(hdc, saved);
            }
        }

        private void DrawLine(IntPtr hdc, TextItem item, DeviceSpace device, bool clearType)
        {
            NativeMethods.SelectObject(hdc, Font(item, device, clearType));
            NativeMethods.SetTextColor(hdc, ColorRef(item.Color));
            // For 600 dpi GDI printing, pass per-glyph lpDx so glyphs land at exact Page Model positions (AD16 G1).
            // For low-DPI screen ClearType preview (B7), let GDI use its natural hinted spacing (lpDx = null)
            // to avoid 1-2 px quantization gaps between characters.
            int x;
            int[]? dx;
            if (clearType)
            {
                x = device.X(item.X);
                dx = null;
            }
            else
            {
                dx = Advances(item, device, out x);
            }
            int y = device.Y(item.Baseline);
            if (item.Clip == null)
            {
                NativeMethods.ExtTextOutW(hdc, x, y, 0, IntPtr.Zero, item.Text, (uint)item.Text.Length, dx);
                return;
            }
            var clip = new NativeMethods.RECT
            {
                Left = device.X(item.Clip.X),
                Top = device.Y(item.Clip.Y),
                Right = device.X(item.Clip.X + item.Clip.W),
                Bottom = device.Y(item.Clip.Y + item.Clip.H),
            };
            NativeMethods.ExtTextOutW(hdc, x, y, NativeMethods.ETO_CLIPPED, ref clip, item.Text, (uint)item.Text.Length, dx);
        }

        /// <summary>
        /// The glyph advances in device pixels: each glyph starts at the device pixel nearest to its exact position, so
        /// the error never exceeds half a pixel and never adds up along the line (G1).
        /// </summary>
        internal int[] Advances(TextItem item, DeviceSpace device, out int x)
        {
            double[] advances = _metrics[item.Font].Advances(item.Text, item.Size);
            var dx = new int[advances.Length];
            x = device.X(item.X);
            double position = item.X;
            int previous = x;
            for (int k = 0; k < advances.Length; k++)
            {
                position += advances[k];
                int next = device.X(position);
                dx[k] = next - previous;
                previous = next;
            }
            return dx;
        }

        private IntPtr Font(TextItem item, DeviceSpace device, bool clearType)
        {
            int em = (int)Math.Round(item.Size * device.DpiY / 72.0, MidpointRounding.AwayFromZero);
            var key = (item.Font, em, item.Underline, item.Strike, clearType);
            if (_handles.TryGetValue(key, out IntPtr handle)) return handle;
            handle = GdiFonts.Create(_fonts[item.Font], em, item.Underline, item.Strike, clearType);
            if (handle == IntPtr.Zero) throw new InvalidOperationException("CreateFont failed for " + _fonts[item.Font].Family + ".");
            _handles.Add(key, handle);
            return handle;
        }

        // ------------------------------------------------------------------ lines, boxes, images (GDI+)

        private void DrawGraphics(Graphics g, IReadOnlyList<PageItem> items, int start, int end, DeviceSpace device)
        {
            GraphicsState state = g.Save();
            try
            {
                // Scale from pt to device pixels explicitly so Graphics.FromHdc(memDc) matches zoom DPI, not monitor DPI.
                g.PageUnit = GraphicsUnit.Pixel;
                g.TranslateTransform(-device.OffsetX, -device.OffsetY);
                g.ScaleTransform((float)(device.DpiX / 72.0), (float)(device.DpiY / 72.0));
                for (int i = start; i < end; i++)
                {
                    switch (items[i])
                    {
                        case TextItem text:
                            DrawOutlines(g, text);
                            break;
                        case LineItem line:
                            using (Pen pen = Pen(line.Color, line.Width, line.Style))
                                g.DrawLine(pen, (float)line.X1, (float)line.Y1, (float)line.X2, (float)line.Y2);
                            break;
                        case RectItem rect:
                            DrawRect(g, rect);
                            break;
                        case ImageItem image:
                            DrawImage(g, image);
                            break;
                    }
                }
            }
            finally
            {
                g.Restore(state);
            }
        }

        // ------------------------------------------------------------------ text as outlines (G3, preview)

        /// <summary>
        /// One line as filled glyph outlines from the Page Model's font file: every glyph starts at x plus the advances
        /// before it, on the baseline. Outlines carry no font reference, so the metafile replays them without the font
        /// being installed, smoothed at any zoom.
        /// </summary>
        private void DrawOutlines(Graphics g, TextItem item)
        {
            if (item.Text.Length == 0) return;
            (FontFamily family, FontStyle style) = OutlineFont(item.Font);
            float em = (float)item.Size;
            float top = (float)(item.Baseline - (double)family.GetCellAscent(style) * item.Size / family.GetEmHeight(style));
            double[] advances = _metrics[item.Font].Advances(item.Text, item.Size);
            using (var path = new GraphicsPath(FillMode.Winding))
            {
                double x = item.X;
                for (int i = 0; i < item.Text.Length; i++)
                {
                    int length = char.IsHighSurrogate(item.Text[i]) && i + 1 < item.Text.Length ? 2 : 1;
                    if (item.Text[i] != ' ') path.AddString(item.Text.Substring(i, length), family, (int)style, em, new PointF((float)x, top), StringFormat.GenericTypographic);
                    for (int k = 0; k < length; k++) x += advances[i + k];
                    i += length - 1;
                }
                // Underline and strike-through at the positions of the corpus fonts' metrics (post and OS/2 tables).
                float width = (float)(x - item.X);
                if (item.Underline) path.AddRectangle(new RectangleF((float)item.X, (float)(item.Baseline + 0.106 * item.Size), width, (float)(0.073 * item.Size)));
                if (item.Strike) path.AddRectangle(new RectangleF((float)item.X, (float)(item.Baseline - 0.284 * item.Size), width, (float)(0.049 * item.Size)));

                GraphicsState state = g.Save();
                try
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    if (item.Clip != null) g.SetClip(new RectangleF((float)item.Clip.X, (float)item.Clip.Y, (float)item.Clip.W, (float)item.Clip.H), CombineMode.Intersect);
                    using (var brush = new SolidBrush(Color(item.Color)))
                        g.FillPath(brush, path);
                }
                finally
                {
                    g.Restore(state);
                }
            }
        }

        /// <summary>
        /// The GDI+ family of a Page Model font from a collection of its own file only (K3 finding 4: one collection for
        /// several files picks wrong faces).
        /// </summary>
        private (FontFamily Family, FontStyle Style) OutlineFont(string id)
        {
            if (_outlineFonts.TryGetValue(id, out var cached)) return cached;
            FontEntry font = _fonts[id];
            if (!_collections.TryGetValue(font.Path, out PrivateFontCollection? collection))
            {
                collection = new PrivateFontCollection();
                collection.AddFontFile(font.Path);
                _collections.Add(font.Path, collection);
            }
            FontFamily family = collection.Families.FirstOrDefault(f => string.Equals(f.Name, font.Family, StringComparison.OrdinalIgnoreCase)) ?? collection.Families[0];
            FontStyle style = (font.Bold ? FontStyle.Bold : FontStyle.Regular) | (font.Italic ? FontStyle.Italic : FontStyle.Regular);
            if (!family.IsStyleAvailable(style))
            {
                style = new[] { FontStyle.Regular, FontStyle.Bold, FontStyle.Italic, FontStyle.Bold | FontStyle.Italic }.FirstOrDefault(family.IsStyleAvailable);
            }
            var result = (family, style);
            _outlineFonts.Add(id, result);
            return result;
        }

        private static void DrawRect(Graphics g, RectItem rect)
        {
            if (rect.Stroke == null && rect.Fill == null) return;
            var box = new RectangleF((float)rect.X, (float)rect.Y, (float)rect.W, (float)rect.H);
            using (GraphicsPath? rounded = rect.Radius > 0 ? Rounded(box, (float)rect.Radius) : null)
            {
                if (rect.Fill != null)
                {
                    using (var brush = new SolidBrush(Color(rect.Fill)))
                    {
                        if (rounded != null) g.FillPath(brush, rounded);
                        else g.FillRectangle(brush, box);
                    }
                }
                if (rect.Stroke != null)
                {
                    using (Pen pen = Pen(rect.Stroke, rect.StrokeWidth, rect.StrokeStyle))
                    {
                        if (rounded != null) g.DrawPath(pen, rounded);
                        else g.DrawRectangle(pen, box.X, box.Y, box.Width, box.Height);
                    }
                }
            }
        }

        /// <summary>A rectangle with corners of radius <paramref name="radius"/>, like PDFsharp's rounded rectangle.</summary>
        private static GraphicsPath Rounded(RectangleF box, float radius)
        {
            float d = Math.Min(2 * radius, Math.Min(box.Width, box.Height));
            var path = new GraphicsPath();
            path.AddArc(box.X, box.Y, d, d, 180, 90);
            path.AddArc(box.Right - d, box.Y, d, d, 270, 90);
            path.AddArc(box.Right - d, box.Bottom - d, d, d, 0, 90);
            path.AddArc(box.X, box.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private void DrawImage(Graphics g, ImageItem item)
        {
            if (!_images.TryGetValue(item.Image, out Image? image))
            {
                // From a copy in memory: Image.FromFile would keep the file locked while the job lives.
                image = Image.FromStream(new MemoryStream(File.ReadAllBytes(_imageEntries[item.Image].Path)));
                _images.Add(item.Image, image);
            }
            GraphicsState state = g.Save();
            try
            {
                if (item.Clip != null) g.SetClip(new RectangleF((float)item.Clip.X, (float)item.Clip.Y, (float)item.Clip.W, (float)item.Clip.H), CombineMode.Intersect);
                g.DrawImage(image!, new RectangleF((float)item.X, (float)item.Y, (float)item.W, (float)item.H));
            }
            finally
            {
                g.Restore(state);
            }
        }

        private static Pen Pen(string color, double width, string style)
        {
            var pen = new Pen(Color(color), (float)width);
            if (style == "dash") pen.DashStyle = DashStyle.Dash;
            else if (style == "dot") pen.DashStyle = DashStyle.Dot;
            return pen;
        }

        private static Color Color(string rgb)
        {
            int value = int.Parse(rgb.Substring(1, 6), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return System.Drawing.Color.FromArgb(255, (value >> 16) & 0xFF, (value >> 8) & 0xFF, value & 0xFF);
        }

        /// <summary>A GDI COLORREF (0x00BBGGRR).</summary>
        private static uint ColorRef(string rgb)
        {
            int value = int.Parse(rgb.Substring(1, 6), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return (uint)(((value & 0xFF) << 16) | (value & 0xFF00) | ((value >> 16) & 0xFF));
        }

        public void Dispose()
        {
            foreach (IntPtr handle in _handles.Values) NativeMethods.DeleteObject(handle);
            _handles.Clear();
            foreach (Image image in _images.Values) image.Dispose();
            _images.Clear();
            _outlineFonts.Clear();
            foreach (PrivateFontCollection collection in _collections.Values) collection.Dispose();
            _collections.Clear();
        }
    }
}
