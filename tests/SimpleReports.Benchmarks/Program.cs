using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using BenchmarkDotNet.Running;

namespace SimpleReports.Benchmarks
{
    internal static class Program
    {
        public static int Main(string[] args)
        {
            if (args.Length >= 2 && string.Equals(args[0], "--child", StringComparison.OrdinalIgnoreCase))
            {
                return RunChild(args[1]);
            }

            if (args.Length >= 1 && string.Equals(args[0], "--bench", StringComparison.OrdinalIgnoreCase))
            {
                BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args.Skip(1).ToArray());
                return 0;
            }

            if (args.Length >= 1 && string.Equals(args[0], "--check", StringComparison.OrdinalIgnoreCase))
            {
                return RunCheck(args.Skip(1).ToArray());
            }

            if (args.Length >= 4 && string.Equals(args[0], "--pdf-child", StringComparison.OrdinalIgnoreCase))
            {
                return PdfComparison.RunChild(args[1], args[2], args[3]);
            }

            if (args.Length >= 1 && string.Equals(args[0], "--pdf", StringComparison.OrdinalIgnoreCase))
            {
                return PdfComparison.Run(args.Skip(1).ToArray());
            }

            Console.WriteLine("Usage:");
            Console.WriteLine("  SimpleReports.Benchmarks --check [all|wp17.1|T-PERF-01|T-PERF-02|T-PERF-03|T-PERF-04|T-PERF-05] [--baseline <path>] [--json <path>]");
            Console.WriteLine("  SimpleReports.Benchmarks --pdf [all|PW-S01,PW-S02,...] [--candidate pdfsharp|product] [--limit 0.5] [--rounds 5] [--json <path>]");
            Console.WriteLine("  SimpleReports.Benchmarks --bench [BenchmarkDotNet args]");
            return 2;
        }

        private static int RunChild(string workloadId)
        {
            try
            {
                WorkloadResult result = workloadId.ToUpperInvariant() switch
                {
                    "T-PERF-04" => Workloads.RunTPerf04InProcess(),
                    "T-PERF-05" => Workloads.RunTPerf05InProcess(),
                    _ => throw new ArgumentException("Unknown child workload: " + workloadId)
                };
                Console.WriteLine("CHILD_RESULT_JSON:" + JsonSerializer.Serialize(result));
                return result.Passed ? 0 : 1;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex.ToString());
                return 1;
            }
        }

        private static int RunCheck(string[] args)
        {
            string target = "all";
            string? baselinePath = null;
            string? jsonOut = null;

            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--baseline" && i + 1 < args.Length) { baselinePath = args[++i]; }
                else if (args[i] == "--json" && i + 1 < args.Length) { jsonOut = args[++i]; }
                else if (!args[i].StartsWith("--", StringComparison.Ordinal)) { target = args[i]; }
            }

            var selected = new List<string>();
            switch (target.ToUpperInvariant())
            {
                case "WP17.1":
                    selected.Add("T-PERF-02");
#if NET48
                    selected.Add("T-PERF-04");
#endif
                    break;
                case "ALL":
#if !NET48
                    selected.Add("T-PERF-01");
#endif
                    selected.Add("T-PERF-02");
                    selected.Add("T-PERF-03");
#if NET48
                    selected.Add("T-PERF-04");
                    selected.Add("T-PERF-05");
#endif
                    break;
                default:
                    selected.Add(target.ToUpperInvariant());
                    break;
            }

            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "SimpleReports.Benchmarks ({0}, IntPtr.Size={1})", Workloads.RuntimeTag, IntPtr.Size));

            var results = new List<WorkloadResult>();
            bool allPassed = true;

            foreach (string id in selected)
            {
                WorkloadResult r = id switch
                {
                    "T-PERF-01" => Workloads.RunTPerf01(),
                    "T-PERF-02" => Workloads.RunTPerf02(),
                    "T-PERF-03" => Workloads.RunTPerf03(),
                    "T-PERF-04" => Workloads.RunInChildProcess("T-PERF-04"),
                    "T-PERF-05" => Workloads.RunInChildProcess("T-PERF-05"),
                    _ => throw new ArgumentException("Unknown workload: " + id)
                };
                results.Add(r);
                string status = r.Passed ? "PASS" : "FAIL";
                Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "  [{0}] {1}: {2}", status, r.Id, r.Message));
                if (!r.Passed) allPassed = false;
            }

            if (!string.IsNullOrEmpty(jsonOut))
            {
                string? dir = Path.GetDirectoryName(jsonOut);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(jsonOut, JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true }));
            }

            if (!string.IsNullOrEmpty(baselinePath))
            {
                bool update = string.Equals(Environment.GetEnvironmentVariable("SR_UPDATE_PERF_BASELINE"), "1", StringComparison.Ordinal);
                bool skip = string.Equals(Environment.GetEnvironmentVariable("SR_SKIP_PERF_BASELINE"), "1", StringComparison.Ordinal);

                if (update)
                {
                    BaselineFile file = BaselineComparer.Load(baselinePath!);
                    foreach (WorkloadResult r in results)
                    {
                        string key = BaselineComparer.EntryKey(r.Id, r.RuntimeTag);
                        file.Entries[key] = new BaselineEntry
                        {
                            ElapsedMs = r.ElapsedMs,
                            PeakWorkingSetMb = r.Id is "T-PERF-04" or "T-PERF-05" ? r.PeakWorkingSetMb : (double?)null
                        };
                    }
                    BaselineComparer.Save(baselinePath!, file);
                    Console.WriteLine("Updated performance baseline: " + baselinePath);
                }
                else if (!skip && File.Exists(baselinePath))
                {
                    BaselineFile file = BaselineComparer.Load(baselinePath!);
                    List<string> regressions = BaselineComparer.CheckRegressions(file, results);
                    if (regressions.Count > 0)
                    {
                        allPassed = false;
                        foreach (string msg in regressions)
                            Console.Error.WriteLine("  [REGRESSION] " + msg);
                    }
                }
            }

            return allPassed ? 0 : 1;
        }
    }
}
