using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.PageModel;
using SimpleReports.Pdf;
using SimpleReports.Processing;
using SimpleReports.WinForms;

namespace SimpleReports
{
    /// <summary>Engine settings (architecture §10). Immutable.</summary>
    public sealed class ReportEngineOptions
    {
        public ReportEngineOptions()
            : this(new string[0], true, ProcessorOptions.DefaultRowLimit)
        {
        }

        /// <param name="fontFolders">Searched first, in order.</param>
        /// <param name="includeWindowsFonts">Also search %WINDIR%\Fonts after <paramref name="fontFolders"/>.</param>
        /// <param name="rowLimit">Maximum rows per report (SR3010).</param>
        public ReportEngineOptions(string[] fontFolders, bool includeWindowsFonts, int rowLimit)
            : this(fontFolders, includeWindowsFonts, rowLimit, ProcessorOptions.DefaultDefinitionCacheSize)
        {
        }

        /// <param name="fontFolders">Searched first, in order.</param>
        /// <param name="includeWindowsFonts">Also search %WINDIR%\Fonts after <paramref name="fontFolders"/>.</param>
        /// <param name="rowLimit">Maximum rows per report (SR3010).</param>
        /// <param name="definitionCacheSize">Report files whose loaded definitions are kept (AD9); 0 reads the file on every Load.</param>
        public ReportEngineOptions(string[] fontFolders, bool includeWindowsFonts, int rowLimit, int definitionCacheSize)
        {
            if (fontFolders == null) throw new ArgumentNullException(nameof(fontFolders));
            if (rowLimit <= 0) throw new ArgumentOutOfRangeException(nameof(rowLimit), "The row limit must be positive.");
            if (definitionCacheSize < 0) throw new ArgumentOutOfRangeException(nameof(definitionCacheSize), "The cache size must not be negative.");
            FontFolders = (string[])fontFolders.Clone();
            IncludeWindowsFonts = includeWindowsFonts;
            RowLimit = rowLimit;
            DefinitionCacheSize = definitionCacheSize;
        }

        public IReadOnlyList<string> FontFolders { get; }
        public bool IncludeWindowsFonts { get; }
        public int RowLimit { get; }
        public int DefinitionCacheSize { get; }

        internal IEnumerable<string> AllFontFolders()
        {
            foreach (string folder in FontFolders) yield return folder;
            if (IncludeWindowsFonts) yield return Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        }
    }

    /// <summary>
    /// The host entry point (spec §5.1, AD1). One instance per application, kept e.g. in a module; thread-safe.
    /// VB: <c>Dim engine As New ReportEngine(ReportConnection.SqlServer(server, database))</c>.
    /// </summary>
    public sealed class ReportEngine
    {
        private readonly IDataProvider? _provider;
        private readonly ReportProcessor _processor;

        /// <summary>Reports read their data through <paramref name="dataProvider"/>, e.g. a <c>ReportConnection</c> (AD10).</summary>
        public ReportEngine(IDataProvider dataProvider)
            : this(dataProvider, new ReportEngineOptions())
        {
        }

        public ReportEngine(IDataProvider dataProvider, ReportEngineOptions options)
            : this(options)
        {
            _provider = dataProvider ?? throw new ArgumentNullException(nameof(dataProvider));
        }

        /// <summary>No database: every report gets its rows from <see cref="Report.SetData(DataTable)"/>.</summary>
        public ReportEngine(ReportEngineOptions options)
        {
            Options = options ?? throw new ArgumentNullException(nameof(options));
            _processor = new ReportProcessor(new ProcessorOptions(options.AllFontFolders(), options.RowLimit, options.DefinitionCacheSize));
        }

        public ReportEngineOptions Options { get; }

        /// <summary>
        /// Loads a report file. Throws <see cref="ReportException"/> if it is invalid. A file loaded before and unchanged on
        /// disk is not read again (AD9); a changed file is.
        /// </summary>
        public Report Load(string path)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            ReportDefinition definition = _processor.Load(path, out IReadOnlyList<Diagnostic> warnings);
            return new Report(_processor, _provider, definition, warnings);
        }

        /// <summary>
        /// Everything that can be checked without data (spec C3): schema, names, layout rules, formulas, fonts and the
        /// features this version does not render yet. Never throws for report errors. Formulas are checked in the current culture.
        /// </summary>
        public ValidationResult Validate(string path)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            return _processor.Validate(path, CultureInfo.CurrentCulture);
        }
    }

    /// <summary>The result of <see cref="Report.TryRenderPdf(string)"/> (spec §5.1, Q28).</summary>
    public sealed class PdfResult
    {
        internal PdfResult(bool succeeded, int rowCount, int pageCount, Diagnostic[] diagnostics)
        {
            Succeeded = succeeded;
            RowCount = rowCount;
            PageCount = pageCount;
            Diagnostics = diagnostics;
        }

        /// <summary>True when the PDF was written; false when <see cref="Diagnostics"/> holds an error.</summary>
        public bool Succeeded { get; }

        /// <summary>Rows of the main report after the record selection (0 when the data could not be read).</summary>
        public int RowCount { get; }

        /// <summary>Pages written; 0 when the render failed.</summary>
        public int PageCount { get; }

        /// <summary>All warnings and errors of the call, as in <see cref="Report.Diagnostics"/> (AD21).</summary>
        public Diagnostic[] Diagnostics { get; }

        /// <summary>The first error's text, or null.</summary>
        public string? ErrorMessage => Diagnostics.FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error)?.ToString();
    }

    /// <summary>A parameter of a report (AD45): see <see cref="Report.Parameters"/>.</summary>
    public sealed class ReportParameter
    {
        internal ReportParameter(string name, FieldType type, bool hasDefault)
        {
            Name = name;
            Type = type;
            HasDefault = hasDefault;
        }

        public string Name { get; }

        public FieldType Type { get; }

        /// <summary>True when the report can be rendered without a value for this parameter.</summary>
        public bool HasDefault { get; }
    }

    /// <summary>
    /// One report with its request state (architecture §10). Use from one thread at a time. <see cref="RowCount"/> and
    /// the render methods share the data read for the current request; changing a parameter, the selection, a table
    /// replacement, the data, the culture or <see cref="Now"/> reads it again on the next call.
    /// </summary>
    public sealed class Report
    {
        private readonly ReportProcessor _processor;
        private readonly IDataProvider? _provider;
        private readonly ReportDefinition _definition;
        private readonly Dictionary<string, object?> _parameters = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _parameterTexts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _replacements = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, RowSource> _subreportData = new Dictionary<string, RowSource>(StringComparer.OrdinalIgnoreCase);
        private RowSource? _data;
        private string? _recordSelection;
        private CultureInfo _culture;
        private DateTime? _now;
        private PreparedReport? _prepared;
        private DateTime _preparedNow;

        internal Report(ReportProcessor processor, IDataProvider? provider, ReportDefinition definition, IReadOnlyList<Diagnostic> loadWarnings)
        {
            _processor = processor;
            _provider = provider;
            _definition = definition;
            _culture = CultureInfo.CurrentCulture;
            Diagnostics = loadWarnings.ToArray();
        }

        public string Name => _definition.Name;

        /// <summary>The host culture (Q26); a <c>culture</c> attribute in the report file takes precedence. Default: the current culture at load.</summary>
        public CultureInfo Culture
        {
            get => _culture;
            set
            {
                _culture = value ?? throw new ArgumentNullException(nameof(value));
                Invalidate();
            }
        }

        /// <summary>Print date and time (C4); null = the clock when the data is read.</summary>
        public DateTime? Now
        {
            get => _now;
            set
            {
                _now = value;
                Invalidate();
            }
        }

        /// <summary>
        /// The warnings and errors of the last <see cref="RowCount"/>, render, print or preview call (AD21); after <c>Load</c>,
        /// the load's warnings.
        /// </summary>
        public Diagnostic[] Diagnostics { get; private set; }

        /// <summary>Runtime record selection in Crystal syntax (H4): null = the report's own, "" = none.</summary>
        public string? RecordSelection
        {
            get => _recordSelection;
            set
            {
                _recordSelection = value;
                Invalidate();
            }
        }

        /// <summary>The report's parameters in the order of &lt;Parameters&gt;, which is the order of the indexes (AD45).</summary>
        public ReportParameter[] Parameters =>
            _definition.Parameters.Select(p => new ReportParameter(p.Name, p.Type, p.DefaultValue != null)).ToArray();

        public void SetParameter(string name, object value)
        {
            if (name == null) throw new ArgumentNullException(nameof(name));
            if (!_definition.Parameters.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("The report has no parameter '" + name + "'.", nameof(name));
            _parameters[name] = value;
            _parameterTexts.Remove(name);
            Invalidate();
        }

        /// <summary>By position, 0-based, in the order of &lt;Parameters&gt; (H5).</summary>
        public void SetParameter(int index, object value)
        {
            SetParameter(ParameterName(index), value);
        }

        /// <summary>
        /// A parameter value as the user typed it, by position (AD45, H5). It is converted by the parameter's declared type in
        /// <see cref="Culture"/> when the report is next run; a text that does not convert is SR1105 there. Nothing, an empty
        /// text and only blanks set no value: one set before, or the default, stays.
        /// </summary>
        public void SetParameterFromText(int index, string? text)
        {
            string name = ParameterName(index);
            if (string.IsNullOrWhiteSpace(text)) return;
            _parameterTexts[name] = text!;
            _parameters.Remove(name);
            Invalidate();
        }

        private string ParameterName(int index)
        {
            if (index < 0 || index >= _definition.Parameters.Count)
                throw new ArgumentOutOfRangeException(nameof(index), "The report has " + _definition.Parameters.Count.ToString(CultureInfo.InvariantCulture) + " parameters.");
            return _definition.Parameters[index].Name;
        }

        /// <summary>The report or one of its subreports reads a table of this name (AD45), so <see cref="ReplaceTable"/> accepts it.</summary>
        public bool HasTable(string name)
        {
            if (name == null) throw new ArgumentNullException(nameof(name));
            return AllReports().Any(r => r.Data.Tables.Any(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)));
        }

        /// <summary>Reads <paramref name="newName"/> wherever the report and its subreports read table <paramref name="oldName"/> (H6).</summary>
        public void ReplaceTable(string oldName, string newName)
        {
            if (oldName == null) throw new ArgumentNullException(nameof(oldName));
            if (newName == null) throw new ArgumentNullException(nameof(newName));
            if (!HasTable(oldName))
                throw new ArgumentException("The report reads no table '" + oldName + "'.", nameof(oldName));
            _replacements[oldName] = newName;
            Invalidate();
        }

        /// <summary>
        /// The main report's rows, supplied by the host instead of the engine's data provider (AD3, spec §5.1). Columns are
        /// named <c>alias.field</c>; or, when the table is named like a table alias, plain field names (AD34, as Crystal's
        /// <c>SetDataSource</c>). The table is read when the data phase runs: call SetData again after changing it.
        /// Subreports without <see cref="SetSubreportData(string, DataTable)"/> still read through the engine's provider.
        /// </summary>
        public void SetData(DataTable table)
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            SetData(RowSource.FromDataTable(table));
        }

        /// <summary>The main report's rows from any <see cref="RowSource"/> (objects, JSON, CSV, a data reader).</summary>
        public void SetData(RowSource rows)
        {
            _data = rows ?? throw new ArgumentNullException(nameof(rows));
            Invalidate();
        }

        /// <summary>The rows of subreport <paramref name="subreport"/> (its element name), for all its instances (AD3).</summary>
        public void SetSubreportData(string subreport, DataTable table)
        {
            if (table == null) throw new ArgumentNullException(nameof(table));
            SetSubreportData(subreport, RowSource.FromDataTable(table));
        }

        /// <summary>The rows of subreport <paramref name="subreport"/> from any <see cref="RowSource"/>.</summary>
        public void SetSubreportData(string subreport, RowSource rows)
        {
            if (subreport == null) throw new ArgumentNullException(nameof(subreport));
            if (rows == null) throw new ArgumentNullException(nameof(rows));
            if (!SubreportNames().Contains(subreport, StringComparer.OrdinalIgnoreCase))
            {
                List<string> names = SubreportNames().ToList();
                throw new ArgumentException("The report has no subreport '" + subreport + "'"
                    + (names.Count == 0 ? "." : "; its subreports are: " + string.Join(", ", names) + "."), nameof(subreport));
            }
            _subreportData[subreport] = rows;
            Invalidate();
        }

        /// <summary>Rows of the main report after the record selection (H8). Reads the data; a render after it reuses that data.</summary>
        public int RowCount
        {
            get
            {
                PreparedReport prepared = Prepare();
                Diagnostics = prepared.Diagnostics.ToArray();
                if (!prepared.Succeeded) throw new ReportException(Diagnostics);
                return prepared.RowCount;
            }
        }

        /// <summary>
        /// Renders the report to a PDF file. Throws <see cref="ReportException"/> for report errors, and SR5003 for a report
        /// without pages (suppressIfNoRecords and no records, AD46), whose older file at <paramref name="path"/> is deleted.
        /// </summary>
        public void RenderPdf(string path)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            if (Layout().Pages.Count == 0)
            {
                Delete(path);
                Pdf(null, out _);   // SR5003
            }
            byte[] pdf = Pdf(null, out _);
            Write(path, pdf);
        }

        /// <summary>
        /// Renders the report to a PDF file with explicit <paramref name="options"/> (e.g. PDF/A-3b, embedded files,
        /// Factur-X metadata, AD47). When <c>options.CreationDate</c> is <c>default</c>, the report's prepared timestamp
        /// is stamped automatically.
        /// </summary>
        public void RenderPdf(string path, PdfOptions options)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            if (options == null) throw new ArgumentNullException(nameof(options));
            ValidatePdfOptionsOrThrow(options);
            if (Layout().Pages.Count == 0)
            {
                Delete(path);
                Pdf(options, out _);   // SR5003
            }
            byte[] pdf = Pdf(options, out _);
            Write(path, pdf);
        }

        /// <summary>Renders the report as PDF into <paramref name="stream"/>. Throws <see cref="ReportException"/> for report errors.</summary>
        public void RenderPdf(Stream stream)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            byte[] pdf = Pdf(null, out _);
            stream.Write(pdf, 0, pdf.Length);
        }

        /// <summary>
        /// Renders the report as PDF into <paramref name="stream"/> with explicit <paramref name="options"/> (AD47).
        /// Throws <see cref="ReportException"/> for report or option errors.
        /// </summary>
        public void RenderPdf(Stream stream, PdfOptions options)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            if (options == null) throw new ArgumentNullException(nameof(options));
            ValidatePdfOptionsOrThrow(options);
            byte[] pdf = Pdf(options, out _);
            stream.Write(pdf, 0, pdf.Length);
        }

        /// <summary>
        /// Renders the report to a PDF file for unattended runs (spec §5.1, Q28): never throws for report errors or an
        /// output file that cannot be written (SR5002); the result says what happened.
        /// </summary>
        public PdfResult TryRenderPdf(string path)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            return Try(pdf => Write(path, pdf), () => Delete(path), null);
        }

        /// <summary>
        /// Renders the report to a PDF file with explicit <paramref name="options"/> (AD47); never throws for report,
        /// option (<c>SR5050</c>–<c>SR5055</c>), or output-file (<c>SR5002</c>) errors.
        /// </summary>
        public PdfResult TryRenderPdf(string path, PdfOptions options)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            if (options == null) throw new ArgumentNullException(nameof(options));
            return Try(pdf => Write(path, pdf), () => Delete(path), options);
        }

        /// <summary>Renders the report as PDF into <paramref name="stream"/>; never throws for report errors.</summary>
        public PdfResult TryRenderPdf(Stream stream)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            return Try(pdf => stream.Write(pdf, 0, pdf.Length), () => { }, null);
        }

        /// <summary>
        /// Renders the report as PDF into <paramref name="stream"/> with explicit <paramref name="options"/> (AD47);
        /// never throws for report or option errors.
        /// </summary>
        public PdfResult TryRenderPdf(Stream stream, PdfOptions options)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            if (options == null) throw new ArgumentNullException(nameof(options));
            return Try(pdf => stream.Write(pdf, 0, pdf.Length), () => { }, options);
        }

        /// <summary>
        /// Prints one copy, one-sided, to the named printer without any dialog (spec §6, H7): paper size and orientation
        /// from the report, text at its exact positions in the report's own fonts. Throws <see cref="ReportException"/>
        /// for report errors and for a printer that is not valid (SR5001).
        /// </summary>
        public void Print(string printerName)
        {
            Print(printerName, 1, false, false);
        }

        /// <summary>
        /// Prints to the named printer without any dialog. <paramref name="duplex"/> prints both sides (long-edge binding);
        /// false prints one side, which is what the hosts set today.
        /// </summary>
        public void Print(string printerName, int copies, bool collate, bool duplex)
        {
            Print(printerName, copies, collate, duplex, null);
        }

        /// <summary>With a file, the printer writes into it instead of printing (tests: "Microsoft Print to PDF").</summary>
        internal void Print(string printerName, int copies, bool collate, bool duplex, string? printToFile)
        {
            if (printerName == null) throw new ArgumentNullException(nameof(printerName));
            if (copies < 1 || copies > short.MaxValue) throw new ArgumentOutOfRangeException(nameof(copies), "Copies must be between 1 and 32767.");
            // The printer is checked first, so a wrong name does not run the report's queries.
            try
            {
                PageModelPrinter.CheckPrinter(printerName);
            }
            catch (ReportException ex)
            {
                Diagnostics = ex.Diagnostics.ToArray();
                throw;
            }
            PageModelDocument model = Layout();
            Output(() => PageModelPrinter.Print(model, printerName, copies, collate, duplex, printToFile));
        }

        /// <summary>
        /// Shows the Windows print dialog (printer, copies, pages) and prints when the user confirms, like the print
        /// button of the Crystal viewer (AD34). Nothing is printed when the user cancels.
        /// </summary>
        public void Print()
        {
            PageModelDocument model = Layout();
            Output(() => PageModelPrinter.PrintWithDialog(model, null));
        }

        /// <summary>
        /// Shows the modal preview (spec §6): zoom, page navigation, a print button that opens the print dialog, and
        /// "Save as PDF", which writes what <see cref="RenderPdf(string)"/> writes.
        /// </summary>
        public void ShowPreview()
        {
            ShowPreview(null, true);
        }

        /// <summary>The preview; <paramref name="allowPrint"/> false hides its print button (AD34).</summary>
        public void ShowPreview(bool allowPrint)
        {
            ShowPreview(null, allowPrint);
        }

        /// <summary>The preview as a modal dialog of <paramref name="owner"/>.</summary>
        public void ShowPreview(IWin32Window owner)
        {
            ShowPreview(owner, true);
        }

        /// <summary>The preview as a modal dialog of <paramref name="owner"/>; <paramref name="allowPrint"/> false hides its print button.</summary>
        public void ShowPreview(IWin32Window? owner, bool allowPrint)
        {
            PageModelDocument model = Layout();
            Output(() => PageModelPrinter.ShowPreview(model, new PdfOptions(_preparedNow), allowPrint, owner, _culture));
        }

        /// <summary>
        /// The preview whose print button prints one copy, one-sided, to <paramref name="printerName"/> without a dialog, as
        /// <see cref="Print(string)"/> does. The printer is checked when the button is used, so the preview also opens when it
        /// is not reachable.
        /// </summary>
        public void ShowPreview(IWin32Window? owner, string printerName)
        {
            if (printerName == null) throw new ArgumentNullException(nameof(printerName));
            PageModelDocument model = Layout();
            Output(() => PageModelPrinter.ShowPreview(model, new PdfOptions(_preparedNow), printerName, owner, _culture));
        }

        /// <summary>
        /// Shows the modal Fluent preview configured with <paramref name="options"/> (B6, B7): initial zoom mode,
        /// thumbnail rail, search, custom host toolbar actions, and optional fixed printer.
        /// </summary>
        public void ShowPreview(IWin32Window? owner, PreviewOptions options)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            if (options.PdfOptions != null) ValidatePdfOptionsOrThrow(options.PdfOptions);
            PageModelDocument model = Layout();
            Output(() => PageModelPrinter.ShowPreview(model, ResolvePdfOptions(options.PdfOptions), options, owner, _culture));
        }

        /// <summary>The preview dialog of the current request, not shown (tests).</summary>
        internal PageModelPreviewDialog CreatePreview(bool allowPrint, string? printerName = null)
        {
            PageModelDocument model = Layout();
            PageModelPreviewDialog? dialog = null;
            Output(() => dialog = PageModelPrinter.CreatePreview(model, new PdfOptions(_preparedNow), allowPrint, _culture, printerName));
            return dialog!;
        }

        /// <summary>The preview dialog of the current request with custom options, not shown (tests).</summary>
        internal PageModelPreviewDialog CreatePreview(PreviewOptions options)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            if (options.PdfOptions != null) ValidatePdfOptionsOrThrow(options.PdfOptions);
            PageModelDocument model = Layout();
            PageModelPreviewDialog? dialog = null;
            Output(() => dialog = PageModelPrinter.CreatePreview(model, ResolvePdfOptions(options.PdfOptions), _culture, options));
            return dialog!;
        }

        /// <summary>The Page Model as JSON (dev and test artifact, architecture §9.3).</summary>
        public string DumpLayout() => PageModelJsonWriter.Write(Layout());

        // ------------------------------------------------------------------ internals

        /// <param name="none">What to do when the report has no pages (AD46): delete an older file.</param>
        private PdfResult Try(Action<byte[]> write, Action none, PdfOptions? options)
        {
            try
            {
                if (options != null) ValidatePdfOptionsOrThrow(options);
                if (Layout().Pages.Count == 0)
                {
                    none();
                    return new PdfResult(true, _prepared?.RowCount ?? 0, 0, Diagnostics);
                }
                byte[] pdf = Pdf(options, out int pages);
                write(pdf);
                return new PdfResult(true, _prepared?.RowCount ?? 0, pages, Diagnostics);
            }
            catch (ReportException)
            {
                return new PdfResult(false, _prepared?.RowCount ?? 0, 0, Diagnostics);
            }
        }

        private void ValidatePdfOptionsOrThrow(PdfOptions options)
        {
            Diagnostic[] errors = PdfRenderer.ValidateOptions(options);
            if (errors.Length > 0)
            {
                Diagnostics = errors;
                throw new ReportException(Diagnostics);
            }
        }

        private PdfOptions ResolvePdfOptions(PdfOptions? options)
        {
            if (options == null) return new PdfOptions(_preparedNow);
            return options.CreationDate == default(DateTime) ? options.WithCreationDate(_preparedNow) : options;
        }

        /// <summary>Runs a print or preview step; its errors join the layout's diagnostics (AD21).</summary>
        private void Output(Action output)
        {
            try
            {
                output();
            }
            catch (ReportException ex)
            {
                Diagnostics = Diagnostics.Concat(ex.Diagnostics).ToArray();
                throw new ReportException(Diagnostics);
            }
        }

        private byte[] Pdf(PdfOptions? options, out int pages)
        {
            PageModelDocument model = Layout();
            pages = model.Pages.Count;
            try
            {
                using (var stream = new MemoryStream())
                {
                    PdfRenderer.Render(model, stream, ResolvePdfOptions(options));
                    return stream.ToArray();
                }
            }
            catch (ReportException ex)
            {
                Diagnostics = Diagnostics.Concat(ex.Diagnostics).ToArray();
                throw new ReportException(Diagnostics);
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                Diagnostics = Diagnostics.Concat(new[]
                {
                    new Diagnostic(DiagnosticCodes.Internal, DiagnosticSeverity.Error, "Unexpected error while writing the PDF (a bug in SimpleReports): " + ex.GetType().Name + ": " + ex.Message, SourceLocation.None),
                }).ToArray();
                throw new ReportException(Diagnostics);
            }
        }

        /// <summary>Deletes an older output file, so that it is not taken for this result (AD46); SR5002 when it cannot be deleted.</summary>
        private void Delete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException || ex is ArgumentException)
            {
                Diagnostics = Diagnostics.Concat(new[]
                {
                    new Diagnostic(DiagnosticCodes.OutputNotWritable, DiagnosticSeverity.Error, "Cannot delete the older " + path + " of a report without pages: " + ex.Message, SourceLocation.None),
                }).ToArray();
                throw new ReportException(Diagnostics);
            }
        }

        private void Write(string path, byte[] pdf)
        {
            try
            {
                File.WriteAllBytes(path, pdf);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException || ex is ArgumentException)
            {
                Diagnostics = Diagnostics.Concat(new[]
                {
                    new Diagnostic(DiagnosticCodes.OutputNotWritable, DiagnosticSeverity.Error, "Cannot write " + path + ": " + ex.Message, SourceLocation.None),
                }).ToArray();
                throw new ReportException(Diagnostics);
            }
        }

        /// <summary>The Page Model of the current request; sets <see cref="Diagnostics"/>, throws <see cref="ReportException"/> on errors.</summary>
        private PageModelDocument Layout()
        {
            PreparedReport prepared = Prepare();
            RenderResult result = _processor.Render(prepared, CancellationToken.None);
            Diagnostics = result.Diagnostics.ToArray();
            if (result.PageModel == null) throw new ReportException(Diagnostics);
            return result.PageModel;
        }

        private PreparedReport Prepare()
        {
            if (_prepared != null) return _prepared;
            DateTime now = _now ?? DateTime.Now;
            var request = new RenderRequest(_culture, now) { RecordSelection = _recordSelection };
            foreach (KeyValuePair<string, object?> p in _parameters) request.Parameters[p.Key] = p.Value;
            foreach (KeyValuePair<string, string> p in _parameterTexts) request.ParameterTexts[p.Key] = p.Value;
            foreach (KeyValuePair<string, string> r in _replacements) request.TableReplacements[r.Key] = r.Value;

            // Host rows replace the engine's provider for the report they are set for; the other subreports keep
            // reading through the engine's provider, never through the main report's host rows.
            IDataProvider main = _data != null ? new InMemoryDataProvider(_data) : _provider ?? new NoDataProvider(null);
            foreach (string name in SubreportNames())
            {
                if (_subreportData.TryGetValue(name, out RowSource? rows)) request.SubreportProviders[name] = new InMemoryDataProvider(rows);
                else if (_data != null || _provider == null) request.SubreportProviders[name] = _provider ?? new NoDataProvider(name);
            }

            _prepared = _processor.Prepare(_definition, request, main, CancellationToken.None);
            _preparedNow = now;
            return _prepared;
        }

        private void Invalidate() => _prepared = null;

        private IEnumerable<ReportDefinition> AllReports()
        {
            yield return _definition;
            foreach (SectionDefinition section in _definition.Sections)
                foreach (SubreportElement subreport in section.Elements.OfType<SubreportElement>())
                    yield return subreport.Report;
        }

        private IEnumerable<string> SubreportNames() =>
            _definition.Sections.SelectMany(s => s.Elements.OfType<SubreportElement>()).Select(e => e.Name).Where(n => n != null).Select(n => n!).Distinct(StringComparer.OrdinalIgnoreCase);

        /// <summary>Stands for a missing data source: an engine without a provider and no host rows (SR3004).</summary>
        private sealed class NoDataProvider : IDataProvider
        {
            private readonly string? _subreport;

            public NoDataProvider(string? subreport)
            {
                _subreport = subreport;
            }

            public FetchResult Fetch(DataRequest request, CancellationToken cancellationToken)
            {
                // A report without fields reads nothing and prints its sections once.
                if (request.Fields.Count == 0) return new FetchResult(new RowSet(request.Fields, new List<Value[]>()), Array.Empty<int>());
                string what = _subreport == null ? "The report" : "Subreport '" + _subreport + "'";
                string set = _subreport == null ? "Report.SetData" : "Report.SetSubreportData(\"" + _subreport + "\", …)";
                throw new ReportException(new[]
                {
                    new Diagnostic(DiagnosticCodes.NoDataSource, DiagnosticSeverity.Error,
                        what + " reads data, but the engine was created without a data provider and no rows were set. "
                        + "Call " + set + ", or create the engine with a ReportConnection.", SourceLocation.None),
                });
            }
        }
    }
}
