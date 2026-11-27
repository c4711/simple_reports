using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using SimpleReports.Definition;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.Core.Tests.Definition
{
    /// <summary>
    /// C5, WP16: the feature samples in samples/features together show every element and every attribute of the XSD,
    /// so a reader of the samples sees each feature at least once in a report that renders.
    /// </summary>
    public sealed class SampleCoverageTests
    {
        /// <summary>Attributes no sample can show: they make a report fail validation or are not rendered yet.</summary>
        private static readonly HashSet<string> NotInSamples = new HashSet<string>(StringComparer.Ordinal)
        {
            "Formula@status",  // untranslated is SR2201, translated is the default
            "Text@rotation",   // SR1901: rotated text is not rendered yet
            "Field@rotation",
            "Subreport@suppress", // as on Text, Field, Line, Box and Image (06_text_and_graphics)
        };

        private static string FeatureFolder => Path.Combine(TestPaths.Root, "samples", "features");

        [Fact]
        public void TheFeatureSamplesUseEveryElementAndAttributeOfTheXsd()
        {
            // What the samples use: "parent/element" contexts (as ReportSchema keys them) and their attributes.
            var used = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            string[] files = Directory.GetFiles(FeatureFolder, "*.report.xml");
            Assert.NotEmpty(files);
            foreach (string file in files)
            {
                foreach (XElement e in XDocument.Load(file).Root!.DescendantsAndSelf())
                {
                    string key = (e.Parent?.Name.LocalName ?? "") + "/" + e.Name.LocalName;
                    if (!used.TryGetValue(key, out HashSet<string>? attributes)) used[key] = attributes = new HashSet<string>(StringComparer.Ordinal);
                    foreach (XAttribute a in e.Attributes().Where(a => !a.IsNamespaceDeclaration)) attributes.Add(a.Name.LocalName);
                }
            }

            // Every element name appears somewhere. An attribute is shown when a sample uses it on an element of the same
            // XSD type or of a base or derived type: one with the same children and the same attributes, more or fewer
            // (Text in every section kind; the group sections extend the other sections).
            IReadOnlyDictionary<string, SchemaElement> schema = ReportSchema.AllElements;
            var missing = new List<string>();
            foreach (string name in schema.Values.Select(e => e.Name).Distinct())
                if (!used.Keys.Any(k => k.EndsWith("/" + name, StringComparison.Ordinal))) missing.Add("element " + name);
            foreach (KeyValuePair<string, SchemaElement> context in schema)
            {
                SchemaElement element = context.Value;
                List<HashSet<string>> uses = schema.Where(c => Related(c.Value, element) && used.ContainsKey(c.Key)).Select(c => used[c.Key]).ToList();
                foreach (string attribute in element.Attributes.Keys)
                    if (!NotInSamples.Contains(element.Name + "@" + attribute) && !uses.Any(u => u.Contains(attribute)))
                        missing.Add("attribute " + element.Name + "@" + attribute);
            }
            Assert.True(missing.Count == 0, "Not shown by any sample in samples/features:\n" + string.Join("\n", missing.Distinct()));
        }

        private static bool Related(SchemaElement a, SchemaElement b) =>
            a.Children.OrderBy(c => c, StringComparer.Ordinal).SequenceEqual(b.Children.OrderBy(c => c, StringComparer.Ordinal))
            && (a.Attributes.Keys.All(b.Attributes.ContainsKey) || b.Attributes.Keys.All(a.Attributes.ContainsKey));
    }
}
