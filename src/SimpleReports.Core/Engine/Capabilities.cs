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
        private static readonly string[] SectionConditionals = { "suppress", "newPageBefore", "newPageAfter", "resetPageNumberAfter" };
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

            foreach (SectionDefinition section in report.Sections)
            {
                if (section.Options.Underlay) Missing("underlay sections", section.Location);
                if (section.Options.BackColor != null) Missing("section backColor", section.Location);
                if (section.Options.AreaKeepTogether) Missing("areaKeepTogether", section.Location);
                foreach (string property in section.Options.Conditionals.Formulas.Keys.Where(p => Array.IndexOf(SectionConditionals, p) < 0))
                    Missing("conditional section property '" + property + "'", section.Options.Conditionals.Formulas[property].Location);

                foreach (ReportElement element in section.Elements)
                {
                    foreach (string property in element.Options.Conditionals.Formulas.Keys.Where(p => Array.IndexOf(ElementConditionals, p) < 0))
                        Missing("conditional element property '" + property + "'", element.Options.Conditionals.Formulas[property].Location);

                    switch (element)
                    {
                        case TextBoxElement text:
                            if (text.Style.Underline) Missing("underline", text.Location);
                            if (text.Style.Strike) Missing("strike", text.Location);
                            if (text.Style.BackColor != null) Missing("element backColor", text.Location);
                            if (text.Style.VerticalAlign != VerticalAlign.Top) Missing("vAlign other than top", text.Location);
                            if (!text.Border.IsNone) Missing("text borders", text.Location);
                            if (!text.Padding.IsZero) Missing("padding", text.Location);
                            if (text.Rotation != 0) Missing("rotated text", text.Location);
                            if (text.Options.CanGrow && text.Options.KeepTogether) Ignored("keepTogether on growing elements (they split across pages)", text.Location);
                            break;
                        case LineElement line:
                            if (line.ToSection != null) Missing("lines spanning sections (toSection)", line.Location);
                            break;
                        case BoxElement box:
                            Missing("Box", box.Location);
                            break;
                        case ImageElement image:
                            Missing("Image", image.Location);
                            break;
                        case SubreportElement subreport:
                            Missing("Subreport", subreport.Location);
                            break;
                    }
                }
            }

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
    }
}
