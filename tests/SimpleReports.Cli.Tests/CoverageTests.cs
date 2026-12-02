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
    /// <summary>T-SYN-03 (<c>--coverage</c>) and T-CLI-01 for <c>--select</c>, <c>--replace</c> and <c>sr samples</c> (WP26.1).</summary>
    public sealed class CoverageTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "sr-coverage-" + Guid.NewGuid().ToString("N"));

        public CoverageTests()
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

        /// <summary>
        /// Six orders (3 of them over 100, one without amount), one per page-high section, with conditions on a section, an
        /// element, a color, the page number and in a subreport with its own selection.
        /// </summary>
        private string Report()
        {
            string path = Path.Combine(_dir, "cov.report.xml");
            File.WriteAllText(path, @"<Report xmlns=""urn:simplereports:v1"" name=""cov"">
  <Data><Table name=""orders"" alias=""o""><Field name=""id"" type=""number""/><Field name=""amount"" type=""number""/><Field name=""kind"" type=""string""/></Table></Data>
  <RecordSelection>{o.id} &lt;= 6 and ({o.kind} = 'A'
    or {o.kind} = 'B') and 10 / {o.id} &gt; 0</RecordSelection>
  <Sections>
    <PageHeader height=""20""><Text x=""0"" y=""0"" w=""200"" h=""14"" font=""Liberation Sans"">Orders<Conditional property=""suppress"">PageNumber = 1</Conditional></Text></PageHeader>
    <Details name=""Order"" height=""400"">
      <Conditional property=""suppress"">{o.amount} &gt; 100</Conditional>
      <Field name=""Id"" x=""0"" y=""0"" w=""200"" h=""14"" font=""Liberation Sans"" value=""{o.id}"">
        <Conditional property=""bold"">{o.id} = 2</Conditional>
        <Conditional property=""color"">if {o.id} = 3 then '#FF0000' else ''</Conditional>
      </Field>
      <Subreport name=""Lines"" x=""0"" y=""20"" w=""300"" h=""100"">
        <SubreportLink parentField=""{o.kind}"" field=""{l.kind}"" parameter=""Pm""/>
          <Parameters><Parameter name=""Pm"" type=""string""/></Parameters>
          <Data><Table name=""lines"" alias=""l""><Field name=""kind"" type=""string""/><Field name=""qty"" type=""number""/></Table></Data>
          <RecordSelection>{l.kind} = {?Pm} and {l.qty} &gt; 1</RecordSelection>
          <Sections><Details height=""14""><Field x=""0"" y=""0"" w=""100"" h=""12"" font=""Liberation Sans"" value=""{l.qty}"">
            <Conditional property=""italic"">{l.qty} &gt; 2</Conditional></Field></Details></Sections>
      </Subreport>
    </Details>
  </Sections>
</Report>
");
            File.WriteAllText(Path.Combine(_dir, "cov.data.csv"),
                "o.id,o.amount,o.kind\n1,50,A\n2,150,A\n3,,B\n4,70,A\n5,200,C\n6,300,B\n7,10,A\n0,5,A\n");
            File.WriteAllText(Path.Combine(_dir, "cov.Lines.csv"), "l.kind,l.qty\nA,1\nA,2\nA,3\nB,5\nC,9\n");
            return path;
        }

        private static Dictionary<string, string> Counts(string json)
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            using JsonDocument schema = JsonDocument.Parse(Program.DiagnosticsSchema);
            CliTests.AssertMatches(schema.RootElement, doc.RootElement, "$");   // T-CLI-02
            return doc.RootElement.GetProperty("coverage").GetProperty("entries").EnumerateArray().ToDictionary(
                e => (e.GetProperty("subreport").GetString() is { } s ? s + ": " : "") + e.GetProperty("where").GetString() + "/" + e.GetProperty("property").GetString() + " " + e.GetProperty("formula").GetString(),
                e => e.GetProperty("true").GetInt32() + "/" + e.GetProperty("false").GetInt32() + "/" + e.GetProperty("null").GetInt32() + "/" + e.GetProperty("failed").GetInt32());
        }

        [Fact]
        public void CountsConditionsAndSelectionConjuncts()
        {
            var (exit, output, error) = Run("render", Report(), "--fonts", TestPaths.Fonts, "--coverage", "--format", "json");
            Assert.True(exit == Program.ExitReportErrors, output + error);   // 10 / 0 in the selection is a runtime error of the report itself
            Assert.DoesNotContain("\"coverage\"", output);

            // without the order 0 it renders; the conjunct of that kind is still counted on its own
            string data = Path.Combine(_dir, "cov.data.csv");
            File.WriteAllText(data, File.ReadAllText(data).Replace("0,5,A\n", ""));
            (exit, output, error) = Run("render", Report2(), "--fonts", TestPaths.Fonts, "--coverage", "--format", "json");
            Assert.True(exit == Program.ExitOk, output + error);
            Dictionary<string, string> counts = Counts(output);
            Assert.Equal(new[]
            {
                "selection/selection {o.id} <= 6: 6/1/0/0",
                "selection/selection ({o.kind} = 'A'\n    or {o.kind} = 'B'): 6/1/0/0",
                "selection/selection 10 / {o.id} > 0: 7/0/0/0",
                // selected: 1 2 3 4 6; the amount of 3 is null, which counts as "not suppressed"
                "section Order/suppress {o.amount} > 100: 2/2/1/0",
                "Field Id in section Order/bold {o.id} = 2: 0/3/0/0",
                "Field Id in section Order/color if {o.id} = 3 then '#FF0000' else '': 1/2/0/0",
                // three orders print (2 and 6 are suppressed), two per page
                "Text in section PageHeader/suppress PageNumber = 1: 1/1/0/0",
                // the instances A and B count once each, with the rows of their link
                "Lines: selection/selection {l.kind} = {?Pm}: 4/0/0/0",
                "Lines: selection/selection {l.qty} > 1: 3/1/0/0",
                "Lines: Field in section Details1/italic {l.qty} > 2: 2/1/0/0",
            }.OrderBy(x => x, StringComparer.Ordinal).ToArray(),
            counts.Select(c => c.Key.Replace("\r\n", "\n") + ": " + c.Value).Select(Normal).OrderBy(x => x, StringComparer.Ordinal).ToArray());
        }

        private string Report2() => Path.Combine(_dir, "cov.report.xml");

        /// <summary>The generated section names carry a running number that does not matter here.</summary>
        private static string Normal(string entry) => System.Text.RegularExpressions.Regex.Replace(entry, "section PageHeader[0-9]+", "section PageHeader");

        [Fact]
        public void TheTextListMarksWhatWasNeverTrueOrFalse()
        {
            string report = Report();
            string data = Path.Combine(_dir, "cov.data.csv");
            File.WriteAllText(data, File.ReadAllText(data).Replace("0,5,A\n", ""));
            var (exit, output, _) = Run("render", report, "--fonts", TestPaths.Fonts, "--coverage");
            Assert.Equal(Program.ExitOk, exit);
            Assert.Contains("2 / 2 / 1  section Order, suppress: {o.amount} > 100\r\n".Replace("\r\n", Environment.NewLine), output);
            Assert.Contains("selection: ({o.kind} = 'A' or {o.kind} = 'B')", output);
            Assert.Contains("bold: {o.id} = 2  <- never true", output);
            Assert.Contains("subreport Lines, selection: {l.kind} = {?Pm}  <- never false", output);

            // dump-layout: with the diagnostics, not in the Page Model; the Page Model is the same with and without
            string with = Path.Combine(_dir, "with.json"), without = Path.Combine(_dir, "without.json");
            var dump = Run("dump-layout", report, "--fonts", TestPaths.Fonts, "--now", "2026-12-01", "--coverage", "--out", with);
            Assert.Contains("Coverage (true / false / null):", dump.Out);
            Run("dump-layout", report, "--fonts", TestPaths.Fonts, "--now", "2026-12-01", "--out", without);
            Assert.Equal(File.ReadAllText(without), File.ReadAllText(with));

            // a page-count condition is counted for the last layout pass only
            File.WriteAllText(report, File.ReadAllText(report).Replace("PageNumber = 1", "PageNumber = TotalPageCount"));
            Dictionary<string, string> counts = Counts(Run("render", report, "--fonts", TestPaths.Fonts, "--coverage", "--format", "json").Out);
            Assert.Equal("1/1/0/0", counts.Single(c => c.Key.Contains("TotalPageCount")).Value);
        }

        // ------------------------------------------------------------------ --select and --replace

        private int Records(params string[] options)
        {
            var (exit, output, error) = Run(new[] { "render", Path.Combine(TestPaths.Root, "samples", "features", "02_invoice_list.report.xml"), "--fonts", TestPaths.Fonts,
                "--out", Path.Combine(_dir, "x.pdf") }.Concat(options).ToArray());
            Assert.True(exit == Program.ExitOk, output + error);
            return int.Parse(System.Text.RegularExpressions.Regex.Match(output, "([0-9]+) records?\\.").Groups[1].Value);
        }

        [Fact]
        public void SelectReplacesOrClearsTheRecordSelection()
        {
            Assert.Equal(28, Records());
            Assert.Equal(36, Records("--select", ""));
            Assert.Equal(5, Records("--select", "not {inv.Paid}"));

            string sample = Path.Combine(TestPaths.Root, "samples", "features", "02_invoice_list.report.xml");
            var (exit, output, _) = Run("dump-layout", sample, "--fonts", TestPaths.Fonts, "--select", "{inv.Pid}", "--out", Path.Combine(_dir, "x.json"));
            Assert.Equal(Program.ExitReportErrors, exit);
            Assert.Contains("SR1101", output);
        }

        [Fact]
        public void ReplaceChecksTheTable()
        {
            string sample = Path.Combine(TestPaths.Root, "samples", "features", "04_invoice_subreport.report.xml");
            var (exit, _, error) = Run("render", sample, "--fonts", TestPaths.Fonts, "--replace", "nope=x", "--out", Path.Combine(_dir, "x.pdf"));
            Assert.Equal(Program.ExitUsage, exit);
            Assert.Contains("no table 'nope'; its tables are: invoices", error);
            Assert.Equal(Program.ExitUsage, Run("render", sample, "--replace", "invoices").Exit);
            // data files are not tables of a database; the names are still accepted, as by the host API
            Assert.Equal(Program.ExitOk, Run("render", sample, "--fonts", TestPaths.Fonts, "--replace", "INVOICES=a", "--replace", "products=b", "--out", Path.Combine(_dir, "x.pdf")).Exit);
        }

        [Fact]
        public void DiffTakesThemForAReportOnly()
        {
            string pdf = Path.Combine(_dir, "r.pdf"), sample = Path.Combine(TestPaths.Root, "samples", "features", "02_invoice_list.report.xml");
            Assert.Equal(Program.ExitOk, Run("render", sample, "--fonts", TestPaths.Fonts, "--now", "2026-12-01", "--select", "not {inv.Paid}", "--out", pdf).Exit);
            var (exit, output, _) = Run("diff", pdf, sample, "--fonts", TestPaths.Fonts, "--now", "2026-12-01", "--select", "not {inv.Paid}", "--coverage", "--no-pixels", "--out", _dir);
            Assert.True(exit == Program.ExitOk, output);
            Assert.Contains("selection: not {inv.Paid}", output);
            Assert.Equal(Program.ExitReportErrors, Run("diff", pdf, sample, "--fonts", TestPaths.Fonts, "--now", "2026-12-01", "--no-pixels", "--out", _dir).Exit);

            string model = Path.Combine(_dir, "m.json");
            Run("dump-layout", sample, "--fonts", TestPaths.Fonts, "--out", model);
            Assert.Equal(Program.ExitUsage, Run("diff", pdf, model, "--select", "", "--no-pixels").Exit);
        }

        // ------------------------------------------------------------------ sr samples

        [Fact]
        public void SamplesWritesEveryFeatureSample()
        {
            string source = Path.Combine(TestPaths.Root, "samples", "features"), target = Path.Combine(_dir, "samples");
            var (exit, output, _) = Run("samples", "--out", target);
            Assert.True(exit == Program.ExitOk, output);
            string[] expected = Directory.GetFiles(source, "*.*", SearchOption.AllDirectories)
                .Where(f => f.EndsWith(".report.xml") || f.EndsWith(".md") || Path.GetDirectoryName(f) != source || (f.EndsWith(".json") && !f.EndsWith(".pagemodel.json")))
                .Select(f => Path.GetRelativePath(source, f)).OrderBy(f => f, StringComparer.Ordinal).ToArray();
            Assert.Equal(expected, Directory.GetFiles(target, "*.*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(target, f)).OrderBy(f => f, StringComparer.Ordinal).ToArray());
            foreach (string file in expected) Assert.Equal(File.ReadAllBytes(Path.Combine(source, file)), File.ReadAllBytes(Path.Combine(target, file)));
            Assert.Equal(Program.ExitOk, Run("render", Path.Combine(target, "06_text_and_graphics.report.xml"), "--fonts", TestPaths.Fonts).Exit);

            // again: nothing to do; a changed file is kept and reported
            Assert.Equal(Program.ExitOk, Run("samples", "--out", target).Exit);
            string changed = Path.Combine(target, "01_minimal.report.xml");
            File.WriteAllText(changed, "mine");
            (exit, output, _) = Run("samples", "--out", target);
            Assert.Equal(Program.ExitReportErrors, exit);
            Assert.Contains("Kept " + changed, output);
            Assert.Equal("mine", File.ReadAllText(changed));
            Assert.Equal(Program.ExitUsage, Run("samples", "here").Exit);
        }
    }
}
