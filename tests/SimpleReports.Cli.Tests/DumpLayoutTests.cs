using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using SimpleReports.Cli;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.Cli.Tests
{
    /// <summary>
    /// T-CLI-01 for <c>sr dump-layout</c> (WP9): every golden report with its data files next to it gives its golden Page
    /// Model; missing data, broken data and bad options give exit codes 1 and 2.
    /// </summary>
    public sealed class DumpLayoutTests : IDisposable
    {
        private const string Now = "2026-11-24T09:00:00";
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "sr-dump-" + Guid.NewGuid().ToString("N"));

        public DumpLayoutTests()
        {
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            Directory.Delete(_dir, true);
        }

        private static string Golden => Path.Combine(TestPaths.Root, "tests", "layout", "golden");

        public static IEnumerable<object[]> GoldenReports() =>
            Directory.GetFiles(Golden, "*.report.xml").OrderBy(f => f, StringComparer.Ordinal).Select(f => new object[] { Path.GetFileName(f).Replace(".report.xml", "") });

        private static (int Exit, string Out, string Err) Run(params string[] args)
        {
            var output = new StringWriter();
            var error = new StringWriter();
            int exit = Program.Run(args, output, error);
            return (exit, output.ToString(), error.ToString());
        }

        [Theory]
        [MemberData(nameof(GoldenReports))]
        public void GoldenReportsGiveTheirGoldenPageModel(string name)
        {
            // Data files are found next to the report: name.data.json and name.<Subreport>.json.
            var (exit, output, error) = Run("dump-layout", Path.Combine(Golden, name + ".report.xml"), "--fonts", TestPaths.Fonts, "--now", Now);
            Assert.True(exit == Program.ExitOk, error);
            Assert.Equal(File.ReadAllText(Path.Combine(Golden, name + ".pagemodel.json")).Replace("\r\n", "\n"), output);
        }

        private string Report(string data)
        {
            string path = Path.Combine(_dir, "orders.report.xml");
            File.WriteAllText(path,
                "<Report xmlns=\"urn:simplereports:v1\" name=\"orders\">\n"
                + "  <Parameters><Parameter name=\"Title\" type=\"string\" default=\"Orders\"/></Parameters>\n"
                + "  <Data><Table name=\"o\" alias=\"o\"><Field name=\"id\" type=\"number\"/><Field name=\"customer\" type=\"string\"/></Table></Data>\n"
                + "  <Sections>\n"
                + "    <PageHeader height=\"20\"><Field x=\"0\" y=\"0\" w=\"200\" h=\"14\" font=\"Liberation Sans\" value=\"{?Title}\"/></PageHeader>\n"
                + "    <Details height=\"14\"><Field x=\"0\" y=\"0\" w=\"200\" h=\"14\" font=\"Liberation Sans\" value=\"{o.customer}\"/></Details>\n"
                + "  </Sections>\n</Report>\n");
            if (data != null) File.WriteAllText(Path.Combine(_dir, "orders.data.csv"), data);
            return path;
        }

        [Fact]
        public void CsvDataParametersAndOutFile()
        {
            string report = Report("o.id,o.customer\n1,Bäckerei Krume\n2,Café Kringel\n");
            string outFile = Path.Combine(_dir, "orders.pagemodel.json");
            var (exit, output, _) = Run("dump-layout", report, "--fonts", TestPaths.Fonts, "--now", Now, "--param", "Title=Open orders", "--out", outFile);
            Assert.Equal(Program.ExitOk, exit);
            Assert.Contains("1 file: 0 errors, 0 warnings.", output);
            string json = File.ReadAllText(outFile);
            Assert.Contains("\"text\": \"Open orders\"", json);
            Assert.Contains("\"text\": \"Café Kringel\"", json);
        }

        [Fact]
        public void ExplicitDataWinsOverTheFileNextToTheReport()
        {
            string report = Report("o.id,o.customer\n1,Next to the report\n");
            string other = Path.Combine(_dir, "other.json");
            File.WriteAllText(other, "[ { \"o.id\": 7, \"o.customer\": \"From --data\" } ]");
            var (exit, output, _) = Run("dump-layout", report, "--fonts", TestPaths.Fonts, "--now", Now, "--data", other);
            Assert.Equal(Program.ExitOk, exit);
            Assert.Contains("From --data", output);
            Assert.DoesNotContain("Next to the report", output);
        }

        [Fact]
        public void NoDataIsSR3004WithAHint()
        {
            var (exit, output, error) = Run("dump-layout", Report(null!), "--fonts", TestPaths.Fonts, "--now", Now);
            Assert.Equal(Program.ExitReportErrors, exit);
            Assert.Equal("", output);
            Assert.Contains("error SR3004", error);
            Assert.Contains("Pass --data", error);
        }

        [Fact]
        public void BrokenDataIsAReportErrorInJson()
        {
            string report = Report("o.id,o.customer\n\"1,unterminated\n");
            var (exit, output, error) = Run("dump-layout", report, "--fonts", TestPaths.Fonts, "--now", Now, "--format", "json");
            Assert.Equal(Program.ExitReportErrors, exit);
            Assert.Equal("", output);
            using (JsonDocument doc = JsonDocument.Parse(error))
            {
                Assert.Equal("dump-layout", doc.RootElement.GetProperty("command").GetString());
                JsonElement d = doc.RootElement.GetProperty("diagnostics")[0];
                Assert.StartsWith("SR30", d.GetProperty("code").GetString());
            }
        }

        [Fact]
        public void TheSameInputGivesTheSameBytes()
        {
            // C4: --now makes the output independent of the clock.
            string report = Path.Combine(Golden, "lay08_spans_and_subreport.report.xml");
            string first = Run("dump-layout", report, "--fonts", TestPaths.Fonts, "--now", Now).Out;
            string second = Run("dump-layout", report, "--fonts", TestPaths.Fonts, "--now", Now).Out;
            Assert.Equal(first, second);
        }

        [Theory]
        [InlineData("dump-layout")]
        [InlineData("dump-layout a.report.xml b.report.xml")]
        [InlineData("dump-layout x.report.xml --now yesterday")]
        [InlineData("dump-layout x.report.xml --param Title")]
        [InlineData("dump-layout x.report.xml --data no-such.json")]
        [InlineData("dump-layout x.report.xml --subreport-data Notes")]
        [InlineData("dump-layout x.report.xml --culture xx-NOPE")]
        [InlineData("dump-layout x.report.xml --format yaml")]
        [InlineData("dump-layout x.report.xml --colour")]
        public void UsageErrorsExitWithTwo(string commandLine)
        {
            var (exit, _, error) = Run(commandLine.Split(' '));
            Assert.Equal(Program.ExitUsage, exit);
            Assert.NotEqual("", error);
        }

        [Fact]
        public void AnUnknownSubreportIsAUsageError()
        {
            string report = Path.Combine(Golden, "lay08_spans_and_subreport.report.xml");
            string data = Path.Combine(_dir, "notes.json");
            File.WriteAllText(data, "[]");
            var (exit, _, error) = Run("dump-layout", report, "--fonts", TestPaths.Fonts, "--subreport-data", "Nope=" + data);
            Assert.Equal(Program.ExitUsage, exit);
            Assert.Contains("its subreports are: Notes", error);
        }
    }
}
