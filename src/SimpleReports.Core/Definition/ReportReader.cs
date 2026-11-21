using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using SimpleReports.Data;
using SimpleReports.Diagnostics;

namespace SimpleReports.Definition
{
    /// <summary>
    /// Reads <c>*.report.xml</c> into a <see cref="ReportDefinition"/> (architecture §4).
    /// Phase 0b spike scope: page, options, parameters, data, selection, groups, sort, styles and
    /// sections with Text, Field and Line. Semantic checks of formulas happen in the compiler.
    /// </summary>
    public static class ReportReader
    {
        public const string Namespace = "urn:simplereports:v1";

        private static readonly XNamespace Ns = Namespace;

        private static readonly TextStyle DefaultStyle = new TextStyle("Arial", 10, false, false, false, "#000000", TextAlign.Left);

        public static ReportDefinition? Load(string path, DiagnosticBag diagnostics)
        {
            string fullPath = Path.GetFullPath(path);
            if (!File.Exists(fullPath))
            {
                diagnostics.Error("SR1002", "Report file not found: " + fullPath, new SourceLocation(fullPath, 0, 0));
                return null;
            }

            using (FileStream stream = File.OpenRead(fullPath))
                return Load(stream, fullPath, diagnostics);
        }

        public static ReportDefinition? Load(Stream stream, string? fileName, DiagnosticBag diagnostics)
        {
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = 64L * 1024 * 1024,
                IgnoreComments = true,
            };

            XDocument document;
            try
            {
                using (XmlReader reader = XmlReader.Create(stream, settings))
                    document = XDocument.Load(reader, LoadOptions.SetLineInfo);
            }
            catch (XmlException ex)
            {
                diagnostics.Error("SR1002", "The report file is not well-formed XML: " + ex.Message, new SourceLocation(fileName, ex.LineNumber, ex.LinePosition));
                return null;
            }

            var reader2 = new Reader(fileName, diagnostics);
            ReportDefinition? result = reader2.ReadReport(document.Root!);
            return diagnostics.HasErrors ? null : result;
        }

        private sealed class Reader
        {
            private readonly string? _file;
            private readonly DiagnosticBag _diagnostics;
            private readonly Dictionary<string, TextStyle> _styles = new Dictionary<string, TextStyle>(StringComparer.Ordinal);

            public Reader(string? file, DiagnosticBag diagnostics)
            {
                _file = file;
                _diagnostics = diagnostics;
            }

            public ReportDefinition? ReadReport(XElement root)
            {
                if (root.Name != Ns + "Report")
                {
                    Error(root, "The root element must be <Report xmlns=\"" + Namespace + "\">.");
                    return null;
                }

                CheckAttributes(root, "name", "version", "culture");
                string name = Required(root, "name") ?? "";
                string? culture = (string?)root.Attribute("culture");

                PageSetup page = ReadPage(root.Element(Ns + "Page"));
                ReportOptions options = ReadOptions(root.Element(Ns + "Options"));
                IReadOnlyList<ParameterDefinition> parameters = ReadParameters(root.Element(Ns + "Parameters"));
                DataModel data = ReadData(root.Element(Ns + "Data"));
                IReadOnlyList<FormulaDefinition> formulas = ReadFormulas(root.Element(Ns + "Formulas"));

                FormulaSource? selection = null;
                XElement? selectionElement = root.Element(Ns + "RecordSelection");
                if (selectionElement != null && selectionElement.Value.Trim().Length > 0)
                    selection = new FormulaSource(selectionElement.Value, Location(selectionElement));

                ReadStyles(root.Element(Ns + "Styles"));
                IReadOnlyList<GroupDefinition> groups = ReadGroups(root.Element(Ns + "Groups"));
                IReadOnlyList<SortDefinition> sort = ReadSort(root.Element(Ns + "Sort"));
                IReadOnlyList<RunningTotalDefinition> runningTotals = ReadRunningTotals(root.Element(Ns + "RunningTotals"), groups);
                IReadOnlyList<SectionDefinition> sections = ReadSections(root.Element(Ns + "Sections"), groups);

                foreach (XElement child in root.Elements())
                {
                    string local = child.Name.LocalName;
                    if (child.Name.Namespace != Ns || Array.IndexOf(TopLevel, local) < 0)
                        Error(child, "Unknown element <" + local + "> in <Report>.");
                }

                return new ReportDefinition(name, _file, culture, page, options, data, parameters, formulas, runningTotals, selection, groups, sort, sections);
            }

            private static readonly string[] TopLevel = { "Page", "Options", "Parameters", "Data", "Formulas", "RecordSelection", "Styles", "Groups", "Sort", "RunningTotals", "Sections" };

            private PageSetup ReadPage(XElement? element)
            {
                double width = 595.28, height = 841.89;
                bool landscape = false;
                double[] margins = { 0, 0, 0, 0 };
                if (element == null) return new PageSetup(width, height, false, 0, 0, 0, 0);

                CheckAttributes(element, "size", "orientation", "margins");
                string size = (string?)element.Attribute("size") ?? "A4";
                switch (size)
                {
                    case "A4": width = 595.28; height = 841.89; break;
                    case "A3": width = 841.89; height = 1190.55; break;
                    case "A5": width = 419.53; height = 595.28; break;
                    case "Letter": width = 612; height = 792; break;
                    default: Error(element, "Unknown page size '" + size + "'. Allowed: A4, A3, A5, Letter."); break;
                }

                string orientation = (string?)element.Attribute("orientation") ?? "portrait";
                if (orientation == "landscape") landscape = true;
                else if (orientation != "portrait") Error(element, "orientation must be 'portrait' or 'landscape'.");
                if (landscape)
                {
                    double t = width;
                    width = height;
                    height = t;
                }

                string? marginText = (string?)element.Attribute("margins");
                if (marginText != null)
                {
                    string[] parts = marginText.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length != 1 && parts.Length != 4)
                    {
                        Error(element, "margins takes one value or four values (top right bottom left).");
                    }
                    else
                    {
                        for (int i = 0; i < 4; i++)
                        {
                            string part = parts[parts.Length == 1 ? 0 : i];
                            if (!Units.TryParseLength(part, out margins[i])) Error(element, "Invalid length '" + part + "' in margins.");
                        }
                    }
                }

                return new PageSetup(width, height, landscape, margins[0], margins[1], margins[2], margins[3]);
            }

            private ReportOptions ReadOptions(XElement? element)
            {
                if (element == null) return new ReportOptions(false, false, false);
                CheckAttributes(element, "caseInsensitiveStrings", "convertNullToDefault", "convertOtherNullsToDefault");
                return new ReportOptions(
                    Bool(element, "caseInsensitiveStrings", false),
                    Bool(element, "convertNullToDefault", false),
                    Bool(element, "convertOtherNullsToDefault", false));
            }

            private IReadOnlyList<FormulaDefinition> ReadFormulas(XElement? element)
            {
                var result = new List<FormulaDefinition>();
                if (element == null) return result;
                foreach (XElement f in Children(element, "Formula"))
                {
                    CheckAttributes(f, "name", "type", "status");
                    string? name = Required(f, "name");
                    FieldType type = Type(f, "type");
                    if ((string?)f.Attribute("status") == "untranslated")
                        _diagnostics.Error("SR2201", "Formula '" + name + "' is marked untranslated; rewrite it in the supported subset.", Location(f));
                    if (name == null) continue;
                    if (result.Any(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)))
                        Error(f, "Duplicate formula '" + name + "'.");
                    result.Add(new FormulaDefinition(name, type, new FormulaSource(f.Value, Location(f))));
                }
                return result;
            }

            private IReadOnlyList<RunningTotalDefinition> ReadRunningTotals(XElement? element, IReadOnlyList<GroupDefinition> groups)
            {
                var result = new List<RunningTotalDefinition>();
                if (element == null) return result;
                foreach (XElement r in Children(element, "RunningTotal"))
                {
                    CheckAttributes(r, "name", "fn", "of", "evaluate", "evaluateOn", "evaluateGroup", "evaluateFormula", "reset", "resetOn", "resetGroup", "resetFormula");
                    string? name = Required(r, "name");
                    string? of = Required(r, "of");
                    string fnText = (string?)r.Attribute("fn") ?? "sum";
                    RunningTotalFunction fn = RunningTotalFunction.Sum;
                    switch (fnText)
                    {
                        case "sum": fn = RunningTotalFunction.Sum; break;
                        case "count": fn = RunningTotalFunction.Count; break;
                        case "average": fn = RunningTotalFunction.Average; break;
                        case "minimum": fn = RunningTotalFunction.Minimum; break;
                        case "maximum": fn = RunningTotalFunction.Maximum; break;
                        default: Error(r, "fn must be sum, count, average, minimum or maximum."); break;
                    }
                    var (evaluate, evaluateArgument, evaluateGroup) = Condition(r, "evaluate", groups);
                    var (reset, resetArgument, resetGroup) = Condition(r, "reset", groups);
                    if (name != null && of != null)
                        result.Add(new RunningTotalDefinition(name, fn, new FormulaSource(of, Location(r)), evaluate, evaluateArgument, evaluateGroup, reset, resetArgument, resetGroup));
                }
                return result;
            }

            private (RunningTotalCondition, FormulaSource?, string?) Condition(XElement r, string attribute, IReadOnlyList<GroupDefinition> groups)
            {
                string kind = (string?)r.Attribute(attribute) ?? "none";
                switch (kind)
                {
                    case "none":
                        return (RunningTotalCondition.None, null, null);
                    case "change":
                        {
                            string? on = Required(r, attribute + "On");
                            return (RunningTotalCondition.Change, on == null ? null : new FormulaSource(on, Location(r)), null);
                        }
                    case "group":
                        {
                            string? group = Required(r, attribute + "Group");
                            if (group != null && !groups.Any(g => g.Name == group)) Error(r, "Unknown group '" + group + "'.");
                            return (RunningTotalCondition.Group, null, group);
                        }
                    case "formula":
                        {
                            string? formula = Required(r, attribute + "Formula");
                            return (RunningTotalCondition.Formula, formula == null ? null : new FormulaSource(formula, Location(r)), null);
                        }
                    default:
                        Error(r, attribute + " must be none, change, group or formula.");
                        return (RunningTotalCondition.None, null, null);
                }
            }

            private IReadOnlyList<ParameterDefinition> ReadParameters(XElement? element)
            {
                var result = new List<ParameterDefinition>();
                if (element == null) return result;
                foreach (XElement p in Children(element, "Parameter"))
                {
                    CheckAttributes(p, "name", "type", "default");
                    string? name = Required(p, "name");
                    FieldType type = Type(p, "type");
                    if (name == null) continue;
                    if (result.Any(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)))
                        Error(p, "Duplicate parameter '" + name + "'.");
                    result.Add(new ParameterDefinition(name, type, (string?)p.Attribute("default"), Location(p)));
                }
                return result;
            }

            private DataModel ReadData(XElement? element)
            {
                var tables = new List<TableDefinition>();
                var links = new List<LinkDefinition>();
                if (element == null) return new DataModel(tables, links);

                foreach (XElement child in element.Elements())
                {
                    if (child.Name == Ns + "Table")
                    {
                        CheckAttributes(child, "name", "alias");
                        string? name = Required(child, "name");
                        string alias = (string?)child.Attribute("alias") ?? name ?? "";
                        var fields = new List<FieldDefinition>();
                        foreach (XElement f in Children(child, "Field"))
                        {
                            CheckAttributes(f, "name", "type");
                            string? fieldName = Required(f, "name");
                            FieldType type = Type(f, "type");
                            if (fieldName != null) fields.Add(new FieldDefinition(fieldName, type));
                        }
                        if (name == null) continue;
                        if (tables.Any(t => string.Equals(t.Alias, alias, StringComparison.OrdinalIgnoreCase)))
                            Error(child, "Duplicate table alias '" + alias + "'.");
                        tables.Add(new TableDefinition(name, alias, fields));
                    }
                    else if (child.Name == Ns + "Link")
                    {
                        CheckAttributes(child, "from", "to", "type");
                        FieldRef? from = FieldPath(child, "from");
                        FieldRef? to = FieldPath(child, "to");
                        string typeText = (string?)child.Attribute("type") ?? "inner";
                        LinkType type = LinkType.Inner;
                        if (typeText == "leftOuter") type = LinkType.LeftOuter;
                        else if (typeText != "inner") Error(child, "Link type must be 'inner' or 'leftOuter'.");
                        if (from != null && to != null) links.Add(new LinkDefinition(from, to, type));
                    }
                    else
                    {
                        Error(child, "Unknown element <" + child.Name.LocalName + "> in <Data>.");
                    }
                }

                var model = new DataModel(tables, links);
                foreach (LinkDefinition link in links)
                {
                    if (model.FindField(link.From) == null) Error(element, "Link field " + link.From + " is not declared in <Data>.");
                    if (model.FindField(link.To) == null) Error(element, "Link field " + link.To + " is not declared in <Data>.");
                }
                return model;
            }

            private void ReadStyles(XElement? element)
            {
                if (element == null) return;
                var pending = Children(element, "Style").ToList();
                // basedOn must refer to a style defined earlier or later; resolve iteratively, cycles are an error.
                var resolving = new HashSet<string>(StringComparer.Ordinal);
                var byName = new Dictionary<string, XElement>(StringComparer.Ordinal);
                foreach (XElement s in pending)
                {
                    CheckAttributes(s, "name", "basedOn", "font", "size", "bold", "italic", "underline", "color", "align");
                    string? name = Required(s, "name");
                    if (name == null) continue;
                    if (byName.ContainsKey(name)) Error(s, "Duplicate style '" + name + "'.");
                    else byName.Add(name, s);
                }

                foreach (string name in byName.Keys) Resolve(name);

                TextStyle Resolve(string name)
                {
                    if (_styles.TryGetValue(name, out TextStyle? done)) return done!;
                    XElement s = byName[name];
                    if (!resolving.Add(name))
                    {
                        Error(s, "Style '" + name + "' is based on itself (cycle).");
                        return DefaultStyle;
                    }
                    TextStyle parent = DefaultStyle;
                    string? basedOn = (string?)s.Attribute("basedOn");
                    if (basedOn != null)
                    {
                        if (byName.ContainsKey(basedOn)) parent = Resolve(basedOn);
                        else Error(s, "Unknown style '" + basedOn + "' in basedOn.");
                    }
                    TextStyle style = ApplyStyleAttributes(s, parent);
                    _styles[name] = style;
                    return style;
                }
            }

            private IReadOnlyList<GroupDefinition> ReadGroups(XElement? element)
            {
                var result = new List<GroupDefinition>();
                if (element == null) return result;
                foreach (XElement g in Children(element, "Group"))
                {
                    CheckAttributes(g, "name", "on", "sort");
                    string? name = Required(g, "name");
                    string? on = Required(g, "on");
                    bool descending = SortDirection(g, "sort");
                    if (name != null && on != null) result.Add(new GroupDefinition(name, new FormulaSource(on, Location(g)), descending));
                }
                return result;
            }

            private IReadOnlyList<SortDefinition> ReadSort(XElement? element)
            {
                var result = new List<SortDefinition>();
                if (element == null) return result;
                foreach (XElement by in Children(element, "By"))
                {
                    CheckAttributes(by, "field", "direction");
                    string? field = Required(by, "field");
                    bool descending = SortDirection(by, "direction");
                    if (field != null) result.Add(new SortDefinition(new FormulaSource(field, Location(by)), descending));
                }
                return result;
            }

            private IReadOnlyList<SectionDefinition> ReadSections(XElement? element, IReadOnlyList<GroupDefinition> groups)
            {
                var result = new List<SectionDefinition>();
                if (element == null)
                {
                    _diagnostics.Error("SR1001", "The report has no <Sections>.", new SourceLocation(_file, 0, 0));
                    return result;
                }

                int counter = 0;
                foreach (XElement s in element.Elements())
                {
                    if (s.Name.Namespace != Ns || !Enum.TryParse(s.Name.LocalName, false, out SectionKind kind))
                    {
                        Error(s, "Unknown section <" + s.Name.LocalName + ">.");
                        continue;
                    }

                    CheckAttributes(s, "name", "group", "height", "suppress", "keepTogether", "suppressBlank", "newPageBefore", "newPageAfter",
                        "resetPageNumberAfter", "printAtBottomOfPage", "repeatOnNewPage", "keepGroupTogether", "underlay", "backColor");
                    counter++;
                    string name = (string?)s.Attribute("name") ?? kind + counter.ToString(CultureInfo.InvariantCulture);
                    string? group = (string?)s.Attribute("group");
                    if (kind == SectionKind.GroupHeader || kind == SectionKind.GroupFooter)
                    {
                        if (group == null) Error(s, "<" + kind + "> needs a group attribute.");
                        else if (!groups.Any(g => g.Name == group)) Error(s, "Unknown group '" + group + "'.");
                    }
                    else if (group != null)
                    {
                        Error(s, "Only group headers and footers take a group attribute.");
                    }

                    double height = Length(s, "height", required: true);
                    if (Bool(s, "underlay", false)) Error(s, "underlay is not supported yet (phase 0b).");
                    bool isGroupHeader = kind == SectionKind.GroupHeader;
                    if (!isGroupHeader && (s.Attribute("repeatOnNewPage") != null || s.Attribute("keepGroupTogether") != null))
                        Error(s, "repeatOnNewPage and keepGroupTogether belong to group headers.");
                    var options = new SectionOptions(
                        Bool(s, "suppress", false),
                        Bool(s, "keepTogether", false),
                        Bool(s, "suppressBlank", false),
                        Bool(s, "newPageBefore", false),
                        Bool(s, "newPageAfter", false),
                        Bool(s, "resetPageNumberAfter", false),
                        Bool(s, "printAtBottomOfPage", false),
                        Bool(s, "repeatOnNewPage", false),
                        Bool(s, "keepGroupTogether", false),
                        ReadConditionals(s, SectionConditionals));
                    var elements = new List<ReportElement>();
                    foreach (XElement e in s.Elements())
                    {
                        if (e.Name == Ns + "Conditional") continue;
                        ReportElement? read = ReadElement(e);
                        if (read != null) elements.Add(read);
                    }
                    result.Add(new SectionDefinition(kind, name, group, height, options, elements, Location(s)));
                }
                return result;
            }

            private static readonly string[] SectionConditionals = { "suppress", "newPageBefore", "newPageAfter", "resetPageNumberAfter" };
            private static readonly string[] ElementConditionals = { "suppress" };

            /// <summary>Reads the &lt;Conditional&gt; children; an empty formula (e.g. only a comment) counts as absent.</summary>
            private Conditionals ReadConditionals(XElement parent, string[] allowed)
            {
                var formulas = new Dictionary<string, FormulaSource>(StringComparer.Ordinal);
                foreach (XElement c in parent.Elements(Ns + "Conditional"))
                {
                    CheckAttributes(c, "property");
                    string? property = Required(c, "property");
                    if (property == null) continue;
                    if (Array.IndexOf(allowed, property) < 0)
                    {
                        Error(c, "Conditional property '" + property + "' is not supported here (allowed: " + string.Join(", ", allowed) + ").");
                        continue;
                    }
                    if (formulas.ContainsKey(property)) Error(c, "Duplicate conditional '" + property + "'.");
                    else if (!IsBlankFormula(c.Value)) formulas.Add(property, new FormulaSource(c.Value, Location(c)));
                }
                return formulas.Count == 0 ? Conditionals.None : new Conditionals(formulas);
            }

            private static bool IsBlankFormula(string text)
            {
                foreach (string line in text.Split('\n'))
                {
                    string t = line.Trim();
                    if (t.Length > 0 && !t.StartsWith("//", StringComparison.Ordinal)) return false;
                }
                return true;
            }

            private ElementOptions ReadElementOptions(XElement e)
            {
                int maxLines = 0;
                XAttribute? ml = e.Attribute("maxLines");
                if (ml != null && (!int.TryParse(ml.Value, NumberStyles.None, CultureInfo.InvariantCulture, out maxLines) || maxLines < 0))
                    Error(ml, "maxLines must be a whole number.");
                return new ElementOptions(
                    Bool(e, "suppress", false),
                    Bool(e, "suppressIfDuplicated", false),
                    Bool(e, "canGrow", false),
                    maxLines,
                    ReadConditionals(e, ElementConditionals));
            }

            /// <summary>The static text of a Text element: its first text node (Conditional children are not text).</summary>
            private static string StaticText(XElement e)
            {
                XText? first = e.Nodes().OfType<XText>().FirstOrDefault();
                if (first == null) return "";
                bool hasChildren = e.Elements().Any();
                return hasChildren ? first.Value.TrimEnd('\n', '\r') : first.Value;
            }

            private ReportElement? ReadElement(XElement e)
            {
                string? name = (string?)e.Attribute("name");
                foreach (XElement c in e.Elements())
                    if (c.Name != Ns + "Conditional") Error(c, "Unknown element <" + c.Name.LocalName + "> in <" + e.Name.LocalName + ">.");
                if (e.Name == Ns + "Text")
                {
                    CheckAttributes(e, BoxAttributes);
                    return new TextElement(name, Location(e), ReadElementOptions(e), Length(e, "x", true), Length(e, "y", true), Length(e, "w", true), Length(e, "h", true), ElementStyle(e), StaticText(e));
                }

                if (e.Name == Ns + "Field")
                {
                    CheckAttributes(e, BoxAttributes.Concat(new[] { "value", "format" }).ToArray());
                    string value = Required(e, "value") ?? "";
                    XAttribute? valueAttribute = e.Attribute("value");
                    SourceLocation location = valueAttribute == null ? Location(e) : Location(valueAttribute).Offset("value=\"".Length);
                    return new FieldElement(name, Location(e), ReadElementOptions(e), Length(e, "x", true), Length(e, "y", true), Length(e, "w", true), Length(e, "h", true),
                        ElementStyle(e), new FormulaSource(value, location), (string?)e.Attribute("format"));
                }

                if (e.Name == Ns + "Line")
                {
                    CheckAttributes(e, "name", "x1", "y1", "x2", "y2", "width", "color", "style", "suppress");
                    string styleText = (string?)e.Attribute("style") ?? "solid";
                    LineStyle style = LineStyle.Solid;
                    if (styleText == "dash") style = LineStyle.Dash;
                    else if (styleText == "dot") style = LineStyle.Dot;
                    else if (styleText != "solid") Error(e, "Line style must be solid, dash or dot.");
                    double width = e.Attribute("width") == null ? 1 : Length(e, "width", true);
                    return new LineElement(name, Location(e), ReadElementOptions(e), Length(e, "x1", true), Length(e, "y1", true), Length(e, "x2", true), Length(e, "y2", true),
                        width, Color(e, "color") ?? "#000000", style);
                }

                Error(e, "Unknown element <" + e.Name.LocalName + "> in a section.");
                return null;
            }

            private static readonly string[] BoxAttributes =
                { "name", "x", "y", "w", "h", "style", "font", "size", "bold", "italic", "underline", "color", "align", "keepTogether", "canGrow",
                  "suppress", "suppressIfDuplicated", "maxLines" };

            private TextStyle ElementStyle(XElement e)
            {
                TextStyle parent = DefaultStyle;
                string? styleName = (string?)e.Attribute("style");
                if (styleName != null)
                {
                    if (_styles.TryGetValue(styleName, out TextStyle? s)) parent = s!;
                    else Error(e, "Unknown style '" + styleName + "'.");
                }
                TextStyle style = ApplyStyleAttributes(e, parent);
                if (style.Underline) Error(e, "underline is not supported yet (phase 0b spike).");
                return style;
            }

            private TextStyle ApplyStyleAttributes(XElement e, TextStyle parent)
            {
                string font = (string?)e.Attribute("font") ?? parent.Font;
                double size = e.Attribute("size") == null ? parent.Size : Length(e, "size", true);
                string alignText = (string?)e.Attribute("align") ?? parent.Align.ToString().ToLowerInvariant();
                TextAlign align = TextAlign.Left;
                if (alignText == "center") align = TextAlign.Center;
                else if (alignText == "right") align = TextAlign.Right;
                else if (alignText != "left") Error(e, "align must be left, center or right.");
                return new TextStyle(
                    font,
                    size,
                    Bool(e, "bold", parent.Bold),
                    Bool(e, "italic", parent.Italic),
                    Bool(e, "underline", parent.Underline),
                    Color(e, "color") ?? parent.Color,
                    align);
            }

            // ------------------------------------------------------------------ attribute helpers

            private IEnumerable<XElement> Children(XElement parent, string name)
            {
                foreach (XElement child in parent.Elements())
                {
                    if (child.Name == Ns + name) yield return child;
                    else Error(child, "Unknown element <" + child.Name.LocalName + "> in <" + parent.Name.LocalName + ">.");
                }
            }

            private void CheckAttributes(XElement e, params string[] allowed)
            {
                foreach (XAttribute a in e.Attributes())
                {
                    if (a.IsNamespaceDeclaration) continue;
                    if (a.Name.Namespace != XNamespace.None || Array.IndexOf(allowed, a.Name.LocalName) < 0)
                        Error(a, "Unknown attribute '" + a.Name.LocalName + "' on <" + e.Name.LocalName + ">.");
                }
            }

            private string? Required(XElement e, string name)
            {
                string? value = (string?)e.Attribute(name);
                if (value == null) Error(e, "<" + e.Name.LocalName + "> needs the attribute '" + name + "'.");
                return value;
            }

            private double Length(XElement e, string name, bool required)
            {
                XAttribute? a = e.Attribute(name);
                if (a == null)
                {
                    if (required) Error(e, "<" + e.Name.LocalName + "> needs the attribute '" + name + "'.");
                    return 0;
                }
                if (!Units.TryParseLength(a.Value, out double pt)) Error(a, "Invalid length '" + a.Value + "'.");
                return pt;
            }

            private bool Bool(XElement e, string name, bool defaultValue)
            {
                XAttribute? a = e.Attribute(name);
                if (a == null) return defaultValue;
                if (a.Value == "true") return true;
                if (a.Value == "false") return false;
                Error(a, "'" + name + "' must be true or false.");
                return defaultValue;
            }

            private string? Color(XElement e, string name)
            {
                XAttribute? a = e.Attribute(name);
                if (a == null) return null;
                string v = a.Value;
                bool ok = v.Length == 7 && v[0] == '#' && v.Skip(1).All(IsHex);
                if (!ok) Error(a, "Colors are written #RRGGBB.");
                return ok ? v.ToUpperInvariant() : null;
            }

            private static bool IsHex(char c) => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');

            private FieldType Type(XElement e, string name)
            {
                string? text = Required(e, name);
                switch (text)
                {
                    case null: return FieldType.String;
                    case "string": return FieldType.String;
                    case "number": return FieldType.Number;
                    case "currency": return FieldType.Currency;
                    case "boolean": return FieldType.Boolean;
                    case "date": return FieldType.Date;
                    case "datetime": return FieldType.DateTime;
                    case "time": return FieldType.Time;
                    default:
                        Error(e, "Unknown type '" + text + "'. Allowed: string, number, currency, boolean, date, datetime, time.");
                        return FieldType.String;
                }
            }

            private bool SortDirection(XElement e, string name)
            {
                string text = (string?)e.Attribute(name) ?? "asc";
                if (text == "desc") return true;
                if (text != "asc") Error(e, "'" + name + "' must be asc or desc.");
                return false;
            }

            private FieldRef? FieldPath(XElement e, string name)
            {
                string? text = Required(e, name);
                if (text == null) return null;
                int dot = text.IndexOf('.');
                if (dot <= 0 || dot == text.Length - 1)
                {
                    Error(e, "'" + name + "' must be written alias.field.");
                    return null;
                }
                return new FieldRef(text.Substring(0, dot), text.Substring(dot + 1));
            }

            private SourceLocation Location(XObject o)
            {
                var info = (IXmlLineInfo)o;
                return info.HasLineInfo() ? new SourceLocation(_file, info.LineNumber, info.LinePosition) : new SourceLocation(_file, 0, 0);
            }

            private void Error(XObject o, string message) => _diagnostics.Error("SR1001", message, Location(o));
        }
    }
}
