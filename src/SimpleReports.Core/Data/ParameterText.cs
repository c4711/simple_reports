using System;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SimpleReports.Data
{
    /// <summary>
    /// Parameter values given as text (AD45, architecture §10): read by the declared type in a culture. Only the culture's
    /// name counts, never what the user changed in the settings of Windows.
    /// </summary>
    internal static class ParameterText
    {
        /// <summary>False when <paramref name="text"/> is no value of <paramref name="type"/>.</summary>
        public static bool TryParse(string text, FieldType type, CultureInfo culture, out Value value)
        {
            value = Value.Null;
            if (type == FieldType.String)
            {
                value = Value.FromString(text);
                return true;
            }
            var c = new CultureInfo(culture.Name, false);
            string s = text.Trim();
            switch (type)
            {
                case FieldType.Number:
                    if (!TryNumber(s, c, out string number)) return false;
                    if (!double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) || double.IsInfinity(d)) return false;
                    value = Value.FromNumber(d);
                    return true;
                case FieldType.Currency:
                    if (!TryNumber(s, c, out string currency)) return false;
                    if (!decimal.TryParse(currency, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal m)) return false;
                    value = Value.FromCurrency(m);
                    return true;
                case FieldType.Date:
                    if (!TryDateTime(s, c, out DateTime date)) return false;
                    value = Value.FromDate(date);
                    return true;
                case FieldType.DateTime:
                    if (!TryDateTime(s, c, out DateTime dateTime)) return false;
                    value = Value.FromDateTime(dateTime);
                    return true;
                case FieldType.Time:
                    if (!TryTime(s, out TimeSpan time)) return false;
                    value = Value.FromTime(time);
                    return true;
                default:
                    if (Is(s, "True") || Is(s, "Wahr") || s == "1" || s == "-1") value = Value.FromBoolean(true);
                    else if (Is(s, "False") || Is(s, "Falsch") || s == "0") value = Value.FromBoolean(false);
                    else return false;
                    return true;
            }
        }

        /// <summary>What <see cref="TryParse"/> accepts, for messages: "a number such as 1.234,5 (culture de-DE)".</summary>
        public static string Expected(FieldType type, CultureInfo culture)
        {
            var c = new CultureInfo(culture.Name, false);
            string name = culture.Name.Length == 0 ? "invariant culture" : "culture " + culture.Name;
            switch (type)
            {
                case FieldType.Number:
                case FieldType.Currency:
                    return "a number such as 1" + c.NumberFormat.NumberGroupSeparator + "234" + c.NumberFormat.NumberDecimalSeparator + "5 (" + name + ")";
                case FieldType.Date:
                    return "a date such as " + Example(c) + " or 2026-12-31 (" + name + ")";
                case FieldType.DateTime:
                    return "a date with or without a time such as " + Example(c) + " 08:30 or 2026-12-31 (" + name + ")";
                case FieldType.Time:
                    return "a time such as 8:30 or 08:30:00";
                case FieldType.Boolean:
                    return "True, False, Wahr, Falsch, 1, 0 or -1";
                default:
                    return "a text";
            }
        }

        private static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>Sign, digits with group separators between full groups of three only, decimal separator; as invariant text.</summary>
        private static bool TryNumber(string s, CultureInfo culture, out string invariant)
        {
            invariant = "";
            string group = culture.NumberFormat.NumberGroupSeparator, point = Regex.Escape(culture.NumberFormat.NumberDecimalSeparator);
            // Where the groups are separated by a no-break space, users type a blank.
            string g = group.Trim().Length == 0 ? "[   ]" : Regex.Escape(group);
            Match m = Regex.Match(s, @"\A(?<sign>[+-]?)(?:(?<int>[0-9]{1,3}(?:" + g + @"[0-9]{3})+|[0-9]+)(?:" + point + "(?<frac>[0-9]*))?|" + point + @"(?<frac>[0-9]+))\z",
                RegexOptions.CultureInvariant);
            if (!m.Success) return false;
            var text = new StringBuilder(m.Groups["sign"].Value == "-" ? "-" : "");
            string whole = m.Groups["int"].Value;
            if (whole.Length == 0) text.Append('0');
            foreach (char ch in whole)
                if (ch >= '0' && ch <= '9') text.Append(ch);
            if (m.Groups["frac"].Value.Length > 0) text.Append('.').Append(m.Groups["frac"].Value);
            invariant = text.ToString();
            return true;
        }

        /// <summary>The order of day, month and year in the culture's short date, and the text between the first two.</summary>
        private static string Order(CultureInfo culture, out string separator)
        {
            var order = new StringBuilder();
            separator = "";
            foreach (char ch in culture.DateTimeFormat.ShortDatePattern)
            {
                if (ch == 'd' || ch == 'M' || ch == 'y')
                {
                    if (order.ToString().IndexOf(ch) < 0) order.Append(ch);
                }
                else if (order.Length == 1)
                {
                    separator += ch == '/' ? culture.DateTimeFormat.DateSeparator : ch.ToString();
                }
            }
            separator = separator.Replace("'", "").Trim();
            if (order.Length == 3 && separator.Length > 0) return order.ToString();
            separator = "-";
            return "yMd";
        }

        private static string Example(CultureInfo culture)
        {
            string order = Order(culture, out string separator);
            return string.Join(separator, Part(order[0]), Part(order[1]), Part(order[2]));
        }

        private static string Part(char part) => part == 'y' ? "2026" : part == 'M' ? "12" : "31";

        private static bool TryDateTime(string s, CultureInfo culture, out DateTime value)
        {
            value = default;
            const string time = @"(?<time>[0-9]{1,2}:[0-9]{2}(?::[0-9]{2})?)";
            Match m = Regex.Match(s, @"\A(?<y>[0-9]{4})-(?<M>[0-9]{2})-(?<d>[0-9]{2})(?:(?:[ ]+|T)" + time + @")?\z", RegexOptions.CultureInvariant);
            if (!m.Success)
            {
                string order = Order(culture, out string separator);
                var pattern = new StringBuilder(@"\A");
                for (int i = 0; i < 3; i++)
                {
                    if (i > 0) pattern.Append("[ ]*").Append(Regex.Escape(separator)).Append("[ ]*");
                    pattern.Append("(?<").Append(order[i]).Append('>').Append(order[i] == 'y' ? "[0-9]{4}|[0-9]{2}" : "[0-9]{1,2}").Append(')');
                }
                m = Regex.Match(s, pattern + "(?:[ ]+" + time + @")?\z", RegexOptions.CultureInvariant);
                if (!m.Success) return false;
            }
            int year = Int(m.Groups["y"].Value), month = Int(m.Groups["M"].Value), day = Int(m.Groups["d"].Value);
            if (m.Groups["y"].Value.Length == 2) year += year <= 49 ? 2000 : 1900;
            if (year < 1 || month < 1 || month > 12 || day < 1 || day > DateTime.DaysInMonth(year, month)) return false;
            TimeSpan clock = TimeSpan.Zero;
            if (m.Groups["time"].Success && !TryTime(m.Groups["time"].Value, out clock)) return false;
            value = new DateTime(year, month, day) + clock;
            return true;
        }

        private static bool TryTime(string s, out TimeSpan value)
        {
            value = default;
            Match m = Regex.Match(s, @"\A([0-9]{1,2}):([0-9]{2})(?::([0-9]{2}))?\z", RegexOptions.CultureInvariant);
            if (!m.Success) return false;
            int hours = Int(m.Groups[1].Value), minutes = Int(m.Groups[2].Value), seconds = m.Groups[3].Success ? Int(m.Groups[3].Value) : 0;
            if (hours > 23 || minutes > 59 || seconds > 59) return false;
            value = new TimeSpan(hours, minutes, seconds);
            return true;
        }

        private static int Int(string digits) => int.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture);
    }
}
