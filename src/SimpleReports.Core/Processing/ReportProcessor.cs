using System;
using System.Collections.Generic;
using System.Globalization;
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

        public ReportProcessor(ProcessorOptions options)
        {
            _options = options;
            _fonts = new FontResolver(options.FontFolders);
        }

        /// <summary>Loads a report file and checks its structure and layout rules. Throws <see cref="ReportException"/> on errors.</summary>
        public ReportDefinition Load(string path)
        {
            var diagnostics = new DiagnosticBag();
            ReportDefinition? definition = ReportReader.Load(path, diagnostics);
            if (definition != null) ReportValidator.Validate(definition, diagnostics);
            diagnostics.ThrowIfErrors();
            return definition!;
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
                Capabilities.Check(definition, diagnostics, DiagnosticSeverity.Error);
                if (diagnostics.HasErrors) return null;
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
            new RunRequest(request.Culture, request.Now, request.Parameters, request.RecordSelection, request.TableReplacements)
            {
                SubreportProvider = name => request.SubreportProviders.TryGetValue(name, out IDataProvider? provider) ? provider : null,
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
                diagnostics.Error("SR9000", "Unexpected error (a bug in SimpleReports): " + ex, SourceLocation.None);
                return null;
            }
        }
    }
}
