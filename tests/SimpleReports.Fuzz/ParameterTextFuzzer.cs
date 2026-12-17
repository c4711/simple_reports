using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.Processing;

namespace SimpleReports.Fuzz
{
    /// <summary>
    /// Fuzzer for WP26 / AD45 culture-aware parameter text binding (<c>SetParameterFromText</c> / <c>ParameterText.TryParse</c>)
    /// across all 7 parameter types and multiple cultures.
    /// Contract: must only succeed or throw <see cref="ReportException"/> (SR1105); never throw an unhandled exception.
    /// </summary>
    internal static class ParameterTextFuzzer
    {
        private static readonly CultureInfo[] Cultures =
        {
            CultureInfo.GetCultureInfo("de-DE"),
            CultureInfo.GetCultureInfo("en-US"),
            CultureInfo.GetCultureInfo("tr-TR"),
            CultureInfo.InvariantCulture,
        };

        private static readonly string[] Samples =
        {
            "", "   ", "0", "-0", "1.250,50", "1,250.50", "12.50", "12,50",
            "9999999999999999999999999999999999999999", "-9999999999999999999999999999999999999999",
            "1e308", "1e-308", "1e999", "NaN", "Infinity", "-Infinity", "€ 12,34", "$1,234.56",
            "true", "false", "TRUE", "FALSE", "ja", "nein", "wahr", "falsch", "yes", "no", "1", "0", "2",
            "2026-12-16", "16.12.2026", "12/16/2026", "2026-02-29", "9999-12-31", "0001-01-01",
            "0000-00-00", "2026-12-16 25:99:99", "16.12.2026 10:30:00", "16.12.2026 10:30",
            "\0", "\r\n", "\uD800", "abc", "12.34.56.78", "2147483648", "-2147483649",
            "29.02.2024", "29.02.2025", "31.04.2026", "1e-29", "1e29", "\u00A012,50\u00A0", "EUR 99,99", "CHF 1'234.50",
        };

        private const string ReportXml =
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
            "<Report xmlns=\"urn:simplereports:v1\" name=\"ParamFuzz\" version=\"1\">" +
            "  <Page size=\"A4\" />" +
            "  <Parameters>" +
            "    <Parameter name=\"pStr\" type=\"string\" />" +
            "    <Parameter name=\"pNum\" type=\"number\" />" +
            "    <Parameter name=\"pCur\" type=\"currency\" />" +
            "    <Parameter name=\"pTime\" type=\"time\" />" +
            "    <Parameter name=\"pBool\" type=\"boolean\" />" +
            "    <Parameter name=\"pDate\" type=\"date\" />" +
            "    <Parameter name=\"pDt\" type=\"datetime\" />" +
            "  </Parameters>" +
            "  <Sections><Details height=\"20\" /></Sections>" +
            "</Report>";

        private static readonly string[] ParamNames = { "pStr", "pNum", "pCur", "pTime", "pBool", "pDate", "pDt" };

        public static long Run(TimeSpan duration, ulong seed, out string? failure)
        {
            var loadBag = new DiagnosticBag();
            ReportDefinition? def;
            using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(ReportXml)))
            {
                def = ReportReader.Load(ms, "paramfuzz.report.xml", loadBag);
            }
            if (def == null || loadBag.HasErrors)
            {
                failure = "ParameterTextFuzzer failed to load synthetic report definition: " + string.Join("; ", loadBag.Items);
                return 0;
            }

            var processor = new ReportProcessor(new ProcessorOptions(Array.Empty<string>()));
            var emptyProvider = new EmptyDataProvider();
            var rng = new SplitMix64(seed);
            var sw = Stopwatch.StartNew();
            long iterations = 0;

            while (sw.Elapsed < duration)
            {
                iterations++;
                CultureInfo culture = rng.Pick(Cultures);
                var req = new RenderRequest(culture, new DateTime(2026, 12, 16, 10, 30, 0));
                for (int i = 0; i < ParamNames.Length; i++)
                {
                    req.ParameterTexts[ParamNames[i]] = GenerateText(ref rng);
                }

                try
                {
                    processor.Prepare(def, req, emptyProvider, CancellationToken.None);
                }
                catch (ReportException)
                {
                    // Expected diagnostic failure (SR1105).
                }
                catch (Exception ex)
                {
                    var sb = new StringBuilder();
                    sb.AppendLine("Culture: " + culture.Name);
                    foreach (KeyValuePair<string, string> kv in req.ParameterTexts)
                    {
                        sb.AppendLine(kv.Key + " = " + kv.Value);
                    }
                    string path = FuzzSupport.WriteCrashArtifact("parameter_text", seed, iterations, sb.ToString(), ex);
                    failure = $"ParameterTextFuzzer crashed at iteration {iterations} (seed=0x{seed:X16}): {ex.GetType().Name}: {ex.Message}. Saved to {path}";
                    return iterations;
                }
            }

            failure = null;
            return iterations;
        }

        private static string GenerateText(ref SplitMix64 rng)
        {
            int mode = rng.NextInt(100);
            if (mode < 45) return rng.Pick(Samples);
            if (mode < 80)
            {
                string s = rng.Pick(Samples);
                if (s.Length == 0) return s;
                var sb = new StringBuilder(s);
                int ops = rng.NextInt(1, 5);
                for (int i = 0; i < ops && sb.Length > 0; i++)
                {
                    int pos = rng.NextInt(sb.Length);
                    if (rng.NextBool()) sb[pos] = (char)rng.NextInt(0, 128);
                    else sb.Insert(pos, rng.Pick(new[] { ".", ",", "-", ":", "/", " ", "9", "0", "e", "E", "+", "€", "$" }));
                }
                return sb.ToString();
            }

            int len = rng.NextInt(0, 48);
            var rand = new StringBuilder(len);
            for (int i = 0; i < len; i++)
            {
                rand.Append((char)rng.NextInt(0, 256));
            }
            return rand.ToString();
        }

        private sealed class EmptyDataProvider : IDataProvider
        {
            public FetchResult Fetch(DataRequest request, CancellationToken cancellationToken) =>
                new FetchResult(new RowSet(Array.Empty<RowField>(), Array.Empty<Value[]>()), Array.Empty<int>(), false);
        }
    }
}
