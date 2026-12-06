using System;
using System.Globalization;
using Xunit;
using Xunit.Abstractions;

namespace SimpleReports.Fuzz
{
    /// <summary>
    /// T-SEC-04 (PQ4): 5-second fuzz smoke run executed in every normal build.ps1
    /// (2.5 s formula fuzzing + 2.5 s XML reader fuzzing).
    /// </summary>
    public sealed class FuzzSmokeTests
    {
        private readonly ITestOutputHelper _output;

        public FuzzSmokeTests(ITestOutputHelper output) => _output = output;

        [Fact]
        public void FormulaFuzzerSmoke()
        {
            const ulong seed = 0x5245_504F_5254_0001UL;
            long iters = FormulaFuzzer.Run(TimeSpan.FromSeconds(2.5), seed, out string? failure);
            _output.WriteLine($"FormulaFuzzer smoke: {iters:N0} iterations in 2.5 s (seed=0x{seed:X16}).");
            Assert.True(failure == null, failure);
            Assert.True(iters > 100, "Expected at least 100 formula fuzz iterations.");
        }

        [Fact]
        public void XmlReaderFuzzerSmoke()
        {
            const ulong seed = 0x5245_504F_5254_0002UL;
            long iters = XmlFuzzer.Run(TimeSpan.FromSeconds(2.5), seed, out string? failure);
            _output.WriteLine($"XmlFuzzer smoke: {iters:N0} iterations in 2.5 s (seed=0x{seed:X16}).");
            Assert.True(failure == null, failure);
            Assert.True(iters > 100, "Expected at least 100 XML fuzz iterations.");
        }
    }

    /// <summary>
    /// T-SEC-04 (PQ4): 10-minute fuzz run executed in build.ps1 -Full (5 min formula + 5 min XML),
    /// overridable via SR_FUZZ_SECONDS (e.g. 86400 for WP22's 24-hour hardening run).
    /// </summary>
    [Trait("Category", "Full")]
    public sealed class FuzzExtendedTests
    {
        private readonly ITestOutputHelper _output;

        public FuzzExtendedTests(ITestOutputHelper output) => _output = output;

        private static TimeSpan HalfBudget()
        {
            string? env = Environment.GetEnvironmentVariable("SR_FUZZ_SECONDS");
            if (!string.IsNullOrEmpty(env) && double.TryParse(env, NumberStyles.Float, CultureInfo.InvariantCulture, out double totalSeconds) && totalSeconds > 0)
                return TimeSpan.FromSeconds(totalSeconds / 2.0);
            return TimeSpan.FromMinutes(5);
        }

        [Fact]
        public void FormulaFuzzerExtended()
        {
            const ulong seed = 0x5245_504F_5254_0101UL;
            TimeSpan budget = HalfBudget();
            long iters = FormulaFuzzer.Run(budget, seed, out string? failure);
            _output.WriteLine($"FormulaFuzzer extended: {iters:N0} iterations in {budget.TotalSeconds:F1} s (seed=0x{seed:X16}).");
            Assert.True(failure == null, failure);
        }

        [Fact]
        public void XmlReaderFuzzerExtended()
        {
            const ulong seed = 0x5245_504F_5254_0102UL;
            TimeSpan budget = HalfBudget();
            long iters = XmlFuzzer.Run(budget, seed, out string? failure);
            _output.WriteLine($"XmlFuzzer extended: {iters:N0} iterations in {budget.TotalSeconds:F1} s (seed=0x{seed:X16}).");
            Assert.True(failure == null, failure);
        }
    }
}
