using System;
using System.Diagnostics;
using System.Text;
using SimpleReports.Diagnostics;
using SimpleReports.PageModel;

namespace SimpleReports.Fuzz
{
    /// <summary>
    /// Structure-aware + mutational fuzzer for <see cref="PageModelJsonReader.Read(string)"/>.
    /// Contract: must only return a <see cref="PageModelDocument"/> or throw <see cref="ReportException"/> (SR5010–SR5012);
    /// any other exception is a bug.
    /// </summary>
    internal static class PageModelJsonFuzzer
    {
        private static readonly string[] Seeds =
        {
            "{\"version\":\"1.2\",\"report\":\"Minimal\",\"fonts\":[],\"images\":[],\"pages\":[]}",
            "{\"version\":\"1.2\",\"report\":\"Text\",\"fonts\":[{\"id\":\"f1\",\"family\":\"Liberation Sans\",\"bold\":false,\"italic\":false,\"file\":\"a.ttf\",\"index\":0,\"hash\":\"sha256:00\"}],\"images\":[{\"id\":\"i1\",\"file\":\"a.png\",\"hash\":\"sha256:11\",\"widthPx\":4,\"heightPx\":4}],\"pages\":[{\"number\":1,\"total\":1,\"widthPt\":595.28,\"heightPt\":841.89,\"landscape\":false,\"items\":[{\"kind\":\"text\",\"x\":10,\"y\":20,\"font\":\"f1\",\"size\":12,\"color\":\"#000000\",\"text\":\"Hello\",\"width\":50,\"underline\":false,\"strikeout\":false},{\"kind\":\"line\",\"x1\":0,\"y1\":0,\"x2\":100,\"y2\":100,\"width\":1,\"color\":\"#112233\",\"dash\":\"solid\"},{\"kind\":\"rect\",\"x\":1,\"y\":2,\"w\":30,\"h\":40,\"strokeWidth\":1,\"strokeColor\":\"#000000\",\"fillColor\":\"#ffffff\",\"radius\":2},{\"kind\":\"image\",\"x\":5,\"y\":5,\"w\":20,\"h\":20,\"image\":\"i1\",\"scale\":\"fit\"}]}]}",
            "{\"version\":\"2.0\",\"report\":\"Future\",\"fonts\":[],\"images\":[],\"pages\":[]}",
            "{\"version\":\"1.99\",\"report\":\"MinorFuture\",\"extra\":{\"nested\":[1,2,3]},\"fonts\":[],\"images\":[],\"pages\":[]}",
            "\uFEFF{\"version\":\"1.2\",\"report\":\"Bom\",\"fonts\":[],\"images\":[],\"pages\":[]}",
            "{\"version\":\"1.2\",\"version\":\"1.2\",\"report\":\"Dup\",\"fonts\":[],\"images\":[],\"pages\":[]}",
            "{}",
            "[]",
            "null",
            "\"just a string\"",
        };

        private static readonly string[] Tokens =
        {
            "{", "}", "[", "]", ":", ",", "\"", "null", "true", "false",
            "0", "-1", "1e309", "-1e309", "999999999999999999999999999999", "NaN", "Infinity",
            "\"version\"", "\"report\"", "\"fonts\"", "\"images\"", "\"pages\"", "\"items\"",
            "\"kind\"", "\"text\"", "\"line\"", "\"rect\"", "\"image\"", "\"clip\"",
            "\"1.2\"", "\"1.0\"", "\"99999999999.0\"", "\"\\u0000\"", "\"\\uD800\"",
        };

        public static long Run(TimeSpan duration, ulong seed, out string? failure)
        {
            var rng = new SplitMix64(seed);
            var sw = Stopwatch.StartNew();
            long iterations = 0;

            while (sw.Elapsed < duration)
            {
                iterations++;
                string json = Generate(ref rng);
                try
                {
                    PageModelJsonReader.Read(json);
                }
                catch (ReportException)
                {
                    // Expected diagnostic failure (SR5010 / SR5011 / SR5012).
                }
                catch (Exception ex)
                {
                    string path = FuzzSupport.WriteCrashArtifact("pagemodel_json", seed, iterations, json, ex);
                    failure = $"PageModelJsonFuzzer crashed at iteration {iterations} (seed=0x{seed:X16}): {ex.GetType().Name}: {ex.Message}. Saved to {path}";
                    return iterations;
                }
            }

            failure = null;
            return iterations;
        }

        private static string Generate(ref SplitMix64 rng)
        {
            int mode = rng.NextInt(100);
            if (mode < 60)
            {
                return Mutate(rng.Pick(Seeds), ref rng);
            }
            if (mode < 85)
            {
                int count = rng.NextInt(1, 60);
                var sb = new StringBuilder(count * 8);
                for (int i = 0; i < count; i++) sb.Append(rng.Pick(Tokens));
                return sb.ToString();
            }

            // Deep nesting test (must not StackOverflow)
            int depth = rng.NextInt(5, 250);
            char open = rng.NextBool() ? '[' : '{';
            char close = open == '[' ? ']' : '}';
            var deep = new StringBuilder(depth * 6);
            for (int i = 0; i < depth; i++)
            {
                deep.Append(open);
                if (open == '{') deep.Append("\"a\":");
            }
            deep.Append("1");
            for (int i = 0; i < depth; i++) deep.Append(close);
            return deep.ToString();
        }

        private static string Mutate(string input, ref SplitMix64 rng)
        {
            var sb = new StringBuilder(input);
            int ops = rng.NextInt(1, 8);
            for (int i = 0; i < ops && sb.Length > 0; i++)
            {
                int op = rng.NextInt(5);
                int pos = rng.NextInt(sb.Length);
                switch (op)
                {
                    case 0: // delete slice
                        sb.Remove(pos, Math.Min(rng.NextInt(1, 20), sb.Length - pos));
                        break;
                    case 1: // insert token
                        sb.Insert(pos, rng.Pick(Tokens));
                        break;
                    case 2: // flip char
                        sb[pos] = (char)rng.NextInt(0, 128);
                        break;
                    case 3: // truncate
                        sb.Length = pos;
                        break;
                    case 4: // replace quote/brace with escape/control
                        sb[pos] = rng.Pick(new[] { '\\', '\0', '\n', '\r', '"', '[', '{', '}' });
                        break;
                }
            }
            return sb.ToString();
        }
    }
}
