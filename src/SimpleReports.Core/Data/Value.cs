using System;
using System.Globalization;

namespace SimpleReports.Data
{
    public enum ValueKind : byte
    {
        Null,
        Number,
        Currency,
        String,
        Boolean,
        Date,
        DateTime,
        Time,
    }

    /// <summary>
    /// A formula value (architecture §5.2): a type tag with inline storage. Number is <c>double</c>,
    /// currency is <c>decimal</c>; dates, date-times and times are stored as ticks.
    /// </summary>
    public readonly struct Value
    {
        private readonly double _number;
        private readonly decimal _currency;
        private readonly long _ticks;
        private readonly string? _text;
        private readonly bool _flag;

        private Value(ValueKind kind, double number, decimal currency, long ticks, string? text, bool flag)
        {
            Kind = kind;
            _number = number;
            _currency = currency;
            _ticks = ticks;
            _text = text;
            _flag = flag;
        }

        public ValueKind Kind { get; }

        public bool IsNull => Kind == ValueKind.Null;

        public static Value Null => default;

        public static Value FromNumber(double value) => new Value(ValueKind.Number, value, 0m, 0, null, false);

        public static Value FromCurrency(decimal value) => new Value(ValueKind.Currency, 0, value, 0, null, false);

        public static Value FromString(string value) => new Value(ValueKind.String, 0, 0m, 0, value, false);

        public static Value FromBoolean(bool value) => new Value(ValueKind.Boolean, 0, 0m, 0, null, value);

        /// <summary>A date; the time part is dropped.</summary>
        public static Value FromDate(DateTime value) => new Value(ValueKind.Date, 0, 0m, value.Date.Ticks, null, false);

        /// <summary>A date-time at second resolution, as Crystal keeps it (K8, K10).</summary>
        public static Value FromDateTime(DateTime value) =>
            new Value(ValueKind.DateTime, 0, 0m, value.Ticks - value.Ticks % TimeSpan.TicksPerSecond, null, false);

        public static Value FromTime(TimeSpan value) =>
            new Value(ValueKind.Time, 0, 0m, value.Ticks - value.Ticks % TimeSpan.TicksPerSecond, null, false);

        public bool IsNumeric => Kind == ValueKind.Number || Kind == ValueKind.Currency;

        public double AsNumber => Kind == ValueKind.Currency ? (double)_currency : _number;

        public decimal AsCurrency => Kind == ValueKind.Currency ? _currency : (decimal)_number;

        public string AsString => _text ?? "";

        public bool AsBoolean => _flag;

        public DateTime AsDateTime => new DateTime(_ticks);

        public TimeSpan AsTime => new TimeSpan(_ticks);

        /// <summary>Converts a host or database value to a value of the given field type. DBNull and null give Null.</summary>
        public static Value FromObject(object? value, FieldType type)
        {
            if (value == null || value is DBNull) return Null;
            switch (type)
            {
                case FieldType.String:
                    return FromString(value is string s ? s : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "");
                case FieldType.Number:
                    return FromNumber(Convert.ToDouble(value, CultureInfo.InvariantCulture));
                case FieldType.Currency:
                    return FromCurrency(Convert.ToDecimal(value, CultureInfo.InvariantCulture));
                case FieldType.Boolean:
                    return FromBoolean(Convert.ToBoolean(value, CultureInfo.InvariantCulture));
                case FieldType.Date:
                    return FromDate(ToDateTime(value));
                case FieldType.DateTime:
                    return FromDateTime(ToDateTime(value));
                case FieldType.Time:
                    return FromTime(value is TimeSpan ts ? ts : ToDateTime(value).TimeOfDay);
                default:
                    throw new ArgumentOutOfRangeException(nameof(type));
            }
        }

        /// <summary>The value as a CLR object (for database parameters): string, double, decimal, bool, DateTime or TimeSpan.</summary>
        public object? ToObject()
        {
            switch (Kind)
            {
                case ValueKind.Number: return _number;
                case ValueKind.Currency: return _currency;
                case ValueKind.String: return _text;
                case ValueKind.Boolean: return _flag;
                case ValueKind.Date:
                case ValueKind.DateTime: return new DateTime(_ticks);
                case ValueKind.Time: return new TimeSpan(_ticks);
                default: return null;
            }
        }

        private static DateTime ToDateTime(object value)
        {
            if (value is DateTime dt) return dt;
            if (value is DateTimeOffset dto) return dto.DateTime;
            return Convert.ToDateTime(value, CultureInfo.InvariantCulture);
        }
    }
}
