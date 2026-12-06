using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using SimpleReports.Data;
using SimpleReports.Data.InMemory;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.Expressions;
using SimpleReports.Pdf;
using SimpleReports.Processing;

namespace SimpleReports.Benchmarks
{
    internal sealed class WorkloadResult
    {
        public string Id { get; set; } = "";
        public string RuntimeTag { get; set; } = "";
        public int IntPtrSize { get; set; }
        public double ElapsedMs { get; set; }
        public double PeakWorkingSetMb { get; set; }
        public double PeakPagedMb { get; set; }
        public double ManagedMb { get; set; }
        public int PageCount { get; set; }
        public bool Passed { get; set; }
        public string Message { get; set; } = "";
        public Dictionary<string, double> BreakdownMs { get; set; } = new Dictionary<string, double>();
    }

    internal static class Workloads
    {
        public static string RuntimeTag =>
#if NET48
            "net48-" + (IntPtr.Size == 4 ? "x86" : "x64");
#else
            "net10-" + (IntPtr.Size == 4 ? "x86" : "x64");
#endif

        /// <summary>T-PERF-01: Typical report (&lt;= 50 pages, ~1,500 rows), CLI cold start (compiled sr.exe) in &lt; 1 s.</summary>
        public static WorkloadResult RunTPerf01()
        {
            string repoRoot = SyntheticReports.FindRepoRoot();
            string srExe = Path.Combine(repoRoot, "src", "SimpleReports.Cli", "bin", "Release", "net10.0", "sr.exe");
            if (!File.Exists(srExe))
                srExe = Path.Combine(repoRoot, "src", "SimpleReports.Cli", "bin", "Debug", "net10.0", "sr.exe");
            if (!File.Exists(srExe))
                throw new FileNotFoundException("Compiled sr.exe not found. Build SimpleReports.Cli in Release first.", srExe);

            string tempDir = Path.Combine(Path.GetTempPath(), "sr-perf01-" + Process.GetCurrentProcess().Id);
            Directory.CreateDirectory(tempDir);
            try
            {
                string reportPath = Path.Combine(tempDir, "typical.report.xml");
                string dataPath = Path.Combine(tempDir, "typical.csv");
                string pdfPath = Path.Combine(tempDir, "typical.pdf");

                File.WriteAllText(reportPath, SyntheticReports.PerfLedgerXml, Encoding.UTF8);

                // Generate ~1,500 rows (~33 pages)
                var sb = new StringBuilder(160_000);
                sb.AppendLine("led.GroupId,led.GroupName,led.DocNo,led.DocDate,led.Account,led.Description,led.Qty,led.Amount");
                DateTime baseDate = new DateTime(2026, 1, 1);
                for (int i = 0; i < 1500; i++)
                {
                    int g = (i / 100) + 1;
                    sb.Append(g).Append(",Cost Center ").Append(g.ToString("D4", CultureInfo.InvariantCulture))
                      .Append(",DOC-").Append((i + 1).ToString("D6", CultureInfo.InvariantCulture))
                      .Append(',').Append(baseDate.AddDays(i % 365).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
                      .Append(",4000-REV,Standard monthly service charge,")
                      .Append((i % 20) + 1).Append(',')
                      .Append((((i % 500) + 1) * 12.35m).ToString("F2", CultureInfo.InvariantCulture))
                      .AppendLine();
                }
                File.WriteAllText(dataPath, sb.ToString(), Encoding.UTF8);

                string args = string.Format(CultureInfo.InvariantCulture,
                    "render \"{0}\" --data \"{1}\" --fonts \"{2}\" --out \"{3}\" --now 2026-06-15T10:30:00",
                    reportPath, dataPath, SyntheticReports.FontsFolder, pdfPath);

                // Run 3 fresh cold-start processes; record first launch and median
                var times = new double[3];
                long pdfSize = 0;
                for (int run = 0; run < 3; run++)
                {
                    if (File.Exists(pdfPath)) File.Delete(pdfPath);
                    var psi = new ProcessStartInfo(srExe, args)
                    {
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        CreateNoWindow = true
                    };
                    var sw = Stopwatch.StartNew();
                    using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start sr.exe.");
                    string stdout = proc.StandardOutput.ReadToEnd();
                    string stderr = proc.StandardError.ReadToEnd();
                    proc.WaitForExit();
                    sw.Stop();

                    if (proc.ExitCode != 0)
                        throw new InvalidOperationException("sr.exe exited with " + proc.ExitCode + ".\nSTDOUT:\n" + stdout + "\nSTDERR:\n" + stderr);
                    if (!File.Exists(pdfPath))
                        throw new InvalidOperationException("sr.exe did not create output PDF.");
                    pdfSize = new FileInfo(pdfPath).Length;
                    if (pdfSize < 10_000)
                        throw new InvalidOperationException("Unexpectedly small PDF: " + pdfSize + " bytes.");
                    times[run] = sw.Elapsed.TotalMilliseconds;
                }

                double firstMs = times[0];
                double[] sorted = times.OrderBy(t => t).ToArray();
                double medianMs = sorted[1];
                bool ok = medianMs < 1000.0;

                return new WorkloadResult
                {
                    Id = "T-PERF-01",
                    RuntimeTag = RuntimeTag,
                    IntPtrSize = IntPtr.Size,
                    ElapsedMs = Math.Round(medianMs, 1),
                    PageCount = 33,
                    Passed = ok,
                    Message = string.Format(CultureInfo.InvariantCulture,
                        "median={0:F0} ms (first={1:F0} ms, runs=[{2:F0}, {3:F0}, {4:F0}] ms, threshold < 1,000 ms, PDF={5:F1} KB)",
                        medianMs, firstMs, times[0], times[1], times[2], pdfSize / 1024.0),
                    BreakdownMs = new Dictionary<string, double>
                    {
                        ["FirstLaunch"] = Math.Round(firstMs, 1),
                        ["Median3"] = Math.Round(medianMs, 1)
                    }
                };
            }
            finally
            {
                try { Directory.Delete(tempDir, recursive: true); } catch { }
            }
        }

        /// <summary>T-PERF-02: 1,000-page report (data + layout + Page Model + PDF with AD23 post-save) in &lt; 10 s.</summary>
        public static WorkloadResult RunTPerf02()
        {
#if NET48
            if (IntPtr.Size != 4)
                throw new InvalidOperationException("T-PERF-02 on net48 must run as x86 (IntPtr.Size == 4), got " + IntPtr.Size + ".");
#endif
            ReportDefinition definition = SyntheticReports.LoadXml(SyntheticReports.PerfLedgerXml, "PerfLedger.report.xml");
            var processor = new ReportProcessor(new ProcessorOptions(new[] { SyntheticReports.FontsFolder }));
            var request = new RenderRequest(SyntheticReports.DeCulture, SyntheticReports.FixedNow);

            // Warmup (small 10-page report to JIT and load font metrics)
            {
                var warmProvider = new SyntheticReports.LedgerDataProvider(450, rowsPerGroup: 50);
                RenderResult warmResult = processor.Render(definition, request, warmProvider, CancellationToken.None);
                if (warmResult.PageModel == null) throw new InvalidOperationException("Warmup failed.");
                using (var ms = new MemoryStream())
                    PdfRenderer.Render(warmResult.PageModel, ms, new PdfOptions(SyntheticReports.FixedNow));
            }

            // Full 1,000-page run: 49,500 rows (~48 rows/page + group headers/footers -> ~1,031 pages)
            var provider = new SyntheticReports.LedgerDataProvider(49_500, rowsPerGroup: 100);
            var totalSw = Stopwatch.StartNew();

            var prepSw = Stopwatch.StartNew();
            PreparedReport prepared = processor.Prepare(definition, request, provider, CancellationToken.None);
            prepSw.Stop();
            if (!prepared.Succeeded)
                throw new InvalidOperationException("T-PERF-02 Prepare failed: " + string.Join("; ", prepared.Diagnostics));

            var layoutSw = Stopwatch.StartNew();
            RenderResult renderResult = processor.Render(prepared, CancellationToken.None);
            layoutSw.Stop();
            if (renderResult.PageModel == null)
                throw new InvalidOperationException("T-PERF-02 Layout failed: " + string.Join("; ", renderResult.Diagnostics));

            int firstPageItems = renderResult.PageModel.Pages.Count > 0 ? renderResult.PageModel.Pages[0].Items.Count : 0;
            if (firstPageItems < 200)
                throw new InvalidOperationException("T-PERF-02 sanity check failed: page 1 has only " + firstPageItems + " items.");

            var pdfSw = Stopwatch.StartNew();
            long pdfBytes;
            using (var pdfStream = new MemoryStream(8 * 1024 * 1024))
            {
                PdfRenderer.Render(renderResult.PageModel, pdfStream, new PdfOptions(SyntheticReports.FixedNow));
                pdfBytes = pdfStream.Length;
            }
            pdfSw.Stop();
            totalSw.Stop();

            int pages = renderResult.PageModel.Pages.Count;
            double totalMs = totalSw.Elapsed.TotalMilliseconds;
            bool ok = pages >= 1000 && totalMs < 10_000.0;

            using var proc = Process.GetCurrentProcess();
            proc.Refresh();

            return new WorkloadResult
            {
                Id = "T-PERF-02",
                RuntimeTag = RuntimeTag,
                IntPtrSize = IntPtr.Size,
                ElapsedMs = Math.Round(totalMs, 1),
                PeakWorkingSetMb = Math.Round(proc.PeakWorkingSet64 / (1024.0 * 1024.0), 1),
                PeakPagedMb = Math.Round(proc.PeakPagedMemorySize64 / (1024.0 * 1024.0), 1),
                ManagedMb = Math.Round(GC.GetTotalMemory(false) / (1024.0 * 1024.0), 1),
                PageCount = pages,
                Passed = ok,
                Message = string.Format(CultureInfo.InvariantCulture,
                    "{0} pages, {1:F1} MB PDF, {2:F0} ms (threshold < 10,000 ms) [Data={3:F0} ms, Layout={4:F0} ms, Pdf={5:F0} ms]",
                    pages, pdfBytes / (1024.0 * 1024.0), totalMs,
                    prepSw.Elapsed.TotalMilliseconds, layoutSw.Elapsed.TotalMilliseconds, pdfSw.Elapsed.TotalMilliseconds),
                BreakdownMs = new Dictionary<string, double>
                {
                    ["Data"] = Math.Round(prepSw.Elapsed.TotalMilliseconds, 1),
                    ["Layout"] = Math.Round(layoutSw.Elapsed.TotalMilliseconds, 1),
                    ["Pdf"] = Math.Round(pdfSw.Elapsed.TotalMilliseconds, 1)
                }
            };
        }

        /// <summary>T-PERF-03: Formula evaluation — 100,000 rows x 30 K13 host-shaped formulas in &lt; 2 s.</summary>
        public static WorkloadResult RunTPerf03()
        {
#if NET48
            if (IntPtr.Size != 4)
                throw new InvalidOperationException("T-PERF-03 on net48 must run as x86 (IntPtr.Size == 4), got " + IntPtr.Size + ".");
#endif
            var compileSw = Stopwatch.StartNew();
            CompiledFormula[] formulas = FormulaWorkload.CompileAll(SyntheticReports.DeCulture);
            compileSw.Stop();

            Value[][] rows = FormulaWorkload.CreateRows(100_000);

            // Warmup on 1,000 rows
            Value[][] warmRows = new Value[1000][];
            Array.Copy(rows, warmRows, 1000);
            FormulaWorkload.EvaluateAll(formulas, warmRows);

            // Best of 3 runs (matches K13 methodology)
            double bestMs = double.MaxValue;
            int nonNull = 0;
            for (int iter = 0; iter < 3; iter++)
            {
                var sw = Stopwatch.StartNew();
                nonNull = FormulaWorkload.EvaluateAll(formulas, rows);
                sw.Stop();
                if (sw.Elapsed.TotalMilliseconds < bestMs) bestMs = sw.Elapsed.TotalMilliseconds;
            }

            bool ok = bestMs < 2000.0 && nonNull > 2_000_000;
            return new WorkloadResult
            {
                Id = "T-PERF-03",
                RuntimeTag = RuntimeTag,
                IntPtrSize = IntPtr.Size,
                ElapsedMs = Math.Round(bestMs, 1),
                Passed = ok,
                Message = string.Format(CultureInfo.InvariantCulture,
                    "100k rows x 30 formulas = {0:F0} ms (threshold < 2,000 ms, compile={1:F1} ms, nonNull={2:N0})",
                    bestMs, compileSw.Elapsed.TotalMilliseconds, nonNull),
                BreakdownMs = new Dictionary<string, double>
                {
                    ["Compile"] = Math.Round(compileSw.Elapsed.TotalMilliseconds, 1),
                    ["EvalBest3"] = Math.Round(bestMs, 1)
                }
            };
        }

        /// <summary>T-PERF-04: Peak memory in x86 net48 for largest host report shape (&lt; 400 MB PeakWorkingSet64).</summary>
        public static WorkloadResult RunTPerf04InProcess()
        {
#if NET48
            if (IntPtr.Size != 4)
                throw new InvalidOperationException("T-PERF-04 must run in a 32-bit x86 net48 process (IntPtr.Size == 4).");
#endif
            var sw = Stopwatch.StartNew();
            ReportDefinition definition = SyntheticReports.LoadXml(SyntheticReports.BuildLargestHostXml(), "PerfLargestHost.report.xml");
            var processor = new ReportProcessor(new ProcessorOptions(new[] { SyntheticReports.FontsFolder }));
            var request = new RenderRequest(SyntheticReports.DeCulture, SyntheticReports.FixedNow);

            var dataSw = Stopwatch.StartNew();
            var provider = SyntheticReports.CreateLargestHostProvider();
            PreparedReport prepared = processor.Prepare(definition, request, provider, CancellationToken.None);
            dataSw.Stop();
            if (!prepared.Succeeded)
                throw new InvalidOperationException("T-PERF-04 Prepare failed: " + string.Join("; ", prepared.Diagnostics));

            var layoutSw = Stopwatch.StartNew();
            RenderResult renderResult = processor.Render(prepared, CancellationToken.None);
            layoutSw.Stop();
            if (renderResult.PageModel == null)
                throw new InvalidOperationException("T-PERF-04 Layout failed: " + string.Join("; ", renderResult.Diagnostics));

            long managedAfterLayout = GC.GetTotalMemory(true);

            var pdfSw = Stopwatch.StartNew();
            string tempPdf = Path.Combine(Path.GetTempPath(), "sr-perf04-" + Process.GetCurrentProcess().Id + ".pdf");
            try
            {
                using (var fs = File.Create(tempPdf))
                    PdfRenderer.Render(renderResult.PageModel, fs, new PdfOptions(SyntheticReports.FixedNow));
            }
            finally
            {
                if (File.Exists(tempPdf)) File.Delete(tempPdf);
            }
            pdfSw.Stop();
            sw.Stop();

            using var proc = Process.GetCurrentProcess();
            proc.Refresh();
            double peakWsMb = proc.PeakWorkingSet64 / (1024.0 * 1024.0);
            double peakPagedMb = proc.PeakPagedMemorySize64 / (1024.0 * 1024.0);
            double managedMb = managedAfterLayout / (1024.0 * 1024.0);
            int pages = renderResult.PageModel.Pages.Count;

            bool ok = proc.PeakWorkingSet64 < 400L * 1024 * 1024 && pages > 0;
#if NET48
            ok = ok && IntPtr.Size == 4;
#endif
            return new WorkloadResult
            {
                Id = "T-PERF-04",
                RuntimeTag = RuntimeTag,
                IntPtrSize = IntPtr.Size,
                ElapsedMs = Math.Round(sw.Elapsed.TotalMilliseconds, 1),
                PeakWorkingSetMb = Math.Round(peakWsMb, 1),
                PeakPagedMb = Math.Round(peakPagedMb, 1),
                ManagedMb = Math.Round(managedMb, 1),
                PageCount = pages,
                Passed = ok,
                Message = string.Format(CultureInfo.InvariantCulture,
                    "{0} pages, PeakWS={1:F1} MB (threshold < 400 MB), PeakPaged={2:F1} MB, Managed={3:F1} MB, {4:F0} ms (IntPtr.Size={5})",
                    pages, peakWsMb, peakPagedMb, managedMb, sw.Elapsed.TotalMilliseconds, IntPtr.Size),
                BreakdownMs = new Dictionary<string, double>
                {
                    ["Data"] = Math.Round(dataSw.Elapsed.TotalMilliseconds, 1),
                    ["Layout"] = Math.Round(layoutSw.Elapsed.TotalMilliseconds, 1),
                    ["Pdf"] = Math.Round(pdfSw.Elapsed.TotalMilliseconds, 1)
                }
            };
        }

        /// <summary>T-PERF-05: Row limit hit at 500,000 rows fails with SR3010 in &lt; 5 s and &lt; 1 GB PeakWS in x86 net48.</summary>
        public static WorkloadResult RunTPerf05InProcess()
        {
#if NET48
            if (IntPtr.Size != 4)
                throw new InvalidOperationException("T-PERF-05 must run in a 32-bit x86 net48 process (IntPtr.Size == 4).");
#endif
            const string reportXml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""urn:simplereports:v1"" name=""PerfRowLimit"" version=""1"" culture=""de-DE"">
  <Page size=""A4"" margins=""15mm""/>
  <Data>
    <Table name=""BigTable"" alias=""b"">
      <Field name=""Id"" type=""number""/>
      <Field name=""Code"" type=""string""/>
      <Field name=""Category"" type=""string""/>
      <Field name=""DocDate"" type=""date""/>
      <Field name=""Amount"" type=""currency""/>
    </Table>
  </Data>
  <Sections>
    <Details height=""5mm"">
      <Field x=""0"" y=""0"" w=""15mm"" h=""4mm"" font=""Liberation Sans"" size=""8pt"" value=""{b.Id}"" format=""0""/>
      <Field x=""16mm"" y=""0"" w=""25mm"" h=""4mm"" font=""Liberation Sans"" size=""8pt"" value=""{b.Code}""/>
      <Field x=""42mm"" y=""0"" w=""25mm"" h=""4mm"" font=""Liberation Sans"" size=""8pt"" value=""{b.Category}""/>
      <Field x=""68mm"" y=""0"" w=""22mm"" h=""4mm"" font=""Liberation Sans"" size=""8pt"" value=""{b.DocDate}"" format=""dd.MM.yyyy""/>
      <Field x=""92mm"" y=""0"" w=""30mm"" h=""4mm"" font=""Liberation Sans"" size=""8pt"" value=""{b.Amount}""/>
    </Details>
  </Sections>
</Report>";

            ReportDefinition definition = SyntheticReports.LoadXml(reportXml, "PerfRowLimit.report.xml");
            var processor = new ReportProcessor(new ProcessorOptions(new[] { SyntheticReports.FontsFolder }));
            var request = new RenderRequest(SyntheticReports.DeCulture, SyntheticReports.FixedNow);
            var sqlProvider = new StreamingSqlDataProvider(DataRequest.DefaultRowLimit + 5);

            var sqlSw = Stopwatch.StartNew();
            PreparedReport prepared = processor.Prepare(definition, request, sqlProvider, CancellationToken.None);
            sqlSw.Stop();

            bool sqlHitLimit = !prepared.Succeeded && prepared.Diagnostics.Any(d => d.Code == DiagnosticCodes.RowLimit);

            // Also confirm HashJoin enforces SR3010 on a 1,000 x 600 fan-out join (600,000 joined rows > 500,000 limit).
            const string joinXml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<Report xmlns=""urn:simplereports:v1"" name=""PerfJoinLimit"" version=""1"" culture=""de-DE"">
  <Page size=""A4"" margins=""15mm""/>
  <Data>
    <Table name=""LeftT"" alias=""l"">
      <Field name=""Key"" type=""number""/>
      <Field name=""Val"" type=""number""/>
    </Table>
    <Table name=""RightT"" alias=""r"">
      <Field name=""Key"" type=""number""/>
      <Field name=""Val"" type=""number""/>
    </Table>
    <Link from=""l.Key"" to=""r.Key"" type=""inner""/>
  </Data>
  <Sections>
    <Details height=""5mm"">
      <Field x=""0"" y=""0"" w=""25mm"" h=""4mm"" font=""Liberation Sans"" size=""8pt"" value=""{l.Val}""/>
      <Field x=""30mm"" y=""0"" w=""25mm"" h=""4mm"" font=""Liberation Sans"" size=""8pt"" value=""{r.Val}""/>
    </Details>
  </Sections>
</Report>";

            var joinDef = SyntheticReports.LoadXml(joinXml, "PerfJoinLimit.report.xml");
            var joinProvider = new TableDataProvider();
            joinProvider.RegisterObjects("LeftT", Enumerable.Range(1, 1000).Select(i => new { Key = 1, Val = i }));
            joinProvider.RegisterObjects("RightT", Enumerable.Range(1, 600).Select(i => new { Key = 1, Val = i }));

            var joinSw = Stopwatch.StartNew();
            PreparedReport joinPrepared = processor.Prepare(joinDef, request, joinProvider, CancellationToken.None);
            joinSw.Stop();

            bool joinHitLimit = !joinPrepared.Succeeded && joinPrepared.Diagnostics.Any(d => d.Code == DiagnosticCodes.RowLimit);

            using var proc = Process.GetCurrentProcess();
            proc.Refresh();
            double peakWsMb = proc.PeakWorkingSet64 / (1024.0 * 1024.0);
            double peakPagedMb = proc.PeakPagedMemorySize64 / (1024.0 * 1024.0);
            double sqlMs = sqlSw.Elapsed.TotalMilliseconds;

            bool ok = sqlHitLimit && joinHitLimit && sqlMs < 5000.0 && proc.PeakWorkingSet64 < 1024L * 1024 * 1024;
#if NET48
            ok = ok && IntPtr.Size == 4;
#endif
            return new WorkloadResult
            {
                Id = "T-PERF-05",
                RuntimeTag = RuntimeTag,
                IntPtrSize = IntPtr.Size,
                ElapsedMs = Math.Round(sqlMs, 1),
                PeakWorkingSetMb = Math.Round(peakWsMb, 1),
                PeakPagedMb = Math.Round(peakPagedMb, 1),
                ManagedMb = Math.Round(GC.GetTotalMemory(false) / (1024.0 * 1024.0), 1),
                Passed = ok,
                Message = string.Format(CultureInfo.InvariantCulture,
                    "SR3010 hit (sql={0}, join={1}), sql={2:F0} ms (threshold < 5,000 ms), join={3:F0} ms, PeakWS={4:F1} MB (threshold < 1,024 MB, IntPtr.Size={5})",
                    sqlHitLimit, joinHitLimit, sqlMs, joinSw.Elapsed.TotalMilliseconds, peakWsMb, IntPtr.Size),
                BreakdownMs = new Dictionary<string, double>
                {
                    ["SqlStream500k"] = Math.Round(sqlMs, 1),
                    ["HashJoinFanOut"] = Math.Round(joinSw.Elapsed.TotalMilliseconds, 1)
                }
            };
        }

        /// <summary>Runs a memory-sensitive workload in a fresh isolated child process of the same executable.</summary>
        public static WorkloadResult RunInChildProcess(string workloadId)
        {
            string exePath = Process.GetCurrentProcess().MainModule?.FileName
                ?? throw new InvalidOperationException("Cannot resolve current executable path.");
            string args = "--child " + workloadId;

            if (Path.GetFileNameWithoutExtension(exePath).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            {
                string dllPath = typeof(Workloads).Assembly.Location;
                args = "\"" + dllPath + "\" " + args;
            }

            var psi = new ProcessStartInfo(exePath, args)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start child process.");
            string stdout = proc.StandardOutput.ReadToEnd();
            string stderr = proc.StandardError.ReadToEnd();
            proc.WaitForExit();

            const string prefix = "CHILD_RESULT_JSON:";
            foreach (string line in stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.StartsWith(prefix, StringComparison.Ordinal))
                {
                    string json = line.Substring(prefix.Length);
                    WorkloadResult? result = JsonSerializer.Deserialize<WorkloadResult>(json);
                    if (result != null) return result;
                }
            }

            throw new InvalidOperationException(
                "Child process for " + workloadId + " exited with code " + proc.ExitCode
                + " without JSON result.\nSTDOUT:\n" + stdout + "\nSTDERR:\n" + stderr);
        }
    }
}
