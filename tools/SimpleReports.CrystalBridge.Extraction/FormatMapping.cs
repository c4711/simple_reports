using System;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace SimpleReports.CrystalBridge
{
    /// <summary>Crystal's field formats as .NET format strings (spec §3.6; K7, K8, S3).</summary>
    public static class FormatMapping
    {
        /// <summary>The format of a field object; null when the engine's default is the same. Logs what is not exact.</summary>
        public static string? Of(XElement? fieldFormat, string valueType, ConversionLog log, string where)
        {
            XElement? common = fieldFormat.Child("CommonFormat");
            bool system = common.Text("UseSystemDefault") != "false";
            XElement? numeric = fieldFormat.Child("NumericFormat");
            bool hasNumeric = !system && numeric != null && numeric.HasElements;
            switch (RasUnits.ValueType(valueType))
            {
                case "number":
                    if (hasNumeric) return Number(numeric!, log, where);
                    string numDefault = RasUnits.IsInteger(valueType) ? "#,##0" : "#,##0.00";
                    // WP15.2-2: Crystal honors SuppressIfZero even when UseSystemDefault is true.
                    return numeric != null && numeric.Flag("SuppressIfZero") ? numDefault + ";-" + numDefault + ";\"\"" : numDefault;
                case "currency":
                    if (hasNumeric) return Number(numeric!, log, where);
                    return numeric != null && numeric.Flag("SuppressIfZero") ? "#,##0.00;-#,##0.00;\"\"" : null;
                case "date":
                    return system ? "dd.MM.yyyy" : Date(fieldFormat.Child("DateFormat"), log, where);
                case "datetime":
                    // WP15-2: Crystal honors DateTimeOrder (e.g. DateOnly) even when UseSystemDefault is true.
                    string date = system ? "dd.MM.yyyy" : Date(fieldFormat.Child("DateFormat"), log, where);
                    string time = system ? "HH:mm:ss" : Time(fieldFormat.Child("TimeFormat"), log, where);
                    XElement? both = fieldFormat.Child("DateTimeFormat");
                    string separator = both.Text("DateTimeSeparator").Length > 0 ? both.Text("DateTimeSeparator") : "  ";
                    switch (both.Text("DateTimeOrder"))
                    {
                        case "DateOnly": return date;
                        case "TimeOnly": return time;
                        case "TimeThenDate": return time + separator + date;
                        default: return date + separator + time;
                    }
                case "time":
                    return system ? "HH:mm:ss" : Time(fieldFormat.Child("TimeFormat"), log, where);
                case "boolean":
                    switch (fieldFormat.Child("BooleanFormat").Text("OutputFormat"))
                    {
                        case "TOrF": return "T;F";
                        case "YesOrNo": return "Ja;Nein";
                        case "YOrN": return "J;N";
                        case "OneOrZero": return "1;0";
                        default: return null;   // the words of the report culture, as in Crystal
                    }
                default:
                    return null;
            }
        }

        private static string Number(XElement f, ConversionLog log, string where)
        {
            int decimals = f.Int("NDecimalPlaces");
            string pattern = f.Flag("ThousandsSeparator") ? "#,##0" : "0";
            // without decimals Crystal still prints the 0 of a zero (S3)
            if (!f.Flag("UseLeadZero") && decimals > 0) pattern = pattern.Substring(0, pattern.Length - 1) + "#";
            if (decimals > 0) pattern += "." + new string('0', decimals);

            string rounding = f.Text("RoundingFormat");
            if (rounding.Length > 0 && rounding != Rounding(decimals)) log.Add(LogLevel.Approximated, where, "number rounded to another precision than shown", rounding);
            if (f.Flag("DisplayReverseSign")) log.Add(LogLevel.Approximated, where, "number shown with reversed sign");
            string symbol = f.Text("CurrencySymbolFormat");
            if (symbol.Length > 0 && symbol != "NoSymbol") log.Add(LogLevel.Approximated, where, "currency symbol not shown");
            if ((f.Text("DecimalSymbol").Length > 0 && f.Text("DecimalSymbol") != ",") || (f.Text("ThousandSymbol").Length > 0 && f.Text("ThousandSymbol") != "."))
                log.Add(LogLevel.Approximated, where, "fixed decimal and thousands symbols", "the symbols of the report culture are used");

            string? negative = null;
            switch (f.Text("NegativeFormat"))
            {
                case "NotNegative": negative = pattern; break;
                case "Bracketed": negative = "(" + pattern + ")"; break;
                case "TrailingMinus": negative = pattern + "-"; break;
            }
            if (f.Flag("SuppressIfZero")) return pattern + ";" + (negative ?? "-" + pattern) + ";\"\"";
            return negative == null ? pattern : pattern + ";" + negative;
        }

        private static string Rounding(int decimals)
        {
            string[] names = { "Unit", "Tenth", "Hundredth", "Thousandth", "TenThousandth", "HundredThousandth", "Millionth" };
            return decimals < names.Length ? names[decimals] : "";
        }

        private static string Date(XElement? f, ConversionLog log, string where)
        {
            if (f == null || !f.HasElements) return "dd.MM.yyyy";
            string system = f.Text("SystemDefaultType");
            if (system == "LongDate")
            {
                log.Add(LogLevel.Approximated, where, "system long date", "written as d. MMMM yyyy");
                return "d. MMMM yyyy";
            }
            // the system's short date has a four-digit year unless the report says otherwise (S3)
            if (system == "ShortDate") return f.Text("YearFormat") == "ShortYear" ? "dd.MM.yy" : "dd.MM.yyyy";

            string year = f.Text("YearFormat") == "ShortYear" ? "yy" : f.Text("YearFormat") == "NoYear" ? "" : "yyyy";
            string month;
            switch (f.Text("MonthFormat"))
            {
                case "NumericMonth": month = "M"; break;
                case "ShortMonth": month = "MMM"; break;
                case "LongMonth": month = "MMMM"; break;
                case "NoMonth": month = ""; break;
                default: month = "MM"; break;
            }
            string day;
            switch (f.Text("DayFormat"))
            {
                case "NumericDay": day = "d"; break;
                case "NoDay": day = ""; break;
                default: day = "dd"; break;
            }
            string week = f.Text("DayOfWeekType");
            if (week.Length > 0 && week != "NoType") log.Add(LogLevel.Approximated, where, "day of week not shown");

            string[] parts;
            switch (f.Text("DateOrder"))
            {
                case "MonthDayYear": parts = new[] { month, day, year }; break;
                case "YearMonthDay": parts = new[] { year, month, day }; break;
                default: parts = new[] { day, month, year }; break;
            }
            var result = new StringBuilder(Literal(f.Text("DatePrefixSeparator")));
            result.Append(parts[0]);
            if (parts[0].Length > 0 && (parts[1].Length > 0 || parts[2].Length > 0)) result.Append(Literal(f.Text("DateFirstSeparator")));
            result.Append(parts[1]);
            if (parts[1].Length > 0 && parts[2].Length > 0) result.Append(Literal(f.Text("DateSecondSeparator")));
            return result.Append(parts[2]).Append(Literal(f.Text("DateSuffixSeparator"))).ToString();
        }

        private static string Time(XElement? f, ConversionLog log, string where)
        {
            if (f == null || !f.HasElements) return "HH:mm:ss";
            bool half = f.Text("TimeBase") == "12Hour";
            string hour = f.Text("HourFormat");
            bool shortHour = hour.IndexOf("NoLeadingZero", StringComparison.Ordinal) > 0;
            var format = new StringBuilder();
            if (hour != "NoHour") format.Append(half ? (shortHour ? "h" : "hh") : (shortHour ? "H" : "HH"));
            if (f.Text("MinuteFormat") != "NoMinute") Append(format, f.Text("HourMinuteSeparator"), "mm");
            if (f.Text("SecondFormat") != "NoSecond") Append(format, f.Text("MinuteSecondSeparator"), "ss");
            if (half)
            {
                log.Add(LogLevel.Approximated, where, "12-hour time", "written with the AM/PM text of the report culture");
                format.Append(" tt");
            }
            return format.ToString();
        }

        private static void Append(StringBuilder format, string separator, string part)
        {
            if (format.Length > 0) format.Append(Literal(separator.Length > 0 ? separator : ":"));
            format.Append(part);
        }

        /// <summary>Literal text in a format string: separators that print as they are, else quoted.</summary>
        private static string Literal(string text) =>
            text.All(c => c == '.' || c == ' ' || c == '-' || c == ',' || c == ':') ? text : "'" + text.Replace("'", "") + "'";
    }
}
