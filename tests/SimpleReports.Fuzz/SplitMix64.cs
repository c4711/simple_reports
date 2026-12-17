using System;
using System.IO;
using System.Text;

namespace SimpleReports.Fuzz
{
    /// <summary>Deterministic SplitMix64 PRNG so every fuzzer failure is 100 % reproducible from its seed.</summary>
    internal struct SplitMix64
    {
        private ulong _state;

        public SplitMix64(ulong seed) => _state = seed;

        public ulong NextU64()
        {
            ulong z = (_state += 0x9E3779B97F4A7C15UL);
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        public int NextInt(int maxExclusive)
        {
            if (maxExclusive <= 0) return 0;
            return (int)(NextU64() % (ulong)maxExclusive);
        }

        public int NextInt(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive) return minInclusive;
            return minInclusive + NextInt(maxExclusive - minInclusive);
        }

        public bool NextBool(int percentTrue = 50) => NextInt(100) < percentTrue;

        public T Pick<T>(T[] items) => items[NextInt(items.Length)];
    }

    internal static class FuzzSupport
    {
        public static string FindRepoRoot()
        {
            string? dir = AppContext.BaseDirectory;
            while (!string.IsNullOrEmpty(dir))
            {
                if (File.Exists(Path.Combine(dir, "SimpleReports.sln"))) return dir;
                dir = Directory.GetParent(dir)?.FullName;
            }
            dir = Directory.GetCurrentDirectory();
            while (!string.IsNullOrEmpty(dir))
            {
                if (File.Exists(Path.Combine(dir, "SimpleReports.sln"))) return dir;
                dir = Directory.GetParent(dir)?.FullName;
            }
            throw new InvalidOperationException("Could not locate repository root containing SimpleReports.sln.");
        }

        public static string WriteCrashArtifact(string target, ulong seed, long iteration, string input, Exception ex)
        {
            string dir = Path.Combine(FindRepoRoot(), "TestResults", "fuzz");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, $"crash_{target}_{seed:X16}_{iteration}.txt");
            var sb = new StringBuilder();
            sb.AppendLine($"Target: {target}");
            sb.AppendLine($"Seed: 0x{seed:X16}");
            sb.AppendLine($"Iteration: {iteration}");
            sb.AppendLine($"Exception: {ex.GetType().FullName}: {ex.Message}");
            sb.AppendLine(ex.StackTrace);
            sb.AppendLine("--- INPUT ---");
            sb.AppendLine(input);
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            return path;
        }

        public static void WriteRunSummary(string target, ulong seed, TimeSpan duration, long iterations)
        {
            try
            {
                string dir = Path.Combine(FindRepoRoot(), "TestResults", "fuzz");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, $"summary_{target}.txt");
                string line = $"target={target} seed=0x{seed:X16} seconds={duration.TotalSeconds:F1} iterations={iterations}";
                File.WriteAllText(path, line + Environment.NewLine, Encoding.UTF8);
            }
            catch (IOException)
            {
                // Best-effort summary for Wave 2 observability.
            }
        }
    }
}
