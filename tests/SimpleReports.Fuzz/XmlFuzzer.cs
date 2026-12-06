using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;

namespace SimpleReports.Fuzz
{
    internal static class XmlFuzzer
    {
        private static readonly string[] BadValues =
        {
            "", " ", "0", "-1", "-999mm", "99999999mm", "NaN", "Infinity", "abc", "12.34.56",
            "#ZZZZZZ", "#12", "true", "false", "unknown", "10pt", "0mm", "999999pt", "..\\..\\secret.png", "C:\\Windows\\win.ini"
        };

        private static readonly string[] PageSizes = { "A4", "A3", "A5", "Letter", "Legal", "Custom", "BadSize", "" };
        private static readonly string[] FieldTypes = { "string", "number", "currency", "boolean", "date", "datetime", "time", "badtype" };

        public static long Run(TimeSpan duration, ulong seed, out string? failure)
        {
            string[] seeds = LoadSeedReports();
            var rng = new SplitMix64(seed);
            long iterations = 0;

            // 1. Explicit adversarial XML cases (DTD, deep nesting, oversized attrs, invalid UTF-8, bad elements)
            foreach (string adversarial in BuildAdversarialCases())
            {
                iterations++;
                if (!ExecuteOne(adversarial, seed, iterations, out failure))
                    return iterations;
            }

            // 2. Timed structure-aware + mutation fuzzing loop
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed < duration)
            {
                iterations++;
                string xml = rng.NextBool(45)
                    ? GenerateReportXml(ref rng)
                    : MutateXml(seeds.Length > 0 ? rng.Pick(seeds) : "<Report xmlns=\"urn:simplereports:v1\" name=\"R\" version=\"1\"/>", ref rng);

                if (!ExecuteOne(xml, seed, iterations, out failure))
                    return iterations;
            }

            failure = null;
            return iterations;
        }

        private static bool ExecuteOne(string xml, ulong seed, long iteration, out string? failure)
        {
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(xml);
                var diagnostics = new DiagnosticBag();
                using (var ms = new MemoryStream(bytes))
                {
                    ReportDefinition? def = ReportReader.Load(ms, "fuzz.report.xml", diagnostics);
                    if (def != null)
                        ReportValidator.Validate(def, diagnostics);
                }

                // Also exercise partial validation mode used by `sr validate`
                if ((iteration & 7) == 0)
                {
                    var valDiag = new DiagnosticBag();
                    using var ms2 = new MemoryStream(bytes);
                    ReportDefinition? partial = ReportReader.Load(ms2, "fuzz.report.xml", valDiag, accessLog: null, partial: true);
                    if (partial != null)
                        ReportValidator.Validate(partial, valDiag);
                }

                failure = null;
                return true;
            }
            catch (ReportException)
            {
                failure = null;
                return true;
            }
            catch (Exception ex)
            {
                string crashFile = FuzzSupport.WriteCrashArtifact("xml", seed, iteration, xml, ex);
                failure = $"XML fuzzer caught unexpected {ex.GetType().Name} at seed=0x{seed:X16}, iter={iteration} (saved to {crashFile}): {ex.Message}";
                return false;
            }
        }

        private static IEnumerable<string> BuildAdversarialCases()
        {
            yield return "";
            yield return "not xml at all";
            yield return "<?xml version=\"1.0\"?><!DOCTYPE foo [<!ENTITY xxe SYSTEM \"file:///etc/passwd\">]><Report xmlns=\"urn:simplereports:v1\" name=\"&xxe;\" version=\"1\"/>";
            yield return "<?xml version=\"1.0\"?><!DOCTYPE lolz [<!ENTITY lol \"lol\"><!ENTITY lol2 \"&lol;&lol;\">]><Report xmlns=\"urn:simplereports:v1\" name=\"&lol2;\" version=\"1\"/>";
            yield return "<Report xmlns=\"urn:simplereports:v1\" name=\"Empty\" version=\"1\"/>";
            yield return "<Report xmlns=\"urn:simplereports:v1\" name=\"HugeAttr\" version=\"1\" culture=\"" + new string('a', 50_000) + "\"><Page size=\"A4\"/><Sections/></Report>";

            // Deeply nested unknown/subreport XML
            var deep = new StringBuilder();
            deep.Append("<Report xmlns=\"urn:simplereports:v1\" name=\"Deep\" version=\"1\"><Page size=\"A4\"/><Sections>");
            for (int i = 0; i < 80; i++) deep.Append("<Details height=\"5mm\"><Subreport name=\"S" + i + "\" x=\"0\" y=\"0\" w=\"50mm\" h=\"5mm\"><Sections>");
            for (int i = 0; i < 80; i++) deep.Append("</Sections></Subreport></Details>");
            deep.Append("</Sections></Report>");
            yield return deep.ToString();

            // Unknown root element
            yield return "<NotAReport xmlns=\"urn:simplereports:v1\"/>";
            // Wrong namespace
            yield return "<Report xmlns=\"urn:wrong:v9\" name=\"Wrong\" version=\"1\"><Page size=\"A4\"/><Sections/></Report>";
            // NUL byte inside XML
            yield return "<Report xmlns=\"urn:simplereports:v1\" name=\"Nul\0\" version=\"1\"/>";
        }

        private static string GenerateReportXml(ref SplitMix64 rng)
        {
            var sb = new StringBuilder(1024);
            sb.Append("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n");
            string ns = rng.NextBool(90) ? "urn:simplereports:v1" : "urn:invalid";
            string ver = rng.NextBool(85) ? "1" : rng.Pick(BadValues);
            string culture = rng.NextBool(50) ? " culture=\"" + (rng.NextBool(70) ? "de-DE" : rng.Pick(BadValues)) + "\"" : "";
            sb.Append($"<Report xmlns=\"{ns}\" name=\"FuzzReport\" version=\"{ver}\"{culture}>\n");

            if (rng.NextBool(90))
            {
                string size = rng.Pick(PageSizes);
                string margins = rng.NextBool(70) ? "15mm" : rng.Pick(BadValues);
                sb.Append($"  <Page size=\"{size}\" margins=\"{margins}\"");
                if (size == "Custom") sb.Append($" width=\"{(rng.NextBool() ? "200mm" : rng.Pick(BadValues))}\" height=\"{(rng.NextBool() ? "100mm" : rng.Pick(BadValues))}\"");
                sb.Append("/>\n");
            }

            if (rng.NextBool(70))
            {
                sb.Append("  <Data>\n");
                int tables = rng.NextInt(0, 3);
                for (int t = 0; t < tables; t++)
                {
                    string alias = rng.NextBool(80) ? "t" + t : "t0"; // occasional duplicate alias
                    sb.Append($"    <Table name=\"Tbl{t}\" alias=\"{alias}\">\n");
                    int fields = rng.NextInt(0, 4);
                    for (int f = 0; f < fields; f++)
                        sb.Append($"      <Field name=\"F{f}\" type=\"{rng.Pick(FieldTypes)}\"/>\n");
                    sb.Append("    </Table>\n");
                }
                if (tables >= 2 && rng.NextBool(60))
                    sb.Append("    <Link from=\"t0.F0\" to=\"t1.F0\" type=\"" + (rng.NextBool() ? "inner" : "leftOuter") + "\"/>\n");
                sb.Append("  </Data>\n");
            }

            if (rng.NextBool(50))
            {
                sb.Append("  <Groups>\n");
                sb.Append("    <Group name=\"G1\" on=\"{t0.F0}\" sort=\"" + (rng.NextBool() ? "asc" : "desc") + "\"/>\n");
                sb.Append("  </Groups>\n");
            }

            if (rng.NextBool(90))
            {
                sb.Append("  <Sections>\n");
                int secCount = rng.NextInt(1, 5);
                string[] secKinds = { "ReportHeader", "PageHeader", "Details", "PageFooter", "ReportFooter", "GroupHeader", "GroupFooter" };
                for (int s = 0; s < secCount; s++)
                {
                    string kind = rng.Pick(secKinds);
                    string h = rng.NextBool(75) ? (rng.NextInt(1, 30) + "mm") : rng.Pick(BadValues);
                    string grp = kind.StartsWith("Group", StringComparison.Ordinal) ? " group=\"G1\"" : "";
                    sb.Append($"    <{kind}{grp} height=\"{h}\">\n");
                    int els = rng.NextInt(0, 4);
                    for (int e = 0; e < els; e++)
                    {
                        string x = rng.NextBool(80) ? (rng.NextInt(0, 100) + "mm") : rng.Pick(BadValues);
                        string y = rng.NextBool(80) ? (rng.NextInt(0, 10) + "mm") : rng.Pick(BadValues);
                        string w = rng.NextBool(80) ? (rng.NextInt(5, 80) + "mm") : rng.Pick(BadValues);
                        string eh = rng.NextBool(80) ? "5mm" : rng.Pick(BadValues);
                        switch (rng.NextInt(5))
                        {
                            case 0:
                                sb.Append($"      <Text x=\"{x}\" y=\"{y}\" w=\"{w}\" h=\"{eh}\">Hello</Text>\n");
                                break;
                            case 1:
                                sb.Append($"      <Field x=\"{x}\" y=\"{y}\" w=\"{w}\" h=\"{eh}\" value=\"{{t0.F0}}\"/>\n");
                                break;
                            case 2:
                                sb.Append($"      <Line x1=\"{x}\" y1=\"{y}\" x2=\"{w}\" y2=\"{eh}\" width=\"0.5pt\"/>\n");
                                break;
                            case 3:
                                sb.Append($"      <Box x=\"{x}\" y=\"{y}\" w=\"{w}\" h=\"{eh}\" borderColor=\"{(rng.NextBool() ? "#000000" : rng.Pick(BadValues))}\"/>\n");
                                break;
                            default:
                                sb.Append($"      <Image x=\"{x}\" y=\"{y}\" w=\"{w}\" h=\"{eh}\" src=\"{rng.Pick(BadValues)}\"/>\n");
                                break;
                        }
                    }
                    sb.Append($"    </{kind}>\n");
                }
                sb.Append("  </Sections>\n");
            }

            sb.Append("</Report>\n");
            return sb.ToString();
        }

        private static string MutateXml(string seed, ref SplitMix64 rng)
        {
            var sb = new StringBuilder(seed);
            int ops = rng.NextInt(1, 5);
            for (int op = 0; op < ops; op++)
            {
                switch (rng.NextInt(6))
                {
                    case 0: // truncate
                        if (sb.Length > 10) sb.Length = rng.NextInt(1, sb.Length);
                        break;
                    case 1: // delete random span
                        if (sb.Length > 5)
                        {
                            int start = rng.NextInt(sb.Length);
                            int len = rng.NextInt(1, Math.Min(30, sb.Length - start) + 1);
                            sb.Remove(start, len);
                        }
                        break;
                    case 2: // corrupt a quoted attribute value
                        int q1 = sb.ToString().IndexOf('"', rng.NextInt(Math.Max(1, sb.Length - 1)));
                        if (q1 >= 0)
                        {
                            int q2 = sb.ToString().IndexOf('"', q1 + 1);
                            if (q2 > q1)
                            {
                                sb.Remove(q1 + 1, q2 - q1 - 1);
                                sb.Insert(q1 + 1, rng.Pick(BadValues));
                            }
                        }
                        break;
                    case 3: // insert random XML noise
                        string[] noise = { "<Unknown/>", "<!-- c -->", "&amp;", "&invalid;", "]]>", "<", ">", "\"", "\0", "<?pi?>" };
                        sb.Insert(rng.NextInt(sb.Length + 1), rng.Pick(noise));
                        break;
                    case 4: // flip random byte/char
                        if (sb.Length > 0)
                            sb[rng.NextInt(sb.Length)] = (char)rng.NextInt(1, 127);
                        break;
                    default: // duplicate a slice
                        if (sb.Length > 10 && sb.Length < 100_000)
                        {
                            int s = rng.NextInt(sb.Length - 5);
                            int l = rng.NextInt(1, Math.Min(40, sb.Length - s));
                            sb.Insert(rng.NextInt(sb.Length + 1), sb.ToString(s, l));
                        }
                        break;
                }
            }
            return sb.ToString();
        }

        private static string[] LoadSeedReports()
        {
            string root = FuzzSupport.FindRepoRoot();
            var list = new List<string>();
            string samplesDir = Path.Combine(root, "samples", "features");
            if (Directory.Exists(samplesDir))
            {
                foreach (string file in Directory.EnumerateFiles(samplesDir, "*.report.xml"))
                    list.Add(File.ReadAllText(file, Encoding.UTF8));
            }
            string allFeatures = Path.Combine(root, "tests", "SimpleReports.Core.Tests", "Definition", "AllFeatures.report.xml");
            if (File.Exists(allFeatures))
                list.Add(File.ReadAllText(allFeatures, Encoding.UTF8));
            return list.ToArray();
        }
    }
}
