using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using SimpleReports.Diagnostics;
using SimpleReports.Processing;

namespace SimpleReports.CrystalBridge
{
    /// <summary>
    /// Writes a converted report and validates it with the engine (spec §8.2). Formulas that do not compile are marked
    /// untranslated (SR2201) and kept verbatim: a named formula in place, any other formula as a new named formula
    /// it refers to. An unused formula that does not compile is left out. What remains is in the log.
    /// </summary>
    public static class ConversionCheck
    {
        private const int MaxRounds = 12;
        private static readonly XNamespace Ns = Converter.Ns;

        /// <summary>Attributes that hold a formula, with the type of their value.</summary>
        private static readonly Dictionary<string, string> FormulaAttributes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["value"] = "string", ["on"] = "string", ["field"] = "string", ["of"] = "number",
            ["evaluateOn"] = "string", ["evaluateFormula"] = "boolean", ["resetOn"] = "string", ["resetFormula"] = "boolean",
        };

        /// <summary>Writes <paramref name="path"/>; returns true when the report validates.</summary>
        public static bool Write(Conversion conversion, string path, ReportProcessor processor, CultureInfo culture)
        {
            if (conversion == null) throw new ArgumentNullException(nameof(conversion));
            XDocument report = conversion.Report;
            ValidationResult result;
            for (int round = 0; ; round++)
            {
                Save(report, path);
                result = processor.Validate(path, culture);
                if (round == MaxRounds || !Repair(report, path, result.Diagnostics, conversion.Log)) break;
            }
            conversion.Log.Validation = result.Diagnostics;
            foreach (Diagnostic d in result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error && d.Code != DiagnosticCodes.UntranslatedFormula))
                conversion.Log.Add(LogLevel.Unsupported, "validation", d.Code, d.Message);
            return result.IsValid;
        }

        private static void Save(XDocument report, string path)
        {
            var settings = new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false), NewLineChars = "\n" };
            using (XmlWriter writer = XmlWriter.Create(path, settings)) report.Save(writer);
        }

        /// <summary>Changes the report for every formula error; false when nothing changed.</summary>
        private static bool Repair(XDocument report, string path, IReadOnlyList<Diagnostic> diagnostics, ConversionLog log)
        {
            List<Diagnostic> errors = diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error && IsFormulaError(d.Code)).ToList();
            if (errors.Count == 0) return false;

            // The written file and the document have the same elements in the same order; the file has the positions.
            XDocument file = XDocument.Load(path, LoadOptions.SetLineInfo | LoadOptions.PreserveWhitespace);
            List<XElement> written = file.Descendants().ToList(), elements = report.Descendants().ToList();
            if (written.Count != elements.Count) throw new InvalidOperationException("The written report differs from the document: " + path);

            bool changed = false;
            var done = new HashSet<XElement>();
            foreach (Diagnostic error in errors)
            {
                int index = written.FindLastIndex(e => NotAfter(e, error.Location));
                if (index < 0 || elements[index].Document == null || !done.Add(elements[index])) continue;
                XElement element = elements[index];
                XAttribute? attribute = written[index].Attributes().LastOrDefault(a => NotAfter(a, error.Location));
                if (element.Name == Ns + "Formula") changed |= RepairFormula(element, error, log);
                else if (element.Name == Ns + "Conditional" || element.Name == Ns + "RecordSelection")
                    changed |= Hoist(element, element.Value, element.Name == Ns + "Conditional" && IsColor(element) ? "string" : "boolean", r => element.Value = r, error, log);
                else if (attribute != null && FormulaAttributes.TryGetValue(attribute.Name.LocalName, out string? type) && element.Name != Ns + "SubreportLink")
                    changed |= Hoist(element, attribute.Value, type, r => element.SetAttributeValue(attribute.Name, r), error, log);
            }
            return changed;
        }

        private static bool IsColor(XElement conditional) => ((string?)conditional.Attribute("property") ?? "").EndsWith("olor", StringComparison.Ordinal);

        /// <summary>SR2xxx formulas and SR11xx references, except the mark itself.</summary>
        private static bool IsFormulaError(string code) =>
            code != DiagnosticCodes.UntranslatedFormula && (code.StartsWith("SR2", StringComparison.Ordinal) || code.StartsWith("SR11", StringComparison.Ordinal));

        private static bool NotAfter(IXmlLineInfo node, SourceLocation location) =>
            node.HasLineInfo() && (node.LineNumber < location.Line || (node.LineNumber == location.Line && node.LinePosition <= location.Column));

        private static bool RepairFormula(XElement formula, Diagnostic error, ConversionLog log)
        {
            string name = (string)formula.Attribute("name")!;
            string where = Scope(formula) + " {@" + name + "}";
            if ((string?)formula.Attribute("status") == "untranslated") return false;
            Match type = Regex.Match(error.Suggestion ?? "", "^type=\"(\\w+)\"$");
            if (error.Code == DiagnosticCodes.TypeMismatch && type.Success && (string?)formula.Attribute("type") != type.Groups[1].Value)
            {
                formula.SetAttributeValue("type", type.Groups[1].Value);   // Crystal had no type for it, or a wider one
                return true;
            }
            if (!IsUsed(formula, name))
            {
                log.Add(LogLevel.Approximated, where, "unused formula that does not compile left out", error.Message + "\n" + formula.Value);
                XElement? parent = formula.Parent;
                formula.Remove();
                if (parent != null && !parent.HasElements) parent.Remove();
                return true;
            }
            formula.SetAttributeValue("status", "untranslated");
            log.Add(LogLevel.Untranslated, where, "formula: " + error.Code, error.Message);
            return true;
        }

        /// <summary>Is the formula reachable from anything that is not a named formula of its (sub)report?</summary>
        private static bool IsUsed(XElement formula, string name)
        {
            XElement body = formula.Parent!.Parent!;
            Dictionary<string, string> formulas = formula.Parent!.Elements()
                .GroupBy(f => ((string)f.Attribute("name")!).ToLowerInvariant()).ToDictionary(g => g.Key, g => g.First().Value);
            var open = new Queue<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Use(string text)
            {
                foreach (string r in FormulaText.References(text).Where(r => r.StartsWith("@", StringComparison.Ordinal)))
                    if (seen.Add(r.Substring(1))) open.Enqueue(r.Substring(1).ToLowerInvariant());
            }
            foreach (XElement e in Own(body))
            {
                foreach (XAttribute a in e.Attributes().Where(a => FormulaAttributes.ContainsKey(a.Name.LocalName) || a.Name.LocalName == "parentField")) Use(a.Value);
                if (e.Name == Ns + "Conditional" || e.Name == Ns + "RecordSelection") Use(e.Value);
            }
            while (open.Count > 0)
                if (formulas.TryGetValue(open.Dequeue(), out string? text)) Use(text);
            return seen.Contains(name);
        }

        /// <summary>The elements below a (sub)report without its named formulas and without the bodies of its subreports.</summary>
        private static IEnumerable<XElement> Own(XElement body)
        {
            foreach (XElement e in body.Elements())
            {
                if (e.Name == Ns + "Formulas") continue;
                yield return e;
                if (e.Name == Ns + "Subreport")
                {
                    foreach (XElement x in e.Elements().Where(x => x.Name == Ns + "Conditional" || x.Name == Ns + "SubreportLink")) yield return x;
                    continue;
                }
                foreach (XElement x in Own(e)) yield return x;
            }
        }

        /// <summary>Keeps a formula that does not compile as a named, untranslated formula.</summary>
        private static bool Hoist(XElement element, string text, string type, Action<string> replace, Diagnostic error, ConversionLog log)
        {
            if (text.StartsWith("{@untranslated_", StringComparison.Ordinal)) return false;
            // a conditional formula of a subreport element belongs to its parent report
            XElement scope = element.Ancestors().First(a => a.Name == Ns + "Report" || (a.Name == Ns + "Subreport" && (a != element.Parent || element.Name != Ns + "Conditional")));
            XElement? formulas = scope.Element(Ns + "Formulas");
            if (formulas == null)
            {
                formulas = new XElement(Ns + "Formulas");
                scope.Element(Ns + "Sections")!.AddBeforeSelf(formulas);
            }
            int n = 1 + formulas.Elements().Count(f => ((string)f.Attribute("name")!).StartsWith("untranslated_", StringComparison.Ordinal));
            string name = "untranslated_" + n.ToString(CultureInfo.InvariantCulture);
            formulas.Add(new XElement(Ns + "Formula", new XAttribute("name", name), new XAttribute("type", type), new XAttribute("status", "untranslated"), text));
            replace("{@" + name + "}");
            string place = (string?)element.Attribute("name") ?? (string?)element.Parent?.Attribute("name") ?? "";
            string what = (string?)element.Attribute("property") ?? element.Name.LocalName;
            log.Add(LogLevel.Untranslated, Scope(element) + " " + place, "formula: " + error.Code, what + ", now {@" + name + "}: " + error.Message);
            return true;
        }

        private static string Scope(XElement e)
        {
            XElement? subreport = e.Ancestors(Ns + "Subreport").FirstOrDefault();
            return subreport == null ? "main" : "subreport " + (string?)subreport.Attribute("name");
        }
    }
}
