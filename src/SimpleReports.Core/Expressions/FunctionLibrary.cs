using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SimpleReports.Data;

namespace SimpleReports.Expressions
{
    /// <summary>A set of formula types an argument accepts.</summary>
    [Flags]
    internal enum TypeSet
    {
        None = 0,
        Number = 1,
        Currency = 2,
        String = 4,
        Boolean = 8,
        Date = 16,
        DateTime = 32,
        Time = 64,
        Numeric = Number | Currency,
        DateLike = Date | DateTime,
        Any = Number | Currency | String | Boolean | Date | DateTime | Time,
    }

    /// <summary>The arguments of one call site, for building its evaluator.</summary>
    internal sealed class Call
    {
        public Call(string name, Evaluator[] args, FieldType?[] types, CrystalSemantics semantics, int position)
        {
            Name = name;
            Args = args;
            Types = types;
            Semantics = semantics;
            Position = position;
        }

        public string Name { get; }
        public Evaluator[] Args { get; }
        public FieldType?[] Types { get; }
        public CrystalSemantics Semantics { get; }

        /// <summary>Offset of the call in the formula, for runtime errors.</summary>
        public int Position { get; }

        public FormulaRuntimeException Error(string message) => new FormulaRuntimeException(message, Position);
    }

    /// <summary>One signature of a library function.</summary>
    internal sealed class Overload
    {
        public Overload(string[] names, TypeSet[] parameters, int required, Func<FieldType?[], FieldType> returns, Func<Call, Evaluator> build)
        {
            Names = names;
            Parameters = parameters;
            Required = required;
            Returns = returns;
            Build = build;
        }

        public string[] Names { get; }
        public TypeSet[] Parameters { get; }
        public int Required { get; }
        public Func<FieldType?[], FieldType> Returns { get; }
        public Func<Call, Evaluator> Build { get; }

        public bool Accepts(FieldType?[] types)
        {
            if (types.Length < Required || types.Length > Parameters.Length) return false;
            for (int i = 0; i < types.Length; i++)
                if (types[i] is FieldType t && (Parameters[i] & FunctionLibrary.Bit(t)) == 0) return false;
            return true;
        }

        public string Signature(string name, FieldType? fixedReturn)
        {
            var parts = new List<string>();
            for (int i = 0; i < Parameters.Length; i++)
                parts.Add(Names[i] + ": " + FunctionLibrary.Describe(Parameters[i]));
            string args = string.Join(", ", parts.Take(Required));
            if (Parameters.Length > Required)
                args += string.Concat(parts.Skip(Required).Select((p, i) => "[" + (Required > 0 || i > 0 ? ", " : "") + p)) + new string(']', Parameters.Length - Required);
            return name + "(" + args + ") → " + (fixedReturn != null ? FunctionLibrary.Name(fixedReturn.Value) : "same type as " + Names[0]);
        }
    }

    /// <summary>A library function: one table entry (architecture §5.2). Special forms have no overloads; the compiler builds them.</summary>
    internal sealed class FunctionDef
    {
        public FunctionDef(string name, string[] aliases, string category, string description, string example, Overload[] overloads, string[]? signatures = null)
        {
            Name = name;
            Aliases = aliases;
            Category = category;
            Description = description;
            Example = example;
            Overloads = overloads;
            SpecialSignatures = signatures ?? Array.Empty<string>();
        }

        public string Name { get; }
        public string[] Aliases { get; }
        public string Category { get; }
        public string Description { get; }
        public string Example { get; }
        public Overload[] Overloads { get; }
        public string[] SpecialSignatures { get; }

        public bool IsSpecialForm => Overloads.Length == 0;
    }

    /// <summary>
    /// The function library (spec §4): every function of the corpus list plus the keywords K15 added. Adding a function
    /// means one entry here plus conformance cases (test plan §4.2). <c>sr functions</c> prints this table.
    /// </summary>
    internal static class FunctionLibrary
    {
        private static readonly FunctionDef[] Table = Build();

        private static readonly IReadOnlyDictionary<string, FunctionDef> ByName = Index(Table);

        public static IReadOnlyList<FunctionDef> All => Table;

        public static bool TryGet(string name, out FunctionDef function) => ByName.TryGetValue(name, out function!);

        /// <summary>Special-field keywords (spec §4, K15) with their descriptions.</summary>
        public static readonly IReadOnlyList<(string Name, SpecialField Field, string Type, string Description)> SpecialFields = new[]
        {
            ("PageNumber", SpecialField.PageNumber, "number", "The page number; reset by resetPageNumberAfter."),
            ("TotalPageCount", SpecialField.TotalPageCount, "number", "The number of pages (filled in after layout)."),
            ("PageNofM", SpecialField.PageNofM, "string", "\"Seite N von M\" in German, \"Page N of M\" otherwise."),
            ("RecordNumber", SpecialField.RecordNumber, "number", "The record's position in print order, from 1; also 1 in a report without records."),
            ("OnFirstRecord", SpecialField.OnFirstRecord, "boolean", "True on the first record, and in a report without records."),
            ("OnLastRecord", SpecialField.OnLastRecord, "boolean", "True on the last record, and in a report without records."),
            ("PrintDate", SpecialField.PrintDate, "date", "The date of the render (RenderRequest.Now)."),
            ("PrintTime", SpecialField.PrintTime, "time", "The time of the render (RenderRequest.Now)."),
            ("CurrentDate", SpecialField.CurrentDate, "date", "The date of the render (RenderRequest.Now)."),
            ("Today", SpecialField.CurrentDate, "date", "Crystal's synonym for CurrentDate."),
        };

        public static bool TrySpecialField(string name, out SpecialField field)
        {
            foreach (var s in SpecialFields)
                if (string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    field = s.Field;
                    return true;
                }
            field = default;
            return false;
        }

        /// <summary>The function or keyword a misspelt name probably meant, or null.</summary>
        public static string? Suggest(string name)
        {
            string wanted = name.ToLowerInvariant();
            string? best = null;
            int bestDistance = int.MaxValue;
            foreach (string candidate in Table.SelectMany(f => new[] { f.Name }.Concat(f.Aliases)).Concat(SpecialFields.Select(s => s.Name)))
            {
                int d = FormulaCompiler.Distance(wanted, candidate.ToLowerInvariant());
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = candidate;
                }
            }
            return best != null && bestDistance <= Math.Max(1, Math.Min(3, name.Length / 3)) ? best : null;
        }

        private static IReadOnlyDictionary<string, FunctionDef> Index(FunctionDef[] table)
        {
            var map = new Dictionary<string, FunctionDef>(StringComparer.OrdinalIgnoreCase);
            foreach (FunctionDef f in table)
            {
                map.Add(f.Name, f);
                foreach (string alias in f.Aliases) map.Add(alias, f);
            }
            return map;
        }

        // ------------------------------------------------------------------ types

        public static TypeSet Bit(FieldType type)
        {
            switch (type)
            {
                case FieldType.Number: return TypeSet.Number;
                case FieldType.Currency: return TypeSet.Currency;
                case FieldType.String: return TypeSet.String;
                case FieldType.Boolean: return TypeSet.Boolean;
                case FieldType.Date: return TypeSet.Date;
                case FieldType.DateTime: return TypeSet.DateTime;
                default: return TypeSet.Time;
            }
        }

        public static string Name(FieldType type) => type == FieldType.DateTime ? "datetime" : type.ToString().ToLowerInvariant();

        public static string Describe(TypeSet set)
        {
            if (set == TypeSet.Any) return "any";
            var names = new List<string>();
            foreach (FieldType t in (FieldType[])Enum.GetValues(typeof(FieldType)))
                if ((set & Bit(t)) != 0) names.Add(Name(t));
            return string.Join("|", names);
        }

        private static Func<FieldType?[], FieldType> Fixed(FieldType type) => _ => type;

        private static FieldType SameAsFirst(FieldType?[] types) => types[0] ?? FieldType.Number;

        // ------------------------------------------------------------------ helpers for implementations

        /// <summary>A function of one value: null in, null out.</summary>
        private static Evaluator Map(Call k, Func<Value, Value> f)
        {
            Evaluator a = k.Args[0];
            return c =>
            {
                Value v = a(c);
                return v.IsNull ? v : f(v);
            };
        }

        /// <summary>A function of all its values: any null argument gives null.</summary>
        private static Evaluator MapAll(Call k, Func<Value[], Value> f)
        {
            Evaluator[] args = k.Args;
            if (args.Length == 1) return Map(k, v => f(new[] { v }));
            return c =>
            {
                var values = new Value[args.Length];
                for (int i = 0; i < args.Length; i++)
                {
                    values[i] = args[i](c);
                    if (values[i].IsNull) return Value.Null;
                }
                return f(values);
            };
        }

        /// <summary>A whole number argument in [min, max]; otherwise Crystal's runtime error.</summary>
        public static int Whole(Call k, Value v, string message, int min = int.MinValue, int max = int.MaxValue)
        {
            double d = v.AsNumber;
            if (d != Math.Floor(d) || d < min || d > max) throw k.Error(message);
            return (int)d;
        }

        private const string BadLength = "The string length is less than 0 or not an integer.";
        private const string BadStart = "The start position is less than 1 or not an integer.";
        private const string BadCopies = "The number of copies of the string is too large or not an integer.";
        private const string NotNumeric = "The string is non-numeric.";
        private const string BadDate = "The string is not a valid date.";

        /// <summary>Longest string ReplicateString and Space build (T-SEC-02).</summary>
        private const int MaxStringLength = 1000000;

        // AD30: explicit whitespace set; WP3 probe: Trim also removes tabs.
        private static readonly char[] Blanks = { ' ', '\t', '\r', '\n', '\v', '\f' };

        private static Value Text(string s) => Value.FromString(s);

        private static Value Number(double d) => Value.FromNumber(d);

        // ------------------------------------------------------------------ the table

        private static FunctionDef[] Build()
        {
            var list = new List<FunctionDef>();
            void Add(string name, string[] aliases, string category, string description, string example, params Overload[] overloads) =>
                list.Add(new FunctionDef(name, aliases, category, description, example, overloads));
            void Special(string name, string[] aliases, string category, string description, string example, params string[] signatures) =>
                list.Add(new FunctionDef(name, aliases, category, description, example, Array.Empty<Overload>(), signatures));
            Overload O(string[] names, TypeSet[] parameters, int required, Func<FieldType?[], FieldType> returns, Func<Call, Evaluator> build) =>
                new Overload(names, parameters, required, returns, build);

            // -------------------------------------------------------------- text conversion
            Add("ToText", new[] { "CStr" }, "Conversion",
                "Converts a value to text. Numbers: default 2 decimals, the culture's separators, rounded half away from zero; "
                + "or a Crystal number picture of 0 # , . (the value is first rounded to the decimals argument, default 2, then the picture "
                + "truncates). Dates: the culture's short date, or a picture of d dd ddd dddd, M MM MMM MMMM, yy yyyy (and h H m s t for date-times), text in quotes literal; ddd/dddd and MMM/MMMM are day and month names in the report culture. Booleans: Wahr/Falsch in German, True/False otherwise.",
                "ToText(1234.5) = \"1.234,50\"; ToText(1234.5, 0) = \"1.235\"; ToText(1234.5, \"0\") = \"1234\"; a whole number without decimals and separators, e.g. an invoice number: ToText(1001, 0, \"\") = \"1001\"; ToText(Date(2026, 3, 1), \"dd.MM.yyyy\") = \"01.03.2026\"; in en-US ToText(Date(2026, 3, 1), \"MMM d, yyyy\") = \"Mar 1, 2026\"",
                O(new[] { "x", "decimals", "thousands", "decimalPoint" }, new[] { TypeSet.Numeric, TypeSet.Number, TypeSet.String, TypeSet.String }, 1, Fixed(FieldType.String), NumberText),
                O(new[] { "x", "picture", "decimals" }, new[] { TypeSet.Numeric, TypeSet.String, TypeSet.Number }, 2, Fixed(FieldType.String), PictureText),
                O(new[] { "x", "picture" }, new[] { TypeSet.DateLike | TypeSet.Time, TypeSet.String }, 1, Fixed(FieldType.String), DateText),
                O(new[] { "x" }, new[] { TypeSet.Boolean | TypeSet.String }, 1, Fixed(FieldType.String), k =>
                {
                    Evaluator a = k.Args[0];
                    CrystalSemantics sem = k.Semantics;
                    return c => Text(sem.Text(a(c)));
                }));

            // -------------------------------------------------------------- numbers
            Add("Round", Array.Empty<string>(), "Math",
                "Rounds half away from zero to the given decimals (default 0; at most 10; negative rounds to tens, hundreds, …). Numbers are taken with 15 significant digits first.",
                "Round(2.5) = 3; Round(-2.5) = -3; Round(1.005, 2) = 1.01; Round(1250, -2) = 1300",
                O(new[] { "x", "decimals" }, new[] { TypeSet.Numeric, TypeSet.Number }, 1, SameAsFirst, k => RoundOrTruncate(k, truncate: false)));
            Add("Truncate", Array.Empty<string>(), "Math",
                "Cuts off decimals toward zero (default 0 decimals; at most 10; negative cuts tens, hundreds, …).",
                "Truncate(-2.7) = -2; Truncate(1.239, 2) = 1.23; Truncate(1299, -2) = 1200",
                O(new[] { "x", "decimals" }, new[] { TypeSet.Numeric, TypeSet.Number }, 1, SameAsFirst, k => RoundOrTruncate(k, truncate: true)));
            Add("Abs", Array.Empty<string>(), "Math", "The absolute value.", "Abs(-3.25) = 3.25",
                O(new[] { "x" }, new[] { TypeSet.Numeric }, 1, SameAsFirst, k => Map(k, v =>
                    v.Kind == ValueKind.Currency ? Value.FromCurrency(Math.Abs(v.AsCurrency)) : Number(Math.Abs(v.AsNumber)))));
            Add("Remainder", Array.Empty<string>(), "Math",
                "The remainder of a division; it has the sign of the dividend, like the mod operator. Division by zero is an error.",
                "Remainder(7, 3) = 1; Remainder(-7, 3) = -1; Remainder(7.5, 2) = 1.5",
                O(new[] { "dividend", "divisor" }, new[] { TypeSet.Numeric, TypeSet.Numeric }, 2, Fixed(FieldType.Number), k => MapAll(k, v =>
                {
                    double divisor = v[1].AsNumber;
                    if (divisor == 0) throw k.Error("Division by zero.");
                    return Number(v[0].AsNumber % divisor);
                })));

            // -------------------------------------------------------------- strings
            Add("Len", new[] { "Length" }, "String", "The number of characters (UTF-16 units; a combining accent counts 1).", "Len(\"Hallo\") = 5",
                O(new[] { "s" }, new[] { TypeSet.String }, 1, Fixed(FieldType.Number), k => Map(k, v => Number(v.AsString.Length))));
            Add("Left", Array.Empty<string>(), "String", "The first n characters; the whole string if it is shorter. n must be a whole number ≥ 0.",
                "Left(\"Hallo\", 2) = \"Ha\"",
                O(new[] { "s", "n" }, new[] { TypeSet.String, TypeSet.Number }, 2, Fixed(FieldType.String), k => MapAll(k, v =>
                {
                    string s = v[0].AsString;
                    int n = Whole(k, v[1], BadLength, 0);
                    return Text(n >= s.Length ? s : s.Substring(0, n));
                })));
            Add("Right", Array.Empty<string>(), "String", "The last n characters; the whole string if it is shorter. n must be a whole number ≥ 0.",
                "Right(\"Hallo\", 2) = \"lo\"",
                O(new[] { "s", "n" }, new[] { TypeSet.String, TypeSet.Number }, 2, Fixed(FieldType.String), k => MapAll(k, v =>
                {
                    string s = v[0].AsString;
                    int n = Whole(k, v[1], BadLength, 0);
                    return Text(n >= s.Length ? s : s.Substring(s.Length - n));
                })));
            Add("Mid", Array.Empty<string>(), "String",
                "The characters from position start (1 = first), n of them or up to the end. A start beyond the end gives \"\"; a start below 1 is an error.",
                "Mid(\"Hallo Welt\", 2, 3) = \"all\"; Mid(\"Hallo\", 2) = \"allo\"",
                O(new[] { "s", "start", "n" }, new[] { TypeSet.String, TypeSet.Number, TypeSet.Number }, 2, Fixed(FieldType.String), k => MapAll(k, v =>
                {
                    string s = v[0].AsString;
                    int start = Whole(k, v[1], BadStart, 1) - 1;
                    int n = v.Length > 2 ? Whole(k, v[2], BadLength, 0) : int.MaxValue;
                    if (start >= s.Length) return Text("");
                    return Text(s.Substring(start, Math.Min(n, s.Length - start)));
                })));
            Add("Trim", Array.Empty<string>(), "String", "Removes blanks and tabs at both ends.", "Trim(\"  a b  \") = \"a b\"",
                O(new[] { "s" }, new[] { TypeSet.String }, 1, Fixed(FieldType.String), k => Map(k, v => Text(v.AsString.Trim(Blanks)))));
            Add("TrimLeft", Array.Empty<string>(), "String", "Removes blanks and tabs at the start.", "TrimLeft(\"  pad  \") = \"pad  \"",
                O(new[] { "s" }, new[] { TypeSet.String }, 1, Fixed(FieldType.String), k => Map(k, v => Text(v.AsString.TrimStart(Blanks)))));
            Add("TrimRight", Array.Empty<string>(), "String", "Removes blanks and tabs at the end.", "TrimRight(\"  pad  \") = \"  pad\"",
                O(new[] { "s" }, new[] { TypeSet.String }, 1, Fixed(FieldType.String), k => Map(k, v => Text(v.AsString.TrimEnd(Blanks)))));
            Add("UpperCase", new[] { "UCase" }, "String", "The string in upper case (culture rules; ß stays ß).", "UpperCase(\"abc\") = \"ABC\"",
                O(new[] { "s" }, new[] { TypeSet.String }, 1, Fixed(FieldType.String), k =>
                {
                    CultureInfo culture = k.Semantics.Culture;
                    return Map(k, v => Text(v.AsString.ToUpper(culture)));
                }));
            Add("LowerCase", new[] { "LCase" }, "String", "The string in lower case (culture rules).", "LowerCase(\"ÄB\") = \"äb\"",
                O(new[] { "s" }, new[] { TypeSet.String }, 1, Fixed(FieldType.String), k =>
                {
                    CultureInfo culture = k.Semantics.Culture;
                    return Map(k, v => Text(v.AsString.ToLower(culture)));
                }));
            Add("ReplicateString", Array.Empty<string>(), "String", "The string repeated n times (n a whole number ≥ 0).", "ReplicateString(\"ab\", 3) = \"ababab\"",
                O(new[] { "s", "n" }, new[] { TypeSet.String, TypeSet.Number }, 2, Fixed(FieldType.String), k => MapAll(k, v =>
                {
                    string s = v[0].AsString;
                    int n = Whole(k, v[1], BadCopies, 0);
                    if ((long)n * s.Length > MaxStringLength) throw k.Error(BadCopies);
                    return Text(string.Concat(Enumerable.Repeat(s, n)));
                })));
            Add("Space", Array.Empty<string>(), "String", "n blanks (n a whole number ≥ 0).", "\"[\" + Space(3) + \"]\" = \"[   ]\"",
                O(new[] { "n" }, new[] { TypeSet.Number }, 1, Fixed(FieldType.String), k => Map(k, v =>
                {
                    int n = Whole(k, v, BadCopies, 0, MaxStringLength);
                    return Text(new string(' ', n));
                })));

            // -------------------------------------------------------------- conversions
            Add("ToNumber", new[] { "CDbl" }, "Conversion",
                "Converts to a number. Text is read in the report culture (de-DE: \"1,5\" = 1.5 and \"1.5\" = 15); text that is not a number is an error. True is 1, False 0.",
                "ToNumber(\"1.234,5\") = 1234.5; CDbl(\"1,5\") = 1.5",
                O(new[] { "x" }, new[] { TypeSet.String | TypeSet.Numeric | TypeSet.Boolean }, 1, Fixed(FieldType.Number), k =>
                {
                    CultureInfo culture = k.Semantics.Culture;
                    return Map(k, v =>
                    {
                        if (v.Kind == ValueKind.Boolean) return Number(v.AsBoolean ? 1 : 0);
                        if (v.IsNumeric) return Number(v.AsNumber);
                        if (!double.TryParse(v.AsString.Trim(Blanks), NumberStyles.Number, culture, out double d)) throw k.Error(NotNumeric);
                        return Number(d);
                    });
                }));
            Add("CCur", Array.Empty<string>(), "Conversion", "Converts to currency (decimal). Text is read in the report culture. A currency shows with the culture's currency symbol.", "CCur(1234.5) shows as \"1.234,50 €\" in de-DE and \"$1,234.50\" in en-US",
                O(new[] { "x" }, new[] { TypeSet.String | TypeSet.Numeric }, 1, Fixed(FieldType.Currency), k =>
                {
                    CultureInfo culture = k.Semantics.Culture;
                    return Map(k, v =>
                    {
                        if (v.IsNumeric) return Value.FromCurrency(v.Kind == ValueKind.Currency ? v.AsCurrency : Formatting.CrystalText.ToDecimal(v.AsNumber));
                        if (!decimal.TryParse(v.AsString.Trim(Blanks), NumberStyles.Number, culture, out decimal d)) throw k.Error(NotNumeric);
                        return Value.FromCurrency(d);
                    });
                }));
            Add("Val", Array.Empty<string>(), "Conversion",
                "Reads the number at the start of a text, always with '.' as decimal point, skipping blanks; stops at the first other character; \"\" is 0.",
                "Val(\"12abc\") = 12; Val(\"1,5\") = 1; Val(\"1.5\") = 1.5",
                O(new[] { "s" }, new[] { TypeSet.String }, 1, Fixed(FieldType.Number), k => Map(k, v => Number(Val(v.AsString)))));
            Add("IsDate", Array.Empty<string>(), "Conversion",
                "True if the text is a valid date in the report culture or in the invariant culture (31.01.2026, 31.01.26, 2026-01-31, 1/31/2026, Jan 31, 2026).",
                "IsDate(\"31.01.2026\") = True; IsDate(\"29.02.2025\") = False",
                O(new[] { "s" }, new[] { TypeSet.String }, 1, Fixed(FieldType.Boolean), k =>
                {
                    CultureInfo culture = k.Semantics.Culture;
                    return Map(k, v => Value.FromBoolean(TryParseDate(v.AsString, culture, out _)));
                }));

            // -------------------------------------------------------------- dates
            Add("Date", Array.Empty<string>(), "Date",
                "A date from year, month and day (an invalid date is an error), the date part of a date-time, or a date text (as IsDate reads it).",
                "Date(2026, 1, 31); Date({ord.Created}); Date(\"31.01.2026\")",
                O(new[] { "year", "month", "day" }, new[] { TypeSet.Number, TypeSet.Number, TypeSet.Number }, 3, Fixed(FieldType.Date), k => MapAll(k, v => Value.FromDate(MakeDate(k, v[0], v[1], v[2])))),
                O(new[] { "x" }, new[] { TypeSet.DateLike | TypeSet.String }, 1, Fixed(FieldType.Date), k =>
                {
                    CultureInfo culture = k.Semantics.Culture;
                    return Map(k, v => Value.FromDate(v.Kind == ValueKind.String ? ParseDate(k, v.AsString, culture) : v.AsDateTime));
                }));
            Add("DateTime", Array.Empty<string>(), "Date",
                "A date-time from year, month, day and optionally hour, minute, second; or from a date (midnight) or a date text.",
                "DateTime(2026, 3, 1, 13, 5, 9)",
                O(new[] { "year", "month", "day", "hour", "minute", "second" }, new[] { TypeSet.Number, TypeSet.Number, TypeSet.Number, TypeSet.Number, TypeSet.Number, TypeSet.Number }, 3,
                    Fixed(FieldType.DateTime), k => MapAll(k, v =>
                    {
                        DateTime date = MakeDate(k, v[0], v[1], v[2]);
                        int hour = v.Length > 3 ? Whole(k, v[3], "An hour must be between 0 and 23.", 0, 23) : 0;
                        int minute = v.Length > 4 ? Whole(k, v[4], "A minute must be between 0 and 59.", 0, 59) : 0;
                        int second = v.Length > 5 ? Whole(k, v[5], "A second must be between 0 and 59.", 0, 59) : 0;
                        return Value.FromDateTime(date.AddHours(hour).AddMinutes(minute).AddSeconds(second));
                    })),
                O(new[] { "x" }, new[] { TypeSet.DateLike | TypeSet.String }, 1, Fixed(FieldType.DateTime), k =>
                {
                    CultureInfo culture = k.Semantics.Culture;
                    return Map(k, v => Value.FromDateTime(v.Kind == ValueKind.String ? ParseDate(k, v.AsString, culture) : v.AsDateTime));
                }));
            Add("Year", Array.Empty<string>(), "Date", "The year of a date.", "Year(Date(2026, 1, 31)) = 2026",
                O(new[] { "d" }, new[] { TypeSet.DateLike }, 1, Fixed(FieldType.Number), k => Map(k, v => Number(v.AsDateTime.Year))));
            Add("Month", Array.Empty<string>(), "Date", "The month of a date, 1–12.", "Month(Date(2026, 1, 31)) = 1",
                O(new[] { "d" }, new[] { TypeSet.DateLike }, 1, Fixed(FieldType.Number), k => Map(k, v => Number(v.AsDateTime.Month))));
            Add("Day", Array.Empty<string>(), "Date", "The day of a date, 1–31.", "Day(Date(2026, 1, 31)) = 31",
                O(new[] { "d" }, new[] { TypeSet.DateLike }, 1, Fixed(FieldType.Number), k => Map(k, v => Number(v.AsDateTime.Day))));

            // -------------------------------------------------------------- special forms (built by the compiler)
            Special("IsNull", Array.Empty<string>(), "Null",
                "True if a database field or formula field is null. Only a field is allowed, not an expression, a summary or a running total {#name}: to test a summary, put it in a formula, e.g. ItemCount = Count({pos.ItemNo}), and test IsNull({@ItemCount}). A formula that reads a null field without this guard is null as a whole.",
                "if IsNull({cust.Phone}) then \"-\" else {cust.Phone}", "IsNull(field) → boolean");
            Special("IIf", Array.Empty<string>(), "Control",
                "Returns a if the condition is true, else b. Unlike if-then-else it evaluates all three arguments, so a null field in the unused branch still makes the formula null.",
                "IIf({inv.Amount} > 0, \"credit\", \"debit\")", "IIf(condition: boolean, a: any, b: any) → the type of a and b");
            Special("Previous", Array.Empty<string>(), "Record",
                "The value of a field or formula on the previous record in print order; null on the first record.", "if {ord.Customer} <> Previous({ord.Customer}) then …",
                "Previous(field) → the field's type");
            Special("Next", Array.Empty<string>(), "Record",
                "The value of a field or formula on the next record in print order; null on the last record.", "Next({ord.Customer})",
                "Next(field) → the field's type");
            Special("PreviousIsNull", Array.Empty<string>(), "Record",
                "True on the first record or if the field is null on the previous record.", "PreviousIsNull({ord.Customer})",
                "PreviousIsNull(field) → boolean");
            Special("NextIsNull", Array.Empty<string>(), "Record",
                "True on the last record or if the field is null on the next record.", "NextIsNull({ord.Customer})",
                "NextIsNull(field) → boolean");
            Special("Sum", Array.Empty<string>(), "Summary",
                "Sum of a field or formula over the report, or per instance of the group on the given field or formula. Nulls are skipped; no values give null, also over no rows (a subreport instance without rows), as in Crystal.",
                "Sum({inv.Amount}); Sum({inv.Amount}, {cust.Name})", "Sum(field) → number|currency", "Sum(field, groupField) → number|currency");
            Special("Count", Array.Empty<string>(), "Summary",
                "The number of non-null values of a field or formula over the report or per group instance. Over no rows at all (a report or subreport instance without rows) it is null, not 0, as in Crystal: a condition Count(…) = 0 is then null, which counts as false. There is no null literal; to count only some records, use Sum of a formula that gives 1 or 0.",
                "Count({inv.No}, {cust.Name})", "Count(field) → number", "Count(field, groupField) → number");
            Special("Average", Array.Empty<string>(), "Summary", "The average of the non-null values over the report or per group instance.",
                "Average({inv.Amount}, {cust.Name})", "Average(field) → number|currency", "Average(field, groupField) → number|currency");
            Special("Minimum", Array.Empty<string>(), "Summary", "The smallest value over the report or per group instance, or of an array.",
                "Minimum({inv.Date}); Minimum([{a.x}, 3])", "Minimum(field) → the field's type", "Minimum(field, groupField) → the field's type", "Minimum([a, b, …]) → the items' type");
            Special("Maximum", Array.Empty<string>(), "Summary", "The largest value over the report or per group instance, or of an array.",
                "Maximum({inv.Date}, {cust.Name}); Maximum([{a.x}, 3])", "Maximum(field) → the field's type", "Maximum(field, groupField) → the field's type", "Maximum([a, b, …]) → the items' type");
            Add("GroupName", Array.Empty<string>(), "Summary", "The text of a group's key value, as the group header shows it.", "GroupName({cust.Name})",
                O(new[] { "field" }, new[] { TypeSet.Any }, 1, Fixed(FieldType.String), k =>
                {
                    Evaluator a = k.Args[0];
                    CrystalSemantics sem = k.Semantics;
                    return c => Text(sem.Text(a(c)));
                }));

            return list.ToArray();
        }

        // ------------------------------------------------------------------ ToText

        private static Evaluator NumberText(Call k)
        {
            Evaluator[] a = k.Args;
            CultureInfo culture = k.Semantics.Culture;
            return c =>
            {
                Value x = a[0](c);
                if (x.IsNull) return Text("");
                int decimals = 2;
                string? thousands = null, point = null;
                if (a.Length > 1)
                {
                    Value d = a[1](c);
                    if (d.IsNull) return Value.Null;
                    decimals = Whole(k, d, Formatting.CrystalText.BadDecimals, 0, Formatting.CrystalText.MaxDecimals);
                }
                if (a.Length > 2)
                {
                    Value t = a[2](c);
                    if (t.IsNull) return Value.Null;
                    thousands = t.AsString;
                }
                if (a.Length > 3)
                {
                    Value p = a[3](c);
                    if (p.IsNull) return Value.Null;
                    point = p.AsString;
                }
                return Text(x.Kind == ValueKind.Currency
                    ? Formatting.CrystalText.Currency(x.AsCurrency, decimals, thousands, point, culture)
                    : Formatting.CrystalText.Number(x.AsNumber, decimals, thousands, point, culture));
            };
        }

        private static Evaluator PictureText(Call k)
        {
            Evaluator[] a = k.Args;
            CultureInfo culture = k.Semantics.Culture;
            return c =>
            {
                Value x = a[0](c);
                if (x.IsNull) return Text("");
                Value picture = a[1](c);
                if (picture.IsNull) return Value.Null;
                int decimals = 2;
                if (a.Length > 2)
                {
                    Value d = a[2](c);
                    if (d.IsNull) return Value.Null;
                    decimals = Whole(k, d, Formatting.CrystalText.BadDecimals, 0, Formatting.CrystalText.MaxDecimals);
                }
                try
                {
                    decimal value = x.Kind == ValueKind.Currency ? x.AsCurrency : Formatting.CrystalText.ToDecimal(x.AsNumber);
                    string text = Formatting.CrystalText.Picture(value, picture.AsString, decimals, culture.NumberFormat, out bool negative);
                    return Text(x.Kind == ValueKind.Currency
                        ? Formatting.CrystalText.CurrencyPattern(text, negative, culture.NumberFormat)
                        : (negative ? culture.NumberFormat.NegativeSign : "") + text);
                }
                catch (FormatException ex)
                {
                    throw k.Error(ex.Message);
                }
            };
        }

        private static Evaluator DateText(Call k)
        {
            Evaluator[] a = k.Args;
            CrystalSemantics sem = k.Semantics;
            CultureInfo culture = sem.Culture;
            return c =>
            {
                Value x = a[0](c);
                if (x.IsNull) return Text("");
                if (a.Length == 1) return Text(sem.Text(x));
                Value picture = a[1](c);
                if (picture.IsNull) return Value.Null;
                DateTime value = x.Kind == ValueKind.Time ? new DateTime(1899, 12, 30).Add(x.AsTime) : x.AsDateTime;
                try
                {
                    return Text(Formatting.CrystalText.DatePicture(value, x.Kind != ValueKind.Date, picture.AsString, culture));
                }
                catch (FormatException ex)
                {
                    throw k.Error(ex.Message);
                }
            };
        }

        // ------------------------------------------------------------------ Round, Truncate

        private static Evaluator RoundOrTruncate(Call k, bool truncate)
        {
            Evaluator[] a = k.Args;
            return c =>
            {
                Value x = a[0](c);
                if (x.IsNull) return x;
                int digits = 0;
                if (a.Length > 1)
                {
                    Value d = a[1](c);
                    if (d.IsNull) return Value.Null;
                    digits = Whole(k, d, Formatting.CrystalText.BadDecimals, int.MinValue, Formatting.CrystalText.MaxDecimals);
                }
                decimal value;
                try
                {
                    value = x.Kind == ValueKind.Currency ? x.AsCurrency : Formatting.CrystalText.ToDecimal(x.AsNumber);
                }
                catch (FormatException ex)
                {
                    throw k.Error(ex.Message);
                }
                decimal result;
                if (digits >= 0)
                {
                    result = truncate ? Truncate(value, digits) : Math.Round(value, digits, MidpointRounding.AwayFromZero);
                }
                else if (digits < -28)
                {
                    result = 0m;
                }
                else
                {
                    decimal scale = Pow10(-digits);
                    decimal scaled = value / scale;
                    result = (truncate ? decimal.Truncate(scaled) : Math.Round(scaled, 0, MidpointRounding.AwayFromZero)) * scale;
                }
                return x.Kind == ValueKind.Currency ? Value.FromCurrency(result) : Number((double)result);
            };
        }

        private static decimal Truncate(decimal value, int digits)
        {
            decimal scale = Pow10(digits);
            return decimal.Truncate(value * scale) / scale;
        }

        private static decimal Pow10(int n)
        {
            decimal p = 1m;
            for (int i = 0; i < n; i++) p *= 10m;
            return p;
        }

        // ------------------------------------------------------------------ conversions

        /// <summary>VB's Val (K8, WP3 probe): blanks anywhere are skipped, '.' is the decimal point, no exponent.</summary>
        public static double Val(string s)
        {
            var digits = new System.Text.StringBuilder();
            bool point = false, any = false;
            int i = 0;
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\r' || s[i] == '\n')) i++;
            if (i < s.Length && (s[i] == '-' || s[i] == '+'))
            {
                if (s[i] == '-') digits.Append('-');
                i++;
            }
            for (; i < s.Length; i++)
            {
                char c = s[i];
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n') continue;
                if (c >= '0' && c <= '9')
                {
                    digits.Append(c);
                    any = true;
                }
                else if (c == '.' && !point)
                {
                    digits.Append('.');
                    point = true;
                }
                else break;
            }
            if (!any) return 0;
            return double.Parse(digits.ToString(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        }

        public static bool TryParseDate(string s, CultureInfo culture, out DateTime value)
        {
            const DateTimeStyles styles = DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.NoCurrentDateDefault;
            string text = s.Trim(Blanks);
            if (text.Length == 0)
            {
                value = default;
                return false;
            }
            return DateTime.TryParse(text, culture, styles, out value) || DateTime.TryParse(text, CultureInfo.InvariantCulture, styles, out value);
        }

        private static DateTime ParseDate(Call k, string s, CultureInfo culture)
        {
            if (!TryParseDate(s, culture, out DateTime value)) throw k.Error(BadDate);
            return value;
        }

        private static DateTime MakeDate(Call k, Value year, Value month, Value day)
        {
            int y = Whole(k, year, "A year must be between 1 and 9999.", 1, 9999);
            int m = Whole(k, month, "A month number must be between 1 and 12.", 1, 12);
            int d = Whole(k, day, "A day number must be between 1 and the number of days in the month.", 1, DateTime.DaysInMonth(y, m));
            return new DateTime(y, m, d);
        }
    }
}
