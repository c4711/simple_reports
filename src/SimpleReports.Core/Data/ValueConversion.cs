using System;
using System.Globalization;

namespace SimpleReports.Data
{
    /// <summary>A JSON number, kept as its text so it converts exactly to a double or to a decimal (AD5).</summary>
    internal sealed class JsonNumber
    {
        public JsonNumber(string text) { Text = text; }

        public string Text { get; }

        public override string ToString() => Text;
    }

    /// <summary>
    /// Converts a value supplied by the host (ADO.NET, objects, JSON, CSV) to the type of the field the report
    /// declares in <c>&lt;Data&gt;</c> (architecture §6.1). Text is parsed with the invariant culture: numbers with a
    /// point, dates as ISO 8601 (<c>2026-01-31</c>, <c>2026-01-31T13:05:09</c>), times as <c>13:05:09</c>, booleans as
    /// <c>true</c>/<c>false</c> or <c>1</c>/<c>0</c>. As in Crystal, strings lose their trailing blanks on read and
    /// date-times keep second resolution (K8, K10); a Date field drops the time (AD32).
    /// </summary>
    internal static class ValueConversion
    {
        private static readonly string[] DateTimeFormats =
        {
            "yyyy-MM-dd",
            "yyyy-MM-dd'T'HH:mm",
            "yyyy-MM-dd'T'HH:mm:ss",
            "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF",
            "yyyy-MM-dd HH:mm",
            "yyyy-MM-dd HH:mm:ss",
            "yyyy-MM-dd HH:mm:ss.FFFFFFF",
        };

        private static readonly string[] TimeFormats = { @"hh\:mm", @"hh\:mm\:ss", @"hh\:mm\:ss\.FFFFFFF" };

        /// <summary>Converts <paramref name="raw"/>; null and DBNull give null. Throws <see cref="FormatException"/> with a short reason.</summary>
        public static Value Convert(object? raw, FieldType type)
        {
            if (raw == null || raw is DBNull) return Value.Null;
            if (raw is Value v)
            {
                if (v.IsNull) return Value.Null;
                if (v.Kind == KindOf(type)) return type == FieldType.String ? Value.FromString(v.AsString.TrimEnd(' ')) : v;
                raw = v.ToObject()!;
            }

            switch (type)
            {
                case FieldType.String:
                    return Value.FromString(Text(raw).TrimEnd(' '));
                case FieldType.Number:
                    return Value.FromNumber(ToDouble(raw));
                case FieldType.Currency:
                    return Value.FromCurrency(ToDecimal(raw));
                case FieldType.Boolean:
                    return Value.FromBoolean(ToBoolean(raw));
                case FieldType.Date:
                    return Value.FromDate(ToDateTime(raw));
                case FieldType.DateTime:
                    return Value.FromDateTime(ToDateTime(raw));
                case FieldType.Time:
                    return Value.FromTime(ToTime(raw));
                default:
                    throw new ArgumentOutOfRangeException(nameof(type));
            }
        }

        /// <summary>A short description of a raw value for messages.</summary>
        public static string Describe(object? raw)
        {
            if (raw == null || raw is DBNull) return "null";
            if (raw is string s) return "\"" + (s.Length > 40 ? s.Substring(0, 40) + "…" : s) + "\"";
            if (raw is Value v) return FilterNode.Literal(v);
            return Text(raw) + " (" + raw.GetType().Name + ")";
        }

        private static ValueKind KindOf(FieldType type)
        {
            switch (type)
            {
                case FieldType.String: return ValueKind.String;
                case FieldType.Number: return ValueKind.Number;
                case FieldType.Currency: return ValueKind.Currency;
                case FieldType.Boolean: return ValueKind.Boolean;
                case FieldType.Date: return ValueKind.Date;
                case FieldType.DateTime: return ValueKind.DateTime;
                default: return ValueKind.Time;
            }
        }

        private static string Text(object raw)
        {
            switch (raw)
            {
                case string s: return s;
                case JsonNumber n: return n.Text;
                case double d: return FilterNode.Literal(Value.FromNumber(d));
                case float f: return FilterNode.Literal(Value.FromNumber(f));
                case bool b: return b ? "true" : "false";
                case DateTime dt: return dt.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);
                case IFormattable formattable: return formattable.ToString(null, CultureInfo.InvariantCulture);
                default: return raw.ToString() ?? "";
            }
        }

        private static bool IsNumeric(object raw) =>
            raw is double || raw is float || raw is decimal || raw is int || raw is long || raw is short || raw is byte
            || raw is sbyte || raw is uint || raw is ulong || raw is ushort;

        private static double ToDouble(object raw)
        {
            if (raw is decimal m) return (double)m;
            if (IsNumeric(raw)) return System.Convert.ToDouble(raw, CultureInfo.InvariantCulture);
            if (raw is string || raw is JsonNumber)
            {
                if (double.TryParse(Text(raw).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) && !double.IsInfinity(d)) return d;
                throw new FormatException("not a number");
            }
            throw new FormatException("not a number");
        }

        private static decimal ToDecimal(object raw)
        {
            if (raw is decimal m) return m;
            if (raw is double || raw is float)
            {
                double d = System.Convert.ToDouble(raw, CultureInfo.InvariantCulture);
                if (double.IsNaN(d) || Math.Abs(d) >= 7.9e28) throw new FormatException("out of the currency range");
                return System.Convert.ToDecimal(d);
            }
            if (IsNumeric(raw)) return System.Convert.ToDecimal(raw, CultureInfo.InvariantCulture);
            if (raw is string || raw is JsonNumber)
            {
                if (decimal.TryParse(Text(raw).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out decimal d)) return d;
                throw new FormatException("not a currency value");
            }
            throw new FormatException("not a currency value");
        }

        private static bool ToBoolean(object raw)
        {
            if (raw is bool b) return b;
            if (IsNumeric(raw)) return ToDouble(raw) != 0;
            if (raw is string s)
            {
                switch (s.Trim().ToLowerInvariant())
                {
                    case "true":
                    case "1":
                        return true;
                    case "false":
                    case "0":
                        return false;
                }
            }
            if (raw is JsonNumber) return ToDouble(raw) != 0;
            throw new FormatException("not a boolean (true/false, 1/0)");
        }

        private static DateTime ToDateTime(object raw)
        {
            if (raw is DateTime dt) return dt;
            if (raw is DateTimeOffset dto) return dto.DateTime;
            if (raw is string s && DateTime.TryParseExact(s.Trim(), DateTimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsed))
                return parsed;
            throw new FormatException("not a date (yyyy-MM-dd or yyyy-MM-ddTHH:mm:ss)");
        }

        private static TimeSpan ToTime(object raw)
        {
            if (raw is TimeSpan ts) return ts;
            if (raw is DateTime dt) return dt.TimeOfDay;
            if (raw is string s && TimeSpan.TryParseExact(s.Trim(), TimeFormats, CultureInfo.InvariantCulture, out TimeSpan parsed)
                && parsed >= TimeSpan.Zero && parsed < TimeSpan.FromDays(1))
                return parsed;
            throw new FormatException("not a time (HH:mm:ss)");
        }
    }
}
