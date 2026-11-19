using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.Pdf;
using SimpleReports.Processing;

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
        {
            FontFolders = (string[])fontFolders.Clone();
            IncludeWindowsFonts = includeWindowsFonts;
            RowLimit = rowLimit;
        }

        public IReadOnlyList<string> FontFolders { get; }
        public bool IncludeWindowsFonts { get; }
        public int RowLimit { get; }

        internal IEnumerable<string> AllFontFolders()
        {
            foreach (string folder in FontFolders) yield return folder;
            if (IncludeWindowsFonts) yield return Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        }
    }

    /// <summary>
    /// The host entry point (spec §5.1, AD1). One instance per application; thread-safe.
    /// VB: <c>Dim engine As New ReportEngine(ReportConnection.SqlServer(server, database))</c>.
    /// </summary>
    public sealed class ReportEngine
    {
        private readonly IDataProvider _provider;
        private readonly ReportProcessor _processor;

        public ReportEngine(IDataProvider dataProvider)
            : this(dataProvider, new ReportEngineOptions())
        {
        }

        public ReportEngine(IDataProvider dataProvider, ReportEngineOptions options)
        {
            _provider = dataProvider ?? throw new ArgumentNullException(nameof(dataProvider));
            Options = options ?? throw new ArgumentNullException(nameof(options));
            _processor = new ReportProcessor(new ProcessorOptions(options.AllFontFolders(), options.RowLimit));
        }

        public ReportEngineOptions Options { get; }

        /// <summary>Loads a report file. Throws <see cref="ReportException"/> if it is invalid.</summary>
        public Report Load(string path)
        {
            ReportDefinition definition = _processor.Load(path);
            return new Report(_processor, _provider, definition);
        }
    }

    /// <summary>One report with its request state (architecture §10). Use from one thread at a time.</summary>
    public sealed class Report
    {
        private readonly ReportProcessor _processor;
        private readonly IDataProvider _provider;
        private readonly ReportDefinition _definition;
        private readonly Dictionary<string, object?> _parameters = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _replacements = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private string? _recordSelection;
        private RenderResult? _cachedCount;

        internal Report(ReportProcessor processor, IDataProvider provider, ReportDefinition definition)
        {
            _processor = processor;
            _provider = provider;
            _definition = definition;
            Culture = CultureInfo.CurrentCulture;
            Diagnostics = new Diagnostic[0];
        }

        public string Name => _definition.Name;

        /// <summary>Default: the current culture when the report was loaded (Q26).</summary>
        public CultureInfo Culture { get; set; }

        /// <summary>Print date and time; null = the clock at render time (C4).</summary>
        public DateTime? Now { get; set; }

        /// <summary>Diagnostics of the last RowCount or render call (AD21).</summary>
        public Diagnostic[] Diagnostics { get; private set; }

        /// <summary>Runtime record selection in Crystal syntax (H4): null = the report's own, "" = none.</summary>
        public string? RecordSelection
        {
            get => _recordSelection;
            set
            {
                _recordSelection = value;
                _cachedCount = null;
            }
        }

        public void SetParameter(string name, object value)
        {
            if (!_definition.Parameters.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("The report has no parameter '" + name + "'.", nameof(name));
            _parameters[name] = value;
            _cachedCount = null;
        }

        /// <summary>By position, 0-based, in the order of &lt;Parameters&gt; (H5).</summary>
        public void SetParameter(int index, object value)
        {
            if (index < 0 || index >= _definition.Parameters.Count)
                throw new ArgumentOutOfRangeException(nameof(index), "The report has " + _definition.Parameters.Count.ToString(CultureInfo.InvariantCulture) + " parameters.");
            SetParameter(_definition.Parameters[index].Name, value);
        }

        /// <summary>Reads <paramref name="newName"/> wherever the report reads table <paramref name="oldName"/> (H6).</summary>
        public void ReplaceTable(string oldName, string newName)
        {
            if (!_definition.Data.Tables.Any(t => string.Equals(t.Name, oldName, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("The report reads no table '" + oldName + "'.", nameof(oldName));
            _replacements[oldName] = newName;
            _cachedCount = null;
        }

        /// <summary>Rows after the record selection; runs the data phase (H8).</summary>
        public int RowCount
        {
            get
            {
                if (_cachedCount == null)
                {
                    RenderResult result = _processor.CountRows(_definition, Request(), _provider, CancellationToken.None);
                    Diagnostics = result.Diagnostics.ToArray();
                    ThrowIfErrors(result);
                    _cachedCount = result;
                }
                return _cachedCount.RowCount;
            }
        }

        public void RenderPdf(string path)
        {
            using (var stream = new MemoryStream())
            {
                RenderPdf(stream);
                File.WriteAllBytes(path, stream.ToArray());
            }
        }

        public void RenderPdf(Stream stream)
        {
            RenderRequest request = Request();
            RenderResult result = _processor.Render(_definition, request, _provider, CancellationToken.None);
            Diagnostics = result.Diagnostics.ToArray();
            ThrowIfErrors(result);
            PdfRenderer.Render(result.PageModel!, stream, new PdfOptions(request.Now));
        }

        /// <summary>The Page Model as JSON (dev and test artifact, architecture §9.3).</summary>
        public string DumpLayout()
        {
            RenderResult result = _processor.Render(_definition, Request(), _provider, CancellationToken.None);
            Diagnostics = result.Diagnostics.ToArray();
            ThrowIfErrors(result);
            return PageModel.PageModelJsonWriter.Write(result.PageModel!);
        }

        private static void ThrowIfErrors(RenderResult result)
        {
            if (result.Diagnostics.Any(d => d.Severity == DiagnosticSeverity.Error)) throw new ReportException(result.Diagnostics);
        }

        private RenderRequest Request()
        {
            var request = new RenderRequest(Culture, Now ?? DateTime.Now) { RecordSelection = _recordSelection };
            foreach (KeyValuePair<string, object?> p in _parameters) request.Parameters[p.Key] = p.Value;
            foreach (KeyValuePair<string, string> r in _replacements) request.TableReplacements[r.Key] = r.Value;
            return request;
        }
    }
}
