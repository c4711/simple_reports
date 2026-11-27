using System.Collections.Generic;
using System.Linq;

namespace SimpleReports.Expressions
{
    /// <summary>One library function as <c>sr functions</c> prints it (C5).</summary>
    public sealed class FunctionInfo
    {
        internal FunctionInfo(string name, IReadOnlyList<string> aliases, string category, IReadOnlyList<string> signatures, string description, string example)
        {
            Name = name;
            Aliases = aliases;
            Category = category;
            Signatures = signatures;
            Description = description;
            Example = example;
        }

        public string Name { get; }
        public IReadOnlyList<string> Aliases { get; }
        public string Category { get; }
        public IReadOnlyList<string> Signatures { get; }
        public string Description { get; }
        public string Example { get; }
    }

    /// <summary>A keyword, special field or operator with its description.</summary>
    public sealed class LanguageItem
    {
        internal LanguageItem(string name, string description)
        {
            Name = name;
            Description = description;
        }

        public string Name { get; }
        public string Description { get; }
    }

    /// <summary>
    /// The formula language as data (spec §4, C5): functions, special fields and operators, for <c>sr functions</c>
    /// and the generated reference. The source is the function library itself, so the list cannot drift.
    /// </summary>
    public static class FormulaLanguage
    {
        public static IReadOnlyList<FunctionInfo> Functions { get; } = FunctionLibrary.All
            .Select(f => new FunctionInfo(f.Name, f.Aliases, f.Category,
                f.IsSpecialForm ? f.SpecialSignatures : f.Overloads.Select(o => o.Signature(f.Name, Fixed(o))).ToArray(),
                f.Description, f.Example))
            .ToArray();

        public static IReadOnlyList<LanguageItem> SpecialFields { get; } = FunctionLibrary.SpecialFields
            .Select(s => new LanguageItem(s.Name + " → " + s.Type, s.Description))
            .ToArray();

        public static IReadOnlyList<LanguageItem> Syntax { get; } = new[]
        {
            new LanguageItem("{alias.field}", "A database field declared in <Data>, e.g. {inv.Amount}."),
            new LanguageItem("{@name}", "A formula declared in <Formulas>."),
            new LanguageItem("{?name}", "A parameter declared in <Parameters>."),
            new LanguageItem("names in { }", "A name in braces is read up to the closing }, so it may contain - and . as in {?Pm-inv.InvoiceNo}; it is never an expression."),
            new LanguageItem("{#name}", "A running total or a declared summary."),
            new LanguageItem("123, 1.5", "Number literals (no exponent)."),
            new LanguageItem("\"text\", 'text'", "String literals; a doubled quote inside is one quote."),
            new LanguageItem("#2026-01-31#", "A date-time literal (midnight); Date(2026, 1, 31) is a date."),
            new LanguageItem("true, false", "Boolean literals."),
            new LanguageItem("if c then a else b", "Conditional; without else the value is 0, \"\" or false (dates: null)."),
            new LanguageItem("Select x Case 1, 2: a Case 3 to 5: b Default: c", "Selects by value or range."),
            new LanguageItem("a; b; c", "Statements: all are evaluated, the value is the last one's."),
            new LanguageItem("// comment", "A comment to the end of the line."),
        };

        public static IReadOnlyList<LanguageItem> Operators { get; } = new[]
        {
            new LanguageItem("^", "Power (binds tighter than a minus sign: -2 ^ 2 = -4)."),
            new LanguageItem("* / %", "Multiply, divide, percent (a % b = a / b * 100). Division by zero is an error."),
            new LanguageItem("\\", "Integer division: both sides rounded to whole numbers, the result truncated (7.9 \\ 2 = 4)."),
            new LanguageItem("mod", "Remainder with the dividend's sign (-7 mod 3 = -1)."),
            new LanguageItem("+ -", "Add, subtract; strings with +; date + whole days, date-time + fractional days, date - date in days."),
            new LanguageItem("&", "Joins the default text of any two values: \"No. \" & 5 = \"No. 5,00\"."),
            new LanguageItem("= <> < <= > >=", "Comparison. Strings by the culture's collation, trailing blanks ignored; = and <> ignore case with caseInsensitiveStrings."),
            new LanguageItem("x in [a, b to c]", "Membership in a list of values and ranges; to_ _to _to_ exclude the bound next to the underscore."),
            new LanguageItem("x in a to b", "Membership in a range."),
            new LanguageItem("s in \"text\"", "The text contains s."),
            new LanguageItem("s startswith p", "s begins with p."),
            new LanguageItem("s like p", "Pattern match: * any run of characters, ? one character."),
            new LanguageItem("not, and, or", "Boolean operators; and/or evaluate left to right and stop early."),
            new LanguageItem("null", "A formula that reads a null field outside IsNull(…) is null as a whole (Crystal's rule), unless the report option convertNullToDefault is set."),
        };

        private static Data.FieldType? Fixed(Overload o)
        {
            // A fixed return type is the same for every argument type; "same type as x" otherwise.
            var probe = new Data.FieldType?[o.Parameters.Length];
            Data.FieldType first = o.Returns(probe);
            probe[0] = first == Data.FieldType.Currency ? Data.FieldType.Number : Data.FieldType.Currency;
            return o.Returns(probe) == first ? first : (Data.FieldType?)null;
        }
    }
}
