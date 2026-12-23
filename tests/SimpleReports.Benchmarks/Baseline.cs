using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SimpleReports.Benchmarks
{
    internal sealed class BaselineFile
    {
        public string Updated { get; set; } = "";
        public Dictionary<string, BaselineEntry> Entries { get; set; } = new Dictionary<string, BaselineEntry>(StringComparer.OrdinalIgnoreCase);
    }

    internal sealed class BaselineEntry
    {
        public double ElapsedMs { get; set; }
        public double? PeakWorkingSetMb { get; set; }
    }

    internal static class BaselineComparer
    {
        private const double RegressionRatio = 1.20;
        private const double NoiseFloorMs = 50.0;
        private const double NoiseFloorMb = 10.0;

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        public static bool UpdateRequested => Environment.GetEnvironmentVariable("SR_UPDATE_PERF_BASELINE") == "1";

        public static bool SkipRequested => Environment.GetEnvironmentVariable("SR_SKIP_PERF_BASELINE") == "1";

        public static string EntryKey(string id, string runtime) => id + "@" + runtime;

        public static BaselineFile Load(string path)
        {
            if (!File.Exists(path)) return new BaselineFile();
            string json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<BaselineFile>(json, JsonOptions) ?? new BaselineFile();
        }

        public static void Save(string path, BaselineFile baseline)
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            baseline.Updated = DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            File.WriteAllText(path, JsonSerializer.Serialize(baseline, JsonOptions) + Environment.NewLine);
        }

        public static void Store(BaselineFile baseline, WorkloadResult result, bool withMemory)
        {
            baseline.Entries[EntryKey(result.Id, result.RuntimeTag)] = new BaselineEntry
            {
                ElapsedMs = result.ElapsedMs,
                PeakWorkingSetMb = withMemory ? result.PeakWorkingSetMb : (double?)null
            };
        }

        /// <param name="noiseFloorMs">A time may exceed the baseline by this much even where that is more than 20 %.</param>
        public static List<string> CheckRegressions(BaselineFile baseline, IEnumerable<WorkloadResult> results, double noiseFloorMs = NoiseFloorMs)
        {
            var failures = new List<string>();
            foreach (WorkloadResult r in results)
            {
                string key = EntryKey(r.Id, r.RuntimeTag);
                if (!baseline.Entries.TryGetValue(key, out BaselineEntry? expected)) continue;

                double maxMs = Math.Max(expected.ElapsedMs * RegressionRatio, expected.ElapsedMs + noiseFloorMs);
                if (r.ElapsedMs > maxMs)
                {
                    failures.Add(string.Format(CultureInfo.InvariantCulture,
                        "{0} time regressed: {1:F2} ms > {2:F2} ms (baseline {3:F2} ms × 1.20, noise floor +{4:0.#} ms)",
                        key, r.ElapsedMs, maxMs, expected.ElapsedMs, noiseFloorMs));
                }

                if (expected.PeakWorkingSetMb.HasValue && r.PeakWorkingSetMb > 0)
                {
                    double maxMb = Math.Max(expected.PeakWorkingSetMb.Value * RegressionRatio, expected.PeakWorkingSetMb.Value + NoiseFloorMb);
                    if (r.PeakWorkingSetMb > maxMb)
                    {
                        failures.Add(string.Format(CultureInfo.InvariantCulture,
                            "{0} peak memory regressed: {1:F1} MB > {2:F1} MB (baseline {3:F1} MB × 1.20, noise floor +{4:F0} MB)",
                            key, r.PeakWorkingSetMb, maxMb, expected.PeakWorkingSetMb.Value, NoiseFloorMb));
                    }
                }
            }
            return failures;
        }
    }
}
