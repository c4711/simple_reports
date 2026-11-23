using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using SimpleReports.Data;
using SimpleReports.Diagnostics;
using SimpleReports.Expressions;
using Xunit;

namespace SimpleReports.Core.Tests.Expressions
{
    /// <summary>
    /// T-FX-CONF (test plan §4.2): the formula conformance suite. Every case in tests/conformance/*.cases.json is a
    /// formula (or a database field) on the one record of record.json, with the text Crystal showed for it, per run of
    /// report options and culture. The engine must produce the same text; an expected "#ERROR …" must be an error.
    /// </summary>
    public sealed class ConformanceTests
    {
        public static IEnumerable<object[]> FileRuns() =>
            CaseFiles().SelectMany(f => Runs(f).Select(r => new object[] { Path.GetFileName(f), r }));

        [Theory]
        [MemberData(nameof(FileRuns))]
        public void MatchesCrystal(string file, string run)
        {
            var failures = new List<string>();
            int passed = Evaluate(Path.Combine(Folder, file), run, failures);
            Assert.True(failures.Count == 0, failures.Count + " of " + (passed + failures.Count) + " cases differ from Crystal in run '" + run + "':\n" + string.Join("\n", failures));
        }

        [Fact]
        public void SuiteCoversEveryFunction()
        {
            // T-FX-CONF: every function of the library has at least one Crystal case.
            var exempt = new Dictionary<string, string> { ["GroupName"] = "needs a group; engine test GroupNameShowsTheKey" };
            string formulas = string.Join("\n", CaseFiles().SelectMany(f => Cases(f)).Select(c => c.Formula ?? ""));
            var missing = FunctionLibrary.All
                .Where(f => !exempt.ContainsKey(f.Name))
                .Where(f => formulas.IndexOf(f.Name + "(", StringComparison.OrdinalIgnoreCase) < 0)
                .Select(f => f.Name)
                .ToList();
            Assert.True(missing.Count == 0, "No conformance case for: " + string.Join(", ", missing));
            foreach (var special in FunctionLibrary.SpecialFields.Where(s => s.Field != SpecialField.PageNumber && s.Field != SpecialField.TotalPageCount
                && s.Field != SpecialField.PageNofM && s.Field != SpecialField.PrintDate && s.Field != SpecialField.PrintTime))
                Assert.Contains(special.Name, formulas, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void SuiteHasTheK8CasesAndTheWp3Probes()
        {
            int count = CaseFiles().Sum(f => Cases(f).Count);
            Assert.True(count >= 600, count + " cases");
        }

        // ------------------------------------------------------------------ harness

        private static string Folder
        {
            get
            {
                string? dir = AppContext.BaseDirectory;
                while (dir != null && !File.Exists(Path.Combine(dir, "SimpleReports.sln"))) dir = Path.GetDirectoryName(dir);
                if (dir == null) throw new InvalidOperationException("Repository root not found from " + AppContext.BaseDirectory);
                return Path.Combine(dir, "tests", "conformance");
            }
        }

        private static IEnumerable<string> CaseFiles() => Directory.GetFiles(Folder, "*.cases.json").OrderBy(f => f, StringComparer.Ordinal);

        private static IReadOnlyList<string> Runs(string file)
        {
            using (JsonDocument doc = Read(file))
                return doc.RootElement.GetProperty("runs").EnumerateArray().Select(r => r.GetString()!).ToList();
        }

        private static JsonDocument Read(string file) => JsonDocument.Parse(File.ReadAllText(file, Encoding.UTF8));

        internal sealed class Case
        {
            public string Id = "";
            public string? Type;
            public string? Formula;
            public string? Field;
            public string? Format;
            public Dictionary<string, string> Expected = new Dictionary<string, string>();
            public Dictionary<string, string> Skip = new Dictionary<string, string>();

            public string? ExpectedFor(string run) => Expected.TryGetValue(run, out string? e) ? e : Expected["base"];
        }

        private static List<Case> Cases(string file)
        {
            var result = new List<Case>();
            using (JsonDocument doc = Read(file))
                foreach (JsonElement c in doc.RootElement.GetProperty("cases").EnumerateArray())
                {
                    var item = new Case { Id = c.GetProperty("id").GetString()! };
                    if (c.TryGetProperty("type", out JsonElement t)) item.Type = t.GetString();
                    if (c.TryGetProperty("formula", out JsonElement f)) item.Formula = f.GetString();
                    if (c.TryGetProperty("field", out JsonElement fl)) item.Field = fl.GetString();
                    if (c.TryGetProperty("format", out JsonElement fm)) item.Format = fm.GetString();
                    JsonElement e = c.GetProperty("expected");
                    if (e.ValueKind == JsonValueKind.String) item.Expected["base"] = e.GetString()!;
                    else foreach (JsonProperty p in e.EnumerateObject()) item.Expected[p.Name] = p.Value.GetString()!;
                    if (c.TryGetProperty("skip", out JsonElement s))
                        foreach (JsonProperty p in s.EnumerateObject()) item.Skip[p.Name] = p.Value.GetString()!;
                    result.Add(item);
                }
            return result;
        }

        private static int Evaluate(string file, string run, List<string> failures)
        {
            List<Case> cases = Cases(file);
            var scope = new RecordScope(Path.Combine(Folder, "record.json"), run, cases);
            int passed = 0;
            foreach (Case c in cases)
            {
                if (c.Skip.ContainsKey(run) || c.Skip.ContainsKey("*")) continue;
                string expected = c.ExpectedFor(run)!;
                string actual = scope.Text(c);
                bool ok = expected.StartsWith("#ERROR", StringComparison.Ordinal) ? actual.StartsWith("#ERROR", StringComparison.Ordinal) : actual == expected;
                if (ok) passed++;
                else failures.Add("  " + c.Id + "  " + (c.Formula ?? "{" + c.Field + "}") + "\n      Crystal: [" + expected + "]\n      ours:    [" + actual + "]");
            }
            return passed;
        }

        /// <summary>The bind scope of a conformance case: the record's fields, the file's other cases as formulas, summaries over the one record.</summary>
        private sealed class RecordScope : BindScope, IRunState
        {
            private readonly Dictionary<FieldRef, (int Index, FieldType Type)> _fields = new Dictionary<FieldRef, (int, FieldType)>();
            private readonly Value[] _row;
            private readonly Dictionary<string, Case> _cases;
            private readonly Dictionary<string, CompiledFormula> _compiled = new Dictionary<string, CompiledFormula>(StringComparer.OrdinalIgnoreCase);
            private readonly HashSet<string> _compiling = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            private readonly List<(SummaryFunction Function, Evaluator Argument)> _summaries = new List<(SummaryFunction, Evaluator)>();
            private readonly CrystalSemantics _semantics;
            private readonly FormulaCompiler _compiler;

            public RecordScope(string recordFile, string run, List<Case> cases)
            {
                _cases = cases.ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);
                using (JsonDocument doc = Read(recordFile))
                {
                    JsonElement options = doc.RootElement.GetProperty("runs").GetProperty(run);
                    var culture = CultureInfo.GetCultureInfo(options.GetProperty("culture").GetString()!);
                    bool convertNull = options.GetProperty("convertNullToDefault").GetBoolean();
                    _semantics = new CrystalSemantics(culture, options.GetProperty("caseInsensitiveStrings").GetBoolean(),
                        options.GetProperty("convertOtherNullsToDefault").GetBoolean());

                    string table = doc.RootElement.GetProperty("table").GetString()!;
                    var values = new List<Value>();
                    foreach (JsonElement f in doc.RootElement.GetProperty("fields").EnumerateArray())
                    {
                        FieldType type = ParseType(f.GetProperty("type").GetString()!);
                        Value v = ReadValue(f.GetProperty("value"), type);
                        if (v.IsNull && convertNull) v = CrystalSemantics.Default(type); // "convert database null to default" (K8)
                        _fields[new FieldRef(table, f.GetProperty("name").GetString()!)] = (values.Count, type);
                        values.Add(v);
                    }
                    _row = values.ToArray();
                }
                _compiler = new FormulaCompiler(this, _semantics);
            }

            private static Value ReadValue(JsonElement e, FieldType type)
            {
                if (e.ValueKind == JsonValueKind.Null) return Value.Null;
                switch (type)
                {
                    case FieldType.Number: return Value.FromNumber(e.GetDouble());
                    case FieldType.Boolean: return Value.FromBoolean(e.GetBoolean());
                    case FieldType.DateTime: return Value.FromDateTime(DateTime.Parse(e.GetString()!, CultureInfo.InvariantCulture));
                    // Crystal drops trailing blanks when it reads a string field (K8 s19, K10).
                    default: return Value.FromString(e.GetString()!.TrimEnd(' '));
                }
            }

            public static FieldType ParseType(string type)
            {
                switch (type)
                {
                    case "number": return FieldType.Number;
                    case "currency": return FieldType.Currency;
                    case "boolean": return FieldType.Boolean;
                    case "date": return FieldType.Date;
                    case "datetime": return FieldType.DateTime;
                    case "time": return FieldType.Time;
                    default: return FieldType.String;
                }
            }

            private EvalContext Context() => new EvalContext
            {
                Row = _row,
                RowIndex = 0,
                Rows = new[] { _row },
                RecordNumber = 1,
                Now = new DateTime(2026, 11, 23, 10, 30, 0),
                State = this,
                PageNumber = 1,
                TotalPageCount = 1,
            };

            /// <summary>The case's text as Crystal's CSV export shows it, or "#ERROR …".</summary>
            public string Text(Case c)
            {
                if (c.Field != null)
                {
                    int dot = c.Field.IndexOf('.');
                    var (index, _) = _fields[new FieldRef(c.Field.Substring(0, dot), c.Field.Substring(dot + 1))];
                    return _semantics.Formatter.Format(_row[index], c.Format);
                }
                var errors = new List<Diagnostic>();
                CompiledFormula? formula = Formula(c.Id, new SourceLocation("case", 1, 1), errors);
                if (errors.Count > 0) return "#ERROR " + string.Join(" | ", errors.Select(e => e.Code + " " + e.Message));
                try
                {
                    Value v = formula!.Evaluate(Context());
                    return _semantics.Formatter.Format(v, c.Format);
                }
                catch (FormulaRuntimeException ex)
                {
                    return "#ERROR " + ex.Message;
                }
            }

            public override bool TryGetColumn(FieldRef field, out int index, out FieldType type)
            {
                bool found = _fields.TryGetValue(field, out var f);
                index = f.Index;
                type = f.Type;
                return found;
            }

            public override bool TryGetParameter(string name, out Value value, out FieldType type)
            {
                value = Value.Null;
                type = FieldType.String;
                return false;
            }

            public override CompiledFormula? Formula(string name, SourceLocation location, List<Diagnostic> errors)
            {
                if (_compiled.TryGetValue(name, out CompiledFormula? done)) return done;
                if (!_cases.TryGetValue(name, out Case? c) || c.Formula == null) return null;
                if (!_compiling.Add(name)) throw new InvalidOperationException("cycle at " + name);
                var bag = new DiagnosticBag();
                Node? node = FormulaCompiler.TryParse(c.Formula, location, bag);
                errors.AddRange(bag.Items);
                CompiledFormula result = _compiler.CompileNamed(c.Id, ParseType(c.Type ?? "string"), node, location, errors);
                _compiling.Remove(name);
                _compiled[name] = result;
                return result;
            }

            public override bool TryGetRunningTotal(string name, out int id, out FieldType type)
            {
                id = -1;
                type = FieldType.Number;
                return false;
            }

            public override int Summary(SummaryFunction function, Evaluator argument, string key, FieldRef? group, SourceLocation location, List<Diagnostic> errors)
            {
                _summaries.Add((function, argument));
                return _summaries.Count - 1;
            }

            public override CompiledFormula? DeclaredSummary(string name, SourceLocation location, List<Diagnostic> errors) => null;

            public override string? Suggest(FieldRef field) => null;

            /// <summary>A summary over the one record: nulls are skipped, so Count is 0 or 1 and the others are the value or null.</summary>
            public Value Summary(int id, int row)
            {
                var (function, argument) = _summaries[id];
                Value v = argument(Context());
                if (function == SummaryFunction.Count) return Value.FromNumber(v.IsNull ? 0 : 1);
                return v;
            }

            public Value RunningTotal(int id, int row) => Value.Null;
        }
    }
}
