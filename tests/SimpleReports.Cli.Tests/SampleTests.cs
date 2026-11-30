using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using SimpleReports.Cli;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.Cli.Tests
{
    /// <summary>
    /// C5, C8, WP16: the feature samples in samples/features validate cleanly and render with the data files next to
    /// them, through the CLI as a reader of the samples would run them.
    /// </summary>
    public sealed class SampleTests
    {
        private static string Folder => Path.Combine(TestPaths.Root, "samples", "features");

        public static IEnumerable<object[]> Reports() =>
            Directory.GetFiles(Folder, "*.report.xml").OrderBy(f => f, StringComparer.Ordinal).Select(f => new object[] { Path.GetFileName(f) });

        private static (int Exit, string Out, string Err) Run(params string[] args)
        {
            var output = new StringWriter();
            var error = new StringWriter();
            int exit = Program.Run(args, output, error);
            return (exit, output.ToString(), error.ToString());
        }

        [Theory]
        [MemberData(nameof(Reports))]
        public void ValidatesWithoutErrorsOrWarnings(string report)
        {
            // The repository's font folder has only the Liberation fonts: Arial and Times New Roman fall back to them
            // (SR4001). On Windows, with the Windows fonts folder, the samples validate without any warning.
            var (exit, output, _) = Run("validate", Path.Combine(Folder, report), "--fonts", TestPaths.Fonts);
            Assert.Equal(Program.ExitOk, exit);
            string[] other = output.Split('\n').Where(l => l.Contains(": warning ") && !l.Contains(" SR4001:")).ToArray();
            Assert.True(other.Length == 0, string.Join("\n", other));
        }

        [Theory]
        [InlineData("invoice.report.xml")]
        [InlineData("daily_revenue.report.xml")]
        public void TheReportsOfTheSampleApplicationValidate(string report)
        {
            // T-BK-09: sr validate on the report files of samples/Bakery.
            var (exit, output, _) = Run("validate", Path.Combine(TestPaths.Root, "samples", "Bakery", "Reports", report), "--fonts", TestPaths.Fonts);
            Assert.Equal(Program.ExitOk, exit);
            Assert.DoesNotContain(output.Split('\n'), l => l.Contains(": warning ") && !l.Contains(" SR4001:"));
        }

        [Theory]
        [MemberData(nameof(Reports))]
        public void RendersWithTheDataFilesNextToIt(string report)
        {
            string layout = Path.Combine(Path.GetTempPath(), "sr-sample-" + Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var (exit, output, _) = Run("dump-layout", Path.Combine(Folder, report), "--now", "2026-11-24T09:00", "--fonts", TestPaths.Fonts, "--out", layout);
                Assert.True(exit == Program.ExitOk, output);
                Assert.Contains("\"pages\"", File.ReadAllText(layout));
            }
            finally
            {
                File.Delete(layout);
            }
        }

        [Theory]
        [MemberData(nameof(Reports))]
        public void IsDescribedInTheFileAndInTheReadme(string report)
        {
            // Each sample starts with a comment that says what it shows, and the README lists it.
            XComment? comment = XDocument.Load(Path.Combine(Folder, report)).Nodes().OfType<XComment>().FirstOrDefault();
            Assert.True(comment != null && comment.Value.Trim().Length > 40, report + " has no description comment before <Report>.");
            Assert.Contains("(" + report + ")", File.ReadAllText(Path.Combine(Folder, "README.md")));
        }
    }
}
