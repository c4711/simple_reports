using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using SimpleReports.Data;
using SimpleReports.Diagnostics;
using SimpleReports.Expressions;

namespace SimpleReports.Fuzz
{
    internal static class FormulaFuzzer
    {
        private static readonly string[] FunctionNames = FormulaLanguage.Functions
            .SelectMany(f => new[] { f.Name }.Concat(f.Aliases))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        private static readonly string[] FieldRefs =
        {
            "{t.n1}", "{t.n2}", "{t.s1}", "{t.s2}", "{t.d1}", "{t.dt1}", "{t.b1}", "{t.c1}", "{t.nullField}", "{missing.x}"
        };

        private static readonly string[] ParamRefs = { "{?pNum}", "{?pStr}", "{?pDate}", "{?pBool}", "{?unknown}" };
        private static readonly string[] BinaryOps = { "+", "-", "*", "/", "\\", "mod", "%", "^", "&", "=", "<>", "<", "<=", ">", ">=", "and", "or", "like", "startswith" };
        private static readonly string[] RangeOps = { "to", "to_", "_to", "_to_" };
        private static readonly string[] SpecialFields = { "PageNumber", "TotalPageCount", "PageNofM", "RecordNumber", "PrintDate", "PrintTime", "Today", "OnFirstRecord", "OnLastRecord" };

        private static readonly string[] InterestingTokens =
        {
            "(", ")", "[", "]", "{", "}", ",", ";", ":", "\"", "'", "#", "//", "\n", "\r\n", "\0",
            "if", "then", "else", "select", "case", "default", "in", "not", "and", "or", "true", "false",
            "0", "-0", "1", "-1", "1e999", "99999999999999999999999999999999", "0.0000000000000001",
            "\"\"", "''", "\"a\"\"b\"", "#2026-01-01#", "#9999-99-99#", "#0000-00-00#", "{t.n1}", "{?pNum}", "{@f1}", "{#rt1}"
        };

        public static long Run(TimeSpan duration, ulong seed, out string? failure)
        {
            string[] seeds = LoadSeedFormulas();
            var rng = new SplitMix64(seed);
            var scope = new FuzzBindScope();
            var semanticsDe = new CrystalSemantics(CultureInfo.GetCultureInfo("de-DE"), caseInsensitiveStrings: true, convertOtherNullsToDefault: false);
            var semanticsEn = new CrystalSemantics(CultureInfo.GetCultureInfo("en-US"), caseInsensitiveStrings: false, convertOtherNullsToDefault: true);
            var compilerDe = new FormulaCompiler(scope, semanticsDe);
            var compilerEn = new FormulaCompiler(scope, semanticsEn);
            Value[][] rows = CreateSyntheticRows();

            long iterations = 0;

            // 1. Explicit adversarial cases run on every invocation (including 5 s smoke)
            foreach (string adversarial in BuildAdversarialCases())
            {
                iterations++;
                if (!ExecuteOne(adversarial, compilerDe, rows, seed, iterations, out failure))
                    return iterations;
            }

            // 2. Timed grammar + mutation fuzzing loop
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed < duration)
            {
                iterations++;
                string formula = rng.NextBool(55)
                    ? GenerateExpression(ref rng, depth: 0, maxDepth: rng.NextInt(1, 7))
                    : Mutate(seeds.Length > 0 ? rng.Pick(seeds) : "{t.n1} + 1", ref rng);

                FormulaCompiler compiler = (iterations & 3) == 0 ? compilerEn : compilerDe;
                if (!ExecuteOne(formula, compiler, rows, seed, iterations, out failure))
                    return iterations;
            }

            failure = null;
            return iterations;
        }

        private static bool ExecuteOne(string formula, FormulaCompiler compiler, Value[][] rows, ulong seed, long iteration, out string? failure)
        {
            try
            {
                var diagnostics = new DiagnosticBag();
                Node? node = FormulaCompiler.TryParse(formula, SourceLocation.None, diagnostics);
                if (node == null || diagnostics.HasErrors)
                {
                    failure = null;
                    return true;
                }

                CompiledFormula? compiled = compiler.Compile(node, SourceLocation.None, diagnostics);
                if (compiled == null || diagnostics.HasErrors)
                {
                    failure = null;
                    return true;
                }

                var ctx = new EvalContext
                {
                    Rows = rows,
                    Now = new DateTime(2026, 6, 15, 10, 30, 0),
                    PageNumber = 1,
                    TotalPageCount = 3
                };

                for (int r = 0; r < rows.Length; r++)
                {
                    ctx.Row = rows[r];
                    ctx.RowIndex = r;
                    ctx.RecordNumber = r + 1;
                    ctx.NullRead = false;
                    try
                    {
                        _ = compiled.Evaluate(ctx);
                    }
                    catch (FormulaRuntimeException)
                    {
                        // Expected runtime error (e.g. division by zero, numeric overflow, bad date) -> SR2501
                    }
                }

                failure = null;
                return true;
            }
            catch (ReportException)
            {
                failure = null;
                return true;
            }
            catch (FormulaSyntaxException)
            {
                failure = null;
                return true;
            }
            catch (FormulaRuntimeException)
            {
                failure = null;
                return true;
            }
            catch (Exception ex)
            {
                string crashFile = FuzzSupport.WriteCrashArtifact("formula", seed, iteration, formula, ex);
                failure = $"Formula fuzzer caught unexpected {ex.GetType().Name} at seed=0x{seed:X16}, iter={iteration} (saved to {crashFile}): {ex.Message}\nInput: {Truncate(formula, 300)}";
                return false;
            }
        }

        private static IEnumerable<string> BuildAdversarialCases()
        {
            yield return "";
            yield return "   \t\r\n  ";
            yield return new string('(', 500) + "1" + new string(')', 500);
            yield return new string('(', 500);
            yield return string.Concat(Enumerable.Repeat("not ", 400)) + "true";
            yield return string.Concat(Enumerable.Repeat("- ", 400)) + "1";
            yield return string.Concat(Enumerable.Repeat("if true then ", 300)) + "1" + string.Concat(Enumerable.Repeat(" else 0", 300));
            yield return "\"" + new string('A', 20_000) + "\"";
            yield return "1" + string.Concat(Enumerable.Repeat(" + 1", 600));
            yield return "1" + string.Concat(Enumerable.Repeat("; 1", 600));
            yield return "ToText(1e999)";
            yield return "ToText(9999999999999999999999999999999999999999)";
            yield return "1 / 0";
            yield return "1 mod 0";
            yield return "1 \\ 0";
            yield return "2 ^ 100000";
            yield return "Date(99999, 99, 99)";
            yield return "Date(0, 0, 0)";
            yield return "Date(-1, -1, -1)";
            yield return "DateAdd(\"d\", 999999999, Date(2026, 1, 1))";
            yield return "ReplicateString(\"x\", 10000000)";
            yield return "Space(10000000)";
            yield return "Mid(\"abc\", -5, -10)";
            yield return "Mid(\"abc\", 1000000, 1000000)";
            yield return "Left(\"abc\", -1)";
            yield return "Right(\"abc\", -1)";
            yield return "InStr(-5, \"abc\", \"a\")";
            yield return "Replace(\"aaa\", \"\", \"bbb\")";
            yield return "Round(1.5, 1000)";
            yield return "Round(1.5, -1000)";
            yield return "ToText(1.5, 1000)";
            yield return "ToText(1.5, -1000)";
            yield return "CDate(\"not-a-date\")";
            yield return "CDbl(\"999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999999\")";
            yield return "\"a\" like \"" + new string('*', 200) + "b\"";
            yield return "\0\0\0";
            yield return "// comment\n{t.n1} + \0";
        }

        private static string GenerateExpression(ref SplitMix64 rng, int depth, int maxDepth)
        {
            if (depth >= maxDepth) return GenerateAtom(ref rng);

            int kind = rng.NextInt(10);
            switch (kind)
            {
                case 0:
                case 1:
                    return GenerateAtom(ref rng);
                case 2:
                case 3:
                    return "(" + GenerateExpression(ref rng, depth + 1, maxDepth) + " " + rng.Pick(BinaryOps) + " " + GenerateExpression(ref rng, depth + 1, maxDepth) + ")";
                case 4:
                    string unary = rng.NextBool() ? "-" : "not ";
                    return unary + "(" + GenerateExpression(ref rng, depth + 1, maxDepth) + ")";
                case 5:
                    string fn = rng.Pick(FunctionNames);
                    int arity = rng.NextInt(0, 5);
                    var args = new string[arity];
                    for (int i = 0; i < arity; i++)
                        args[i] = GenerateExpression(ref rng, depth + 1, maxDepth);
                    return fn + "(" + string.Join(", ", args) + ")";
                case 6:
                    string cond = GenerateExpression(ref rng, depth + 1, maxDepth);
                    string t = GenerateExpression(ref rng, depth + 1, maxDepth);
                    if (rng.NextBool(75))
                        return "if " + cond + " then " + t + " else " + GenerateExpression(ref rng, depth + 1, maxDepth);
                    return "if " + cond + " then " + t;
                case 7:
                    string sel = GenerateExpression(ref rng, depth + 1, maxDepth);
                    string c1 = GenerateExpression(ref rng, depth + 1, maxDepth);
                    string r1 = GenerateExpression(ref rng, depth + 1, maxDepth);
                    string def = GenerateExpression(ref rng, depth + 1, maxDepth);
                    return $"select {sel} case {c1}: {r1} default: {def}";
                case 8:
                    string lhs = GenerateExpression(ref rng, depth + 1, maxDepth);
                    if (rng.NextBool())
                        return $"{lhs} in [{GenerateExpression(ref rng, depth + 1, maxDepth)}, {GenerateExpression(ref rng, depth + 1, maxDepth)} {rng.Pick(RangeOps)} {GenerateExpression(ref rng, depth + 1, maxDepth)}]";
                    return $"{lhs} in {GenerateExpression(ref rng, depth + 1, maxDepth)} {rng.Pick(RangeOps)} {GenerateExpression(ref rng, depth + 1, maxDepth)}";
                default:
                    return GenerateExpression(ref rng, depth + 1, maxDepth) + "; " + GenerateExpression(ref rng, depth + 1, maxDepth);
            }
        }

        private static string GenerateAtom(ref SplitMix64 rng)
        {
            switch (rng.NextInt(9))
            {
                case 0: return rng.Pick(FieldRefs);
                case 1: return rng.Pick(ParamRefs);
                case 2: return rng.Pick(SpecialFields);
                case 3: return rng.NextInt(-1000, 10000).ToString(CultureInfo.InvariantCulture);
                case 4: return (rng.NextInt(-1000, 1000) / 100.0).ToString(CultureInfo.InvariantCulture);
                case 5: return rng.NextBool() ? "true" : "false";
                case 6: return "\"str_" + rng.NextInt(0, 50).ToString(CultureInfo.InvariantCulture) + "\"";
                case 7: return "#2026-0" + rng.NextInt(1, 10) + "-1" + rng.NextInt(0, 9) + "#";
                default: return rng.Pick(InterestingTokens);
            }
        }

        private static string Mutate(string seed, ref SplitMix64 rng)
        {
            var sb = new StringBuilder(seed);
            int ops = rng.NextInt(1, 5);
            for (int op = 0; op < ops; op++)
            {
                switch (rng.NextInt(6))
                {
                    case 0: // truncate
                        if (sb.Length > 1) sb.Length = rng.NextInt(1, sb.Length);
                        break;
                    case 1: // delete slice
                        if (sb.Length > 2)
                        {
                            int start = rng.NextInt(sb.Length);
                            int len = rng.NextInt(1, Math.Min(8, sb.Length - start) + 1);
                            sb.Remove(start, len);
                        }
                        break;
                    case 2: // insert interesting token
                        int pos = rng.NextInt(sb.Length + 1);
                        sb.Insert(pos, rng.Pick(InterestingTokens));
                        break;
                    case 3: // flip random char
                        if (sb.Length > 0)
                            sb[rng.NextInt(sb.Length)] = (char)rng.NextInt(0, 128);
                        break;
                    case 4: // duplicate substring
                        if (sb.Length > 0 && sb.Length < 4000)
                        {
                            int s = rng.NextInt(sb.Length);
                            int l = rng.NextInt(1, Math.Min(16, sb.Length - s) + 1);
                            sb.Insert(rng.NextInt(sb.Length + 1), sb.ToString(s, l));
                        }
                        break;
                    default: // wrap in parens or unary
                        if (sb.Length < 4000)
                        {
                            sb.Insert(0, rng.NextBool() ? "(" : "not (");
                            sb.Append(')');
                        }
                        break;
                }
            }
            return sb.ToString();
        }

        private static string[] LoadSeedFormulas()
        {
            string root = FuzzSupport.FindRepoRoot();
            var list = new List<string>();

            string confDir = Path.Combine(root, "tests", "conformance");
            if (Directory.Exists(confDir))
            {
                foreach (string file in Directory.EnumerateFiles(confDir, "*.cases.json"))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(File.ReadAllText(file));
                        if (doc.RootElement.TryGetProperty("cases", out JsonElement cases) && cases.ValueKind == JsonValueKind.Array)
                        {
                            foreach (JsonElement c in cases.EnumerateArray())
                            {
                                if (c.TryGetProperty("formula", out JsonElement f) && f.ValueKind == JsonValueKind.String)
                                {
                                    string? s = f.GetString();
                                    if (!string.IsNullOrWhiteSpace(s)) list.Add(s);
                                }
                            }
                        }
                    }
                    catch { }
                }
            }

            string samplesDir = Path.Combine(root, "samples", "features");
            if (Directory.Exists(samplesDir))
            {
                foreach (string file in Directory.EnumerateFiles(samplesDir, "*.report.xml"))
                {
                    try
                    {
                        XDocument xdoc = XDocument.Load(file);
                        foreach (XElement el in xdoc.Descendants())
                        {
                            string ln = el.Name.LocalName;
                            if (ln is "Formula" or "RecordSelection" or "Conditional")
                            {
                                if (!string.IsNullOrWhiteSpace(el.Value)) list.Add(el.Value.Trim());
                            }
                            XAttribute? val = el.Attribute("value");
                            if (val != null && !string.IsNullOrWhiteSpace(val.Value)) list.Add(val.Value);
                        }
                    }
                    catch { }
                }
            }

            return list.Distinct(StringComparer.Ordinal).ToArray();
        }

        private static Value[][] CreateSyntheticRows() => new[]
        {
            new[]
            {
                Value.FromNumber(42.5),
                Value.FromNumber(0),
                Value.FromString("Hello World  "),
                Value.FromString("ABC"),
                Value.FromDate(new DateTime(2026, 6, 15)),
                Value.FromDateTime(new DateTime(2026, 6, 15, 14, 30, 0)),
                Value.FromBoolean(true),
                Value.FromCurrency(123.45m),
                Value.Null
            },
            new[]
            {
                Value.FromNumber(-100),
                Value.FromNumber(3.14),
                Value.FromString(""),
                Value.Null,
                Value.FromDate(new DateTime(1999, 12, 31)),
                Value.FromDateTime(new DateTime(2000, 1, 1, 0, 0, 0)),
                Value.FromBoolean(false),
                Value.FromCurrency(-0.01m),
                Value.Null
            }
        };

        private static string Truncate(string s, int max) => s.Length <= max ? s : s.Substring(0, max) + "...";

        private sealed class FuzzBindScope : BindScope
        {
            private static readonly Dictionary<string, (int Index, FieldType Type)> Cols =
                new Dictionary<string, (int, FieldType)>(StringComparer.OrdinalIgnoreCase)
                {
                    ["t.n1"] = (0, FieldType.Number),
                    ["t.n2"] = (1, FieldType.Number),
                    ["t.s1"] = (2, FieldType.String),
                    ["t.s2"] = (3, FieldType.String),
                    ["t.d1"] = (4, FieldType.Date),
                    ["t.dt1"] = (5, FieldType.DateTime),
                    ["t.b1"] = (6, FieldType.Boolean),
                    ["t.c1"] = (7, FieldType.Currency),
                    ["t.nullField"] = (8, FieldType.String),
                };

            public override bool TryGetColumn(FieldRef field, out int index, out FieldType type)
            {
                if (Cols.TryGetValue(field.Name, out var info)) { index = info.Index; type = info.Type; return true; }
                index = -1; type = FieldType.String; return false;
            }

            public override bool TryGetParameter(string name, out Value value, out FieldType type)
            {
                switch (name.ToLowerInvariant())
                {
                    case "pnum": value = Value.FromNumber(10); type = FieldType.Number; return true;
                    case "pstr": value = Value.FromString("test"); type = FieldType.String; return true;
                    case "pdate": value = Value.FromDate(new DateTime(2026, 1, 1)); type = FieldType.Date; return true;
                    case "pbool": value = Value.FromBoolean(true); type = FieldType.Boolean; return true;
                    default: value = Value.Null; type = FieldType.String; return false;
                }
            }

            public override CompiledFormula? Formula(string name, SourceLocation location, List<Diagnostic> errors) => null;
            public override bool TryGetRunningTotal(string name, out int id, out FieldType type) { id = -1; type = FieldType.Number; return false; }
            public override int Summary(SummaryFunction function, Evaluator argument, string key, string? group, SourceLocation location, List<Diagnostic> errors) => 0;
            public override CompiledFormula? DeclaredSummary(string name, SourceLocation location, List<Diagnostic> errors) => null;
            public override string? Suggest(FieldRef field) => null;
        }
    }
}
