using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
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

    /// <summary>
    /// Draws Page Model pages on a <see cref="Graphics"/> of a printer, a preview metafile or a bitmap (architecture §9.2):
    /// text with GDI <c>ExtTextOutW</c>, one advance per glyph from the font file in device pixels, rounded cumulatively,
    /// on the Page Model baseline (AD16 G1), in fonts loaded from the Page Model's files (G2); lines, boxes and images
    /// with GDI+. Hard margins are compensated with the exact device offset for both. Nothing is measured or wrapped.
    /// Use from one thread; dispose to free the fonts and images.
    /// </summary>
    internal sealed class GdiPageRenderer : IDisposable
    {
        private readonly PageModelDocument _model;
        private readonly Dictionary<string, FontEntry> _fonts = new Dictionary<string, FontEntry>(StringComparer.Ordinal);
        private readonly Dictionary<string, FontMetrics> _metrics = new Dictionary<string, FontMetrics>(StringComparer.Ordinal);
        private readonly Dictionary<(string, int, bool, bool), IntPtr> _handles = new Dictionary<(string, int, bool, bool), IntPtr>();
        private readonly Dictionary<string, ImageEntry> _imageEntries = new Dictionary<string, ImageEntry>(StringComparer.Ordinal);
        private readonly Dictionary<string, Image> _images = new Dictionary<string, Image>(StringComparer.Ordinal);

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

        /// <summary>Draws one page in its item order.</summary>
        public void DrawPage(Graphics g, Page page, DeviceSpace device)
        {
            IReadOnlyList<PageItem> items = page.Items;
            int i = 0;
            while (i < items.Count)
            {
                int end = i;
                bool text = items[i] is TextItem;
                while (end < items.Count && (items[end] is TextItem) == text) end++;
                if (text) DrawText(g, items, i, end, device);
                else DrawGraphics(g, items, i, end, device);
                i = end;
            }
        }

        // ------------------------------------------------------------------ text (GDI)

        /// <summary>One batch of consecutive text items on the device context of <paramref name="g"/> (G1).</summary>
        private void DrawText(Graphics g, IReadOnlyList<PageItem> items, int start, int end, DeviceSpace device)
        {
            IntPtr hdc = g.GetHdc();
            try
            {
                int saved = NativeMethods.SaveDC(hdc);
                try
                {
                    NativeMethods.SetTextAlign(hdc, NativeMethods.TA_BASELINE | NativeMethods.TA_LEFT);
                    NativeMethods.SetBkMode(hdc, NativeMethods.TRANSPARENT);
                    for (int i = start; i < end; i++)
                    {
                        var item = (TextItem)items[i];
                        if (item.Text.Length > 0) DrawLine(hdc, item, device);
                    }
                }
                finally
                {
                    NativeMethods.RestoreDC(hdc, saved);
                }
            }
            finally
            {
                g.ReleaseHdc(hdc);
            }
        }

        private void DrawLine(IntPtr hdc, TextItem item, DeviceSpace device)
        {
            NativeMethods.SelectObject(hdc, Font(item, device));
            NativeMethods.SetTextColor(hdc, ColorRef(item.Color));
            int[] dx = Advances(item, device, out int x);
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

        private IntPtr Font(TextItem item, DeviceSpace device)
        {
            int em = (int)Math.Round(item.Size * device.DpiY / 72.0, MidpointRounding.AwayFromZero);
            var key = (item.Font, em, item.Underline, item.Strike);
            if (_handles.TryGetValue(key, out IntPtr handle)) return handle;
            handle = GdiFonts.Create(_fonts[item.Font], em, item.Underline, item.Strike);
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
                // Page units in pt; the origin moves by the same exact device offset as the text (M-01 follow-up).
                g.PageUnit = GraphicsUnit.Point;
                g.TranslateTransform((float)(-device.OffsetX * 72.0 / device.DpiX), (float)(-device.OffsetY * 72.0 / device.DpiY));
                for (int i = start; i < end; i++)
                {
                    switch (items[i])
                    {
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
        }
    }
}
