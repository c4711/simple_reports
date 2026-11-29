using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace SimpleReports.CrystalBridge
{
    /// <summary>
    /// Counts which Crystal features the reports of a corpus use (spec §12, T-CB-01): per feature the reports that use it and
    /// how often it occurs. The result holds no names from the reports except field formats, fonts and function names.
    /// </summary>
    public sealed class Inventory
    {
        private sealed class Feature
        {
            public readonly HashSet<string> Reports = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public int Occurrences;
        }

        private readonly SortedDictionary<string, Feature> _features = new SortedDictionary<string, Feature>(StringComparer.Ordinal);
        private int _reports, _subreports, _objects, _maxObjects;

        public int Reports => _reports;

        /// <summary>The number of reports that use a feature; 0 for an unknown one.</summary>
        public int ReportsWith(string feature) => _features.TryGetValue(feature, out Feature? f) ? f.Reports.Count : 0;

        public int OccurrencesOf(string feature) => _features.TryGetValue(feature, out Feature? f) ? f.Occurrences : 0;

        public void Add(ReportDump dump, string name)
        {
            _reports++;
            int objects = 0;
            foreach (ReportPart part in dump.Parts)
            {
                if (part != dump.Main)
                {
                    _subreports++;
                    Use(name, "subreport");
                }
                objects += part.ReportDefinition.All("ReportObject").Count();
                Data(name, part);
                Definitions(name, part);
                Layout(name, part);
            }
            _objects += objects;
            _maxObjects = Math.Max(_maxObjects, objects);

            Use(name, "page: " + dump.PrintOptions.Text("PaperSize") + " " + dump.PrintOptions.Text("PaperOrientation"));
            XElement ro = dump.ReportOptions;
            Use(name, "option: date-time conversion " + ro.Text("ConvertDateTimeType"));
            foreach (string option in new[] { "ConvertNullFieldToDefault", "ConvertOtherNullsToDefault", "EnableUseCaseInsensitiveSQLData", "EnableSelectDistinctRecords" })
                if (ro.Flag(option)) Use(name, "option: " + option);
        }

        private void Use(string report, string feature, int times = 1)
        {
            if (!_features.TryGetValue(feature, out Feature? f)) _features.Add(feature, f = new Feature());
            f.Reports.Add(report);
            f.Occurrences += times;
        }

        private void Data(string name, ReportPart part)
        {
            int tables = part.Database.All("Table").Count();
            if (tables > 1) Use(name, "data: several tables");
            foreach (XElement t in part.Database.All("Table"))
                foreach (XElement p in t.All("Property").Where(p => p.Text("Name") == "QE_DatabaseType")) Use(name, "data: source " + p.Text("Value"));
            foreach (XElement l in part.Database.All("TableLink")) Use(name, "data: link " + l.Text("JoinType"));
            if (part.Links != null)
                foreach (XElement l in part.Links.All("Link"))
                {
                    string field = l.Text("MainReportFieldName");
                    Use(name, "subreport link: " + (field.StartsWith("{@", StringComparison.Ordinal) ? "formula" : field.StartsWith("{", StringComparison.Ordinal) ? "field" : "summary"));
                }
        }

        private void Definitions(string name, ReportPart part)
        {
            XElement d = part.DataDefinition;
            foreach (XElement f in d.Children("FormulaFields"))
            {
                Use(name, "formula");
                Formula(name, f.Text("Text"));
                if (f.Text("Syntax") != "Crystal") Use(name, "formula: syntax " + f.Text("Syntax"));
            }
            string selection = d.Child("RecordFilter").Text("FreeEditingText");
            if (!FormulaText.IsBlank(selection))
            {
                Use(name, "record selection");
                Formula(name, selection);
            }
            if (!FormulaText.IsBlank(d.Child("GroupFilter").Text("FreeEditingText"))) Use(name, "group selection");
            foreach (XElement g in d.Children("Groups"))
            {
                Use(name, "group");
                string condition = g.Child("Options").Text("DateCondition");
                if (condition.Length > 0) Use(name, "group: date condition " + condition);
            }
            int groups = d.Children("Groups").Count();
            if (groups > 0) Use(name, "group levels: " + groups.ToString(CultureInfo.InvariantCulture));
            foreach (XElement s in d.Children("Sorts").Where(s => s.Text("Direction") == "DescendingOrder")) Use(name, "sort: descending");
            foreach (XElement r in d.Children("RunningTotalFields")) Use(name, "running total: " + r.Text("Operation"));
            foreach (XElement p in d.Children("ParameterFields"))
            {
                if (p.Text("Name").StartsWith("Pm-", StringComparison.Ordinal)) continue;   // a subreport link
                Use(name, "parameter: " + p.Text("Type"));
                if (p.Flag("AllowMultiValue")) Use(name, "parameter: multi-value");
            }
        }

        private void Formula(string name, string text)
        {
            List<Token> tokens = FormulaText.Tokens(text).Where(t => t.Kind != TokenKind.Comment).ToList();
            for (int i = 0; i + 1 < tokens.Count; i++)
            {
                if (tokens[i].Kind != TokenKind.Word || tokens[i + 1].Text != "(") continue;
                string word = tokens[i].Text.ToLowerInvariant();
                if (word != "if" && word != "and" && word != "or" && word != "not" && word != "in" && word != "then" && word != "else" && word != "mod") Use(name, "function: " + word);
            }
            foreach (string word in tokens.Where(t => t.Kind == TokenKind.Word).Select(t => t.Text.ToLowerInvariant()).Distinct())
                switch (word)
                {
                    case "whileprintingrecords":
                    case "shared":
                    case "global":
                    case "numbervar":
                    case "stringvar":
                    case "datevar":
                    case "booleanvar":
                    case "currencyvar":
                        Use(name, "formula: variable or evaluation time (" + word + ")");
                        break;
                }
        }

        private void Layout(string name, ReportPart part)
        {
            foreach (XElement area in part.ReportDefinition.All("Area"))
            {
                string kind = area.Enum("AreaPairType") + (area.Enum("AreaPairType") == "Details" ? "" : area.Enum("AreaType"));
                XElement? af = area.Child("Format");
                if (area.Kind() == "MultiColumnArea") Use(name, "area: several columns");
                foreach (string flag in new[] { "Hide", "Suppress", "KeepTogether", "PrintAtBottomOfPage", "NewPageBefore", "NewPageAfter", "ResetPageNumberAfter" })
                    if (af.Flag(flag)) Use(name, "area: " + flag + " " + kind);
                if (kind == "GroupHeader" && af.Flag("RepeatGroupHeader")) Use(name, "group: repeat header");
                if (kind == "GroupHeader" && af.Flag("KeepGroupTogether")) Use(name, "group: keep together");
                Conditions(name, "area", af);
                List<XElement> sections = area.All("Section").ToList();
                if (sections.Count > 1) Use(name, "several sections: " + kind);
                foreach (XElement s in sections)
                {
                    XElement? sf = s.Child("Format");
                    foreach (string flag in new[] { "Suppress", "SuppressIfBlank", "KeepTogether", "NewPageBefore", "NewPageAfter", "ResetPageNumberAfter", "PrintAtBottomOfPage", "UnderlaySection" })
                        if (sf.Flag(flag)) Use(name, "section: " + flag);
                    Conditions(name, "section", sf);
                    foreach (XElement o in s.All("ReportObject")) Object(name, o, s.Text("Name"));
                }
            }
        }

        private void Conditions(string name, string where, XElement? format)
        {
            foreach (KeyValuePair<string, string> c in format.Conditions())
            {
                if (FormulaText.IsBlank(c.Value)) continue;
                Use(name, "conditional formula");
                Use(name, "conditional " + where + ": " + c.Key);
                Formula(name, c.Value);
            }
        }

        private void Object(string name, XElement o, string section)
        {
            Use(name, "object: " + o.Kind());
            XElement? f = o.Child("ObjectFormat");
            if (f.Flag("CanGrow")) Use(name, "object: can grow");
            if (f.Text("HorizontalAlignment") == "Justified") Use(name, "object: justified");
            Conditions(name, "object", f);
            Conditions(name, "font", o.Child("FontColor"));
            Conditions(name, "border", o.Child("Border"));
            foreach (XElement format in o.Child("FieldFormat")?.Elements() ?? Enumerable.Empty<XElement>()) Conditions(name, "field", format);
            string end = o.Text("EndSectionName");
            if (end.Length > 0 && end != section) Use(name, "object: " + o.Kind() + " spans sections");
            foreach (XElement font in new[] { o.Child("FontColor") }.Concat(o.All("Element").Select(e => e.Child("FontColor"))).Select(x => x.Child("Font")!).Where(x => x != null))
                Use(name, "font: " + font.Text("Name"));
            if (o.All("Element").Any(e => e.Kind() != "ParagraphTextElement")) Use(name, "text: embedded field");
            if (o.Kind() != "FieldObject") return;
            string source = o.Text("DataSource").Trim().Trim('{', '}');
            if (source.IndexOfAny(new[] { '.', '@', '?', '#', '(' }) < 0) Use(name, "special field: " + source);
            int call = source.IndexOf('(');
            if (call > 0) Use(name, "summary: " + source.Substring(0, call).Trim());
            XElement? ff = o.Child("FieldFormat");
            if (ff.Child("CommonFormat").Flag("SuppressIfDuplicated")) Use(name, "field: suppress if duplicated");
            XElement? n = ff.Child("NumericFormat");
            if (RasUnits.ValueType(o.Text("FieldValueType")) == "number" && n != null)
            {
                if (ff.Child("CommonFormat").Text("UseSystemDefault") != "false") Use(name, "number: system default format");
                else
                {
                    if (n.Flag("SuppressIfZero")) Use(name, "number: suppress if zero");
                    if (n.Text("NegativeFormat") == "NotNegative") Use(name, "number: no minus sign");
                    if (n.HasElements && !n.Flag("UseLeadZero")) Use(name, "number: no leading zero");
                }
            }
        }

        /// <summary>A tab-separated table: feature, reports, occurrences.</summary>
        public string ToText()
        {
            CultureInfo inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.Append("reports\t").Append(_reports.ToString(inv)).Append("\t\n");
            sb.Append("subreports\t").Append(_subreports.ToString(inv)).Append("\t\n");
            sb.Append("objects per report, average\t").Append((_reports == 0 ? 0 : (double)_objects / _reports).ToString("0.0", inv)).Append("\t\n");
            sb.Append("objects per report, maximum\t").Append(_maxObjects.ToString(inv)).Append("\t\n");
            sb.Append("\nfeature\treports\toccurrences\n");
            foreach (KeyValuePair<string, Feature> f in _features)
                sb.Append(f.Key).Append('\t').Append(f.Value.Reports.Count.ToString(inv)).Append('\t').Append(f.Value.Occurrences.ToString(inv)).Append('\n');
            return sb.ToString();
        }
    }
}
