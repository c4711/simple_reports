using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using SimpleReports.Cli;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.Cli.Tests
{
    /// <summary>
    /// T-CLI-01 for <c>sr diff</c> (WP14): its inputs, outputs and exit codes. The reference PDFs are our own; the comparison
    /// itself is tested in SimpleReports.Compare.Tests.
    /// </summary>
    public sealed class DiffTests : IDisposable
    {
        private const string Now = "2026-12-01T09:00:00";
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "sr-diff-" + Guid.NewGuid().ToString("N"));

        public DiffTests()
        {
            Directory.CreateDirectory(_dir);
        }

        public void Dispose()
        {
            Directory.Delete(_dir, true);
        }

        private static (int Exit, string Out, string Err) Run(params string[] args)
        {
            var output = new StringWriter();
            var error = new StringWriter();
            int exit = Program.Run(args, output, error);
            return (exit, output.ToString(), error.ToString());
        }

        private string At(params string[] parts) => Path.Combine(new[] { _dir }.Concat(parts).ToArray());

        /// <summary>A report with one details line per customer; its data file is <c>&lt;name&gt;.data.csv</c>.</summary>
        private string Report(string folder, params string[] customers)
        {
            Directory.CreateDirectory(At(folder));
            string path = At(folder, "orders.report.xml");
            File.WriteAllText(path,
                "<Report xmlns=\"urn:simplereports:v1\" name=\"orders\">"
                + "<Data><Table name=\"o\" alias=\"o\"><Field name=\"customer\" type=\"string\"/></Table></Data><Sections>"
                + "<PageHeader name=\"PH\" height=\"20\"><Text x=\"0\" y=\"0\" w=\"200\" h=\"14\" font=\"Liberation Sans\">Orders</Text></PageHeader>"
                + "<Details name=\"D\" height=\"14\"><Field name=\"Customer\" x=\"0\" y=\"0\" w=\"200\" h=\"14\" font=\"Liberation Sans\" value=\"{o.customer}\"/></Details>"
                + "</Sections></Report>");
            File.WriteAllText(At(folder, "orders.data.csv"), "o.customer\n" + string.Join("\n", customers) + "\n");
            return path;
        }

        /// <summary>The report's PDF.</summary>
        private string Pdf(string report, string name)
        {
            string pdf = Path.Combine(Path.GetDirectoryName(report)!, name);
            var (exit, output, _) = Run("render", report, "--fonts", TestPaths.Fonts, "--now", Now, "--out", pdf);
            Assert.True(exit == Program.ExitOk, output);
            return pdf;
        }

        /// <summary>The report's Page Model.</summary>
        private string Model(string report, string name)
        {
            string file = Path.Combine(Path.GetDirectoryName(report)!, name);
            Assert.Equal(Program.ExitOk, Run("dump-layout", report, "--fonts", TestPaths.Fonts, "--now", Now, "--out", file).Exit);
            return file;
        }

        [Fact]
        public void APageModelThatMatchesPassesAndWritesBothReports()
        {
            string report = Report("a", "Krume", "Kringel");
            string reference = Pdf(report, "reference.pdf"), model = Model(report, "orders.pagemodel.json");
            var (exit, output, _) = Run("diff", reference, model, "--fonts", TestPaths.Fonts);
            Assert.True(exit == Program.ExitOk, output);
            Assert.Contains("orders: PASS; level 1 PASS (pages 1 vs 1); level 2 PASS 100.0 % (3/3)", output);
            Assert.Contains("pixels 100.0 %", output);
            Assert.Contains("Wrote " + At("a", "orders.diff.html"), output);
            using JsonDocument json = JsonDocument.Parse(File.ReadAllText(At("a", "orders.diff.json")));
            Assert.True(json.RootElement.GetProperty("pass").GetBoolean());
        }

        [Fact]
        public void AReportIsRenderedWithTheRenderOptions()
        {
            string reference = Pdf(Report("a", "Krume"), "reference.pdf");
            string report = Report("b", "Kringel");
            string data = At("krume.csv");
            File.WriteAllText(data, "o.customer\nKrume\n");
            Assert.Equal(Program.ExitOk, Run("diff", reference, report, "--data", data, "--fonts", TestPaths.Fonts, "--now", Now, "--out", At("out")).Exit);
            Assert.True(File.Exists(At("out", "orders.diff.html")));
            Assert.False(File.Exists(At("b", "orders.diff.html")));
        }

        [Fact]
        public void ADifferenceExitsWithOne()
        {
            string reference = Pdf(Report("a", "Krume"), "reference.pdf");
            var (exit, output, _) = Run("diff", reference, Report("b", "Kringel"), "--fonts", TestPaths.Fonts, "--now", Now);
            Assert.Equal(Program.ExitReportErrors, exit);
            Assert.Contains("orders: FAIL", output);
            Assert.Contains("content FAIL, missing 1", output);
        }

        [Fact]
        public void APdfOfOursNeedsItsPageModelNextToIt()
        {
            string report = Report("a", "Krume");
            string reference = Pdf(report, "reference.pdf"), ours = Pdf(report, "ours.pdf");
            var (exit, _, error) = Run("diff", reference, ours, "--fonts", TestPaths.Fonts);
            Assert.Equal(Program.ExitUsage, exit);
            Assert.Contains("ours.pagemodel.json", error);
            Model(report, "ours.pagemodel.json");
            Assert.Equal(Program.ExitOk, Run("diff", reference, ours, "--fonts", TestPaths.Fonts).Exit);
        }

        [Fact]
        public void WithoutTheFontFilesThePixelLevelIsLeftOutWithANote()
        {
            string report = Report("a", "Krume");
            string reference = Pdf(report, "reference.pdf"), model = Model(report, "orders.pagemodel.json");
            Directory.CreateDirectory(At("empty"));
            var (exit, output, _) = Run("diff", reference, model, "--fonts", At("empty"));
            Assert.True(exit == Program.ExitOk, output);
            Assert.Contains("Note: No pixel comparison", output);
            Assert.DoesNotContain("; pixels", output);
            Assert.DoesNotContain("Note", Run("diff", reference, model, "--fonts", At("empty"), "--no-pixels").Out);
        }

        [Fact]
        public void ImagesOfAPageModelAreFoundWithImages()
        {
            string golden = Path.Combine(TestPaths.Root, "tests", "layout", "golden");
            string model = At("lay12_images.pagemodel.json"), reference = At("reference.pdf");
            File.Copy(Path.Combine(golden, "lay12_images.pagemodel.json"), model);
            Assert.Equal(Program.ExitOk, Run("render", Path.Combine(golden, "lay12_images.report.xml"), "--fonts", TestPaths.Fonts, "--now", Now, "--out", reference).Exit);
            Assert.Contains("Note: No pixel comparison", Run("diff", reference, model, "--fonts", TestPaths.Fonts).Out);
            Assert.Contains("pixels 100.0 %", Run("diff", reference, model, "--fonts", TestPaths.Fonts, "--images", golden).Out);
        }

        [Fact]
        public void AReferenceThatIsNoPdfIsSR5040()
        {
            string model = Model(Report("a", "Krume"), "orders.pagemodel.json");
            string reference = At("broken.pdf");
            File.WriteAllText(reference, "no PDF");
            var (exit, output, _) = Run("diff", reference, model, "--fonts", TestPaths.Fonts);
            Assert.Equal(Program.ExitReportErrors, exit);
            Assert.Contains("error SR5040", output);
        }

        [Fact]
        public void ABrokenPageModelOrReportIsAReportError()
        {
            string report = Report("a", "Krume");
            string reference = Pdf(report, "reference.pdf");
            string model = At("a", "broken.json");
            File.WriteAllText(model, "{ }");
            var (exit, output, _) = Run("diff", reference, model, "--fonts", TestPaths.Fonts);
            Assert.Equal(Program.ExitReportErrors, exit);
            Assert.Contains("error SR5011", output);

            File.WriteAllText(report, File.ReadAllText(report).Replace("{o.customer}", "{o.custome}"));
            (exit, output, _) = Run("diff", reference, report, "--fonts", TestPaths.Fonts);
            Assert.Equal(Program.ExitReportErrors, exit);
            Assert.Contains("error SR1101", output);
        }

        [Fact]
        public void BatchComparesEverySubfolderAndWritesASummary()
        {
            string good = Report(Path.Combine("batch", "good", "set 1"), "Krume");
            Pdf(good, "crystal.pdf");
            Model(good, "ours.pagemodel.json");
            string bad = Report(Path.Combine("batch", "bad"), "Krume");
            Pdf(bad, "crystal.pdf");
            Model(Report(Path.Combine("batch", "bad"), "Kringel"), "ours.json");
            string half = Report(Path.Combine("batch", "half"), "Krume");
            Pdf(half, "crystal.pdf");
            string broken = Report(Path.Combine("batch", "broken"), "Krume");
            Model(broken, "ours.pagemodel.json");
            File.WriteAllText(At("batch", "broken", "crystal.pdf"), "no PDF");
            Directory.CreateDirectory(At("batch", "other"));

            var (exit, output, _) = Run("diff", "--batch", At("batch"), "--fonts", TestPaths.Fonts, "--dpi", "50");
            Assert.Equal(Program.ExitReportErrors, exit);
            Assert.Contains("good/set 1: PASS", output);
            Assert.Contains("bad: FAIL", output);
            Assert.Contains("half: ERROR; ours.pagemodel.json is missing.", output);
            Assert.Contains("broken: ERROR; Cannot read the reference PDF", output);
            Assert.Contains("1 of 4 pass.", output);
            Assert.True(File.Exists(At("batch", "good", "set 1", "ours.diff.html")));
            Assert.True(File.Exists(At("batch", "bad", "ours.diff.json")));
            string summary = File.ReadAllText(At("batch", "summary.html"));
            Assert.Contains("href=\"good/set%201/ours.diff.html\"", summary);
            Assert.Equal(5, File.ReadAllLines(At("batch", "summary.tsv")).Length);

            foreach (string name in new[] { "bad", "half", "broken" }) Directory.Delete(At("batch", name), true);
            Assert.Equal(Program.ExitOk, Run("diff", "--batch", At("batch"), "--fonts", TestPaths.Fonts, "--no-pixels").Exit);
        }

        [Fact]
        public void JsonOutputFollowsTheSchema()
        {
            string report = Report("a", "Krume");
            string reference = Pdf(report, "reference.pdf"), model = Model(report, "orders.pagemodel.json");
            var (exit, output, _) = Run("diff", reference, model, "--fonts", TestPaths.Fonts, "--format", "json");
            Assert.Equal(Program.ExitOk, exit);
            using JsonDocument schema = JsonDocument.Parse(Program.DiagnosticsSchema);
            using JsonDocument result = JsonDocument.Parse(output);
            CliTests.AssertMatches(schema.RootElement, result.RootElement, "$");
            Assert.Equal("pass", result.RootElement.GetProperty("comparisons").EnumerateArray().Single().GetProperty("result").GetString());
            Assert.Equal(new[] { At("a", "orders.diff.json"), At("a", "orders.diff.html") }, result.RootElement.GetProperty("outputs").EnumerateArray().Select(e => e.GetString()));
        }

        [Theory]
        [InlineData("diff")]
        [InlineData("diff no-such.pdf")]
        [InlineData("diff no-such.pdf no-such.json")]
        [InlineData("diff --batch no-such-folder")]
        [InlineData("diff --batch . x.pdf")]
        [InlineData("diff --batch . --out x")]
        [InlineData("diff --batch . --dpi 10")]
        [InlineData("diff --batch . --dpi 100 --no-pixels")]
        [InlineData("diff --batch . --data x.json")]
        [InlineData("diff --batch . --images no-such-folder")]
        [InlineData("diff --batch . --colour")]
        public void UsageErrorsExitWithTwo(string commandLine)
        {
            var (exit, _, error) = Run(commandLine.Split(' '));
            Assert.Equal(Program.ExitUsage, exit);
            Assert.NotEqual("", error);
        }

        [Fact]
        public void RenderOptionsAndEmptyBatchFoldersAreUsageErrors()
        {
            string report = Report("a", "Krume");
            string reference = Pdf(report, "reference.pdf"), model = Model(report, "orders.pagemodel.json");
            Assert.Equal(Program.ExitUsage, Run("diff", reference, model, "--now", Now).Exit);
            Directory.CreateDirectory(At("none"));
            Assert.Equal(Program.ExitUsage, Run("diff", "--batch", At("none"), "--fonts", TestPaths.Fonts).Exit);
        }
    }
}
