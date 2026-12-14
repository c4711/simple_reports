using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using SimpleReports.PageModel;

namespace SimpleReports.WinForms
{
    /// <summary>One text search hit inside the previewed Page Model.</summary>
    internal sealed class PreviewSearchMatch
    {
        public PreviewSearchMatch(int pageIndex, RectangleF boundsPt)
        {
            PageIndex = pageIndex;
            BoundsPt = boundsPt;
        }

        public int PageIndex { get; }
        public RectangleF BoundsPt { get; }
    }

    /// <summary>
    /// Double-buffered, virtualized, continuously scrollable report page viewport (#15) that renders visible pages
    /// directly at active zoom × monitor DPI with ClearType hinted text (B7), avoiding PrintPreviewControl EMF replay.
    /// </summary>
    internal sealed class PreviewCanvas : Control
    {
        private const int PageGap = 20;
        private const int OuterMargin = 24;
        private const int MaxCachedPages = 8;

        private static readonly Color BackdropColor = Color.FromArgb(0xE2, 0xE5, 0xEA);
        private static readonly Color PageBorderColor = Color.FromArgb(0xC8, 0xCD, 0xD5);
        private static readonly Color ShadowColor = Color.FromArgb(26, 15, 23, 42);
        private static readonly Color MatchFillColor = Color.FromArgb(140, 0xFE, 0xF0, 0x8A);
        private static readonly Color MatchBorderColor = Color.FromArgb(0xCA, 0x8A, 0x04);
        private static readonly Color ActiveMatchFillColor = Color.FromArgb(185, 0xFD, 0xBA, 0x74);
        private static readonly Color ActiveMatchBorderColor = Color.FromArgb(0xC2, 0x41, 0x0C);

        private readonly GdiPageRenderer _renderer;
        private readonly VScrollBar _vScroll;
        private readonly HScrollBar _hScroll;
        private readonly Panel _corner;
        private readonly List<Rectangle> _pageRects = new List<Rectangle>();
        private readonly Dictionary<int, Bitmap> _cache = new Dictionary<int, Bitmap>();
        private readonly LinkedList<int> _cacheOrder = new LinkedList<int>();

        private double _zoom = 1.0;
        private bool _twoPageSpread;
        private int _currentPageIndex;
        private int _contentWidth;
        private int _contentHeight;
        private bool _dragging;
        private Point _dragStart;
        private Point _dragScrollOrigin;
        private IReadOnlyList<PreviewSearchMatch> _matches = Array.Empty<PreviewSearchMatch>();
        private int _activeMatchIndex = -1;

        public PreviewCanvas(GdiPageRenderer renderer)
        {
            _renderer = renderer ?? throw new ArgumentNullException(nameof(renderer));
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = BackdropColor;
            TabStop = true;

            _vScroll = new VScrollBar { Dock = DockStyle.Right, Visible = false };
            _hScroll = new HScrollBar { Dock = DockStyle.Bottom, Visible = false };
            _corner = new Panel { BackColor = BackdropColor, Visible = false };
            _vScroll.Scroll += (s, e) => OnScrolled();
            _vScroll.ValueChanged += (s, e) => OnScrolled();
            _hScroll.Scroll += (s, e) => Invalidate();
            _hScroll.ValueChanged += (s, e) => Invalidate();
            Controls.Add(_vScroll);
            Controls.Add(_hScroll);
            Controls.Add(_corner);

            RecalculateLayout(preservePage: false);
        }

        public event EventHandler? CurrentPageChanged;
        public event EventHandler<double>? ZoomRequested;

        public int PageCount => _renderer.Model.Pages.Count;
        public int CurrentPageIndex => _currentPageIndex;
        public double Zoom => _zoom;

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool TwoPageSpread
        {
            get => _twoPageSpread;
            set
            {
                if (_twoPageSpread == value) return;
                _twoPageSpread = value;
                RecalculateLayout(preservePage: true);
            }
        }

        public void SetZoom(double zoom)
        {
            double clamped = Math.Max(0.25, Math.Min(4.0, zoom));
            if (Math.Abs(clamped - _zoom) < 0.0005) return;
            _zoom = clamped;
            ClearCache();
            RecalculateLayout(preservePage: true);
        }

        public double ComputeFitZoom(PreviewZoomMode mode)
        {
            if (PageCount == 0) return 1.0;
            Page page = _renderer.Model.Pages[Math.Max(0, Math.Min(_currentPageIndex, PageCount - 1))];
            (double dpiX, double dpiY) = MonitorDpi();
            double baseW = page.Width * dpiX / 72.0;
            double baseH = page.Height * dpiY / 72.0;
            int availW = Math.Max(120, ClientSize.Width - SystemInformation.VerticalScrollBarWidth - OuterMargin * 2);
            int availH = Math.Max(120, ClientSize.Height - OuterMargin * 2);
            if (_twoPageSpread && PageCount > 1 && mode != PreviewZoomMode.Zoom100)
                baseW = baseW * 2 + PageGap;
            switch (mode)
            {
                case PreviewZoomMode.PageWidth:
                    return Math.Max(0.25, Math.Min(4.0, availW / baseW));
                case PreviewZoomMode.WholePage:
                    return Math.Max(0.25, Math.Min(4.0, Math.Min(availW / baseW, availH / baseH)));
                default:
                    return 1.0;
            }
        }

        public void ScrollToPage(int pageIndex)
        {
            if (PageCount == 0) return;
            int clamped = Math.Max(0, Math.Min(pageIndex, PageCount - 1));
            if (clamped < _pageRects.Count && _vScroll.Visible)
            {
                int targetY = Math.Max(0, _pageRects[clamped].Y - OuterMargin);
                SetScrollValue(_vScroll, targetY);
            }
            SetCurrentPage(clamped);
            Invalidate();
        }

        public void SetSearchHighlights(IReadOnlyList<PreviewSearchMatch> matches, int activeIndex)
        {
            _matches = matches ?? Array.Empty<PreviewSearchMatch>();
            _activeMatchIndex = activeIndex;
            if (activeIndex >= 0 && activeIndex < _matches.Count)
            {
                PreviewSearchMatch m = _matches[activeIndex];
                if (m.PageIndex >= 0 && m.PageIndex < _pageRects.Count)
                {
                    Rectangle pageRect = _pageRects[m.PageIndex];
                    (_, double dpiY) = EffectiveDpi();
                    int matchY = pageRect.Y + (int)Math.Round(m.BoundsPt.Y * dpiY / 72.0, MidpointRounding.AwayFromZero);
                    if (_vScroll.Visible)
                    {
                        int viewH = ViewportSize().Height;
                        if (matchY < _vScroll.Value + 40 || matchY > _vScroll.Value + viewH - 60)
                            SetScrollValue(_vScroll, Math.Max(0, matchY - viewH / 3));
                    }
                    SetCurrentPage(m.PageIndex);
                }
            }
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            RecalculateLayout(preservePage: true);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if ((ModifierKeys & Keys.Control) == Keys.Control)
            {
                double factor = e.Delta > 0 ? 1.15 : 1.0 / 1.15;
                ZoomRequested?.Invoke(this, Math.Max(0.25, Math.Min(4.0, _zoom * factor)));
                return;
            }
            if ((ModifierKeys & Keys.Shift) == Keys.Shift && _hScroll.Visible)
            {
                int step = Math.Max(40, _hScroll.SmallChange * 3);
                int delta = e.Delta > 0 ? -step : step;
                SetScrollValue(_hScroll, _hScroll.Value + delta);
                Invalidate();
                return;
            }
            if (_vScroll.Visible)
            {
                int step = Math.Max(40, _vScroll.SmallChange * 3);
                int delta = e.Delta > 0 ? -step : step;
                SetScrollValue(_vScroll, _vScroll.Value + delta);
                OnScrolled();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button == MouseButtons.Left && (_hScroll.Visible || _vScroll.Visible))
            {
                _dragging = true;
                _dragStart = e.Location;
                _dragScrollOrigin = new Point(_hScroll.Visible ? _hScroll.Value : 0, _vScroll.Visible ? _vScroll.Value : 0);
                Cursor = Cursors.Hand;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_dragging) return;
            if (_hScroll.Visible) SetScrollValue(_hScroll, _dragScrollOrigin.X - (e.X - _dragStart.X));
            if ((ModifierKeys & Keys.Shift) == Keys.Shift && _hScroll.Visible)
            {
                int step = Math.Max(40, _hScroll.SmallChange * 3);
                int delta = e.Delta > 0 ? -step : step;
                SetScrollValue(_hScroll, _hScroll.Value + delta);
                Invalidate();
                return;
            }
            if (_vScroll.Visible) SetScrollValue(_vScroll, _dragScrollOrigin.Y - (e.Y - _dragStart.Y));
            OnScrolled();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_dragging)
            {
                _dragging = false;
                Cursor = Cursors.Default;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackdropColor);
            if (PageCount == 0 || _pageRects.Count == 0) return;

            Size view = ViewportSize();
            int scrollX = _hScroll.Visible ? _hScroll.Value : 0;
            int scrollY = _vScroll.Visible ? _vScroll.Value : 0;
            var viewRect = new Rectangle(scrollX, scrollY, view.Width, view.Height);

            (double effDpiX, double effDpiY) = EffectiveDpi();

            using (var shadowBrush = new SolidBrush(ShadowColor))
            using (var borderPen = new Pen(PageBorderColor, 1f))
            using (var matchBrush = new SolidBrush(MatchFillColor))
            using (var matchPen = new Pen(MatchBorderColor, 1f))
            using (var activeMatchBrush = new SolidBrush(ActiveMatchFillColor))
            using (var activeMatchPen = new Pen(ActiveMatchBorderColor, 1.5f))
            {
                for (int i = 0; i < _pageRects.Count; i++)
                {
                    Rectangle r = _pageRects[i];
                    if (!r.IntersectsWith(viewRect)) continue;
                    var dest = new Rectangle(r.X - scrollX, r.Y - scrollY, r.Width, r.Height);

                    // Soft elevation shadow
                    g.FillRectangle(shadowBrush, dest.X + 3, dest.Y + 4, dest.Width, dest.Height);

                    // Direct ClearType bitmap rendered at exact target DPI × zoom (B7): blit 1:1 device pixels
                    // (DrawImageUnscaled scales by g.DpiX / bmp.HorizontalResolution, which cancels zoom and blurs).
                    Bitmap bmp = GetOrRenderPage(i, effDpiX, effDpiY);
                    g.DrawImage(bmp, dest, new Rectangle(0, 0, bmp.Width, bmp.Height), GraphicsUnit.Pixel);
                    g.DrawRectangle(borderPen, dest.X, dest.Y, dest.Width - 1, dest.Height - 1);

                    // Search highlights on this page
                    for (int m = 0; m < _matches.Count; m++)
                    {
                        if (_matches[m].PageIndex != i) continue;
                        RectangleF b = _matches[m].BoundsPt;
                        float hx = dest.X + (float)(b.X * effDpiX / 72.0) - 1f;
                        float hy = dest.Y + (float)(b.Y * effDpiY / 72.0) - 1f;
                        float hw = Math.Max(4f, (float)(b.Width * effDpiX / 72.0) + 2f);
                        float hh = Math.Max(8f, (float)(b.Height * effDpiY / 72.0) + 2f);
                        bool active = m == _activeMatchIndex;
                        g.FillRectangle(active ? activeMatchBrush : matchBrush, hx, hy, hw, hh);
                        g.DrawRectangle(active ? activeMatchPen : matchPen, hx, hy, hw, hh);
                    }
                }
            }
        }

        private Bitmap GetOrRenderPage(int pageIndex, double dpiX, double dpiY)
        {
            if (_cache.TryGetValue(pageIndex, out Bitmap? existing))
            {
                _cacheOrder.Remove(pageIndex);
                _cacheOrder.AddFirst(pageIndex);
                return existing;
            }
            Bitmap rendered = _renderer.RenderPageBitmap(_renderer.Model.Pages[pageIndex], dpiX, dpiY, TextDrawing.ClearType);
            _cache[pageIndex] = rendered;
            _cacheOrder.AddFirst(pageIndex);
            while (_cacheOrder.Count > MaxCachedPages)
            {
                int oldest = _cacheOrder.Last!.Value;
                _cacheOrder.RemoveLast();
                if (_cache.TryGetValue(oldest, out Bitmap? oldBmp))
                {
                    oldBmp.Dispose();
                    _cache.Remove(oldest);
                }
            }
            return rendered;
        }

        private void ClearCache()
        {
            foreach (Bitmap bmp in _cache.Values) bmp.Dispose();
            _cache.Clear();
            _cacheOrder.Clear();
        }

        private void RecalculateLayout(bool preservePage)
        {
            int anchorPage = preservePage ? _currentPageIndex : 0;
            _pageRects.Clear();
            _contentWidth = 0;
            _contentHeight = OuterMargin;

            if (PageCount == 0)
            {
                UpdateScrollBars();
                Invalidate();
                return;
            }

            (double effDpiX, double effDpiY) = EffectiveDpi();
            IReadOnlyList<Page> pages = _renderer.Model.Pages;

            // First pass: measure rows
            int cols = _twoPageSpread && pages.Count > 1 ? 2 : 1;
            var rows = new List<(int Start, int Count, int RowWidth, int RowHeight)>();
            int maxRowW = 0;
            for (int i = 0; i < pages.Count; i += cols)
            {
                int count = Math.Min(cols, pages.Count - i);
                int rowW = 0;
                int rowH = 0;
                for (int c = 0; c < count; c++)
                {
                    Page p = pages[i + c];
                    int pw = Math.Max(1, (int)Math.Round(p.Width * effDpiX / 72.0, MidpointRounding.AwayFromZero));
                    int ph = Math.Max(1, (int)Math.Round(p.Height * effDpiY / 72.0, MidpointRounding.AwayFromZero));
                    if (c > 0) rowW += PageGap;
                    rowW += pw;
                    if (ph > rowH) rowH = ph;
                }
                if (rowW > maxRowW) maxRowW = rowW;
                rows.Add((i, count, rowW, rowH));
            }

            int totalH = OuterMargin;
            foreach (var row in rows) totalH += row.RowHeight + PageGap;
            _contentHeight = totalH - PageGap + OuterMargin;
            _contentWidth = maxRowW + OuterMargin * 2;

            UpdateScrollBars();

            int layoutW = Math.Max(ViewportSize().Width, _contentWidth);
            int y = OuterMargin;
            foreach (var row in rows)
            {
                int x = Math.Max(OuterMargin, (layoutW - row.RowWidth) / 2);
                for (int c = 0; c < row.Count; c++)
                {
                    Page p = pages[row.Start + c];
                    int pw = Math.Max(1, (int)Math.Round(p.Width * effDpiX / 72.0, MidpointRounding.AwayFromZero));
                    int ph = Math.Max(1, (int)Math.Round(p.Height * effDpiY / 72.0, MidpointRounding.AwayFromZero));
                    _pageRects.Add(new Rectangle(x, y, pw, ph));
                    x += pw + PageGap;
                }
                y += row.RowHeight + PageGap;
            }

            if (preservePage && anchorPage >= 0 && anchorPage < _pageRects.Count && _vScroll.Visible)
                SetScrollValue(_vScroll, Math.Max(0, _pageRects[anchorPage].Y - OuterMargin));
            Invalidate();
        }

        private void UpdateScrollBars()
        {
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            bool needV = _contentHeight > h;
            bool needH = _contentWidth > (w - (needV ? SystemInformation.VerticalScrollBarWidth : 0));
            if (needH && !needV) needV = _contentHeight > (h - SystemInformation.HorizontalScrollBarHeight);
            if (needV && !needH) needH = _contentWidth > (w - SystemInformation.VerticalScrollBarWidth);

            int viewW = Math.Max(1, w - (needV ? SystemInformation.VerticalScrollBarWidth : 0));
            int viewH = Math.Max(1, h - (needH ? SystemInformation.HorizontalScrollBarHeight : 0));

            _vScroll.Visible = needV;
            if (needV)
            {
                _vScroll.Minimum = 0;
                _vScroll.Maximum = Math.Max(0, _contentHeight - 1);
                _vScroll.LargeChange = Math.Max(1, viewH);
                _vScroll.SmallChange = 40;
                SetScrollValue(_vScroll, _vScroll.Value);
            }
            else
            {
                _vScroll.Value = 0;
            }

            _hScroll.Visible = needH;
            if (needH)
            {
                _hScroll.Minimum = 0;
                _hScroll.Maximum = Math.Max(0, _contentWidth - 1);
                _hScroll.LargeChange = Math.Max(1, viewW);
                _hScroll.SmallChange = 40;
                SetScrollValue(_hScroll, _hScroll.Value);
            }
            else
            {
                _hScroll.Value = 0;
            }

            _corner.Visible = needV && needH;
            if (_corner.Visible)
            {
                _corner.Bounds = new Rectangle(viewW, viewH, SystemInformation.VerticalScrollBarWidth, SystemInformation.HorizontalScrollBarHeight);
                _corner.BringToFront();
            }
        }

        private void OnScrolled()
        {
            UpdateCurrentPageFromScroll();
            Invalidate();
        }

        private void UpdateCurrentPageFromScroll()
        {
            if (_pageRects.Count == 0) return;
            int scrollY = _vScroll.Visible ? _vScroll.Value : 0;
            int center = scrollY + ViewportSize().Height / 3;
            int best = _currentPageIndex;
            int bestDist = int.MaxValue;
            for (int i = 0; i < _pageRects.Count; i++)
            {
                Rectangle r = _pageRects[i];
                if (center >= r.Top && center <= r.Bottom)
                {
                    best = i;
                    break;
                }
                int dist = Math.Min(Math.Abs(center - r.Top), Math.Abs(center - r.Bottom));
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = i;
                }
            }
            SetCurrentPage(best);
        }

        private void SetCurrentPage(int index)
        {
            if (index == _currentPageIndex) return;
            _currentPageIndex = index;
            CurrentPageChanged?.Invoke(this, EventArgs.Empty);
        }

        private Size ViewportSize() => new Size(
            Math.Max(1, ClientSize.Width - (_vScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0)),
            Math.Max(1, ClientSize.Height - (_hScroll.Visible ? SystemInformation.HorizontalScrollBarHeight : 0)));

        private (double DpiX, double DpiY) MonitorDpi()
        {
            using (Graphics g = CreateGraphics())
                return (g.DpiX > 0 ? g.DpiX : 96.0, g.DpiY > 0 ? g.DpiY : 96.0);
        }

        private (double DpiX, double DpiY) EffectiveDpi()
        {
            (double dx, double dy) = MonitorDpi();
            return (dx * _zoom, dy * _zoom);
        }

        private static void SetScrollValue(ScrollBar bar, int value)
        {
            int maxVal = Math.Max(bar.Minimum, bar.Maximum - bar.LargeChange + 1);
            bar.Value = Math.Max(bar.Minimum, Math.Min(maxVal, value));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) ClearCache();
            base.Dispose(disposing);
        }
    }
}
