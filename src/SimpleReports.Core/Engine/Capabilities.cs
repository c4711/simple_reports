using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;

namespace SimpleReports.Engine
{
    /// <summary>
    /// What this engine version renders. The definition (XSD v1) holds the whole MVP feature set; the
    /// engine grows into it work package by work package (implementation plan §4). Features it cannot
    /// render yet are never silently dropped: they are reported once per report and feature, as SR1901
    /// (an error when rendering, a warning when validating) or SR1902 (ignored, a warning).
    /// </summary>
    internal static class Capabilities
    {
        private static readonly string[] SectionConditionals =
            { "suppress", "suppressBlank", "keepTogether", "newPageBefore", "newPageAfter", "resetPageNumberAfter", "printAtBottomOfPage" };
        private static readonly string[] TextConditionals = { "suppress", "color", "bold", "italic" };
        private static readonly string[] LineConditionals = { "suppress", "color" };
        private static readonly string[] ElementConditionals = { "suppress" };

        public static void Check(ReportDefinition report, DiagnosticBag diagnostics, DiagnosticSeverity notSupported)
        {
            var findings = new Dictionary<string, (string Code, SourceLocation First, int Count)>(StringComparer.Ordinal);

            void Note(string feature, string code, SourceLocation location)
            {
                findings[feature] = findings.TryGetValue(feature, out var f) ? (f.Code, f.First, f.Count + 1) : (code, location, 1);
            }

            void Missing(string feature, SourceLocation location) => Note(feature, DiagnosticCodes.NotSupportedYet, location);
            void Ignored(string feature, SourceLocation location) => Note(feature, DiagnosticCodes.IgnoredYet, location);

            Walk(report, Missing, Ignored);

            foreach (var pair in findings.OrderBy(p => p.Value.First.Line).ThenBy(p => p.Key, StringComparer.Ordinal))
            {
                var (code, first, count) = pair.Value;
                string where = count == 1 ? "" : " (" + count.ToString(CultureInfo.InvariantCulture) + " places; the first is shown)";
                DiagnosticSeverity severity = code == DiagnosticCodes.NotSupportedYet ? notSupported : DiagnosticSeverity.Warning;
                string message = code == DiagnosticCodes.NotSupportedYet
                    ? "This engine version cannot render " + pair.Key + " yet" + where + "."
                    : "This engine version ignores " + pair.Key + where + "; the output may differ from Crystal.";
                diagnostics.Add(new Diagnostic(code, severity, message, first));
            }
        }

        /// <summary>The report's sections and elements, and those of its subreports.</summary>
        private static void Walk(ReportDefinition report, Action<string, SourceLocation> missing, Action<string, SourceLocation> ignored)
        {
            foreach (SectionDefinition section in report.Sections)
            {
                if (section.Options.Underlay) missing("underlay sections", section.Location);
                if (section.Options.BackColor != null) missing("section backColor", section.Location);
                if (section.Options.AreaKeepTogether) missing("areaKeepTogether", section.Location);
                foreach (string property in section.Options.Conditionals.Formulas.Keys.Where(p => Array.IndexOf(SectionConditionals, p) < 0))
                    missing("conditional section property '" + property + "'", section.Options.Conditionals.Formulas[property].Location);

                foreach (ReportElement element in section.Elements)
                {
                    string[] supported = element is TextBoxElement ? TextConditionals : element is LineElement ? LineConditionals : ElementConditionals;
                    foreach (string property in element.Options.Conditionals.Formulas.Keys.Where(p => Array.IndexOf(supported, p) < 0))
                        missing("conditional element property '" + property + "'", element.Options.Conditionals.Formulas[property].Location);

                    switch (element)
                    {
                        case TextBoxElement text:
                            if (text.Style.Underline) missing("underline", text.Location);
                            if (text.Style.Strike) missing("strike", text.Location);
                            if (text.Style.BackColor != null) missing("element backColor", text.Location);
                            if (text.Style.VerticalAlign != VerticalAlign.Top) missing("vAlign other than top", text.Location);
                            if (!text.Border.IsNone) missing("text borders", text.Location);
                            if (!text.Padding.IsZero) missing("padding", text.Location);
                            if (text.Rotation != 0) missing("rotated text", text.Location);
                            if (text.Options.CanGrow && text.Options.KeepTogether) ignored("keepTogether on growing elements (they split across pages)", text.Location);
                            break;
                        case LineElement line:
                            if (line.ToSection != null) missing("lines spanning sections (toSection)", line.Location);
                            break;
                        case BoxElement box:
                            missing("Box", box.Location);
                            break;
                        case ImageElement image:
                            missing("Image", image.Location);
                            break;
                        case SubreportElement subreport:
                            // WP7 lays subreports out in place; splitting one across pages (AD19 rule 1) comes with WP8.
                            ignored("splitting subreports across pages (a section with a subreport moves to the next page as a whole)", subreport.Location);
                            Walk(subreport.Report, missing, ignored);
                            break;
                    }
                }
            }
        }
    }
}
