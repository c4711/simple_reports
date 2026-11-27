using System;
using System.Globalization;
using SimpleReports.Data;

namespace SimpleReports.Formatting
{
    /// <summary>
    /// Value → display text of a Field element (spec §3.6). Without a format the value shows in Crystal's default
    /// display (<see cref="CrystalText.Default"/>, Q32); a format uses .NET custom syntax. Doubles are formatted
    /// through <c>decimal</c> so net48 and net10 give the same text (AD29).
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
            if (format == null) return CrystalText.Default(value, _culture);
            switch (value.Kind)
            {
                case ValueKind.Null:
                    return "";
                case ValueKind.String:
                    return value.AsString;
                case ValueKind.Number:
                    return FormatNumber(value.AsNumber, format);
                case ValueKind.Currency:
                    return value.AsCurrency.ToString(format, _culture);
                case ValueKind.Boolean:
                    return FormatBoolean(value.AsBoolean, format);
                case ValueKind.Date:
                case ValueKind.DateTime:
                    return value.AsDateTime.ToString(format, _culture);
                case ValueKind.Time:
                    return new DateTime(1899, 12, 30).Add(value.AsTime).ToString(format, _culture);
                default:
                    throw new ArgumentOutOfRangeException(nameof(value));
            }
        }

        /// <summary>
        /// A boolean format is the text for true and the text for false, separated by a semicolon: Yes;No, Y;N, 1;0,
        /// X; (spec §3.6). A format without a semicolon shows the default words.
        /// </summary>
        private string FormatBoolean(bool value, string format)
        {
            int separator = format.IndexOf(';');
            if (separator < 0) return CrystalText.Boolean(value, _culture);
            return value ? format.Substring(0, separator) : format.Substring(separator + 1);
        }

        private string FormatNumber(double number, string format)
        {
            if (double.IsNaN(number)) return "NaN";
            if (double.IsPositiveInfinity(number)) return "Infinity";
            if (double.IsNegativeInfinity(number)) return "-Infinity";
            if (Math.Abs(number) >= 7.9e28) return number < 0 ? "-Overflow" : "Overflow";
            decimal d = (decimal)number; // 15 significant digits on every runtime (AD29)
            return d.ToString(format, _culture);
        }
    }
}
