using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using SimpleReports.PageModel;
using SimpleReports.Pdf;
using Xunit;

namespace SimpleReports.ZugFerd.Tests
{
    /// <summary>
    /// T-EI-04 (EN 16931 + XRechnung 3.0 Schematron via Mustangproject) and T-EI-05 (hybrid PDF/A-3b via both
    /// veraPDF 3b and Mustangproject). Runs under <c>Category=EInvoice</c> (dev-only; configured via
    /// <c>local/einvoice.json</c> or <c>SR_VERAPDF</c> / <c>SR_MUSTANG_JAR</c> / <c>SR_JAVA_HOME</c>).
    /// </summary>
    [Trait("Category", "EInvoice")]
    public sealed class EInvoiceMustangTests : IDisposable
    {
        private static readonly DateTime FixedNow = new DateTime(2026, 12, 16, 10, 30, 0);
        private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "sr-zugferd-ei-" + Guid.NewGuid().ToString("N"));

        public EInvoiceMustangTests()
        {
            Directory.CreateDirectory(_tempDir);
        }

        public void Dispose()
        {
            try { Directory.Delete(_tempDir, true); } catch (IOException) { }
        }

        public static IEnumerable<object[]> AllXmlScenarios()
        {
            yield return new object[] { "01_standard_b2b.xml", ZugFerdTestFixtures.StandardB2B() };
            yield return new object[] { "02_credit_note.xml", ZugFerdTestFixtures.CreditNote() };
            yield return new object[] { "03_multi_vat.xml", ZugFerdTestFixtures.MultiVatRates() };
            yield return new object[] { "03b_outside_scope_o.xml", ZugFerdTestFixtures.OutsideScopeVatO() };
            yield return new object[] { "04_sepa_direct_debit.xml", ZugFerdTestFixtures.SepaDirectDebit() };
            yield return new object[] { "05_allowances_charges.xml", ZugFerdTestFixtures.AllowancesAndCharges() };
            yield return new object[] { "06a_basic.xml", ZugFerdTestFixtures.BasicProfile() };
            yield return new object[] { "06b_basic_wl.xml", ZugFerdTestFixtures.BasicWLProfile() };
            yield return new object[] { "07_xrechnung_30.xml", ZugFerdTestFixtures.XRechnung30() };
        }

        [Theory]
        [MemberData(nameof(AllXmlScenarios))]
        public void StandaloneXmlPassesMustangEn16931AndXRechnungValidation(string fileName, ZugFerdInvoice invoice)
        {
            byte[] xml = ZugFerdWriter.WriteXml(invoice);
            string path = Path.Combine(_tempDir, fileName);
            File.WriteAllBytes(path, xml);

            AssertPassesMustang(path);
        }

        /// <param name="ownWriter">The own PDF writer (WP31) instead of the product's renderer.</param>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void HybridPdfPassesBothVeraPdf3bAndMustangValidation(bool ownWriter)
        {
            ZugFerdInvoice invoice = ZugFerdTestFixtures.MultiVatRates();
            PdfOptions options = ZugFerdWriter.ToPdfOptions(invoice, FixedNow, 304.70m);

            string fontPath = Path.Combine(ZugFerdTestFixtures.RepositoryRoot, "fonts", "LiberationSans-Regular.ttf"), fontHash;
            using (var sha = System.Security.Cryptography.SHA256.Create())
                fontHash = "sha256:" + BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(fontPath))).Replace("-", "").ToLowerInvariant();
            var model = new PageModelDocument(
                PageModelDocument.CurrentVersion,
                "HybridInvoice",
                new[] { new FontEntry("f1", "Liberation Sans", false, false, fontPath, 0, fontHash) },
                Array.Empty<ImageEntry>(),
                new[]
                {
                    new Page(1, 1, 595.28, 841.89, false, new PageItem[]
                    {
                        new TextItem(56, 80, "f1", 14, "#000000", "Rechnung RE-2026-0003", 250, false, false, null, "t1"),
                        new TextItem(56, 110, "f1", 11, "#000000", "Gesamtbetrag: 304,70 EUR", 250, false, false, null, "t2"),
                    }),
                });

            string pdfPath = Path.Combine(_tempDir, "hybrid_invoice.pdf");
            using (var fs = File.Create(pdfPath))
            {
                if (ownWriter) Pdf.Writer.PageModelPdfWriter.Render(model, fs, options);
                else PdfRenderer.Render(model, fs, options);
            }

            AssertPassesVeraPdf3b(pdfPath);
            AssertPassesMustang(pdfPath);
        }

        private static void AssertPassesMustang(string filePath)
        {
            (string _, string mustangJar, string? javaHome) = ResolveValidators();
            string javaExe = string.IsNullOrEmpty(javaHome) ? "java" : Path.Combine(javaHome!, "bin", "java.exe");

            var psi = new ProcessStartInfo
            {
                FileName = javaExe,
                Arguments = "-jar \"" + mustangJar + "\" --action validate --source \"" + filePath + "\" --no-notices --disable-file-logging",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };

            using (Process proc = Process.Start(psi)!)
            {
                System.Threading.Tasks.Task<string> stdoutTask = proc.StandardOutput.ReadToEndAsync();
                System.Threading.Tasks.Task<string> stderrTask = proc.StandardError.ReadToEndAsync();
                bool exited = proc.WaitForExit(120000);
                if (!exited)
                {
                    try { proc.Kill(); } catch { }
                }
                string stdout = stdoutTask.GetAwaiter().GetResult();
                string stderr = stderrTask.GetAwaiter().GetResult();
                Assert.True(exited, "Mustang timed out on " + filePath + "\n" + stdout + "\n" + stderr);
                Assert.True(
                    proc.ExitCode == 0 && stdout.Contains("status=\"valid\""),
                    "Mustang validation failed for " + Path.GetFileName(filePath) + " (exit " + proc.ExitCode + "):\n" + stdout + "\n" + stderr);
            }
        }

        private static void AssertPassesVeraPdf3b(string filePath)
        {
            (string veraPdf, string _, string? javaHome) = ResolveValidators();
            var psi = new ProcessStartInfo
            {
                FileName = veraPdf,
                Arguments = "-f 3b --format text -v \"" + filePath + "\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            if (!string.IsNullOrEmpty(javaHome))
            {
                psi.Environment["JAVA_HOME"] = javaHome!;
                string currentPath = psi.Environment.TryGetValue("PATH", out string? p) && p != null ? p : (Environment.GetEnvironmentVariable("PATH") ?? string.Empty);
                psi.Environment["PATH"] = Path.Combine(javaHome!, "bin") + ";" + currentPath;
            }

            using (Process proc = Process.Start(psi)!)
            {
                System.Threading.Tasks.Task<string> stdoutTask = proc.StandardOutput.ReadToEndAsync();
                System.Threading.Tasks.Task<string> stderrTask = proc.StandardError.ReadToEndAsync();
                bool exited = proc.WaitForExit(60000);
                if (!exited)
                {
                    try { proc.Kill(); } catch { }
                }
                string stdout = stdoutTask.GetAwaiter().GetResult();
                string stderr = stderrTask.GetAwaiter().GetResult();
                Assert.True(exited, "veraPDF timed out on " + filePath);
                Assert.True(proc.ExitCode == 0, "veraPDF 3b failed for " + Path.GetFileName(filePath) + ":\n" + stdout + "\n" + stderr);
                Assert.Contains("PASS", stdout);
            }
        }

        private static (string VeraPdf, string MustangJar, string? JavaHome) ResolveValidators()
        {
            string? veraPdf = Environment.GetEnvironmentVariable("SR_VERAPDF");
            string? mustangJar = Environment.GetEnvironmentVariable("SR_MUSTANG_JAR");
            string? javaHome = Environment.GetEnvironmentVariable("SR_JAVA_HOME");

            string configPath = Path.Combine(ZugFerdTestFixtures.RepositoryRoot, "local", "einvoice.json");
            if (File.Exists(configPath))
            {
                string json = File.ReadAllText(configPath, Encoding.UTF8);
                if (string.IsNullOrEmpty(veraPdf)) veraPdf = ReadJsonString(json, "veraPdf");
                if (string.IsNullOrEmpty(mustangJar)) mustangJar = ReadJsonString(json, "mustangJar");
                if (string.IsNullOrEmpty(javaHome)) javaHome = ReadJsonString(json, "javaHome");
            }

            Assert.True(!string.IsNullOrEmpty(veraPdf) && File.Exists(veraPdf),
                "veraPDF executable not configured or not found. Configure local/einvoice.json or set SR_VERAPDF.");
            Assert.True(!string.IsNullOrEmpty(mustangJar) && File.Exists(mustangJar),
                "Mustang CLI JAR not configured or not found. Configure local/einvoice.json (mustangJar) or set SR_MUSTANG_JAR.");
            return (veraPdf!, mustangJar!, javaHome);
        }

        private static string? ReadJsonString(string json, string key)
        {
            Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            return m.Success ? Regex.Unescape(m.Groups[1].Value) : null;
        }
    }
}
