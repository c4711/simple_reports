using System;
using System.Globalization;
using SimpleReports.Data;

namespace SimpleReports.Formatting
{
    /// <summary>
    /// Value → display text (spec §3.6). Formats use .NET custom syntax. Doubles are formatted
    /// through <c>decimal</c> so net48 and net8+ give the same text (AD29).
    /// </summary>
    public sealed class ValueFormatter
    {
        public const string DefaultNumberFormat = "#,##0.00";

        private readonly CultureInfo _culture;

        public ValueFormatter(CultureInfo culture)
        {
            _culture = culture;
        }

        public CultureInfo Culture => _culture;

        public string Format(Value value, string? format)
        {
            switch (value.Kind)
            {
                case ValueKind.Null:
                    return "";
                case ValueKind.String:
                    return value.AsString;
                case ValueKind.Number:
                    return FormatNumber(value.AsNumber, format);
                case ValueKind.Currency:
                    return value.AsCurrency.ToString(format ?? DefaultNumberFormat, _culture);
                case ValueKind.Boolean:
                    return value.AsBoolean ? "True" : "False";
                case ValueKind.Date:
                    return value.AsDateTime.ToString(format ?? _culture.DateTimeFormat.ShortDatePattern, _culture);
                case ValueKind.DateTime:
                    return value.AsDateTime.ToString(
                        format ?? _culture.DateTimeFormat.ShortDatePattern + "  " + _culture.DateTimeFormat.LongTimePattern, _culture);
                case ValueKind.Time:
                    return new DateTime(1899, 12, 30).Add(value.AsTime).ToString(format ?? _culture.DateTimeFormat.LongTimePattern, _culture);
                default:
                    throw new ArgumentOutOfRangeException(nameof(value));
            }
        }

        private string FormatNumber(double number, string? format)
        {
            if (double.IsNaN(number)) return "NaN";
            if (double.IsPositiveInfinity(number)) return "Infinity";
            if (double.IsNegativeInfinity(number)) return "-Infinity";
            if (Math.Abs(number) >= 7.9e28) return number < 0 ? "-Overflow" : "Overflow";
            decimal d = (decimal)number; // 15 significant digits on every runtime (AD29)
            string text = d.ToString(format ?? DefaultNumberFormat, _culture);
            return text;
        }
    }
}
