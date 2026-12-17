using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.Engine;
using SimpleReports.Fonts;
using SimpleReports.Layout;
using SimpleReports.PageModel;

namespace SimpleReports.Processing
{
    public sealed class ProcessorOptions
    {
        public const int DefaultRowLimit = DataRequest.DefaultRowLimit;

        /// <summary>Report files whose definitions are kept (AD9); the hosts use a few dozen reports.</summary>
        public const int DefaultDefinitionCacheSize = 64;

        public ProcessorOptions(IEnumerable<string> fontFolders)
            : this(fontFolders, DefaultRowLimit)
        {
        }

        public ProcessorOptions(IEnumerable<string> fontFolders, int rowLimit)
            : this(fontFolders, rowLimit, DefaultDefinitionCacheSize)
        {
        }

        public ProcessorOptions(IEnumerable<string> fontFolders, int rowLimit, int definitionCacheSize)
        {
            if (definitionCacheSize < 0) throw new ArgumentOutOfRangeException(nameof(definitionCacheSize));
            FontFolders = new List<string>(fontFolders);
            RowLimit = rowLimit;
            DefinitionCacheSize = definitionCacheSize;
        }

        /// <summary>Searched in order; the first match wins (spec §6).</summary>
        public IReadOnlyList<string> FontFolders { get; }

        public int RowLimit { get; }

        /// <summary>The number of report files whose definitions <see cref="ReportProcessor.Load(string)"/> keeps (AD9); 0 = no cache.</summary>
        public int DefinitionCacheSize { get; }
    }

    /// <summary>
    /// The data phase of one request (architecture §3.1, phase 1): the main report's rows after the selection, ready to be
    /// laid out. <c>RowCount</c> and the renders of one facade <c>Report</c> share it until the request changes
    /// (architecture §10). Use from one thread at a time.
    /// </summary>
    public sealed class PreparedReport
    {
        internal PreparedReport(ReportDefinition definition, ReportRun? run, IReadOnlyList<Diagnostic> diagnostics)
        {
            Definition = definition;
            Run = run;
            Diagnostics = diagnostics;
        }

        public ReportDefinition Definition { get; }

        /// <summary>Rows of the main report after the record selection (H8); 0 when the data phase failed.</summary>
        public int RowCount => Run?.Rows.Count ?? 0;

        /// <summary>The diagnostics of the data phase.</summary>
        public IReadOnlyList<Diagnostic> Diagnostics { get; }

        /// <summary>False when the data phase failed; <see cref="Diagnostics"/> says why.</summary>
        public bool Succeeded => Run != null;

        internal ReportRun? Run { get; }

        /// <summary>The request's <see cref="RenderRequest.ElementFrames"/>.</summary>
        internal bool ElementFrames { get; set; }

        /// <summary>The section instance stream, made by the first render (it also fetches the subreports' data).</summary>
        internal List<SectionInstance>? Bands { get; set; }

        internal IReadOnlyList<Diagnostic> BandDiagnostics { get; set; } = Array.Empty<Diagnostic>();
    }

    /// <summary>The result of <see cref="ReportProcessor.Validate"/>.</summary>
    public sealed class ValidationResult
    {
        public ValidationResult(ReportDefinition? definition, IReadOnlyList<Diagnostic> diagnostics)
        {
            Definition = definition;
            Diagnostics = diagnostics;
        }

        /// <summary>Null when <see cref="Diagnostics"/> contains errors.</summary>
        public ReportDefinition? Definition { get; }

        public IReadOnlyList<Diagnostic> Diagnostics { get; }

        public bool IsValid => Diagnostics.All(d => d.Severity != DiagnosticSeverity.Error);
    }

    /// <summary>
    /// Runs the pipeline: load → compile → data phase → layout → Page Model (AD14). The facade,
    /// the CLI and the tests all call it. Thread-safe; per-render state lives in the call.
    /// </summary>
    public sealed class ReportProcessor
    {
        private readonly ProcessorOptions _options;
        private readonly FontResolver _fonts;
        private readonly ConcurrentDictionary<string, CachedDefinition> _definitions = new ConcurrentDictionary<string, CachedDefinition>(StringComparer.OrdinalIgnoreCase);
        private long _uses;

        public ReportProcessor(ProcessorOptions options)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
            _fonts = new FontResolver(options.FontFolders);
        }

        public ProcessorOptions Options => _options;

        /// <summary>Loads a report file and checks its structure and layout rules. Throws <see cref="ReportException"/> on errors.</summary>
        public ReportDefinition Load(string path) => Load(path, out _);

        /// <summary>
        /// Loads a report file and checks its structure and layout rules. Throws <see cref="ReportException"/> on errors;
        /// <paramref name="warnings"/> are the load's warnings (overlaps, elements beyond the printable width).
        /// A file loaded before and unchanged on disk (same last-write time and length) is not read again (AD9, T-API-04):
        /// the same immutable definition is returned.
        /// </summary>
        public ReportDefinition Load(string path, out IReadOnlyList<Diagnostic> warnings)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            string fullPath = Path.GetFullPath(path);
            var info = new FileInfo(fullPath);
            bool cacheable = _options.DefinitionCacheSize > 0 && info.Exists;
            long time = cacheable ? info.LastWriteTimeUtc.Ticks : 0;
            long length = cacheable ? info.Length : 0;
            if (cacheable && _definitions.TryGetValue(fullPath, out CachedDefinition? cached) && cached.Time == time && cached.Length == length)
            {
                cached.LastUse = Interlocked.Increment(ref _uses);
                warnings = cached.Warnings;
                return cached.Definition;
            }

            var diagnostics = new DiagnosticBag();
            ReportDefinition? definition = ReportReader.Load(path, diagnostics);
            if (definition != null) ReportValidator.Validate(definition, diagnostics);
            diagnostics.ThrowIfErrors();
            warnings = diagnostics.Items.ToArray();

            if (cacheable)
            {
                _definitions[fullPath] = new CachedDefinition(definition!, warnings, time, length) { LastUse = Interlocked.Increment(ref _uses) };
                // Over the limit: forget the least recently used files.
                while (_definitions.Count > _options.DefinitionCacheSize)
                {
                    string oldest = _definitions.OrderBy(p => p.Value.LastUse).First().Key;
                    _definitions.TryRemove(oldest, out _);
                }
            }
            return definition!;
        }

        private sealed class CachedDefinition
        {
            public CachedDefinition(ReportDefinition definition, IReadOnlyList<Diagnostic> warnings, long time, long length)
            {
                Definition = definition;
                Warnings = warnings;
                Time = time;
                Length = length;
            }

            public ReportDefinition Definition { get; }
            public IReadOnlyList<Diagnostic> Warnings { get; }
            public long Time { get; }
            public long Length { get; }
            public long LastUse { get; set; }
        }

        /// <summary>
        /// Everything that can be checked without data (spec C3, <c>sr validate</c>): the schema, names and
        /// references, layout rules, every formula of the report and its subreports, the fonts, and the
        /// features this engine version does not render yet (as warnings). Never throws for report errors.
        /// </summary>
        public ValidationResult Validate(string path, CultureInfo culture)
        {
            var diagnostics = new DiagnosticBag();
            ReportDefinition? definition = null;
            Guard<object>(diagnostics, () =>
            {
                definition = ReportReader.LoadForValidation(path, diagnostics);
                if (definition == null) return null;
                ReportValidator.Validate(definition, diagnostics);
                ReportRun.Check(definition, culture, diagnostics);
                CheckFonts(definition, diagnostics);
                Capabilities.Check(definition, diagnostics, DiagnosticSeverity.Warning);
                return null;
            });
            return new ValidationResult(diagnostics.HasErrors ? null : definition, diagnostics.Items);
        }

        private void CheckFonts(ReportDefinition definition, DiagnosticBag diagnostics)
        {
            var seen = new HashSet<(string, bool, bool)>();
            foreach (TextBoxElement element in TextElements(definition))
            {
                TextStyle style = element.Style;
                if (seen.Add((style.Font.ToLowerInvariant(), style.Bold, style.Italic)))
                    _fonts.Resolve(style.Font, style.Bold, style.Italic, element.Location, diagnostics);
            }
        }

        private static IEnumerable<TextBoxElement> TextElements(ReportDefinition definition)
        {
            foreach (SectionDefinition section in definition.Sections)
                foreach (ReportElement element in section.Elements)
                {
                    if (element is TextBoxElement text) yield return text;
                    else if (element is SubreportElement subreport)
                        foreach (TextBoxElement inner in TextElements(subreport.Report)) yield return inner;
                }
        }

        /// <summary>Runs the data phase only and returns the number of rows after the selection (H8).</summary>
        public RenderResult CountRows(ReportDefinition definition, RenderRequest request, IDataProvider provider, CancellationToken cancellationToken)
        {
            PreparedReport prepared = Prepare(definition, request, provider, cancellationToken);
            return new RenderResult(null, prepared.RowCount, prepared.Diagnostics);
        }

        /// <summary>
        /// Phase 1 (architecture §3.1): compiles the report for <paramref name="request"/>, fetches the main report's rows
        /// and runs the data phase. <see cref="Render(PreparedReport, CancellationToken)"/> lays the result out, as often as
        /// needed. Never throws for report errors; check <see cref="PreparedReport.Diagnostics"/>.
        /// </summary>
        public PreparedReport Prepare(ReportDefinition definition, RenderRequest request, IDataProvider provider, CancellationToken cancellationToken)
        {
            if (definition == null) throw new ArgumentNullException(nameof(definition));
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (provider == null) throw new ArgumentNullException(nameof(provider));
            var diagnostics = new DiagnosticBag();
            ReportRun? run = Guard(diagnostics, () => ReportRun.Execute(definition, ToRun(request), provider, _options.RowLimit, diagnostics, cancellationToken));
            return new PreparedReport(definition, diagnostics.HasErrors ? null : run, diagnostics.Items.ToArray()) { ElementFrames = request.ElementFrames };
        }

        /// <summary>Renders to a Page Model. Never throws for report errors; check <see cref="RenderResult.Diagnostics"/>.</summary>
        public RenderResult Render(ReportDefinition definition, RenderRequest request, IDataProvider provider, CancellationToken cancellationToken)
        {
            // A report this engine cannot render is not worth a query.
            var capabilities = new DiagnosticBag();
            Capabilities.Check(definition, capabilities, DiagnosticSeverity.Error);
            if (capabilities.HasErrors) return new RenderResult(null, 0, capabilities.Items);
            return Render(Prepare(definition, request, provider, cancellationToken), cancellationToken);
        }

        /// <summary>
        /// Phases 2 and 3 (architecture §3.1) on prepared data: section instances, subreports, layout and page count.
        /// The diagnostics include those of the data phase. Never throws for report errors.
        /// </summary>
        public RenderResult Render(PreparedReport prepared, CancellationToken cancellationToken)
        {
            if (prepared == null) throw new ArgumentNullException(nameof(prepared));
            ReportDefinition definition = prepared.Definition;
            var diagnostics = new DiagnosticBag();
            Capabilities.Check(definition, diagnostics, DiagnosticSeverity.Error);
            diagnostics.AddRange(prepared.Diagnostics);
            ReportRun? run = prepared.Run;
            if (run == null || diagnostics.HasErrors) return new RenderResult(null, prepared.RowCount, diagnostics.Items);

            PageModelDocument? model = null;
            Guard<object>(diagnostics, () =>
            {
                if (prepared.Bands == null)
                {
                    // The section instances (and the subreports' fetches) are made once per prepared request.
                    var bag = new DiagnosticBag();
                    run.Continue(bag, cancellationToken);
                    List<SectionInstance> bands = run.Bands();
                    prepared.BandDiagnostics = bag.Items.ToArray();
                    prepared.Bands = bands;
                }
                diagnostics.AddRange(prepared.BandDiagnostics);
                if (diagnostics.HasErrors) return null;
                run.Continue(diagnostics, cancellationToken);
                model = LayoutPhase.Run(definition, run, _fonts, diagnostics, prepared.Bands, prepared.ElementFrames);
                return null;
            });
            if (diagnostics.HasErrors) model = null;
            return new RenderResult(model, prepared.RowCount, diagnostics.Items)
            {
                Coverage = model == null ? null : run.Compiled.Coverage?.Result(run.Compiled),
            };
        }

        private static RunRequest ToRun(RenderRequest request) =>
            new RunRequest(request.Culture, request.Now, request.Parameters, request.RecordSelection, request.TableReplacements)
            {
                SubreportProvider = name => request.SubreportProviders.TryGetValue(name, out IDataProvider? provider) ? provider : null,
                ParameterTexts = request.ParameterTexts,
                Coverage = request.Coverage ? new Coverage() : null,
            };

        private static T? Guard<T>(DiagnosticBag diagnostics, Func<T?> action)
            where T : class
        {
            try
            {
                return action();
            }
            catch (ReportException ex)
            {
                diagnostics.AddRange(ex.Diagnostics);
                return null;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                diagnostics.Error(DiagnosticCodes.Internal, "Unexpected error (a bug in SimpleReports): " + ex.GetType().Name + ": " + ex.Message, SourceLocation.None);
                return null;
            }
        }
    }
}
