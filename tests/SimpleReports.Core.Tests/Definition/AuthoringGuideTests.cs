using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using System.Xml.Schema;
using SimpleReports.Definition;
using SimpleReports.Expressions;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.Core.Tests.Definition
{
    /// <summary>
    /// T-DEF-08: doc/report_authoring.md is written by hand; its samples and the names in its prose must exist in the XSD
    /// and the formula language, so that a report written from the guide validates.
    /// </summary>
    public sealed class AuthoringGuideTests
    {
        /// <summary>Words in code spans that are neither in the XSD nor in the formula language.</summary>
        private static readonly HashSet<string> OtherWords = new HashSet<string>(StringComparer.Ordinal)
        {
            "mm", "cm", "in", "pt", "tw",                       // units
            "x", "y",                                           // coordinates
            "NULL", "SELECT", "WHERE",                          // SQL
            "ReportConnection", "TableDataProvider", "CsvDataProvider", "ReportEngine", "DataTable", // host API
            "SRxxxx",
        };

        private static readonly IReadOnlyDictionary<string, SchemaElement> Schema = ReportSchema.AllElements;

        private static string Guide => File.ReadAllText(Path.Combine(TestPaths.Root, "doc", "report_authoring.md")).Replace("\r\n", "\n");

        private static string Prose => Regex.Replace(Guide, "^ *```.*?^ *```", "", RegexOptions.Multiline | RegexOptions.Singleline);

        [Fact]
        public void EverySampleValidatesAgainstTheXsd()
        {
            string[] samples = Regex.Matches(Guide, "^ *```xml\n(.*?)^ *```", RegexOptions.Multiline | RegexOptions.Singleline)
                .Cast<Match>().Select(m => m.Groups[1].Value).ToArray();
            Assert.NotEmpty(samples);
            var problems = new List<string>();
            foreach (string sample in samples)
                InReport(sample).Validate(ReportSchema.CreateSchemaSet(), (_, e) => problems.Add(e.Message + "\n  in: " + sample.Split('\n')[0]));
            Assert.True(problems.Count == 0, string.Join("\n", problems));
        }

        [Fact]
        public void EveryNameInTheProseExists()
        {
            var attributes = new HashSet<string>(Schema.Values.SelectMany(e => e.Attributes.Keys), StringComparer.Ordinal);
            var words = new HashSet<string>(attributes, StringComparer.Ordinal);
            words.UnionWith(OtherWords);
            words.UnionWith(Schema.Values.SelectMany(e => e.Attributes.Values).SelectMany(a => a.Values ?? new string[0]));
            words.UnionWith(FormulaLanguage.Functions.SelectMany(f => f.Aliases.Concat(new[] { f.Name })));
            foreach (LanguageItem item in FormulaLanguage.SpecialFields.Concat(FormulaLanguage.Operators).Concat(FormulaLanguage.Syntax))
                words.UnionWith(Words(item.Name));

            var problems = new List<string>();
            foreach (string code in CodeSpans(Prose))
            {
                string[] tags = Regex.Matches(Regex.Replace(code, "\"[^\"]*\"", ""), @"</?([A-Z]\w*)").Cast<Match>().Select(m => m.Groups[1].Value).ToArray();
                foreach (string tag in tags)
                    if (!Schema.Values.Any(e => e.Name == tag)) problems.Add("element " + tag + " in `" + code + "`");
                foreach (Match m in Regex.Matches(code, "([A-Za-z]\\w*)=\"([^\"]*)\""))
                {
                    SchemaAttribute[] uses = Schema.Values.Where(e => tags.Length == 0 || tags.Contains(e.Name))
                        .Where(e => e.Attributes.ContainsKey(m.Groups[1].Value)).Select(e => e.Attributes[m.Groups[1].Value]).ToArray();
                    if (uses.Length == 0) problems.Add("attribute " + m.Groups[1].Value + " in `" + code + "`");
                    else if (uses.All(a => a.Values != null) && m.Groups[2].Value != "...")
                        foreach (string value in m.Groups[2].Value.Split('|')) // evaluate="none|change": the values to choose from
                            if (!uses.Any(a => a.Values!.Contains(value))) problems.Add("value " + value + " in `" + code + "`");
                }
                if (Regex.IsMatch(code, @"^[A-Za-z]\w*$") && !words.Contains(code)) problems.Add("word `" + code + "`");
            }
            Assert.True(problems.Count == 0, "Not in the XSD or the formula language:\n" + string.Join("\n", problems.Distinct()));
        }

        [Fact]
        public void TheElementTableNamesOnlyAttributesOfItsElement()
        {
            MatchCollection rows = Regex.Matches(Prose, @"^\| `<(\w+)>` \|[^|]*\|(.*)\|$", RegexOptions.Multiline);
            Assert.Equal(Schema["Sections/Details"].Children.Where(c => c != "Conditional").OrderBy(c => c, StringComparer.Ordinal),
                rows.Cast<Match>().Select(m => m.Groups[1].Value).OrderBy(c => c, StringComparer.Ordinal));
            var problems = new List<string>();
            foreach (Match row in rows)
            {
                SchemaElement element = Schema["Details/" + row.Groups[1].Value];
                // Parentheses hold the values of the attribute before them, or remarks.
                foreach (string code in CodeSpans(Regex.Replace(row.Groups[2].Value, @"\([^)]*\)", "")).Where(c => c[0] != '<'))
                    if (!element.Attributes.ContainsKey(Regex.Match(code, @"^\w+").Value)) problems.Add(element.Name + ": " + code);
            }
            Assert.True(problems.Count == 0, string.Join("\n", problems));
        }

        [Fact]
        public void TheConditionalListsNameExactlyThePropertiesOfEachElement()
        {
            MatchCollection lines = Regex.Matches(Prose, @"^- On \*\*(.+?)\*\*:(.*)$", RegexOptions.Multiline);
            var listed = new List<string>();
            foreach (Match line in lines)
            {
                string[] elements = line.Groups[1].Value == "sections"
                    ? new[] { "Details" }
                    : CodeSpans(line.Groups[1].Value).Select(c => c.Trim('<', '>')).ToArray();
                foreach (string element in elements)
                {
                    listed.Add(element);
                    Assert.Equal(Schema[element + "/Conditional"].Attributes["property"].Values!.OrderBy(v => v, StringComparer.Ordinal),
                        CodeSpans(line.Groups[2].Value).Where(c => c[0] != '#').OrderBy(v => v, StringComparer.Ordinal));
                }
            }
            Assert.Equal(new[] { "Box", "Details", "Field", "Image", "Line", "Subreport", "Text" }, listed.OrderBy(e => e, StringComparer.Ordinal));
        }

        private static IEnumerable<string> CodeSpans(string markdown) =>
            Regex.Matches(markdown, "`([^`\n]+)`").Cast<Match>().Select(m => m.Groups[1].Value);

        private static IEnumerable<string> Words(string text) => Regex.Matches(text, @"[A-Za-z]\w*").Cast<Match>().Select(m => m.Value);

        /// <summary>The sample as a whole report: a fragment is put where its elements belong.</summary>
        private static XDocument InReport(string sample)
        {
            string body = Regex.Replace(sample, @"^\s*<\?xml.*?\?>", "");
            string first = Regex.Match(body, @"<([A-Za-z]\w*)").Groups[1].Value;
            if (first != "Report")
            {
                if (Schema.ContainsKey("Details/" + first)) body = "<Details height=\"10mm\">" + body + "</Details>";
                if (!Schema.ContainsKey("Report/" + first)) body = "<Sections>" + body + "</Sections>";
                else body += "<Sections/>";
                body = "<Report xmlns=\"" + ReportSchema.Namespace + "\" name=\"Sample\">" + body + "</Report>";
            }
            return XDocument.Parse(body);
        }
    }
}
