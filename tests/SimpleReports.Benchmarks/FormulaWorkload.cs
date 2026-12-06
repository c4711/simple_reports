using System;
using System.Collections.Generic;
using System.Globalization;
using SimpleReports.Data;
using SimpleReports.Diagnostics;
using SimpleReports.Expressions;

namespace SimpleReports.Benchmarks
{
    /// <summary>
    /// T-PERF-03: 100,000 rows x 30 host-shaped formulas (from K13) compiled and evaluated
    /// through the production SimpleReports.Core FormulaCompiler and EvalContext.
    /// </summary>
    internal static class FormulaWorkload
    {
        public static readonly string[] Formulas30 =
        {
            "{T.n1} * {T.n2}",
            "{T.n1} + {T.n2} - {T.n3}",
            "Round({T.n1} * 1.19, 2)",
            "if {T.n1} > 100 then \"groß\" else \"klein\"",
            "ToText({T.n1}, 2)",
            "Trim({T.s1})",
            "Len(Trim({T.s1})) > 0",
            "{T.s1} & \" \" & {T.s2}",
            "if IsNull({T.s3}) then \"\" else Trim({T.s3})",
            "Left({T.s1}, 3)",
            "Mid({T.s2}, 2, 4)",
            "Abs({T.n3})",
            "CStr({T.i1})",
            "{T.i1} mod 7",
            "if {T.n1} > 0 and {T.n2} > 0 then {T.n1} / {T.n2} else 0",
            "ToText({T.d1})",
            "Year({T.d1}) * 100 + Month({T.d1})",
            "{T.d1} >= Date(2026, 1, 1)",
            "{T.s1} = \"ABC\"",
            "{T.s2} startswith \"M\"",
            "{T.i1} in [1, 2, 3, 5, 8, 13]",
            "{T.n2} in 10 to 500",
            "Remainder({T.i1}, 10) = 0",
            "if {T.s1} = \"A\" then 1 else if {T.s1} = \"B\" then 2 else if {T.s1} = \"C\" then 3 else 4",
            "ToText({T.n1} * {T.n2} / 100, 2) & \" EUR\"",
            "Right(Trim({T.s2}), 2)",
            "select {T.i1} case 1: \"eins\" case 2: \"zwei\" case 3 to 5: \"einige\" default: \"viele\"",
            "if not IsNull({T.n4}) and {T.n4} <> 0 then Round({T.n1} / {T.n4}, 4) else 0",
            "if {T.n1} > 1000 and {T.s1} <> \"X\" then ToText({T.n1}, 0) & \" / \" & Trim({T.s2}) else if {T.n1} > 100 then ToText(Round({T.n1}, 1), 1) & \" / \" & Left({T.s3}, 5) else if IsNull({T.s3}) then \"-\" else Trim({T.s3}) & \" (\" & CStr({T.i1}) & \")\"",
            "if {T.i1} = 1 then \"Januar\" else if {T.i1} = 2 then \"Februar\" else if {T.i1} = 3 then \"März\" else if {T.i1} = 4 then \"April\" else if {T.i1} = 5 then \"Mai\" else if {T.i1} = 6 then \"Juni\" else if {T.i1} = 7 then \"Juli\" else if {T.i1} = 8 then \"August\" else if {T.i1} = 9 then \"September\" else if {T.i1} = 10 then \"Oktober\" else if {T.i1} = 11 then \"November\" else if {T.i1} = 12 then \"Dezember\" else if {T.i1} = 13 then \"Q1\" else if {T.i1} = 14 then \"Q2\" else if {T.i1} = 15 then \"Q3\" else if {T.i1} = 16 then \"Q4\" else if {T.i1} = 17 then \"H1\" else if {T.i1} = 18 then \"H2\" else if {T.i1} = 19 then \"Jahr\" else \"?\""
        };

        public static CompiledFormula[] CompileAll(CultureInfo culture)
        {
            var scope = new StaticScope();
            var semantics = new CrystalSemantics(culture, caseInsensitiveStrings: true, convertOtherNullsToDefault: false);
            var compiler = new FormulaCompiler(scope, semantics);
            var diagnostics = new DiagnosticBag();
            var compiled = new CompiledFormula[Formulas30.Length];

            for (int i = 0; i < Formulas30.Length; i++)
            {
                Node? node = FormulaCompiler.TryParse(Formulas30[i], SourceLocation.None, diagnostics);
                if (node == null)
                    throw new InvalidOperationException("Parse failed for formula #" + i + ": " + string.Join("; ", diagnostics.Items));
                CompiledFormula? f = compiler.Compile(node, SourceLocation.None, diagnostics);
                if (f == null || diagnostics.HasErrors)
                    throw new InvalidOperationException("Compile failed for formula #" + i + ": " + string.Join("; ", diagnostics.Items));
                compiled[i] = f;
            }
            return compiled;
        }

        public static Value[][] CreateRows(int count)
        {
            var rows = new Value[count][];
            string[] s1Pool = { "ABC  ", "A", "B", "C", "X", "Muster  ", "Straße ", "Übung" };
            string[] s2Pool = { "München  ", "Berlin", "Köln ", "Hamburg", "Frankfurt" };
            string[] s3Pool = { "Hinweis 1 ", "Bemerkung ", "Prüfung", "Text A", "Text B" };
            DateTime baseDate = new DateTime(2025, 6, 1);

            for (int r = 0; r < count; r++)
            {
                bool nullN4 = (r % 20) == 0; // 5% nulls
                bool nullS3 = (r % 20) == 7; // 5% nulls
                rows[r] = new[]
                {
                    Value.FromNumber(((r % 1500) + 1) * 1.25),            // 0: n1
                    Value.FromNumber(((r % 600) + 1) * 0.85),             // 1: n2
                    Value.FromNumber(((r % 200) - 100) * 1.5),            // 2: n3
                    nullN4 ? Value.Null : Value.FromNumber((r % 50) + 1), // 3: n4
                    Value.FromNumber((r % 20) + 1),                       // 4: i1
                    Value.FromString(s1Pool[r % s1Pool.Length]),          // 5: s1
                    Value.FromString(s2Pool[r % s2Pool.Length]),          // 6: s2
                    nullS3 ? Value.Null : Value.FromString(s3Pool[r % s3Pool.Length]), // 7: s3
                    Value.FromDate(baseDate.AddDays(r % 400))             // 8: d1
                };
            }
            return rows;
        }

        public static int EvaluateAll(CompiledFormula[] formulas, Value[][] rows)
        {
            var ctx = new EvalContext
            {
                Rows = rows,
                Now = SyntheticReports.FixedNow
            };
            int nonNullCount = 0;
            for (int r = 0; r < rows.Length; r++)
            {
                ctx.Row = rows[r];
                ctx.RowIndex = r;
                ctx.RecordNumber = r + 1;
                for (int f = 0; f < formulas.Length; f++)
                {
                    ctx.NullRead = false;
                    Value v = formulas[f].Evaluate(ctx);
                    if (!v.IsNull) nonNullCount++;
                }
            }
            return nonNullCount;
        }

        private sealed class StaticScope : BindScope
        {
            private static readonly Dictionary<string, (int Index, FieldType Type)> Columns =
                new Dictionary<string, (int, FieldType)>(StringComparer.OrdinalIgnoreCase)
                {
                    ["T.n1"] = (0, FieldType.Number),
                    ["T.n2"] = (1, FieldType.Number),
                    ["T.n3"] = (2, FieldType.Number),
                    ["T.n4"] = (3, FieldType.Number),
                    ["T.i1"] = (4, FieldType.Number),
                    ["T.s1"] = (5, FieldType.String),
                    ["T.s2"] = (6, FieldType.String),
                    ["T.s3"] = (7, FieldType.String),
                    ["T.d1"] = (8, FieldType.Date),
                };

            public override bool TryGetColumn(FieldRef field, out int index, out FieldType type)
            {
                if (Columns.TryGetValue(field.Name, out var info))
                {
                    index = info.Index;
                    type = info.Type;
                    return true;
                }
                index = -1;
                type = FieldType.String;
                return false;
            }

            public override bool TryGetParameter(string name, out Value value, out FieldType type) { value = Value.Null; type = FieldType.String; return false; }
            public override CompiledFormula? Formula(string name, SourceLocation location, List<Diagnostic> errors) => null;
            public override bool TryGetRunningTotal(string name, out int id, out FieldType type) { id = -1; type = FieldType.Number; return false; }
            public override int Summary(SummaryFunction function, Evaluator argument, string key, string? group, SourceLocation location, List<Diagnostic> errors) => 0;
            public override CompiledFormula? DeclaredSummary(string name, SourceLocation location, List<Diagnostic> errors) => null;
            public override string? Suggest(FieldRef field) => null;
        }
    }
}
