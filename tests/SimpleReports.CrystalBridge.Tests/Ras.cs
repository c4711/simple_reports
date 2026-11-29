using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using SimpleReports.Processing;
using Xunit;

namespace SimpleReports.CrystalBridge.Tests
{
    /// <summary>Synthetic RAS XML in the notation of Crystal's serializer, and conversions of it.</summary>
    internal static class Ras
    {
        public const string Root = "xmlns=\"http://www.crystaldecisions.com/report\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:crs=\"urn:crystal-reports:schemas\"";

        public static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
        public static readonly DateTime Now = new DateTime(2026, 11, 29, 10, 0, 0);

        public static string Esc(string text) => new XText(text).ToString();

        public static XElement Node(string name, string content) => XElement.Parse("<" + name + " " + Root + ">" + content + "</" + name + ">", LoadOptions.PreserveWhitespace);

        // ------------------------------------------------------------------ data

        /// <summary>A table over ODBC; fields are "name:type", used ones start with "*".</summary>
        public static string Table(string alias, params string[] fields) => TableNamed("db.dbo." + alias, alias, fields);

        public static string TableNamed(string qualified, string alias, params string[] fields) =>
            "<Table xsi:type=\"CrystalReports.Table\"><Name>" + alias + "</Name><Alias>" + alias + "</Alias><QualifiedName>" + qualified + "</QualifiedName>"
            + "<ConnectionInfo><Attributes><Property><Name>QE_DatabaseType</Name><Value>ODBC (RDO)</Value></Property></Attributes></ConnectionInfo><Fields>"
            + string.Concat(fields.Select(f =>
            {
                string[] p = f.TrimStart('*').Split(new[] { ':' }, 2);
                return Field("DBField", p[0], p[1], alias, f.StartsWith("*", StringComparison.Ordinal) ? 1 : 0);
            })) + "</Fields></Table>";

        public static string Field(string kind, string name, string type, string alias = "", int uses = 1, string element = "Field") =>
            "<" + element + " xsi:type=\"CrystalReports." + kind + "\"><Name>" + name + "</Name><Type>" + type + "</Type><UseCount>" + uses + "</UseCount><TableAlias>" + alias + "</TableAlias></" + element + ">";

        public static string Link(string from, string to, string join, params string[] pairs) =>
            "<TableLink><SourceTableAlias>" + from + "</SourceTableAlias><TargetTableAlias>" + to + "</TargetTableAlias><JoinType>" + join + "</JoinType><SourceFieldNames>"
            + string.Concat(pairs.Select(p => "<Name>" + p.Split('=')[0] + "</Name>")) + "</SourceFieldNames><TargetFieldNames>"
            + string.Concat(pairs.Select(p => "<Name>" + p.Split('=')[1] + "</Name>")) + "</TargetFieldNames></TableLink>";

        public static XElement Database(string tables, string links = "") => Node("Database", "<Tables>" + tables + "</Tables><TableLinks>" + links + "</TableLinks>");

        // ------------------------------------------------------------------ definitions

        public static string Formula(string name, string type, string text, int uses = 1) =>
            "<Field xsi:type=\"CrystalReports.FormulaField\"><Name>" + name + "</Name><Type>" + type + "</Type><UseCount>" + uses + "</UseCount><Syntax>Crystal</Syntax><Text>" + Esc(text) + "</Text></Field>";

        public static string Group(string alias, string field, string type = "xsd:string", string dateCondition = "") =>
            "<Group>" + Field("DBField", field, type, alias, element: "ConditionField") + (dateCondition.Length > 0
                ? "<Options xsi:type=\"CrystalReports.DateGroupOptions\"><DateCondition>" + dateCondition + "</DateCondition></Options>"
                : "<Options xsi:type=\"CrystalReports.GroupOptions\"/>") + "</Group>";

        public static string Sort(string alias, string field, bool descending = false) =>
            "<Sort>" + Field("DBField", field, "xsd:string", alias, element: "SortField") + "<Direction>" + (descending ? "DescendingOrder" : "AscendingOrder") + "</Direction></Sort>";

        public static XElement Def(string formulas = "", string groups = "", string sorts = "", string totals = "", string parameters = "", string selection = "") =>
            Node("DataDefinition", "<Groups>" + groups + "</Groups><Sorts>" + sorts + "</Sorts><FormulaFields>" + formulas + "</FormulaFields><ParameterFields>" + parameters
                + "</ParameterFields><RunningTotalFields>" + totals + "</RunningTotalFields><RecordFilter><FreeEditingText>" + Esc(selection) + "</FreeEditingText></RecordFilter>");

        // ------------------------------------------------------------------ layout

        public static string Conditions(params string[] nameAndFormula)
        {
            var sb = new StringBuilder("<ConditionFormulas>");
            for (int i = 0; i < nameAndFormula.Length; i += 2)
                sb.Append("<Formula><ID>").Append(nameAndFormula[i]).Append("</ID><Value><Syntax>Crystal</Syntax><Text>").Append(Esc(nameAndFormula[i + 1])).Append("</Text></Value></Formula>");
            return sb.Append("</ConditionFormulas>").ToString();
        }

        public static string Flags(string flags) =>
            string.Concat(flags.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(f => "<" + f + ">true</" + f + ">"));

        public static string Area(string pair, string type, string flags, string conditions, params string[] sections) =>
            "<Area xsi:type=\"CrystalReports.Area\"><Sections>" + string.Concat(sections) + "</Sections><Name>" + pair + type + "Area</Name><AreaPairType>crs:" + pair + "</AreaPairType><AreaType>crs:" + type
            + "</AreaType><Format>" + Flags(flags) + conditions + "</Format></Area>";

        public static string Section(string name, int height, string flags = "", string conditions = "", params string[] objects) =>
            "<Section><Name>" + name + "</Name><Height>" + height + "</Height><Format>" + Flags(flags) + "<BackColor>-1</BackColor>" + conditions + "</Format><Objects>" + string.Concat(objects) + "</Objects></Section>";

        public static string Object(string kind, string name, string content, int left = 0, int top = 0, int width = 1000, int height = 200, string format = "<HorizontalAlignment>Default</HorizontalAlignment>") =>
            "<ReportObject xsi:type=\"CrystalReports." + kind + "\"><Top>" + top + "</Top><Left>" + left + "</Left><Width>" + width + "</Width><Height>" + height + "</Height><ObjectName>" + name
            + "</ObjectName><ObjectFormat><KeepTogether>true</KeepTogether>" + format + "</ObjectFormat>" + content + "</ReportObject>";

        public const string Font = "<FontColor><Color>0</Color><Font><Name>Arial</Name><Size.Low>100000</Size.Low></Font></FontColor>";

        public static string FieldObject(string name, string source, string valueType, string content = "", string fieldFormat = "") =>
            Object("FieldObject", name, "<DataSource>" + Esc(source) + "</DataSource><FieldValueType>" + valueType + "</FieldValueType><FieldFormat>" + fieldFormat + "</FieldFormat>" + (content.Length > 0 ? content : Font));

        public static string TextObject(string name, string text) =>
            Object("TextObject", name, "<Paragraphs><Paragraph><Alignment>Left</Alignment><Elements><Element xsi:type=\"CrystalReports.ParagraphTextElement\">" + Font + "<Text>" + Esc(text) + "</Text></Element></Elements></Paragraph></Paragraphs>");

        public static XElement Areas(params string[] areas) => Node("ReportDefinition", "<Areas>" + string.Concat(areas) + "</Areas>");

        // ------------------------------------------------------------------ dumps

        public static XElement PrintOptions(string paper = "PaperA4", string orientation = "Portrait", int width = 10000, int height = 15000) =>
            Node("PrintOptions", "<PageMargins><Left>567</Left><Right>340</Right><Top>284</Top><Bottom>1</Bottom></PageMargins><PageContentWidth>" + width + "</PageContentWidth><PageContentHeight>" + height
                + "</PageContentHeight><PaperOrientation>" + orientation + "</PaperOrientation><PaperSize>" + paper + "</PaperSize>");

        public static ReportDump Dump(XElement database, XElement definition, XElement layout, XElement? printOptions = null, string reportOptions = "", params ReportPart[] subreports) =>
            new ReportDump(new ReportPart("main", "r", layout, definition, database), subreports, printOptions ?? PrintOptions(), Node("ReportOptions", reportOptions));

        /// <summary>One details section with these objects over table t(g string, n number, d date, dt datetime).</summary>
        public static ReportDump Details(params string[] objects) =>
            Dump(Database(Table("t", "g:xsd:string", "n:xsd:decimal", "i:xsd:long", "d:xsd:date", "dt:xsd:dateTime")), Def(), Areas(Area("Details", "Details", "", "", Section("D", 400, "", "", objects))));

        public static Conversion Convert(ReportDump dump, ConversionOptions? options = null) => Converter.Convert(dump, "r", options ?? new ConversionOptions());

        /// <summary>Converts, writes and validates; the report must have no errors but SR2201.</summary>
        public static XElement Checked(Conversion conversion)
        {
            string path = Path.Combine(Path.GetTempPath(), "sr-cb-" + Guid.NewGuid().ToString("N") + ".report.xml");
            try
            {
                ConversionCheck.Write(conversion, path, new ReportProcessor(new ProcessorOptions(new[] { Environment.GetFolderPath(Environment.SpecialFolder.Fonts) })), German);
                string[] errors = conversion.Log.Validation.Where(d => d.Severity == SimpleReports.Diagnostics.DiagnosticSeverity.Error && d.Code != "SR2201").Select(d => d.ToString()).ToArray();
                Assert.True(errors.Length == 0, string.Join("\n", errors));
                return XDocument.Load(path).Root!;
            }
            finally
            {
                File.Delete(path);
            }
        }

        public static IEnumerable<XElement> All(XElement root, string name) => root.Descendants(Converter.Ns + name);

        public static string Attributes(XElement e, params string[] names) => string.Join(" ", names.Select(n => (string?)e.Attribute(n) ?? "-"));

        public static string[] Items(Conversion c, LogLevel level) => c.Log.Items.Where(i => i.Level == level).Select(i => i.Item).ToArray();
    }
}
