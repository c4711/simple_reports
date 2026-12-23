using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SimpleReports.PageModel;
using SimpleReports.Pdf;

namespace SimpleReports.Benchmarks
{
    /// <summary>
    /// T-PERF-07 (doc/pdf_writer_spec.md PW-P08): the PDF renderer against its own times in tests/perf/baseline.json, at most
    /// 20 % slower. Absolute times of a few milliseconds vary with what else the machine does, so a scenario that is too slow
    /// is measured again; it fails only when it is too slow every time.
    /// </summary>
    internal static class PdfBaselineCheck
    {
        private const int Blocks = 5, Attempts = 3;

        // Below these differences the clock and the start of a process decide, not the renderer.
        private const double NoiseFloorMs = 0.1, ColdNoiseFloorMs = 10;

        /// <summary><c>--pdf-check [ids|all] --baseline path</c>; SR_UPDATE_PERF_BASELINE=1 stores the times instead.</summary>
        public static int Run(string[] args)
        {
            string ids = "all";
            string? path = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--baseline") path = args[++i];
                else ids = args[i];
            }
            if (path == null) throw new ArgumentException("--pdf-check needs --baseline <path>.");
            bool update = BaselineComparer.UpdateRequested;
            if (!update && BaselineComparer.SkipRequested)
            {
                Console.WriteLine("Skipped: SR_SKIP_PERF_BASELINE is set.");
                return 0;
            }
            BaselineFile baseline = BaselineComparer.Load(path);
            var failures = new List<string>();
            Console.WriteLine("PDF renderer against its baseline (" + Workloads.RuntimeTag + ")");
            using (var scenarios = new PdfScenarios())
            {
                List<PdfScenario?> selected = scenarios.All().Cast<PdfScenario?>().ToList();
                selected.Add(null);   // the cold start, which is not a scenario of one process
                if (ids != "all")
                {
                    string[] wanted = ids.Split(',');
                    string? unknown = wanted.FirstOrDefault(w => selected.All(s => Id(s) != w));
                    if (unknown != null) throw new ArgumentException("Unknown scenario: " + unknown);
                    selected.RemoveAll(s => !wanted.Contains(Id(s)));
                }
                foreach (PdfScenario? scenario in selected)
                {
                    Func<double> measure = scenario == null ? Cold : Prepare(scenario);
                    var result = new WorkloadResult { Id = Id(scenario), RuntimeTag = Workloads.RuntimeTag };
                    bool peak = PdfComparison.PeakIds.Contains(result.Id);
                    if (update)
                    {
                        result.ElapsedMs = Math.Round(PdfComparison.Median(Enumerable.Range(0, Attempts).Select(_ => measure()).ToList()), 2);
                        if (peak) result.PeakWorkingSetMb = Math.Round(PdfComparison.Child("peak", "product", result.Id), 1);
                        BaselineComparer.Store(baseline, result, peak);
                        Print(result, "stored");
                        continue;
                    }
                    if (!baseline.Entries.ContainsKey(BaselineComparer.EntryKey(result.Id, result.RuntimeTag)))
                    {
                        failures.Add(result.Id + " has no stored time");
                        continue;
                    }
                    List<string> slow = new List<string>();
                    for (int attempt = 0; attempt < Attempts; attempt++)
                    {
                        result.ElapsedMs = measure();
                        if (peak) result.PeakWorkingSetMb = PdfComparison.Child("peak", "product", result.Id);
                        slow = BaselineComparer.CheckRegressions(baseline, new[] { result }, scenario == null ? ColdNoiseFloorMs : NoiseFloorMs);
                        Print(result, slow.Count == 0 ? "PASS" : "slow");
                        if (slow.Count == 0) break;
                    }
                    failures.AddRange(slow);
                }
            }
            if (update)
            {
                BaselineComparer.Save(path, baseline);
                Console.WriteLine("Updated performance baseline: " + path);
            }
            foreach (string failure in failures) Console.Error.WriteLine("  [REGRESSION] " + failure);
            return failures.Count > 0 ? 1 : 0;
        }

        private static string Id(PdfScenario? scenario) => scenario?.Id ?? PdfComparison.ColdId;

        private static void Print(WorkloadResult result, string status) =>
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "  [{0}] {1}: {2:F2} ms{3}", status, result.Id, result.ElapsedMs,
                result.PeakWorkingSetMb > 0 ? string.Format(CultureInfo.InvariantCulture, ", peak {0:F0} MB", result.PeakWorkingSetMb) : ""));

        /// <summary>Warms the scenario up and returns its measurement: the median of five blocks.</summary>
        private static Func<double> Prepare(PdfScenario scenario)
        {
            PageModelDocument[] documents = scenario.Documents();
            PdfOptions options = scenario.Options();
            PdfRender render = PdfRenderer.Render;
            int renders = PdfComparison.RendersPerBlock(PdfComparison.Warm(() => scenario.Run(documents, options, render)));
            return () =>
            {
                var medians = new List<double>();
                for (int block = 0; block < Blocks; block++)
                {
                    var times = new List<double>();
                    PdfComparison.Block(scenario, documents, options, render, renders, times);
                    medians.Add(PdfComparison.Median(times));
                }
                return PdfComparison.Median(medians);
            };
        }

        private static double Cold() =>
            PdfComparison.Median(Enumerable.Range(0, PdfComparison.ColdStarts).Select(_ => PdfComparison.Child("cold", "product", "PW-S01")).ToList());
    }
}
