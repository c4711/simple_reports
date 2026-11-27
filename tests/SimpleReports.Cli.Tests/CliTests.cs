using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Xml;
using System.Xml.Schema;
using SimpleReports.Cli;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.Cli.Tests
{
    /// <summary>T-CLI-01 and T-CLI-02 for the WP2 commands validate and schema.</summary>
    public sealed class CliTests
    {
        private static (int Exit, string Out, string Err) Run(params string[] args)
        {
            var output = new StringWriter();
            var error = new StringWriter();
            int exit = Program.Run(args, output, error);
            return (exit, output.ToString(), error.ToString());
        }

        private static string Sample => Path.Combine(TestPaths.Root, "samples", "spike", "orders.report.xml");

        private static string WriteReport(string sectionsBody)
        {
            string dir = Path.Combine(Path.GetTempPath(), "sr-cli-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "bad.report.xml");
            File.WriteAllText(path,
                "<Report xmlns=\"urn:simplereports:v1\" name=\"bad\">\n"
                + "  <Data><Table name=\"t\" alias=\"t\"><Field name=\"amount\" type=\"number\"/></Table></Data>\n"
                + "  <Sections>\n    <Details height=\"14\">\n      " + sectionsBody + "\n    </Details>\n  </Sections>\n</Report>\n");
            return path;
        }

        [Fact]
        public void ValidReportExitsWithZero()
        {
            var (exit, output, _) = Run("validate", Sample, "--fonts", TestPaths.Fonts);
            Assert.Equal(Program.ExitOk, exit);
            Assert.Contains("1 file: 0 errors,", output);
        }

        [Fact]
        public void ReportErrorsExitWithOneAndAreReportedAsText()
        {
            string path = WriteReport("<Field x=\"0\" y=\"0\" w=\"50\" h=\"14\" font=\"Liberation Sans\" value=\"{t.amout}\"/>");
            var (exit, output, _) = Run("validate", path, "--fonts", TestPaths.Fonts);
            Assert.Equal(Program.ExitReportErrors, exit);
            Assert.Contains("bad.report.xml(5,", output);
            Assert.Contains("error SR1101: Unknown field {t.amout}. Did you mean {t.amount}?", output);
            Assert.Contains("1 file: 1 error, 0 warnings.", output);
        }

        [Fact]
        public void JsonDiagnosticsFollowThePublishedSchema()
        {
            // T-CLI-02: code, severity, file, line, column, message and suggestion, as the JSON schema requires.
            string path = WriteReport("<Field x=\"0\" y=\"0\" w=\"50\" h=\"14\" valeu=\"{t.amount}\"/>");
            var (exit, output, _) = Run("validate", path, "--format", "json", "--fonts", TestPaths.Fonts);
            Assert.Equal(Program.ExitReportErrors, exit);

            using JsonDocument schema = JsonDocument.Parse(Program.DiagnosticsSchema);
            using JsonDocument result = JsonDocument.Parse(output);
            AssertMatches(schema.RootElement, result.RootElement, "$");

            JsonElement[] diagnostics = result.RootElement.GetProperty("diagnostics").EnumerateArray().ToArray();
            JsonElement unknown = diagnostics.Single(d => d.GetProperty("message").GetString()!.StartsWith("Unknown attribute 'valeu'", StringComparison.Ordinal));
            Assert.Equal("SR1001", unknown.GetProperty("code").GetString());
            Assert.Equal("value", unknown.GetProperty("suggestion").GetString());
            Assert.Equal(5, unknown.GetProperty("line").GetInt32());
            Assert.True(unknown.GetProperty("column").GetInt32() > 1);
            Assert.EndsWith("bad.report.xml", unknown.GetProperty("file").GetString());
            Assert.True(result.RootElement.GetProperty("summary").GetProperty("errors").GetInt32() >= 1);
        }

        /// <summary>A small check of the subset of JSON Schema that diagnostics.schema.json uses.</summary>
        internal static void AssertMatches(JsonElement schema, JsonElement value, string path)
        {
            if (schema.TryGetProperty("const", out JsonElement constant))
                Assert.True(constant.GetRawText() == value.GetRawText(), path + " must be " + constant.GetRawText());
            if (schema.TryGetProperty("enum", out JsonElement allowed))
                Assert.True(allowed.EnumerateArray().Any(a => a.GetRawText() == value.GetRawText()), path + " not in enum: " + value.GetRawText());
            if (schema.TryGetProperty("type", out JsonElement type))
            {
                string[] types = type.ValueKind == JsonValueKind.Array ? type.EnumerateArray().Select(t => t.GetString()!).ToArray() : new[] { type.GetString()! };
                Assert.True(types.Any(t => Is(t, value)), path + " is not " + string.Join("|", types));
            }
            if (schema.TryGetProperty("pattern", out JsonElement pattern) && value.ValueKind == JsonValueKind.String)
                Assert.Matches(pattern.GetString()!, value.GetString()!);
            if (value.ValueKind == JsonValueKind.Object && schema.TryGetProperty("properties", out JsonElement properties))
            {
                if (schema.TryGetProperty("required", out JsonElement required))
                    foreach (JsonElement name in required.EnumerateArray())
                        Assert.True(value.TryGetProperty(name.GetString()!, out _), path + " lacks " + name.GetString());
                foreach (JsonProperty p in value.EnumerateObject())
                {
                    Assert.True(properties.TryGetProperty(p.Name, out JsonElement sub), path + " has unexpected property " + p.Name);
                    AssertMatches(sub, p.Value, path + "." + p.Name);
                }
            }
            if (value.ValueKind == JsonValueKind.Array && schema.TryGetProperty("items", out JsonElement items))
            {
                int i = 0;
                foreach (JsonElement item in value.EnumerateArray()) AssertMatches(items, item, path + "[" + i++ + "]");
            }
        }

        private static bool Is(string type, JsonElement value) => type switch
        {
            "object" => value.ValueKind == JsonValueKind.Object,
            "array" => value.ValueKind == JsonValueKind.Array,
            "string" => value.ValueKind == JsonValueKind.String,
            "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
            "null" => value.ValueKind == JsonValueKind.Null,
            _ => false,
        };

        [Theory]
        [InlineData("")]
        [InlineData("frobnicate")]
        [InlineData("validate")]
        [InlineData("validate x.report.xml --format yaml")]
        [InlineData("validate x.report.xml --colour")]
        [InlineData("validate x.report.xml --culture xx-NOPE")]
        [InlineData("schema nope")]
        [InlineData("functions --format yaml")]
        [InlineData("functions NoSuchFunction")]
        [InlineData("reference --bogus")]
        public void UsageErrorsExitWithTwo(string commandLine)
        {
            var (exit, output, error) = Run(commandLine.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
            Assert.Equal(Program.ExitUsage, exit);
            Assert.True(output.Length + error.Length > 0);
        }

        [Fact]
        public void MissingFileIsAReportError()
        {
            var (exit, output, _) = Run("validate", Path.Combine(TestPaths.Root, "no-such.report.xml"), "--fonts", TestPaths.Fonts);
            Assert.Equal(Program.ExitReportErrors, exit);
            Assert.Contains("SR1002", output);
        }

        [Fact]
        public void FunctionsListsTheLanguage()
        {
            // T-CLI-01 (sr functions), C5: every function with signature, description and example, plus keywords.
            var (exit, output, _) = Run("functions");
            Assert.Equal(Program.ExitOk, exit);
            foreach (string name in new[] { "ToText (also CStr)", "Round", "Mid", "IsNull", "Sum", "Previous", "IIf", "Date", "Val", "ReplicateString" })
                Assert.Contains("\n" + name, output.Replace("\r\n", "\n"));
            Assert.Contains("ToText(x: number|currency[, decimals: number[, thousands: string[, decimalPoint: string]]]) → string", output);
            Assert.Contains("Round(x: number|currency[, decimals: number]) → same type as x", output);
            Assert.Contains("== Special fields", output);
            Assert.Contains("Today → date", output);
            Assert.Contains("== Operators", output);
        }

        [Fact]
        public void FunctionsFiltersByNameAndWritesJson()
        {
            var (exit, output, _) = Run("functions", "cstr", "--format", "json");
            Assert.Equal(Program.ExitOk, exit);
            using (JsonDocument doc = JsonDocument.Parse(output))
            {
                JsonElement f = Assert.Single(doc.RootElement.GetProperty("functions").EnumerateArray());
                Assert.Equal("ToText", f.GetProperty("name").GetString());
                Assert.Equal("CStr", f.GetProperty("aliases")[0].GetString());
                Assert.True(f.GetProperty("signatures").GetArrayLength() >= 3);
                Assert.False(doc.RootElement.TryGetProperty("operators", out _));
            }
        }

        [Fact]
        public void SchemaPrintsTheXsd()
        {
            var (exit, output, _) = Run("schema");
            Assert.Equal(Program.ExitOk, exit);
            var set = new XmlSchemaSet();
            using (var reader = XmlReader.Create(new StringReader(output)))
                set.Add(null, reader);
            set.Compile();
            Assert.Contains(set.GlobalElements.Names.Cast<XmlQualifiedName>(), n => n.Name == "Report" && n.Namespace == "urn:simplereports:v1");
        }

        [Fact]
        public void SchemaPrintsTheDiagnosticsJsonSchema()
        {
            var (exit, output, _) = Run("schema", "diagnostics");
            Assert.Equal(Program.ExitOk, exit);
            using JsonDocument schema = JsonDocument.Parse(output);
            Assert.Equal("urn:simplereports:cli:diagnostics:v1", schema.RootElement.GetProperty("$id").GetString());
        }

        [Fact]
        public void HelpAndVersion()
        {
            Assert.Equal(Program.ExitOk, Run("--help").Exit);
            var (exit, output, _) = Run("--version");
            Assert.Equal(Program.ExitOk, exit);
            Assert.StartsWith("sr ", output);
        }
    }
}
