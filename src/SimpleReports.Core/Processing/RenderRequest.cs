using System;
using System.Collections.Generic;
using System.Globalization;
using SimpleReports.Data;
using SimpleReports.Diagnostics;
using SimpleReports.PageModel;

namespace SimpleReports.Processing
{
    /// <summary>
    /// Everything that varies per render (architecture §3.1). Time and culture are inputs: nothing
    /// below the facade reads the clock or the current culture (§12).
    /// </summary>
    public sealed class RenderRequest
    {
        public RenderRequest(CultureInfo culture, DateTime now)
        {
            Culture = culture;
            Now = now;
        }

        /// <summary>The host culture; a <c>culture</c> attribute in the report file takes precedence.</summary>
        public CultureInfo Culture { get; }

        /// <summary>Print date and time (PrintDate, PrintTime).</summary>
        public DateTime Now { get; }

        /// <summary>Parameter values by name (case-insensitive). Missing parameters use their default.</summary>
        public IDictionary<string, object?> Parameters { get; } = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Parameter values given as text, by name (case-insensitive), converted by the declared type in <see cref="Culture"/>
        /// (AD45); a text that does not convert is SR1105. A text comes before a value in <see cref="Parameters"/>.
        /// </summary>
        public IDictionary<string, string> ParameterTexts { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Runtime record selection (H4): null = the report's own, "" = none.</summary>
        public string? RecordSelection { get; set; }

        /// <summary>Table name → replacement (H6); applies to the main report and every subreport.</summary>
        public IDictionary<string, string> TableReplacements { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Data providers for subreports by subreport name (case-insensitive), e.g. host rows from <c>SetSubreportData</c>
        /// (spec §5.1). A subreport without an entry reads through the render's provider.
        /// </summary>
        public IDictionary<string, IDataProvider> SubreportProviders { get; } = new Dictionary<string, IDataProvider>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Dev tooling (<c>sr render --overlay</c>): record the box of every element and section on each page in
        /// <see cref="Page.Frames"/>. The layout and the Page Model's items are the same either way.
        /// </summary>
        public bool ElementFrames { get; set; }

        /// <summary>
        /// Dev tooling (<c>--coverage</c> of <c>sr</c>): count how often every conditional formula and every conjunct of the record
        /// selections was true, false and null, in <see cref="RenderResult.Coverage"/>. The output is the same either way; pushed
        /// conjuncts are counted on a second read without the filters.
        /// </summary>
        public bool Coverage { get; set; }
    }

    public sealed class RenderResult
    {
        public RenderResult(PageModelDocument? pageModel, int rowCount, IReadOnlyList<Diagnostic> diagnostics)
        {
            PageModel = pageModel;
            RowCount = rowCount;
            Diagnostics = diagnostics;
        }

        /// <summary>Null when <see cref="Diagnostics"/> contains errors.</summary>
        public PageModelDocument? PageModel { get; }

        /// <summary>Rows after the record selection.</summary>
        public int RowCount { get; }

        public IReadOnlyList<Diagnostic> Diagnostics { get; }

        /// <summary>The counts of <see cref="RenderRequest.Coverage"/>; null when not asked for or when the render failed.</summary>
        public CoverageResult? Coverage { get; internal set; }
    }
}
