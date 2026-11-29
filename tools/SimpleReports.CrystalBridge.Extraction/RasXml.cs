using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace SimpleReports.CrystalBridge
{
    /// <summary>Reading helpers for Crystal's XML serialization of the RAS object model (check K7).</summary>
    public static class RasXml
    {
        public static readonly XNamespace Ns = "http://www.crystaldecisions.com/report";
        private static readonly XName Nil = XName.Get("nil", "http://www.w3.org/2001/XMLSchema-instance");
        private static readonly XName TypeAttribute = XName.Get("type", "http://www.w3.org/2001/XMLSchema-instance");

        /// <summary>The RAS class of a node without its prefix, e.g. FieldObject; "" when the node has none.</summary>
        public static string Kind(this XElement? e)
        {
            string type = (string?)e?.Attribute(TypeAttribute) ?? "";
            int dot = type.IndexOf('.');
            return dot < 0 ? type : type.Substring(dot + 1);
        }

        public static XElement? Child(this XElement? e, string name) => e?.Element(Ns + name);

        /// <summary>The text of a child element; "" when it is missing or nil.</summary>
        public static string Text(this XElement? e, string name)
        {
            XElement? c = e.Child(name);
            return c == null || (string?)c.Attribute(Nil) == "true" ? "" : c.Value;
        }

        public static bool Flag(this XElement? e, string name) => e.Text(name) == "true";

        public static int Int(this XElement? e, string name) =>
            int.TryParse(e.Text(name), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int v) ? v : 0;

        public static IEnumerable<XElement> Children(this XElement? e, string name) =>
            e.Child(name)?.Elements() ?? Enumerable.Empty<XElement>();

        public static IEnumerable<XElement> All(this XElement? e, string name) =>
            e?.Descendants(Ns + name) ?? Enumerable.Empty<XElement>();

        /// <summary>An enumeration value without its "crs:" prefix.</summary>
        public static string Enum(this XElement? e, string name)
        {
            string v = e.Text(name);
            return v.StartsWith("crs:", StringComparison.Ordinal) ? v.Substring(4) : v;
        }

        /// <summary>The conditional formulas below a format node: slot name and formula text.</summary>
        public static IEnumerable<KeyValuePair<string, string>> Conditions(this XElement? format)
        {
            foreach (XElement f in format.Child("ConditionFormulas")?.Elements(Ns + "Formula") ?? Enumerable.Empty<XElement>())
                yield return new KeyValuePair<string, string>(f.Text("ID"), f.Child("Value").Text("Text"));
        }
    }

    /// <summary>Units, colors and types of the RAS model.</summary>
    public static class RasUnits
    {
        /// <summary>Twips as a length in pt (1 pt = 20 twips, exact).</summary>
        public static string Pt(int twips) => (twips / 20m).ToString("0.##", CultureInfo.InvariantCulture);

        /// <summary>A COLORREF (0x00BBGGRR) as #RRGGBB; null for "no color" (-1).</summary>
        public static string? Color(string value)
        {
            if (!long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long v)) return null;
            if (v < 0 || v > 0xFFFFFF) return null;
            return "#" + (v & 255).ToString("X2", CultureInfo.InvariantCulture) + ((v >> 8) & 255).ToString("X2", CultureInfo.InvariantCulture)
                + ((v >> 16) & 255).ToString("X2", CultureInfo.InvariantCulture);
        }

        /// <summary>A font size: RAS stores 1/10000 pt.</summary>
        public static string FontSize(XElement? font) => (font.Int("Size.Low") / 10000m).ToString("0.##", CultureInfo.InvariantCulture) + "pt";

        /// <summary>The value type of a RAS field type; null for types the engine has no value for (pictures, unknown).</summary>
        public static string? ValueType(string ras)
        {
            switch (ras)
            {
                case "xsd:string":
                case "persistentMemo":
                case "transientMemo":
                    return "string";
                case "xsd:decimal":
                case "xsd:double":
                case "xsd:float":
                    return "number";
                case "currency":
                case "xsd:currency":
                    return "currency";
                case "xsd:boolean": return "boolean";
                case "xsd:date": return "date";
                case "xsd:dateTime": return "datetime";
                case "xsd:time": return "time";
                default: return IsInteger(ras) ? "number" : null;
            }
        }

        /// <summary>Crystal shows whole-number fields without decimals by default (K8, S3).</summary>
        public static bool IsInteger(string ras)
        {
            switch (ras)
            {
                case "xsd:long":
                case "xsd:int":
                case "xsd:short":
                case "xsd:byte":
                case "xsd:unsignedLong":
                case "xsd:unsignedInt":
                case "xsd:unsignedShort":
                case "xsd:unsignedByte":
                    return true;
                default: return false;
            }
        }
    }
}
