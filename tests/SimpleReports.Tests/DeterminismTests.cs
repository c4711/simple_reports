using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.Facade.Tests
{
    /// <summary>
    /// T-DET-01, T-DET-02, T-DET-03 and T-API-03 over every sample, rendered through the facade.
    /// T-DET-02 compares the net48 and net10.0 builds through one approved file, tests/det/samples.sha256: each runtime
    /// must produce the listed hash of the Page Model JSON (byte-identical) and of the PDF with all streams decompressed
    /// (AD24). To write it anew after an intended change, set SR_UPDATE_GOLDEN=1, run one target framework, then run both.
    /// </summary>
    public sealed class DeterminismTests
    {
        private static string HashFile => Path.Combine(TestPaths.Root, "tests", "det", "samples.sha256");

#if NETFRAMEWORK
        private const string RuntimeName = "net48";
#else
        private const string RuntimeName = "net10.0";
#endif

        private static (string PageModel, byte[] Pdf) Render(ReportEngine engine, string name)
        {
            Report report = Samples.Load(engine, name);
            string json = report.DumpLayout();
            var pdf = new MemoryStream();
            report.RenderPdf(pdf);
            return (json, pdf.ToArray());
        }

        [Theory]
        [MemberData(nameof(Samples.All), MemberType = typeof(Samples))]
        public void SameOutputOnEveryRuntime(string name)
        {
            (string json, byte[] pdf) = Render(Samples.Engine(), name);
            byte[] normalized = PdfNormalizer.Normalize(pdf);
            string line = name + " " + Sha256(Encoding.UTF8.GetBytes(json)) + " " + Sha256(normalized);

            // For a failing comparison: the normalized PDF of this runtime, to diff against the other one's.
            string dump = Path.Combine(TestPaths.Root, "TestResults", "det", RuntimeName);
            Directory.CreateDirectory(dump);
            File.WriteAllBytes(Path.Combine(dump, name + ".normalized.pdf.txt"), normalized);

            // The facade gives the approved golden Page Model of the layout tests.
            string golden = Path.Combine(Samples.GoldenFolder, name + ".pagemodel.json");
            if (File.Exists(golden)) Assert.Equal(File.ReadAllText(golden).Replace("\r\n", "\n"), json);

            Dictionary<string, string> approved = File.Exists(HashFile)
                ? File.ReadAllLines(HashFile).Where(l => l.Length > 0 && !l.StartsWith("#", StringComparison.Ordinal)).ToDictionary(l => l.Split(' ')[0], l => l, StringComparer.Ordinal)
                : new Dictionary<string, string>(StringComparer.Ordinal);
            if (Environment.GetEnvironmentVariable("SR_UPDATE_GOLDEN") == "1")
            {
                lock (typeof(DeterminismTests))
                {
                    approved[name] = line;
                    WriteHashes(approved);
                }
                return;
            }
            Assert.True(approved.ContainsKey(name), "No approved hashes for " + name + " in " + HashFile + "; write them with SR_UPDATE_GOLDEN=1.");
            Assert.Equal(approved[name], line);
        }

        private static void WriteHashes(Dictionary<string, string> approved)
        {
            var text = new StringBuilder();
            text.Append("# T-DET-02 (test plan 4.8): sample, SHA-256 of the Page Model JSON, SHA-256 of the PDF with all streams decompressed.\n");
            text.Append("# Both the net48 and the net10.0 test runs must match. Written with SR_UPDATE_GOLDEN=1 (DeterminismTests).\n");
            foreach (string key in approved.Keys.OrderBy(k => k, StringComparer.Ordinal)) text.Append(approved[key]).Append('\n');
            Directory.CreateDirectory(Path.GetDirectoryName(HashFile)!);
            File.WriteAllText(HashFile, text.ToString(), new UTF8Encoding(false));
        }

        [Theory]
        [MemberData(nameof(Samples.All), MemberType = typeof(Samples))]
        public void TwoEnginesGiveTheSameBytes(string name)
        {
            // T-DET-01 within one process: two engines (own font caches), byte-identical PDF and Page Model.
            (string json1, byte[] pdf1) = Render(Samples.Engine(), name);
            (string json2, byte[] pdf2) = Render(Samples.Engine(), name);
            Assert.Equal(json1, json2);
            Assert.Equal(pdf1, pdf2);
        }

        [Theory]
        [InlineData("tr-TR")]
        [InlineData("en-US")]
        [InlineData("de-DE")]
        public void OutputDoesNotDependOnTheThreadCulture(string culture)
        {
            // T-DET-03: with Culture and Now set, the thread's culture and UI culture do not change any sample's output.
            Dictionary<string, (string, byte[])> expected = Samples.Names.ToDictionary(n => n, n => Render(Samples.Engine(), n), StringComparer.Ordinal);
            CultureInfo saved = CultureInfo.CurrentCulture, savedUi = CultureInfo.CurrentUICulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
                foreach (string name in Samples.Names)
                {
                    (string json, byte[] pdf) = Render(Samples.Engine(), name);
                    Assert.Equal(expected[name].Item1, json);
                    Assert.Equal(expected[name].Item2, pdf);
                }
            }
            finally
            {
                CultureInfo.CurrentCulture = saved;
                CultureInfo.CurrentUICulture = savedUi;
            }
        }

        [Fact]
        public void ASecondProcessUnderAnotherCultureGivesTheSameBytes()
        {
            // T-DET-01 across processes and T-DET-03: tests/SimpleReports.DetRunner renders every sample in a process of
            // its own under tr-TR; its PDFs and Page Models must be byte-identical with this process's.
            string runner = Path.Combine(AppContext.BaseDirectory.Replace(
                Path.DirectorySeparatorChar + "SimpleReports.Tests" + Path.DirectorySeparatorChar,
                Path.DirectorySeparatorChar + "SimpleReports.DetRunner" + Path.DirectorySeparatorChar), "SimpleReports.DetRunner.exe");
            Assert.True(File.Exists(runner), "Build tests/SimpleReports.DetRunner first: " + runner);

            var start = new System.Diagnostics.ProcessStartInfo(runner, "tr-TR")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = new UTF8Encoding(false),
                CreateNoWindow = true,
            };
            string output;
            var error = new StringBuilder();
            using (System.Diagnostics.Process process = System.Diagnostics.Process.Start(start)!)
            {
                process.ErrorDataReceived += (_, e) => { lock (error) error.AppendLine(e.Data); };
                process.BeginErrorReadLine();
                output = process.StandardOutput.ReadToEnd();
                Assert.True(process.WaitForExit(120000), "the runner did not finish");
                Assert.True(process.ExitCode == 0, error.ToString());
            }

            string[] lines = output.Split(new[] { (char)13, (char)10 }, StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(Samples.Names.Count, lines.Length);
            ReportEngine engine = Samples.Engine();
            for (int i = 0; i < lines.Length; i++)
            {
                (string json, byte[] pdf) = Render(engine, Samples.Names[i]);
                Assert.Equal(Samples.Names[i] + " " + Sha256(Encoding.UTF8.GetBytes(json)) + " " + Sha256(pdf), lines[i]);
            }
        }

        [Fact]
        public void OneEngineRendersOnEightThreads()
        {
            // T-API-03: one ReportEngine, 8 threads x 50 renders of different reports, identical to sequential renders.
            ReportEngine engine = Samples.Engine();
            Dictionary<string, byte[]> sequential = Samples.Names.ToDictionary(n => n, n => Render(engine, n).Pdf, StringComparer.Ordinal);

            const int threads = 8;
            const int renders = 50;
            var failures = new List<string>();
            var workers = new Thread[threads];
            for (int t = 0; t < threads; t++)
            {
                int thread = t;
                workers[t] = new Thread(() =>
                {
                    for (int i = 0; i < renders; i++)
                    {
                        string name = Samples.Names[(thread * 7 + i) % Samples.Names.Count];
                        try
                        {
                            if (!Render(engine, name).Pdf.SequenceEqual(sequential[name]))
                                lock (failures) failures.Add("thread " + thread + ", render " + i + ": " + name + " differs");
                        }
                        catch (Exception ex)
                        {
                            lock (failures) failures.Add("thread " + thread + ", render " + i + ": " + name + ": " + ex);
                        }
                    }
                });
                workers[t].Start();
            }
            foreach (Thread worker in workers) worker.Join();
            Assert.True(failures.Count == 0, string.Join("\n", failures.Take(10)));
        }

        private static string Sha256(byte[] bytes)
        {
            using (SHA256 sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }
    }

    /// <summary>
    /// A PDF with every Flate stream decompressed and everything that depends on the compressed sizes (stream lengths,
    /// the xref table, startxref) removed (AD24): what the net48 and net10.0 builds must agree on.
    /// </summary>
    internal static class PdfNormalizer
    {
        private static readonly Encoding Latin1 = Encoding.GetEncoding(28591);
        private static readonly Regex StreamStart = new Regex(@">>\s*stream(\r\n|\n)", RegexOptions.Compiled);
        private static readonly Regex Length = new Regex(@"/Length\s+(\d+)(?!\s+\d+\s+R)", RegexOptions.Compiled);

        public static byte[] Normalize(byte[] pdf)
        {
            string raw = Latin1.GetString(pdf);
            var output = new MemoryStream();
            int position = 0;
            foreach (Match match in StreamStart.Matches(raw))
            {
                if (match.Index < position) continue;
                int objStart = raw.LastIndexOf(" obj", match.Index, StringComparison.Ordinal);
                if (objStart < position) throw new InvalidDataException("Stream without its object at " + match.Index);
                string dictionary = raw.Substring(objStart, match.Index + 2 - objStart);
                Match length = Length.Match(dictionary);
                if (!length.Success) throw new InvalidDataException("Stream without a direct /Length at " + match.Index);
                int dataStart = match.Index + match.Length;
                int dataLength = int.Parse(length.Groups[1].Value, CultureInfo.InvariantCulture);

                Append(output, Strip(raw.Substring(position, objStart - position)));
                Append(output, Length.Replace(dictionary, "/Length ?") + "\nstream\n");
                byte[] data = new byte[dataLength];
                Array.Copy(pdf, dataStart, data, 0, dataLength);
                byte[] content = dictionary.Contains("/FlateDecode") ? Inflate(data) : data;
                output.Write(content, 0, content.Length);
                Append(output, "\n");
                position = raw.IndexOf("endstream", dataStart + dataLength, StringComparison.Ordinal);
                if (position < 0) throw new InvalidDataException("Stream without endstream at " + match.Index);
            }
            Append(output, Strip(raw.Substring(position)));
            return output.ToArray();
        }

        /// <summary>Removes the xref tables and startxref offsets from text outside streams.</summary>
        private static string Strip(string text)
        {
            text = Regex.Replace(text, @"xref(\r\n|\n|\r).*?(?=trailer)", "xref ?\n", RegexOptions.Singleline);
            // The post-save layer pads its fixed trailer comment to the length of PDFsharp's, which names the runtime (AD23).
            text = Regex.Replace(text, @"% SimpleReports +", "% SimpleReports");
            return Regex.Replace(text, @"startxref\s+\d+", "startxref ?");
        }

        private static byte[] Inflate(byte[] zlib)
        {
            using (var input = new MemoryStream(zlib, 2, zlib.Length - 2))
            using (var deflate = new DeflateStream(input, CompressionMode.Decompress))
            using (var result = new MemoryStream())
            {
                deflate.CopyTo(result);
                return result.ToArray();
            }
        }

        private static void Append(Stream stream, string text)
        {
            byte[] bytes = Latin1.GetBytes(text);
            stream.Write(bytes, 0, bytes.Length);
        }
    }
}
