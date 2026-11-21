using System;
using System.Collections.Generic;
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
        public const int DefaultRowLimit = 500000;

        public ProcessorOptions(IEnumerable<string> fontFolders)
            : this(fontFolders, DefaultRowLimit)
        {
        }

        public ProcessorOptions(IEnumerable<string> fontFolders, int rowLimit)
        {
            FontFolders = new List<string>(fontFolders);
            RowLimit = rowLimit;
        }

        /// <summary>Searched in order; the first match wins (spec §6).</summary>
        public IReadOnlyList<string> FontFolders { get; }

        public int RowLimit { get; }
    }

    /// <summary>
    /// Runs the pipeline: load → compile → data phase → layout → Page Model (AD14). The facade,
    /// the CLI and the tests all call it. Thread-safe; per-render state lives in the call.
    /// </summary>
    public sealed class ReportProcessor
    {
        private readonly ProcessorOptions _options;
        private readonly FontResolver _fonts;

        public ReportProcessor(ProcessorOptions options)
        {
            _options = options;
            _fonts = new FontResolver(options.FontFolders);
        }

        /// <summary>Loads and checks a report file. Throws <see cref="ReportException"/> on errors.</summary>
        public ReportDefinition Load(string path)
        {
            var diagnostics = new DiagnosticBag();
            ReportDefinition? definition = ReportReader.Load(path, diagnostics);
            diagnostics.ThrowIfErrors();
            return definition!;
        }

        /// <summary>Runs the data phase only and returns the number of rows after the selection (H8).</summary>
        public RenderResult CountRows(ReportDefinition definition, RenderRequest request, IDataProvider provider, CancellationToken cancellationToken)
        {
            var diagnostics = new DiagnosticBag();
            ReportRun? run = Guard(diagnostics, () => ReportRun.Execute(definition, ToRun(request), provider, _options.RowLimit, diagnostics, cancellationToken));
            return new RenderResult(null, run?.Rows.Count ?? 0, diagnostics.Items);
        }

        /// <summary>Renders to a Page Model. Never throws for report errors; check <see cref="RenderResult.Diagnostics"/>.</summary>
        public RenderResult Render(ReportDefinition definition, RenderRequest request, IDataProvider provider, CancellationToken cancellationToken)
        {
            var diagnostics = new DiagnosticBag();
            PageModelDocument? model = null;
            int rows = 0;
            Guard<object>(diagnostics, () =>
            {
                ReportRun? run = ReportRun.Execute(definition, ToRun(request), provider, _options.RowLimit, diagnostics, cancellationToken);
                if (run == null) return null;
                rows = run.Rows.Count;
                List<SectionInstance> bands = run.Bands();
                if (diagnostics.HasErrors) return null;
                model = new Paginator(definition, run, _fonts, diagnostics).Layout(bands);
                return null;
            });
            if (diagnostics.HasErrors) model = null;
            return new RenderResult(model, rows, diagnostics.Items);
        }

        private static RunRequest ToRun(RenderRequest request) =>
            new RunRequest(request.Culture, request.Now, request.Parameters, request.RecordSelection, request.TableReplacements);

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
                diagnostics.Error("SR9000", "Unexpected error (a bug in SimpleReports): " + ex, SourceLocation.None);
                return null;
            }
        }
    }
}
