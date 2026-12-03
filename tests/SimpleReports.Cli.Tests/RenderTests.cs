using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using SimpleReports.Cli;
using SimpleReports.Tests;
using SkiaSharp;
using Xunit;

namespace SimpleReports.Cli.Tests
{
    /// <summary>
    /// <c>sr render</c> (WP12): T-CLI-01 (PDF, exit codes), T-CLI-03 (<c>&lt;SampleData&gt;</c> and data files next to the
    /// report, C8), T-CLI-04 (<c>--png</c> and <c>--overlay</c> images with element bounds and names, C9).
    /// </summary>
    public sealed class RenderTests : IDisposable
    {
        private const string Now = "2026-11-24T09:00:00";
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "sr-render-" + Guid.NewGuid().ToString("N"));

        public RenderTests()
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

        private static string SampleData => Path.Combine(TestPaths.Root, "samples", "features", "09_sample_data.report.xml");

        /// <summary>A4 without margins: page header 20 pt, then one 14 pt details section per order with its customer at 0, 0, 200 × 14.</summary>
        private string Orders(string? csv = "o.id,o.customer\n1,Bäckerei Krume\n2,Café Kringel\n", string sampleData = "")
        {
            string path = Path.Combine(_dir, "orders.report.xml");
            File.WriteAllText(path,
                "<Report xmlns=\"urn:simplereports:v1\" name=\"orders\">\n"
                + "  <Data><Table name=\"o\" alias=\"o\"><Field name=\"id\" type=\"number\"/><Field name=\"customer\" type=\"string\"/></Table></Data>\n"
                + "  " + sampleData + "\n"
                + "  <Sections>\n"
                + "    <PageHeader height=\"20\"><Text x=\"0\" y=\"0\" w=\"200\" h=\"14\" font=\"Liberation Sans\">Orders</Text></PageHeader>\n"
                + "    <Details height=\"14\"><Field name=\"Customer\" x=\"0\" y=\"0\" w=\"200\" h=\"14\" font=\"Liberation Sans\" value=\"{o.customer}\"/></Details>\n"
                + "  </Sections>\n</Report>\n");
            if (csv != null) File.WriteAllText(Path.Combine(_dir, "orders.data.csv"), csv);
            return path;
        }

        private string Copy(string report)
        {
            string path = Path.Combine(_dir, Path.GetFileName(report));
            File.Copy(report, path);
            return path;
        }

        // ------------------------------------------------------------------ T-CLI-01

        /// <summary>
        /// The trimmed runtimes folder of the built sr.exe still holds the Windows assembly of Microsoft.Data.SqlClient: without it
        /// --database fails with "not supported on this platform", which tests in their own process do not notice.
        /// </summary>
        [Fact]
        public void TheBuiltToolCanReachSqlServer()
        {
            string output = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);   // …/bin/<configuration>/net10.0
            string cli = Path.Combine(TestPaths.Root, "src", "SimpleReports.Cli", "bin", Path.GetFileName(Path.GetDirectoryName(output)!), "net10.0");
            Assert.True(File.Exists(Path.Combine(cli, "Microsoft.Data.SqlClient.dll"))
                || Directory.GetFiles(Path.Combine(cli, "runtimes", "win", "lib"), "Microsoft.Data.SqlClient.dll", SearchOption.AllDirectories).Length > 0);
            Assert.NotEmpty(Directory.GetFiles(Path.Combine(cli, "runtimes", "win-x64", "native"), "*SqlClient*", SearchOption.TopDirectoryOnly));
        }

        [Fact]
        public void WritesThePdfNextToTheReport()
        {
            var (exit, output, _) = Run("render", Orders(), "--fonts", TestPaths.Fonts, "--now", Now);
            Assert.True(exit == Program.ExitOk, output);
            string pdf = Path.Combine(_dir, "orders.pdf");
            Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(File.ReadAllBytes(pdf), 0, 5));
            Assert.Contains("Wrote " + pdf + ": 1 page, 2 records.", output);
            Assert.Contains("1 file: 0 errors, 0 warnings.", output);
        }

        [Fact]
        public void TheSameInputGivesTheSamePdf()
        {
            // C4: with --now the PDF does not depend on the clock.
            string report = Orders();
            string a = Path.Combine(_dir, "a.pdf"), b = Path.Combine(_dir, "b.pdf");
            Assert.Equal(Program.ExitOk, Run("render", report, "--fonts", TestPaths.Fonts, "--now", Now, "--out", a).Exit);
            Assert.Equal(Program.ExitOk, Run("render", report, "--fonts", TestPaths.Fonts, "--now", Now, "--out", b).Exit);
            Assert.Equal(File.ReadAllBytes(a), File.ReadAllBytes(b));
        }

        [Fact]
        public void AReportWithErrorsWritesNothingAndExitsWithOne()
        {
            string report = Orders();
            File.WriteAllText(report, File.ReadAllText(report).Replace("{o.customer}", "{o.custome}"));
            var (exit, output, _) = Run("render", report, "--fonts", TestPaths.Fonts, "--now", Now, "--png");
            Assert.Equal(Program.ExitReportErrors, exit);
            Assert.Contains("error SR1101", output);
            Assert.Empty(Directory.GetFiles(_dir, "*.pdf").Concat(Directory.GetFiles(_dir, "*.png")));
        }

        [Fact]
        public void NoDataIsSR3004WithAHint()
        {
            var (exit, output, _) = Run("render", Orders(csv: null), "--fonts", TestPaths.Fonts, "--now", Now);
            Assert.Equal(Program.ExitReportErrors, exit);
            Assert.Contains("error SR3004", output);
            Assert.Contains("<SampleData>", output);
        }

        [Fact]
        public void AnOutputThatCannotBeWrittenIsSR5002()
        {
            string pdf = Path.Combine(_dir, "no-such-folder", "orders.pdf");
            var (exit, output, _) = Run("render", Orders(), "--fonts", TestPaths.Fonts, "--now", Now, "--out", pdf);
            Assert.Equal(Program.ExitReportErrors, exit);
            Assert.Contains("error SR5002", output);
        }

        [Fact]
        public void JsonOutputListsTheFilesWrittenAndFollowsTheSchema()
        {
            var (exit, output, _) = Run("render", Orders(), "--fonts", TestPaths.Fonts, "--now", Now, "--png", "--format", "json");
            Assert.Equal(Program.ExitOk, exit);
            using JsonDocument schema = JsonDocument.Parse(Program.DiagnosticsSchema);
            using JsonDocument result = JsonDocument.Parse(output);
            CliTests.AssertMatches(schema.RootElement, result.RootElement, "$");
            Assert.Equal("render", result.RootElement.GetProperty("command").GetString());
            Assert.Equal(new[] { Path.Combine(_dir, "orders.pdf"), Path.Combine(_dir, "orders-1.png") },
                result.RootElement.GetProperty("outputs").EnumerateArray().Select(e => e.GetString()));
        }

        [Theory]
        [InlineData("render")]
        [InlineData("render a.report.xml b.report.xml")]
        [InlineData("render x.report.xml --dpi 10")]
        [InlineData("render x.report.xml --dpi many")]
        [InlineData("render x.report.xml --png --pages 3-1")]
        [InlineData("render x.report.xml --png --pages one")]
        [InlineData("render x.report.xml --pages 1")]
        [InlineData("render x.report.xml --database Orders")]
        [InlineData("render x.report.xml --colour")]
        [InlineData("render x.report.xml --now yesterday")]
        public void UsageErrorsExitWithTwo(string commandLine)
        {
            string? server = Environment.GetEnvironmentVariable("SR_SERVER");
            Environment.SetEnvironmentVariable("SR_SERVER", null);
            try
            {
                var (exit, _, error) = Run(commandLine.Split(' '));
                Assert.Equal(Program.ExitUsage, exit);
                Assert.NotEqual("", error);
            }
            finally
            {
                Environment.SetEnvironmentVariable("SR_SERVER", server);
            }
        }

        // ------------------------------------------------------------------ T-CLI-03 (C8)

        [Fact]
        public void SampleDataInTheReportIsUsedWhenThereIsNoDataFile()
        {
            // The feature sample has JSON rows for the main report and CSV rows for its subreport, and no data file.
            string report = Copy(SampleData);
            var (exit, output, _) = Run("render", report, "--fonts", TestPaths.Fonts, "--now", Now);
            Assert.True(exit == Program.ExitOk, output);
            Assert.Contains(": 1 page, 3 records.", output);

            string layout = Run("dump-layout", report, "--fonts", TestPaths.Fonts, "--now", Now).Out;
            Assert.Contains("\"text\": \"Café Kringel & Söhne\"", layout);
            Assert.Contains("\"text\": \"Kringel, groß\"", layout);
        }

        [Fact]
        public void ADataFileNextToTheReportWinsOverSampleData()
        {
            string report = Copy(SampleData);
            File.WriteAllText(Path.Combine(_dir, "09_sample_data.data.json"),
                "[{ \"ord.OrderNo\": 1001, \"ord.Customer\": \"From the data file\", \"ord.Date\": \"2026-11-02\", \"ord.Paid\": true }]");
            string layout = Run("dump-layout", report, "--fonts", TestPaths.Fonts, "--now", Now).Out;
            Assert.Contains("From the data file", layout);
            Assert.DoesNotContain("Bäckerei Krume", layout);
            Assert.Contains("Kringel, groß", layout);   // the subreport still reads its <SampleData>

            File.WriteAllText(Path.Combine(_dir, "09_sample_data.Items.csv"), "item.OrderNo,item.Article,item.Qty\n1001,From the items file,1\n");
            layout = Run("dump-layout", report, "--fonts", TestPaths.Fonts, "--now", Now).Out;
            Assert.Contains("From the items file", layout);
            Assert.DoesNotContain("Kringel, groß", layout);
        }

        [Fact]
        public void ExplicitDataWinsOverSampleData()
        {
            string report = Orders(csv: null, sampleData: "<SampleData>[{ \"o.id\": 1, \"o.customer\": \"From SampleData\" }]</SampleData>");
            string data = Path.Combine(_dir, "other.json");
            File.WriteAllText(data, "[{ \"o.id\": 7, \"o.customer\": \"From --data\" }]");
            string layout = Run("dump-layout", report, "--fonts", TestPaths.Fonts, "--now", Now, "--data", data).Out;
            Assert.Contains("From --data", layout);
            Assert.DoesNotContain("From SampleData", layout);
            Assert.Contains("From SampleData", Run("dump-layout", report, "--fonts", TestPaths.Fonts, "--now", Now).Out);
        }

        [Fact]
        public void EmptySampleDataIsAReportWithoutRows()
        {
            // T-CLI-05 task 02, finding 13: [] has no columns to check; the report renders without rows.
            string report = Orders(csv: null, sampleData: "<SampleData>[]</SampleData>");
            var (exit, output, _) = Run("render", report, "--fonts", TestPaths.Fonts, "--now", Now);
            Assert.True(exit == Program.ExitOk, output);
            Assert.Contains(": 1 page, 0 records.", output);
            Assert.Contains("1 file: 0 errors, 0 warnings.", Run("validate", report, "--fonts", TestPaths.Fonts).Out);
        }

        // ------------------------------------------------------------------ T-CLI-04 (C9)

        private static SKBitmap Load(string path)
        {
            using (FileStream stream = File.OpenRead(path)) return SKBitmap.Decode(stream);
        }

        private static bool IsWhite(SKColor c) => c.Red > 240 && c.Green > 240 && c.Blue > 240;

        private static bool IsElementColor(SKColor c) => c.Red > 150 && c.Green < 130 && c.Blue > 60 && c.Blue < 180;

        [Fact]
        public void PngWritesOneImagePerPageAtTheResolution()
        {
            // A5 (419.53 × 595.28 pt) at 72 dpi is 420 × 595 pixels.
            string report = Copy(SampleData);
            var (exit, output, _) = Run("render", report, "--fonts", TestPaths.Fonts, "--now", Now, "--png", "--dpi", "72");
            Assert.True(exit == Program.ExitOk, output);
            using (SKBitmap page = Load(Path.Combine(_dir, "09_sample_data-1.png")))
            {
                Assert.InRange(page.Width, 419, 420);
                Assert.InRange(page.Height, 595, 596);
                Assert.Contains(Enumerable.Range(0, page.Width).SelectMany(x => Enumerable.Range(0, page.Height).Select(y => page.GetPixel(x, y))), c => c.Red < 60);
            }
            Assert.Empty(Directory.GetFiles(_dir, "*.overlay.png"));
            Assert.Contains("Wrote 1 image at 72 dpi: 09_sample_data-1.png", output);
        }

        [Fact]
        public void OverlayDrawsTheBoxAndNameOfEachElement()
        {
            // The first order's customer field is at 0, 20 (pt) with 200 × 14: at 144 dpi its top edge is row 40, from
            // column 0 to 400. Right of the text the plain image is white there, the overlay draws the frame; its name
            // "Customer" is written into the top left of the box.
            var (exit, output, _) = Run("render", Orders(), "--fonts", TestPaths.Fonts, "--now", Now, "--png", "--overlay", "--dpi", "144");
            Assert.True(exit == Program.ExitOk, output);
            using (SKBitmap plain = Load(Path.Combine(_dir, "orders-1.png")))
            using (SKBitmap overlay = Load(Path.Combine(_dir, "orders-1.overlay.png")))
            {
                Assert.Equal((plain.Width, plain.Height), (overlay.Width, overlay.Height));
                foreach (int x in new[] { 300, 350, 390 })
                {
                    Assert.True(IsWhite(plain.GetPixel(x, 40)), "plain at " + x);
                    Assert.True(IsElementColor(overlay.GetPixel(x, 40)), "overlay at " + x + ": " + overlay.GetPixel(x, 40));
                    Assert.True(IsElementColor(overlay.GetPixel(x, 40 + 28)), "bottom edge at " + x);
                }
                Assert.True(IsElementColor(overlay.GetPixel(0, 50)) || IsElementColor(overlay.GetPixel(1, 50)), "left edge");

                // The name: element-colored text pixels inside the box's top left, where the plain image has the
                // customer's text in black, not in that color.
                int named = 0;
                for (int x = 2; x < 80; x++)
                    for (int y = 42; y < 60; y++)
                        if (IsElementColor(overlay.GetPixel(x, y)) && !IsElementColor(plain.GetPixel(x, y))) named++;
                Assert.True(named > 20, "Only " + named + " pixels of the element's name.");
            }
        }

        [Fact]
        public void PagesSelectsTheImagesAndStaleImagesAreRemoved()
        {
            string report = Orders("o.id,o.customer\n" + string.Join("\n", Enumerable.Range(1, 120).Select(i => i + ",Customer " + i)) + "\n");
            var (exit, output, _) = Run("render", report, "--fonts", TestPaths.Fonts, "--now", Now, "--png", "--dpi", "36", "--pages", "2-3");
            Assert.True(exit == Program.ExitOk, output);
            Assert.Contains(": 3 pages, 120 records.", output);
            Assert.Equal(new[] { "orders-2.png", "orders-3.png" }, Directory.GetFiles(_dir, "*.png").Select(Path.GetFileName).OrderBy(f => f, StringComparer.Ordinal));

            // Fewer rows: one page. The images of pages 2 and 3 are left from the earlier render and go.
            File.WriteAllText(Path.Combine(_dir, "orders.data.csv"), "o.id,o.customer\n1,Only\n");
            File.WriteAllText(Path.Combine(_dir, "orders-2.overlay.png"), "");
            File.WriteAllText(Path.Combine(_dir, "orders-x.png"), "");
            (exit, output, _) = Run("render", report, "--fonts", TestPaths.Fonts, "--now", Now, "--png", "--dpi", "36");
            Assert.True(exit == Program.ExitOk, output);
            Assert.Equal(new[] { "orders-1.png", "orders-x.png" }, Directory.GetFiles(_dir, "*.png").Select(Path.GetFileName).OrderBy(f => f, StringComparer.Ordinal));
        }
    }
}
