using System;
using System.Drawing;
using SimpleReports.PageModel;
using SimpleReports.Pdf;

namespace SimpleReports.WinForms
{
    /// <summary>Initial or active fit/zoom preset of the preview (B6, B7).</summary>
    public enum PreviewZoomMode
    {
        /// <summary>100 % scale (1 pt = monitor DPI / 72 px); sharp default avoiding Auto downscaling (B7).</summary>
        Zoom100 = 0,

        /// <summary>Scales the page so its width fits the available viewport width.</summary>
        PageWidth = 1,

        /// <summary>Scales the page so the whole page fits inside the viewport.</summary>
        WholePage = 2,
    }

    /// <summary>Event data passed to a host-registered <see cref="PreviewAction"/> callback.</summary>
    public sealed class PreviewActionEventArgs : EventArgs
    {
        private readonly Action<string> _saveAsPdf;

        internal PreviewActionEventArgs(PageModelDocument model, Action<string> saveAsPdf)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            _saveAsPdf = saveAsPdf ?? throw new ArgumentNullException(nameof(saveAsPdf));
        }

        /// <summary>The previewed Page Model.</summary>
        public PageModelDocument Model { get; }

        /// <summary>Writes the PDF of the previewed Page Model to <paramref name="path"/> (identical to <c>RenderPdf</c>).</summary>
        public void SaveAsPdf(string path) => _saveAsPdf(path);
    }

    /// <summary>Callback invoked when the user clicks a host-registered <see cref="PreviewAction"/>.</summary>
    public delegate void PreviewActionHandler(object sender, PreviewActionEventArgs e);

    /// <summary>A custom toolbar action that a host application can add to the preview command bar (slot #4).</summary>
    public sealed class PreviewAction
    {
        /// <summary>Creates a custom preview action with a label and click handler.</summary>
        public PreviewAction(string text, PreviewActionHandler click)
        {
            Text = text ?? throw new ArgumentNullException(nameof(text));
            Click = click ?? throw new ArgumentNullException(nameof(click));
        }

        /// <summary>Creates a custom preview action with a label, optional icon, and click handler.</summary>
        public PreviewAction(string text, Image? icon, PreviewActionHandler click)
            : this(text, click)
        {
            Icon = icon;
        }

        /// <summary>Button label shown in the command bar.</summary>
        public string Text { get; }

        /// <summary>Optional 16×16 (or DPI-scaled) button icon.</summary>
        public Image? Icon { get; }

        /// <summary>Handler invoked when the user clicks the button.</summary>
        public PreviewActionHandler Click { get; }
    }

    /// <summary>
    /// Configuration for the WinForms preview dialog and <see cref="ReportPreviewControl"/> (B6).
    /// Plain VB.NET-friendly properties with sensible defaults.
    /// </summary>
    public sealed class PreviewOptions
    {
        /// <summary>Whether printing is allowed (shows/hides the Print split-button #2). Default: true.</summary>
        public bool AllowPrint { get; set; } = true;

        /// <summary>Whether "Save as PDF…" (#3) is shown. Default: true.</summary>
        public bool AllowSavePdf { get; set; } = true;

        /// <summary>Whether in-report text search (#12, #14) is enabled. Default: true.</summary>
        public bool AllowSearch { get; set; } = true;

        /// <summary>Whether the sidebar toggle (#5) and thumbnail rail (#13) are available. Default: true.</summary>
        public bool ShowThumbnails { get; set; } = true;

        /// <summary>
        /// Whether the thumbnail rail (#13) starts expanded when the report has more than one page.
        /// Single-page reports always start collapsed unless opened by the user. Default: true.
        /// </summary>
        public bool ExpandThumbnailsOnMultiPage { get; set; } = true;

        /// <summary>Whether the compact bottom status bar (#16, #17) is visible. Default: true.</summary>
        public bool ShowStatusBar { get; set; } = true;

        /// <summary>Whether the Single/Two-Page layout toggle (#11) is visible. Default: true.</summary>
        public bool ShowPageLayoutToggle { get; set; } = true;

        /// <summary>Initial zoom mode. Default: <see cref="PreviewZoomMode.Zoom100"/> (sharp 100 % rendering, B7).</summary>
        public PreviewZoomMode InitialZoomMode { get; set; } = PreviewZoomMode.Zoom100;

        /// <summary>Optional fixed printer name: primary click prints directly to this printer without a dialog.</summary>
        public string? PrinterName { get; set; }

        /// <summary>Optional window title override. Null uses the document name.</summary>
        public string? Title { get; set; }

        /// <summary>Optional custom host actions shown in toolbar slot #4 (VB.NET-friendly array).</summary>
        public PreviewAction[] CustomActions { get; set; } = Array.Empty<PreviewAction>();

        /// <summary>
        /// Optional PDF export options used by "Save as PDF…" in the preview dialog (AD47, EI-Q10) so the saved
        /// file matches <c>Report.RenderPdf(path, options)</c> byte for byte (including PDF/A-3b and attachments).
        /// </summary>
        public PdfOptions? PdfOptions { get; set; }

        internal PreviewOptions Clone() => new PreviewOptions
        {
            AllowPrint = AllowPrint,
            AllowSavePdf = AllowSavePdf,
            AllowSearch = AllowSearch,
            ShowThumbnails = ShowThumbnails,
            ExpandThumbnailsOnMultiPage = ExpandThumbnailsOnMultiPage,
            ShowStatusBar = ShowStatusBar,
            ShowPageLayoutToggle = ShowPageLayoutToggle,
            InitialZoomMode = InitialZoomMode,
            PrinterName = PrinterName,
            Title = Title,
            CustomActions = CustomActions == null || CustomActions.Length == 0 ? Array.Empty<PreviewAction>() : (PreviewAction[])CustomActions.Clone(),
            PdfOptions = PdfOptions,
        };
    }
}
