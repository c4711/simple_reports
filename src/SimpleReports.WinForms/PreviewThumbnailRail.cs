using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using SimpleReports.PageModel;

namespace SimpleReports.WinForms
{
    /// <summary>
    /// Collapsible left thumbnail rail (#13): lazily renders miniature page previews with a Fluent blue active ring
    /// and page numbers underneath; clicking a thumbnail jumps to that page.
    /// </summary>
    internal sealed class PreviewThumbnailRail : Control
    {
        private const int HeaderHeight = 32;
        private const int ThumbWidth = 96;
        private const int SlotPadding = 12;
        private const int LabelHeight = 20;
        private const int MaxCachedThumbs = 24;

        private static readonly Color RailBackColor = Color.FromArgb(0xF9, 0xF9, 0xF9);
        private static readonly Color RailBorderColor = Color.FromArgb(0xE0, 0xE3, 0xE8);
        private static readonly Color HeaderTextColor = Color.FromArgb(0x6B, 0x72, 0x80);
        private static readonly Color ThumbBorderColor = Color.FromArgb(0xD1, 0xD5, 0xDB);
        private static readonly Color ActiveAccentColor = Color.FromArgb(0x00, 0x67, 0xC0);
        private static readonly Color ActiveHaloColor = Color.FromArgb(36, 0x00, 0x67, 0xC0);
        private static readonly Color NumberColor = Color.FromArgb(0x5C, 0x5F, 0x66);

        private readonly GdiPageRenderer _renderer;
        private readonly bool _german;
        private readonly VScrollBar _vScroll;
        private readonly List<Rectangle> _slotRects = new List<Rectangle>();
        private readonly Dictionary<int, Bitmap> _cache = new Dictionary<int, Bitmap>();
        private readonly LinkedList<int> _cacheOrder = new LinkedList<int>();
        private readonly Font _headerFont;
        private readonly Font _numFont;
        private readonly Font _numActiveFont;

        private int _activePageIndex;
        private int _contentHeight;

        public PreviewThumbnailRail(GdiPageRenderer renderer, bool german)
        {
            _renderer = renderer ?? throw new ArgumentNullException(nameof(renderer));
            _german = german;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = RailBackColor;

            _headerFont = new Font("Segoe UI", 8f, FontStyle.Bold);
            _numFont = new Font("Segoe UI", 8.5f, FontStyle.Regular);
            _numActiveFont = new Font("Segoe UI", 8.5f, FontStyle.Bold);

            _vScroll = new VScrollBar { Dock = DockStyle.Right, Visible = false };
            _vScroll.Scroll += (s, e) => Invalidate();
            _vScroll.ValueChanged += (s, e) => Invalidate();
            Controls.Add(_vScroll);

            Width = 158;
            RecalculateLayout();
        }

        public event EventHandler<int>? PageSelected;

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public int ActivePageIndex
        {
            get => _activePageIndex;
            set
            {
                if (_activePageIndex == value) return;
                _activePageIndex = value;
                EnsureVisible(_activePageIndex);
                Invalidate();
            }
        }

        private void EnsureVisible(int pageIndex)
        {
            if (!_vScroll.Visible || pageIndex < 0 || pageIndex >= _slotRects.Count) return;
            Rectangle r = _slotRects[pageIndex];
            int viewTop = _vScroll.Value;
            int viewH = Math.Max(1, ClientSize.Height - HeaderHeight);
            if (r.Top < viewTop) SetScrollValue(r.Top - SlotPadding);
            else if (r.Bottom + LabelHeight > viewTop + viewH) SetScrollValue(r.Bottom + LabelHeight - viewH + SlotPadding);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            RecalculateLayout();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_vScroll.Visible)
            {
                int delta = e.Delta > 0 ? -60 : 60;
                SetScrollValue(_vScroll.Value + delta);
                Invalidate();
            }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left || e.Y < HeaderHeight) return;
            int scrollY = _vScroll.Visible ? _vScroll.Value : 0;
            Point contentPt = new Point(e.X, e.Y - HeaderHeight + scrollY);
            for (int i = 0; i < _slotRects.Count; i++)
            {
                Rectangle hit = new Rectangle(_slotRects[i].X - 8, _slotRects[i].Y - 4, _slotRects[i].Width + 16, _slotRects[i].Height + LabelHeight + 6);
                if (hit.Contains(contentPt))
                {
                    _activePageIndex = i;
                    Invalidate();
                    PageSelected?.Invoke(this, i);
                    return;
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(RailBackColor);

            // Right hairline divider
            using (var borderPen = new Pen(RailBorderColor, 1f))
                g.DrawLine(borderPen, ClientSize.Width - 1, 0, ClientSize.Width - 1, ClientSize.Height);

            // Header
            string header = (_german ? "SEITEN (" : "PAGES (") + _renderer.Model.Pages.Count.ToString(CultureInfo.InvariantCulture) + ")";
            using (var hBrush = new SolidBrush(HeaderTextColor))
                g.DrawString(header, _headerFont, hBrush, 14f, 10f);

            if (_slotRects.Count == 0) return;

            int scrollY = _vScroll.Visible ? _vScroll.Value : 0;
            g.SetClip(new Rectangle(0, HeaderHeight, ClientSize.Width - (_vScroll.Visible ? _vScroll.Width : 0) - 1, Math.Max(0, ClientSize.Height - HeaderHeight)));

            using (var borderPen = new Pen(ThumbBorderColor, 1f))
            using (var activePen = new Pen(ActiveAccentColor, 2f))
            using (var haloPen = new Pen(ActiveHaloColor, 5f))
            using (var numBrush = new SolidBrush(NumberColor))
            using (var activeNumBrush = new SolidBrush(ActiveAccentColor))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center })
            {
                for (int i = 0; i < _slotRects.Count; i++)
                {
                    Rectangle r = _slotRects[i];
                    int dy = HeaderHeight + r.Y - scrollY;
                    if (dy + r.Height + LabelHeight < HeaderHeight || dy > ClientSize.Height) continue;

                    var dest = new Rectangle(r.X, dy, r.Width, r.Height);
                    bool active = i == _activePageIndex;
                    if (active) g.DrawRectangle(haloPen, dest.X - 1, dest.Y - 1, dest.Width + 2, dest.Height + 2);

                    Bitmap thumb = GetOrRenderThumbnail(i, dest.Width, dest.Height);
                    g.DrawImage(thumb, dest);
                    g.DrawRectangle(active ? activePen : borderPen, dest);

                    string label = (i + 1).ToString(CultureInfo.InvariantCulture);
                    g.DrawString(label, active ? _numActiveFont : _numFont, active ? activeNumBrush : numBrush,
                        new RectangleF(dest.X, dest.Bottom + 4, dest.Width, LabelHeight), sf);
                }
            }
        }

        private Bitmap GetOrRenderThumbnail(int pageIndex, int width, int height)
        {
            if (_cache.TryGetValue(pageIndex, out Bitmap? existing))
            {
                _cacheOrder.Remove(pageIndex);
                _cacheOrder.AddFirst(pageIndex);
                return existing;
            }
            Page page = _renderer.Model.Pages[pageIndex];
            // Render at 2× thumbnail resolution using outlines for clean downsampling of miniature pages.
            double dpi = Math.Max(18.0, (width * 2.0) * 72.0 / Math.Max(1.0, page.Width));
            using (Bitmap hiRes = _renderer.RenderPageBitmap(page, dpi, dpi, TextDrawing.Outlines))
            {
                var thumb = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
                using (Graphics g = Graphics.FromImage(thumb))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.DrawImage(hiRes, 0, 0, width, height);
                }
                _cache[pageIndex] = thumb;
                _cacheOrder.AddFirst(pageIndex);
                while (_cacheOrder.Count > MaxCachedThumbs)
                {
                    int oldest = _cacheOrder.Last!.Value;
                    _cacheOrder.RemoveLast();
                    if (_cache.TryGetValue(oldest, out Bitmap? oldBmp))
                    {
                        oldBmp.Dispose();
                        _cache.Remove(oldest);
                    }
                }
                return thumb;
            }
        }

        private void RecalculateLayout()
        {
            _slotRects.Clear();
            IReadOnlyList<Page> pages = _renderer.Model.Pages;
            int availW = Math.Max(ThumbWidth + 16, ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 1);
            int y = 6;
            foreach (Page page in pages)
            {
                int w = ThumbWidth;
                int h = Math.Max(48, Math.Min(160, (int)Math.Round(w * page.Height / Math.Max(1.0, page.Width), MidpointRounding.AwayFromZero)));
                int x = Math.Max(10, (availW - w) / 2);
                _slotRects.Add(new Rectangle(x, y, w, h));
                y += h + LabelHeight + SlotPadding;
            }
            _contentHeight = y;

            int viewH = Math.Max(1, ClientSize.Height - HeaderHeight);
            bool needV = _contentHeight > viewH;
            _vScroll.Visible = needV;
            if (needV)
            {
                _vScroll.Minimum = 0;
                _vScroll.Maximum = Math.Max(0, _contentHeight - 1);
                _vScroll.LargeChange = viewH;
                _vScroll.SmallChange = 40;
                SetScrollValue(_vScroll.Value);
            }
            else
            {
                _vScroll.Value = 0;
            }
        }

        private void SetScrollValue(int value)
        {
            int maxVal = Math.Max(_vScroll.Minimum, _vScroll.Maximum - _vScroll.LargeChange + 1);
            _vScroll.Value = Math.Max(_vScroll.Minimum, Math.Min(maxVal, value));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (Bitmap bmp in _cache.Values) bmp.Dispose();
                _cache.Clear();
                _cacheOrder.Clear();
                _headerFont.Dispose();
                _numFont.Dispose();
                _numActiveFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
