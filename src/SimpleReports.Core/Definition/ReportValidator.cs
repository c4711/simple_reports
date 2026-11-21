using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SimpleReports.Diagnostics;

namespace SimpleReports.Definition
{
    /// <summary>
    /// Semantic checks on a loaded definition that need the whole model (spec C3): elements fit their
    /// section, text elements do not overlap, spanning lines and boxes end in a following section,
    /// image paths stay in the report's folder. Formula references and types are checked by the
    /// compiler (<c>ReportProcessor.Validate</c>).
    /// </summary>
    public static class ReportValidator
    {
        /// <summary>Elements may stick out of their section by this much (twip rounding of converted reports).</summary>
        public const double Tolerance = 0.5;

        public static void Validate(ReportDefinition report, DiagnosticBag diagnostics)
        {
            string? folder = report.FilePath == null ? null : Path.GetDirectoryName(Path.GetFullPath(report.FilePath));
            ValidateBody(report, report.Page.BodyWidth, folder, diagnostics);
        }

        private static void ValidateBody(ReportDefinition body, double width, string? folder, DiagnosticBag diagnostics)
        {
            for (int index = 0; index < body.Sections.Count; index++)
            {
                SectionDefinition section = body.Sections[index];
                foreach (ReportElement element in section.Elements)
                {
                    CheckBounds(body, section, index, element, width, diagnostics);
                    if (element is ImageElement image) CheckImagePath(image, folder, diagnostics);
                    if (element is SubreportElement subreport) ValidateBody(subreport.Report, subreport.W, folder, diagnostics);
                }
                CheckOverlaps(section, diagnostics);
            }
        }

        private static void CheckBounds(ReportDefinition body, SectionDefinition section, int index, ReportElement element, double width, DiagnosticBag diagnostics)
        {
            double left, right, top, bottom;
            string? toSection = null;
            switch (element)
            {
                case LineElement line:
                    left = Math.Min(line.X1, line.X2);
                    right = Math.Max(line.X1, line.X2);
                    toSection = line.ToSection;
                    top = toSection == null ? Math.Min(line.Y1, line.Y2) : line.Y1;
                    bottom = toSection == null ? Math.Max(line.Y1, line.Y2) : line.Y1;
                    break;
                case BoxElement box:
                    left = box.X;
                    right = box.X + box.W;
                    toSection = box.ToSection;
                    top = box.Y;
                    bottom = toSection == null ? box.Y + box.H : box.Y;
                    break;
                case BoxedElement boxed:
                    left = boxed.X;
                    right = boxed.X + boxed.W;
                    top = boxed.Y;
                    bottom = boxed.Y + boxed.H;
                    break;
                default:
                    return;
            }

            string what = Describe(element);
            if (top < -Tolerance || bottom > section.Height + Tolerance)
                diagnostics.Error(DiagnosticCodes.OutsideSection,
                    what + " lies at " + Pt(top) + "–" + Pt(bottom) + " pt, outside section '" + section.Name + "' (height " + Pt(section.Height) + " pt). Move it into the section or make the section taller.",
                    element.Location);
            if (left < -Tolerance || right > width + Tolerance)
                diagnostics.Warning(DiagnosticCodes.BeyondPrintableWidth,
                    what + " extends to " + Pt(right) + " pt, beyond the printable width of " + Pt(width) + " pt.", element.Location);

            if (toSection != null)
            {
                int target = -1;
                for (int i = 0; i < body.Sections.Count; i++)
                    if (body.Sections[i].Name == toSection) target = i;
                if (target < 0)
                    diagnostics.Error(DiagnosticCodes.InvalidToSection, what + " spans to section '" + toSection + "', which does not exist.", element.Location,
                        Closest(toSection, body.Sections.Select(s => s.Name)));
                else if (target <= index)
                    diagnostics.Error(DiagnosticCodes.InvalidToSection, what + " spans to section '" + toSection + "', which does not follow section '" + section.Name + "'.", element.Location);
                else
                {
                    SectionDefinition end = body.Sections[target];
                    double endY = element is LineElement l ? l.Y2 : ((BoxElement)element).H;
                    if (endY < -Tolerance || endY > end.Height + Tolerance)
                        diagnostics.Error(DiagnosticCodes.OutsideSection, what + " ends at " + Pt(endY) + " pt, outside section '" + end.Name + "' (height " + Pt(end.Height) + " pt).", element.Location);
                }
            }
        }

        private static void CheckOverlaps(SectionDefinition section, DiagnosticBag diagnostics)
        {
            // Overlapping text is a warning only; conditionally suppressed elements are usually alternatives.
            List<TextBoxElement> boxes = section.Elements.OfType<TextBoxElement>()
                .Where(e => !e.Options.Suppress && e.Options.Conditionals.Get("suppress") == null)
                .ToList();
            for (int i = 0; i < boxes.Count; i++)
            {
                for (int j = i + 1; j < boxes.Count; j++)
                {
                    TextBoxElement a = boxes[i], b = boxes[j];
                    double w = Math.Min(a.X + a.W, b.X + b.W) - Math.Max(a.X, b.X);
                    double h = Math.Min(a.Y + a.H, b.Y + b.H) - Math.Max(a.Y, b.Y);
                    if (w > Tolerance && h > Tolerance)
                        diagnostics.Warning(DiagnosticCodes.Overlap, Describe(b) + " overlaps " + Describe(a) + " in section '" + section.Name + "'.", b.Location);
                }
            }
        }

        private static void CheckImagePath(ImageElement image, string? folder, DiagnosticBag diagnostics)
        {
            string src = image.Source;
            bool bad = src.StartsWith("\\\\", StringComparison.Ordinal) || src.StartsWith("//", StringComparison.Ordinal) || Path.IsPathRooted(src) || src.IndexOf(':') >= 0;
            if (!bad && folder != null)
            {
                string full = Path.GetFullPath(Path.Combine(folder, src));
                string root = folder.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal) ? folder : folder + Path.DirectorySeparatorChar;
                bad = !full.StartsWith(root, StringComparison.OrdinalIgnoreCase);
            }
            else if (!bad)
            {
                bad = src.Replace('\\', '/').Split('/').Contains("..");
            }
            if (bad)
                diagnostics.Error(DiagnosticCodes.ImageOutsideBaseFolder,
                    "Image '" + src + "' must be a path relative to the report's folder, inside it (no absolute, UNC or '..' paths).", image.Location);
        }

        private static string Describe(ReportElement element)
        {
            string kind = element.GetType().Name.Replace("Element", "");
            return element.Name != null ? kind + " '" + element.Name + "'" : kind + (element is FieldElement f ? " " + f.Value.Text : "");
        }

        private static string Pt(double value) => ((decimal)Math.Round(value, 2)).ToString("0.##", CultureInfo.InvariantCulture);

        private static string? Closest(string wanted, IEnumerable<string> candidates)
        {
            string? best = null;
            int bestDistance = int.MaxValue;
            foreach (string c in candidates)
            {
                int d = SimpleReports.Expressions.FormulaCompiler.Distance(wanted.ToLowerInvariant(), c.ToLowerInvariant());
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = c;
                }
            }
            return best != null && bestDistance <= 3 ? best : null;
        }
    }
}
