using System;
using System.Globalization;
using System.Text;
using SimpleReports.Data;

namespace SimpleReports.Formatting
{
    /// <summary>
    /// Crystal's value-to-text rules (spec Q26, Q32; checks K8 and the WP3 probes): the default display of each type,
    /// <c>ToText</c> with decimals and separators, and Crystal's own number and date pictures, which are not .NET's.
    /// Numbers go through <c>decimal</c> (15 significant digits) and round half away from zero (AD29).
    /// Errors in a picture or argument raise <see cref="FormatException"/> with Crystal's message.
    /// </summary>
    public static class CrystalText
    {
        /// <summary>The most decimals <c>ToText</c> and <c>Round</c> accept (WP3 probe: 10 works, 11 is an error).</summary>
        public const int MaxDecimals = 10;

        public const string BadNumberPicture = "Bad number format string.";
        public const string BadDatePicture = "Bad date format string.";
        public const string BadDecimals = "The number of decimal places is too large or not an integer.";
        public const string NumericOverflow = "Numeric overflow.";

        // ------------------------------------------------------------------ default display

        /// <summary>Crystal's default display of a value (Q32): Number #,##0.00, Currency with symbol, Date, DateTime with two blanks, Boolean words.</summary>
        public static string Default(Value value, CultureInfo culture)
        {
            switch (value.Kind)
            {
                case ValueKind.Null: return "";
                case ValueKind.String: return value.AsString;
                case ValueKind.Number: return Number(value.AsNumber, 2, culture);
                case ValueKind.Currency: return Currency(value.AsCurrency, 2, null, null, culture);
                case ValueKind.Boolean: return Boolean(value.AsBoolean, culture);
                case ValueKind.Date: return DateDefault(value.AsDateTime, culture);
                case ValueKind.DateTime: return DateDefault(value.AsDateTime, culture) + "  " + TimeDefault(value.AsDateTime, culture);
                case ValueKind.Time: return TimeDefault(TimeOfDay(value.AsTime), culture);
                default: throw new ArgumentOutOfRangeException(nameof(value));
            }
        }

        /// <summary>The words for booleans: Wahr/Falsch in German, True/False otherwise (K8).</summary>
        public static string Boolean(bool value, CultureInfo culture)
        {
            bool german = culture.TwoLetterISOLanguageName == "de";
            return value ? (german ? "Wahr" : "True") : (german ? "Falsch" : "False");
        }

        /// <summary>The culture's short date (K8: 31.01.2026, 1/31/2026; no padding here, unlike the 'd' picture).</summary>
        public static string DateDefault(DateTime value, CultureInfo culture) =>
            value.ToString(culture.DateTimeFormat.ShortDatePattern, culture);

        /// <summary>
        /// The culture's long time with Crystal's picture rules: a one-letter hour is padded with a blank and the AM/PM
        /// designator follows the seconds directly (K8, en-US: " 1:05:09PM").
        /// </summary>
        public static string TimeDefault(DateTime value, CultureInfo culture) =>
            DatePicture(value, true, culture.DateTimeFormat.LongTimePattern.Replace(" tt", "tt"), culture);

        private static DateTime TimeOfDay(TimeSpan time) => new DateTime(1899, 12, 30).Add(time);

        // ------------------------------------------------------------------ numbers

        /// <summary>A number with fixed decimals and the culture's separators (ToText(x, n)).</summary>
        public static string Number(double value, int decimals, CultureInfo culture) =>
            Number(value, decimals, null, null, culture);

        /// <summary>A number with fixed decimals; null separators mean the culture's (ToText(x, n, thousands, decimal)).</summary>
        public static string Number(double value, int decimals, string? thousands, string? decimalPoint, CultureInfo culture)
        {
            if (double.IsNaN(value)) return "NaN";
            if (double.IsInfinity(value) || Math.Abs(value) >= 7.9e28) return value < 0 ? "-Overflow" : "Overflow";
            return Fixed((decimal)value, decimals, thousands, decimalPoint, culture.NumberFormat);
        }

        /// <summary>A currency value: the number text placed into the culture's currency pattern (K8: 1.234,50 €).</summary>
        public static string Currency(decimal value, int decimals, string? thousands, string? decimalPoint, CultureInfo culture)
        {
            decimal rounded = Math.Round(value, decimals, MidpointRounding.AwayFromZero);
            string text = Fixed(Math.Abs(rounded), decimals, thousands, decimalPoint, culture.NumberFormat);
            return CurrencyPattern(text, rounded < 0, culture.NumberFormat);
        }

        /// <summary>Converts a double to decimal the way display does it (AD29: 15 significant digits); throws on overflow.</summary>
        public static decimal ToDecimal(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || Math.Abs(value) >= 7.9e28) throw new FormatException(NumericOverflow);
            return (decimal)value;
        }

        private static string Fixed(decimal value, int decimals, string? thousands, string? decimalPoint, NumberFormatInfo format)
        {
            if (decimals < 0 || decimals > 28) throw new FormatException(BadDecimals);
            decimal rounded = Math.Round(value, decimals, MidpointRounding.AwayFromZero);
            bool negative = rounded < 0; // a value that rounds to zero has no sign (K8: ToText(-0.004, 2) = 0,00)
            string digits = Math.Abs(rounded).ToString("F" + decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
            int dot = digits.IndexOf('.');
            string integer = dot < 0 ? digits : digits.Substring(0, dot);
            var sb = new StringBuilder();
            if (negative) sb.Append('-');
            sb.Append(Group(integer, thousands ?? format.NumberGroupSeparator, format.NumberGroupSizes));
            if (dot >= 0) sb.Append(decimalPoint ?? format.NumberDecimalSeparator).Append(digits, dot + 1, digits.Length - dot - 1);
            return sb.ToString();
        }

        private static string Group(string digits, string separator, int[] sizes)
        {
            if (separator.Length == 0 || sizes.Length == 0 || sizes[0] <= 0) return digits;
            var groups = new System.Collections.Generic.List<string>();
            int end = digits.Length, index = 0;
            while (end > 0)
            {
                int size = sizes[Math.Min(index, sizes.Length - 1)];
                if (size <= 0) { groups.Add(digits.Substring(0, end)); break; }
                int start = Math.Max(0, end - size);
                groups.Add(digits.Substring(start, end - start));
                end = start;
                index++;
            }
            groups.Reverse();
            return string.Join(separator, groups);
        }

        /// <summary>Places a number text (without sign) into the culture's currency pattern.</summary>
        public static string CurrencyPattern(string number, bool negative, NumberFormatInfo f)
        {
            string s = f.CurrencySymbol;
            if (!negative)
            {
                switch (f.CurrencyPositivePattern)
                {
                    case 0: return s + number;
                    case 1: return number + s;
                    case 2: return s + " " + number;
                    default: return number + " " + s;
                }
            }
            string m = f.NegativeSign;
            switch (f.CurrencyNegativePattern)
            {
                case 0: return "(" + s + number + ")";
                case 1: return m + s + number;
                case 2: return s + m + number;
                case 3: return s + number + m;
                case 4: return "(" + number + s + ")";
                case 5: return m + number + s;
                case 6: return number + m + s;
                case 7: return number + s + m;
                case 8: return m + number + " " + s;
                case 9: return m + s + " " + number;
                case 10: return number + " " + s + m;
                case 11: return s + " " + number + m;
                case 12: return s + " " + m + number;
                case 13: return number + m + " " + s;
                case 14: return "(" + s + " " + number + ")";
                case 15: return "(" + number + " " + s + ")";
                default: return s + m + " " + number;
            }
        }

        /// <summary>
        /// Crystal's number picture (WP3 probes). The value is first rounded to <paramref name="decimals"/> (ToText's third
        /// argument, default 2), then the picture is filled position by position and the rest truncated:
        /// <list type="bullet">
        /// <item>only <c>0</c>, <c>#</c>, <c>,</c> and one <c>.</c> are allowed; anything else, sections and an empty picture are errors;</item>
        /// <item>integer digits fill the placeholders from the right; more digits than placeholders are all printed; an unfilled
        /// <c>0</c> prints 0 and an unfilled <c>#</c> a blank; the last digit is always printed;</item>
        /// <item>a <c>,</c> is a group separator at that position, printed only when a digit stands left of it;</item>
        /// <item>fraction placeholders (<c>0</c> and <c>#</c> alike) print the truncated fraction digits;</item>
        /// <item>a minus sign goes in front of everything, also of the blanks; its test is the rounded value.</item>
        /// </list>
        /// Examples: 1234.26 "0.0" → 1234,2; 1.2345 "0.000" → 1,230; 1.126 "#,##0.00" → "   1,13"; 1234.5 "#,#" → 123.4.
        /// </summary>
        public static string Picture(decimal value, string picture, int decimals, NumberFormatInfo format, out bool negative)
        {
            int dot = -1;
            if (picture.Length == 0) throw new FormatException(BadNumberPicture);
            for (int i = 0; i < picture.Length; i++)
            {
                char c = picture[i];
                if (c == '.')
                {
                    if (dot >= 0) throw new FormatException(BadNumberPicture);
                    dot = i;
                }
                else if (c != '0' && c != '#' && c != ',') throw new FormatException(BadNumberPicture);
            }
            if (decimals < 0 || decimals > MaxDecimals) throw new FormatException(BadDecimals);

            decimal rounded = Math.Round(value, decimals, MidpointRounding.AwayFromZero);
            negative = rounded < 0;
            decimal a = Math.Abs(rounded);
            decimal whole = decimal.Truncate(a);

            string integerPicture = dot < 0 ? picture : picture.Substring(0, dot);
            string fractionPicture = dot < 0 ? "" : picture.Substring(dot + 1);
            if (fractionPicture.IndexOf(',') >= 0) throw new FormatException(BadNumberPicture);
            int places = fractionPicture.Length;
            if (places > 20) throw new FormatException(BadNumberPicture);

            // Integer part, right to left: 'd' digit, ' ' blank, ',' separator candidate.
            string digits = whole.ToString(CultureInfo.InvariantCulture);
            var output = new System.Collections.Generic.List<(char Kind, char Ch)>();
            int next = digits.Length - 1;
            for (int i = integerPicture.Length - 1; i >= 0; i--)
            {
                char c = integerPicture[i];
                if (c == ',') output.Add((',', ','));
                else if (next >= 0) output.Add(('d', digits[next--]));
                else if (c == '0') output.Add(('d', '0'));
                else output.Add((' ', ' '));
            }
            while (next >= 0) output.Add(('d', digits[next--]));
            output.Reverse();

            var sb = new StringBuilder();
            bool digitSeen = false;
            foreach (var (kind, ch) in output)
            {
                if (kind == ',')
                {
                    if (digitSeen) sb.Append(format.NumberGroupSeparator);
                    continue;
                }
                if (kind == 'd') digitSeen = true;
                sb.Append(ch);
            }

            if (dot >= 0)
            {
                sb.Append(format.NumberDecimalSeparator);
                decimal fraction = a - whole;
                for (int i = 0; i < places; i++)
                {
                    fraction *= 10;
                    int d = (int)decimal.Truncate(fraction);
                    sb.Append((char)('0' + d));
                    fraction -= d;
                }
            }
            return sb.ToString();
        }

        // ------------------------------------------------------------------ dates

        /// <summary>
        /// Crystal's date picture (K8 and WP3 probes). Tokens are runs of one letter: <c>d</c> (1–4), <c>M</c> (1–4),
        /// <c>yy</c>, <c>yyyy</c>, and for date-times and times also <c>h</c>, <c>H</c>, <c>m</c>, <c>s</c> (1–2) and <c>t</c>
        /// (1–2); for a plain date those letters print as they are. One-letter <c>d</c>, <c>h</c>, <c>H</c>, <c>m</c> and
        /// <c>s</c> are padded with a blank; one-letter <c>M</c> is not. Text in single or double quotes is literal;
        /// every other character prints as it is (no backslash escapes). Other run lengths are an error.
        /// </summary>
        public static string DatePicture(DateTime value, bool hasTime, string picture, CultureInfo culture)
        {
            DateTimeFormatInfo f = culture.DateTimeFormat;
            var sb = new StringBuilder();
            int i = 0;
            while (i < picture.Length)
            {
                char c = picture[i];
                if (c == '\'' || c == '"')
                {
                    int end = picture.IndexOf(c, i + 1);
                    if (end < 0) end = picture.Length;
                    sb.Append(picture, i + 1, end - i - 1);
                    i = end + 1;
                    continue;
                }
                bool token = c == 'd' || c == 'M' || c == 'y' || (hasTime && (c == 'h' || c == 'H' || c == 'm' || c == 's' || c == 't'));
                if (!token)
                {
                    sb.Append(c);
                    i++;
                    continue;
                }
                int n = 1;
                while (i + n < picture.Length && picture[i + n] == c) n++;
                i += n;
                switch (c)
                {
                    case 'd':
                        if (n == 1) sb.Append(Pad(value.Day));
                        else if (n == 2) sb.Append(Two(value.Day));
                        else if (n == 3) sb.Append(f.AbbreviatedDayNames[(int)value.DayOfWeek]);
                        else if (n == 4) sb.Append(f.DayNames[(int)value.DayOfWeek]);
                        else throw new FormatException(BadDatePicture);
                        break;
                    case 'M':
                        if (n == 1) sb.Append(value.Month.ToString(CultureInfo.InvariantCulture));
                        else if (n == 2) sb.Append(Two(value.Month));
                        else if (n == 3) sb.Append(f.AbbreviatedMonthNames[value.Month - 1]);
                        else if (n == 4) sb.Append(f.MonthNames[value.Month - 1]);
                        else throw new FormatException(BadDatePicture);
                        break;
                    case 'y':
                        if (n == 2) sb.Append(Two(value.Year % 100));
                        else if (n == 4) sb.Append(value.Year.ToString("0000", CultureInfo.InvariantCulture));
                        else throw new FormatException(BadDatePicture);
                        break;
                    case 'h':
                    case 'H':
                        {
                            int hour = c == 'H' ? value.Hour : (value.Hour % 12 == 0 ? 12 : value.Hour % 12);
                            if (n == 1) sb.Append(Pad(hour));
                            else if (n == 2) sb.Append(Two(hour));
                            else throw new FormatException(BadDatePicture);
                            break;
                        }
                    case 'm':
                    case 's':
                        {
                            int part = c == 'm' ? value.Minute : value.Second;
                            if (n == 1) sb.Append(Pad(part));
                            else if (n == 2) sb.Append(Two(part));
                            else throw new FormatException(BadDatePicture);
                            break;
                        }
                    default: // 't'
                        {
                            string designator = value.Hour < 12 ? f.AMDesignator : f.PMDesignator;
                            if (n == 1) sb.Append(designator.Length > 0 ? designator.Substring(0, 1) : "");
                            else if (n == 2) sb.Append(designator);
                            else throw new FormatException(BadDatePicture);
                            break;
                        }
                }
            }
            return sb.ToString();
        }

        private static string Pad(int value) => value < 10 ? " " + value.ToString(CultureInfo.InvariantCulture) : value.ToString(CultureInfo.InvariantCulture);

        private static string Two(int value) => value.ToString("00", CultureInfo.InvariantCulture);
    }
}
