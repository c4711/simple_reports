using System;
using System.Globalization;

namespace SimpleReports.Definition
{
    /// <summary>Length parsing (spec §3.1, Q5): mm, cm, in, pt, tw; no suffix = pt.</summary>
    internal static class Units
    {
        public static bool TryParseLength(string text, out double pt)
        {
            pt = 0;
            string s = text.Trim();
            double factor = 1;
            string number = s;
            if (s.EndsWith("mm", StringComparison.Ordinal)) { factor = 72.0 / 25.4; number = s.Substring(0, s.Length - 2); }
            else if (s.EndsWith("cm", StringComparison.Ordinal)) { factor = 72.0 / 2.54; number = s.Substring(0, s.Length - 2); }
            else if (s.EndsWith("in", StringComparison.Ordinal)) { factor = 72.0; number = s.Substring(0, s.Length - 2); }
            else if (s.EndsWith("pt", StringComparison.Ordinal)) { number = s.Substring(0, s.Length - 2); }
            else if (s.EndsWith("tw", StringComparison.Ordinal)) { factor = 1.0 / 20; number = s.Substring(0, s.Length - 2); }

            if (!double.TryParse(number, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double value))
                return false;
            if (double.IsNaN(value) || double.IsInfinity(value))
                return false;
            double scaled = value * factor;
            if (double.IsNaN(scaled) || double.IsInfinity(scaled) || Math.Abs(scaled) > 1e12)
                return false;
            pt = Points.Round(scaled);
            return true;
        }
    }

    /// <summary>Rounding of positions to 0.01 pt, identical on every runtime (AD29: through decimal).</summary>
    internal static class Points
    {
        public static double Round(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || Math.Abs(value) > 1e27) return value;
            return (double)Math.Round((decimal)value, 2, MidpointRounding.AwayFromZero);
        }
    }
}
