using System;
using System.Collections.Generic;
using System.Globalization;

namespace SimpleReports.Data
{
    /// <summary>
    /// Crystal's equality of values (K8) with a matching hash code, for link and partition values: numbers and currency by
    /// value; strings through the culture's collation with trailing blanks ignored, under the report's case option; a date
    /// and a date-time by the day. Values of kinds that cannot be compared, and nulls, are never equal. Immutable.
    /// </summary>
    public sealed class ValueEquality : IEqualityComparer<Value[]>
    {
        /// <summary>Invariant culture, case-sensitive: the default of a request that was not built from a report.</summary>
        public static readonly ValueEquality Invariant = new ValueEquality(CultureInfo.InvariantCulture, false);

        private readonly CompareInfo _compare;
        private readonly CompareOptions _options;

        public ValueEquality(CultureInfo culture, bool caseInsensitiveStrings)
        {
            if (culture == null) throw new ArgumentNullException(nameof(culture));
            _compare = culture.CompareInfo;
            _options = caseInsensitiveStrings ? CompareOptions.IgnoreCase : CompareOptions.None;
            CaseInsensitiveStrings = caseInsensitiveStrings;
        }

        /// <summary>Report option "Database Server is Case-Insensitive" (AD32).</summary>
        public bool CaseInsensitiveStrings { get; }

        /// <summary>Whether two values of these kinds can be compared at all.</summary>
        internal static bool Comparable(ValueKind a, ValueKind b) => a != ValueKind.Null && Family(a) == Family(b);

        private static ValueKind Family(ValueKind kind) =>
            kind == ValueKind.Currency ? ValueKind.Number : kind == ValueKind.Date ? ValueKind.DateTime : kind;

        public bool Equals(Value a, Value b)
        {
            if (!Comparable(a.Kind, b.Kind)) return false;
            switch (a.Kind)
            {
                case ValueKind.Number:
                case ValueKind.Currency:
                    if (a.Kind == ValueKind.Number && b.Kind == ValueKind.Number) return a.AsNumber.CompareTo(b.AsNumber) == 0;
                    return FitsCurrency(a) && FitsCurrency(b) && a.AsCurrency == b.AsCurrency;
                case ValueKind.String:
                    return _compare.Compare(a.AsString.TrimEnd(' '), b.AsString.TrimEnd(' '), _options) == 0;
                case ValueKind.Date:
                case ValueKind.DateTime:
                    return a.Kind == ValueKind.DateTime && b.Kind == ValueKind.DateTime
                        ? a.AsDateTime == b.AsDateTime
                        : a.AsDateTime.Date == b.AsDateTime.Date;
                case ValueKind.Boolean:
                    return a.AsBoolean == b.AsBoolean;
                default:
                    return a.AsTime == b.AsTime;
            }
        }

        public int GetHashCode(Value value)
        {
            switch (value.Kind)
            {
                case ValueKind.Number:
                case ValueKind.Currency:
                    // Number = Currency compares as decimal; Number = Number as double, which maps to one decimal.
                    return FitsCurrency(value) ? value.AsCurrency.GetHashCode() : value.AsNumber.GetHashCode();
                case ValueKind.String:
                    {
                        byte[] key = _compare.GetSortKey(value.AsString.TrimEnd(' '), _options).KeyData;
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

        private static bool FitsCurrency(Value value) =>
            value.Kind == ValueKind.Currency || (!double.IsNaN(value.AsNumber) && Math.Abs(value.AsNumber) < 7.9e28);

        // ------------------------------------------------------------------ tuples

        public bool Equals(Value[]? x, Value[]? y)
        {
            if (x == null || y == null || x.Length != y.Length) return false;
            for (int i = 0; i < x.Length; i++)
                if (!Equals(x[i], y[i])) return false;
            return true;
        }

        public int GetHashCode(Value[] obj)
        {
            unchecked
            {
                int hash = 17;
                foreach (Value v in obj) hash = hash * 31 + GetHashCode(v);
                return hash;
            }
        }
    }
}
