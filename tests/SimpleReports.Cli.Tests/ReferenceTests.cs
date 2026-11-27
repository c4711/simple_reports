using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using SimpleReports.Cli;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.Expressions;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.Cli.Tests
{
    /// <summary>C5, WP16: doc/reference.md is generated from the code (sr reference) and covers the whole vocabulary.</summary>
    public sealed class ReferenceTests
    {
        private static string ReferenceFile => Path.Combine(TestPaths.Root, "doc", "reference.md");

        [Fact]
        public void TheCommittedReferenceIsTheGeneratedOne()
        {
            string generated = ReferenceDocument.Build();
            if (Environment.GetEnvironmentVariable("SR_UPDATE_GOLDEN") == "1") ReferenceDocument.WriteFile(ReferenceFile, generated);
            string committed = File.ReadAllText(ReferenceFile, Encoding.UTF8).Replace("\r\n", "\n");
            Assert.True(committed == generated,
                "doc/reference.md is not the generated reference. Run: sr reference --out doc/reference.md (or this test with SR_UPDATE_GOLDEN=1).");
        }

        [Fact]
        public void SrReferencePrintsIt()
        {
            var output = new StringWriter();
            Assert.Equal(Program.ExitOk, Program.Run(new[] { "reference" }, output, new StringWriter()));
            Assert.Equal(ReferenceDocument.Build(), output.ToString());

            string file = Path.Combine(Path.GetTempPath(), "sr-reference-" + Guid.NewGuid().ToString("N") + ".md");
            try
            {
                Assert.Equal(Program.ExitOk, Program.Run(new[] { "reference", "--out", file }, new StringWriter(), new StringWriter()));
                Assert.Equal(ReferenceDocument.Build(), File.ReadAllText(file));
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Fact]
        public void EveryElementAttributeFunctionAndCodeIsInIt()
        {
            string reference = ReferenceDocument.Build();
            XNamespace xs = "http://www.w3.org/2001/XMLSchema";
            XDocument xsd = XDocument.Parse(ReportSchema.Text);
            var missing = new System.Collections.Generic.List<string>();
            foreach (string element in xsd.Descendants(xs + "element").Select(e => (string)e.Attribute("name")!).Distinct())
                if (!Regex.IsMatch(reference, "^#### .*`<" + element + ">`", RegexOptions.Multiline)) missing.Add("element " + element);
            foreach (string attribute in xsd.Descendants(xs + "attribute").Select(a => (string?)a.Attribute("name")).OfType<string>().Distinct())
                if (!reference.Contains("| `" + attribute + "` |")) missing.Add("attribute " + attribute);
            foreach (string type in xsd.Root!.Elements(xs + "simpleType").Select(t => (string)t.Attribute("name")!))
                if (!reference.Contains("<a id=\"type-" + type.ToLowerInvariant() + "\"></a>")) missing.Add("value type " + type);
            foreach (FunctionInfo f in FormulaLanguage.Functions)
                if (!reference.Contains("**" + f.Name + "**")) missing.Add("function " + f.Name);
            foreach (string code in DiagnosticCodes.Descriptions.Keys)
                if (!reference.Contains("| " + code + " |")) missing.Add("code " + code);
            Assert.True(missing.Count == 0, string.Join("\n", missing));
        }

        [Fact]
        public void ItDoesNotPointIntoTheProjectDocuments()
        {
            // T-CLI-05 (2026-11-27): references such as "spec §3.4", AD19 or Q33 mean nothing to a reader who has only sr.
            string reference = ReferenceDocument.Build();
            string[] found = Regex.Matches(reference, @"§\s?\d|\b(AD|Q|K|H)\d{1,2}\b").Cast<Match>()
                .Select(m => reference.Substring(Math.Max(0, m.Index - 40), Math.Min(80, reference.Length - Math.Max(0, m.Index - 40))).Replace("\n", " ")).ToArray();
            Assert.True(found.Length == 0, string.Join("\n", found));
        }

        [Fact]
        public void EveryLinkPointsToAnAnchor()
        {
            string reference = ReferenceDocument.Build();
            var anchors = new System.Collections.Generic.HashSet<string>(Regex.Matches(reference, "<a id=\"([^\"]+)\"></a>").Cast<Match>().Select(m => m.Groups[1].Value));
            // Headings of the numbered chapters are linked by GitHub's generated anchors.
            foreach (Match heading in Regex.Matches(reference, "^## (.+)$", RegexOptions.Multiline))
                anchors.Add(Regex.Replace(heading.Groups[1].Value.ToLowerInvariant(), "[^a-z0-9 -]", "").Replace(' ', '-'));
            var broken = Regex.Matches(reference, @"\]\(#([^)]+)\)").Cast<Match>().Select(m => m.Groups[1].Value).Where(a => !anchors.Contains(a)).Distinct().ToList();
            Assert.True(broken.Count == 0, "Links without an anchor: " + string.Join(", ", broken));
        }
    }
}
