using System;
using System.Globalization;
using Xunit;
using Xunit.Abstractions;

namespace SimpleReports.Fuzz
{
    /// <summary>
    /// T-SEC-04 (PQ4, WP22): ~8-second fuzz smoke run executed in every normal build.ps1
    /// (1 s per target across formulas, XML definitions, Page Model JSON, parameter text, Factur-X, ZUGFeRD, and the PDF writer's images and fonts).
    /// </summary>
    public sealed class FuzzSmokeTests
    {
        private readonly ITestOutputHelper _output;

        public FuzzSmokeTests(ITestOutputHelper output) => _output = output;

        [Fact]
        public void FormulaFuzzerSmoke()
        {
            const ulong seed = 0x5245_504F_5254_0001UL;
            long iters = FormulaFuzzer.Run(TimeSpan.FromSeconds(1.0), seed, out string? failure);
            _output.WriteLine($"FormulaFuzzer smoke: {iters:N0} iterations in 1.0 s (seed=0x{seed:X16}).");
            Assert.True(failure == null, failure);
            Assert.True(iters > 50, "Expected at least 50 formula fuzz iterations.");
        }

        [Fact]
        public void XmlReaderFuzzerSmoke()
        {
            const ulong seed = 0x5245_504F_5254_0002UL;
            long iters = XmlFuzzer.Run(TimeSpan.FromSeconds(1.0), seed, out string? failure);
            _output.WriteLine($"XmlFuzzer smoke: {iters:N0} iterations in 1.0 s (seed=0x{seed:X16}).");
            Assert.True(failure == null, failure);
            Assert.True(iters > 50, "Expected at least 50 XML fuzz iterations.");
        }

        [Fact]
        public void PageModelJsonFuzzerSmoke()
        {
            const ulong seed = 0x5245_504F_5254_0003UL;
            long iters = PageModelJsonFuzzer.Run(TimeSpan.FromSeconds(1.0), seed, out string? failure);
            _output.WriteLine($"PageModelJsonFuzzer smoke: {iters:N0} iterations in 1.0 s (seed=0x{seed:X16}).");
            Assert.True(failure == null, failure);
            Assert.True(iters > 50, "Expected at least 50 PageModelJson fuzz iterations.");
        }

        [Fact]
        public void ParameterTextFuzzerSmoke()
        {
            const ulong seed = 0x5245_504F_5254_0004UL;
            long iters = ParameterTextFuzzer.Run(TimeSpan.FromSeconds(1.0), seed, out string? failure);
            _output.WriteLine($"ParameterTextFuzzer smoke: {iters:N0} iterations in 1.0 s (seed=0x{seed:X16}).");
            Assert.True(failure == null, failure);
            Assert.True(iters > 50, "Expected at least 50 ParameterText fuzz iterations.");
        }

        [Fact]
        public void FacturXFuzzerSmoke()
        {
            const ulong seed = 0x5245_504F_5254_0005UL;
            long iters = FacturXFuzzer.Run(TimeSpan.FromSeconds(1.0), seed, out string? failure);
            _output.WriteLine($"FacturXFuzzer smoke: {iters:N0} iterations in 1.0 s (seed=0x{seed:X16}).");
            Assert.True(failure == null, failure);
            Assert.True(iters > 20, "Expected at least 20 Factur-X fuzz iterations.");
        }

        [Fact]
        public void ZugFerdFuzzerSmoke()
        {
            const ulong seed = 0x5245_504F_5254_0006UL;
            long iters = ZugFerdFuzzer.Run(TimeSpan.FromSeconds(1.0), seed, out string? failure);
            _output.WriteLine($"ZugFerdFuzzer smoke: {iters:N0} iterations in 1.0 s (seed=0x{seed:X16}).");
            Assert.True(failure == null, failure);
            Assert.True(iters > 50, "Expected at least 50 ZugFerd fuzz iterations.");
        }

        [Fact]
        public void PdfImageFuzzerSmoke()
        {
            const ulong seed = 0x5245_504F_5254_0007UL;
            long iters = PdfImageFuzzer.Run(TimeSpan.FromSeconds(1.0), seed, out string? failure, out long accepted);
            _output.WriteLine($"PdfImageFuzzer smoke: {iters:N0} iterations, {accepted:N0} written, in 1.0 s (seed=0x{seed:X16}).");
            Assert.True(failure == null, failure);
            Assert.True(iters > 50, "Expected at least 50 image fuzz iterations.");
        }

        [Fact]
        public void PdfFontFuzzerSmoke()
        {
            const ulong seed = 0x5245_504F_5254_0008UL;
            long iters = PdfFontFuzzer.Run(TimeSpan.FromSeconds(1.0), seed, out string? failure, out long accepted);
            _output.WriteLine($"PdfFontFuzzer smoke: {iters:N0} iterations, {accepted:N0} written, in 1.0 s (seed=0x{seed:X16}).");
            Assert.True(failure == null, failure);
            Assert.True(iters > 20, "Expected at least 20 font fuzz iterations.");
        }
    }

    /// <summary>
    /// T-SEC-04 (PQ4, WP22): 10-minute fuzz run executed in build.ps1 -Full (75 s per target across all 8 targets),
    /// overridable via <c>SR_FUZZ_SECONDS</c> (total budget split evenly across targets) and <c>SR_FUZZ_SEED</c>
    /// (optional hex or decimal base seed for iterative WP22 soak passes).
    /// </summary>
    [Trait("Category", "Full")]
    public sealed class FuzzExtendedTests
    {
        private const int TargetCount = 8;
        private readonly ITestOutputHelper _output;

        public FuzzExtendedTests(ITestOutputHelper output) => _output = output;

        private static TimeSpan TargetBudget()
        {
            string? env = Environment.GetEnvironmentVariable("SR_FUZZ_SECONDS");
            if (!string.IsNullOrEmpty(env) && double.TryParse(env, NumberStyles.Float, CultureInfo.InvariantCulture, out double totalSeconds) && totalSeconds > 0)
                return TimeSpan.FromSeconds(totalSeconds / TargetCount);
            return TimeSpan.FromSeconds(600.0 / TargetCount);
        }

        private static ulong SeedFor(ulong defaultSeed)
        {
            string? env = Environment.GetEnvironmentVariable("SR_FUZZ_SEED");
            if (string.IsNullOrEmpty(env)) return defaultSeed;
            string s = env.Trim();
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                && ulong.TryParse(s.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong hex))
                return hex ^ defaultSeed;
            if (ulong.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong dec))
                return dec ^ defaultSeed;
            return defaultSeed;
        }

        [Fact]
        public void FormulaFuzzerExtended()
        {
            ulong seed = SeedFor(0x5245_504F_5254_0101UL);
            TimeSpan budget = TargetBudget();
            long iters = FormulaFuzzer.Run(budget, seed, out string? failure);
            FuzzSupport.WriteRunSummary("formula", seed, budget, iters);
            _output.WriteLine($"FormulaFuzzer extended: {iters:N0} iterations in {budget.TotalSeconds:F1} s (seed=0x{seed:X16}).");
            Assert.True(failure == null, failure);
        }

        [Fact]
        public void XmlReaderFuzzerExtended()
        {
            ulong seed = SeedFor(0x5245_504F_5254_0102UL);
            TimeSpan budget = TargetBudget();
            long iters = XmlFuzzer.Run(budget, seed, out string? failure);
            FuzzSupport.WriteRunSummary("xml", seed, budget, iters);
            _output.WriteLine($"XmlFuzzer extended: {iters:N0} iterations in {budget.TotalSeconds:F1} s (seed=0x{seed:X16}).");
            Assert.True(failure == null, failure);
        }

        [Fact]
        public void PageModelJsonFuzzerExtended()
        {
            ulong seed = SeedFor(0x5245_504F_5254_0103UL);
            TimeSpan budget = TargetBudget();
            long iters = PageModelJsonFuzzer.Run(budget, seed, out string? failure);
            FuzzSupport.WriteRunSummary("pagemodel_json", seed, budget, iters);
            _output.WriteLine($"PageModelJsonFuzzer extended: {iters:N0} iterations in {budget.TotalSeconds:F1} s (seed=0x{seed:X16}).");
            Assert.True(failure == null, failure);
        }

        [Fact]
        public void ParameterTextFuzzerExtended()
        {
            ulong seed = SeedFor(0x5245_504F_5254_0104UL);
            TimeSpan budget = TargetBudget();
            long iters = ParameterTextFuzzer.Run(budget, seed, out string? failure);
            FuzzSupport.WriteRunSummary("parameter_text", seed, budget, iters);
            _output.WriteLine($"ParameterTextFuzzer extended: {iters:N0} iterations in {budget.TotalSeconds:F1} s (seed=0x{seed:X16}).");
            Assert.True(failure == null, failure);
        }

        [Fact]
        public void FacturXFuzzerExtended()
        {
            ulong seed = SeedFor(0x5245_504F_5254_0105UL);
            TimeSpan budget = TargetBudget();
            long iters = FacturXFuzzer.Run(budget, seed, out string? failure);
            FuzzSupport.WriteRunSummary("facturx", seed, budget, iters);
            _output.WriteLine($"FacturXFuzzer extended: {iters:N0} iterations in {budget.TotalSeconds:F1} s (seed=0x{seed:X16}).");
            Assert.True(failure == null, failure);
        }

        [Fact]
        public void ZugFerdFuzzerExtended()
        {
            ulong seed = SeedFor(0x5245_504F_5254_0106UL);
            TimeSpan budget = TargetBudget();
            long iters = ZugFerdFuzzer.Run(budget, seed, out string? failure);
            FuzzSupport.WriteRunSummary("zugferd", seed, budget, iters);
            _output.WriteLine($"ZugFerdFuzzer extended: {iters:N0} iterations in {budget.TotalSeconds:F1} s (seed=0x{seed:X16}).");
            Assert.True(failure == null, failure);
        }

        [Fact]
        public void PdfImageFuzzerExtended()
        {
            ulong seed = SeedFor(0x5245_504F_5254_0107UL);
            TimeSpan budget = TargetBudget();
            long iters = PdfImageFuzzer.Run(budget, seed, out string? failure, out long accepted);
            FuzzSupport.WriteRunSummary("pdf_image", seed, budget, iters);
            _output.WriteLine($"PdfImageFuzzer extended: {iters:N0} iterations, {accepted:N0} written, in {budget.TotalSeconds:F1} s (seed=0x{seed:X16}).");
            Assert.True(failure == null, failure);
        }

        [Fact]
        public void PdfFontFuzzerExtended()
        {
            ulong seed = SeedFor(0x5245_504F_5254_0108UL);
            TimeSpan budget = TargetBudget();
            long iters = PdfFontFuzzer.Run(budget, seed, out string? failure, out long accepted);
            FuzzSupport.WriteRunSummary("pdf_font", seed, budget, iters);
            _output.WriteLine($"PdfFontFuzzer extended: {iters:N0} iterations, {accepted:N0} written, in {budget.TotalSeconds:F1} s (seed=0x{seed:X16}).");
            Assert.True(failure == null, failure);
        }
    }
}
