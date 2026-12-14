using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using SimpleReports.Diagnostics;
using SimpleReports.PageModel;
using SimpleReports.Pdf;

namespace SimpleReports.WinForms
{
    /// <summary>
    /// Reusable, embeddable Fluent-style WinForms preview control (B6, B7): command bar (#2–#12), collapsible
    /// thumbnail rail (#13), floating inline search pill (#14), direct ClearType-rendered scrollable page canvas (#15),
    /// and compact status bar with paper info &amp; zoom slider (#16–#17).
    /// </summary>
    public sealed class ReportPreviewControl : UserControl
    {
        private static readonly Color ChromeBg = Color.FromArgb(0xF3, 0xF3, 0xF3);
        private static readonly Color ToolbarBg = Color.FromArgb(0xF9, 0xF9, 0xF9);
        private static readonly Color HairlineColor = Color.FromArgb(0xE0, 0xE3, 0xE8);
        private static readonly Color PrimaryBlue = Color.FromArgb(0x00, 0x67, 0xC0);
        private static readonly Color PrimaryBlueHover = Color.FromArgb(0x19, 0x75, 0xC5);
        private static readonly Color ActiveFill = Color.FromArgb(0xE8, 0xF2, 0xFC);
        private static readonly Color ActiveBorder = Color.FromArgb(0xB4, 0xD3, 0xF2);
        private static readonly Color ActiveFg = Color.FromArgb(0x00, 0x5A, 0x9E);
        private static readonly Color ButtonBorder = Color.FromArgb(0xD6, 0xD8, 0xDC);
        private static readonly Color TextPrimary = Color.FromArgb(0x1F, 0x1F, 0x1F);
        private static readonly Color TextSecondary = Color.FromArgb(0x5C, 0x5F, 0x66);
        private static readonly Color CanvasBackdrop = Color.FromArgb(0xE2, 0xE5, 0xEA);

        private static readonly double[] ZoomSteps = { 0.25, 0.50, 0.75, 1.00, 1.25, 1.50, 2.00, 3.00, 4.00 };

        private readonly PageModelPrintDocument _document;
        private readonly bool _ownsDocument;
        private readonly PdfOptions _pdfOptions;
        private readonly PreviewOptions _options;
        private readonly bool _german;
        private readonly List<Bitmap> _ownedIcons = new List<Bitmap>();
        private readonly ToolTip _toolTip = new ToolTip();

        // Command bar controls
        private readonly Panel _toolbar;
        private readonly FlowLayoutPanel _leftGroup;
        private readonly FlowLayoutPanel _centerGroup;
        private readonly FlowLayoutPanel _rightGroup;
        private readonly Button? _printDropButton;
        private readonly Button _sidebarButton;
        private readonly Button _firstPageButton;
        private readonly Button _prevPageButton;
        private readonly TextBox _pageInput;
        private readonly Label _pageTotalLabel;
        private readonly Button _nextPageButton;
        private readonly Button _lastPageButton;
        private readonly Button _zoomOutButton;
        private readonly Button _zoomPresetButton;
        private readonly Button _zoomInButton;
        private readonly Button _fitToggleButton;
        private readonly Button _spreadToggleButton;
        private readonly Button _searchToggleButton;

        // Body & search pill
        private readonly Panel _bodyPanel;
        private readonly PreviewThumbnailRail _thumbnailRail;
        private readonly Panel _viewportHost;
        private readonly PreviewCanvas _canvas;
        private readonly Panel _searchPill;
        private readonly TextBox _searchBox;
        private readonly Label _searchCountLabel;
        private readonly Button _searchPrevButton;
        private readonly Button _searchNextButton;
        private readonly Button _searchCloseButton;

        // Status bar
        private readonly Panel _statusBar;
        private readonly Label _docInfoLabel;
        private readonly FluentZoomSlider _zoomSlider;
        private readonly Label _zoomReadoutLabel;

        private PreviewZoomMode? _activeFitMode;
        private ContextMenuStrip? _printMenu;
        private ContextMenuStrip? _zoomMenu;
        private ToolStripMenuItem? _zoomFitWidthItem;
        private ToolStripMenuItem? _zoomWholePageItem;
        private readonly List<KeyValuePair<ToolStripMenuItem, double>> _zoomStepItems = new List<KeyValuePair<ToolStripMenuItem, double>>();
        private List<PreviewSearchMatch> _searchMatches = new List<PreviewSearchMatch>();
        private int _activeMatchIndex = -1;
        private bool _thumbnailsVisible;
        private bool _searchOpen;
        private bool _updatingUi;

        /// <summary>Creates an embeddable preview control for a Page Model with default options.</summary>
        public ReportPreviewControl(PageModelDocument model, PdfOptions pdfOptions, CultureInfo culture)
            : this(model, pdfOptions, culture, new PreviewOptions())
        {
        }

        /// <summary>Creates an embeddable preview control for a Page Model with custom <see cref="PreviewOptions"/>.</summary>
        public ReportPreviewControl(PageModelDocument model, PdfOptions pdfOptions, CultureInfo culture, PreviewOptions options)
            : this(CreateVerifiedDocument(model), true, pdfOptions, culture, options)
        {
        }

        internal ReportPreviewControl(PageModelPrintDocument document, bool ownsDocument, PdfOptions pdfOptions, CultureInfo culture, PreviewOptions options)
        {
            _document = document ?? throw new ArgumentNullException(nameof(document));
            _ownsDocument = ownsDocument;
            _pdfOptions = pdfOptions ?? throw new ArgumentNullException(nameof(pdfOptions));
            if (culture == null) throw new ArgumentNullException(nameof(culture));
            _options = (options ?? new PreviewOptions()).Clone();
            _german = culture.TwoLetterISOLanguageName == "de";

            Font = new Font("Segoe UI", 9f, FontStyle.Regular);
            BackColor = ChromeBg;
            ForeColor = TextPrimary;

            // --- Status Bar (#16, #17) ---
            _statusBar = new Panel { Dock = DockStyle.Bottom, Height = 30, BackColor = ChromeBg, Visible = _options.ShowStatusBar };
            _statusBar.Paint += (s, e) => DrawTopHairline(e.Graphics, _statusBar.Width);

            _docInfoLabel = new Label
            {
                AutoSize = true,
                ForeColor = TextSecondary,
                Location = new Point(14, 7),
                Name = "srDocInfo",
            };

            var statusRight = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                Padding = new Padding(0, 3, 12, 0),
                BackColor = ChromeBg,
            };
            Button sliderMinus = CreateIconButton("zoomOut", _german ? "Verkleinern" : "Zoom out", subtle: true, size: 22);
            sliderMinus.Click += (s, e) => StepZoom(-1);
            _zoomSlider = new FluentZoomSlider { Width = 120, Height = 22, Value = 1.0, Name = "srZoomSlider" };
            _zoomSlider.ValueChanged += (s, e) =>
            {
                if (_updatingUi) return;
                _activeFitMode = null;
                ApplyZoom(_zoomSlider.Value);
            };
            Button sliderPlus = CreateIconButton("zoomIn", _german ? "Vergrößern" : "Zoom in", subtle: true, size: 22);
            sliderPlus.Click += (s, e) => StepZoom(+1);
            _zoomReadoutLabel = new Label
            {
                Width = 46,
                Height = 22,
                TextAlign = ContentAlignment.MiddleRight,
                ForeColor = TextSecondary,
                Text = "100 %",
                Name = "srZoomReadout",
            };
            statusRight.Controls.Add(sliderMinus);
            statusRight.Controls.Add(_zoomSlider);
            statusRight.Controls.Add(sliderPlus);
            statusRight.Controls.Add(_zoomReadoutLabel);
            _statusBar.Controls.Add(_docInfoLabel);
            _statusBar.Controls.Add(statusRight);

            // --- Command Bar (#2–#12) ---
            _toolbar = new Panel { Dock = DockStyle.Top, Height = 48, BackColor = ToolbarBg };
            _toolbar.Paint += (s, e) =>
            {
                DrawTopHairline(e.Graphics, _toolbar.Width);
                DrawBottomHairline(e.Graphics, _toolbar.Width, _toolbar.Height);
            };

            _leftGroup = new FlowLayoutPanel
            {
                AutoSize = true,
                WrapContents = false,
                BackColor = ToolbarBg,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
            };
            _centerGroup = new FlowLayoutPanel
            {
                AutoSize = true,
                WrapContents = false,
                BackColor = ToolbarBg,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
            };
            _rightGroup = new FlowLayoutPanel
            {
                AutoSize = true,
                WrapContents = false,
                BackColor = ToolbarBg,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
            };

            // #2 Primary Split-Button Print
            if (_options.AllowPrint)
            {
                string printText = (_german ? "Drucken" : "Print") + (_options.PrinterName == null ? "…" : "");
                var splitHost = new Panel { Height = 32, AutoSize = true, Margin = new Padding(0, 0, 6, 0), BackColor = PrimaryBlue };
                PrintButton = CreatePrimaryButton(printText, "print");
                PrintButton.Name = "srPrint";
                PrintButton.Dock = DockStyle.Left;
                PrintButton.Click += (s, e) => PrintPrimary();

                _printDropButton = new Button
                {
                    Name = "srPrintMenu",
                    Width = 24,
                    Height = 32,
                    Dock = DockStyle.Right,
                    FlatStyle = FlatStyle.Flat,
                    BackColor = PrimaryBlue,
                    ForeColor = Color.White,
                    Image = OwnIcon("chevron", 12, Color.White),
                    Cursor = Cursors.Hand,
                    TabStop = false,
                };
                _printDropButton.FlatAppearance.BorderSize = 0;
                _printDropButton.FlatAppearance.MouseOverBackColor = PrimaryBlueHover;
                _printDropButton.Click += (s, e) => ShowPrintMenu();
                _toolTip.SetToolTip(_printDropButton, _german ? "Druckoptionen (Strg+Umschalt+P)" : "Print options (Ctrl+Shift+P)");

                splitHost.Controls.Add(_printDropButton);
                splitHost.Controls.Add(PrintButton);
                splitHost.Width = PrintButton.Width + _printDropButton.Width;
                _leftGroup.Controls.Add(splitHost);
            }

            // #3 Save as PDF
            SavePdfButton = CreateSecondaryButton(_german ? "Als PDF speichern…" : "Save as PDF…", "pdf", Color.FromArgb(0xB3, 0x26, 0x1E));
            SavePdfButton.Name = "srSavePdf";
            SavePdfButton.Visible = _options.AllowSavePdf;
            SavePdfButton.Click += (s, e) => SaveAsPdfWithDialog();
            if (_options.AllowSavePdf) _leftGroup.Controls.Add(SavePdfButton);

            // #4 Optional Host-Action Slot
            foreach (PreviewAction action in _options.CustomActions)
            {
                if (action == null) continue;
                Button customBtn = CreateSecondaryButton(action.Text, null, TextPrimary);
                if (action.Icon != null)
                {
                    customBtn.Image = action.Icon;
                    customBtn.ImageAlign = ContentAlignment.MiddleLeft;
                    customBtn.TextImageRelation = TextImageRelation.ImageBeforeText;
                }
                PreviewAction captured = action;
                customBtn.Click += (s, e) => captured.Click(this, new PreviewActionEventArgs(_document.Model, SaveAsPdf));
                _leftGroup.Controls.Add(customBtn);
            }

            // #5 Sidebar Toggle
            _sidebarButton = CreateIconButton("sidebar", _german ? "Seitenübersicht ein-/ausblenden" : "Toggle pages pane", subtle: false);
            _sidebarButton.Name = "srToggleSidebar";
            _sidebarButton.Visible = _options.ShowThumbnails;
            _sidebarButton.Click += (s, e) => ToggleThumbnails();
            if (_options.ShowThumbnails)
            {
                _centerGroup.Controls.Add(_sidebarButton);
                _centerGroup.Controls.Add(CreateSeparator());
            }

            // #6 First / Prev Page
            _firstPageButton = CreateIconButton("first", _german ? "Erste Seite (Pos1)" : "First page (Home)", subtle: true, size: 28);
            _firstPageButton.Name = "srFirstPage";
            _firstPageButton.Click += (s, e) => GoToPage(1);
            _prevPageButton = CreateIconButton("prev", _german ? "Vorherige Seite (Bild↑)" : "Previous page (PgUp)", subtle: true, size: 28);
            _prevPageButton.Name = "srPrevPage";
            _prevPageButton.Click += (s, e) => GoToPage(CurrentPage - 1);

            // #7 Page Input + Total
            _pageInput = new TextBox
            {
                Name = "srPageInput",
                Width = 42,
                Height = 26,
                TextAlign = HorizontalAlignment.Center,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(4, 3, 4, 0),
                Text = "1",
            };
            _pageInput.KeyDown += OnPageInputKeyDown;
            _pageInput.Leave += (s, e) => CommitPageInput();
            _pageTotalLabel = new Label
            {
                AutoSize = true,
                ForeColor = TextSecondary,
                Margin = new Padding(0, 7, 4, 0),
                Name = "srPageTotal",
            };

            // #8 Next / Last Page
            _nextPageButton = CreateIconButton("next", _german ? "Nächste Seite (Bild↓)" : "Next page (PgDn)", subtle: true, size: 28);
            _nextPageButton.Name = "srNextPage";
            _nextPageButton.Click += (s, e) => GoToPage(CurrentPage + 1);
            _lastPageButton = CreateIconButton("last", _german ? "Letzte Seite (Ende)" : "Last page (End)", subtle: true, size: 28);
            _lastPageButton.Name = "srLastPage";
            _lastPageButton.Click += (s, e) => GoToPage(PageCount);

            _centerGroup.Controls.Add(_firstPageButton);
            _centerGroup.Controls.Add(_prevPageButton);
            _centerGroup.Controls.Add(_pageInput);
            _centerGroup.Controls.Add(_pageTotalLabel);
            _centerGroup.Controls.Add(_nextPageButton);
            _centerGroup.Controls.Add(_lastPageButton);

            // #9 Zoom Out / Preset Dropdown / Zoom In
            _zoomOutButton = CreateIconButton("zoomOut", _german ? "Verkleinern (Strg+-)" : "Zoom out (Ctrl+-)", subtle: true, size: 28);
            _zoomOutButton.Click += (s, e) => StepZoom(-1);
            _zoomPresetButton = CreateSecondaryButton("100 % ▾", null, TextPrimary);
            _zoomPresetButton.Name = "srZoomPreset";
            _zoomPresetButton.Width = 78;
            _zoomPresetButton.Margin = new Padding(2, 0, 2, 0);
            _zoomPresetButton.Click += (s, e) => ShowZoomMenu();
            _zoomInButton = CreateIconButton("zoomIn", _german ? "Vergrößern (Strg++)" : "Zoom in (Ctrl++)", subtle: true, size: 28);
            _zoomInButton.Click += (s, e) => StepZoom(+1);

            // #10 Fit Mode Quick-Toggle
            _fitToggleButton = CreateIconButton("fitWidth", _german ? "Seitenbreite / Ganze Seite" : "Page Width / Whole Page", subtle: false);
            _fitToggleButton.Name = "srFitToggle";
            _fitToggleButton.Margin = new Padding(4, 0, 4, 0);
            _fitToggleButton.Click += (s, e) => CycleFitMode();

            // #11 Two-Page Spread Toggle
            _spreadToggleButton = CreateIconButton("spread", _german ? "Einzelseite / Doppelseite" : "Single Page / Two Pages", subtle: false);
            _spreadToggleButton.Name = "srSpreadToggle";
            _spreadToggleButton.Visible = _options.ShowPageLayoutToggle;
            _spreadToggleButton.Margin = new Padding(0, 0, 4, 0);
            _spreadToggleButton.Click += (s, e) => TwoPageSpread = !TwoPageSpread;

            // #12 Search Toggle
            _searchToggleButton = CreateIconButton("search", _german ? "Im Bericht suchen (Strg+F)" : "Find in report (Ctrl+F)", subtle: false);
            _searchToggleButton.Name = "srSearchToggle";
            _searchToggleButton.Visible = _options.AllowSearch;
            _searchToggleButton.Click += (s, e) =>
            {
                if (SearchOpen) CloseSearch();
                else OpenSearch();
            };

            _rightGroup.Controls.Add(_zoomOutButton);
            _rightGroup.Controls.Add(_zoomPresetButton);
            _rightGroup.Controls.Add(_zoomInButton);
            _rightGroup.Controls.Add(_fitToggleButton);
            if (_options.ShowPageLayoutToggle) _rightGroup.Controls.Add(_spreadToggleButton);
            if (_options.AllowSearch)
            {
                _rightGroup.Controls.Add(CreateSeparator());
                _rightGroup.Controls.Add(_searchToggleButton);
            }

            _toolbar.Controls.Add(_leftGroup);
            _toolbar.Controls.Add(_centerGroup);
            _toolbar.Controls.Add(_rightGroup);
            _toolbar.Resize += (s, e) => LayoutToolbar();

            // --- Body (#13, #14, #15) ---
            _bodyPanel = new Panel { Dock = DockStyle.Fill, BackColor = CanvasBackdrop };
            _thumbnailsVisible = _options.ShowThumbnails && _options.ExpandThumbnailsOnMultiPage && _document.Model.Pages.Count > 1;
            _thumbnailRail = new PreviewThumbnailRail(_document.Renderer, _german)
            {
                Dock = DockStyle.Left,
                Name = "srThumbnails",
                Visible = _thumbnailsVisible,
            };
            _thumbnailRail.PageSelected += (s, idx) => GoToPage(idx + 1);

            _viewportHost = new Panel { Dock = DockStyle.Fill, BackColor = CanvasBackdrop };
            _canvas = new PreviewCanvas(_document.Renderer) { Dock = DockStyle.Fill, Name = "srCanvas" };
            _canvas.CurrentPageChanged += (s, e) => OnCanvasPageChanged();
            _canvas.ZoomRequested += (s, z) =>
            {
                _activeFitMode = null;
                ApplyZoom(z);
            };
            _canvas.Resize += (s, e) =>
            {
                PositionSearchPill();
                if (_activeFitMode.HasValue) ApplyZoom(_canvas.ComputeFitZoom(_activeFitMode.Value));
            };

            // #14 Floating Inline Search Pill
            _searchPill = new Panel
            {
                Name = "srSearchPill",
                Size = new Size(304, 38),
                BackColor = Color.White,
                Visible = false,
                Padding = new Padding(8, 5, 6, 5),
            };
            _searchPill.Paint += (s, e) =>
            {
                using (var pen = new Pen(Color.FromArgb(0xC8, 0xCD, 0xD5), 1f))
                    e.Graphics.DrawRectangle(pen, 0, 0, _searchPill.Width - 1, _searchPill.Height - 1);
            };
            _searchBox = new TextBox
            {
                Name = "srSearchInput",
                BorderStyle = BorderStyle.None,
                Location = new Point(10, 10),
                Width = 148,
                BackColor = Color.White,
            };
            _searchBox.TextChanged += (s, e) => Search(_searchBox.Text);
            _searchBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    if (e.Shift) FindPrevious();
                    else FindNext();
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    CloseSearch();
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                }
            };
            _searchCountLabel = new Label
            {
                Name = "srSearchCount",
                Location = new Point(162, 10),
                Size = new Size(48, 18),
                TextAlign = ContentAlignment.MiddleRight,
                ForeColor = TextSecondary,
                Text = "0 / 0",
            };
            _searchPrevButton = CreateIconButton("up", _german ? "Vorheriger Treffer (Umschalt+F3)" : "Previous match (Shift+F3)", subtle: true, size: 26);
            _searchPrevButton.Location = new Point(216, 6);
            _searchPrevButton.Click += (s, e) => FindPrevious();
            _searchNextButton = CreateIconButton("down", _german ? "Nächster Treffer (F3)" : "Next match (F3)", subtle: true, size: 26);
            _searchNextButton.Location = new Point(244, 6);
            _searchNextButton.Click += (s, e) => FindNext();
            _searchCloseButton = CreateIconButton("close", _german ? "Suche schließen (Esc)" : "Close search (Esc)", subtle: true, size: 26);
            _searchCloseButton.Location = new Point(272, 6);
            _searchCloseButton.Click += (s, e) => CloseSearch();

            _searchPill.Controls.Add(_searchBox);
            _searchPill.Controls.Add(_searchCountLabel);
            _searchPill.Controls.Add(_searchPrevButton);
            _searchPill.Controls.Add(_searchNextButton);
            _searchPill.Controls.Add(_searchCloseButton);

            _viewportHost.Controls.Add(_canvas);
            _viewportHost.Controls.Add(_searchPill);
            _searchPill.BringToFront();

            _bodyPanel.Controls.Add(_viewportHost);
            _bodyPanel.Controls.Add(_thumbnailRail);

            Controls.Add(_bodyPanel);
            Controls.Add(_toolbar);
            Controls.Add(_statusBar);

            // Empty report state (AD46)
            if (_document.Model.Pages.Count == 0)
            {
                if (PrintButton != null) PrintButton.Enabled = false;
                if (_printDropButton != null) _printDropButton.Enabled = false;
                SavePdfButton.Enabled = false;
                _sidebarButton.Enabled = false;
                _firstPageButton.Enabled = false;
                _prevPageButton.Enabled = false;
                _pageInput.Enabled = false;
                _nextPageButton.Enabled = false;
                _lastPageButton.Enabled = false;
                _zoomOutButton.Enabled = false;
                _zoomPresetButton.Enabled = false;
                _zoomInButton.Enabled = false;
                _fitToggleButton.Enabled = false;
                _spreadToggleButton.Enabled = false;
                _searchToggleButton.Enabled = false;
                _zoomSlider.Enabled = false;
                _thumbnailsVisible = false;
                _thumbnailRail.Visible = false;
                _canvas.Visible = false;

                Notice = new Label
                {
                    Name = "srNoRecords",
                    Text = _german ? "Keine Datensätze: der Bericht hat keine Seiten." : "No records: the report has no pages.",
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Font = new Font("Segoe UI", 10.5f, FontStyle.Regular),
                    ForeColor = TextSecondary,
                    BackColor = CanvasBackdrop,
                };
                _viewportHost.Controls.Add(Notice);
                Notice.BringToFront();
            }

            // Apply initial zoom mode (default: sharp 100%, B7)
            SetZoomMode(_options.InitialZoomMode);
            UpdateNavigationUi();
            UpdateToggleStyles();
            LayoutToolbar();
            PositionSearchPill();
        }

        /// <summary>The notice shown in place of the pages of a report without pages (AD46); null otherwise.</summary>
        public Label? Notice { get; }

        /// <summary>The primary print button (#2); null when printing is not allowed.</summary>
        public Button? PrintButton { get; }

        /// <summary>The "Save as PDF…" button (#3).</summary>
        public Button SavePdfButton { get; }

        /// <summary>Underlying print document for printing and test inspection.</summary>
        public PageModelPrintDocument Document => _document;

        internal ContextMenuStrip? ZoomMenu => _zoomMenu;

        internal ContextMenuStrip? PrintMenu => _printMenu;

        /// <summary>Total number of pages in the previewed Page Model.</summary>
        public int PageCount => _document.Model.Pages.Count;

        /// <summary>1-based active page number (0 when the report has no pages).</summary>
        public int CurrentPage => PageCount == 0 ? 0 : _canvas.CurrentPageIndex + 1;

        /// <summary>Current zoom factor (1.0 = 100 %).</summary>
        public double ZoomFactor => _canvas.Zoom;

        /// <summary>Active fit mode, or null when using a manual zoom percentage.</summary>
        public PreviewZoomMode? ActiveFitMode => _activeFitMode;

        /// <summary>Whether the left thumbnail rail (#13) is currently expanded.</summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool ThumbnailsVisible
        {
            get => _thumbnailsVisible;
            set
            {
                if (!_options.ShowThumbnails || PageCount == 0) return;
                _thumbnailsVisible = value;
                _thumbnailRail.Visible = value;
                UpdateToggleStyles();
            }
        }

        /// <summary>Whether the viewport shows two pages side-by-side (#11).</summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool TwoPageSpread
        {
            get => _canvas.TwoPageSpread;
            set
            {
                if (_canvas.TwoPageSpread == value) return;
                _canvas.TwoPageSpread = value;
                if (_activeFitMode.HasValue) ApplyZoom(_canvas.ComputeFitZoom(_activeFitMode.Value));
                UpdateToggleStyles();
            }
        }

        /// <summary>Whether the floating inline search pill (#14) is currently open.</summary>
        public bool SearchOpen => _searchOpen;

        /// <summary>Number of matches for the current search query.</summary>
        public int SearchMatchCount => _searchMatches.Count;

        /// <summary>1-based active match index (0 when no match is active).</summary>
        public int ActiveSearchMatch => _activeMatchIndex < 0 ? 0 : _activeMatchIndex + 1;

        /// <summary>Writes the PDF of the previewed Page Model: the exact bytes <c>RenderPdf</c> writes (T-GDI-04).</summary>
        public void SaveAsPdf(string path)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            using (var stream = new MemoryStream())
            {
                PdfRenderer.Render(_document.Model, stream, _pdfOptions);
                File.WriteAllBytes(path, stream.ToArray());
            }
        }

        /// <summary>Scrolls to the 1-based <paramref name="pageNumber"/> (clamped to <c>1..PageCount</c>).</summary>
        public void GoToPage(int pageNumber)
        {
            if (PageCount == 0) return;
            int clamped = Math.Max(1, Math.Min(PageCount, pageNumber));
            _canvas.ScrollToPage(clamped - 1);
            _thumbnailRail.ActivePageIndex = clamped - 1;
            UpdateNavigationUi();
        }

        /// <summary>Sets an explicit zoom factor (clamped to 0.25..4.0) and clears any active fit mode.</summary>
        public void SetZoom(double factor)
        {
            _activeFitMode = null;
            ApplyZoom(factor);
        }

        /// <summary>Activates a fit/zoom preset (<see cref="PreviewZoomMode.Zoom100"/>, <see cref="PreviewZoomMode.PageWidth"/>, or <see cref="PreviewZoomMode.WholePage"/>).</summary>
        public void SetZoomMode(PreviewZoomMode mode)
        {
            _activeFitMode = mode == PreviewZoomMode.Zoom100 ? (PreviewZoomMode?)null : mode;
            ApplyZoom(mode == PreviewZoomMode.Zoom100 ? 1.0 : _canvas.ComputeFitZoom(mode));
            UpdateToggleStyles();
        }

        /// <summary>Opens and focuses the floating inline search bar (#14).</summary>
        public void OpenSearch()
        {
            if (!_options.AllowSearch || PageCount == 0) return;
            _searchOpen = true;
            _searchPill.Visible = true;
            PositionSearchPill();
            _searchPill.BringToFront();
            _searchBox.Focus();
            _searchBox.SelectAll();
            UpdateToggleStyles();
        }

        /// <summary>Closes the floating inline search bar (#14) and clears match highlights.</summary>
        public void CloseSearch()
        {
            _searchOpen = false;
            _searchPill.Visible = false;
            _searchMatches.Clear();
            _activeMatchIndex = -1;
            _searchCountLabel.Text = "0 / 0";
            _canvas.SetSearchHighlights(Array.Empty<PreviewSearchMatch>(), -1);
            UpdateToggleStyles();
        }

        /// <summary>Searches all text items in the Page Model (case-insensitive substring) and highlights matches.</summary>
        public int Search(string query)
        {
            _searchMatches = new List<PreviewSearchMatch>();
            _activeMatchIndex = -1;
            if (!string.IsNullOrEmpty(query) && PageCount > 0)
            {
                IReadOnlyList<Page> pages = _document.Model.Pages;
                for (int p = 0; p < pages.Count; p++)
                {
                    foreach (PageItem item in pages[p].Items)
                    {
                        if (!(item is TextItem text) || text.Text.Length == 0) continue;
                        int idx = 0;
                        while ((idx = text.Text.IndexOf(query, idx, StringComparison.OrdinalIgnoreCase)) >= 0)
                        {
                            RectangleF rect = _document.Renderer.MeasureTextSlicePt(text, idx, query.Length);
                            _searchMatches.Add(new PreviewSearchMatch(p, rect));
                            idx += Math.Max(1, query.Length);
                        }
                    }
                }
            }
            if (_searchMatches.Count > 0) _activeMatchIndex = 0;
            UpdateSearchUi();
            return _searchMatches.Count;
        }

        /// <summary>Advances to the next search match (wrapping around).</summary>
        public void FindNext()
        {
            if (_searchMatches.Count == 0) return;
            _activeMatchIndex = (_activeMatchIndex + 1) % _searchMatches.Count;
            UpdateSearchUi();
        }

        /// <summary>Moves to the previous search match (wrapping around).</summary>
        public void FindPrevious()
        {
            if (_searchMatches.Count == 0) return;
            _activeMatchIndex = (_activeMatchIndex - 1 + _searchMatches.Count) % _searchMatches.Count;
            UpdateSearchUi();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.P) && _options.AllowPrint && PageCount > 0)
            {
                PrintPrimary();
                return true;
            }
            if (keyData == (Keys.Control | Keys.Shift | Keys.P) && _options.AllowPrint && PageCount > 0)
            {
                PrintWithDialog();
                return true;
            }
            if (keyData == (Keys.Control | Keys.S) && _options.AllowSavePdf && PageCount > 0)
            {
                SaveAsPdfWithDialog();
                return true;
            }
            if (keyData == (Keys.Control | Keys.F) && _options.AllowSearch && PageCount > 0)
            {
                OpenSearch();
                return true;
            }
            if (keyData == Keys.F3 && _searchMatches.Count > 0)
            {
                FindNext();
                return true;
            }
            if (keyData == (Keys.Shift | Keys.F3) && _searchMatches.Count > 0)
            {
                FindPrevious();
                return true;
            }
            if (keyData == Keys.Escape && SearchOpen)
            {
                CloseSearch();
                return true;
            }
            if (keyData == (Keys.Control | Keys.Oemplus) || keyData == (Keys.Control | Keys.Add))
            {
                StepZoom(+1);
                return true;
            }
            if (keyData == (Keys.Control | Keys.OemMinus) || keyData == (Keys.Control | Keys.Subtract))
            {
                StepZoom(-1);
                return true;
            }
            if (keyData == (Keys.Control | Keys.D0) || keyData == (Keys.Control | Keys.NumPad0))
            {
                SetZoomMode(PreviewZoomMode.Zoom100);
                return true;
            }
            if (!_pageInput.Focused && !_searchBox.Focused && PageCount > 0)
            {
                if (keyData == Keys.Home) { GoToPage(1); return true; }
                if (keyData == Keys.End) { GoToPage(PageCount); return true; }
                if (keyData == Keys.PageUp) { GoToPage(CurrentPage - 1); return true; }
                if (keyData == Keys.PageDown) { GoToPage(CurrentPage + 1); return true; }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void ToggleThumbnails()
        {
            ThumbnailsVisible = !ThumbnailsVisible;
            if (_activeFitMode.HasValue) ApplyZoom(_canvas.ComputeFitZoom(_activeFitMode.Value));
        }

        private void CycleFitMode()
        {
            if (_activeFitMode == PreviewZoomMode.PageWidth) SetZoomMode(PreviewZoomMode.WholePage);
            else SetZoomMode(PreviewZoomMode.PageWidth);
        }

        private void StepZoom(int direction)
        {
            if (PageCount == 0) return;
            _activeFitMode = null;
            double current = _canvas.Zoom;
            if (direction > 0)
            {
                foreach (double step in ZoomSteps)
                {
                    if (step > current + 0.01) { ApplyZoom(step); return; }
                }
                ApplyZoom(ZoomSteps[ZoomSteps.Length - 1]);
            }
            else
            {
                for (int i = ZoomSteps.Length - 1; i >= 0; i--)
                {
                    if (ZoomSteps[i] < current - 0.01) { ApplyZoom(ZoomSteps[i]); return; }
                }
                ApplyZoom(ZoomSteps[0]);
            }
        }

        private void ApplyZoom(double zoom)
        {
            double clamped = Math.Max(0.25, Math.Min(4.0, zoom));
            _canvas.SetZoom(clamped);
            _updatingUi = true;
            try
            {
                _zoomSlider.Value = clamped;
                int pct = (int)Math.Round(clamped * 100.0, MidpointRounding.AwayFromZero);
                string pctText = pct.ToString(CultureInfo.InvariantCulture) + " %";
                _zoomReadoutLabel.Text = pctText;
                _zoomPresetButton.Text = pctText + " ▾";
            }
            finally
            {
                _updatingUi = false;
            }
            UpdateToggleStyles();
        }

        private void OnCanvasPageChanged()
        {
            _thumbnailRail.ActivePageIndex = _canvas.CurrentPageIndex;
            UpdateNavigationUi();
        }

        private void UpdateNavigationUi()
        {
            _updatingUi = true;
            try
            {
                int count = PageCount;
                int cur = CurrentPage;
                _pageInput.Text = cur.ToString(CultureInfo.InvariantCulture);
                _pageTotalLabel.Text = (_german ? "von " : "of ") + count.ToString(CultureInfo.InvariantCulture);
                _firstPageButton.Enabled = count > 0 && cur > 1;
                _prevPageButton.Enabled = count > 0 && cur > 1;
                _nextPageButton.Enabled = count > 0 && cur < count;
                _lastPageButton.Enabled = count > 0 && cur < count;
                _docInfoLabel.Text = FormatDocumentInfo();
            }
            finally
            {
                _updatingUi = false;
            }
        }

        private string FormatDocumentInfo()
        {
            if (PageCount == 0) return _german ? "0 Seiten" : "0 pages";
            Page page = _document.Model.Pages[Math.Max(0, Math.Min(_canvas.CurrentPageIndex, PageCount - 1))];
            int wMm = (int)Math.Round(page.Width * 25.4 / 72.0, MidpointRounding.AwayFromZero);
            int hMm = (int)Math.Round(page.Height * 25.4 / 72.0, MidpointRounding.AwayFromZero);
            bool landscape = page.Landscape || page.Width > page.Height;
            string paper = DetectPaperName(Math.Min(wMm, hMm), Math.Max(wMm, hMm));
            string orient = landscape ? (_german ? "Querformat" : "Landscape") : (_german ? "Hochformat" : "Portrait");
            string dims = wMm.ToString(CultureInfo.InvariantCulture) + " × " + hMm.ToString(CultureInfo.InvariantCulture) + " mm";
            string pageText = (_german ? "Seite " : "Page ") + CurrentPage.ToString(CultureInfo.InvariantCulture)
                + (_german ? " von " : " of ") + PageCount.ToString(CultureInfo.InvariantCulture);
            return (paper.Length > 0 ? paper + " " : "") + orient + " (" + dims + ") · " + pageText;
        }

        private static string DetectPaperName(int shortMm, int longMm)
        {
            if (Math.Abs(shortMm - 210) <= 2 && Math.Abs(longMm - 297) <= 2) return "A4";
            if (Math.Abs(shortMm - 148) <= 2 && Math.Abs(longMm - 210) <= 2) return "A5";
            if (Math.Abs(shortMm - 297) <= 2 && Math.Abs(longMm - 420) <= 2) return "A3";
            if (Math.Abs(shortMm - 216) <= 2 && Math.Abs(longMm - 279) <= 2) return "Letter";
            return "";
        }

        private void UpdateSearchUi()
        {
            int cur = _activeMatchIndex < 0 ? 0 : _activeMatchIndex + 1;
            _searchCountLabel.Text = cur.ToString(CultureInfo.InvariantCulture) + " / " + _searchMatches.Count.ToString(CultureInfo.InvariantCulture);
            _searchPrevButton.Enabled = _searchMatches.Count > 0;
            _searchNextButton.Enabled = _searchMatches.Count > 0;
            _canvas.SetSearchHighlights(_searchMatches, _activeMatchIndex);
            UpdateNavigationUi();
        }

        private void UpdateToggleStyles()
        {
            StyleToggle(_sidebarButton, ThumbnailsVisible);
            StyleToggle(_fitToggleButton, _activeFitMode.HasValue);
            StyleToggle(_spreadToggleButton, TwoPageSpread);
            StyleToggle(_searchToggleButton, SearchOpen);
        }

        private static void StyleToggle(Button btn, bool active)
        {
            btn.BackColor = active ? ActiveFill : Color.White;
            btn.FlatAppearance.BorderColor = active ? ActiveBorder : ButtonBorder;
            btn.ForeColor = active ? ActiveFg : TextPrimary;
        }

        private void OnPageInputKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                CommitPageInput();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        }

        private void CommitPageInput()
        {
            if (_updatingUi || PageCount == 0) return;
            if (int.TryParse(_pageInput.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int page))
                GoToPage(page);
            else
                UpdateNavigationUi();
        }

        private void ShowPrintMenu()
        {
            if (_printDropButton == null) return;
            if (_printMenu == null)
            {
                _printMenu = new ContextMenuStrip();
                if (_options.PrinterName != null)
                {
                    var directItem = new ToolStripMenuItem((_german ? "Direkt drucken (" : "Print directly (") + _options.PrinterName + ")");
                    directItem.Click += (s, e) => PrintPrimary();
                    _printMenu.Items.Add(directItem);
                }
                var dialogItem = new ToolStripMenuItem(_german ? "Drucken…" : "Print…");
                dialogItem.Click += (s, e) => PrintWithDialog();
                _printMenu.Items.Add(dialogItem);
            }
            _printMenu.Show(_printDropButton, new Point(0, _printDropButton.Height));
        }

        private void ShowZoomMenu()
        {
            if (_zoomMenu == null)
            {
                _zoomMenu = new ContextMenuStrip();
                _zoomFitWidthItem = new ToolStripMenuItem(_german ? "Seitenbreite" : "Page Width");
                _zoomFitWidthItem.Click += (s, e) => SetZoomMode(PreviewZoomMode.PageWidth);
                _zoomMenu.Items.Add(_zoomFitWidthItem);

                _zoomWholePageItem = new ToolStripMenuItem(_german ? "Ganze Seite" : "Whole Page");
                _zoomWholePageItem.Click += (s, e) => SetZoomMode(PreviewZoomMode.WholePage);
                _zoomMenu.Items.Add(_zoomWholePageItem);

                _zoomMenu.Items.Add(new ToolStripSeparator());
                foreach (double step in new[] { 0.50, 0.75, 1.00, 1.25, 1.50, 2.00, 4.00 })
                {
                    double captured = step;
                    int pct = (int)Math.Round(step * 100.0, MidpointRounding.AwayFromZero);
                    var item = new ToolStripMenuItem(pct.ToString(CultureInfo.InvariantCulture) + " %");
                    item.Click += (s, e) => SetZoom(captured);
                    _zoomMenu.Items.Add(item);
                    _zoomStepItems.Add(new KeyValuePair<ToolStripMenuItem, double>(item, step));
                }
            }

            if (_zoomFitWidthItem != null) _zoomFitWidthItem.Checked = _activeFitMode == PreviewZoomMode.PageWidth;
            if (_zoomWholePageItem != null) _zoomWholePageItem.Checked = _activeFitMode == PreviewZoomMode.WholePage;
            foreach (KeyValuePair<ToolStripMenuItem, double> entry in _zoomStepItems)
            {
                entry.Key.Checked = !_activeFitMode.HasValue && Math.Abs(_canvas.Zoom - entry.Value) < 0.01;
            }

            _zoomMenu.Show(_zoomPresetButton, new Point(0, _zoomPresetButton.Height));
        }

        private void PrintPrimary()
        {
            try
            {
                if (_options.PrinterName == null) PageModelPrinter.PrintWithDialog(_document.Model, FindForm());
                else PageModelPrinter.Print(_document.Model, _options.PrinterName, 1, false, false);
            }
            catch (ReportException ex)
            {
                MessageBox.Show(FindForm(), ex.Message, FindForm()?.Text ?? _document.DocumentName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void PrintWithDialog()
        {
            try
            {
                PageModelPrinter.PrintWithDialog(_document.Model, FindForm());
            }
            catch (ReportException ex)
            {
                MessageBox.Show(FindForm(), ex.Message, FindForm()?.Text ?? _document.DocumentName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void SaveAsPdfWithDialog()
        {
            using (var dialog = new SaveFileDialog
            {
                Filter = (_german ? "PDF-Dateien" : "PDF files") + " (*.pdf)|*.pdf",
                DefaultExt = "pdf",
                AddExtension = true,
                OverwritePrompt = true,
                FileName = SafeFileName(_document.DocumentName) + ".pdf",
                Title = _german ? "Als PDF speichern" : "Save as PDF",
            })
            {
                if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
                try
                {
                    SaveAsPdf(dialog.FileName);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ReportException)
                {
                    MessageBox.Show(FindForm(), ex.Message, FindForm()?.Text ?? _document.DocumentName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void LayoutToolbar()
        {
            int w = _toolbar.ClientSize.Width;
            int y = 8;
            _leftGroup.Location = new Point(12, y);
            int rightX = Math.Max(_leftGroup.Right + 12, w - _rightGroup.Width - 12);
            _rightGroup.Location = new Point(rightX, y);
            int idealCenterX = (w - _centerGroup.Width) / 2;
            int minCenterX = _leftGroup.Right + 10;
            int maxCenterX = Math.Max(minCenterX, _rightGroup.Left - _centerGroup.Width - 10);
            _centerGroup.Location = new Point(Math.Max(minCenterX, Math.Min(maxCenterX, idealCenterX)), y);
        }

        private void PositionSearchPill()
        {
            _searchPill.Location = new Point(Math.Max(8, _viewportHost.ClientSize.Width - _searchPill.Width - 26), 10);
        }

        private Button CreatePrimaryButton(string text, string iconKind)
        {
            var btn = new Button
            {
                Text = text,
                Height = 32,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(8, 0, 10, 0),
                FlatStyle = FlatStyle.Flat,
                BackColor = PrimaryBlue,
                ForeColor = Color.White,
                Image = OwnIcon(iconKind, 16, Color.White),
                ImageAlign = ContentAlignment.MiddleLeft,
                TextImageRelation = TextImageRelation.ImageBeforeText,
                Cursor = Cursors.Hand,
                Margin = Padding.Empty,
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.FlatAppearance.MouseOverBackColor = PrimaryBlueHover;
            return btn;
        }

        private Button CreateSecondaryButton(string text, string? iconKind, Color iconColor)
        {
            var btn = new Button
            {
                Text = text,
                Height = 32,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(8, 0, 10, 0),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                ForeColor = TextPrimary,
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 6, 0),
            };
            btn.FlatAppearance.BorderColor = ButtonBorder;
            btn.FlatAppearance.BorderSize = 1;
            btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(0xF5, 0xF5, 0xF5);
            if (iconKind != null)
            {
                btn.Image = OwnIcon(iconKind, 16, iconColor);
                btn.ImageAlign = ContentAlignment.MiddleLeft;
                btn.TextImageRelation = TextImageRelation.ImageBeforeText;
            }
            return btn;
        }

        private Button CreateIconButton(string iconKind, string tooltip, bool subtle, int size = 32)
        {
            var btn = new Button
            {
                Width = size,
                Height = size,
                FlatStyle = FlatStyle.Flat,
                BackColor = subtle ? Color.Transparent : Color.White,
                Image = OwnIcon(iconKind, Math.Min(16, size - 8), TextPrimary),
                ImageAlign = ContentAlignment.MiddleCenter,
                Cursor = Cursors.Hand,
                Margin = new Padding(1, (32 - size) / 2, 1, 0),
                TabStop = false,
            };
            btn.FlatAppearance.BorderSize = subtle ? 0 : 1;
            btn.FlatAppearance.BorderColor = ButtonBorder;
            btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(0xEB, 0xEE, 0xF2);
            _toolTip.SetToolTip(btn, tooltip);
            return btn;
        }

        private static Panel CreateSeparator() => new Panel
        {
            Width = 1,
            Height = 20,
            BackColor = HairlineColor,
            Margin = new Padding(6, 6, 6, 0),
        };

        private Bitmap OwnIcon(string kind, int size, Color color)
        {
            Bitmap bmp = PreviewIcons.Create(kind, size, color);
            _ownedIcons.Add(bmp);
            return bmp;
        }

        private static void DrawTopHairline(Graphics g, int width)
        {
            using (var pen = new Pen(HairlineColor, 1f))
                g.DrawLine(pen, 0, 0, width, 0);
        }

        private static void DrawBottomHairline(Graphics g, int width, int height)
        {
            using (var pen = new Pen(HairlineColor, 1f))
                g.DrawLine(pen, 0, height - 1, width, height - 1);
        }

        private static string SafeFileName(string name)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            string safe = new string(name.Select(c => Array.IndexOf(invalid, c) >= 0 ? '_' : c).ToArray()).Trim();
            return safe.Length == 0 ? "report" : safe;
        }

        private static PageModelPrintDocument CreateVerifiedDocument(PageModelDocument model)
        {
            var doc = new PageModelPrintDocument(model);
            try
            {
                doc.Renderer.Verify();
                return doc;
            }
            catch
            {
                doc.Dispose();
                throw;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _printMenu?.Dispose();
                _printMenu = null;
                _zoomMenu?.Dispose();
                _zoomMenu = null;
                _toolTip.Dispose();
                foreach (Bitmap bmp in _ownedIcons) bmp.Dispose();
                _ownedIcons.Clear();
                if (_ownsDocument) _document.Dispose();
            }
            base.Dispose(disposing);
        }

        /// <summary>Clean Fluent-styled horizontal zoom slider (25 % – 400 %, snap detent at 100 %).</summary>
        private sealed class FluentZoomSlider : Control
        {
            private const double MinZoom = 0.25;
            private const double MaxZoom = 4.0;
            private double _value = 1.0;
            private bool _dragging;

            public FluentZoomSlider()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
                Cursor = Cursors.Hand;
            }

            public event EventHandler? ValueChanged;

            [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
            public double Value
            {
                get => _value;
                set
                {
                    double clamped = Math.Max(MinZoom, Math.Min(MaxZoom, value));
                    if (Math.Abs(clamped - _value) < 0.0005) return;
                    _value = clamped;
                    Invalidate();
                }
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (!Enabled || e.Button != MouseButtons.Left) return;
                _dragging = true;
                UpdateFromX(e.X);
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (_dragging) UpdateFromX(e.X);
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                _dragging = false;
            }

            private void UpdateFromX(int x)
            {
                int pad = 8;
                double t = Math.Max(0.0, Math.Min(1.0, (double)(x - pad) / Math.Max(1, Width - pad * 2)));
                // Logarithmic mapping so 100 % sits right in the middle (t = 0.5)
                double z = MinZoom * Math.Pow(MaxZoom / MinZoom, t);
                if (Math.Abs(z - 1.0) < 0.04) z = 1.0;
                _value = z;
                Invalidate();
                ValueChanged?.Invoke(this, EventArgs.Empty);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                int pad = 8;
                int cy = Height / 2;
                int trackW = Math.Max(1, Width - pad * 2);
                double t = Math.Log(_value / MinZoom) / Math.Log(MaxZoom / MinZoom);
                int thumbX = pad + (int)Math.Round(t * trackW, MidpointRounding.AwayFromZero);

                using (var trackPen = new Pen(Color.FromArgb(0xCF, 0xD4, 0xDC), 4f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (var fillPen = new Pen(Enabled ? PrimaryBlue : Color.FromArgb(0xB0, 0xB5, 0xBC), 4f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (var outerBrush = new SolidBrush(Enabled ? PrimaryBlue : Color.FromArgb(0xB0, 0xB5, 0xBC)))
                using (var innerBrush = new SolidBrush(Color.White))
                {
                    g.DrawLine(trackPen, pad, cy, pad + trackW, cy);
                    g.DrawLine(fillPen, pad, cy, thumbX, cy);
                    g.FillEllipse(outerBrush, thumbX - 7, cy - 7, 14, 14);
                    g.FillEllipse(innerBrush, thumbX - 3, cy - 3, 6, 6);
                }
            }
        }
    }
}
