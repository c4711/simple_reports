using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using SimpleReports.Data;
using SimpleReports.Definition;
using SimpleReports.Diagnostics;
using SimpleReports.PageModel;
using SimpleReports.Processing;
using SimpleReports.Tests;
using Xunit;

namespace SimpleReports.Core.Tests
{
    /// <summary>Report definition and validation (test plan §4.1, T-DEF-01…07) and XML security (T-SEC-01).</summary>
    public sealed class DefinitionTests
    {
        private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
        private static string AllFeatures => Path.Combine(TestPaths.Root, "tests", "SimpleReports.Core.Tests", "Definition", "AllFeatures.report.xml");

        // ------------------------------------------------------------------ T-DEF-01

        public static IEnumerable<object[]> Samples() =>
            Directory.EnumerateFiles(Path.Combine(TestPaths.Root, "samples"), "*.report.xml", SearchOption.AllDirectories)
                .Concat(new[] { AllFeatures })
                .Select(f => new object[] { f.Substring(TestPaths.Root.Length + 1) });

        [Theory]
        [MemberData(nameof(Samples))]
        public void EverySampleValidatesAgainstTheXsdAndLoads(string relative)
        {
            string path = Path.Combine(TestPaths.Root, relative);
            var errors = new List<string>();
            XDocument document = XDocument.Load(path, LoadOptions.SetLineInfo);
            document.Validate(ReportSchema.CreateSchemaSet(), (s, e) => errors.Add(e.Message));
            Assert.True(errors.Count == 0, string.Join("\n", errors));

            var bag = new DiagnosticBag();
            ReportDefinition? definition = ReportReader.Load(path, bag);
            Assert.True(definition != null, string.Join("\n", bag.Items));
            ReportValidator.Validate(definition!, bag);
            Assert.DoesNotContain(bag.Items, d => d.Severity == DiagnosticSeverity.Error);
        }

        [Fact]
        public void TheReaderReadsEveryAttributeOfTheXsdAndNoOther()
        {
            // T-DEF-01 sync test. The reader logs every attribute it asks for ("Parent/Element@attribute"), present or not.
            var log = new HashSet<string>(StringComparer.Ordinal);
            var bag = new DiagnosticBag();
            using (FileStream stream = File.OpenRead(AllFeatures))
                Assert.True(ReportReader.Load(stream, AllFeatures, bag, log) != null, string.Join("\n", bag.Items));

            IReadOnlyDictionary<string, SchemaElement> schema = ReportSchema.AllElements;
            var read = log.Select(entry => (Context: entry.Substring(0, entry.IndexOf('@')), Attribute: entry.Substring(entry.IndexOf('@') + 1))).ToList();

            // Every attribute the reader asks for is declared for that element.
            var undeclared = read.Where(r => !schema.TryGetValue(r.Context, out SchemaElement? e) || !e!.Attributes.ContainsKey(r.Attribute))
                .Select(r => r.Context + "@" + r.Attribute).ToList();
            Assert.True(undeclared.Count == 0, "Read but not in the XSD:\n" + string.Join("\n", undeclared));

            // Every declared attribute is read. A context counts as covered by another context of the same element
            // name and the same attributes (e.g. Details/Text is covered by PageHeader/Text).
            var missing = new List<string>();
            foreach (KeyValuePair<string, SchemaElement> context in schema)
            {
                SchemaElement element = context.Value;
                if (element.Attributes.Count == 0) continue;
                List<string> equivalent = schema.Where(c => c.Value.Name == element.Name && SameAttributes(c.Value, element)).Select(c => c.Key).ToList();
                foreach (string attribute in element.Attributes.Keys)
                    if (!read.Any(r => equivalent.Contains(r.Context) && r.Attribute == attribute))
                        missing.Add(context.Key + "@" + attribute);
            }
            Assert.True(missing.Count == 0, "In the XSD but never read (or the element is missing from AllFeatures.report.xml):\n" + string.Join("\n", missing));
        }

        private static bool SameAttributes(SchemaElement a, SchemaElement b) =>
            a.Attributes.Count == b.Attributes.Count && a.Attributes.Keys.All(b.Attributes.ContainsKey);

        [Fact]
        public void EveryXsdElementAndAttributeIsDocumented()
        {
            // C5: xs:documentation on every element and attribute (an element may be documented by its named type).
            XNamespace xs = "http://www.w3.org/2001/XMLSchema";
            XDocument xsd = XDocument.Parse(ReportSchema.Text);
            var documentedTypes = new HashSet<string>(xsd.Root!.Elements().Where(e => (e.Name == xs + "complexType" || e.Name == xs + "simpleType") && HasDoc(e, xs))
                .Select(e => (string)e.Attribute("name")!));
            var missing = new List<string>();
            foreach (XElement e in xsd.Descendants(xs + "attribute"))
                if (!HasDoc(e, xs) && !documentedTypes.Contains(((string?)e.Attribute("type")) ?? "")) missing.Add("attribute " + e.Attribute("name"));
            foreach (XElement e in xsd.Descendants(xs + "element"))
                if (!HasDoc(e, xs) && !documentedTypes.Contains(((string?)e.Attribute("type")) ?? "") && !DocumentedInline(e, xs)) missing.Add("element " + e.Attribute("name"));
            Assert.True(missing.Count == 0, string.Join("\n", missing));
        }

        private static bool HasDoc(XElement e, XNamespace xs) =>
            e.Elements(xs + "annotation").Elements(xs + "documentation").Any(d => d.Value.Trim().Length > 0);

        private static bool DocumentedInline(XElement e, XNamespace xs) =>
            e.Elements(xs + "complexType").Any(t => HasDoc(t, xs) || t.Elements().Any(c => HasDoc(c, xs)));

        // ------------------------------------------------------------------ T-DEF-02

        [Theory]
        [InlineData("12mm", 34.02)]
        [InlineData("0.5in", 36)]
        [InlineData("72pt", 72)]
        [InlineData("1440tw", 72)]
        [InlineData("2.54cm", 72)]
        [InlineData("9.5", 9.5)]
        [InlineData("-3pt", -3)]
        [InlineData("0.123456pt", 0.12)]
        public void UnitsAreConvertedToPointsAndRounded(string text, double expected)
        {
            Assert.True(Units.TryParseLength(text, out double pt));
            Assert.Equal(expected, pt);
        }

        [Theory]
        [InlineData("12 mm")]
        [InlineData("12px")]
        [InlineData("1,5mm")]
        [InlineData("")]
        public void InvalidLengthsAreRejected(string text) => Assert.False(Units.TryParseLength(text, out _));

        // ------------------------------------------------------------------ T-DEF-03

        [Fact]
        public void StyleChainsResolve()
        {
            ReportDefinition d = LoadOk(Report(styles: @"
    <Style name=""a"" font=""Liberation Serif"" size=""8pt""/>
    <Style name=""b"" basedOn=""a"" bold=""true""/>
    <Style name=""c"" basedOn=""b"" size=""12pt"" format=""0.00""/>",
                body: @"<Field x=""0"" y=""0"" w=""50"" h=""14"" style=""c"" italic=""true"" value=""{t.n}""/>"));
            var field = (FieldElement)d.Sections[0].Elements[0];
            Assert.Equal("Liberation Serif", field.Style.Font);
            Assert.Equal(12, field.Style.Size);
            Assert.True(field.Style.Bold);
            Assert.True(field.Style.Italic);
            Assert.Equal("0.00", field.Format);
        }

        [Fact]
        public void StyleCyclesAndUnknownStylesAreErrors()
        {
            IReadOnlyList<Diagnostic> d = Errors(Report(styles: @"
    <Style name=""a"" basedOn=""b""/>
    <Style name=""b"" basedOn=""a""/>
    <Style name=""base""/>
    <Style name=""x"" basedOn=""bsae""/>"));
            Assert.Contains(d, x => x.Code == "SR1011");
            Diagnostic unknown = Assert.Single(d, x => x.Code == "SR1010");
            Assert.Equal("base", unknown.Suggestion);
        }

        // ------------------------------------------------------------------ T-DEF-04: one negative case per rule

        [Fact]
        public void UnknownFieldHasASuggestion()
        {
            Diagnostic d = Assert.Single(Validate(Report(body: @"<Field x=""0"" y=""0"" w=""50"" h=""14"" value=""{t.nn}""/>")), x => x.Code == "SR1101");
            Assert.Equal("{t.n}", d.Suggestion);
            Assert.Contains("Did you mean {t.n}?", d.Message);
        }

        [Fact]
        public void WrongTypesAreErrors()
        {
            Assert.Contains(Errors(Report(parameters: @"<Parameter name=""p"" type=""number"" default=""abc""/>")), x => x.Code == "SR1105");
            Diagnostic invalid = Assert.Single(Errors(Report(parameters: @"<Parameter name=""p"" type=""numbr""/>")), x => x.Code == "SR1001");
            Assert.Equal("number", invalid.Suggestion);
            Assert.Contains("Allowed: string, number", invalid.Message);
        }

        [Fact]
        public void ElementOutsideItsSectionIsAnError()
        {
            Diagnostic d = Assert.Single(Validate(Report(body: @"<Field name=""low"" x=""0"" y=""10"" w=""50"" h=""14"" value=""{t.n}""/>")), x => x.Code == "SR1201");
            Assert.Equal(DiagnosticSeverity.Error, d.Severity);
            Assert.Contains("Field 'low'", d.Message);
        }

        [Fact]
        public void ElementBeyondThePrintableWidthIsAWarning()
        {
            Diagnostic d = Assert.Single(Validate(Report(body: @"<Text x=""500"" y=""0"" w=""200"" h=""14"">wide</Text>")), x => x.Code == "SR1203");
            Assert.Equal(DiagnosticSeverity.Warning, d.Severity);
        }

        [Fact]
        public void OverlappingTextIsAWarningUnlessConditionallySuppressed()
        {
            string overlap = @"<Text x=""0"" y=""0"" w=""50"" h=""14"">a</Text><Text x=""40"" y=""0"" w=""50"" h=""14"">b</Text>";
            Assert.Equal(DiagnosticSeverity.Warning, Assert.Single(Validate(Report(body: overlap)), x => x.Code == "SR1202").Severity);

            string alternatives = @"<Text x=""0"" y=""0"" w=""50"" h=""14"">a</Text><Text x=""0"" y=""0"" w=""50"" h=""14"">b<Conditional property=""suppress"">true</Conditional></Text>";
            Assert.DoesNotContain(Validate(Report(body: alternatives)), x => x.Code == "SR1202");
        }

        [Fact]
        public void MissingFontsAreReported()
        {
            // Arial is not in /fonts: a fallback with a warning. An unknown font without fallback is an error.
            Assert.Equal(DiagnosticSeverity.Warning, Assert.Single(Validate(Report(body: @"<Text x=""0"" y=""0"" w=""50"" h=""14"" font=""Arial"">a</Text>")), x => x.Code == "SR4001").Severity);
            Assert.Equal(DiagnosticSeverity.Error, Assert.Single(Validate(Report(body: @"<Text x=""0"" y=""0"" w=""50"" h=""14"" font=""No Such Font"">a</Text>")), x => x.Code == "SR4002").Severity);
        }

        [Fact]
        public void InvalidSummaryScopeIsAnError()
        {
            Diagnostic d = Assert.Single(Errors(Report(groups: @"<Group name=""G"" on=""{t.g}""/>", extra: @"<Summaries><Summary name=""s"" fn=""sum"" of=""{t.n}"" scope=""H""/></Summaries>")), x => x.Code == "SR1021");
            Assert.Equal("G", d.Suggestion);
        }

        [Fact]
        public void DisallowedConditionalPropertyIsAnError()
        {
            Diagnostic d = Assert.Single(Errors(Report(body: @"<Line x1=""0"" y1=""0"" x2=""10"" y2=""0""><Conditional property=""bold"">true</Conditional></Line>")), x => x.Code == "SR1001");
            Assert.Contains("Allowed: suppress, color", d.Message);
        }

        [Fact]
        public void UntranslatedFormulaIsAnError()
        {
            Assert.Contains(Errors(Report(extra: @"<Formulas><Formula name=""f"" type=""number"" status=""untranslated"">WhilePrintingRecords; 1</Formula></Formulas>")), x => x.Code == "SR2201");
        }

        [Fact]
        public void UnknownAttributesAndElementsHaveSuggestions()
        {
            IReadOnlyList<Diagnostic> d = Errors(Report(body: @"<Field x=""0"" y=""0"" w=""50"" h=""14"" vlaue=""{t.n}""/><Feild x=""0"" y=""0"" w=""5"" h=""5""/>"));
            Assert.Contains(d, x => x.Code == "SR1001" && x.Suggestion == "value" && x.Message.StartsWith("Unknown attribute 'vlaue' on <Field>.", StringComparison.Ordinal));
            Assert.Contains(d, x => x.Code == "SR1001" && x.Message.Contains("needs the attribute 'value'"));
            Assert.Contains(d, x => x.Code == "SR1001" && x.Suggestion == "Field" && x.Message.StartsWith("Unknown element <Feild> in <Details>.", StringComparison.Ordinal));
        }

        [Fact]
        public void SpanningElementsMustEndInAFollowingSection()
        {
            string sections = @"
    <Details name=""D"" height=""14""><Line x1=""0"" y1=""0"" x2=""0"" y2=""5"" toSection=""RF""/></Details>
    <ReportFooter name=""RF"" height=""14""><Line x1=""0"" y1=""0"" x2=""0"" y2=""5"" toSection=""D""/></ReportFooter>";
            IReadOnlyList<Diagnostic> d = Validate(Report(sections: sections));
            Diagnostic backwards = Assert.Single(d, x => x.Code == "SR1023");
            Assert.Contains("does not follow", backwards.Message);
            Assert.Contains(Validate(Report(sections: @"<Details name=""D"" height=""14""><Line x1=""0"" y1=""0"" x2=""0"" y2=""5"" toSection=""RFF""/></Details><ReportFooter name=""RF"" height=""14""/>")),
                x => x.Code == "SR1023" && x.Suggestion == "RF");
        }

        [Theory]
        [InlineData("..\\outside.png")]
        [InlineData("C:\\images\\logo.png")]
        [InlineData("\\\\server\\share\\logo.png")]
        public void ImagesMustStayInTheReportFolder(string src)
        {
            Assert.Contains(Validate(Report(body: @"<Image x=""0"" y=""0"" w=""10"" h=""10"" src=""" + src + @"""/>")), x => x.Code == "SR4010");
        }

        [Fact]
        public void DuplicateNamesAreErrors()
        {
            Assert.Contains(Errors(Report(extra: @"<Formulas><Formula name=""f"" type=""number"">1</Formula><Formula name=""F"" type=""number"">2</Formula></Formulas>")), x => x.Code == "SR1020");
            Assert.Contains(Errors(Report(groups: @"<Group name=""G"" on=""{t.g}""/>", extra: @"<Summaries><Summary name=""x"" fn=""sum"" of=""{t.n}"" scope=""G""/></Summaries><RunningTotals><RunningTotal name=""x"" of=""{t.n}""/></RunningTotals>")), x => x.Code == "SR1020");
        }

        [Fact]
        public void RunningTotalConditionsNeedTheirArgument()
        {
            IReadOnlyList<Diagnostic> d = Errors(Report(extra: @"<RunningTotals><RunningTotal name=""r"" of=""{t.n}"" reset=""group"" resetOn=""{t.g}""/></RunningTotals>"));
            Assert.Contains(d, x => x.Message.Contains("needs the attribute 'resetGroup'"));
            Assert.Contains(d, x => x.Message.Contains("'resetOn' only applies with reset=\"change\""));
        }

        // ------------------------------------------------------------------ T-DEF-05: locations

        [Fact]
        public void DiagnosticsPointIntoTheFile()
        {
            string xml = Report(extra:
                "<Formulas>\n    <Formula name=\"f\" type=\"boolean\">{t.n} &gt; 1 and\n        {t.zz} = 2</Formula>\n  </Formulas>",
                body: "<Field x=\"0\" y=\"0\" w=\"50\" h=\"14\" value=\"{t.n} &amp; {t.yy}\"/>");
            IReadOnlyList<Diagnostic> d = Validate(xml);
            string[] lines = xml.Replace("\r\n", "\n").Split('\n');

            Diagnostic inFormula = Assert.Single(d, x => x.Code == "SR1101" && x.Message.Contains("t.zz"));
            Assert.Equal("{t.zz}", lines[inFormula.Location.Line - 1].Substring(inFormula.Location.Column - 1, 6));

            Diagnostic inAttribute = Assert.Single(d, x => x.Code == "SR1101" && x.Message.Contains("t.yy"));
            Assert.Equal("{t.yy}", lines[inAttribute.Location.Line - 1].Substring(inAttribute.Location.Column - 1, 6));
        }

        [Fact]
        public void SchemaErrorsCarryLineAndColumn()
        {
            string xml = Report(body: "<Text x=\"0\" y=\"0\" w=\"50\" h=\"14\" bold=\"yes\">a</Text>");
            Diagnostic d = Assert.Single(Errors(xml), x => x.Code == "SR1001");
            string line = xml.Replace("\r\n", "\n").Split('\n')[d.Location.Line - 1];
            Assert.StartsWith("bold=", line.Substring(d.Location.Column - 1));
            Assert.Equal("t.report.xml", Path.GetFileName(d.Location.File));
        }

        // ------------------------------------------------------------------ T-DEF-06

        [Fact]
        public void BracesInTextAreLiteralAndFieldsResolve()
        {
            string xml = Report(body: @"<Text x=""0"" y=""0"" w=""150"" h=""14"" font=""Liberation Sans"">{t.n} and {@f}</Text><Field x=""150"" y=""0"" w=""100"" h=""14"" font=""Liberation Sans"" value=""{t.g}""/>");
            PageModelDocument model = Render(xml, new RowSet(Fields(), new List<Value[]> { new[] { Value.FromString("G1"), Value.FromNumber(5) } }));
            List<string> texts = model.Pages[0].Items.OfType<TextItem>().Select(t => t.Text).ToList();
            Assert.Contains("{t.n} and {@f}", texts);
            Assert.Contains("G1", texts);
        }

        // ------------------------------------------------------------------ T-DEF-07

        [Fact]
        public void SubreportsLoadWithTheirOwnDataAndLinks()
        {
            var bag = new DiagnosticBag();
            ReportDefinition report = ReportReader.Load(AllFeatures, bag)!;
            Assert.NotNull(report);
            SubreportElement sub = report.Sections.SelectMany(s => s.Elements).OfType<SubreportElement>().Single();
            Assert.Equal("Notes", sub.Name);
            Assert.True(sub.Report.IsSubreport);
            Assert.Equal("n", Assert.Single(sub.Report.Data.Tables).Alias);
            SubreportLink link = Assert.Single(sub.Links);
            Assert.Equal("{inv.InvoiceNo}", link.ParentField.Text);
            Assert.Equal("Pm-inv.InvoiceNo", link.Parameter);
            Assert.Equal("{n.InvoiceNo}", link.Field!.Text);
            Assert.Equal(sub.W, sub.Report.Page.BodyWidth);
            Assert.Equal("Lines", Assert.Single(sub.Report.Summaries).Name);
        }

        [Fact]
        public void SubreportLinksAreChecked()
        {
            string body = @"<Subreport name=""S"" x=""0"" y=""0"" w=""100"" h=""10"">
        <SubreportLink parentField=""{t.nn}"" parameter=""Pm-t.m""/>
        <Parameters><Parameter name=""Pm-t.n"" type=""number""/></Parameters>
        <Data><Table name=""s"" alias=""s""><Field name=""k"" type=""number""/></Table></Data>
        <Sections><Details height=""10""/></Sections>
      </Subreport>";
            IReadOnlyList<Diagnostic> d = Validate(Report(body: body));
            Assert.Contains(d, x => x.Code == "SR1025" && x.Suggestion == "Pm-t.n");
            Assert.Contains(d, x => x.Code == "SR1101" && x.Suggestion == "{t.n}");
        }

        [Fact]
        public void TheAllFeaturesReportValidatesAndNamesWhatTheEngineCannotRenderYet()
        {
            var processor = new ReportProcessor(new ProcessorOptions(new[] { TestPaths.Fonts }));
            ValidationResult result = processor.Validate(AllFeatures, German);
            Assert.True(result.IsValid, string.Join("\n", result.Diagnostics));
            // WP8 renders boxes, images, borders, padding, underlay, spanning lines and every conditional property of the XSD.
            Assert.DoesNotContain(result.Diagnostics, d => d.Code == "SR1901" || d.Code == "SR1902");

            RenderResult render = processor.Render(result.Definition!, new RenderRequest(German, new DateTime(2026, 11, 21)),
                new InMemoryDataProvider(new RowSet(new RowField[0], new List<Value[]>())), CancellationToken.None);
            Assert.DoesNotContain(render.Diagnostics, d => d.Code == "SR1901" || d.Code == "SR1902");
        }

        [Fact]
        public void DeclaredSummariesAndNullTextRender()
        {
            string xml = Report(groups: @"<Group name=""G"" on=""{t.g}""/>",
                extra: @"<Summaries><Summary name=""total"" fn=""sum"" of=""{t.n}"" scope=""report""/><Summary name=""perGroup"" fn=""count"" of=""{t.n}"" scope=""G""/></Summaries>",
                sections: @"
    <GroupFooter group=""G"" height=""14""><Field x=""0"" y=""0"" w=""100"" h=""14"" font=""Liberation Sans"" value=""{#perGroup}"" format=""0""/></GroupFooter>
    <Details height=""14""><Field x=""0"" y=""0"" w=""100"" h=""14"" font=""Liberation Sans"" value=""{t.g}"" nullText=""(none)""/></Details>
    <ReportFooter height=""14""><Field x=""0"" y=""0"" w=""100"" h=""14"" font=""Liberation Sans"" value=""{#total}"" format=""0""/></ReportFooter>");
            var rows = new List<Value[]>
            {
                new[] { Value.FromString("A"), Value.FromNumber(1) },
                new[] { Value.FromString("A"), Value.FromNumber(2) },
                new[] { Value.Null, Value.FromNumber(4) },
            };
            List<string> texts = Render(xml, new RowSet(Fields(), rows)).Pages[0].Items.OfType<TextItem>().Select(t => t.Text).ToList();
            Assert.Equal(new[] { "(none)", "1", "A", "A", "2", "7" }, texts);
        }

        // ------------------------------------------------------------------ T-SEC-01

        [Fact]
        public void BillionLaughsIsRejected()
        {
            string xml = "<?xml version=\"1.0\"?><!DOCTYPE lolz [<!ENTITY lol \"lol\"><!ENTITY lol2 \"&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;&lol;\">]>"
                + "<Report xmlns=\"urn:simplereports:v1\" name=\"&lol2;\"><Sections/></Report>";
            var bag = new DiagnosticBag();
            Assert.Null(ReportReader.Load(new MemoryStream(Encoding.UTF8.GetBytes(xml)), "x.report.xml", bag));
            Assert.Equal("SR1003", Assert.Single(bag.Items).Code);
        }

        [Fact]
        public void OversizedInputIsRejectedWithoutReadingItAll()
        {
            var bag = new DiagnosticBag();
            using (var stream = new EndlessStream())
                Assert.Null(ReportReader.Load(stream, "big.report.xml", bag));
            Assert.Equal("SR1004", Assert.Single(bag.Items).Code);
        }

        [Fact]
        public void NotWellFormedXmlIsAnError()
        {
            var bag = new DiagnosticBag();
            Assert.Null(ReportReader.Load(new MemoryStream(Encoding.UTF8.GetBytes("<Report xmlns=\"urn:simplereports:v1\" name=\"x\"><Sections></Report>")), "x.report.xml", bag));
            Diagnostic d = Assert.Single(bag.Items);
            Assert.Equal("SR1002", d.Code);
            Assert.Equal(1, d.Location.Line);
        }

        private sealed class EndlessStream : Stream
        {
            private long _position;
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => _position; set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            public override int Read(byte[] buffer, int offset, int count)
            {
                Assert.True(_position < 64L * 1024 * 1024, "the reader kept reading past the size limit");
                for (int i = 0; i < count; i++) buffer[offset + i] = (byte)' ';
                _position += count;
                return count;
            }
        }

        // ------------------------------------------------------------------ <SampleData> (spec C8, WP12)

        [Fact]
        public void SampleDataIsReadAsJsonOrCsvWithoutItsIndentation()
        {
            ReportDefinition json = LoadOk(Report(extra: "<SampleData><![CDATA[\n    [{ \"t.g\": \"A & B\", \"t.n\": 1.5 }, { \"t.g\": null, \"t.n\": 2 }]\n  ]]></SampleData>"));
            RowSet rows = json.SampleData!.ToRowSource().ToRowSet(Fields(), 100, CancellationToken.None);
            Assert.Equal(2, rows.Rows.Count);
            Assert.Equal("A & B", rows.Rows[0][0].AsString);
            Assert.True(rows.Rows[1][0].IsNull);

            ReportDefinition csv = LoadOk(Report(extra: "<SampleData format=\"csv\">\n      t.g,t.n\n      \"x, y\",3\n      z,4\n    </SampleData>"));
            Assert.True(csv.SampleData!.IsCsv);
            rows = csv.SampleData.ToRowSource().ToRowSet(Fields(), 100, CancellationToken.None);
            Assert.Equal(new[] { "x, y", "z" }, rows.Rows.Select(r => r[0].AsString));
            Assert.Equal(4.0, rows.Rows[1][1].AsNumber);

            Assert.Null(LoadOk(Report()).SampleData);
        }

        [Fact]
        public void SampleDataIsCheckedOnLoad()
        {
            // Malformed text (SR3022) and a value that does not convert (SR3021) are errors at the <SampleData> text; a
            // column that is no declared field is a warning (SR1028).
            Diagnostic malformed = Assert.Single(Errors(Report(extra: "<SampleData>[{ \"t.g\": \"a\" </SampleData>")));
            Assert.Equal(DiagnosticCodes.InvalidData, malformed.Code);
            Assert.Equal(9, malformed.Location.Line);

            Diagnostic conversion = Assert.Single(Errors(Report(extra: "<SampleData>[{ \"t.g\": \"a\", \"t.n\": \"many\" }]</SampleData>")));
            Assert.Equal(DiagnosticCodes.DataConversion, conversion.Code);
            Assert.Contains("t.n", conversion.Message);

            IReadOnlyList<Diagnostic> all = Validate(Report(extra: "<SampleData>[{ \"t.g\": \"a\", \"t.amount\": 1 }]</SampleData>"));
            Diagnostic unknown = Assert.Single(all, d => d.Code == DiagnosticCodes.SampleDataColumn);
            Assert.Equal(DiagnosticSeverity.Warning, unknown.Severity);
            Assert.Contains("'t.amount'", unknown.Message);
            Assert.Contains("t.n", unknown.Message);
            Assert.DoesNotContain(all, d => d.Severity == DiagnosticSeverity.Error);
        }

        [Fact]
        public void TruncatedXmlEncodingDeclarationReportsNotReadable()
        {
            // Found by WP17.2 XML fuzzer (T-SEC-04): truncated `<?xml ... encoding=` previously threw ArgumentOutOfRangeException in DetectEncoding.
            Diagnostic err = Assert.Single(Errors("<?xml version=\"1.0\" encoding="));
            Assert.Equal(DiagnosticCodes.NotReadable, err.Code);
        }

        [Theory]
        [InlineData("Infinity")]
        [InlineData("-Infinity")]
        [InlineData("NaN")]
        [InlineData("999999999999999999999999999999mm")]
        public void NonFiniteOrHugeLengthReportsInvalidValueInsteadOfOverflow(string badLength)
        {
            // Found by WP17.2 XML fuzzer (T-SEC-04): double.TryParse accepted "Infinity"/"NaN", later overflowing decimal cast in ReportValidator.Pt.
            IReadOnlyList<Diagnostic> errors = Errors(Report(body: "<Text x=\"" + badLength + "\" y=\"0\" w=\"20mm\" h=\"5mm\">hi</Text>"));
            Assert.NotEmpty(errors);
            Assert.DoesNotContain(errors, d => d.Code == "SR9000");
        }

        // ------------------------------------------------------------------ diagnostic catalogue

        [Fact]
        public void EveryEmittedCodeIsInTheCatalogue()
        {
            var used = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string file in Directory.EnumerateFiles(Path.Combine(TestPaths.Root, "src"), "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) || file.EndsWith("DiagnosticCodes.cs", StringComparison.Ordinal)) continue;
                foreach (Match m in Regex.Matches(File.ReadAllText(file), "\"(SR[0-9]{4})\"")) used.Add(m.Groups[1].Value);
            }
            List<string> missing = used.Where(code => !DiagnosticCodes.Descriptions.ContainsKey(code)).ToList();
            Assert.True(missing.Count == 0, "Not in DiagnosticCodes: " + string.Join(", ", missing));

            var constants = typeof(DiagnosticCodes).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).ToList();
            Assert.Equal(constants.Count, constants.Distinct().Count());
            Assert.All(constants, c => Assert.True(DiagnosticCodes.Descriptions.ContainsKey(c), c + " has no description"));
        }

        // ------------------------------------------------------------------ helpers

        private static string Report(string body = "", string styles = "", string parameters = "", string groups = "", string extra = "", string sections = "") =>
            "<Report xmlns=\"urn:simplereports:v1\" name=\"t\">\n"
            + "  <Page size=\"A4\" margins=\"20\"/>\n"
            + (parameters.Length > 0 ? "  <Parameters>" + parameters + "</Parameters>\n" : "")
            + "  <Data>\n    <Table name=\"t\" alias=\"t\">\n      <Field name=\"g\" type=\"string\"/>\n      <Field name=\"n\" type=\"number\"/>\n    </Table>\n  </Data>\n"
            + (styles.Length > 0 ? "  <Styles>" + styles + "</Styles>\n" : "")
            + (groups.Length > 0 ? "  <Groups>" + groups + "</Groups>\n" : "")
            + "  " + extra + "\n"
            + "  <Sections>\n"
            + (sections.Length > 0 ? sections : "    <Details height=\"14\">\n      " + body + "\n    </Details>")
            + "\n  </Sections>\n</Report>\n";

        private static RowField[] Fields() => new[]
        {
            new RowField(new FieldRef("t", "g"), FieldType.String),
            new RowField(new FieldRef("t", "n"), FieldType.Number),
        };

        private static string Write(string xml)
        {
            string dir = Path.Combine(Path.GetTempPath(), "sr-def-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "t.report.xml");
            File.WriteAllText(path, xml);
            return path;
        }

        private static IReadOnlyList<Diagnostic> Validate(string xml)
        {
            string path = Write(xml);
            try
            {
                return new ReportProcessor(new ProcessorOptions(new[] { TestPaths.Fonts })).Validate(path, German).Diagnostics;
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(path)!, true);
            }
        }

        private static IReadOnlyList<Diagnostic> Errors(string xml) => Validate(xml).Where(d => d.Severity == DiagnosticSeverity.Error).ToList();

        private static ReportDefinition LoadOk(string xml)
        {
            string path = Write(xml);
            try
            {
                var bag = new DiagnosticBag();
                ReportDefinition? d = ReportReader.Load(path, bag);
                Assert.True(d != null, string.Join("\n", bag.Items));
                return d!;
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(path)!, true);
            }
        }

        private static PageModelDocument Render(string xml, RowSet rows)
        {
            string path = Write(xml);
            try
            {
                var processor = new ReportProcessor(new ProcessorOptions(new[] { TestPaths.Fonts }));
                ReportDefinition definition = processor.Load(path);
                RenderResult result = processor.Render(definition, new RenderRequest(German, new DateTime(2026, 11, 21)), new InMemoryDataProvider(rows), CancellationToken.None);
                Assert.True(result.PageModel != null, string.Join("\n", result.Diagnostics));
                return result.PageModel!;
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(path)!, true);
            }
        }
    }
}
