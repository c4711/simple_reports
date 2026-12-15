using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace SimpleReports.CrystalBridge
{
    /// <summary>What the converter needs besides the dump.</summary>
    public sealed class ConversionOptions
    {
        /// <summary>Unique keys per table, for the sort key warning (spec Q38); null when no database is at hand.</summary>
        public ITableKeys? Keys { get; set; }

        /// <summary>The dump was made with Crystal's SQL; where it is missing, the log says so.</summary>
        public bool ExpectSql { get; set; }

        /// <summary>
        /// What Crystal printed in a run without records (AD46): false when it printed nothing, which only "Suppress Printing If
        /// No Records" explains; null when the run was not made or failed. RAS does not show the setting itself.
        /// </summary>
        public bool? PrintsWithoutRecords { get; set; }

        /// <summary>The extracted picture files by "part/object", e.g. "main/Picture1".</summary>
        public IDictionary<string, string> Pictures { get; } = new Dictionary<string, string>(StringComparer.Ordinal);
    }

    public sealed class Conversion
    {
        public Conversion(XDocument report, ConversionLog log)
        {
            Report = report;
            Log = log;
        }

        public XDocument Report { get; }
        public ConversionLog Log { get; }
    }

    /// <summary>
    /// Converts the RAS model of a Crystal report into a report definition (spec §8.2; rules from K7, K8, K15, S3 and WP13).
    /// Formulas pass through unchanged; <see cref="ConversionCheck"/> validates the result and marks what does not compile.
    /// </summary>
    public sealed class Converter
    {
        public static readonly XNamespace Ns = "urn:simplereports:v1";

        private static readonly Dictionary<string, string> SectionSlots = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["EnableSuppress"] = "suppress",
            ["EnableSuppressIfBlank"] = "suppressBlank",
            ["EnableKeepTogether"] = "keepTogether",
            ["EnableNewPageBefore"] = "newPageBefore",
            ["EnableNewPageAfter"] = "newPageAfter",
            ["EnableResetPageNumberAfter"] = "resetPageNumberAfter",
            ["EnablePrintAtBottomOfPage"] = "printAtBottomOfPage",
            ["EnableUnderlaySection"] = "underlay",
            ["BackgroundColor"] = "backColor",
        };

        private static readonly Dictionary<string, string> ObjectSlots = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["EnableSuppress"] = "suppress",
            ["Color"] = "color",
            ["Style"] = "style",
            ["Underline"] = "underline",
            ["Strikeout"] = "strike",
            ["BackgroundColor"] = "backColor",
        };

        private static readonly HashSet<string> SpecialFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "PageNumber", "TotalPageCount", "PageNofM", "PrintDate", "PrintTime", "RecordNumber",
        };

        private static readonly HashSet<string> Aggregates = new HashSet<string>(StringComparer.Ordinal) { "Sum", "Count", "Average", "Maximum", "Minimum" };

        private readonly ReportDump _dump;
        private readonly string _name;
        private readonly ConversionOptions _options;
        private readonly ConversionLog _log = new ConversionLog();

        private Converter(ReportDump dump, string name, ConversionOptions options)
        {
            _dump = dump;
            _name = name;
            _options = options;
        }

        public static Conversion Convert(ReportDump dump, string name, ConversionOptions options)
        {
            if (dump == null) throw new ArgumentNullException(nameof(dump));
            if (options == null) throw new ArgumentNullException(nameof(options));
            var c = new Converter(dump, name, options);
            return new Conversion(c.Run(), c._log);
        }

        private XDocument Run()
        {
            var report = new XElement(Ns + "Report", new XAttribute("name", _name), new XAttribute("version", "1"), Page());
            XElement? options = Options();
            if (options != null) report.Add(options);
            foreach (XElement e in Body(_dump.Main)) report.Add(e);
            return new XDocument(new XDeclaration("1.0", "utf-8", null), report);
        }

        // ------------------------------------------------------------------ page and options

        private XElement Page()
        {
            XElement po = _dump.PrintOptions;
            XElement? m = po.Child("PageMargins");
            var page = new XElement(Ns + "Page");
            string paper = po.Text("PaperSize");
            string? size = PaperName(paper);
            bool landscape = po.Text("PaperOrientation") == "Landscape";
            if (paper.Length == 0 || paper == "Default")
            {
                // K7, Q21: the hosts' only printer uses A4
                _log.Add(LogLevel.Approximated, "main", "printer default paper", "written as A4");
                size = "A4";
            }
            int contentW = po.Int("PageContentWidth");
            int contentH = po.Int("PageContentHeight");
            int totalW = contentW + m.Int("Left") + m.Int("Right");
            int totalH = contentH + m.Int("Top") + m.Int("Bottom");
            int portraitW = landscape ? totalH : totalW;
            int portraitH = landscape ? totalW : totalH;
            // WP15-3: Crystal can store a named PaperSize (e.g. PaperA4) alongside DissociatePageSizeAndPrinterPaperSize=true
            // with custom label dimensions in PageContentWidth/PageContentHeight; honor the custom size when they diverge.
            if (size != null && po.Flag("DissociatePageSizeAndPrinterPaperSize") && contentW > 0 && contentH > 0
                && !MatchesNamedPaper(size, portraitW, portraitH))
            {
                size = null;
            }
            if (size != null)
            {
                page.Add(new XAttribute("size", size));
            }
            else
            {
                page.Add(new XAttribute("width", RasUnits.Pt(portraitW)), new XAttribute("height", RasUnits.Pt(portraitH)));
                if (paper != "User" && !po.Flag("DissociatePageSizeAndPrinterPaperSize"))
                    _log.Add(LogLevel.Approximated, "main", "paper size " + paper, "written as a custom size");
            }
            page.Add(new XAttribute("orientation", landscape ? "landscape" : "portrait"));
            page.Add(new XAttribute("margins", string.Join(" ", new[] { "Top", "Right", "Bottom", "Left" }.Select(s => RasUnits.Pt(m.Int(s))))));
            return page;
        }

        private static string? PaperName(string ras)
        {
            switch (ras)
            {
                case "PaperA3": return "A3";
                case "PaperA4": return "A4";
                case "PaperA5": return "A5";
                case "PaperLetter": return "Letter";
                case "PaperLegal": return "Legal";
                case "PaperFanfoldStdGerman": return "FanfoldGerman";
                case "PaperFanfoldLegalGerman": return "FanfoldGermanLegal";
                default: return null;
            }
        }

        private static bool MatchesNamedPaper(string size, int portraitWidthTwips, int portraitHeightTwips)
        {
            int expectedW, expectedH;
            switch (size)
            {
                case "A3": expectedW = 16838; expectedH = 23811; break;
                case "A4": expectedW = 11906; expectedH = 16838; break;
                case "A5": expectedW = 8391; expectedH = 11906; break;
                case "Letter": expectedW = 12240; expectedH = 15840; break;
                case "Legal": expectedW = 12240; expectedH = 20160; break;
                case "FanfoldGerman": expectedW = 12240; expectedH = 17280; break;
                case "FanfoldGermanLegal": expectedW = 12240; expectedH = 18720; break;
                default: return false;
            }
            return Math.Abs(portraitWidthTwips - expectedW) <= 100 && Math.Abs(portraitHeightTwips - expectedH) <= 100;
        }

        private XElement? Options()
        {
            XElement ro = _dump.ReportOptions;
            var options = new XElement(Ns + "Options");
            if (ro.Flag("EnableUseCaseInsensitiveSQLData")) options.Add(new XAttribute("caseInsensitiveStrings", "true"));
            if (ro.Flag("ConvertNullFieldToDefault")) options.Add(new XAttribute("convertNullToDefault", "true"));
            if (ro.Flag("ConvertOtherNullsToDefault")) options.Add(new XAttribute("convertOtherNullsToDefault", "true"));
            if (ro.Flag("EnableSelectDistinctRecords")) _log.Add(LogLevel.Unsupported, "main", "select distinct records");
            if (_options.PrintsWithoutRecords == false)
            {
                options.Add(new XAttribute("suppressIfNoRecords", "true"));
                _log.Add(LogLevel.Approximated, "main", "suppress printing if no records", "Crystal printed nothing in a run without records (AD46)");
            }
            return options.HasAttributes ? options : null;
        }

        // ------------------------------------------------------------------ one report or subreport

        private IEnumerable<XElement> Body(ReportPart part)
        {
            var context = new PartContext(part, part.Id == "main" ? _dump.Subreports : Array.Empty<ReportPart>());
            foreach (XElement? e in new XElement?[]
            {
                Parameters(context), Data(context), Selection(context), Formulas(context), Groups(context), Sort(context), RunningTotals(context),
            })
                if (e != null) yield return e;
            CheckSortKeys(context);
            yield return Sections(context);
        }

        /// <summary>One group of a part.</summary>
        private sealed class GroupInfo
        {
            public GroupInfo(string name, XElement conditionField, XElement? options, string on)
            {
                Name = name;
                ConditionField = conditionField;
                Options = options;
                On = on;
            }

            public string Name { get; }
            public XElement ConditionField { get; }
            public XElement? Options { get; }
            public string On { get; }
        }

        private sealed class PartContext
        {
            public PartContext(ReportPart part, IReadOnlyList<ReportPart> subreports)
            {
                Part = part;
                Subreports = subreports;
                int i = 0;
                foreach (XElement g in part.DataDefinition.Children("Groups"))
                {
                    XElement? field = g.Child("ConditionField");
                    if (field == null) continue;
                    i++;
                    Groups.Add(new GroupInfo("G" + i.ToString(CultureInfo.InvariantCulture), field, g.Child("Options"), FieldReference(field)));
                }
            }

            public ReportPart Part { get; }
            public IReadOnlyList<ReportPart> Subreports { get; }
            public List<GroupInfo> Groups { get; } = new List<GroupInfo>();

            /// <summary>Record sort keys after the group keys: reference and descending.</summary>
            public List<KeyValuePair<XElement, bool>> Sorts { get; } = new List<KeyValuePair<XElement, bool>>();

            /// <summary>The table aliases in Crystal's query; null when its SQL is not known.</summary>
            public HashSet<string>? Queried { get; set; }

            public string Id => Part.Id;
        }

        /// <summary>A RAS field node as a reference in a formula.</summary>
        private static string FieldReference(XElement field)
        {
            switch (field.Kind())
            {
                case "FormulaField": return "{@" + field.Text("Name") + "}";
                case "ParameterField": return "{?" + field.Text("Name") + "}";
                case "RunningTotalField": return "{#" + field.Text("Name") + "}";
                default: return "{" + field.Text("TableAlias") + "." + field.Text("Name") + "}";
            }
        }

        private XElement? Parameters(PartContext c)
        {
            var parameters = new XElement(Ns + "Parameters");
            foreach (XElement p in c.Part.DataDefinition.Children("ParameterFields"))
            {
                string name = p.Text("Name");
                if (p.Flag("AllowMultiValue")) _log.Add(LogLevel.Unsupported, c.Id, "multi-value parameter", name);
                string range = p.Text("ValueRangeKind");
                if (range.Length > 0 && range != "Discrete") _log.Add(LogLevel.Unsupported, c.Id, "range parameter", name);
                string type = RasUnits.ValueType(p.Text("Type")) ?? "string";
                var parameter = new XElement(Ns + "Parameter", new XAttribute("name", name), new XAttribute("type", type));
                if (p.Text("Usage").Split(',').Any(u => u.Trim() == "NotInUse") && !IsLinked(c.Part, name))
                {
                    // Crystal asks for no value. In a subreport nobody can set it; in the main report hosts count on its position.
                    if (c.Id != "main") continue;
                    parameter.Add(new XAttribute("default", Neutral(type)));
                }
                parameters.Add(parameter);
            }
            return parameters.HasElements ? parameters : null;
        }

        private static bool IsLinked(ReportPart part, string parameter) =>
            part.Links.All("LinkedPName").Any(l => string.Equals(ParameterName(l.Value), parameter, StringComparison.OrdinalIgnoreCase));

        private static string Neutral(string type)
        {
            switch (type)
            {
                case "string": return "";
                case "boolean": return "false";
                case "date": return "2000-01-01";
                case "datetime": return "2000-01-01T00:00:00";
                case "time": return "00:00:00";
                default: return "0";
            }
        }

        // ------------------------------------------------------------------ data

        private XElement? Data(PartContext c)
        {
            XElement db = c.Part.Database;
            HashSet<string> used = UsedFields(c);
            var data = new XElement(Ns + "Data");
            var tables = new Dictionary<string, XElement>(StringComparer.OrdinalIgnoreCase);
            foreach (XElement t in db.All("Table"))
            {
                string alias = t.Text("Alias").Length > 0 ? t.Text("Alias") : t.Text("Name");
                string qualified = t.Text("QualifiedName");
                // the database and schema of the design system are not part of the report (H3)
                string name = qualified.Length > 0 ? qualified.Substring(qualified.LastIndexOf('.') + 1) : t.Text("Name");
                if (t.Kind() != "Table") _log.Add(LogLevel.Unsupported, c.Id, "table kind " + t.Kind(), alias);
                string source = DatabaseKind(t);
                if (source.IndexOf("ODBC", StringComparison.Ordinal) < 0)
                    _log.Add(LogLevel.Warning, c.Id, "data source is not ODBC (SQL Server)", alias + ": " + source);
                var table = new XElement(Ns + "Table", new XAttribute("name", name), new XAttribute("alias", alias));
                foreach (XElement f in t.Children("Fields").OrderBy(f => f.Text("Name"), StringComparer.OrdinalIgnoreCase))
                {
                    string field = f.Text("Name");
                    bool isUsed = f.Int("UseCount") > 0 || used.Contains(alias + "." + field);
                    string? type = RasUnits.ValueType(f.Text("Type"));
                    if (type == null)
                    {
                        if (isUsed) _log.Add(LogLevel.Unsupported, c.Id, "field type " + f.Text("Type"), alias + "." + field);
                        continue;
                    }
                    table.Add(new XElement(Ns + "Field", new XAttribute("name", field), new XAttribute("type", type)));
                }
                tables[alias] = table;
                data.Add(table);
                _log.Count("tables");
            }

            HashSet<string>? inSql = c.Part.Sql == null ? null : new HashSet<string>(SqlAliases(c.Part.Sql, tables.Keys), StringComparer.OrdinalIgnoreCase);
            if (inSql != null && inSql.Count == 0) inSql = null;   // no FROM clause found: nothing to learn from it
            c.Queried = inSql;
            // Crystal never leaves out a table whose fields it prints, so without its SQL only the other tables are open
            var printed = new HashSet<string>(c.Part.DataDefinition.Children("ResultFields").Where(f => f.Kind() == "DBField").Select(f => f.Text("TableAlias")), StringComparer.OrdinalIgnoreCase);
            if (inSql == null && _options.ExpectSql && db.All("TableLink").Any(l => !printed.Contains(l.Text("SourceTableAlias")) || !printed.Contains(l.Text("TargetTableAlias"))))
                _log.Add(LogLevel.Warning, c.Id, "unenforced links not checked", "Crystal gave no SQL for this " + (c.Id == "main" ? "report" : "subreport") + " (AD41)");
            foreach (XElement l in db.All("TableLink"))
            {
                string from = l.Text("SourceTableAlias"), to = l.Text("TargetTableAlias");
                List<string> source = l.Children("SourceFieldNames").Select(n => n.Value).ToList();
                List<string> target = l.Children("TargetFieldNames").Select(n => n.Value).ToList();
                string join = l.Text("JoinType"), type = "inner";
                switch (join)
                {
                    case "EqualJoin": break;
                    case "LeftOuterJoin": type = "leftOuter"; break;
                    case "RightOuterJoin":
                        type = "leftOuter";
                        (from, to) = (to, from);
                        (source, target) = (target, source);
                        _log.Add(LogLevel.Approximated, c.Id, "right outer link", "written as a left outer link with the tables swapped");
                        break;
                    case "Advance":
                        // K15/Q34: every field pair has its own operator, which only Crystal's SQL shows
                        _log.Add(LogLevel.Unsupported, c.Id, "link with operators other than = (\"Advance\")", from + " - " + to);
                        break;
                    default:
                        _log.Add(LogLevel.Unsupported, c.Id, "link type " + join, from + " - " + to);
                        break;
                }
                // AD41: Crystal left a table out of its query, so the link is "Not Enforced"
                bool enforced = inSql == null || (inSql.Contains(from) && inSql.Contains(to));
                if (!enforced) _log.Add(LogLevel.Warning, c.Id, "link not enforced", from + " - " + to + ": Crystal's query leaves a table out");
                for (int i = 0; i < Math.Min(source.Count, target.Count); i++)
                {
                    var link = new XElement(Ns + "Link", new XAttribute("from", from + "." + source[i]), new XAttribute("to", to + "." + target[i]));
                    if (type != "inner") link.Add(new XAttribute("type", type));
                    if (!enforced) link.Add(new XAttribute("enforced", "false"));
                    data.Add(link);
                }
                _log.Count("links");
            }
            return data.HasElements ? data : null;
        }

        private static string DatabaseKind(XElement table)
        {
            foreach (XElement p in table.All("Property"))
                if (p.Text("Name") == "QE_DatabaseType") return p.Text("Value");
            return "";
        }

        /// <summary>The aliases in the FROM clause of Crystal's SQL: every table is written "name" "alias" in quotes.</summary>
        public static IEnumerable<string> SqlAliases(string sql, IEnumerable<string> aliases)
        {
            Match from = Regex.Match(sql, @"\bFROM\b(.*?)(\bWHERE\b|\bORDER\s+BY\b|$)", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            if (!from.Success) yield break;
            string clause = from.Groups[1].Value;
            foreach (string alias in aliases)
                if (Regex.IsMatch(clause, @"[""`\]]\s+[""`\[]" + Regex.Escape(alias) + @"[""`\]]", RegexOptions.IgnoreCase)) yield return alias;
        }

        /// <summary>Every "alias.field" the part refers to, also only in formulas, sorts or links (S3 finding 1).</summary>
        private static HashSet<string> UsedFields(PartContext c)
        {
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Formula(string text)
            {
                foreach (string r in FormulaText.References(text))
                    if (r.Length > 0 && "@?#".IndexOf(r[0]) < 0) used.Add(r);
            }
            foreach (XElement f in c.Part.DataDefinition.All("Field").Concat(c.Part.DataDefinition.All("ConditionField")).Concat(c.Part.DataDefinition.All("SortField"))
                .Concat(c.Part.DataDefinition.All("SummarizedField")).Concat(c.Part.DataDefinition.All("EvaluateCondition")).Concat(c.Part.DataDefinition.All("ResetCondition")))
            {
                if (f.Kind() == "DBField" && f.Text("TableAlias").Length > 0) used.Add(f.Text("TableAlias") + "." + f.Text("Name"));
                else if (f.Kind() == "FormulaField") Formula(f.Text("Text"));
                else if (!f.HasElements) Formula(f.Value);   // a condition formula of a running total
            }
            foreach (XElement f in c.Part.DataDefinition.All("FreeEditingText")) Formula(f.Value);
            foreach (XElement f in c.Part.ReportDefinition.All("DataSource")) Formula(f.Value);
            foreach (XElement f in c.Part.ReportDefinition.All("ConditionFormulas"))
                foreach (XElement text in f.All("Text")) Formula(text.Value);
            foreach (XElement l in c.Part.Database.All("TableLink"))
            {
                foreach (XElement n in l.Children("SourceFieldNames")) used.Add(l.Text("SourceTableAlias") + "." + n.Value);
                foreach (XElement n in l.Children("TargetFieldNames")) used.Add(l.Text("TargetTableAlias") + "." + n.Value);
            }
            if (c.Part.Links != null)
                foreach (XElement l in c.Part.Links.All("SubreportFieldName")) Formula(l.Value);
            foreach (ReportPart sub in c.Subreports)
                if (sub.Links != null)
                    foreach (XElement l in sub.Links.All("MainReportFieldName")) Formula(l.Value);
            return used;
        }

        // ------------------------------------------------------------------ definitions

        private XElement? Selection(PartContext c)
        {
            if (!FormulaText.IsBlank(c.Part.DataDefinition.Child("GroupFilter").Text("FreeEditingText")))
                _log.Add(LogLevel.Unsupported, c.Id, "group selection");
            string text = c.Part.DataDefinition.Child("RecordFilter").Text("FreeEditingText");
            return FormulaText.IsBlank(text) ? null : new XElement(Ns + "RecordSelection", FormulaText.DropDaily(text));
        }

        private XElement? Formulas(PartContext c)
        {
            var formulas = new XElement(Ns + "Formulas");
            foreach (IGrouping<string, XElement> same in c.Part.DataDefinition.Children("FormulaFields").GroupBy(f => f.Text("Name"), StringComparer.OrdinalIgnoreCase))
            {
                // Crystal files can hold a formula twice; only one of them is in use
                XElement f = same.FirstOrDefault(x => x.Int("UseCount") > 0) ?? same.First();
                if (same.Skip(1).Any()) _log.Add(LogLevel.Warning, c.Id + " {@" + f.Text("Name") + "}", "duplicate formula name", "the others are left out");
                _log.Count("formulas");
                // Crystal knows no type for a formula it never compiled; ConversionCheck finds it
                string type = RasUnits.ValueType(f.Text("Type")) ?? "string";
                var formula = new XElement(Ns + "Formula", new XAttribute("name", f.Text("Name")), new XAttribute("type", type), FormulaText.DropDaily(f.Text("Text")));
                if (f.Text("Syntax") == "Basic")
                {
                    formula.SetAttributeValue("status", "untranslated");
                    _log.Add(LogLevel.Untranslated, c.Id + " {@" + f.Text("Name") + "}", "formula in Basic syntax", f.Text("Text"));
                }
                formulas.Add(formula);
            }
            return formulas.HasElements ? formulas : null;
        }

        private XElement? Groups(PartContext c)
        {
            var groups = new XElement(Ns + "Groups");
            List<XElement> sorts = c.Part.DataDefinition.Children("Sorts").ToList();
            List<XElement> headers = c.Part.ReportDefinition.All("Area").Where(a => a.Enum("AreaPairType") == "Group" && a.Enum("AreaType") == "Header").ToList();
            int index = 0;
            foreach (GroupInfo g in c.Groups)
            {
                string condition = g.Options.Text("DateCondition");
                string on = g.On;
                if (condition == "Daily" && g.ConditionField.Text("Type") == "xsd:dateTime")
                {
                    on = "Date(" + on + ")";
                    _log.Add(LogLevel.Approximated, c.Id, "date-time group per day", "written as a group on Date(…)");
                }
                else if (condition.Length > 0 && condition != "Daily")
                {
                    _log.Add(LogLevel.Unsupported, c.Id, "date group condition " + condition, g.On);
                }
                if (g.Options.Kind() == "SpecifiedGroupOptions" || g.Options.Kind() == "TopNGroupOptions") _log.Add(LogLevel.Unsupported, c.Id, "group order " + g.Options.Kind(), g.On);
                var group = new XElement(Ns + "Group", new XAttribute("name", g.Name), new XAttribute("on", on));
                // the sort list starts with the group keys
                if (index < sorts.Count && sorts[index].Text("Direction") == "DescendingOrder") group.Add(new XAttribute("sort", "desc"));
                if (index < headers.Count && headers[index].Child("Format").Flag("KeepGroupTogether")) group.Add(new XAttribute("keepTogether", "true"));
                groups.Add(group);
                index++;
            }
            return groups.HasElements ? groups : null;
        }

        private XElement? Sort(PartContext c)
        {
            List<XElement> sorts = c.Part.DataDefinition.Children("Sorts").ToList();
            int skip = 0;
            while (skip < c.Groups.Count && skip < sorts.Count && SameReference(sorts[skip].Child("SortField"), c.Groups[skip].ConditionField)) skip++;
            var sort = new XElement(Ns + "Sort");
            foreach (XElement s in sorts.Skip(skip))
            {
                XElement? field = s.Child("SortField");
                if (field == null) continue;
                bool descending = s.Text("Direction") == "DescendingOrder";
                c.Sorts.Add(new KeyValuePair<XElement, bool>(field, descending));
                var by = new XElement(Ns + "By", new XAttribute("field", FieldReference(field)));
                if (descending) by.Add(new XAttribute("direction", "desc"));
                sort.Add(by);
            }
            return sort.HasElements ? sort : null;
        }

        private static bool SameReference(XElement? a, XElement b) =>
            a != null && string.Equals(FieldReference(a), FieldReference(b), StringComparison.OrdinalIgnoreCase);

        private XElement? RunningTotals(PartContext c)
        {
            var totals = new XElement(Ns + "RunningTotals");
            foreach (XElement r in c.Part.DataDefinition.Children("RunningTotalFields"))
            {
                string name = r.Text("Name"), where = c.Id + " {#" + name + "}";
                string operation = r.Text("Operation");
                XElement? field = r.Child("SummarizedField");
                _log.Count("running totals");
                if (!Aggregates.Contains(operation) || field == null)
                {
                    _log.Add(LogLevel.Unsupported, where, "running total " + operation);
                    continue;
                }
                var total = new XElement(Ns + "RunningTotal", new XAttribute("name", name), new XAttribute("fn", operation.ToLowerInvariant()), new XAttribute("of", FieldReference(field)));
                Condition(c, total, "evaluate", r.Text("EvaluateConditionType"), r.Child("EvaluateCondition"), where);
                Condition(c, total, "reset", r.Text("ResetConditionType"), r.Child("ResetCondition"), where);
                totals.Add(total);
            }
            return totals.HasElements ? totals : null;
        }

        private void Condition(PartContext c, XElement total, string attribute, string kind, XElement? condition, string where)
        {
            switch (kind)
            {
                case "":
                case "NoCondition":
                    return;
                case "OnChangeOfField":
                    if (condition == null) return;
                    total.Add(new XAttribute(attribute, "change"), new XAttribute(attribute + "On", FieldReference(condition)));
                    return;
                case "OnChangeOfGroup":
                    XElement? field = condition.Child("ConditionField");
                    GroupInfo? group = field == null ? null : c.Groups.FirstOrDefault(g => SameReference(field, g.ConditionField));
                    if (group == null) _log.Add(LogLevel.Unsupported, where, "running total on a group the report does not have");
                    else total.Add(new XAttribute(attribute, "group"), new XAttribute(attribute + "Group", group.Name));
                    return;
                case "OnFormula":
                    string text = condition == null ? "" : condition.HasElements ? condition.Text("Text") : condition.Value;
                    if (FormulaText.IsBlank(text)) return;
                    total.Add(new XAttribute(attribute, "formula"), new XAttribute(attribute + "Formula", FormulaText.DropDaily(text)));
                    return;
                default:
                    _log.Add(LogLevel.Unsupported, where, "running total condition " + kind);
                    return;
            }
        }

        /// <summary>Spec Q38: records with equal sort keys print in an order the engine cannot reproduce.</summary>
        private void CheckSortKeys(PartContext c)
        {
            if (_options.Keys == null) return;
            List<string> keys = c.Groups.Select(g => g.ConditionField).Concat(c.Sorts.Select(s => s.Key))
                .Where(f => f.Kind() == "DBField").Select(f => f.Text("TableAlias") + "." + f.Text("Name")).ToList();
            string sorted = keys.Count == 0 ? "nothing" : string.Join(", ", keys);
            // the link fields are the same for all rows of a subreport instance
            string selection = c.Part.DataDefinition.Child("RecordFilter").Text("FreeEditingText");
            foreach (XElement l in c.Part.Links.All("Link"))
                if (IsPlainField(l.Text("SubreportFieldName")) && FormulaText.HasLinkConjunct(selection, l.Text("SubreportFieldName"), l.Text("LinkedPName")))
                    keys.Add(l.Text("SubreportFieldName").Trim('{', '}'));
            var tables = new List<SortKeyTable>();
            foreach (XElement t in c.Part.Database.All("Table"))
            {
                string alias = t.Text("Alias").Length > 0 ? t.Text("Alias") : t.Text("Name");
                if (c.Queried != null && !c.Queried.Contains(alias)) continue;
                string qualified = t.Text("QualifiedName");
                string name = qualified.Length > 0 ? qualified.Substring(qualified.LastIndexOf('.') + 1) : t.Text("Name");
                IReadOnlyList<IReadOnlyList<string>>? unique = _options.Keys.UniqueKeys(name);
                if (unique == null)
                {
                    _log.Add(LogLevel.Warning, c.Id, "sort keys not checked: table not in the database", name);
                    return;
                }
                tables.Add(new SortKeyTable(alias, unique));
            }
            var links = new List<SortKeyLink>();
            foreach (XElement l in c.Part.Database.All("TableLink"))
            {
                if (l.Text("JoinType") == "Advance") continue;   // not an equality
                string[] source = l.Children("SourceFieldNames").Select(n => l.Text("SourceTableAlias") + "." + n.Value).ToArray();
                string[] target = l.Children("TargetFieldNames").Select(n => l.Text("TargetTableAlias") + "." + n.Value).ToArray();
                for (int i = 0; i < Math.Min(source.Length, target.Length); i++)
                    links.Add(l.Text("JoinType") == "RightOuterJoin" ? new SortKeyLink(target[i], source[i], false) : new SortKeyLink(source[i], target[i], l.Text("JoinType") == "EqualJoin"));
            }
            IReadOnlyList<string> open = SortKeys.Undetermined(tables, links, keys);
            if (open.Count == 0) return;
            bool judged = open.All(a => tables.First(t => t.Alias == a).UniqueKeys.Count > 0);
            _log.Add(LogLevel.Warning, c.Id, judged ? "sort keys not unique" : "sort keys not unique (a table has no unique key to judge by)",
                "records with equal keys can print in another order than in Crystal; sorted by " + sorted + "; rows not identified in " + string.Join(", ", open) + " (spec Q38)");
        }

        // ------------------------------------------------------------------ sections

        private XElement Sections(PartContext c)
        {
            var result = new XElement(Ns + "Sections");
            List<XElement> areas = c.Part.ReportDefinition.All("Area").ToList();
            int header = 0, footer = 0;
            foreach (XElement area in areas)
            {
                string kind = AreaKind(area);
                if (kind.Length == 0 || area.Kind() == "MultiColumnArea")
                {
                    _log.Add(LogLevel.Unsupported, c.Id, "area " + area.Kind() + " " + area.Enum("AreaPairType") + area.Enum("AreaType"));
                    continue;
                }
                string? group = null;
                if (kind == "GroupHeader") group = c.Groups.ElementAtOrDefault(header++)?.Name;
                if (kind == "GroupFooter") group = c.Groups.ElementAtOrDefault(c.Groups.Count - 1 - footer++)?.Name;
                if ((kind == "GroupHeader" || kind == "GroupFooter") && group == null)
                {
                    _log.Add(LogLevel.Unsupported, c.Id, "group area without a group");
                    continue;
                }
                foreach (XElement section in Area(c, area, kind, group)) result.Add(section);
            }
            return result;
        }

        private static string AreaKind(XElement area)
        {
            switch (area.Enum("AreaPairType") + area.Enum("AreaType"))
            {
                case "ReportHeader": return "ReportHeader";
                case "PageHeader": return "PageHeader";
                case "GroupHeader": return "GroupHeader";
                case "DetailsDetails": return "Details";
                case "GroupFooter": return "GroupFooter";
                case "ReportFooter": return "ReportFooter";
                case "PageFooter": return "PageFooter";
                default: return "";
            }
        }

        private List<XElement> Area(PartContext c, XElement area, string kind, string? group)
        {
            XElement? format = area.Child("Format");
            bool suppressed = format.Flag("Suppress"), hidden = format.Flag("Hide");
            if (hidden && !suppressed) _log.Count("hidden areas written as suppressed");   // K7
            Dictionary<string, string> areaFormulas = SectionFormulas(format, c.Id + " " + area.Text("Name"));
            areaFormulas.TryGetValue("suppress", out string? areaSuppress);

            var sections = new List<XElement>();
            foreach (XElement s in area.All("Section"))
                sections.Add(Section(c, s, kind, group, suppressed || hidden, areaSuppress));

            void Set(XElement section, string name) => section.SetAttributeValue(name, "true");
            if (sections.Count > 0)
            {
                // AD31: "keep together" of the area holds its subsections together
                if (format.Flag("KeepTogether") && kind != "PageHeader" && kind != "PageFooter") Set(sections[0], "areaKeepTogether");
                foreach (XElement s in sections)
                {
                    if (kind == "GroupHeader" && format.Flag("RepeatGroupHeader")) Set(s, "repeatOnNewPage");
                    if (kind == "GroupFooter" && format.Flag("PrintAtBottomOfPage")) Set(s, "printAtBottomOfPage");
                }
                AreaBreaks(c, kind, group, format, areaFormulas, sections, area.Text("Name"));
            }
            return sections;
        }

        /// <summary>
        /// Page breaks and page number reset of an area (WP13, checked with Crystal): they act for the area as a whole, also
        /// when its sections are suppressed or the area is hidden or suppressed. Report header and footer break only when they
        /// print; a new page after the report footer or the page footer, and before the report header, has no effect.
        /// An area with a single section stores the section's own flags here.
        /// </summary>
        private void AreaBreaks(PartContext c, string kind, string? group, XElement? format, Dictionary<string, string> formulas, List<XElement> sections, string areaName)
        {
            bool body = kind == "GroupHeader" || kind == "Details" || kind == "GroupFooter";
            string? before = Break(format, formulas, "newPageBefore", "NewPageBefore");
            string? after = Break(format, formulas, "newPageAfter", "NewPageAfter");
            string? reset = Break(format, formulas, "resetPageNumberAfter", "ResetPageNumberAfter");
            string where = c.Id + " " + areaName;

            if (body || kind == "ReportHeader")
            {
                if (after != null || reset != null)
                {
                    XElement? last = body ? Anchor(sections[sections.Count - 1], kind, group, areaName + "_after", out bool added) : Printing(sections, true, where, out added);
                    if (last != null)
                    {
                        if (added)
                        {
                            CopyFlag(sections[sections.Count - 1], last, "printAtBottomOfPage");
                            sections.Add(last);
                        }
                        AddFlag(last, "newPageAfter", after);
                        if (body && reset != null)
                            foreach (XElement s in sections)
                                AddFlag(s, "resetPageNumberAfter", reset);
                        else
                            AddFlag(last, "resetPageNumberAfter", reset);
                    }
                }
            }
            if (before != null && (body || kind == "ReportFooter"))
            {
                XElement? first = body ? Anchor(sections[0], kind, group, areaName + "_before", out bool added) : Printing(sections, false, where, out added);
                if (first != null)
                {
                    if (added)
                    {
                        CopyFlag(sections[0], first, "printAtBottomOfPage");
                        sections.Insert(0, first);
                    }
                    AddFlag(first, "newPageBefore", before);
                }
            }
        }

        /// <summary>null: off; "": always; else the formula. A formula replaces the design value (WP8).</summary>
        private static string? Break(XElement? format, Dictionary<string, string> formulas, string property, string flag)
        {
            if (formulas.TryGetValue(property, out string? formula)) return formula;
            return format.Flag(flag) ? "" : null;
        }

        /// <summary>The section itself when it always prints, else a new empty section next to it that does.</summary>
        private static XElement Anchor(XElement section, string kind, string? group, string name, out bool added)
        {
            added = false;
            if (section.Attribute("suppress") == null && section.Attribute("suppressBlank") == null
                && Conditional(section, "suppress") == null && Conditional(section, "suppressBlank") == null) return section;
            added = true;
            var anchor = new XElement(Ns + kind, new XAttribute("name", name), new XAttribute("height", "0"));
            if (group != null) anchor.Add(new XAttribute("group", group));
            return anchor;
        }

        /// <summary>The first or last section of a report header or footer that can print; null when none can.</summary>
        private XElement? Printing(List<XElement> sections, bool last, string where, out bool added)
        {
            added = false;
            List<XElement> visible = sections.Where(s => s.Attribute("suppress") == null).ToList();
            if (visible.Count == 0) return null;
            XElement section = last ? visible[visible.Count - 1] : visible[0];
            if (visible.Count > 1 && (Conditional(section, "suppress") != null || section.Attribute("suppressBlank") != null))
                _log.Add(LogLevel.Approximated, where, "page break of an area whose " + (last ? "last" : "first") + " section can be suppressed", (string?)section.Attribute("name") ?? "");
            return section;
        }

        private static XElement? Conditional(XElement e, string property) =>
            e.Elements(Ns + "Conditional").FirstOrDefault(x => (string?)x.Attribute("property") == property);

        private static void CopyFlag(XElement from, XElement to, string name)
        {
            if (from.Attribute(name) != null) to.SetAttributeValue(name, "true");
        }

        /// <summary>Adds an area's flag to a section's own: either of them breaks.</summary>
        private static void AddFlag(XElement section, string property, string? formula)
        {
            if (formula == null) return;
            XElement? own = Conditional(section, property);
            bool always = own == null && (string?)section.Attribute(property) == "true";
            if (always) return;
            if (formula.Length == 0)
            {
                own?.Remove();
                section.SetAttributeValue(property, "true");
                return;
            }
            if (own != null) own.Value = FormulaText.Combine(own.Value, "or", formula);
            else section.AddFirst(new XElement(Ns + "Conditional", new XAttribute("property", property), formula));
        }

        private Dictionary<string, string> SectionFormulas(XElement? format, string where)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, string> f in format.Conditions())
            {
                if (FormulaText.IsBlank(f.Value)) continue;
                _log.Count("conditional formulas");
                if (!SectionSlots.TryGetValue(f.Key, out string? property))
                {
                    _log.Add(LogLevel.Unsupported, where, "conditional " + f.Key, f.Value);
                    continue;
                }
                result[property] = property == "backColor" ? FormulaText.ColorFormula(f.Value) : FormulaText.DropDaily(f.Value);
            }
            return result;
        }

        private XElement Section(PartContext c, XElement s, string kind, string? group, bool areaOff, string? areaSuppress)
        {
            XElement? format = s.Child("Format");
            string name = s.Text("Name");
            var section = new XElement(Ns + kind, new XAttribute("name", name), new XAttribute("height", RasUnits.Pt(s.Int("Height"))));
            if (group != null) section.Add(new XAttribute("group", group));
            Dictionary<string, string> formulas = SectionFormulas(format, c.Id + " " + name);

            formulas.TryGetValue("suppress", out string? suppress);
            bool off = areaOff || (suppress == null && format.Flag("Suppress"));
            if (off) formulas.Remove("suppress");
            else if (areaSuppress != null) formulas["suppress"] = suppress == null ? areaSuppress : FormulaText.Combine(areaSuppress, "or", suppress);
            if (off) section.Add(new XAttribute("suppress", "true"));

            void Flag(string ras, string property)
            {
                if (format.Flag(ras) && !formulas.ContainsKey(property)) section.Add(new XAttribute(property, "true"));
            }
            Flag("SuppressIfBlank", "suppressBlank");
            Flag("KeepTogether", "keepTogether");
            Flag("NewPageBefore", "newPageBefore");
            Flag("NewPageAfter", "newPageAfter");
            Flag("ResetPageNumberAfter", "resetPageNumberAfter");
            if (kind != "PageHeader" && kind != "PageFooter") Flag("PrintAtBottomOfPage", "printAtBottomOfPage");
            Flag("UnderlaySection", "underlay");
            string? back = RasUnits.Color(format.Text("BackColor"));
            if (back != null && !formulas.ContainsKey("backColor")) section.Add(new XAttribute("backColor", back));
            foreach (KeyValuePair<string, string> f in formulas)
                section.Add(new XElement(Ns + "Conditional", new XAttribute("property", f.Key), f.Value));

            foreach (XElement o in s.All("ReportObject"))
            {
                XElement? element = Element(c, o, name);
                if (element != null) section.Add(element);
            }
            return section;
        }

        // ------------------------------------------------------------------ elements

        private XElement? Element(PartContext c, XElement o, string section)
        {
            string where = c.Id + " " + section + "/" + o.Text("ObjectName");
            _log.Count("object " + o.Kind());
            switch (o.Kind())
            {
                case "TextObject":
                case "FieldHeadingObject": return TextElement(o, where);
                case "FieldObject": return FieldElement(o, where);
                case "LineObject": return LineElement(o, section, where);
                case "BoxObject": return BoxElement(o, section, where);
                case "PictureObject": return PictureElement(c, o, where);
                case "SubreportObject": return SubreportElement(c, o, where);
                default:
                    _log.Add(LogLevel.Unsupported, where, "object " + o.Kind());
                    return null;
            }
        }

        private static void Box(XElement e, XElement o)
        {
            e.Add(new XAttribute("name", o.Text("ObjectName")));
            e.Add(new XAttribute("x", RasUnits.Pt(o.Int("Left"))), new XAttribute("y", RasUnits.Pt(o.Int("Top"))),
                new XAttribute("w", RasUnits.Pt(o.Int("Width"))), new XAttribute("h", RasUnits.Pt(o.Int("Height"))));
        }

        private static void Placement(XElement e, XElement o)
        {
            XElement? f = o.Child("ObjectFormat");
            if (f.Flag("Suppress")) e.Add(new XAttribute("suppress", "true"));
            if (f.Text("KeepTogether") == "false") e.Add(new XAttribute("keepTogether", "false"));
        }

        /// <summary>The conditional formulas of an object, limited to the properties its element has.</summary>
        private void Conditionals(XElement e, XElement o, string where, params string[] allowed)
        {
            IEnumerable<KeyValuePair<string, string>> all = o.Child("ObjectFormat").Conditions().Concat(o.Child("FontColor").Conditions()).Concat(o.Child("Border").Conditions())
                .Concat(o.Child("FieldFormat")?.Elements().SelectMany(f => f.Conditions()) ?? Enumerable.Empty<KeyValuePair<string, string>>());
            foreach (KeyValuePair<string, string> f in all)
            {
                if (FormulaText.IsBlank(f.Value)) continue;
                _log.Count("conditional formulas");
                ObjectSlots.TryGetValue(f.Key, out string? property);
                if (property == "style" && allowed.Contains("bold"))
                {
                    AddConditional(e, "bold", FormulaText.StyleFormula(f.Value, bold: true));
                    if (FormulaText.UsesItalic(f.Value)) AddConditional(e, "italic", FormulaText.StyleFormula(f.Value, bold: false));
                    continue;
                }
                if (property == null || !allowed.Contains(property))
                {
                    _log.Add(LogLevel.Unsupported, where, "conditional " + f.Key, f.Value);
                    continue;
                }
                AddConditional(e, property, property == "color" || property == "backColor" ? FormulaText.ColorFormula(f.Value) : FormulaText.DropDaily(f.Value));
            }
        }

        private static void AddConditional(XElement e, string property, string formula)
        {
            if (Conditional(e, property) != null) return;
            e.Add(new XElement(Ns + "Conditional", new XAttribute("property", property), formula));
        }

        private static readonly string[] TextConditionals = { "suppress", "color", "bold", "italic", "underline", "strike", "backColor" };

        private void TextBox(XElement e, XElement o, string where)
        {
            XElement? f = o.Child("ObjectFormat");
            if (f.Flag("CanGrow")) e.Add(new XAttribute("canGrow", "true"));
            string angle = f.Text("TextRotationAngle");
            if (angle == "Rotate90" || angle == "Rotate270") e.Add(new XAttribute("rotation", angle.Substring(6)));
            string vertical = f.Text("VerticalAlignment");
            if (vertical.Length > 0 && vertical != "Top" && vertical != "Default") _log.Add(LogLevel.Unsupported, where, "vertical alignment " + vertical);

            BorderAttributes(e, o.Child("Border"), where, tightNote: true);
            string? back = RasUnits.Color(o.Child("Border").Text("BackColor"));
            if (back != null) e.Add(new XAttribute("backColor", back));
        }

        private void BorderAttributes(XElement e, XElement? b, string where, bool tightNote = false)
        {
            string[] sides = { "TopLineStyle", "RightLineStyle", "BottomLineStyle", "LeftLineStyle" };
            string[] styles = sides.Select(s => BorderStyle(b.Text(s))).ToArray();
            if (styles.Any(s => s != "none"))
            {
                e.Add(new XAttribute("border", styles.Distinct().Count() == 1 ? styles[0] : string.Join(" ", styles)));
                string? color = RasUnits.Color(b.Text("BorderColor"));
                if (color != null && color != "#000000") e.Add(new XAttribute("borderColor", color));
                if (tightNote && b.Flag("TightHorizontal")) _log.Add(LogLevel.Approximated, where, "tight horizontal border", "drawn around the whole box");
            }
            if (b.Flag("HasDropShadow")) _log.Add(LogLevel.Unsupported, where, "drop shadow");
        }

        public static string BorderStyle(string ras)
        {
            switch (ras)
            {
                case "Single": return "solid";
                case "Double": return "double";
                case "Dash": return "dash";
                case "Dot": return "dot";
                default: return "none";
            }
        }

        private void Align(XElement e, string alignment, string where)
        {
            if (alignment == "Right") e.Add(new XAttribute("align", "right"));
            else if (alignment == "HorizontalCenter") e.Add(new XAttribute("align", "center"));
            else if (alignment == "Justified") _log.Add(LogLevel.Approximated, where, "justified text", "written left-aligned (Q33)");
        }

        private void Font(XElement e, XElement? fontColor, string where)
        {
            XElement? f = fontColor.Child("Font");
            if (f == null) return;
            string name = f.Text("Name");
            if (name == "Arial (W1)")
            {
                // a printer font; on every PC without it Crystal draws Microsoft Sans Serif (Q35, T-LAY-20)
                _log.Add(LogLevel.Approximated, where, "font \"Arial (W1)\"", "written as Microsoft Sans Serif, which Crystal draws (Q35)");
                name = "Microsoft Sans Serif";
            }
            e.Add(new XAttribute("font", name), new XAttribute("size", RasUnits.FontSize(f)));
            if (f.Flag("Bold")) e.Add(new XAttribute("bold", "true"));
            if (f.Flag("Italic")) e.Add(new XAttribute("italic", "true"));
            if (f.Flag("Underline")) e.Add(new XAttribute("underline", "true"));
            if (f.Flag("Strikethrough")) e.Add(new XAttribute("strike", "true"));
            string? color = RasUnits.Color(fontColor.Text("Color"));
            if (color != null && color != "#000000") e.Add(new XAttribute("color", color));
        }

        private static string FontKey(XElement? fontColor)
        {
            XElement? f = fontColor.Child("Font");
            return string.Join("|", f.Text("Name"), f.Text("Size.Low"), f.Text("Bold"), f.Text("Italic"), f.Text("Underline"), f.Text("Strikethrough"), fontColor.Text("Color"));
        }

        private XElement TextElement(XElement o, string where)
        {
            var e = new XElement(Ns + "Text");
            var paragraphs = new List<string>();
            List<XElement> runs = o.All("Paragraph").SelectMany(p => p.All("Element")).ToList();
            XElement? first = runs.FirstOrDefault(r => r.Child("FontColor") != null && r.Text("Text").Trim().Length > 0) ?? runs.FirstOrDefault(r => r.Child("FontColor") != null);
            string mainFont = FontKey(first.Child("FontColor"));
            foreach (XElement p in o.All("Paragraph"))
            {
                string text = "";
                foreach (XElement run in p.All("Element"))
                {
                    if (run.Kind() != "ParagraphTextElement")
                    {
                        _log.Add(LogLevel.Unsupported, where, "paragraph element " + run.Kind());
                        continue;
                    }
                    string t = run.Text("Text");
                    if (FontKey(run.Child("FontColor")) != mainFont)
                    {
                        if (t.Trim().Length == 0 && text.Length > 0)
                        {
                            _log.Add(LogLevel.Approximated, where, "blank text in another font dropped");
                            continue;
                        }
                        if (t.Trim().Length > 0) _log.Add(LogLevel.Approximated, where, "text in several fonts", "the first font is used for all of it");
                    }
                    text += t;
                }
                paragraphs.Add(text);
            }
            Box(e, o);
            Placement(e, o);
            string alignment = o.Child("ObjectFormat").Text("HorizontalAlignment");
            if (alignment.Length == 0 || alignment == "Default") alignment = o.All("Paragraph").FirstOrDefault().Text("Alignment");
            Align(e, alignment, where);
            TextBox(e, o, where);
            string lines = o.Child("TextObjectFormat").Text("MaxNumberOfLines");
            if (lines.Length > 0 && lines != "0") e.Add(new XAttribute("maxLines", lines));
            Font(e, first.Child("FontColor") ?? o.Child("FontColor"), where);
            Conditionals(e, o, where, TextConditionals);
            string content = string.Join("\n", paragraphs).Replace("\r\n", "\n").Replace('\r', '\n');
            if (content.Length > 0) e.Add(content);
            return e;
        }

        private XElement FieldElement(XElement o, string where)
        {
            string source = o.Text("DataSource").Trim(), valueType = o.Text("FieldValueType");
            string special = source.Trim('{', '}');
            if (string.Equals(special, "FileAuthor", StringComparison.OrdinalIgnoreCase))
            {
                // phase 2 (WP24); until then the author is written as text
                XElement author = StaticField(o, where, _dump.Author ?? "");
                _log.Add(LogLevel.Approximated, where, "special field FileAuthor", "written as text");
                return author;
            }
            string value;
            if (source.StartsWith("{", StringComparison.Ordinal)) value = source;
            else if (SpecialFields.Contains(special)) value = special;
            else if (Regex.IsMatch(source, @"^(Sum|Count|Average|Maximum|Minimum|GroupName)\s*\(", RegexOptions.IgnoreCase)) value = FormulaText.DropDaily(source);
            else
            {
                _log.Add(LogLevel.Unsupported, where, "field source", source);
                return StaticField(o, where, "");
            }

            var e = new XElement(Ns + "Field");
            Box(e, o);
            Placement(e, o);
            e.Add(new XAttribute("value", value));
            XElement? format = o.Child("FieldFormat");
            string alignment = o.Child("ObjectFormat").Text("HorizontalAlignment");
            string? type = RasUnits.ValueType(valueType);
            // S3: Crystal's default alignment puts numbers on the right, strings and dates on the left
            if ((alignment.Length == 0 || alignment == "Default") && (type == "number" || type == "currency")) alignment = "Right";
            Align(e, alignment, where);
            TextBox(e, o, where);
            if (format.Child("CommonFormat").Flag("SuppressIfDuplicated")) e.Add(new XAttribute("suppressIfDuplicated", "true"));
            XElement? text = format.Child("StringFormat");
            string interpretation = text.Text("TextFormat");
            if (interpretation.Length > 0 && interpretation != "StandardText") _log.Add(LogLevel.Unsupported, where, "text format " + interpretation);
            string lines = text.Text("MaxNumberOfLines");
            if (lines.Length > 0 && lines != "0") e.Add(new XAttribute("maxLines", lines));
            string? pattern = FormatMapping.Of(format, valueType, _log, where);
            if (pattern != null) e.Add(new XAttribute("format", pattern));
            Font(e, o.Child("FontColor"), where);
            Conditionals(e, o, where, TextConditionals);
            return e;
        }

        /// <summary>A field whose value the engine does not have, as static text in its place.</summary>
        private XElement StaticField(XElement o, string where, string text)
        {
            var e = new XElement(Ns + "Text");
            Box(e, o);
            Placement(e, o);
            Align(e, o.Child("ObjectFormat").Text("HorizontalAlignment"), where);
            TextBox(e, o, where);
            Font(e, o.Child("FontColor"), where);
            Conditionals(e, o, where, TextConditionals);
            if (text.Length > 0) e.Add(text);
            return e;
        }

        /// <summary>Line width, color and style of a line or box, from its border.</summary>
        private void Stroke(XElement e, XElement o, string where)
        {
            XElement? b = o.Child("Border");
            string[] sides = { "TopLineStyle", "LeftLineStyle", "BottomLineStyle", "RightLineStyle" };
            string style = sides.Select(s => BorderStyle(b.Text(s))).FirstOrDefault(s => s != "none") ?? "none";
            bool box = o.Kind() == "BoxObject";
            // a hairline (0) prints about half a point wide
            e.Add(new XAttribute("width", box && style == "none" ? "0" : RasUnits.Pt(Math.Max(10, o.Int("LineThickness")))));
            string? color = RasUnits.Color(b.Text("BorderColor"));
            if (color != null && color != "#000000") e.Add(new XAttribute("color", color));
            if (style == "dash" || style == "dot") e.Add(new XAttribute("style", style));
            if (style == "double") _log.Add(LogLevel.Approximated, where, "double line", "written as a single line");
            if (o.Flag("ExtendToBottomOfSection")) _log.Add(LogLevel.Unsupported, where, "extend to bottom of section");
            if (b.Flag("HasDropShadow")) _log.Add(LogLevel.Unsupported, where, "drop shadow");
        }

        private static void Span(XElement e, XElement o, string section)
        {
            string end = o.Text("EndSectionName");
            if (end.Length > 0 && end != section) e.Add(new XAttribute("toSection", end));
        }

        private XElement LineElement(XElement o, string section, string where)
        {
            var e = new XElement(Ns + "Line", new XAttribute("name", o.Text("ObjectName")),
                new XAttribute("x1", RasUnits.Pt(o.Int("Left"))), new XAttribute("y1", RasUnits.Pt(o.Int("Top"))),
                new XAttribute("x2", RasUnits.Pt(o.Int("Right"))), new XAttribute("y2", RasUnits.Pt(o.Int("Bottom"))));
            Span(e, o, section);
            Stroke(e, o, where);
            if (o.Child("ObjectFormat").Flag("Suppress")) e.Add(new XAttribute("suppress", "true"));
            Conditionals(e, o, where, "suppress", "color");
            return e;
        }

        private XElement BoxElement(XElement o, string section, string where)
        {
            var e = new XElement(Ns + "Box", new XAttribute("name", o.Text("ObjectName")));
            string end = o.Text("EndSectionName");
            bool spans = end.Length > 0 && end != section;
            int top = o.Int("Top"), left = o.Int("Left");
            // in a spanning box the bottom edge is measured from the top of the section where it ends
            e.Add(new XAttribute("x", RasUnits.Pt(left)), new XAttribute("y", RasUnits.Pt(top)), new XAttribute("w", RasUnits.Pt(o.Int("Right") - left)),
                new XAttribute("h", RasUnits.Pt(spans ? o.Int("Bottom") : o.Int("Bottom") - top)));
            Span(e, o, section);
            Stroke(e, o, where);
            string? back = RasUnits.Color(o.Child("Border").Text("BackColor"));
            if (back != null) e.Add(new XAttribute("backColor", back));
            int radius = Math.Min(o.Int("CornerEllipseWidth"), o.Int("CornerEllipseHeight")) / 2;
            if (radius > 0) e.Add(new XAttribute("cornerRadius", RasUnits.Pt(radius)));
            if (o.Child("ObjectFormat").Flag("Suppress")) e.Add(new XAttribute("suppress", "true"));
            Conditionals(e, o, where, "suppress", "color", "backColor");
            return e;
        }

        private XElement? PictureElement(PartContext c, XElement o, string where)
        {
            if (o.Text("GraphicLocation").Length > 0 || !FormulaText.IsBlank(o.Text("GraphicLocationFormula"))) _log.Add(LogLevel.Unsupported, where, "picture location by formula");
            XElement? f = o.Child("PictureFormat");
            if (new[] { "LeftCropping", "TopCropping", "RightCropping", "BottomCropping" }.Any(x => f.Int(x) != 0)) _log.Add(LogLevel.Unsupported, where, "cropped picture");
            if (!_options.Pictures.TryGetValue(c.Id + "/" + o.Text("ObjectName"), out string? file))
            {
                _log.Add(LogLevel.Unsupported, where, "picture not extracted", "add the image file and an Image element");
                return null;
            }
            var e = new XElement(Ns + "Image");
            Box(e, o);
            Placement(e, o);
            e.Add(new XAttribute("src", file));
            Conditionals(e, o, where, "suppress");
            return e;
        }

        private XElement? SubreportElement(PartContext c, XElement o, string where)
        {
            string name = o.Text("SubreportName");
            ReportPart? part = c.Subreports.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
            if (part == null)
            {
                _log.Add(LogLevel.Unsupported, where, "subreport not found or nested", name);
                return null;
            }
            if (o.Flag("OnDemand")) _log.Add(LogLevel.Unsupported, where, "on-demand subreport", name);
            var e = new XElement(Ns + "Subreport", new XAttribute("name", name));
            e.Add(new XAttribute("x", RasUnits.Pt(o.Int("Left"))), new XAttribute("y", RasUnits.Pt(o.Int("Top"))),
                new XAttribute("w", RasUnits.Pt(o.Int("Width"))), new XAttribute("h", RasUnits.Pt(o.Int("Height"))));
            Placement(e, o);
            BorderAttributes(e, o.Child("Border"), where);
            Conditionals(e, o, where, "suppress");

            string selection = part.DataDefinition.Child("RecordFilter").Text("FreeEditingText");
            foreach (XElement l in part.Links.All("Link"))
            {
                string parent = l.Text("MainReportFieldName"), field = l.Text("SubreportFieldName"), parameter = l.Text("LinkedPName");
                if (!IsPlainField(parent))
                {
                    _log.Add(LogLevel.Unsupported, where, "subreport link on a formula or summary", parent);
                    continue;
                }
                var link = new XElement(Ns + "SubreportLink", new XAttribute("parentField", parent), new XAttribute("parameter", ParameterName(parameter)));
                // Crystal filters by the selection; a link whose selection was edited away only passes the value
                if (IsPlainField(field) && FormulaText.HasLinkConjunct(selection, field, parameter)) link.Add(new XAttribute("field", field));
                e.Add(link);
            }
            foreach (XElement child in Body(part)) e.Add(child);
            _log.Count("subreports");
            return e;
        }

        private static string ParameterName(string reference)
        {
            string name = reference.Trim('{', '}');
            return name.StartsWith("?", StringComparison.Ordinal) ? name.Substring(1) : name;
        }

        private static bool IsPlainField(string reference) => Regex.IsMatch(reference, @"^\{[^}@?#][^}]*\.[^}]+\}$");
    }
}
