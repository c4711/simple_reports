using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using SimpleReports.Cli;
using SimpleReports.PageModel;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.Cli.Tests
{
    /// <summary>T-CLI-06 and T-CB-06 (AD46): a report without pages in sr render, dump-layout and diff.</summary>
    public sealed class EmptyRunTests : IDisposable
    {
        private const string Now = "2026-12-01T09:00:00";
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "sr-emptyrun-" + Guid.NewGuid().ToString("N"));

        public EmptyRunTests()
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

        /// <summary>A report that suppresses printing without records; its data file has <paramref name="rows"/> rows.</summary>
        private string Report(string folder, int rows)
        {
            string dir = Path.Combine(_dir, folder);
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "e.report.xml");
            File.WriteAllText(path, "<Report xmlns=\"urn:simplereports:v1\" name=\"e\"><Options suppressIfNoRecords=\"true\"/>"
                + "<Data><Table name=\"o\" alias=\"o\"><Field name=\"id\" type=\"number\"/></Table></Data><Sections>"
                + "<ReportHeader height=\"20\"><Text x=\"0\" y=\"0\" w=\"200\" h=\"14\" font=\"Liberation Sans\">Head</Text></ReportHeader>"
                + "<Details height=\"14\"><Field x=\"0\" y=\"0\" w=\"200\" h=\"14\" font=\"Liberation Sans\" value=\"{o.id}\"/></Details></Sections></Report>");
            File.WriteAllText(Path.Combine(dir, "e.data.csv"), "o.id\n" + string.Concat(Enumerable.Range(1, rows).Select(i => i + "\n")));
            return path;
        }

        [Fact]
        public void RenderWritesNothingAndDeletesTheFilesOfAnEarlierRun()
        {
            string report = Report("a", 2), dir = Path.GetDirectoryName(report)!;
            Assert.Equal(Program.ExitOk, Run("render", report, "--fonts", TestPaths.Fonts, "--now", Now, "--png").Exit);
            Assert.True(File.Exists(Path.Combine(dir, "e.pdf")) && File.Exists(Path.Combine(dir, "e-1.png")));

            File.WriteAllText(Path.Combine(dir, "e.data.csv"), "o.id\n");
            var (exit, output, _) = Run("render", report, "--fonts", TestPaths.Fonts, "--now", Now, "--png");
            Assert.Equal(Program.ExitOk, exit);
            Assert.Contains("No pages: 0 records", output);
            Assert.Contains("e.pdf, e-1.png", output);
            Assert.Empty(Directory.GetFiles(dir, "e*.p*"));

            (exit, output, _) = Run("render", report, "--fonts", TestPaths.Fonts, "--now", Now, "--format", "json");
            Assert.Equal(Program.ExitOk, exit);
            using JsonDocument json = JsonDocument.Parse(output);
            Assert.Equal(0, json.RootElement.GetProperty("outputs").GetArrayLength());
        }

        [Fact]
        public void TheEmptyPageModelReadsBackAndComparesWithAnEmptyCrystalRun()
        {
            string report = Report("b", 0), dir = Path.GetDirectoryName(report)!;
            string model = Path.Combine(dir, "ours.pagemodel.json");
            Assert.Equal(Program.ExitOk, Run("dump-layout", report, "--fonts", TestPaths.Fonts, "--now", Now, "--out", model).Exit);
            Assert.Empty(PageModelJsonReader.Read(File.ReadAllText(model)).Pages);

            string empty = Path.Combine(dir, "crystal.empty.json");
            File.WriteAllText(empty, "{ \"pages\": 0 }\n");
            var (exit, output, _) = Run("diff", empty, model);
            Assert.True(exit == Program.ExitOk, output);
            Assert.Contains("level 1 PASS (pages 0 vs 0)", output);
            Assert.Contains("No pixel comparison", File.ReadAllText(Path.Combine(dir, "ours.diff.json")));
        }

        [Fact]
        public void ZeroPagesOnOneSideFailLevelOneInBothDirections()
        {
            // Ours without pages against Crystal's PDF.
            string full = Report("full", 3), fullDir = Path.GetDirectoryName(full)!;
            Assert.Equal(Program.ExitOk, Run("render", full, "--fonts", TestPaths.Fonts, "--now", Now, "--out", Path.Combine(fullDir, "crystal.pdf")).Exit);
            File.WriteAllText(Path.Combine(fullDir, "e.data.csv"), "o.id\n");
            Assert.Equal(Program.ExitOk, Run("dump-layout", full, "--fonts", TestPaths.Fonts, "--now", Now, "--out", Path.Combine(fullDir, "ours.pagemodel.json")).Exit);

            // Ours with a page against an empty Crystal run.
            string some = Report("some", 3), someDir = Path.GetDirectoryName(some)!;
            Assert.Equal(Program.ExitOk, Run("dump-layout", some, "--fonts", TestPaths.Fonts, "--now", Now, "--out", Path.Combine(someDir, "ours.pagemodel.json")).Exit);
            File.WriteAllText(Path.Combine(someDir, "crystal.empty.json"), "{ \"pages\": 0 }\n");

            // Both references in one folder: an error.
            string both = Report("both", 0), bothDir = Path.GetDirectoryName(both)!;
            Assert.Equal(Program.ExitOk, Run("dump-layout", both, "--fonts", TestPaths.Fonts, "--now", Now, "--out", Path.Combine(bothDir, "ours.pagemodel.json")).Exit);
            File.WriteAllText(Path.Combine(bothDir, "crystal.empty.json"), "{ \"pages\": 0 }\n");
            File.Copy(Path.Combine(fullDir, "crystal.pdf"), Path.Combine(bothDir, "crystal.pdf"));

            // And one that passes.
            string pass = Report("pass", 0), passDir = Path.GetDirectoryName(pass)!;
            Assert.Equal(Program.ExitOk, Run("dump-layout", pass, "--fonts", TestPaths.Fonts, "--now", Now, "--out", Path.Combine(passDir, "ours.pagemodel.json")).Exit);
            File.WriteAllText(Path.Combine(passDir, "crystal.empty.json"), "{ \"pages\": 0 }\n");

            var (exit, output, _) = Run("diff", "--batch", _dir, "--no-pixels", "--format", "json");
            Assert.Equal(Program.ExitReportErrors, exit);
            using JsonDocument json = JsonDocument.Parse(output);
            var results = json.RootElement.GetProperty("comparisons").EnumerateArray().ToDictionary(c => c.GetProperty("name").GetString()!, c => c.GetProperty("result").GetString());
            Assert.Equal("fail", results["full"]);
            Assert.Equal("fail", results["some"]);
            Assert.Equal("error", results["both"]);
            Assert.Equal("pass", results["pass"]);

            // A file that is no empty run.
            File.WriteAllText(Path.Combine(passDir, "crystal.empty.json"), "{ \"pages\": 2 }");
            Assert.Contains("SR5040", Run("diff", Path.Combine(passDir, "crystal.empty.json"), Path.Combine(passDir, "ours.pagemodel.json")).Out);
        }
    }
}
