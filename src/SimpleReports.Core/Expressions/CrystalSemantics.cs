using System;
using System.Globalization;
using SimpleReports.Data;
using SimpleReports.Formatting;

namespace SimpleReports.Expressions
{
    /// <summary>
    /// Crystal's semantics in one place (Q26, architecture §5.2), measured in K8 and the WP3 probes: comparison and
    /// collation, the report options (AD32), defaults, and the value text used by <c>&amp;</c> and <c>ToText</c>.
    /// Arithmetic and null propagation are in <see cref="FormulaCompiler"/>, built on these rules.
    /// </summary>
    internal sealed class CrystalSemantics
    {
        private readonly CompareInfo _compare;
        private readonly CompareOptions _equality;

        public CrystalSemantics(CultureInfo culture, bool caseInsensitiveStrings, bool convertOtherNullsToDefault = false)
        {
            Culture = culture;
            _compare = culture.CompareInfo;
            _equality = caseInsensitiveStrings ? CompareOptions.IgnoreCase : CompareOptions.None;
            CaseInsensitiveStrings = caseInsensitiveStrings;
            ConvertOtherNullsToDefault = convertOtherNullsToDefault;
            Formatter = new ValueFormatter(culture);
        }

        public CultureInfo Culture { get; }

        public ValueFormatter Formatter { get; }

        /// <summary>Report option "Database Server is Case-Insensitive" (AD32): =, &lt;&gt;, in, startswith and like ignore case.</summary>
        public bool CaseInsensitiveStrings { get; }

        /// <summary>Report option "Convert Other NULL Values to Default" (K8): a null result of a named formula becomes its type's default.</summary>
        public bool ConvertOtherNullsToDefault { get; }

        /// <summary>Crystal's default text of a value, as <c>&amp;</c>, <c>CStr</c> and <c>ToText(x)</c> produce it.</summary>
        public string Text(Value value) => CrystalText.Default(value, Culture);

        /// <summary>
        /// Compares two non-null values (K8): numbers and currency by value; strings through the culture collation with
        /// trailing blanks ignored, ignoring case for equality when the report option says so (ordering keeps the
        /// collation's own case order); DateTime against Date by the date part.
        /// </summary>
        public int Compare(Value a, Value b) => Compare(a, b, ordering: true);

        /// <summary>0 when two non-null values are equal for <c>=</c>, <c>&lt;&gt;</c>, <c>in</c> and <c>Select</c>.</summary>
        public bool Equal(Value a, Value b) => Compare(a, b, ordering: false) == 0;

        private int Compare(Value a, Value b, bool ordering)
        {
            if (a.IsNumeric && b.IsNumeric)
            {
                if (a.Kind == ValueKind.Currency || b.Kind == ValueKind.Currency) return a.AsCurrency.CompareTo(b.AsCurrency);
                return a.AsNumber.CompareTo(b.AsNumber);
            }
            if (a.Kind == ValueKind.String && b.Kind == ValueKind.String)
            {
                string x = a.AsString.TrimEnd(' '), y = b.AsString.TrimEnd(' ');
                if (ordering)
                {
                    // K8: "a" < "B" in both case modes; equal strings under the option compare equal.
                    int r = _compare.Compare(x, y, CompareOptions.None);
                    return r != 0 && _equality == CompareOptions.IgnoreCase && _compare.Compare(x, y, CompareOptions.IgnoreCase) == 0 ? 0 : r;
                }
                return _compare.Compare(x, y, _equality);
            }
            if (IsDateLike(a) && IsDateLike(b))
            {
                DateTime x = a.AsDateTime, y = b.AsDateTime;
                if (a.Kind == ValueKind.Date || b.Kind == ValueKind.Date)
                {
                    x = x.Date;
                    y = y.Date;
                }
                return x.CompareTo(y);
            }
            if (a.Kind == ValueKind.Boolean && b.Kind == ValueKind.Boolean) return a.AsBoolean.CompareTo(b.AsBoolean);
            if (a.Kind == ValueKind.Time && b.Kind == ValueKind.Time) return a.AsTime.CompareTo(b.AsTime);
            throw new FormulaRuntimeException("Cannot compare " + Describe(a.Kind) + " with " + Describe(b.Kind) + ".");
        }

        /// <summary>
        /// A hash code consistent with <see cref="Equal"/>: values that are equal for <c>=</c> get the same code (numbers
        /// and currency by value, strings by their collation sort key under the case option, dates by the day).
        /// </summary>
        public int HashCode(Value value)
        {
            switch (value.Kind)
            {
                case ValueKind.Number:
                case ValueKind.Currency:
                    {
                        // Number = Currency compares as decimal; Number = Number as double, which maps to one decimal.
                        double d = value.AsNumber;
                        if (value.Kind == ValueKind.Currency || (!double.IsNaN(d) && Math.Abs(d) < 7.9e28)) return value.AsCurrency.GetHashCode();
                        return d.GetHashCode();
                    }
                case ValueKind.String:
                    {
                        byte[] key = _compare.GetSortKey(value.AsString.TrimEnd(' '), _equality).KeyData;
                        unchecked
                        {
                            int hash = (int)2166136261;
                            foreach (byte b in key) hash = (hash ^ b) * 16777619;
                            return hash;
                        }
                    }
                case ValueKind.Date:
                case ValueKind.DateTime:
                    return value.AsDateTime.Date.GetHashCode();
                case ValueKind.Boolean:
                    return value.AsBoolean ? 1 : 0;
                case ValueKind.Time:
                    return value.AsTime.GetHashCode();
                default:
                    return 0;
            }
        }

        /// <summary>Sort order: nulls first, then <see cref="Compare(Value, Value)"/>.</summary>
        public int SortCompare(Value a, Value b)
        {
            if (a.IsNull) return b.IsNull ? 0 : -1;
            if (b.IsNull) return 1;
            return Compare(a, b);
        }

        /// <summary><c>s startswith prefix</c> with the collation and the case option.</summary>
        public bool StartsWith(string s, string prefix) =>
            prefix.Length == 0 || _compare.IsPrefix(s, prefix, _equality);

        /// <summary><c>s in text</c>: the text contains s (K8 s16).</summary>
        public bool Contains(string text, string s) =>
            s.Length == 0 || _compare.IndexOf(text, s, _equality) >= 0;

        /// <summary>
        /// <c>s like pattern</c> (K8, WP3 probe): <c>*</c> matches any run, <c>?</c> one character; every other character,
        /// also <c>%</c> and <c>[</c>, is literal and compared with the collation and the case option.
        /// </summary>
        public bool Like(string s, string pattern)
        {
            // Iterative wildcard match with backtracking to the last '*'.
            int si = 0, pi = 0, star = -1, mark = 0;
            while (si < s.Length)
            {
                if (pi < pattern.Length && (pattern[pi] == '?' || (pattern[pi] != '*' && SameChar(s, si, pattern, pi))))
                {
                    si++;
                    pi++;
                }
                else if (pi < pattern.Length && pattern[pi] == '*')
                {
                    star = pi++;
                    mark = si;
                }
                else if (star >= 0)
                {
                    pi = star + 1;
                    si = ++mark;
                }
                else
                {
                    return false;
                }
            }
            while (pi < pattern.Length && pattern[pi] == '*') pi++;
            return pi == pattern.Length;
        }

        private bool SameChar(string a, int i, string b, int j) => _compare.Compare(a, i, 1, b, j, 1, _equality) == 0;

        private static bool IsDateLike(Value v) => v.Kind == ValueKind.Date || v.Kind == ValueKind.DateTime;

        /// <summary>The default value of a type (K8: 0, "", false; dates and times have none and stay null).</summary>
        public static Value Default(FieldType type)
        {
            switch (type)
            {
                case FieldType.String: return Value.FromString("");
                case FieldType.Number: return Value.FromNumber(0);
                case FieldType.Currency: return Value.FromCurrency(0m);
                case FieldType.Boolean: return Value.FromBoolean(false);
                default: return Value.Null;
            }
        }

        public static string Describe(ValueKind kind)
        {
            switch (kind)
            {
                case ValueKind.Number: return "a number";
                case ValueKind.Currency: return "a currency value";
                case ValueKind.String: return "a string";
                case ValueKind.Boolean: return "a boolean";
                case ValueKind.Date: return "a date";
                case ValueKind.DateTime: return "a date-time";
                case ValueKind.Time: return "a time";
                default: return "null";
            }
        }
    }
}
