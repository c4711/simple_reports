using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using SimpleReports.PageModel;
using SimpleReports.Pdf;

namespace SimpleReports.Benchmarks
{
    /// <summary>
    /// T-PERF-06/-08 (doc/pdf_writer_spec.md §5): two PDF renderers side by side in one process. The renderers take turns
    /// in blocks; each round gives the ratio of their medians, and the median ratio of all rounds counts.
    /// </summary>
    internal static class PdfComparison
    {
        private const string ColdId = "PW-S16";
        private const int ColdStarts = 10;
        private const double BlockMs = 400;
        private static readonly string[] PeakIds = { "PW-S03", "PW-S14" };

        /// <summary>PW-P07: how much larger than PDFsharp's a file may be; the owner allowed more where speed costs size (PW-Q7).</summary>
        private static double SizeLimit(string id) => id == "PW-S10" || id == "PW-S12" ? 1.75 : 1.10;

        internal sealed class Row
        {
            public string Id { get; set; } = "";
            public string Title { get; set; } = "";
            public string Runtime { get; set; } = "";
            public double BaseMs { get; set; }
            public double CandidateMs { get; set; }
            public double Ratio { get; set; }
            public double[] Ratios { get; set; } = new double[0];
            public double BaseKb { get; set; }
            public double CandidateKb { get; set; }
            public double BaseAllocatedMb { get; set; }
            public double CandidateAllocatedMb { get; set; }
            public double BasePeakMb { get; set; }
            public double CandidatePeakMb { get; set; }
        }

        /// <summary>
        /// The renderers by name. "product" cannot share a process with "pdfsharp" while the product itself uses PDFsharp:
        /// each brings its own process-wide font resolver (AD15).
        /// "writer" is the own writer of WP31.
        /// </summary>
        private static PdfRender Renderer(string name)
        {
            switch (name)
            {
                case "pdfsharp": return PdfSharpBaseline.PdfRenderer.Render;
                case "product": return PdfRenderer.Render;
                case "writer": return Pdf.Writer.PageModelPdfWriter.Render;
                default: throw new ArgumentException("Unknown renderer '" + name + "' (pdfsharp, product, writer).");
            }
        }

        /// <summary>
        /// <c>--pdf [ids|all] [--candidate name] [--limit ratio] [--rounds n] [--json path]</c>. With a limit for the time, the
        /// limits for file size (PW-P07) and peak memory (PW-P06) are checked too, and the exit code is 1 when one is missed.
        /// </summary>
        public static int Run(string[] args)
        {
#if NET48
            AppDomain.MonitoringIsEnabled = true;   // the only allocation counter of net48
#endif
            string ids = "all", candidate = "pdfsharp";
            string? json = null;
            double? limit = null;
            int rounds = 5;
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--candidate": candidate = args[++i]; break;
                    case "--limit": limit = double.Parse(args[++i], CultureInfo.InvariantCulture); break;
                    case "--rounds": rounds = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
                    case "--json": json = args[++i]; break;
                    default: ids = args[i]; break;
                }
            }
            string[]? selected = ids == "all" ? null : ids.Split(',');
            var rows = new List<Row>();
            using (var scenarios = new PdfScenarios())
            {
                List<PdfScenario> all = scenarios.All().ToList();
                if (selected != null)
                {
                    string? unknown = selected.FirstOrDefault(s => s != ColdId && all.All(a => a.Id != s));
                    if (unknown != null) throw new ArgumentException("Unknown scenario: " + unknown);
                    all.RemoveAll(s => !selected.Contains(s.Id));
                }
                Console.WriteLine("PDF renderers: pdfsharp against " + candidate + " (" + Workloads.RuntimeTag + ", " + rounds + " rounds)");
                Console.WriteLine();
                Console.WriteLine("| ID | Scenario | pdfsharp ms | " + candidate + " ms | Ratio | Ratio per round | KB | " + candidate + " KB | Alloc MB | " + candidate + " alloc MB |");
                Console.WriteLine("|---|---|---:|---:|---:|---|---:|---:|---:|---:|");
                foreach (PdfScenario scenario in all) Add(rows, Compare(scenario, Renderer("pdfsharp"), Renderer(candidate), rounds));
            }
            if (selected == null || selected.Contains(ColdId)) Add(rows, Cold(candidate));

            foreach (Row row in rows.Where(r => PeakIds.Contains(r.Id)))
            {
                row.BasePeakMb = Child("peak", "pdfsharp", row.Id);
                row.CandidatePeakMb = Child("peak", candidate, row.Id);
                Console.WriteLine();
                Console.WriteLine(row.Id + " peak working set: pdfsharp " + F(row.BasePeakMb, 0) + " MB, " + candidate + " " + F(row.CandidatePeakMb, 0) + " MB");
            }
            if (json != null)
            {
                string? folder = Path.GetDirectoryName(Path.GetFullPath(json));
                if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder!);
                File.WriteAllText(json, JsonSerializer.Serialize(rows, new JsonSerializerOptions { WriteIndented = true }));
            }

            if (limit == null) return 0;
            var missed = new List<string>();
            foreach (Row row in rows)
            {
                if (row.Ratio > limit) missed.Add(row.Id + " time " + F(row.Ratio, 3));
                if (row.CandidateKb > row.BaseKb * SizeLimit(row.Id)) missed.Add(row.Id + " size " + F(row.CandidateKb / row.BaseKb, 3));
                if (row.CandidatePeakMb > row.BasePeakMb) missed.Add(row.Id + " peak memory " + F(row.CandidatePeakMb, 0) + " MB");
            }
            Console.WriteLine();
            Console.WriteLine(missed.Count > 0
                ? "LIMITS MISSED: " + string.Join(", ", missed)
                : "All limits kept: time ratio " + F(limit.Value, 2) + ", file size, peak memory.");
            return missed.Count > 0 ? 1 : 0;
        }

        private static void Add(List<Row> rows, Row row)
        {
            row.Runtime = Workloads.RuntimeTag;
            rows.Add(row);
            Console.WriteLine("| " + row.Id + " | " + row.Title + " | " + F(row.BaseMs, 2) + " | " + F(row.CandidateMs, 2) + " | " + F(row.Ratio, 3) + " | "
                + string.Join(" ", row.Ratios.Select(r => F(r, 2))) + " | " + F(row.BaseKb, 0) + " | " + F(row.CandidateKb, 0) + " | " + F(row.BaseAllocatedMb, 1) + " | " + F(row.CandidateAllocatedMb, 1) + " |");
        }

        private static Row Compare(PdfScenario scenario, PdfRender first, PdfRender second, int rounds)
        {
            PageModelDocument[] documents = scenario.Documents();
            PdfOptions options = scenario.Options();
            var row = new Row { Id = scenario.Id, Title = scenario.Title };

            row.BaseKb = scenario.Run(documents, options, first) / 1024.0;
            row.CandidateKb = scenario.Run(documents, options, second) / 1024.0;
            double ms = Math.Max(Warm(() => scenario.Run(documents, options, first)), Warm(() => scenario.Run(documents, options, second)));
            row.BaseAllocatedMb = Allocated(() => scenario.Run(documents, options, first));
            row.CandidateAllocatedMb = Allocated(() => scenario.Run(documents, options, second));

            // The same number of renders for both, so that both see the same garbage collection pattern.
            int renders = ms > 250 ? 1 : Math.Max(3, (int)Math.Ceiling(BlockMs / ms));
            var baseMs = new List<double>();
            var candidateMs = new List<double>();
            var ratios = new List<double>();
            for (int round = 0; round < rounds; round++)
            {
                // Two blocks per renderer in the order A B B A, so that a drift of the clock speed cancels out.
                bool swap = round % 2 == 1;
                PdfRender a = swap ? second : first, b = swap ? first : second;
                var ta = new List<double>();
                var tb = new List<double>();
                Block(scenario, documents, options, a, renders, ta);
                Block(scenario, documents, options, b, renders, tb);
                Block(scenario, documents, options, b, renders, tb);
                Block(scenario, documents, options, a, renders, ta);
                double ma = Median(ta), mb = Median(tb);
                baseMs.Add(swap ? mb : ma);
                candidateMs.Add(swap ? ma : mb);
                ratios.Add(swap ? ma / mb : mb / ma);
            }
            row.BaseMs = Median(baseMs);
            row.CandidateMs = Median(candidateMs);
            row.Ratios = ratios.ToArray();
            row.Ratio = Median(ratios);
            return row;
        }

        private static void Block(PdfScenario scenario, PageModelDocument[] documents, PdfOptions options, PdfRender render, int renders, List<double> times)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            for (int i = 0; i < renders; i++)
            {
                long start = Stopwatch.GetTimestamp();
                scenario.Run(documents, options, render);
                times.Add((Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency);
            }
        }

        /// <summary>
        /// Renders until the time has settled; returns the last median in ms. .NET 10 first runs instrumented code, in which a
        /// one-page document takes twice its final time, and replaces it only after many calls and in a quiet moment. So:
        /// at least 800 renders or 5 s, with short pauses, and then until three medians in a row agree within 4 % (at most 15 s).
        /// </summary>
        private static double Warm(Action render)
        {
            var total = Stopwatch.StartNew();
            var medians = new List<double>();
            int renders = 0;
            while (true)
            {
                var times = new List<double>();
                var block = Stopwatch.StartNew();
                while (times.Count == 0 || block.ElapsedMilliseconds < 200)
                {
                    long start = Stopwatch.GetTimestamp();
                    render();
                    times.Add((Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency);
                }
                renders += times.Count;
                medians.Add(Median(times));
                int n = medians.Count;
                bool enough = renders >= 800 || total.ElapsedMilliseconds >= 5000;
                if (enough && n >= 3)
                {
                    double[] last = { medians[n - 1], medians[n - 2], medians[n - 3] };
                    if (last.Max() <= last.Min() * 1.04 || total.ElapsedMilliseconds >= 15000) return medians[n - 1];
                }
                System.Threading.Thread.Sleep(120);
            }
        }

        private static double Allocated(Action render)
        {
            long before = AllocatedBytes();
            render();
            return (AllocatedBytes() - before) / (1024.0 * 1024.0);
        }

        private static long AllocatedBytes() =>
#if NET48
            AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
#else
            GC.GetTotalAllocatedBytes(precise: true);
#endif

        // ------------------------------------------------------------------ new processes

        /// <summary>PW-S16: the first render of a process, 10 processes per renderer, in turns.</summary>
        private static Row Cold(string candidate)
        {
            var a = new List<double>();
            var b = new List<double>();
            for (int i = 0; i < ColdStarts; i++)
            {
                if (i % 2 == 0) { a.Add(Child("cold", "pdfsharp", "PW-S01")); b.Add(Child("cold", candidate, "PW-S01")); }
                else { b.Add(Child("cold", candidate, "PW-S01")); a.Add(Child("cold", "pdfsharp", "PW-S01")); }
            }
            double ma = Median(a), mb = Median(b);
            return new Row { Id = ColdId, Title = "First invoice in a process", BaseMs = ma, CandidateMs = mb, Ratio = mb / ma, Ratios = new[] { mb / ma } };
        }

        private static double Child(string mode, string renderer, string scenario)
        {
            var info = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "SimpleReports.Benchmarks.exe"), "--pdf-child " + mode + " " + renderer + " " + scenario)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true,
            };
            using (Process process = Process.Start(info) ?? throw new InvalidOperationException("Cannot start " + info.FileName))
            {
                string output = process.StandardOutput.ReadToEnd().Trim();
                process.WaitForExit();
                if (process.ExitCode != 0) throw new InvalidOperationException("Child process failed: " + info.Arguments + "\n" + output);
                return double.Parse(output, CultureInfo.InvariantCulture);
            }
        }

        /// <summary><c>--pdf-child cold|peak|hash renderer id</c>: prints ms, MB, or a line per scenario with the hash of its PDF.</summary>
        public static int RunChild(string mode, string renderer, string id)
        {
            using (var scenarios = new PdfScenarios())
            {
                PdfRender render = Renderer(renderer);
                if (mode == "hash")
                {
                    foreach (PdfScenario scenario in scenarios.All().Where(s => s.Threads == 1 && (id == "all" || s.Id == id)))
                    {
                        using (var stream = new MemoryStream())
                        using (SHA256 sha = SHA256.Create())
                        {
                            render(scenario.Documents()[0], stream, scenario.Options());
                            Console.WriteLine(scenario.Id + " " + BitConverter.ToString(sha.ComputeHash(stream.ToArray())).Replace("-", "").ToLowerInvariant());
                        }
                    }
                    return 0;
                }

                PdfScenario one = scenarios.All().Single(s => s.Id == id);
                PageModelDocument[] documents = one.Documents();
                PdfOptions options = one.Options();
                var watch = Stopwatch.StartNew();
                one.Run(documents, options, render);
                double ms = watch.Elapsed.TotalMilliseconds;
                using (Process self = Process.GetCurrentProcess())
                    Console.WriteLine((mode == "peak" ? self.PeakWorkingSet64 / (1024.0 * 1024.0) : ms).ToString("F3", CultureInfo.InvariantCulture));
                return 0;
            }
        }

        private static double Median(List<double> values)
        {
            double[] sorted = values.OrderBy(v => v).ToArray();
            int n = sorted.Length;
            return n % 2 == 1 ? sorted[n / 2] : (sorted[n / 2 - 1] + sorted[n / 2]) / 2;
        }

        private static string F(double value, int digits) => value.ToString("F" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
    }
}
