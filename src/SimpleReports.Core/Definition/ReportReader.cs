using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using SimpleReports.Data;
using SimpleReports.Diagnostics;

namespace SimpleReports.Definition
{
    /// <summary>
    /// Reads <c>*.report.xml</c> into a <see cref="ReportDefinition"/> (architecture §4).
    /// <list type="number">
    /// <item>The file is read with a size limit and without DTDs or external entities (§12, T-SEC-01).</item>
    /// <item>Every element is checked against the facts of the XSD (<see cref="ReportSchema"/>), with English messages.</item>
    /// <item>The object model is built; names and references inside the file are checked.</item>
    /// <item>If nothing was wrong so far, the document is validated against the XSD itself, as a backstop.</item>
    /// </list>
    /// Formulas are parsed and bound later, by the compiler; <see cref="ReportValidator"/> checks the layout rules.
    /// </summary>
    public static class ReportReader
    {
        public const string Namespace = ReportSchema.Namespace;

        /// <summary>The largest report file accepted (§12, T-SEC-01).</summary>
        public const int MaxFileBytes = 16 * 1024 * 1024;

        /// <summary>True for a culture name the runtime knows (e.g. de-DE). With NLS, GetCultureInfo also accepts made-up names.</summary>
        public static bool IsKnownCulture(string name) =>
            name.Length > 0 && CultureInfo.GetCultures(CultureTypes.AllCultures).Any(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));

        public static ReportDefinition? Load(string path, DiagnosticBag diagnostics)
        {
            string fullPath = Path.GetFullPath(path);
            if (!File.Exists(fullPath))
            {
                diagnostics.Error(DiagnosticCodes.NotReadable, "Report file not found: " + fullPath, new SourceLocation(fullPath, 0, 0));
                return null;
            }

            using (FileStream stream = File.OpenRead(fullPath))
                return Load(stream, fullPath, diagnostics);
        }

        public static ReportDefinition? Load(Stream stream, string? fileName, DiagnosticBag diagnostics) =>
            Load(stream, fileName, diagnostics, null);

        /// <summary>
        /// For validation: the definition even when the file has errors in names or references (not in its
        /// structure), so the remaining checks can still report everything at once. Never render it.
        /// </summary>
        internal static ReportDefinition? LoadForValidation(string path, DiagnosticBag diagnostics)
        {
            string fullPath = Path.GetFullPath(path);
            if (!File.Exists(fullPath))
            {
                diagnostics.Error(DiagnosticCodes.NotReadable, "Report file not found: " + fullPath, new SourceLocation(fullPath, 0, 0));
                return null;
            }
            using (FileStream stream = File.OpenRead(fullPath))
                return Load(stream, fullPath, diagnostics, null, partial: true);
        }

        /// <summary>As <see cref="Load(Stream, string, DiagnosticBag)"/>; records every attribute the reader asks for (sync test, T-DEF-01).</summary>
        internal static ReportDefinition? Load(Stream stream, string? fileName, DiagnosticBag diagnostics, ISet<string>? accessLog, bool partial = false)
        {
            string? text = ReadText(stream, fileName, diagnostics);
            if (text == null) return null;

            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = MaxFileBytes,
                IgnoreComments = true,
                IgnoreProcessingInstructions = true,
            };

            XDocument document;
            try
            {
                using (XmlReader reader = XmlReader.Create(new StringReader(text), settings))
                    document = XDocument.Load(reader, LoadOptions.SetLineInfo);
            }
            catch (XmlException ex)
            {
                if (HasDtd(text))
                    diagnostics.Error(DiagnosticCodes.DtdProhibited, "The report file contains a DTD or an entity declaration; they are not allowed.", new SourceLocation(fileName, ex.LineNumber, ex.LinePosition));
                else
                    diagnostics.Error(DiagnosticCodes.NotReadable, "The report file is not well-formed XML: " + ex.Message, new SourceLocation(fileName, ex.LineNumber, ex.LinePosition));
                return null;
            }

            int errorsBefore = diagnostics.Items.Count(d => d.Severity == DiagnosticSeverity.Error);
            var reader2 = new Reader(fileName, text, diagnostics, accessLog);
            ReportDefinition? result = reader2.ReadReport(document.Root!);
            bool readerErrors = diagnostics.Items.Count(d => d.Severity == DiagnosticSeverity.Error) > errorsBefore;
            if (!readerErrors) ValidateAgainstSchema(document, fileName, diagnostics);
            if (partial)
            {
                bool structural = diagnostics.Items.Any(d => d.Severity == DiagnosticSeverity.Error
                    && (d.Code == DiagnosticCodes.SchemaViolation || d.Code == DiagnosticCodes.TextNotAllowed));
                return structural ? null : result;
            }
            return diagnostics.HasErrors ? null : result;
        }

        private static string? ReadText(Stream stream, string? fileName, DiagnosticBag diagnostics)
        {
            var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > MaxFileBytes)
                {
                    diagnostics.Error(DiagnosticCodes.FileTooLarge,
                        "The report file is larger than " + (MaxFileBytes / (1024 * 1024)).ToString(CultureInfo.InvariantCulture) + " MB.", new SourceLocation(fileName, 0, 0));
                    return null;
                }
            }

            byte[] bytes = buffer.ToArray();
            Encoding encoding = DetectEncoding(bytes, out int preamble);
            try
            {
                return new UTF8Encoding(false, true).WebName == encoding.WebName
                    ? new UTF8Encoding(false, true).GetString(bytes, preamble, bytes.Length - preamble)
                    : encoding.GetString(bytes, preamble, bytes.Length - preamble);
            }
            catch (DecoderFallbackException)
            {
                diagnostics.Error(DiagnosticCodes.NotReadable, "The report file is not valid " + encoding.WebName + " text.", new SourceLocation(fileName, 0, 0));
                return null;
            }
        }

        /// <summary>BOM first, then the encoding of the XML declaration (UTF-8, UTF-16, US-ASCII, ISO-8859-1); UTF-8 by default.</summary>
        private static Encoding DetectEncoding(byte[] bytes, out int preamble)
        {
            preamble = 0;
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) { preamble = 3; return Encoding.UTF8; }
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) { preamble = 2; return Encoding.Unicode; }
            if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF) { preamble = 2; return Encoding.BigEndianUnicode; }

            string head = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 200));
            int at = head.IndexOf("encoding=", StringComparison.Ordinal);
            if (at >= 0 && head.StartsWith("<?xml", StringComparison.Ordinal))
            {
                int start = at + 10;
                int end = start < head.Length ? head.IndexOfAny(new[] { '"', '\'' }, start) : -1;
                if (end > start)
                {
                    switch (head.Substring(start, end - start).ToLowerInvariant())
                    {
                        case "us-ascii": return Encoding.ASCII;
                        case "iso-8859-1":
                        case "latin1": return Encoding.GetEncoding(28591);
                    }
                }
            }
            return Encoding.UTF8;
        }

        private static bool HasDtd(string text)
        {
            int root = text.IndexOf("<Report", StringComparison.Ordinal);
            string prolog = root < 0 ? text : text.Substring(0, root);
            return prolog.IndexOf("<!DOCTYPE", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("<!ENTITY", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void ValidateAgainstSchema(XDocument document, string? fileName, DiagnosticBag diagnostics)
        {
            XmlSchemaSet schemas = ReportSchema.CreateSchemaSet();
            document.Validate(schemas, (sender, e) =>
            {
                if (e.Severity != XmlSeverityType.Error) return;
                var info = sender as IXmlLineInfo;
                int line = info != null && info.HasLineInfo() ? info.LineNumber : e.Exception?.LineNumber ?? 0;
                int column = info != null && info.HasLineInfo() ? info.LinePosition : e.Exception?.LinePosition ?? 0;
                string message = e.Message.Replace(" in namespace '" + Namespace + "'", "");
                diagnostics.Error(DiagnosticCodes.SchemaViolation, "Schema: " + message, new SourceLocation(fileName, line, column));
            });
        }

        // =====================================================================================

        private sealed class Reader
        {
            private static readonly XNamespace Ns = Namespace;

            private readonly string? _file;
            private readonly DiagnosticBag _diagnostics;
            private readonly ISet<string>? _accessLog;
            private readonly RawText _raw;
            private readonly Dictionary<string, TextStyle> _styles = new Dictionary<string, TextStyle>(StringComparer.Ordinal);
            private readonly HashSet<string> _subreportNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            private int _subreportDepth;
            private readonly HashSet<XElement> _entered = new HashSet<XElement>();

            public Reader(string? file, string text, DiagnosticBag diagnostics, ISet<string>? accessLog)
            {
                _file = file;
                _diagnostics = diagnostics;
                _accessLog = accessLog;
                _raw = new RawText(file, text);
            }

            public ReportDefinition? ReadReport(XElement root)
            {
                if (root.Name != Ns + "Report")
                {
                    Error(root, DiagnosticCodes.SchemaViolation, "The root element must be <Report xmlns=\"" + Namespace + "\">, not <" + root.Name.LocalName + ">.");
                    return null;
                }
                Enter(root);

                string name = Str(root, "name") ?? "";
                Str(root, "version");
                string? culture = Str(root, "culture");
                if (culture != null && !IsCulture(culture))
                    Error(Attribute(root, "culture")!, DiagnosticCodes.SchemaViolation, "Unknown culture '" + culture + "'. Use a culture name such as de-DE or en-US.");

                PageSetup page = ReadPage(Child(root, "Page"));
                ReportOptions options = ReadOptions(Child(root, "Options"));
                ReadStyles(Child(root, "Styles"));
                return ReadBody(root, name, culture, page, options, isSubreport: false);
            }

            private static bool IsCulture(string name) => IsKnownCulture(name);

            /// <summary>The report body shared by reports and subreports.</summary>
            private ReportDefinition ReadBody(XElement container, string name, string? culture, PageSetup page, ReportOptions options, bool isSubreport)
            {
                IReadOnlyList<ParameterDefinition> parameters = ReadParameters(Child(container, "Parameters"));
                DataModel data = ReadData(Child(container, "Data"));
                SampleData? sampleData = ReadSampleData(Child(container, "SampleData"), data);
                IReadOnlyList<FormulaDefinition> formulas = ReadFormulas(Child(container, "Formulas"));

                FormulaSource? selection = null;
                XElement? selectionElement = Child(container, "RecordSelection");
                if (selectionElement != null && !IsBlankFormula(selectionElement.Value))
                    selection = ElementFormula(selectionElement);

                IReadOnlyList<GroupDefinition> groups = ReadGroups(Child(container, "Groups"));
                IReadOnlyList<SortDefinition> sort = ReadSort(Child(container, "Sort"));
                var aggregateNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                IReadOnlyList<SummaryDefinition> summaries = ReadSummaries(Child(container, "Summaries"), groups, aggregateNames);
                IReadOnlyList<RunningTotalDefinition> runningTotals = ReadRunningTotals(Child(container, "RunningTotals"), groups, aggregateNames);

                XElement? sectionsElement = Child(container, "Sections");
                IReadOnlyList<SectionDefinition> sections = sectionsElement == null
                    ? Array.Empty<SectionDefinition>()
                    : ReadSections(sectionsElement, groups, page, options, culture);
                if (sectionsElement == null)
                    Error(container, DiagnosticCodes.SchemaViolation, "<" + container.Name.LocalName + "> needs a <Sections> element.");

                return new ReportDefinition(name, _file, culture, page, options, data, parameters, formulas, summaries, runningTotals,
                    selection, groups, sort, sections, isSubreport, sampleData);
            }

            /// <summary>
            /// Inline sample rows (spec C8). Checked now, so that <c>sr validate</c> reports them: the text must be JSON or
            /// CSV rows (SR3022), every column a declared field (SR1028), every value convertible to its field's type (SR3021).
            /// </summary>
            private SampleData? ReadSampleData(XElement? element, DataModel data)
            {
                if (element == null) return null;
                bool csv = Str(element, "format") == "csv";
                XText? first = element.Nodes().OfType<XText>().FirstOrDefault(t => t.Value.Trim().Length > 0);
                SourceLocation location = first != null ? _raw.ElementText(first) : Location(element);
                var sample = new SampleData(csv, Dedent(element.Value), Location(element));
                RowSource rows;
                try
                {
                    rows = sample.ToRowSource();
                }
                catch (ReportException ex)
                {
                    foreach (Diagnostic d in ex.Diagnostics) _diagnostics.Error(d.Code, "<SampleData>: " + d.Message, location);
                    return sample;
                }

                var fields = new List<RowField>();
                foreach (string column in rows.Columns)
                {
                    int dot = column.IndexOf('.');
                    FieldRef? field = dot > 0 ? new FieldRef(column.Substring(0, dot), column.Substring(dot + 1)) : null;
                    FieldDefinition? declared = field != null ? data.FindField(field) : null;
                    if (declared == null)
                    {
                        string fieldNames = string.Join(", ", data.Tables.SelectMany(t => t.Fields.Select(f => t.Alias + "." + f.Name)).Take(12));
                        _diagnostics.Warning(DiagnosticCodes.SampleDataColumn, "<SampleData> has the column '" + column + "', which is not a field declared in <Data>; it is ignored. "
                            + (fieldNames.Length > 0 ? "Name columns alias.field, e.g. " + fieldNames + "." : "The report declares no fields."), location);
                        continue;
                    }
                    if (!fields.Any(f => f.Field.Equals(field))) fields.Add(new RowField(field!, declared.Type));
                }
                try
                {
                    rows.ToRowSet(fields, int.MaxValue, System.Threading.CancellationToken.None);
                }
                catch (ReportException ex)
                {
                    foreach (Diagnostic d in ex.Diagnostics) _diagnostics.Error(d.Code, "<SampleData>: " + d.Message, location);
                }
                return sample;
            }

            /// <summary>The element text without its leading and trailing blank lines and without the indentation all lines share (CSV header names).</summary>
            private static string Dedent(string text)
            {
                List<string> lines = text.Replace("\r\n", "\n").Split('\n').ToList();
                while (lines.Count > 0 && lines[0].Trim().Length == 0) lines.RemoveAt(0);
                while (lines.Count > 0 && lines[lines.Count - 1].Trim().Length == 0) lines.RemoveAt(lines.Count - 1);
                int indent = lines.Where(l => l.Trim().Length > 0).Select(l => l.Length - l.TrimStart(' ', '\t').Length).DefaultIfEmpty(0).Min();
                return string.Join("\n", lines.Select(l => l.Length >= indent ? l.Substring(indent) : l.TrimStart(' ', '\t'))) + "\n";
            }

            // ------------------------------------------------------------------ page, options

            private PageSetup ReadPage(XElement? element)
            {
                if (element == null) return new PageSetup(595.3, 841.9, false, 0, 0, 0, 0);

                string? size = Str(element, "size");
                XAttribute? widthAttribute = Attribute(element, "width");
                XAttribute? heightAttribute = Attribute(element, "height");
                double width = 595.3, height = 841.9;
                if (widthAttribute != null || heightAttribute != null)
                {
                    width = Len(element, "width", 0);
                    height = Len(element, "height", 0);
                    if (size != null)
                        Error(element, DiagnosticCodes.InvalidPageSize, "<Page> takes either size or width and height, not both.");
                    else if (widthAttribute == null || heightAttribute == null)
                        Error(element, DiagnosticCodes.InvalidPageSize, "<Page> needs both width and height for a custom paper size.");
                    else if (width <= 0 || height <= 0)
                        Error(element, DiagnosticCodes.InvalidPageSize, "Page width and height must be positive.");
                }
                else
                {
                    // Crystal's sizes are whole twips (T-LAY-18): A3 16838 x 23810, A4 11906 x 16838, A5 8390 x 11906; the
                    // others, in inches, are whole twips anyway.
                    switch (size ?? "A4")
                    {
                        case "A3": width = 841.9; height = 1190.5; break;
                        case "A4": width = 595.3; height = 841.9; break;
                        case "A5": width = 419.5; height = 595.3; break;
                        case "Letter": width = 612; height = 792; break;
                        case "Legal": width = 612; height = 1008; break;
                        case "FanfoldGerman": width = 612; height = 864; break;
                        case "FanfoldGermanLegal": width = 612; height = 936; break;
                    }
                }

                bool landscape = Str(element, "orientation") == "landscape";
                if (landscape)
                {
                    double t = width;
                    width = height;
                    height = t;
                }

                Thickness margins = Box4(element, "margins");
                return new PageSetup(width, height, landscape, margins.Top, margins.Right, margins.Bottom, margins.Left);
            }

            private ReportOptions ReadOptions(XElement? element)
            {
                if (element == null) return ReportOptions.Default;
                return new ReportOptions(
                    Bool(element, "caseInsensitiveStrings", false),
                    Bool(element, "convertNullToDefault", false),
                    Bool(element, "convertOtherNullsToDefault", false),
                    Bool(element, "suppressIfNoRecords", false));
            }

            // ------------------------------------------------------------------ parameters, data, formulas

            private IReadOnlyList<ParameterDefinition> ReadParameters(XElement? element)
            {
                var result = new List<ParameterDefinition>();
                if (element == null) return result;
                foreach (XElement p in Children(element))
                {
                    string? name = Str(p, "name");
                    FieldType type = Type(p, "type");
                    string? defaultValue = Str(p, "default");
                    if (name == null) continue;
                    if (result.Any(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)))
                        Error(p, DiagnosticCodes.DuplicateName, "Duplicate parameter '" + name + "'.");
                    if (defaultValue != null && !ParameterValues.TryParseInvariant(defaultValue, type, out _))
                        Error(Attribute(p, "default")!, DiagnosticCodes.ParameterConversion,
                            "The default '" + defaultValue + "' of parameter '" + name + "' is not a valid " + TypeName(type) + " (" + ParameterValues.Notation(type) + ").");
                    result.Add(new ParameterDefinition(name, type, defaultValue, Location(p)));
                }
                return result;
            }

            private DataModel ReadData(XElement? element)
            {
                var tables = new List<TableDefinition>();
                var links = new List<LinkDefinition>();
                if (element == null) return new DataModel(tables, links);

                var linkElements = new List<(XElement Element, LinkDefinition Link)>();
                foreach (XElement child in Children(element))
                {
                    if (child.Name.LocalName == "Table")
                    {
                        string? name = Str(child, "name");
                        string alias = Str(child, "alias") ?? name ?? "";
                        var fields = new List<FieldDefinition>();
                        foreach (XElement f in Children(child))
                        {
                            string? fieldName = Str(f, "name");
                            FieldType type = Type(f, "type");
                            if (fieldName == null) continue;
                            if (fields.Any(x => string.Equals(x.Name, fieldName, StringComparison.OrdinalIgnoreCase)))
                                Error(f, DiagnosticCodes.DuplicateName, "Field '" + fieldName + "' is declared twice in table '" + alias + "'.");
                            else
                                fields.Add(new FieldDefinition(fieldName, type));
                        }
                        if (name == null) continue;
                        if (tables.Any(t => string.Equals(t.Alias, alias, StringComparison.OrdinalIgnoreCase)))
                            Error(child, DiagnosticCodes.DuplicateName, "Duplicate table alias '" + alias + "'.");
                        tables.Add(new TableDefinition(name, alias, fields));
                    }
                    else if (child.Name.LocalName == "Link")
                    {
                        FieldRef? from = FieldPath(child, "from");
                        FieldRef? to = FieldPath(child, "to");
                        LinkType type = Str(child, "type") == "leftOuter" ? LinkType.LeftOuter : LinkType.Inner;
                        if (from != null && to != null)
                        {
                            var link = new LinkDefinition(from, to, type, Bool(child, "enforced", true));
                            links.Add(link);
                            linkElements.Add((child, link));
                        }
                    }
                }

                var model = new DataModel(tables, links);
                foreach (var (linkElement, link) in linkElements)
                {
                    if (model.FindField(link.From) == null)
                        Error(Attribute(linkElement, "from")!, DiagnosticCodes.LinkFieldNotDeclared, "Link field " + link.From + " is not declared in <Data>.");
                    if (model.FindField(link.To) == null)
                        Error(Attribute(linkElement, "to")!, DiagnosticCodes.LinkFieldNotDeclared, "Link field " + link.To + " is not declared in <Data>.");
                }
                return model;
            }

            private IReadOnlyList<FormulaDefinition> ReadFormulas(XElement? element)
            {
                var result = new List<FormulaDefinition>();
                if (element == null) return result;
                foreach (XElement f in Children(element))
                {
                    string? name = Str(f, "name");
                    FieldType type = Type(f, "type");
                    bool untranslated = Str(f, "status") == "untranslated";
                    if (untranslated)
                        Error(f, DiagnosticCodes.UntranslatedFormula, "Formula '" + name + "' is marked untranslated; rewrite it in the supported formula language and remove status=\"untranslated\".");
                    if (name == null) continue;
                    if (result.Any(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)))
                        Error(f, DiagnosticCodes.DuplicateName, "Duplicate formula '" + name + "'.");
                    // An untranslated formula is not compiled: SR2201 says all there is to say about it.
                    FormulaSource text = ElementFormula(f);
                    result.Add(new FormulaDefinition(name, type, untranslated ? new FormulaSource("", text.Location) : text));
                }
                return result;
            }

            // ------------------------------------------------------------------ styles

            private void ReadStyles(XElement? element)
            {
                if (element == null) return;
                var byName = new Dictionary<string, XElement>(StringComparer.Ordinal);
                foreach (XElement s in Children(element))
                {
                    string? name = Str(s, "name");
                    if (name == null) continue;
                    if (byName.ContainsKey(name)) Error(s, DiagnosticCodes.DuplicateName, "Duplicate style '" + name + "'.");
                    else byName.Add(name, s);
                }

                var resolving = new HashSet<string>(StringComparer.Ordinal);
                foreach (string name in byName.Keys) Resolve(name);

                TextStyle Resolve(string name)
                {
                    if (_styles.TryGetValue(name, out TextStyle? done)) return done!;
                    XElement s = byName[name];
                    if (!resolving.Add(name))
                    {
                        Error(s, DiagnosticCodes.StyleCycle, "Style '" + name + "' is based on itself (cycle).");
                        return TextStyle.Default;
                    }
                    TextStyle parent = TextStyle.Default;
                    string? basedOn = Str(s, "basedOn");
                    if (basedOn != null)
                    {
                        if (byName.ContainsKey(basedOn)) parent = Resolve(basedOn);
                        else Error(Attribute(s, "basedOn")!, DiagnosticCodes.UnknownStyle, "Unknown style '" + basedOn + "' in basedOn." + Suggestion(basedOn, byName.Keys), Closest(basedOn, byName.Keys));
                    }
                    TextStyle style = ApplyTextProperties(s, parent, Str(s, "format") ?? parent.Format);
                    _styles[name] = style;
                    return style;
                }
            }

            private TextStyle ApplyTextProperties(XElement e, TextStyle parent, string? format)
            {
                string? align = Str(e, "align");
                string? vAlign = Str(e, "vAlign");
                return new TextStyle(
                    Str(e, "font") ?? parent.Font,
                    Attribute(e, "size") == null ? parent.Size : Len(e, "size", parent.Size),
                    Bool(e, "bold", parent.Bold),
                    Bool(e, "italic", parent.Italic),
                    Bool(e, "underline", parent.Underline),
                    Bool(e, "strike", parent.Strike),
                    Color(e, "color") ?? parent.Color,
                    Color(e, "backColor") ?? parent.BackColor,
                    align == null ? parent.Align : align == "center" ? TextAlign.Center : align == "right" ? TextAlign.Right : TextAlign.Left,
                    vAlign == null ? parent.VerticalAlign : vAlign == "middle" ? VerticalAlign.Middle : vAlign == "bottom" ? VerticalAlign.Bottom : VerticalAlign.Top,
                    format);
            }

            private TextStyle ElementStyle(XElement e, string? format)
            {
                TextStyle parent = TextStyle.Default;
                string? styleName = Str(e, "style");
                if (styleName != null)
                {
                    if (_styles.TryGetValue(styleName, out TextStyle? s)) parent = s!;
                    else Error(Attribute(e, "style")!, DiagnosticCodes.UnknownStyle, "Unknown style '" + styleName + "'." + Suggestion(styleName, _styles.Keys), Closest(styleName, _styles.Keys));
                }
                return ApplyTextProperties(e, parent, format ?? parent.Format);
            }

            // ------------------------------------------------------------------ groups, sort, summaries, running totals

            private IReadOnlyList<GroupDefinition> ReadGroups(XElement? element)
            {
                var result = new List<GroupDefinition>();
                if (element == null) return result;
                foreach (XElement g in Children(element))
                {
                    string? name = Str(g, "name");
                    FormulaSource? on = AttributeFormula(g, "on");
                    bool descending = Str(g, "sort") == "desc";
                    bool keepTogether = Bool(g, "keepTogether", false);
                    if (name == null || on == null) continue;
                    if (result.Any(x => x.Name == name)) Error(g, DiagnosticCodes.DuplicateName, "Duplicate group '" + name + "'.");
                    result.Add(new GroupDefinition(name, on, descending, keepTogether, Location(g)));
                }
                return result;
            }

            private IReadOnlyList<SortDefinition> ReadSort(XElement? element)
            {
                var result = new List<SortDefinition>();
                if (element == null) return result;
                foreach (XElement by in Children(element))
                {
                    FormulaSource? field = AttributeFormula(by, "field");
                    bool descending = Str(by, "direction") == "desc";
                    if (field != null) result.Add(new SortDefinition(field, descending));
                }
                return result;
            }

            private IReadOnlyList<SummaryDefinition> ReadSummaries(XElement? element, IReadOnlyList<GroupDefinition> groups, HashSet<string> names)
            {
                var result = new List<SummaryDefinition>();
                if (element == null) return result;
                foreach (XElement s in Children(element))
                {
                    string? name = Str(s, "name");
                    AggregateFunction fn = Aggregate(s, "fn");
                    FormulaSource? of = AttributeFormula(s, "of");
                    string? scope = Str(s, "scope");
                    string? group = scope == "report" ? null : scope;
                    if (group != null && !groups.Any(g => g.Name == group))
                        Error(Attribute(s, "scope")!, DiagnosticCodes.UnknownGroup, "Unknown summary scope '" + group + "': use report or the name of a group." + Suggestion(group, groups.Select(g => g.Name)), Closest(group, groups.Select(g => g.Name)));
                    if (name == null || of == null) continue;
                    if (!names.Add(name)) Error(s, DiagnosticCodes.DuplicateName, "Duplicate summary or running total '" + name + "'.");
                    result.Add(new SummaryDefinition(name, fn, of, group, Location(s)));
                }
                return result;
            }

            private IReadOnlyList<RunningTotalDefinition> ReadRunningTotals(XElement? element, IReadOnlyList<GroupDefinition> groups, HashSet<string> names)
            {
                var result = new List<RunningTotalDefinition>();
                if (element == null) return result;
                foreach (XElement r in Children(element))
                {
                    string? name = Str(r, "name");
                    FormulaSource? of = AttributeFormula(r, "of");
                    AggregateFunction fn = Attribute(r, "fn") == null ? AggregateFunction.Sum : Aggregate(r, "fn");
                    var (evaluate, evaluateArgument, evaluateGroup) = Condition(r, "evaluate", groups);
                    var (reset, resetArgument, resetGroup) = Condition(r, "reset", groups);
                    if (name == null || of == null) continue;
                    if (!names.Add(name)) Error(r, DiagnosticCodes.DuplicateName, "Duplicate summary or running total '" + name + "'.");
                    result.Add(new RunningTotalDefinition(name, fn, of, evaluate, evaluateArgument, evaluateGroup, reset, resetArgument, resetGroup, Location(r)));
                }
                return result;
            }

            private (RunningTotalCondition, FormulaSource?, string?) Condition(XElement r, string attribute, IReadOnlyList<GroupDefinition> groups)
            {
                string kind = Str(r, attribute) ?? "none";
                FormulaSource? on = AttributeFormula(r, attribute + "On");
                string? group = Str(r, attribute + "Group");
                FormulaSource? formula = AttributeFormula(r, attribute + "Formula");
                string needed = kind == "change" ? attribute + "On" : kind == "group" ? attribute + "Group" : kind == "formula" ? attribute + "Formula" : "";
                foreach (string other in new[] { attribute + "On", attribute + "Group", attribute + "Formula" })
                {
                    if (other == needed && Attribute(r, other) == null)
                        Error(r, DiagnosticCodes.SchemaViolation, attribute + "=\"" + kind + "\" needs the attribute '" + other + "'.");
                    else if (other != needed && Attribute(r, other) != null)
                        Error(Attribute(r, other)!, DiagnosticCodes.SchemaViolation, "'" + other + "' only applies with " + attribute + "=\"" + OtherKind(other, attribute) + "\".");
                }

                switch (kind)
                {
                    case "change":
                        return (RunningTotalCondition.Change, on, null);
                    case "group":
                        if (group != null && !groups.Any(g => g.Name == group))
                            Error(Attribute(r, attribute + "Group")!, DiagnosticCodes.UnknownGroup, "Unknown group '" + group + "'." + Suggestion(group, groups.Select(g => g.Name)), Closest(group, groups.Select(g => g.Name)));
                        return (RunningTotalCondition.Group, null, group);
                    case "formula":
                        return (RunningTotalCondition.Formula, formula, null);
                    default:
                        return (RunningTotalCondition.None, null, null);
                }
            }

            private static string OtherKind(string other, string attribute) =>
                other == attribute + "On" ? "change" : other == attribute + "Group" ? "group" : "formula";

            // ------------------------------------------------------------------ sections

            private IReadOnlyList<SectionDefinition> ReadSections(XElement element, IReadOnlyList<GroupDefinition> groups, PageSetup page, ReportOptions options, string? culture)
            {
                var result = new List<SectionDefinition>();
                var names = new HashSet<string>(StringComparer.Ordinal);
                int counter = 0;
                foreach (XElement s in Children(element))
                {
                    if (!Enum.TryParse(s.Name.LocalName, false, out SectionKind kind)) continue;
                    counter++;
                    string? explicitName = Str(s, "name");
                    string name = explicitName ?? kind + counter.ToString(CultureInfo.InvariantCulture);
                    if (!names.Add(name)) Error(s, DiagnosticCodes.DuplicateName, "Duplicate section name '" + name + "'.");

                    bool groupSection = kind == SectionKind.GroupHeader || kind == SectionKind.GroupFooter;
                    string? group = groupSection ? Str(s, "group") : null;
                    if (group != null && !groups.Any(g => g.Name == group))
                        Error(Attribute(s, "group")!, DiagnosticCodes.UnknownGroup, "Unknown group '" + group + "'." + Suggestion(group, groups.Select(g => g.Name)), Closest(group, groups.Select(g => g.Name)));

                    double height = Len(s, "height", 0);
                    var sectionOptions = new SectionOptions(
                        Bool(s, "suppress", false),
                        Bool(s, "keepTogether", false),
                        Bool(s, "areaKeepTogether", false),
                        Bool(s, "suppressBlank", false),
                        Bool(s, "newPageBefore", false),
                        Bool(s, "newPageAfter", false),
                        Bool(s, "resetPageNumberAfter", false),
                        Bool(s, "printAtBottomOfPage", false),
                        kind == SectionKind.GroupHeader && Bool(s, "repeatOnNewPage", false),
                        Bool(s, "underlay", false),
                        Color(s, "backColor"),
                        ReadConditionals(s));

                    var elements = new List<ReportElement>();
                    foreach (XElement e in Children(s))
                    {
                        if (e.Name.LocalName == "Conditional") continue;
                        ReportElement? read = ReadElement(e, page, options, culture);
                        if (read != null) elements.Add(read);
                    }
                    result.Add(new SectionDefinition(kind, name, group, height, sectionOptions, elements, Location(s)));
                }
                return result;
            }

            /// <summary>Reads the &lt;Conditional&gt; children; an empty formula (e.g. only a comment) counts as absent.</summary>
            private Conditionals ReadConditionals(XElement parent)
            {
                var formulas = new Dictionary<string, FormulaSource>(StringComparer.Ordinal);
                foreach (XElement c in parent.Elements(Ns + "Conditional"))
                {
                    Enter(c);
                    string? property = Str(c, "property");
                    if (property == null) continue;
                    if (formulas.ContainsKey(property)) Error(c, DiagnosticCodes.DuplicateName, "Duplicate conditional '" + property + "'.");
                    else if (!IsBlankFormula(c.Value)) formulas.Add(property, ElementFormula(c));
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

            // ------------------------------------------------------------------ elements

            private ReportElement? ReadElement(XElement e, PageSetup page, ReportOptions options, string? culture)
            {
                string? name = Str(e, "name");
                switch (e.Name.LocalName)
                {
                    case "Text":
                        {
                            var (x, y, w, h) = BoxAttributes(e);
                            ElementOptions elementOptions = Options(e, Bool(e, "canGrow", false), false, text: true, keepTogether: true);
                            return new TextElement(name, Location(e), elementOptions, x, y, w, h, ElementStyle(e, null), Border(e), Box4(e, "padding"), Rotation(e), StaticText(e));
                        }

                    case "Field":
                        {
                            var (x, y, w, h) = BoxAttributes(e);
                            ElementOptions elementOptions = Options(e, Bool(e, "canGrow", false), Bool(e, "suppressIfDuplicated", false), text: true, keepTogether: true);
                            FormulaSource value = AttributeFormula(e, "value") ?? new FormulaSource("", Location(e));
                            string? format = Str(e, "format");
                            string? nullText = Str(e, "nullText");
                            if (e.Nodes().OfType<XText>().Any(t => t.Value.Trim().Length > 0))
                                Error(e, DiagnosticCodes.TextNotAllowed, "<Field> takes no text; its value is the formula in the value attribute.");
                            TextStyle style = ElementStyle(e, format);
                            return new FieldElement(name, Location(e), elementOptions, x, y, w, h, style, Border(e), Box4(e, "padding"), Rotation(e), value, style.Format, nullText, Bool(e, "allowClipping", false));
                        }

                    case "Line":
                        return new LineElement(name, Location(e), Options(e, false, false, text: false, keepTogether: false),
                            Len(e, "x1", 0), Len(e, "y1", 0), Len(e, "x2", 0), Len(e, "y2", 0),
                            Len(e, "width", 1), Color(e, "color") ?? "#000000", LineStyleOf(e), Str(e, "toSection"));

                    case "Box":
                        {
                            var (x, y, w, h) = BoxAttributes(e);
                            return new BoxElement(name, Location(e), Options(e, false, false, text: false, keepTogether: false), x, y, w, h,
                                Len(e, "width", 1), Color(e, "color") ?? "#000000", LineStyleOf(e), Color(e, "backColor"), Len(e, "cornerRadius", 0), Str(e, "toSection"));
                        }

                    case "Image":
                        {
                            var (x, y, w, h) = BoxAttributes(e);
                            string source = Str(e, "src") ?? "";
                            string? fitText = Str(e, "fit");
                            ImageFit fit = fitText == "contain" ? ImageFit.Contain : fitText == "none" ? ImageFit.None : ImageFit.Fill;
                            return new ImageElement(name, Location(e), Options(e, false, false, text: false, keepTogether: true), x, y, w, h, source, fit);
                        }

                    case "Subreport":
                        return ReadSubreport(e, name ?? "", page, options, culture);

                    default:
                        return null;
                }
            }

            private SubreportElement ReadSubreport(XElement e, string name, PageSetup page, ReportOptions options, string? culture)
            {
                var (x, y, w, h) = BoxAttributes(e);
                ElementOptions elementOptions = Options(e, false, false, text: false, keepTogether: true);
                bool suppressBlank = Bool(e, "suppressBlank", false);
                Border border = Border(e);
                SubreportFetch fetch = Str(e, "fetch") == "perInstance" ? SubreportFetch.PerInstance : SubreportFetch.Shared;
                if (name.Length > 0 && !_subreportNames.Add(name)) Error(e, DiagnosticCodes.DuplicateName, "Duplicate subreport name '" + name + "'.");

                // As in Crystal, a subreport cannot contain another subreport.
                if (_subreportDepth > 0)
                    Error(e, DiagnosticCodes.NestedSubreport, "Subreport '" + name + "' is inside another subreport. Crystal allows one level of subreports; move it into the main report.");

                // The subreport's sections lie inside its box: its page is the box width with no margins.
                var subPage = new PageSetup(w, page.Height, page.Landscape, 0, 0, 0, 0);
                _subreportDepth++;
                ReportDefinition body = ReadBody(e, name, culture, subPage, options, isSubreport: true);
                _subreportDepth--;

                var links = new List<SubreportLink>();
                foreach (XElement link in e.Elements(Ns + "SubreportLink"))
                {
                    Enter(link);
                    FormulaSource? parentField = AttributeFormula(link, "parentField");
                    string? parameter = Str(link, "parameter");
                    FormulaSource? field = AttributeFormula(link, "field");
                    if (parentField == null || parameter == null) continue;
                    if (!IsPlainField(parentField.Text))
                        Error(Attribute(link, "parentField")!, DiagnosticCodes.InvalidSubreportLink, "parentField must be a field of the parent report, written {alias.field}.");
                    if (field != null && !IsPlainField(field.Text))
                        Error(Attribute(link, "field")!, DiagnosticCodes.InvalidSubreportLink, "field must be a field of the subreport, written {alias.field}.");
                    if (!body.Parameters.Any(p => string.Equals(p.Name, parameter, StringComparison.OrdinalIgnoreCase)))
                        Error(Attribute(link, "parameter")!, DiagnosticCodes.InvalidSubreportLink,
                            "Subreport '" + name + "' declares no parameter '" + parameter + "'." + Suggestion(parameter, body.Parameters.Select(p => p.Name)), Closest(parameter, body.Parameters.Select(p => p.Name)));
                    links.Add(new SubreportLink(parentField, parameter, field, Location(link)));
                }

                return new SubreportElement(name, Location(e), elementOptions, x, y, w, h, suppressBlank, fetch, links, body, border);
            }

            private static bool IsPlainField(string text)
            {
                string t = text.Trim();
                return t.Length > 4 && t[0] == '{' && t[t.Length - 1] == '}' && t.IndexOf('.') > 1 && t.IndexOf('{', 1) < 0 && t[1] != '@' && t[1] != '?' && t[1] != '#';
            }

            private (double X, double Y, double W, double H) BoxAttributes(XElement e) =>
                (Len(e, "x", 0), Len(e, "y", 0), Len(e, "w", 0), Len(e, "h", 0));

            private ElementOptions Options(XElement e, bool canGrow, bool suppressIfDuplicated, bool text, bool keepTogether)
            {
                int maxLines = 0;
                string? ml = text ? Str(e, "maxLines") : null;
                if (ml != null && !int.TryParse(ml, NumberStyles.None, CultureInfo.InvariantCulture, out maxLines))
                    Error(Attribute(e, "maxLines")!, DiagnosticCodes.SchemaViolation, "maxLines must be a whole number of 0 or more.");
                return new ElementOptions(Bool(e, "suppress", false), suppressIfDuplicated, canGrow, maxLines, !keepTogether || Bool(e, "keepTogether", true), ReadConditionals(e));
            }

            private Border Border(XElement e)
            {
                string? text = Str(e, "border");
                string color = Color(e, "borderColor") ?? "#000000";
                if (text == null) return color == "#000000" ? Definition.Border.None : new Border(BorderLine.None, BorderLine.None, BorderLine.None, BorderLine.None, color);
                BorderLine[] sides = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(ParseBorderLine).ToArray();
                if (sides.Length == 1) sides = new[] { sides[0], sides[0], sides[0], sides[0] };
                if (sides.Length != 4) return Definition.Border.None;
                return new Border(sides[0], sides[1], sides[2], sides[3], color);
            }

            private static BorderLine ParseBorderLine(string text)
            {
                switch (text)
                {
                    case "solid": return BorderLine.Solid;
                    case "double": return BorderLine.Double;
                    case "dash": return BorderLine.Dash;
                    case "dot": return BorderLine.Dot;
                    default: return BorderLine.None;
                }
            }

            private int Rotation(XElement e)
            {
                string? text = Str(e, "rotation");
                return text == "90" ? 90 : text == "270" ? 270 : 0;
            }

            private LineStyle LineStyleOf(XElement e)
            {
                string? text = Str(e, "style");
                return text == "dash" ? LineStyle.Dash : text == "dot" ? LineStyle.Dot : LineStyle.Solid;
            }

            /// <summary>The static text of a Text element. With Conditional children, blank text nodes are layout and the text is trimmed.</summary>
            private static string StaticText(XElement e)
            {
                List<XText> nodes = e.Nodes().OfType<XText>().ToList();
                if (!e.Elements().Any()) return string.Concat(nodes.Select(n => n.Value));
                return string.Concat(nodes.Where(n => n.Value.Trim().Length > 0).Select(n => n.Value)).Trim();
            }

            // ------------------------------------------------------------------ structure checks (from the XSD)

            /// <summary>Checks an element against the schema: allowed in its parent, attributes, enumerations, text.</summary>
            private SchemaElement? Enter(XElement e)
            {
                string parent = ParentName(e);
                SchemaElement? info = e.Name.Namespace == Ns ? ReportSchema.Element(parent, e.Name.LocalName) : null;
                if (info == null || !_entered.Add(e)) return info;

                foreach (XAttribute a in e.Attributes())
                {
                    if (a.IsNamespaceDeclaration) continue;
                    string name = a.Name.LocalName;
                    if (a.Name.Namespace != XNamespace.None || !info.Attributes.TryGetValue(name, out SchemaAttribute? declared))
                    {
                        Error(a, DiagnosticCodes.SchemaViolation, "Unknown attribute '" + name + "' on <" + e.Name.LocalName + ">." + Suggestion(name, info.Attributes.Keys)
                            + " Allowed: " + string.Join(", ", info.Attributes.Keys.OrderBy(k => k, StringComparer.Ordinal)) + ".", Closest(name, info.Attributes.Keys));
                        continue;
                    }
                    if (declared!.Values != null && !declared.Values.Contains(a.Value))
                        Error(a, DiagnosticCodes.SchemaViolation, "'" + a.Value + "' is not a valid value for '" + name + "' on <" + e.Name.LocalName + ">. Allowed: " + string.Join(", ", declared.Values) + ".",
                            Closest(a.Value, declared.Values));
                }
                foreach (SchemaAttribute required in info.Attributes.Values.Where(a => a.Required))
                    if (e.Attribute(required.Name) == null)
                        Error(e, DiagnosticCodes.SchemaViolation, "<" + e.Name.LocalName + "> needs the attribute '" + required.Name + "'.");

                foreach (XElement child in e.Elements())
                {
                    if (child.Name.Namespace == Ns && info.Children.Contains(child.Name.LocalName)) continue;
                    string allowed = info.Children.Count == 0 ? " It takes no child elements." : " Allowed: " + string.Join(", ", info.Children) + ".";
                    Error(child, DiagnosticCodes.SchemaViolation, "Unknown element <" + child.Name.LocalName + "> in <" + e.Name.LocalName + ">." + Suggestion(child.Name.LocalName, info.Children) + allowed,
                        Closest(child.Name.LocalName, info.Children));
                }

                if (!info.AllowsText && e.Nodes().OfType<XText>().Any(t => t.Value.Trim().Length > 0))
                    Error(e, DiagnosticCodes.TextNotAllowed, "<" + e.Name.LocalName + "> takes no text content.");
                return info;
            }

            private static string ParentName(XElement e) => e.Parent?.Name.LocalName ?? "";

            /// <summary>The child element of that name (checked), or null.</summary>
            private XElement? Child(XElement parent, string name)
            {
                XElement? child = parent.Element(Ns + name);
                if (child != null) Enter(child);
                return child;
            }

            /// <summary>The schema-allowed child elements, each checked.</summary>
            private IEnumerable<XElement> Children(XElement parent)
            {
                SchemaElement? info = ReportSchema.Element(ParentName(parent), parent.Name.LocalName);
                foreach (XElement child in parent.Elements())
                {
                    if (child.Name.Namespace != Ns || info == null || !info.Children.Contains(child.Name.LocalName)) continue;
                    Enter(child);
                    yield return child;
                }
            }

            // ------------------------------------------------------------------ attribute values

            private XAttribute? Attribute(XElement e, string name)
            {
                _accessLog?.Add(ParentName(e) + "/" + e.Name.LocalName + "@" + name);
                return e.Attribute(name);
            }

            private string? Str(XElement e, string name) => Attribute(e, name)?.Value;

            private double Len(XElement e, string name, double defaultValue)
            {
                XAttribute? a = Attribute(e, name);
                if (a == null) return defaultValue;
                if (Units.TryParseLength(a.Value, out double pt)) return pt;
                Error(a, DiagnosticCodes.SchemaViolation, "Invalid length '" + a.Value + "' for '" + name + "': use a number with an optional unit mm, cm, in, pt or tw, e.g. 12mm.");
                return defaultValue;
            }

            private Thickness Box4(XElement e, string name)
            {
                XAttribute? a = Attribute(e, name);
                if (a == null) return Thickness.Zero;
                string[] parts = a.Value.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length != 1 && parts.Length != 4)
                {
                    Error(a, DiagnosticCodes.SchemaViolation, "'" + name + "' takes one length, or four in the order top right bottom left.");
                    return Thickness.Zero;
                }
                var v = new double[4];
                for (int i = 0; i < 4; i++)
                {
                    string part = parts[parts.Length == 1 ? 0 : i];
                    if (!Units.TryParseLength(part, out v[i]))
                    {
                        Error(a, DiagnosticCodes.SchemaViolation, "Invalid length '" + part + "' in '" + name + "'.");
                        return Thickness.Zero;
                    }
                }
                return new Thickness(v[0], v[1], v[2], v[3]);
            }

            private bool Bool(XElement e, string name, bool defaultValue)
            {
                XAttribute? a = Attribute(e, name);
                if (a == null) return defaultValue;
                if (a.Value == "true") return true;
                if (a.Value == "false") return false;
                return defaultValue;   // reported by Enter (enumeration)
            }

            private string? Color(XElement e, string name)
            {
                XAttribute? a = Attribute(e, name);
                if (a == null) return null;
                string v = a.Value;
                bool ok = v.Length == 7 && v[0] == '#' && v.Skip(1).All(IsHex);
                if (!ok)
                {
                    Error(a, DiagnosticCodes.SchemaViolation, "Invalid color '" + v + "' for '" + name + "': colors are written #RRGGBB, e.g. #000000.");
                    return null;
                }
                return v.ToUpperInvariant();
            }

            private static bool IsHex(char c) => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');

            private FieldType Type(XElement e, string name)
            {
                switch (Str(e, name))
                {
                    case "number": return FieldType.Number;
                    case "currency": return FieldType.Currency;
                    case "boolean": return FieldType.Boolean;
                    case "date": return FieldType.Date;
                    case "datetime": return FieldType.DateTime;
                    case "time": return FieldType.Time;
                    default: return FieldType.String;
                }
            }

            private static string TypeName(FieldType type) => type.ToString().ToLowerInvariant();

            private AggregateFunction Aggregate(XElement e, string name)
            {
                switch (Str(e, name))
                {
                    case "count": return AggregateFunction.Count;
                    case "average": return AggregateFunction.Average;
                    case "minimum": return AggregateFunction.Minimum;
                    case "maximum": return AggregateFunction.Maximum;
                    default: return AggregateFunction.Sum;
                }
            }

            private FieldRef? FieldPath(XElement e, string name)
            {
                string? text = Str(e, name);
                if (text == null) return null;
                int dot = text.IndexOf('.');
                if (dot <= 0 || dot == text.Length - 1)
                {
                    Error(Attribute(e, name)!, DiagnosticCodes.SchemaViolation, "'" + name + "' must be written alias.field (without braces).");
                    return null;
                }
                return new FieldRef(text.Substring(0, dot), text.Substring(dot + 1));
            }

            // ------------------------------------------------------------------ formulas and locations

            /// <summary>A formula in an attribute value; its location maps every character back to the file.</summary>
            private FormulaSource? AttributeFormula(XElement e, string name)
            {
                XAttribute? a = Attribute(e, name);
                return a == null ? null : new FormulaSource(a.Value, _raw.AttributeValue(a));
            }

            /// <summary>A formula in element content (Formula, RecordSelection, Conditional).</summary>
            private FormulaSource ElementFormula(XElement e)
            {
                XText? first = e.Nodes().OfType<XText>().FirstOrDefault();
                SourceLocation location = first != null ? _raw.ElementText(first) : Location(e);
                return new FormulaSource(e.Value, location);
            }

            private SourceLocation Location(XObject o)
            {
                var info = (IXmlLineInfo)o;
                return info.HasLineInfo() ? new SourceLocation(_file, info.LineNumber, info.LinePosition) : new SourceLocation(_file, 0, 0);
            }

            private void Error(XObject o, string code, string message) => _diagnostics.Error(code, message, Location(o));

            private void Error(XObject o, string code, string message, string? suggestion) => _diagnostics.Error(code, message, Location(o), suggestion);

            private static string? Closest(string wanted, IEnumerable<string> candidates)
            {
                string? best = null;
                int bestDistance = int.MaxValue;
                foreach (string c in candidates)
                {
                    int d = SimpleReports.Expressions.FormulaCompiler.Distance(wanted.ToLowerInvariant(), c.ToLowerInvariant());
                    if (d < bestDistance)
                    {
                        bestDistance = d;
                        best = c;
                    }
                }
                return best != null && bestDistance <= Math.Max(1, Math.Min(3, wanted.Length / 3)) ? best : null;
            }

            private static string Suggestion(string wanted, IEnumerable<string> candidates)
            {
                string? best = Closest(wanted, candidates);
                return best == null ? "" : " Did you mean '" + best + "'?";
            }
        }

        // =====================================================================================

        /// <summary>The raw file text, to map formula positions to file positions (entities, line breaks, CDATA).</summary>
        private sealed class RawText
        {
            private readonly string? _file;
            private readonly string _text;
            private readonly int[] _lineStarts;

            public RawText(string? file, string text)
            {
                _file = file;
                _text = text;
                var starts = new List<int> { 0 };
                for (int i = 0; i < text.Length; i++)
                {
                    if (text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n') continue;
                    if (text[i] == '\n' || text[i] == '\r') starts.Add(i + 1);
                }
                _lineStarts = starts.ToArray();
            }

            public SourceLocation AttributeValue(XAttribute a)
            {
                int index = Index(a);
                if (index < 0) return Fallback(a);
                int eq = _text.IndexOf('=', index);
                int quote = eq < 0 ? -1 : _text.IndexOfAny(new[] { '"', '\'' }, eq);
                return quote < 0 ? Fallback(a) : Map(quote + 1);
            }

            public SourceLocation ElementText(XText t)
            {
                int index = Index(t);
                return index < 0 ? Fallback(t) : Map(index);
            }

            private int Index(XObject o)
            {
                var info = (IXmlLineInfo)o;
                if (!info.HasLineInfo() || info.LineNumber > _lineStarts.Length) return -1;
                int index = _lineStarts[info.LineNumber - 1] + info.LinePosition - 1;
                return index < _text.Length ? index : -1;
            }

            private SourceLocation Fallback(XObject o)
            {
                var info = (IXmlLineInfo)o;
                return info.HasLineInfo() ? new SourceLocation(_file, info.LineNumber, info.LinePosition) : new SourceLocation(_file, 0, 0);
            }

            private SourceLocation Map(int start)
            {
                var map = new PositionMap(_file, _text, start, Line(start), start - _lineStarts[Line(start) - 1] + 1);
                return map.Locate(0);
            }

            private int Line(int index)
            {
                int line = Array.BinarySearch(_lineStarts, index);
                return line >= 0 ? line + 1 : ~line;
            }
        }

        private sealed class PositionMap : IPositionMap
        {
            private readonly string? _file;
            private readonly string _text;
            private readonly int _start;
            private readonly int _line;
            private readonly int _column;

            public PositionMap(string? file, string text, int start, int line, int column)
            {
                _file = file;
                _text = text;
                _start = start;
                _line = line;
                _column = column;
            }

            /// <summary>Walks <paramref name="position"/> decoded characters from the start through the raw text.</summary>
            public SourceLocation Locate(int position)
            {
                int i = _start, line = _line, column = _column;
                bool cdata = false;
                for (int k = 0; k < position && i < _text.Length;)
                {
                    if (!cdata && string.CompareOrdinal(_text, i, "<![CDATA[", 0, 9) == 0)
                    {
                        cdata = true;
                        i += 9;
                        column += 9;
                        continue;
                    }
                    if (cdata && string.CompareOrdinal(_text, i, "]]>", 0, 3) == 0)
                    {
                        cdata = false;
                        i += 3;
                        column += 3;
                        continue;
                    }

                    char c = _text[i];
                    if (c == '&' && !cdata)
                    {
                        int end = _text.IndexOf(';', i);
                        int length = end < 0 ? 1 : end - i + 1;
                        i += length;
                        column += length;
                    }
                    else if (c == '\r' || c == '\n')
                    {
                        i += c == '\r' && i + 1 < _text.Length && _text[i + 1] == '\n' ? 2 : 1;
                        line++;
                        column = 1;
                    }
                    else
                    {
                        i++;
                        column++;
                    }
                    k++;
                }
                return new SourceLocation(_file, line, column, this);
            }
        }
    }

    /// <summary>Parameter values in the invariant notation of the XSD (defaults, CLI --param).</summary>
    public static class ParameterValues
    {
        public static bool TryParseInvariant(string text, FieldType type, out object? value)
        {
            value = null;
            CultureInfo inv = CultureInfo.InvariantCulture;
            switch (type)
            {
                case FieldType.String:
                    value = text;
                    return true;
                case FieldType.Number:
                    if (!double.TryParse(text, NumberStyles.Float, inv, out double d)) return false;
                    value = d;
                    return true;
                case FieldType.Currency:
                    if (!decimal.TryParse(text, NumberStyles.Number, inv, out decimal m)) return false;
                    value = m;
                    return true;
                case FieldType.Boolean:
                    if (text == "true") { value = true; return true; }
                    if (text == "false") { value = false; return true; }
                    return false;
                case FieldType.Date:
                    if (!DateTime.TryParseExact(text, "yyyy-MM-dd", inv, DateTimeStyles.None, out DateTime date)) return false;
                    value = date;
                    return true;
                case FieldType.DateTime:
                    if (!DateTime.TryParseExact(text, new[] { "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm", "yyyy-MM-dd" }, inv, DateTimeStyles.None, out DateTime dateTime)) return false;
                    value = dateTime;
                    return true;
                case FieldType.Time:
                    if (!TimeSpan.TryParseExact(text, new[] { @"hh\:mm\:ss", @"hh\:mm" }, inv, out TimeSpan time)) return false;
                    value = time;
                    return true;
                default:
                    return false;
            }
        }

        public static string Notation(FieldType type)
        {
            switch (type)
            {
                case FieldType.Number:
                case FieldType.Currency: return "a number with a decimal point, e.g. 12.5";
                case FieldType.Boolean: return "true or false";
                case FieldType.Date: return "yyyy-MM-dd";
                case FieldType.DateTime: return "yyyy-MM-ddTHH:mm:ss";
                case FieldType.Time: return "HH:mm:ss";
                default: return "any text";
            }
        }
    }
}
