using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.Expressions;
using SimpleReports.PageModel;
using SimpleReports.Processing;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.Core.Tests.Expressions
{
    /// <summary>
    /// T-FX (test plan §4.2): lexer, parser, binder and evaluator unit tests; T-FX-RT runtime errors; T-SEC-02 robustness.
    /// Crystal's results themselves are pinned by the conformance suite (<see cref="ConformanceTests"/>).
    /// </summary>
    public sealed class ExpressionTests
    {
        private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

        // ------------------------------------------------------------------ parser

        [Theory]
        [InlineData("1 + 2 * 3 ^ 2", "19,00")]
        [InlineData("-2 ^ 2", "-4,00")]
        [InlineData("2 ^ -1", "0,50")]
        [InlineData("10 \\ 3 * 2", "1,00")]          // * binds tighter than \
        [InlineData("7 mod 3 + 1", "2,00")]           // mod binds tighter than +
        [InlineData("2 * 3 mod 4", "2,00")]           // * binds tighter than mod
        [InlineData("1 + 2 & \"x\"", "3,00x")]        // + binds tighter than &
        [InlineData("not 1 = 2", "Wahr")]
        [InlineData("true or false and false", "Wahr")]
        [InlineData("(true or false) and false", "Falsch")]
        [InlineData("10 % 4", "250,00")]
        [InlineData("1; 2; 3", "3,00")]
        [InlineData("1; 2; 3;", "3,00")]
        [InlineData("// only a comment\n4 // and another", "4,00")]
        [InlineData("'it''s' + \"a \"\"b\"\"\"", "it'sa \"b\"")]
        [InlineData("if 1 > 2 then \"a\" else if 2 > 1 then \"b\" else \"c\"", "b")]
        [InlineData("\"[\" + (if false then \"a\") + \"]\"", "[]")]
        [InlineData("1 + if true then 1 else 2", "2,00")]
        [InlineData("Select 4 Case 1, 2: \"a\" Case 3 to 5: \"b\" Default: \"c\"", "b")]
        [InlineData("Select 5 Case 1 to_ 5: \"a\" Default: \"c\"", "c")]
        [InlineData("Select \"x\" Case \"a\": \"a\"", "")]
        [InlineData("5 in [1, 3 to 6]", "Wahr")]
        [InlineData("1 in 1 _to 10", "Falsch")]
        [InlineData("10 in 1 to 10", "Wahr")]
        [InlineData("\"b\" in \"abc\"", "Wahr")]
        [InlineData("\"abc\" like \"a*\"", "Wahr")]
        [InlineData("\"abc\" like \"*b?\"", "Wahr")]
        [InlineData("\"abc\" like \"a?\"", "Falsch")]
        [InlineData("ToText(#2026-01-31#)", "31.01.2026  00:00:00")]
        [InlineData("Today = CurrentDate()", "Wahr")]
        [InlineData("Maximum([1, 7, 3])", "7,00")]
        public void EvaluatesAsCrystal(string formula, string expected)
        {
            Assert.Equal(expected, new Harness().Text(formula));
        }

        [Theory]
        [InlineData("1e15", 1, "Unexpected 'e15'")]
        [InlineData("\"abc", 0, "no closing \"")]
        [InlineData("{t.n", 0, "no closing '}'")]
        [InlineData("{n} + 1", 0, "{alias.field}")]
        [InlineData("1 +", 3, "Unexpected end of formula")]
        [InlineData("if 1 > 2 \"a\"", 9, "Expected 'then'")]
        [InlineData("#31.01.2026#", 0, "date-time literal")]
        [InlineData("1 2", 2, "an operator or ';' is missing")]
        [InlineData("Trimm", 0, "Did you mean Trim?")]
        [InlineData("Select 1 Default: 2", 0, "at least one Case")]
        [InlineData("x ? 1", 2, "Unexpected character '?'")]
        public void SyntaxErrorsHaveAPositionAndAMessage(string formula, int position, string message)
        {
            var ex = Assert.Throws<FormulaSyntaxException>(() => Parser.Parse(formula));
            Assert.Equal(position, ex.Position);
            Assert.Contains(message, ex.Message);
        }

        [Fact]
        public void EmptyFormulaIsNull()
        {
            Assert.IsType<EmptyNode>(Parser.Parse("  // nothing\n"));
            Assert.Equal("", new Harness().Text(""));
        }

        // ------------------------------------------------------------------ binder

        [Theory]
        [InlineData("1", FieldType.Number)]
        [InlineData("CCur(1) * 2", FieldType.Currency)]
        [InlineData("CCur(1) / CCur(2)", FieldType.Number)]
        [InlineData("if true then 1 else CCur(2)", FieldType.Currency)]
        [InlineData("{t.d} + 1", FieldType.DateTime)]
        [InlineData("Date(2026, 1, 31) + 1", FieldType.Date)]
        [InlineData("Date(2026, 1, 31) - {t.d}", FieldType.Number)]
        [InlineData("if true then Date(2026, 1, 1) else {t.d}", FieldType.DateTime)]
        [InlineData("{t.s} & 1", FieldType.String)]
        [InlineData("Sum({t.c})", FieldType.Currency)]
        [InlineData("Count({t.s})", FieldType.Number)]
        [InlineData("Maximum({t.s})", FieldType.String)]
        [InlineData("Previous({t.n})", FieldType.Number)]
        [InlineData("Round({t.c}, 1)", FieldType.Currency)]
        [InlineData("PrintTime", FieldType.Time)]
        [InlineData("{@twice}", FieldType.Number)]
        public void InfersTypes(string formula, FieldType expected)
        {
            Assert.Equal(expected, new Harness().Compile(formula).Type);
        }

        [Theory]
        [InlineData("\"a\" + 1", "SR2101", "use &")]
        [InlineData("if true then 1 else \"a\"", "SR2101", "must be a number like the first one, not a string")]
        [InlineData("{t.s} = 1", "SR2101", "Cannot compare a string with a number")]
        [InlineData("not 1", "SR2101", "'not' needs a boolean")]
        [InlineData("if 1 then 2", "SR2101", "condition of 'if' must be a boolean")]
        [InlineData("ToText(true, 2)", "SR2101", "ToText does not take (boolean, number)")]
        [InlineData("Left(\"a\")", "SR2003", "Left takes 2 arguments, not 1")]
        [InlineData("Mid(\"a\", 1, 2, 3)", "SR2003", "Mid takes 2 to 3 arguments")]
        [InlineData("IsNull({t.n} + 1)", "SR2003", "IsNull takes a field")]
        [InlineData("Previous(1)", "SR2003", "Previous takes one field or formula")]
        [InlineData("Sum({t.n}, 1)", "SR2003", "must be the field or formula the group is on")]
        [InlineData("Sum({t.s})", "SR2101", "Sum needs a number or currency")]
        [InlineData("Sum({@page})", "SR2103", "it uses PageNumber")]
        [InlineData("Count(Previous({t.n}))", "SR2103", "Previous/Next")]
        [InlineData("Trimm({t.s})", "SR2002", "Did you mean Trim?")]
        [InlineData("{t.x}", "SR1101", "Unknown field {t.x}")]
        [InlineData("{?nope}", "SR1102", "Unknown parameter")]
        [InlineData("{@twise}", "SR1103", "Did you mean {@twice}?")]
        [InlineData("{#nope}", "SR1107", "Unknown running total")]
        [InlineData("[1, 2]", "SR2101", "only allowed after 'in'")]
        [InlineData("{t.n} in \"abc\"", "SR2101", "needs a string on the left")]
        public void BindingErrorsAreDiagnostics(string formula, string code, string message)
        {
            List<Diagnostic> errors = new Harness().Errors(formula);
            Assert.Contains(errors, e => e.Code == code && e.Message.Contains(message));
        }

        [Fact]
        public void ErrorsPointIntoTheFormula()
        {
            Diagnostic d = Assert.Single(new Harness().Errors("1 + \"a\" + Len({t.x})"), e => e.Code == "SR1101");
            Assert.Equal(15, d.Location.Column); // the column of {t.x} on line 1, 1-based from the formula start at column 1
        }

        [Fact]
        public void DependencyFlagsFollowFormulaReferences()
        {
            var h = new Harness();
            Assert.True(h.Compile("\"Seite \" & {@pages}").UsesTotalPageCount);
            Assert.Equal(FormulaFlags.PageNumber, h.Compile("{@page} + 1").Flags);
            Assert.Equal(FormulaFlags.PreviousNext, h.Compile("Previous({t.n}) = {t.n}").Flags & FormulaFlags.PreviousNext);
            Assert.Equal(FormulaFlags.None, h.Compile("{t.n} + {@twice}").Flags);
        }

        // ------------------------------------------------------------------ evaluation

        [Fact]
        public void NullFieldMakesTheWholeFormulaNull()
        {
            // K8 and WP3 probe: a null read outside IsNull makes the formula null, even where the value is not needed.
            var h = new Harness();
            Assert.Equal("", h.Text("{t.nn} > 0 or true"));
            Assert.Equal("Wahr", h.Text("true or {t.nn} > 0"));
            Assert.Equal("", h.Text("{t.n}; {t.nn}; 5"));
            Assert.Equal("", h.Text("IIf(IsNull({t.nn}), 0, {t.nn})"));
            Assert.Equal("0,00", h.Text("if IsNull({t.nn}) then 0 else {t.nn}"));
            Assert.Equal("", h.Text("{@nullish} + 1"));
            Assert.Equal("Wahr", h.Text("IsNull({@nullish})"));
            Assert.Equal("[]", h.Text("\"[\" + ToText(if false then Date(2026, 1, 1)) + \"]\""));
        }

        [Fact]
        public void ConvertOtherNullsToDefaultAppliesToNamedFormulas()
        {
            var h = new Harness(otherNullsToDefault: true);
            Assert.Equal("1,00", h.Text("{@nullish} + 1"));
            Assert.Equal("Falsch", h.Text("IsNull({@nullish})"));
            Assert.Equal("", h.Text("{t.nn} + 1")); // an element's own formula is not a named formula
        }

        [Fact]
        public void PreviousAndNextReadTheNeighbouringRecords()
        {
            // T-FX-PN (evaluation part; across groups and subreports in WP7): null and PreviousIsNull at the edges.
            var h = new Harness();
            Assert.Equal(new[] { "", "7,00", "8,00" }, h.Rows("Previous({t.n})"));
            Assert.Equal(new[] { "8,00", "9,00", "" }, h.Rows("Next({t.n})"));
            Assert.Equal(new[] { "Wahr", "Falsch", "Falsch" }, h.Rows("PreviousIsNull({t.n})"));
            Assert.Equal(new[] { "Falsch", "Falsch", "Wahr" }, h.Rows("NextIsNull({t.n})"));
            Assert.Equal(new[] { "Wahr", "Falsch", "Falsch" }, h.Rows("OnFirstRecord"));
            Assert.Equal(new[] { "1,00", "2,00", "3,00" }, h.Rows("RecordNumber"));
            Assert.Equal(new[] { "", "Falsch", "Falsch" }, h.Rows("{t.n} = Previous({t.n})"));
        }

        [Theory]
        [InlineData("1 / ({t.n} - 7)", "Division by zero.", 2)]
        [InlineData("Mid({t.s}, 0)", "The start position is less than 1", 0)]
        [InlineData("ToText({t.n}, 11)", "The number of decimal places is too large", 0)]
        [InlineData("ToText({t.n}, \"0 EUR\")", "Bad number format string.", 0)]
        [InlineData("Date(2026, 2, 30)", "A day number must be between 1", 0)]
        [InlineData("10 ^ 400", "Numeric overflow.", 3)]
        [InlineData("ToNumber(\"abc\")", "The string is non-numeric.", 0)]
        [InlineData("Date(2026, 1, 31) + 0.5", "The number of days is out of range.", 18)]
        [InlineData("ReplicateString(\"ab\", 1000000)", "too large", 0)]
        public void RuntimeErrorsCarryMessageAndPosition(string formula, string message, int position)
        {
            var ex = Assert.Throws<FormulaRuntimeException>(() => new Harness().Evaluate(formula));
            Assert.Contains(message, ex.Message);
            Assert.Equal(position, ex.Position);
            Assert.NotNull(ex.Location);
        }

        [Fact]
        public void RuntimeErrorInANamedFormulaNamesIt()
        {
            var ex = Assert.Throws<FormulaRuntimeException>(() => new Harness().Evaluate("1 + {@broken}"));
            Assert.Equal("broken", ex.FormulaName);
            Assert.Equal("broken", ex.Location!.Value.File);
        }

        // ------------------------------------------------------------------ robustness (T-SEC-02)

        [Fact]
        public void DeepNestingIsADiagnosticNotAStackOverflow()
        {
            foreach (string formula in new[]
            {
                new string('(', 5000) + "1" + new string(')', 5000),
                string.Join(" + ", Enumerable.Repeat("1", 5000)),
                string.Concat(Enumerable.Repeat("not ", 5000)) + "true",
                string.Concat(Enumerable.Repeat("-", 5000)) + "1",
                string.Concat(Enumerable.Repeat("if true then ", 3000)) + "1",
            })
            {
                var ex = Assert.Throws<FormulaSyntaxException>(() => Parser.Parse(formula));
                Assert.Contains("nested too deeply", ex.Message);
            }
            Assert.Equal("200,00", new Harness().Text(string.Join(" + ", Enumerable.Repeat("1", 200))));
        }

        [Fact]
        public void FuzzedFormulasOnlyGiveDiagnostics()
        {
            // T-SEC-02: random token soup never throws anything but a syntax error, a binding diagnostic or a formula runtime error.
            string[] pieces =
            {
                "1", "0", "2.5", "\"a\"", "'b'", "{t.n}", "{t.s}", "{t.nn}", "{t.d}", "{t.c}", "{@twice}", "{?p}", "#2026-01-31#", "true",
                "+", "-", "*", "/", "\\", "^", "%", "mod", "&", "=", "<>", "<", ">=", "and", "or", "not", "in", "to", "_to_", "like", "startswith",
                "(", ")", "[", "]", ",", ";", ":", "if", "then", "else", "select", "case", "default",
                "ToText(", "Round(", "Mid(", "Left(", "Date(", "IIf(", "IsNull(", "Previous(", "Sum(", "Maximum(", "Val(", "ReplicateString(",
                "PageNumber", "Today", "x", "}", "{", "#", "\"",
            };
            var random = new FuzzRandom(20261123);
            var harness = new Harness();
            for (int i = 0; i < 4000; i++)
            {
                var sb = new StringBuilder();
                int n = 1 + random.Next(12);
                for (int k = 0; k < n; k++) sb.Append(pieces[random.Next(pieces.Length)]).Append(random.Next(3) == 0 ? "" : " ");
                string formula = sb.ToString();
                try
                {
                    harness.Evaluate(formula, throwOnBindingErrors: false);
                }
                catch (FormulaSyntaxException)
                {
                }
                catch (FormulaRuntimeException)
                {
                }
                catch (Exception ex)
                {
                    Assert.Fail("Formula '" + formula + "' threw " + ex);
                }
            }
        }

        /// <summary>A tiny deterministic generator (System.Random differs between runtimes and is banned in the libraries).</summary>
        private sealed class FuzzRandom
        {
            private uint _state;

            public FuzzRandom(uint seed) { _state = seed; }

            public int Next(int max)
            {
                _state ^= _state << 13;
                _state ^= _state >> 17;
                _state ^= _state << 5;
                return (int)(_state % (uint)max);
            }
        }

        // ------------------------------------------------------------------ engine integration

        [Fact]
        public void FormulaCyclesAreReported()
        {
            IReadOnlyList<Diagnostic> d = Validate(Report(formulas:
                "<Formula name=\"a\" type=\"number\">{@b} + 1</Formula><Formula name=\"b\" type=\"number\">{@a} + 1</Formula>"));
            Assert.Contains(d, x => x.Code == "SR2102" && x.Message.Contains("cycle"));
        }

        [Fact]
        public void DeclaredTypeMustMatchTheFormula()
        {
            Diagnostic d = Assert.Single(Validate(Report(formulas: "<Formula name=\"f\" type=\"number\">\"text\"</Formula>")), x => x.Code == "SR2101");
            Assert.Contains("Formula {@f} is declared as number but its value is a string", d.Message);
            Assert.Equal("type=\"string\"", d.Suggestion);
            Assert.DoesNotContain(Validate(Report(formulas: "<Formula name=\"f\" type=\"currency\">{t.n} * 2</Formula>")), x => x.Severity == DiagnosticSeverity.Error);
        }

        [Fact]
        public void DeclaredSummaryOverPageNumberIsAnError()
        {
            IReadOnlyList<Diagnostic> d = Validate(Report(
                formulas: "<Formula name=\"p\" type=\"number\">PageNumber</Formula>",
                extra: "<Summaries><Summary name=\"s\" fn=\"sum\" of=\"{@p}\" scope=\"report\"/></Summaries>",
                body: "<Field x=\"0\" y=\"0\" w=\"50\" h=\"12\" value=\"{#s}\"/>"));
            Assert.Contains(d, x => x.Code == "SR2103");
        }

        [Fact]
        public void RuntimeErrorIsSR2501WithFormulaNameLineAndRecord()
        {
            // T-FX-RT: formula name, the position inside the XML and the record number; nothing is thrown.
            string xml = Report(
                formulas: "<Formula name=\"ratio\" type=\"number\">100 /\n      ({t.n} - 3)</Formula>",
                body: "<Field x=\"0\" y=\"0\" w=\"80\" h=\"12\" value=\"{@ratio}\"/>");
            RenderResult result = Render(xml, Rows((1, "a"), (2, "b"), (3, "c")));
            Assert.Null(result.PageModel);
            Diagnostic d = Assert.Single(result.Diagnostics, x => x.Code == "SR2501");
            Assert.Equal("Formula {@ratio}: Division by zero. (record 3)", d.Message);
            string[] lines = xml.Split('\n');
            Assert.Equal("/", lines[d.Location.Line - 1].Substring(d.Location.Column - 1, 1));
        }

        [Fact]
        public void GroupNameShowsTheKey()
        {
            string xml = Report(
                groups: "<Group name=\"G\" on=\"{t.g}\"/>",
                sections: "    <GroupHeader group=\"G\" height=\"14\"><Field x=\"0\" y=\"0\" w=\"80\" h=\"12\" value=\"GroupName({t.g})\"/></GroupHeader>\n"
                    + "    <Details height=\"14\"><Field x=\"0\" y=\"0\" w=\"80\" h=\"12\" value=\"Sum({t.n}, {t.g}) &amp; ' of ' &amp; Count({t.n})\"/></Details>");
            RenderResult result = Render(xml, Rows((1, "a"), (2, "a"), (5, "b")));
            Assert.True(result.PageModel != null, string.Join("\n", result.Diagnostics));
            var texts = result.PageModel!.Pages.SelectMany(p => p.Items.OfType<TextItem>()).Select(t => t.Text).ToList();
            Assert.Equal(new[] { "a", "3,00 of 3,00", "3,00 of 3,00", "b", "5,00 of 3,00" }, texts);
        }

        // ------------------------------------------------------------------ helpers

        private static string Report(string formulas = "", string extra = "", string body = "", string groups = "", string sections = "") =>
            "<Report xmlns=\"urn:simplereports:v1\" name=\"t\">\n"
            + "  <Page size=\"A4\" margins=\"20\"/>\n"
            + "  <Data>\n    <Table name=\"t\" alias=\"t\">\n      <Field name=\"g\" type=\"string\"/>\n      <Field name=\"n\" type=\"number\"/>\n    </Table>\n  </Data>\n"
            + (formulas.Length > 0 ? "  <Formulas>" + formulas + "</Formulas>\n" : "")
            + (groups.Length > 0 ? "  <Groups>" + groups + "</Groups>\n" : "")
            + "  " + extra + "\n"
            + "  <Sections>\n"
            + (sections.Length > 0 ? sections : "    <Details height=\"14\">\n      " + body + "\n    </Details>")
            + "\n  </Sections>\n</Report>\n";

        private static RowSet Rows(params (double N, string G)[] rows) => new RowSet(
            new[] { new RowField(new FieldRef("t", "g"), FieldType.String), new RowField(new FieldRef("t", "n"), FieldType.Number) },
            rows.Select(r => new[] { Value.FromString(r.G), Value.FromNumber(r.N) }).ToList());

        private static string Write(string xml)
        {
            string dir = Path.Combine(Path.GetTempPath(), "sr-fx-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "t.report.xml");
            File.WriteAllText(path, xml);
            return path;
        }

        private static IReadOnlyList<Diagnostic> Validate(string xml)
        {
            string path = Write(xml);
            try
            {
                return new ReportProcessor(new ProcessorOptions(new[] { TestPaths.Fonts })).Validate(path, German).Diagnostics;
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(path)!, true);
            }
        }

        private static RenderResult Render(string xml, RowSet rows)
        {
            string path = Write(xml);
            try
            {
                var processor = new ReportProcessor(new ProcessorOptions(new[] { TestPaths.Fonts }));
                ReportDefinition definition = processor.Load(path);
                return processor.Render(definition, new RenderRequest(German, new DateTime(2026, 11, 23)), new InMemoryDataProvider(rows), CancellationToken.None);
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(path)!, true);
            }
        }

        /// <summary>Three records of t: n = 7, 8, 9; s = "abc"; nn null; d a date-time; c currency 2.50; and a few named formulas.</summary>
        private sealed class Harness : BindScope, IRunState
        {
            private static readonly (string Name, FieldType Type)[] Columns =
            {
                ("n", FieldType.Number), ("s", FieldType.String), ("nn", FieldType.Number), ("d", FieldType.DateTime), ("c", FieldType.Currency),
            };

            private static readonly Dictionary<string, (FieldType Type, string Text)> Named = new Dictionary<string, (FieldType, string)>(StringComparer.OrdinalIgnoreCase)
            {
                ["twice"] = (FieldType.Number, "{t.n} * 2"),
                ["page"] = (FieldType.Number, "PageNumber"),
                ["pages"] = (FieldType.String, "PageNofM"),
                ["nullish"] = (FieldType.Number, "{t.nn} + 1"),
                ["broken"] = (FieldType.Number, "1 / 0"),
            };

            private readonly List<Value[]> _rows = new List<Value[]>();
            private readonly CrystalSemantics _semantics;
            private readonly FormulaCompiler _compiler;
            private readonly Dictionary<string, CompiledFormula> _formulas = new Dictionary<string, CompiledFormula>(StringComparer.OrdinalIgnoreCase);
            private readonly List<(SummaryFunction Function, Evaluator Argument)> _summaries = new List<(SummaryFunction, Evaluator)>();

            public Harness(bool otherNullsToDefault = false)
            {
                foreach (double n in new[] { 7.0, 8.0, 9.0 })
                    _rows.Add(new[] { Value.FromNumber(n), Value.FromString("abc"), Value.Null, Value.FromDateTime(new DateTime(2026, 3, 1, 13, 5, 9)), Value.FromCurrency(2.5m) });
                _semantics = new CrystalSemantics(German, true, otherNullsToDefault);
                _compiler = new FormulaCompiler(this, _semantics);
            }

            public CompiledFormula Compile(string formula)
            {
                var errors = new List<Diagnostic>();
                CompiledFormula f = Compile(formula, errors);
                Assert.True(errors.Count == 0, string.Join("\n", errors));
                return f;
            }

            private CompiledFormula Compile(string formula, List<Diagnostic> errors) =>
                _compiler.CompileTopLevel(Parser.Parse(formula), new SourceLocation("test", 1, 1), errors);

            public List<Diagnostic> Errors(string formula)
            {
                var errors = new List<Diagnostic>();
                Compile(formula, errors);
                return errors;
            }

            public Value Evaluate(string formula, bool throwOnBindingErrors = true, int row = 0)
            {
                var errors = new List<Diagnostic>();
                CompiledFormula f = Compile(formula, errors);
                if (errors.Count > 0)
                {
                    if (throwOnBindingErrors) Assert.Fail(string.Join("\n", errors));
                    return Value.Null;
                }
                return f.Evaluate(Context(row));
            }

            public string Text(string formula) => _semantics.Text(Evaluate(formula));

            public string[] Rows(string formula)
            {
                CompiledFormula f = Compile(formula);
                return Enumerable.Range(0, _rows.Count).Select(i => _semantics.Text(f.Evaluate(Context(i)))).ToArray();
            }

            private EvalContext Context(int row) => new EvalContext
            {
                Row = _rows[row],
                RowIndex = row,
                Rows = _rows,
                RecordNumber = row + 1,
                Now = new DateTime(2026, 11, 23, 10, 30, 0),
                PageNumber = 1,
                TotalPageCount = 2,
                State = this,
            };

            public override bool TryGetColumn(FieldRef field, out int index, out FieldType type)
            {
                index = Array.FindIndex(Columns, c => field.Alias == "t" && c.Name == field.Field);
                type = index >= 0 ? Columns[index].Type : FieldType.String;
                return index >= 0;
            }

            public override bool TryGetParameter(string name, out Value value, out FieldType type)
            {
                value = Value.FromNumber(1);
                type = FieldType.Number;
                return name == "p";
            }

            public override CompiledFormula? Formula(string name, SourceLocation location, List<Diagnostic> errors)
            {
                if (_formulas.TryGetValue(name, out CompiledFormula? f)) return f;
                if (!Named.TryGetValue(name, out var def)) return null;
                f = _compiler.CompileNamed(name, def.Type, Parser.Parse(def.Text), new SourceLocation(name, 1, 1), errors);
                _formulas[name] = f;
                return f;
            }

            public override string? SuggestFormula(string name) => Named.Keys.Where(k => FormulaCompiler.Distance(k, name.ToLowerInvariant()) <= 2).Select(k => "{@" + k + "}").FirstOrDefault();

            public override bool TryGetRunningTotal(string name, out int id, out FieldType type)
            {
                id = -1;
                type = FieldType.Number;
                return false;
            }

            public override int Summary(SummaryFunction function, Evaluator argument, string key, string? group, SourceLocation location, List<Diagnostic> errors)
            {
                _summaries.Add((function, argument));
                return _summaries.Count - 1;
            }

            public override CompiledFormula? DeclaredSummary(string name, SourceLocation location, List<Diagnostic> errors) => null;

            public override string? Suggest(FieldRef field) => null;

            public Value Summary(int id, int row) => Value.Null;

            public Value RunningTotal(int id, int row) => Value.Null;
        }
    }
}
